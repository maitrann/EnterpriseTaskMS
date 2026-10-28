# TC-SEC — RBAC / IDOR / Confidential / Hardening

Bộ ca bảo mật bắt buộc Pass trước khi release (exit criteria). Base `{{baseUrl}}`. Xem oracle ở `../02-rbac-permission-matrix.md`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-SEC-01 | Không token → mọi API bảo vệ | P1 | — | gọi `/tasks`, `/users`, `/departments` không Bearer | 401 toàn bộ |
| TC-SEC-02 | watcher không mutate task | P1 | qa.watcher | POST `/tasks`, PUT `/tasks/{id}` | **403** |
| TC-SEC-03 | employee không assign | P1 | qa.employee.it | POST `/tasks/{id}/assignee` | **403** |
| TC-SEC-04 | non-admin không vào user admin | P1 | qa.director, qa.manager.it | GET `/users`, POST `/departments` | **403** (kể cả director) |
| TC-SEC-05 | IDOR đọc task cross-dept | P1 | qa.manager.hr | GET `/tasks/{idIT}` | **404** (che giấu) |
| TC-SEC-06 | IDOR sửa task cross-dept | P1 | qa.employee.hr | PUT `/tasks/{idIT}` | **404/403** |
| TC-SEC-07 | Task confidential bị che | P1 | qa.employee.it (không liên quan) | GET `/tasks/{idConfidential}` | **404** |
| TC-SEC-08 | COUNT không lộ ngoài scope | P1 | qa.manager.hr | GET `/tasks` total | total không gồm task IT/confidential |
| TC-SEC-09 | Chặn DELETE task ở DB | P1 | (SQL role authenticated) | chạy probe trong transaction **ROLLBACK** (xem dưới) | `permission denied for table tasks`; không commit gì |
| TC-SEC-10 | archive chỉ admin | P1 | qa.director, qa.manager.it | POST `/tasks/{id}/archive` | **403** (thiếu task.archive) |
| TC-SEC-11 | reopen chỉ admin | P2 | qa.manager.it | reopen task closed | bị chặn (chỉ admin task.reopen) |
| TC-SEC-12 | Token sau khi đổi role | P2 | qa.admin đổi role của qa.employee.it | gọi API bằng token cũ sau khi đổi role/khóa | quyền phản ánh theo validation session (ghi hành vi quan sát) |

## Hướng dẫn & oracle

- **404 vs 403**: tài nguyên ngoài scope/confidential → **404** (che giấu sự tồn tại) cho GET-by-id; thiếu quyền hành động trên tài nguyên nhìn thấy → **403**. Ghi đúng mã nhận được.
- **TC-SEC-08** là ca chống rò rỉ qua `total` — rất quan trọng cho P1-05.
- **TC-SEC-09** — trên Supabase thật KHÔNG chạy `DELETE` trần. Chạy trong transaction có `ROLLBACK` để chứng minh quyền bị chặn mà không ghi gì:
  ```sql
  BEGIN;
  SET LOCAL ROLE authenticated;               -- mô phỏng vai trò app (không phải postgres)
  -- Kỳ vọng dòng dưới NÉM lỗi: permission denied for table tasks
  DELETE FROM public.tasks WHERE code = 'QA-IT-001';
  ROLLBACK;                                    -- hoàn tác mọi thứ dù có/không lỗi
  ```
  Oracle: lệnh DELETE trả lỗi `permission denied`. Nếu (bất thường) không lỗi, `ROLLBACK` vẫn đảm bảo không mất dữ liệu — và đó là một **defect Critical**. Role authenticated đã bị thu hồi DELETE từ migration 0005.
- Mỗi FAIL bảo mật là **Critical/Blocker** → tạo phiếu lỗi ngay.
