-- ============================================================================
-- ETMS QA - Seed task CONFIDENTIAL (ban cung, KHONG phu thuoc company code).
-- Chay bang role postgres/service tren Supabase SQL Editor.
-- Tao QA-IT-CONF-001: phong IT, is_confidential=TRUE, created_by/reporter = qa.manager.it.
-- Cau SELECT cuoi cho thay ket qua (1 dong = tao thanh cong).
-- ============================================================================

INSERT INTO public.tasks (code, title, department_id, status_id, priority_id,
                          is_confidential, created_by, reporter_id, due_date)
SELECT
  'QA-IT-CONF-001',
  'QA IT task MAT (confidential)',
  (SELECT id FROM public.departments     WHERE code = 'IT'     ORDER BY id LIMIT 1),
  (SELECT id FROM public.task_statuses   WHERE code = 'new'    LIMIT 1),
  (SELECT id FROM public.task_priorities WHERE code = 'high'   LIMIT 1),
  TRUE,
  (SELECT id FROM public.profiles WHERE lower(email) = 'qa.manager.it@etms.local' LIMIT 1),
  (SELECT id FROM public.profiles WHERE lower(email) = 'qa.manager.it@etms.local' LIMIT 1),
  DATE '2026-12-31'
WHERE EXISTS (SELECT 1 FROM public.departments WHERE code = 'IT')
  AND EXISTS (SELECT 1 FROM public.profiles WHERE lower(email) = 'qa.manager.it@etms.local')
ON CONFLICT (code) DO NOTHING;

-- Ket qua: 1 dong => OK. 0 dong => kiem tra lai dept code 'IT' / email manager.
SELECT code, title, is_confidential, department_id, created_by
FROM public.tasks
WHERE code = 'QA-IT-CONF-001';
