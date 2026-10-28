# TC-USR — User & Role Administration (Admin-only, P1-02)

Mọi endpoint `/api/users` và `/api/roles` yêu cầu policy `AdminOnly`. Base `{{baseUrl}}`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-USR-01 | List user phân trang | P1 | qa.admin | GET `/users?page=1&pageSize=25` | 200; `PagedResult` user |
| TC-USR-02 | Non-admin bị chặn | P1 | qa.manager.it | GET `/users` | **403** |
| TC-USR-03 | Chi tiết user | P2 | qa.admin | GET `/users/{id}` | 200; roles + scopes |
| TC-USR-04 | Khóa user | P1 | qa.admin | POST `/users/{idWatcher}/lock` | 204; user `is_active=false` |
| TC-USR-05 | Mở khóa user | P1 | qa.admin | POST `/users/{idWatcher}/unlock` | 204; active lại |
| TC-USR-06 | Admin tự khóa mình | P1 | qa.admin | POST `/users/{selfAdmin}/lock` | **409** SelfLockDenied |
| TC-USR-07 | Khóa admin cuối cùng | P1 | qa.admin | khóa admin khi chỉ còn 1 admin active | **409** LastAdminDenied |
| TC-USR-08 | Gán role | P1 | qa.admin | POST `/users/{id}/roles` `{roleId}` | 204; user có role mới |
| TC-USR-09 | Gỡ role | P2 | qa.admin | DELETE `/users/{id}/roles/{roleId}` | 204 |
| TC-USR-10 | Gán/gỡ department scope | P1 | qa.admin | POST/DELETE `/users/{id}/department-scopes` | 204; scope đổi; verify bằng list task của user đó |

## Oracle & ghi chú

- **Last-admin (TC-USR-07)**: đảm bảo môi trường chỉ còn 1 admin active trước khi test; không khóa/đổi role được admin cuối.
- **Session invalidation sau khóa**: nối với TC-AUTH-12 — sau lock, token cũ của user bị chặn.
- **roleId** lấy từ GET `/roles` (bigint). **departmentId** lấy từ `/departments` (bigint; IT/HR/ACC/MKT).
- Phân trang user là server-side; so sánh với department admin (local) để ghi đúng hành vi.
