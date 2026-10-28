# QA Kit — Enterprise Task Management System (ETMS)

Bộ công cụ kiểm thử cấp độ "Senior QA/QC" cho ETMS. Thư mục này **độc lập**, không sửa code sản phẩm; mọi thứ ở đây phục vụ việc lập kế hoạch, thực thi và lưu **bằng chứng (evidence)** test thủ công + bán tự động cho backend API và luồng nghiệp vụ.

> Phiên bản baseline của sản phẩm tại thời điểm lập kit: đã hoàn thành P0 → P1-06 (xem `../docs/progress/`). Các tính năng P2–P5 (file upload, realtime/notification, jobs, report/export, AI) **chưa chạy runtime** → được đánh dấu *N/A – Not Implemented* trong test case, không tính là FAIL.

## Thư mục

| Đường dẫn | Nội dung |
| --- | --- |
| `00-master-test-plan.md` | Kế hoạch test tổng (phạm vi, chiến lược, môi trường, rủi ro, entry/exit criteria, lịch) |
| `01-test-accounts.md` | **Danh sách tài khoản test theo từng role (email + mật khẩu + role + phòng ban + scope)** và cách cấp |
| `02-rbac-permission-matrix.md` | Ma trận Role × Permission và Endpoint × Policy (kỳ vọng 200/401/403/404) |
| `03-environment-setup.md` | Cách dựng môi trường chạy test (backend, frontend, DB, config) |
| `04-traceability-matrix.md` | Map Test Case → SRS/roadmap để truy vết độ phủ |
| `test-cases/` | Bộ test case API chi tiết theo module (AUTH, TASK, SUBTASK, LIST, USER-ADMIN, DEPT, IDR, SEC) |
| `test-cases/ui/` | Bộ test case **UI/E2E** chạy thủ công trên trình duyệt, có checklist tick, kết quả mong đợi theo giao diện thật (8 màn hình) |
| `test-cases/TC-BOUNDARY.md` | Bộ ca **biên (BVA)** theo đúng ràng buộc code; tự động qua `scripts/Run-Boundary.ps1` |
| `automation/` | Gói **hand-off cho Antigravity/Playwright**: `ANTIGRAVITY-BRIEF.md` (ngữ cảnh + prompt), `SELECTORS.md` (nhãn/selector/auth/bẫy thật), `playwright/` (config + fixture auth + spec mẫu) |
| `api/` | Collection gọi API: `EnterpriseTaskMS.http` (VS Code REST Client) + Postman collection/environment |
| `scripts/` | `setup-test-accounts.sql` (seed role/scope + dữ liệu mẫu), `teardown-test-data.sql` (dọn dữ liệu QA sau test), `Invoke-ApiSmoke.ps1` (smoke RBAC tự động → evidence), `Get-AuthToken.ps1` |
| `evidence/` | Nơi lưu bằng chứng: `templates/` (mẫu run + bug), `runs/` (kết quả theo ngày) |
| `defects/` | Phiếu lỗi được tạo khi có FAIL |

## Quy trình chạy nhanh (happy path)

1. Dựng môi trường theo `03-environment-setup.md` (backend chạy ở `https://localhost:7154`, Development).
2. Tạo tài khoản test theo `01-test-accounts.md` (qua Supabase Auth, hoặc bật `Auth:AllowProfilePasswordBypass` cho local) rồi chạy `scripts/setup-test-accounts.sql` để gán role/scope + dữ liệu mẫu.
3. Smoke tự động:
   ```powershell
   pwsh ./scripts/Invoke-ApiSmoke.ps1 -BaseUrl https://localhost:7154/api
   ```
   Kết quả + evidence ghi vào `evidence/runs/<timestamp>/`.
4. Test thủ công theo `test-cases/`, chụp màn hình/log, điền vào `evidence/templates/manual-test-run.md` (copy sang `evidence/runs/<ngày>/`).
5. Mỗi FAIL → tạo phiếu lỗi từ `evidence/templates/bug-report.md` trong `defects/`.

## Nguyên tắc ghi evidence (bắt buộc với QA)

Mỗi test case khi thực thi phải lưu tối thiểu: **ID test case, ngày giờ, tài khoản dùng, request (method + URL + body), response (status + body rút gọn), kết quả Pass/Fail, ảnh chụp (nếu UI)**. Không có evidence = coi như chưa test.
