-- ============================================================================
-- ETMS QA - Seed 1 task CONFIDENTIAL cho test che giau (TC-SEC-07 / TC-TASK-08).
-- Chay bang role postgres/service (Supabase SQL Editor).
-- API KHONG the tao is_confidential=true, nen phai seed bang SQL.
-- Task: code QA-IT-CONF-001, phong IT, is_confidential=TRUE,
--       created_by/reporter = qa.manager.it (employee.it KHONG lien quan -> phai 404).
-- Idempotent: ON CONFLICT (code) DO NOTHING.
-- ============================================================================

INSERT INTO public.tasks (code, title, department_id, status_id, priority_id,
                          is_confidential, created_by, reporter_id, due_date)
SELECT 'QA-IT-CONF-001', 'QA IT task MAT (confidential)',
       d.id, st.id, pr.id, TRUE, m.id, m.id, DATE '2026-12-31'
FROM public.companies c
JOIN public.departments d ON d.company_id = c.id AND d.code = 'IT'
JOIN public.task_statuses st ON st.code = 'new'
JOIN public.task_priorities pr ON pr.code = 'high'
JOIN public.profiles m ON lower(m.email) = 'qa.manager.it@etms.local'
WHERE c.code = 'DEMO'
ON CONFLICT (code) DO NOTHING;

-- Kiem tra
-- SELECT code, title, is_confidential, department_id, created_by
-- FROM public.tasks WHERE code = 'QA-IT-CONF-001';
