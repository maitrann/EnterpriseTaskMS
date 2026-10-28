# Master Test Plan — ETMS

| | |
| --- | --- |
| Dự án | Enterprise Task Management System (ASP.NET Core 10 API + Angular 21 + Supabase PostgreSQL) |
| Tài liệu | Master Test Plan (theo tinh thần IEEE-829) |
| Baseline sản phẩm | P0 → P1-06 hoàn thành (xem `../docs/progress/`, `../docs/audit/11-srs-traceability-matrix.md`) |
| Người lập | QA/QC |
| Trạng thái | Draft v1 |

## 1. Mục tiêu

Xác minh các tính năng **đã triển khai runtime** hoạt động đúng đặc tả, an toàn về phân quyền (RBAC/scope/IDOR/confidential), nhất quán dữ liệu (transaction, revision, rollup tiến độ) và ổn định hợp đồng API (paging/filter/search). Tạo bộ evidence tái lập được để review.

## 2. Phạm vi

### 2.1 Trong phạm vi (In-scope — đã có runtime)

- **AUTH**: login (Supabase Auth / bypass local), refresh token xoay vòng, logout thu hồi family, `GET /me`, rate limit, session invalidation khi khóa user/đổi role.
- **TASK**: list (paging/filter/search/sort), detail theo scope, create (mã UUID), update (`expectedRevision`/409), status workflow, transfer assignee, duplicate, archive (soft-delete), comment, extension request + review.
- **SUBTASK/Progress**: CRUD checklist, rollup tiến độ cha (auto/manual), suggestion hoàn thành, ràng buộc progress/done/status, hạn subtask ≤ hạn cha.
- **USER ADMIN** (admin-only): list/detail phân trang, lock/unlock, gán/bỏ role, gán/bỏ department scope, invariant last-admin & self-lock.
- **DEPARTMENT**: cards/options (scoped), admin list/tree, create/update, assign manager, deactivate; invariant self-parent/cycle/active-tasks/active-children/duplicate.
- **PROJECT**: list scoped (paging/filter/search).
- **INTER-DEPARTMENT REQUEST (IDR)**: list scoped, create, acknowledge, assign-owner, status, messages, close; options SLA.
- **SECURITY/RBAC**: ma trận role×endpoint, IDOR cross-department, che giấu task confidential (404), chặn DELETE task ở DB.
- **HEALTH/DEV**: `GET /api/health/database`, `POST /api/dev/migrate` & `seed` (chỉ Development).

### 2.2 Ngoài phạm vi (Out-of-scope — chưa triển khai, đánh dấu N/A)

File upload/storage (P2-02), comments mentions/visibility nâng cao (P2-01), audit UI đầy đủ (P2-03), notifications/SignalR/email (P2-04), scheduled jobs overdue/SLA (P3-01), server-side dashboards (P3-02), report/export Excel/PDF (P3-03), toàn bộ AI (P4/P5), semantic search/pgvector. Role/permission catalog CRUD. Kiểm thử tải/stress hàng triệu dòng. Xác minh đầy đủ hosted Supabase RLS/CORS production.

## 3. Chiến lược & cấp độ test

| Cấp | Cách làm | Công cụ |
| --- | --- | --- |
| Smoke (bán tự động) | Login tất cả role + probe RBAC nhanh theo ma trận | `scripts/Invoke-ApiSmoke.ps1` |
| API functional (thủ công) | Chạy từng request theo test case, kiểm status + body | `api/*.http`, Postman, Swagger `/swagger` |
| UI E2E (thủ công) | Chạy luồng nghiệp vụ trên Angular `localhost:4200` | Trình duyệt + DevTools |
| Regression (dev-owned) | Bộ test tự động của dev | `./scripts/Test-Integration.ps1 -Browser`, `npm test` |

Ưu tiên kiểm thử **đường phân quyền âm (negative path)**: mỗi tính năng phải có ca "role không đủ quyền → 403" và "tài nguyên ngoài scope → 404/403".

## 4. Môi trường test

| Thành phần | Giá trị |
| --- | --- |
| API base (https) | `https://localhost:7154/api` (profile `https`) |
| API base (http) | `http://localhost:5264/api` (profile `http`) |
| Swagger | `https://localhost:7154/swagger` (chỉ Development) |
| Frontend | `http://localhost:4200` |
| CORS cho phép | `http://localhost:4200`, `https://localhost:4200` (KHÔNG có `127.0.0.1`) |
| DB | Supabase PostgreSQL (hoặc PostgreSQL cục bộ dùng-rồi-bỏ cho test cô lập) |
| Môi trường | `ASPNETCORE_ENVIRONMENT=Development` |

Chi tiết dựng: `03-environment-setup.md`.

## 5. Dữ liệu & tài khoản test

8 tài khoản phủ các role `admin/director/manager/employee/watcher` + 1 user bị khóa, 2 phòng ban (IT/HR) để test cross-scope. Chi tiết (email/mật khẩu/role/scope) + SQL seed: `01-test-accounts.md` và `scripts/setup-test-accounts.sql`.

## 6. Entry criteria

- Backend build & chạy được ở Development; `GET /api/health/database` = `Healthy`; `POST /api/dev/migrate` báo `last=0006, pending=[]`.
- Frontend build & chạy (`npm start`).
- Tài khoản test đã tạo và gán role/scope; dữ liệu mẫu đã seed.
- API collection import được, smoke script login thành công tối thiểu tài khoản admin.

## 7. Exit criteria

- 100% test case In-scope ở mức **P1 (Critical/High)** đã chạy; ≥ 95% Pass.
- 0 defect Blocker/Critical còn mở; mọi defect High có workaround hoặc lịch sửa.
- Toàn bộ ca RBAC/IDOR/confidential (TC-SEC) Pass.
- Evidence đầy đủ cho mọi test case đã chạy; traceability cập nhật.

## 8. Mức ưu tiên & độ nặng lỗi

- **Priority test**: P1 (bắt buộc: auth, RBAC, task lifecycle, subtask integrity, list contract), P2 (dept/IDR/project), P3 (UI phụ, edge hiếm).
- **Severity defect**: Blocker (chặn test) › Critical (mất dữ liệu / rò rỉ quyền) › Major (sai chức năng) › Minor (lệch nhỏ) › Trivial (chữ/UX).

## 9. Rủi ro & giả định

| Rủi ro | Ảnh hưởng | Giảm thiểu |
| --- | --- | --- |
| Không có quyền tạo user trên Supabase Auth | Không login được bằng mật khẩu thật | Dùng `Auth:AllowProfilePasswordBypass=true` trên DB local dùng-rồi-bỏ (xem 01) |
| Chứng chỉ https localhost tự ký | Client chặn TLS | `-SkipCertificateCheck` (pwsh) / dùng profile http |
| CORS chỉ nhận `localhost`, không `127.0.0.1` | FE gọi lỗi | Truy cập FE qua `localhost:4200` |
| RLS/trigger chỉ kiểm cục bộ, chưa phủ hosted | Khác biệt trên Supabase thật | Ghi rõ là giới hạn; không kết luận quá mức |
| Test trên DB thật có thể tạo rác | Bẩn dữ liệu | Ưu tiên DB dùng-rồi-bỏ; nếu dùng DB thật, dùng tiền tố `QA-` và dọn sau |

## 10. Sản phẩm bàn giao

Bộ test case, API collection, smoke script, SQL seed, và **evidence theo run** trong `evidence/runs/`, kèm phiếu lỗi trong `defects/` và báo cáo tổng kết cuối đợt.

## Kiểm soát dữ liệu QA trên DB hiện hữu

Trước seed/test, chụp `scripts/baseline-snapshot.sql`. Chạy đọc trước, mutation chỉ trên ID QA trong manifest, dọn theo `scripts/teardown-test-data.sql` và mục 9 của `03-environment-setup.md`. Không xóa theo `CV-*`; archive qua API và giữ audit. Chỉ lock qa.locked, deactivate phòng QA nháp; không đụng task/user/phòng gốc. TC-SEC-09 luôn rollback. Tám tài khoản Supabase Auth hiện chưa được tạo; chưa chạy seed/smoke thật.
