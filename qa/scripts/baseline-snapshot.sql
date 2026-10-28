-- Read-only snapshot. Lưu output trước khi tạo Auth user, sau seed và sau teardown.
BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SELECT now() AS captured_at, current_database() AS database_name, version();
SELECT 'tasks' AS entity, count(*) AS total,
       count(*) FILTER (WHERE archived_at IS NULL) AS active FROM public.tasks
UNION ALL SELECT 'subtasks', count(*), count(*) FROM public.subtasks
UNION ALL SELECT 'profiles', count(*), count(*) FILTER (WHERE is_active) FROM public.profiles
UNION ALL SELECT 'departments', count(*), count(*) FILTER (WHERE is_active) FROM public.departments;
-- Manifest trước run: ID và revision bảo vệ task đang có; không chứa nội dung task.
SELECT id, code, revision, archived_at FROM public.tasks ORDER BY id;
SELECT p.id, p.email, p.department_id, p.is_active, p.full_name,
       COALESCE((SELECT jsonb_agg(ur.role_id ORDER BY ur.role_id)
                 FROM public.user_roles ur WHERE ur.user_id=p.id), '[]') AS role_ids,
       COALESCE((SELECT jsonb_agg(s.department_id ORDER BY s.department_id)
                 FROM public.user_department_scopes s WHERE s.user_id=p.id), '[]') AS scope_ids
FROM public.profiles p WHERE p.email IN (
 'qa.admin@etms.local','qa.director@etms.local','qa.manager.it@etms.local',
 'qa.manager.hr@etms.local','qa.employee.it@etms.local','qa.employee.hr@etms.local',
 'qa.watcher@etms.local','qa.locked@etms.local') ORDER BY p.email;
COMMIT;
