# TC-AUTH — Authentication & Session

Base: `{{baseUrl}} = https://localhost:7154/api`. Tài khoản xem `../01-test-accounts.md`.
Mỗi ca ghi evidence: request (method/url/body), response (status + body rút gọn), kết quả.

| ID | Tiêu đề | Ưu tiên | Tiền điều kiện | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- | --- |
| TC-AUTH-01 | Login thành công | P1 | Tài khoản đã cấp | qa.admin | POST `/auth/login` `{email,password}` đúng | 200; có `accessToken`, `refreshToken`, `expiresAt`, `user.role` chứa `admin` |
| TC-AUTH-02 | Login sai mật khẩu | P1 | — | qa.admin | mật khẩu sai (đường Supabase) | 401 `{message:"Invalid email or password."}` *(đường bypass: bỏ qua ca này)* |
| TC-AUTH-03 | Login email không tồn tại | P2 | — | — | `no.such@etms.local` | 401 |
| TC-AUTH-04 | Login tài khoản bị khóa | P1 | #8 `is_active=false` | qa.locked | login đúng thông tin | 401 (user inactive bị chặn) |
| TC-AUTH-05 | GET /me khi đã đăng nhập | P1 | có token | qa.manager.it | GET `/auth/me` + Bearer | 200; trả đúng user, role `manager`, `departmentId` |
| TC-AUTH-06 | GET /me không token | P1 | — | — | GET `/auth/me` không header | 401 |
| TC-AUTH-07 | GET /me token sai chữ ký | P1 | — | — | sửa 1 ký tự trong token | 401 |
| TC-AUTH-08 | Refresh token hợp lệ (xoay vòng) | P1 | có refreshToken | qa.employee.it | POST `/auth/refresh` `{refreshToken}` | 200; trả access+refresh MỚI (token cũ bị thay) |
| TC-AUTH-09 | Tái dùng refresh token đã xoay (replay) | P1 | đã refresh 1 lần ở 08 | qa.employee.it | dùng lại refreshToken CŨ | 401 (đã thu hồi) |
| TC-AUTH-10 | Logout thu hồi family | P1 | có refreshToken còn hiệu lực | qa.employee.hr | POST `/auth/logout` `{refreshToken}` → rồi refresh lại | logout 204; refresh sau đó 401 |
| TC-AUTH-11 | Rate limit login | P2 | — | bất kỳ | gọi `/auth/login` > 10 lần/phút cùng IP | lần vượt ngưỡng trả 429 |
| TC-AUTH-12 | Vô hiệu session khi admin khóa user | P1 | user đang có token hợp lệ | admin khóa qa.watcher | sau khi `/users/{id}/lock`, gọi API bằng token cũ của watcher | 401 (session không còn hợp lệ do profile inactive) |

## Ghi chú thực thi

- Access token mặc định sống 120 phút → TC-AUTH-09/10/12 kiểm trên **refresh/session**, không phải access token hết hạn.
- TC-AUTH-12: bearer validation kiểm lại profile active + role claim hiện tại mỗi request (xem `Program.cs OnTokenValidated`). Lưu ý: access token cũ có thể còn hợp lệ tới khi hết hạn nếu profile/role vẫn thỏa — ghi đúng hành vi quan sát được.
- TC-AUTH-11: ngưỡng 10 request/phút theo IP (policy `AuthLogin`).
