# QA Kit — Enterprise Task Management System (ETMS)

Bộ công cụ kiểm thử cho ETMS. Thư mục này **độc lập**, không sửa code sản phẩm; mọi thứ ở đây phục vụ việc lập kế hoạch, thực thi và lưu **bằng chứng (evidence)** test thủ công + bán tự động cho backend API và luồng nghiệp vụ.

> Bản hiện tại đã có bình luận/nhắc tên và tệp đính kèm task an toàn. Xem `../docs/progress/P2-01.md` và `../docs/progress/P2-02.md`. Realtime, email, jobs, báo cáo/export và AI vẫn là roadmap. Các báo cáo raw và ảnh chạy thật được giữ local, không phát hành cùng source.

## Cấu hình tài khoản local

Sao chép `accounts.example.json` thành `accounts.local.json` và điền mật khẩu riêng của các tài khoản test đã tạo. File local đã được ignore; dữ liệu đang có trên máy không bị xóa. Playwright và PowerShell dùng chung cấu hình này. Có thể ghi đè bằng `ETMS_QA_ACCOUNTS_FILE` hoặc `ETMS_QA_<KEY>_EMAIL` / `ETMS_QA_<KEY>_PASSWORD`, với KEY viết hoa như `ADMIN`, `MGRIT`, `EMPHR`, `WATCHER`.

Không có mật khẩu test mặc định trong bản public. REST Client đọc biến môi trường; Postman dùng `api/postman_environment.example.json`, rồi nhập credential vào một môi trường local riêng. Không export token/mật khẩu vào collection được commit. Những mật khẩu từng xuất hiện trong lịch sử cũ phải được coi là đã lộ và thay trước khi dùng trên môi trường triển khai.


## Thư mục

| Đường dẫn | Nội dung |
| --- | --- |
| `00-master-test-plan.md` | Kế hoạch test tổng (phạm vi, chiến lược, môi trường, rủi ro, entry/exit criteria, lịch) |
| `01-test-accounts.md` | **Danh tính mẫu và cấu hình local theo role/phòng ban/scope** và cách cấp |
| `02-rbac-permission-matrix.md` | Ma trận Role × Permission và Endpoint × Policy (kỳ vọng 200/401/403/404) |
| `03-environment-setup.md` | Cách dựng môi trường chạy test (backend, frontend, DB, config) |
| `04-traceability-matrix.md` | Map Test Case → SRS/roadmap để truy vết độ phủ |
| `test-cases/` | Bộ test case API chi tiết theo module (AUTH, TASK, SUBTASK, LIST, USER-ADMIN, DEPT, IDR, SEC) |
| `test-cases/ui/` | Bộ test case **UI/E2E** chạy thủ công trên trình duyệt, có checklist tick, kết quả mong đợi theo giao diện thật (8 màn hình) |
| `test-cases/TC-BOUNDARY.md` | Bộ ca **biên (BVA)** theo đúng ràng buộc code; tự động qua `scripts/Run-Boundary.ps1` |
| `automation/` | `SELECTORS.md` và `playwright/`: selector, fixture auth và spec có thể tái chạy; brief/báo cáo tác nghiệp giữ local |
| `api/` | Collection gọi API: `EnterpriseTaskMS.http` (VS Code REST Client) + Postman collection/environment |
| `scripts/` | `setup-test-accounts.sql` (seed role/scope + dữ liệu mẫu), `teardown-test-data.sql` (dọn dữ liệu QA sau test), `Invoke-ApiSmoke.ps1` (smoke RBAC tự động → evidence), `Get-AuthToken.ps1` |
| `evidence/` | Nơi lưu bằng chứng: `templates/` (mẫu run + bug), `runs/` (kết quả theo ngày, đã ignore) |
| `defects/` | Phiếu lỗi được tạo khi có FAIL |

## Quy trình chạy nhanh (happy path)

1. Dựng môi trường theo `03-environment-setup.md` (backend chạy ở `https://localhost:7154`, Development).
2. Tạo tài khoản test theo `01-test-accounts.md` (qua Supabase Auth; bypass chỉ dành cho DB test dùng-rồi-bỏ) rồi chạy `scripts/setup-test-accounts.sql` để gán role/scope + dữ liệu mẫu.
3. Smoke tự động:
   ```powershell
   pwsh ./scripts/Invoke-ApiSmoke.ps1 -BaseUrl https://localhost:7154/api
   ```
   Kết quả + evidence ghi vào `evidence/runs/<timestamp>/`.
4. Test thủ công theo `test-cases/`, chụp màn hình/log, điền vào `evidence/templates/manual-test-run.md` (copy sang `evidence/runs/<ngày>/`).
5. Mỗi FAIL → tạo phiếu lỗi từ `evidence/templates/bug-report.md` trong `defects/`.

## Nguyên tắc ghi evidence (bắt buộc với QA)

Mỗi test case khi thực thi phải lưu tối thiểu: **ID test case, ngày giờ, tài khoản dùng, request (method + URL + body), response (status + body rút gọn), kết quả Pass/Fail, ảnh chụp (nếu UI)**. Không có evidence = coi như chưa test.
