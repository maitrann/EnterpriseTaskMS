-- ============================================================================
-- ETMS QA - Teardown AN TOAN (soft) cho du lieu test.
-- Nguyen tac da thong nhat: KHONG xoa vat ly. Dua task ve archive (archived_at)
-- va department ve inactive (is_active=false) - dung dung co che san pham,
-- co the dao nguoc, giu lich sur/audit.
--
-- CHAY BANG role postgres/service role (SQL Editor cua Supabase).
--
-- QUY TRINH BAT BUOC (3 buoc, KHONG tu COMMIT):
--   1) Chay PHAN A (SELECT) de xem CHINH XAC ban ghi se bi anh huong + so luong.
--   2) Doi chieu voi manifest/baseline. Neu dung, chay PHAN B trong transaction.
--   3) Tu tay go COMMIT (hoac chay ROLLBACK neu sai). Script KHONG COMMIT ho.
--
-- Uu tien: neu can teardown dung "exact ID" qua API, dung
--   scripts/Invoke-Teardown.ps1 (archive/deactivate bang PATCH/DELETE API,
--   dung quyen admin, dung dung business rule). File SQL nay la phuong an
--   truc tiep tren DB khi khong chay duoc API.
--
-- CANH BAO: cac mau khop (code/title prefix) chi la BO LOC SO BO. Luon xem
--   PHAN A truoc. Chi mo rong/thu hep mau sau khi da doi chieu baseline.
-- ============================================================================

-- ############################################################################
-- PHAN A - DRY RUN (chi doc, khong doi gi). Chay rieng truoc.
-- ############################################################################

-- A1) Task se bi archive (tao boi QA/seed/smoke/playwright, dang CHUA archive)
SELECT t.id, t.code, t.title, t.archived_at, t.created_at
FROM public.tasks t
WHERE t.archived_at IS NULL
  AND ( t.code  LIKE 'QA-%'
     OR t.code  LIKE 'SMOKE-%'
     OR t.code  LIKE 'PW-%'
     OR t.title LIKE 'QA -%'
     OR t.title LIKE 'QA IT%'
     OR t.title LIKE 'QA HR%'
     OR t.title LIKE 'SMOKE%'
     OR t.title LIKE 'PW-TASK%' )
ORDER BY t.created_at;

-- A2) Department se bi deactivate (phong nhap do QA/e2e tao, dang active).
--     CHI trong company DEMO, va KHONG dung IT/HR/ACC/MKT goc.
SELECT d.id, d.code, d.name, d.is_active
FROM public.departments d
JOIN public.companies c ON c.id = d.company_id
WHERE c.code = 'DEMO'
  AND d.is_active = TRUE
  AND (d.code LIKE 'QA%' OR d.code = 'X')
  AND d.code NOT IN ('IT','HR','ACC','MKT');

-- A3) Dem nhanh de doi chieu baseline
SELECT
  (SELECT count(*) FROM public.tasks WHERE archived_at IS NULL
     AND (code LIKE 'QA-%' OR code LIKE 'SMOKE-%' OR code LIKE 'PW-%'
          OR title LIKE 'QA -%' OR title LIKE 'QA IT%' OR title LIKE 'QA HR%'
          OR title LIKE 'SMOKE%' OR title LIKE 'PW-TASK%')) AS tasks_to_archive,
  (SELECT count(*) FROM public.departments d JOIN public.companies c ON c.id=d.company_id
     WHERE c.code='DEMO' AND d.is_active=TRUE
       AND (d.code LIKE 'QA%' OR d.code='X') AND d.code NOT IN ('IT','HR','ACC','MKT')) AS depts_to_deactivate;


-- ####################################################### #####################
-- PHAN B - SOFT TEARDOWN. CHI chay sau khi da xem PHAN A va dong y.
-- KHONG co COMMIT o cuoi: ban tu go COMMIT, hoac ROLLBACK neu sai.
-- ############################################################################
/*
BEGIN;

-- B1) Archive task QA/seed/smoke/playwright (reversible; giu lich su, audit, FK).
UPDATE public.tasks t
SET archived_at = now()
WHERE t.archived_at IS NULL
  AND ( t.code  LIKE 'QA-%'
     OR t.code  LIKE 'SMOKE-%'
     OR t.code  LIKE 'PW-%'
     OR t.title LIKE 'QA -%'
     OR t.title LIKE 'QA IT%'
     OR t.title LIKE 'QA HR%'
     OR t.title LIKE 'SMOKE%'
     OR t.title LIKE 'PW-TASK%' );

-- B2) Deactivate phong nhap QA/e2e (reversible).
UPDATE public.departments d
SET is_active = FALSE
FROM public.companies c
WHERE d.company_id = c.id
  AND c.code = 'DEMO'
  AND d.is_active = TRUE
  AND (d.code LIKE 'QA%' OR d.code = 'X')
  AND d.code NOT IN ('IT','HR','ACC','MKT');

-- Xem lai so dong anh huong o thong bao UPDATE, roi:
--   COMMIT;    -- neu dung
--   ROLLBACK;  -- neu sai
*/

-- ============================================================================
-- (TUY CHON) Mo khoa lai qa.locked neu can chay lai cac ca can no active.
-- Mac dinh GIU khoa vi do la trang thai test hop le.
-- UPDATE public.profiles SET is_active = TRUE WHERE lower(email)='qa.locked@etms.local';
-- ============================================================================

-- ============================================================================
-- LUU Y: Khong con xoa vat ly task/department va khong con DELETE theo wildcard.
-- Neu that su can go HAN (vd dinh ky dep DB test rieng), thao luan va dung
-- manifest ID cu the + baseline snapshot truoc/sau, khong chay dai tra tren
-- DB dang dung.
-- ============================================================================
