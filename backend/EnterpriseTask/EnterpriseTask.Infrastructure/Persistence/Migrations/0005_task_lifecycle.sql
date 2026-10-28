-- Versions 0003/0004 are already recorded by the existing database for code/archive foundations.
-- P1-04: retain task history; deletion is archive-only through the application.
ALTER TABLE public.tasks ADD COLUMN IF NOT EXISTS archived_at timestamptz;
ALTER TABLE public.tasks ADD COLUMN IF NOT EXISTS archived_by uuid REFERENCES public.profiles(id);
ALTER TABLE public.tasks ADD COLUMN IF NOT EXISTS revision bigint NOT NULL DEFAULT 0;
CREATE INDEX IF NOT EXISTS idx_tasks_unarchived_created_at ON public.tasks(created_at DESC, id DESC) WHERE archived_at IS NULL;
REVOKE DELETE ON public.tasks FROM authenticated;

CREATE OR REPLACE FUNCTION public.bump_task_revision() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN NEW.revision := OLD.revision + 1; RETURN NEW; END; $$;
CREATE OR REPLACE TRIGGER trg_tasks_revision BEFORE UPDATE ON public.tasks
FOR EACH ROW EXECUTE FUNCTION public.bump_task_revision();

INSERT INTO public.permissions(code, name, module)
VALUES ('task.archive', 'Lưu trữ công việc', 'Task') ON CONFLICT(code) DO NOTHING;
INSERT INTO public.role_permissions(role_id, permission_id)
SELECT r.id, p.id FROM public.roles r CROSS JOIN public.permissions p
WHERE r.code = 'admin' AND p.code = 'task.archive' ON CONFLICT DO NOTHING;

-- Archived resources are concealed by task-dependent RLS too, not just API lists.
CREATE OR REPLACE FUNCTION public.can_access_task(p_task_id uuid)
RETURNS boolean LANGUAGE sql SECURITY DEFINER SET search_path = public STABLE AS $$
 SELECT EXISTS (
   SELECT 1 FROM tasks t WHERE t.id = p_task_id AND t.archived_at IS NULL AND (
     public.has_role(ARRAY['admin','director']) OR (
       (t.created_by = auth.uid() OR t.reporter_id = auth.uid()
        OR EXISTS(SELECT 1 FROM task_assignments a WHERE a.task_id=t.id AND a.user_id=auth.uid())
        OR (public.has_role(ARRAY['manager']) AND public.has_department_scope(t.department_id)))
       AND (NOT t.is_confidential OR t.created_by=auth.uid() OR t.reporter_id=auth.uid()
        OR EXISTS(SELECT 1 FROM task_assignments a WHERE a.task_id=t.id AND a.user_id=auth.uid()))
     )
   )
 );
$$;
