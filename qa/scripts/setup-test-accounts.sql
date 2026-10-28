-- ============================================================================
-- ETMS QA — Seed tài khoản test + dữ liệu mẫu
-- Role DB: admin, director, manager, employee, watcher (seed migration 0001)
-- Phòng ban seed: company DEMO -> IT, HR, ACC, MKT
--
-- CÓ 2 ĐƯỜNG. Đọc ../01-test-accounts.md trước khi chạy.
--   (A) Supabase Auth thật: tạo 8 user trên Supabase Auth TRƯỚC (profile tự tạo
--       qua trigger), rồi chạy PHẦN A + PHẦN C bên dưới.
--   (B) Local/dev dùng-rồi-bỏ (AllowProfilePasswordBypass=true): chạy riêng
--       PHẦN B (LOCAL AUTH SHIM) để tạo auth.users + profiles trước, rồi chạy file này.
--
-- ⚠️ KHÔNG chạy PHẦN B trên DB production/Supabase thật.
-- Idempotent: dùng ON CONFLICT; chạy lại an toàn.
-- ============================================================================

-- Toàn bộ seed là một transaction; thiếu profile sẽ dừng trước mọi thay đổi.
-- Đường B: chạy block shim riêng trên DB dùng-rồi-bỏ trước khi chạy file này.
BEGIN;
DO $$
BEGIN
  IF (SELECT count(DISTINCT lower(email)) FROM public.profiles
      WHERE lower(email) IN (
        'qa.admin@etms.local', 'qa.director@etms.local',
        'qa.manager.it@etms.local', 'qa.manager.hr@etms.local',
        'qa.employee.it@etms.local', 'qa.employee.hr@etms.local',
        'qa.watcher@etms.local', 'qa.locked@etms.local')) <> 8 THEN
    RAISE EXCEPTION 'QA seed requires all eight Auth users/profiles; no changes applied';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM public.companies c
      JOIN public.departments d ON d.company_id=c.id
      WHERE c.code='DEMO' AND d.code='IT')
     OR NOT EXISTS (SELECT 1 FROM public.companies c
      JOIN public.departments d ON d.company_id=c.id
      WHERE c.code='DEMO' AND d.code='HR') THEN
    RAISE EXCEPTION 'QA seed requires DEMO departments IT and HR';
  END IF;
END $$;

-- ----------------------------------------------------------------------------
-- PHẦN A — ĐƯỜNG SUPABASE AUTH (profiles đã tồn tại theo email)
-- Cập nhật phòng ban + họ tên + trạng thái theo email. (Đường B tự có profiles,
-- có thể bỏ qua PHẦN A.)
-- ----------------------------------------------------------------------------
UPDATE public.profiles p SET
  full_name = v.full_name,
  department_id = d.id,
  is_active = v.is_active
FROM (VALUES
  ('qa.admin@etms.local',       'QA Admin',        'IT', TRUE),
  ('qa.director@etms.local',    'QA Director',     'IT', TRUE),
  ('qa.manager.it@etms.local',  'QA Manager IT',   'IT', TRUE),
  ('qa.manager.hr@etms.local',  'QA Manager HR',   'HR', TRUE),
  ('qa.employee.it@etms.local', 'QA Employee IT',  'IT', TRUE),
  ('qa.employee.hr@etms.local', 'QA Employee HR',  'HR', TRUE),
  ('qa.watcher@etms.local',     'QA Watcher',      'IT', TRUE),
  ('qa.locked@etms.local',      'QA Locked',       'IT', TRUE)
) AS v(email, full_name, dept_code, is_active)
JOIN public.companies c ON c.code = 'DEMO'
JOIN public.departments d ON d.company_id = c.id AND d.code = v.dept_code
WHERE lower(p.email) = lower(v.email);

-- ============================================================================
-- PHẦN B — LOCAL AUTH SHIM (chỉ DB dùng-rồi-bỏ). Bỏ comment cả block để dùng.
-- Tạo auth.users + profiles với UUID cố định (xem ../01-test-accounts.md).
-- ============================================================================
/*
INSERT INTO auth.users (id, email)
VALUES
  ('11111111-1111-1111-1111-111111111111', 'qa.admin@etms.local'),
  ('22222222-2222-2222-2222-222222222222', 'qa.director@etms.local'),
  ('33333333-3333-3333-3333-333333333333', 'qa.manager.it@etms.local'),
  ('44444444-4444-4444-4444-444444444444', 'qa.manager.hr@etms.local'),
  ('55555555-5555-5555-5555-555555555555', 'qa.employee.it@etms.local'),
  ('66666666-6666-6666-6666-666666666666', 'qa.employee.hr@etms.local'),
  ('77777777-7777-7777-7777-777777777777', 'qa.watcher@etms.local'),
  ('88888888-8888-8888-8888-888888888888', 'qa.locked@etms.local')
ON CONFLICT (id) DO NOTHING;

INSERT INTO public.profiles (id, email, full_name, department_id, is_active)
SELECT v.id::uuid, v.email, v.full_name, d.id, v.is_active
FROM (VALUES
  ('11111111-1111-1111-1111-111111111111','qa.admin@etms.local','QA Admin','IT',TRUE),
  ('22222222-2222-2222-2222-222222222222','qa.director@etms.local','QA Director','IT',TRUE),
  ('33333333-3333-3333-3333-333333333333','qa.manager.it@etms.local','QA Manager IT','IT',TRUE),
  ('44444444-4444-4444-4444-444444444444','qa.manager.hr@etms.local','QA Manager HR','HR',TRUE),
  ('55555555-5555-5555-5555-555555555555','qa.employee.it@etms.local','QA Employee IT','IT',TRUE),
  ('66666666-6666-6666-6666-666666666666','qa.employee.hr@etms.local','QA Employee HR','HR',TRUE),
  ('77777777-7777-7777-7777-777777777777','qa.watcher@etms.local','QA Watcher','IT',TRUE),
  ('88888888-8888-8888-8888-888888888888','qa.locked@etms.local','QA Locked','IT',TRUE)
) AS v(id,email,full_name,dept_code,is_active)
JOIN public.companies c ON c.code='DEMO'
JOIN public.departments d ON d.company_id=c.id AND d.code=v.dept_code
ON CONFLICT (id) DO UPDATE SET
  email=excluded.email, full_name=excluded.full_name,
  department_id=excluded.department_id, is_active=excluded.is_active;
*/

-- ============================================================================
-- PHẦN C — Gán ROLE + DEPARTMENT SCOPE (chạy cho cả A và B)
-- ============================================================================

-- Gán role theo email
INSERT INTO public.user_roles (user_id, role_id)
SELECT p.id, r.id
FROM (VALUES
  ('qa.admin@etms.local',       'admin'),
  ('qa.director@etms.local',    'director'),
  ('qa.manager.it@etms.local',  'manager'),
  ('qa.manager.hr@etms.local',  'manager'),
  ('qa.employee.it@etms.local', 'employee'),
  ('qa.employee.hr@etms.local', 'employee'),
  ('qa.watcher@etms.local',     'watcher'),
  ('qa.locked@etms.local',      'employee')
) AS v(email, role_code)
JOIN public.profiles p ON lower(p.email) = lower(v.email)
JOIN public.roles r ON r.code = v.role_code
ON CONFLICT DO NOTHING;

-- Gán department scope cho manager (IT, HR). Admin/director xem toàn hệ thống
-- theo role, không cần scope row.
INSERT INTO public.user_department_scopes (user_id, department_id)
SELECT p.id, d.id
FROM (VALUES
  ('qa.manager.it@etms.local', 'IT'),
  ('qa.manager.hr@etms.local', 'HR')
) AS v(email, dept_code)
JOIN public.profiles p ON lower(p.email) = lower(v.email)
JOIN public.companies c ON c.code = 'DEMO'
JOIN public.departments d ON d.company_id = c.id AND d.code = v.dept_code
ON CONFLICT DO NOTHING;

-- ============================================================================
-- PHẦN D — Dữ liệu mẫu cho test (task IT, task HR, task confidential IT)
-- Dùng cho IDOR/scope/confidential. created_by/reporter = manager tương ứng.
-- ============================================================================

-- Task thường trong IT (manager.it tạo)
INSERT INTO public.tasks (code, title, department_id, status_id, priority_id,
                          is_confidential, created_by, reporter_id, due_date)
SELECT 'QA-IT-001', 'QA IT task thường',
       d.id, st.id, pr.id, FALSE, m.id, m.id, DATE '2026-12-31'
FROM public.companies c
JOIN public.departments d ON d.company_id=c.id AND d.code='IT'
JOIN public.task_statuses st ON st.code='new'
JOIN public.task_priorities pr ON pr.code='medium'
JOIN public.profiles m ON lower(m.email)='qa.manager.it@etms.local'
WHERE c.code='DEMO'
ON CONFLICT (code) DO NOTHING;

-- Task CONFIDENTIAL trong IT (employee.it KHÔNG liên quan -> phải 404)
INSERT INTO public.tasks (code, title, department_id, status_id, priority_id,
                          is_confidential, created_by, reporter_id, due_date)
SELECT 'QA-IT-CONF-001', 'QA IT task MẬT',
       d.id, st.id, pr.id, TRUE, m.id, m.id, DATE '2026-12-31'
FROM public.companies c
JOIN public.departments d ON d.company_id=c.id AND d.code='IT'
JOIN public.task_statuses st ON st.code='new'
JOIN public.task_priorities pr ON pr.code='high'
JOIN public.profiles m ON lower(m.email)='qa.manager.it@etms.local'
WHERE c.code='DEMO'
ON CONFLICT (code) DO NOTHING;

-- Task thường trong HR (manager.hr tạo) -> dùng cho cross-scope
INSERT INTO public.tasks (code, title, department_id, status_id, priority_id,
                          is_confidential, created_by, reporter_id, due_date)
SELECT 'QA-HR-001', 'QA HR task thường',
       d.id, st.id, pr.id, FALSE, m.id, m.id, DATE '2026-12-31'
FROM public.companies c
JOIN public.departments d ON d.company_id=c.id AND d.code='HR'
JOIN public.task_statuses st ON st.code='new'
JOIN public.task_priorities pr ON pr.code='low'
JOIN public.profiles m ON lower(m.email)='qa.manager.hr@etms.local'
WHERE c.code='DEMO'
ON CONFLICT (code) DO NOTHING;

-- ============================================================================
-- PHẦN E — (TÙY CHỌN) Khóa tài khoản #8 để test đăng nhập bị từ chối
-- Chạy SAU khi đã test các ca cần qa.locked ở trạng thái active (nếu có).
-- ============================================================================
UPDATE public.profiles SET is_active = FALSE
WHERE lower(email) = 'qa.locked@etms.local';

-- ============================================================================
-- KIỂM TRA NHANH
-- ============================================================================
-- SELECT p.email, p.is_active, p.department_id,
--        string_agg(r.code, ',') AS roles
-- FROM public.profiles p
-- LEFT JOIN public.user_roles ur ON ur.user_id=p.id
-- LEFT JOIN public.roles r ON r.id=ur.role_id
-- WHERE p.email LIKE 'qa.%@etms.local'
-- GROUP BY p.email, p.is_active, p.department_id
-- ORDER BY p.email;
--
-- SELECT code, title, is_confidential, department_id FROM public.tasks
-- WHERE code LIKE 'QA-%' ORDER BY code;

COMMIT;
