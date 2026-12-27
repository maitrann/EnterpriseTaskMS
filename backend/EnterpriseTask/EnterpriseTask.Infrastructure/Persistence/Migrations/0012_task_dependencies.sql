-- P3-03 planning tools. Forward-only and additive: one table, its guards, and a change signal.
--
-- "task_id waits for depends_on_id". A predecessor counts as finished when it is completed,
-- closed, cancelled or archived; statuses 5, 6 and 8 as in 0006.
CREATE TABLE IF NOT EXISTS public.task_dependencies (
  task_id uuid NOT NULL REFERENCES public.tasks(id) ON DELETE CASCADE,
  depends_on_id uuid NOT NULL REFERENCES public.tasks(id) ON DELETE CASCADE,
  created_by uuid REFERENCES public.profiles(id) ON DELETE SET NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (task_id, depends_on_id),
  CONSTRAINT task_dependencies_not_self CHECK (task_id <> depends_on_id)
);
CREATE INDEX IF NOT EXISTS idx_task_dependencies_depends_on ON public.task_dependencies(depends_on_id);

-- Read and written only through the API, which applies the task access rules.
ALTER TABLE public.task_dependencies ENABLE ROW LEVEL SECURITY;
DO $$
DECLARE client text;
BEGIN
  FOR client IN SELECT rolname FROM pg_roles WHERE rolname IN ('anon', 'authenticated') LOOP
    EXECUTE format('REVOKE ALL ON public.task_dependencies FROM %I', client);
  END LOOP;
END $$;

-- 1. No circles. The task write lock makes two opposite links queue instead of both passing the check.
CREATE OR REPLACE FUNCTION public.guard_task_dependency() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  PERFORM pg_advisory_xact_lock(7312404);
  IF EXISTS (
    WITH RECURSIVE upstream AS (
      SELECT NEW.depends_on_id AS id
      UNION
      SELECT d.depends_on_id FROM public.task_dependencies d JOIN upstream u ON d.task_id = u.id
    ) SELECT 1 FROM upstream WHERE id = NEW.task_id
  ) THEN
    RAISE EXCEPTION 'Task dependencies must not form a circle' USING ERRCODE = '23514';
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_task_dependencies_guard ON public.task_dependencies;
CREATE TRIGGER trg_task_dependencies_guard BEFORE INSERT OR UPDATE ON public.task_dependencies
  FOR EACH ROW EXECUTE FUNCTION public.guard_task_dependency();

-- 2. Work cannot be finished before what it waits for, whichever screen or command asks for it.
CREATE OR REPLACE FUNCTION public.guard_task_completion() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  IF NEW.status_id IN (5, 6) AND coalesce(OLD.status_id, 0) NOT IN (5, 6) AND EXISTS (
    SELECT 1 FROM public.task_dependencies d JOIN public.tasks p ON p.id = d.depends_on_id
    WHERE d.task_id = NEW.id AND p.archived_at IS NULL AND coalesce(p.status_id, 0) NOT IN (5, 6, 8)
  ) THEN
    RAISE EXCEPTION 'Task still waits for unfinished work' USING ERRCODE = '23514';
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_tasks_guard_completion ON public.tasks;
CREATE TRIGGER trg_tasks_guard_completion BEFORE UPDATE OF status_id ON public.tasks
  FOR EACH ROW EXECUTE FUNCTION public.guard_task_completion();

-- 3. Audit. Only the id of the other task is kept: its title may be hidden from this task's readers.
CREATE OR REPLACE FUNCTION public.audit_task_dependency() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE d public.task_dependencies;
BEGIN
  d := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
  IF NOT EXISTS (SELECT 1 FROM public.tasks WHERE id = d.task_id) THEN RETURN NULL; END IF;
  INSERT INTO public.audit_logs(action, entity_name, entity_id, new_value, task_id)
  VALUES (CASE WHEN TG_OP = 'DELETE' THEN 'task.dependency_removed' ELSE 'task.dependency_added' END,
          'task_dependency', d.task_id::text, jsonb_build_object('dependsOnId', d.depends_on_id), d.task_id);
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_task_dependencies_audit ON public.task_dependencies;
CREATE TRIGGER trg_task_dependencies_audit AFTER INSERT OR DELETE ON public.task_dependencies
  FOR EACH ROW EXECUTE FUNCTION public.audit_task_dependency();

-- 4. "Something on the board changed". Deliberately empty: open boards ask the API again, which
-- decides what each reader may see. PostgreSQL sends it once per transaction, after commit.
CREATE OR REPLACE FUNCTION public.signal_tasks_changed() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN PERFORM pg_notify('etms_tasks', ''); RETURN NULL; END $$;
DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['tasks', 'task_assignments', 'task_tags', 'task_dependencies'] LOOP
    EXECUTE format('DROP TRIGGER IF EXISTS trg_%s_signal ON public.%I', t, t);
    EXECUTE format('CREATE TRIGGER trg_%s_signal AFTER INSERT OR UPDATE OR DELETE ON public.%I FOR EACH STATEMENT EXECUTE FUNCTION public.signal_tasks_changed()', t, t);
  END LOOP;
END $$;