-- P1-06. Run the entire migration in one transaction (DDL/backfill/ledger).
SELECT pg_advisory_xact_lock(7312404);
LOCK TABLE public.tasks, public.subtasks IN ACCESS EXCLUSIVE MODE;

-- Normalize legacy checklist rows and derived state without reopening historical tasks.
-- The two guards are disabled only under this transaction's exclusive table locks.
ALTER TABLE public.tasks DISABLE TRIGGER trg_tasks_validate_status_rules;
ALTER TABLE public.subtasks DISABLE TRIGGER trg_subtasks_validate_due_date;
UPDATE public.subtasks SET
  progress=CASE WHEN done THEN 100 ELSE progress END,
  done=done OR progress=100,
  status=CASE WHEN done OR progress=100 THEN 'done'::public.subtask_status_code
              WHEN progress>0 THEN 'in_progress'::public.subtask_status_code ELSE 'todo'::public.subtask_status_code END,
  completed_at=CASE WHEN done OR progress=100 THEN coalesce(completed_at,now()) ELSE NULL END
WHERE done IS DISTINCT FROM (progress=100)
   OR status::text IS DISTINCT FROM CASE WHEN done OR progress=100 THEN 'done' WHEN progress>0 THEN 'in_progress' ELSE 'todo' END
   OR (done OR progress=100) IS DISTINCT FROM (completed_at IS NOT NULL);
WITH aggregate AS (
  SELECT t.id,count(s.id) AS n,coalesce(round(avg(s.progress)),0)::int AS progress,
    coalesce(bool_and(s.done),false) AS all_done
  FROM public.tasks t LEFT JOIN public.subtasks s ON s.task_id=t.id GROUP BY t.id
)
UPDATE public.tasks t SET
  progress=CASE WHEN t.subtask_progress_auto_sync AND a.n>0 THEN a.progress ELSE t.progress END,
  parent_completion_suggested=a.n>0 AND a.all_done AND t.archived_at IS NULL AND coalesce(t.status_id,0) NOT IN (5,6,8)
FROM aggregate a WHERE a.id=t.id AND (
  (t.subtask_progress_auto_sync AND a.n>0 AND t.progress<>a.progress)
  OR t.parent_completion_suggested IS DISTINCT FROM (a.n>0 AND a.all_done AND t.archived_at IS NULL AND coalesce(t.status_id,0) NOT IN (5,6,8))
);
ALTER TABLE public.subtasks ENABLE TRIGGER trg_subtasks_validate_due_date;
ALTER TABLE public.tasks ENABLE TRIGGER trg_tasks_validate_status_rules;

-- Match the API command lock, acquired before row locks even for direct SQL writes.
CREATE OR REPLACE FUNCTION public.lock_task_write_statement() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN PERFORM pg_advisory_xact_lock(7312404); RETURN NULL; END; $$;
CREATE TRIGGER trg_tasks_write_lock BEFORE INSERT OR UPDATE OR DELETE ON public.tasks
FOR EACH STATEMENT EXECUTE FUNCTION public.lock_task_write_statement();
CREATE TRIGGER trg_subtasks_write_lock BEFORE INSERT OR UPDATE OR DELETE ON public.subtasks
FOR EACH STATEMENT EXECUTE FUNCTION public.lock_task_write_statement();

CREATE OR REPLACE FUNCTION public.can_assign_subtask_user(p_task uuid,p_user uuid)
RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path=public AS $$
  SELECT p_user IS NULL OR EXISTS(
    SELECT 1 FROM profiles p WHERE p.id=p_user AND p.is_active AND (
      auth.uid() IS NULL OR public.has_role(ARRAY['admin','director'])
      OR p.department_id IN (SELECT department_id FROM profiles WHERE id=auth.uid()
                            UNION SELECT department_id FROM user_department_scopes WHERE user_id=auth.uid())
      OR EXISTS(SELECT 1 FROM task_assignments a WHERE a.task_id=p_task AND a.user_id=p_user)
      OR EXISTS(SELECT 1 FROM tasks t WHERE t.id=p_task AND p_user IN (t.created_by,t.reporter_id))
    )
  );
$$;

CREATE OR REPLACE FUNCTION public.validate_subtask_due_date() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE parent_due date;
BEGIN
  SELECT due_date INTO parent_due FROM public.tasks WHERE id=NEW.task_id FOR UPDATE;
  IF NEW.due_date>parent_due AND NOT public.has_role(ARRAY['admin','manager'])
     AND NOT public.has_permission('task.override_subtask_due_date') THEN
    RAISE EXCEPTION 'Subtask deadline exceeds parent deadline' USING ERRCODE='23514';
  END IF;
  RETURN NEW;
END; $$;

CREATE OR REPLACE FUNCTION public.enforce_subtask_integrity() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=public AS $$
DECLARE parent tasks%ROWTYPE; changed_assignee boolean;
BEGIN
  IF TG_OP='UPDATE' AND NEW.task_id<>OLD.task_id THEN
    RAISE EXCEPTION 'Moving a checklist item to another task is unsupported' USING ERRCODE='23514';
  END IF;
  SELECT * INTO parent FROM tasks WHERE id=CASE WHEN TG_OP='DELETE' THEN OLD.task_id ELSE NEW.task_id END FOR UPDATE;
  IF NOT FOUND THEN RETURN CASE WHEN TG_OP='DELETE' THEN OLD ELSE NEW END; END IF;
  IF parent.archived_at IS NOT NULL OR parent.closed_at IS NOT NULL OR parent.status_id IN (6,8) THEN
    RAISE EXCEPTION 'Reopen the task before editing its checklist' USING ERRCODE='23514';
  END IF;
  IF TG_OP='DELETE' THEN RETURN OLD; END IF;
  NEW.title:=trim(NEW.title);
  IF length(NEW.title)=0 OR length(NEW.title)>300 THEN RAISE EXCEPTION 'Invalid subtask title' USING ERRCODE='23514'; END IF;
  changed_assignee:=TG_OP='INSERT' OR NEW.assignee_id IS DISTINCT FROM OLD.assignee_id;
  IF changed_assignee AND NOT public.can_assign_subtask_user(NEW.task_id,NEW.assignee_id) THEN
    RAISE EXCEPTION 'Subtask assignee is inactive or outside scope' USING ERRCODE='23514';
  END IF;
  IF auth.uid() IS NOT NULL AND changed_assignee AND NOT public.has_permission('task.assign')
     AND NEW.assignee_id IS DISTINCT FROM auth.uid()
     AND NOT (NEW.assignee_id IS NULL AND (TG_OP='INSERT' OR OLD.assignee_id=auth.uid())) THEN
    RAISE EXCEPTION 'Assignment permission required' USING ERRCODE='42501';
  END IF;
  IF TG_OP='INSERT' THEN
    IF NEW.done THEN NEW.progress:=100; END IF;
  ELSIF NEW.done IS DISTINCT FROM OLD.done AND NEW.progress IS NOT DISTINCT FROM OLD.progress THEN
    NEW.progress:=CASE WHEN NEW.done THEN 100 WHEN NEW.progress=100 THEN 0 ELSE NEW.progress END;
  END IF;
  NEW.done:=NEW.progress=100;
  NEW.status:=CASE WHEN NEW.done THEN 'done'::subtask_status_code WHEN NEW.progress>0 THEN 'in_progress'::subtask_status_code ELSE 'todo'::subtask_status_code END;
  NEW.completed_at:=CASE WHEN NEW.done THEN coalesce(NEW.completed_at,now()) ELSE NULL END;
  RETURN NEW;
END; $$;
CREATE TRIGGER trg_subtasks_integrity BEFORE INSERT OR UPDATE OR DELETE ON public.subtasks
FOR EACH ROW EXECUTE FUNCTION public.enforce_subtask_integrity();

CREATE OR REPLACE FUNCTION public.derive_task_subtask_progress() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=public AS $$
DECLARE n bigint; mean_progress int; all_done boolean;
BEGIN
  IF TG_OP='UPDATE' AND NEW.due_date IS DISTINCT FROM OLD.due_date AND NEW.due_date IS NOT NULL
     AND EXISTS(SELECT 1 FROM subtasks WHERE task_id=NEW.id AND due_date>NEW.due_date)
     AND NOT public.has_role(ARRAY['admin','manager']) AND NOT public.has_permission('task.override_subtask_due_date') THEN
    RAISE EXCEPTION 'Parent deadline conflicts with checklist deadlines' USING ERRCODE='23514';
  END IF;
  SELECT count(*),coalesce(round(avg(progress)),0)::int,coalesce(bool_and(done),false)
    INTO n,mean_progress,all_done FROM subtasks WHERE task_id=NEW.id;
  IF NEW.subtask_progress_auto_sync AND n>0 THEN NEW.progress:=mean_progress; END IF;
  NEW.parent_completion_suggested:=n>0 AND all_done AND NEW.archived_at IS NULL AND coalesce(NEW.status_id,0) NOT IN (5,6,8);
  RETURN NEW;
END; $$;
CREATE TRIGGER trg_tasks_subtask_progress BEFORE INSERT OR UPDATE ON public.tasks
FOR EACH ROW EXECUTE FUNCTION public.derive_task_subtask_progress();

-- One parent UPDATE per affected task per statement, including bulk duplicate/reset.
CREATE OR REPLACE FUNCTION public.sync_subtask_parents() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=public AS $$
BEGIN
  IF TG_OP='DELETE' THEN
    UPDATE tasks t SET progress=CASE WHEN t.subtask_progress_auto_sync AND NOT EXISTS(SELECT 1 FROM subtasks s WHERE s.task_id=t.id) THEN 0 ELSE t.progress END,updated_at=now()
    WHERE t.id IN (SELECT task_id FROM old_subtasks);
  ELSE
    UPDATE tasks t SET updated_at=now() WHERE t.id IN (SELECT task_id FROM new_subtasks);
  END IF;
  RETURN NULL;
END; $$;
CREATE TRIGGER trg_subtasks_parent_insert AFTER INSERT ON public.subtasks REFERENCING NEW TABLE AS new_subtasks
FOR EACH STATEMENT EXECUTE FUNCTION public.sync_subtask_parents();
CREATE TRIGGER trg_subtasks_parent_update AFTER UPDATE ON public.subtasks REFERENCING NEW TABLE AS new_subtasks
FOR EACH STATEMENT EXECUTE FUNCTION public.sync_subtask_parents();
CREATE TRIGGER trg_subtasks_parent_delete AFTER DELETE ON public.subtasks REFERENCING OLD TABLE AS old_subtasks
FOR EACH STATEMENT EXECUTE FUNCTION public.sync_subtask_parents();

CREATE OR REPLACE FUNCTION public.audit_subtask_mutation() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=public AS $$
DECLARE task uuid; item uuid; action text;
BEGIN
  task:=CASE WHEN TG_OP='DELETE' THEN OLD.task_id ELSE NEW.task_id END;
  item:=CASE WHEN TG_OP='DELETE' THEN OLD.id ELSE NEW.id END;
  IF NOT EXISTS(SELECT 1 FROM tasks WHERE id=task) THEN RETURN NULL; END IF;
  action:='subtask.'||lower(TG_OP);
  INSERT INTO audit_logs(actor_id,action,entity_name,entity_id,old_value,new_value)
    VALUES(auth.uid(),action,'subtask',item::text,CASE WHEN TG_OP<>'INSERT' THEN to_jsonb(OLD) END,CASE WHEN TG_OP<>'DELETE' THEN to_jsonb(NEW) END);
  INSERT INTO task_activities(task_id,user_id,action_type,old_value,new_value)
    VALUES(task,auth.uid(),'subtask_'||lower(TG_OP),CASE WHEN TG_OP<>'INSERT' THEN OLD.title END,CASE WHEN TG_OP<>'DELETE' THEN NEW.title END);
  RETURN NULL;
END; $$;
CREATE TRIGGER trg_subtasks_audit AFTER INSERT OR UPDATE OR DELETE ON public.subtasks
FOR EACH ROW EXECUTE FUNCTION public.audit_subtask_mutation();

CREATE OR REPLACE FUNCTION public.audit_subtask_parent_state() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=public AS $$
BEGIN
  IF OLD.progress IS DISTINCT FROM NEW.progress OR OLD.subtask_progress_auto_sync IS DISTINCT FROM NEW.subtask_progress_auto_sync
     OR OLD.parent_completion_suggested IS DISTINCT FROM NEW.parent_completion_suggested THEN
    INSERT INTO audit_logs(actor_id,action,entity_name,entity_id,old_value,new_value)
    VALUES(auth.uid(),'task.progress_changed','task',NEW.id::text,
      jsonb_build_object('progress',OLD.progress,'autoSync',OLD.subtask_progress_auto_sync,'suggested',OLD.parent_completion_suggested),
      jsonb_build_object('progress',NEW.progress,'autoSync',NEW.subtask_progress_auto_sync,'suggested',NEW.parent_completion_suggested));
    INSERT INTO task_activities(task_id,user_id,action_type,old_value,new_value)
    VALUES(NEW.id,auth.uid(),
      CASE WHEN OLD.subtask_progress_auto_sync IS DISTINCT FROM NEW.subtask_progress_auto_sync THEN 'progress_mode_change'
           WHEN OLD.progress IS DISTINCT FROM NEW.progress THEN 'progress_change' ELSE 'completion_suggestion_change' END,
      CASE WHEN OLD.subtask_progress_auto_sync IS DISTINCT FROM NEW.subtask_progress_auto_sync THEN OLD.subtask_progress_auto_sync::text
           WHEN OLD.progress IS DISTINCT FROM NEW.progress THEN OLD.progress::text ELSE OLD.parent_completion_suggested::text END,
      CASE WHEN OLD.subtask_progress_auto_sync IS DISTINCT FROM NEW.subtask_progress_auto_sync THEN NEW.subtask_progress_auto_sync::text
           WHEN OLD.progress IS DISTINCT FROM NEW.progress THEN NEW.progress::text ELSE NEW.parent_completion_suggested::text END);
  END IF;
  RETURN NULL;
END; $$;
CREATE TRIGGER trg_tasks_progress_audit AFTER UPDATE ON public.tasks
FOR EACH ROW EXECUTE FUNCTION public.audit_subtask_parent_state();
