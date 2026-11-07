# Test Accounts — ETMS

Tài khoản chuẩn cho kiểm thử, phủ mọi role trong hệ thống. **Role thật trong DB** (seed migration 0001): `admin, director, manager, employee, watcher`.

> ⚠️ Đây là tài khoản **chỉ dùng cho môi trường test/dev**. Không commit mật khẩu thật của production. Mật khẩu không được công bố trong repository. Sao chép `accounts.example.json` thành `accounts.local.json` (đã ignore), đặt mật khẩu riêng cho môi trường test, hoặc dùng biến `ETMS_QA_<KEY>_PASSWORD`.

## 1. Danh sách tài khoản

| # | Email (login) | Mật khẩu | Role | Phòng ban (profile) | Department scope | Mục đích test |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | `qa.admin@etms.local` | `<configured-locally>` | **admin** | IT | (toàn hệ thống) | Toàn quyền; quản trị user/department; last-admin invariant |
| 2 | `qa.director@etms.local` | `<configured-locally>` | **director** | IT | (toàn công ty) | ElevatedDataReader; xem mọi task/report; KHÔNG có `task.reopen`/`task.override_subtask_due_date`/`ai.configure` |
| 3 | `qa.manager.it@etms.local` | `<configured-locally>` | **manager** | IT | **IT** | Quản lý trong scope IT; không thấy dữ liệu HR |
| 4 | `qa.manager.hr@etms.local` | `<configured-locally>` | **manager** | HR | **HR** | Cross-scope: không thấy/không sửa task IT (IDOR âm) |
| 5 | `qa.employee.it@etms.local` | `<configured-locally>` | **employee** | IT | (chỉ bản thân) | Không có `task.assign`/`task.close`; chỉ self/related |
| 6 | `qa.employee.hr@etms.local` | `<configured-locally>` | **employee** | HR | (chỉ bản thân) | Actor/đối tượng IDOR cross-department |
| 7 | `qa.watcher@etms.local` | `<configured-locally>` | **watcher** | IT | (chỉ bản thân) | Gần như chỉ đọc: `task.view`, `comment.create`; KHÔNG `task.create/update` |
| 8 | `qa.locked@etms.local` | `<configured-locally>` | **employee** | IT | (chỉ bản thân) | `is_active=false` → login phải bị từ chối; test khóa + vô hiệu session |

UUID cố định dùng cho đường seed-local (mục 3B) — để script tái lập được:

| # | Email | profile UUID |
| --- | --- | --- |
| 1 | qa.admin@etms.local | `11111111-1111-1111-1111-111111111111` |
| 2 | qa.director@etms.local | `22222222-2222-2222-2222-222222222222` |
| 3 | qa.manager.it@etms.local | `33333333-3333-3333-3333-333333333333` |
| 4 | qa.manager.hr@etms.local | `44444444-4444-4444-4444-444444444444` |
| 5 | qa.employee.it@etms.local | `55555555-5555-5555-5555-555555555555` |
| 6 | qa.employee.hr@etms.local | `66666666-6666-6666-6666-666666666666` |
| 7 | qa.watcher@etms.local | `77777777-7777-7777-7777-777777777777` |
| 8 | qa.locked@etms.local | `88888888-8888-8888-8888-888888888888` |

## 2. Quyền theo role (tóm tắt từ seed `role_permissions`)

| Permission | admin | director | manager | employee | watcher |
| --- | :-: | :-: | :-: | :-: | :-: |
| dashboard.view.personal | ✔ | ✔ | ✔ | ✔ | ✔ |
| dashboard.view.department | ✔ | ✔ | ✔ | ✖ | ✖ |
| project.create | ✔ | ✔ | ✔ | ✖ | ✖ |
| task.view | ✔ | ✔ | ✔ | ✔ | ✔ |
| task.create | ✔ | ✔ | ✔ | ✔ | ✖ |
| task.update | ✔ | ✔ | ✔ | ✔ | ✖ |
| task.assign | ✔ | ✔ | ✔ | ✖ | ✖ |
| task.close | ✔ | ✔ | ✔ | ✖ | ✖ |
| task.reopen | ✔ | ✖ | ✖ | ✖ | ✖ |
| task.override_subtask_due_date | ✔ | ✖ | ✖ | ✖ | ✖ |
| comment.create | ✔ | ✔ | ✔ | ✔ | ✔ |
| notification.view | ✔ | ✔ | ✔ | ✔ | ✔ |
| audit.view | ✔ | ✔ | ✔ | ✖ | ✖ |
| report.export | ✔ | ✔ | ✔ | ✖ | ✖ |
| ai.task_draft / ai.summary / ai.risk | ✔ | ✔ | ✔ | ✔(trừ draft/risk ở watcher) | watcher: chỉ ai.summary |
| ai.configure | ✔ | ✖ | ✖ | ✖ | ✖ |

> `task.archive` (migration 0005) mặc định cấp cho **admin**. `task.close/reopen` được seed cho permission nhưng ở tầng HTTP, endpoint `status` chỉ yêu cầu policy `TaskUpdate`; quy tắc close/reopen tinh hơn được kiểm trong handler/domain. Xem `02-rbac-permission-matrix.md`.

> Lưu ý nhất quán code: `RoleCodes.cs` có hằng `ExternalPartner="external_partner"` nhưng **seed DB không tạo role này** (DB có `watcher`). Dùng đúng role seed ở trên.

## 3. Cách cấp tài khoản

Do `public.profiles.id` tham chiếu `auth.users(id)`, không thể tạo profile nếu chưa có user trong Supabase Auth. Có 2 đường:

### 3A. Đường chuẩn (khuyến nghị cho Supabase thật) — qua Supabase Auth

1. Vào Supabase Dashboard → **Authentication → Users → Add user** (hoặc Admin API), tạo lần lượt 8 email mẫu và mật khẩu riêng bạn cấu hình local. Trên dự án này có trigger tự tạo `public.profiles` khi có auth user.
2. Chạy `scripts/setup-test-accounts.sql` (bản dùng email-lookup): nó **UPDATE** profile (full_name, department_id theo mã phòng ban, is_active) và **INSERT** `user_roles` + `user_department_scopes` theo email. Không đụng `auth.users`.
3. Riêng tài khoản #8 `qa.locked`: sau khi seed, chạy khối "LOCK" trong script để đặt `is_active=false`.
4. Login thật bằng email + mật khẩu (API gọi Supabase Auth với `grant_type=password`).

### 3B. Đường nhanh cho local/dev (DB dùng-rồi-bỏ) — bỏ qua mật khẩu

Cấu hình local được chọn: nếu cấu hình `Supabase:Url`/`AnonKey` rỗng **và** `Auth:AllowProfilePasswordBypass=true`, API nạp user theo email/`employee_code` **không kiểm mật khẩu** (xem `JwtAuthService.LoginAsync`). Khi đó:

1. Đặt user-secret / env: `Auth:AllowProfilePasswordBypass=true`, để trống `Supabase:Url` & `Supabase:AnonKey`.
2. Vì vẫn vướng FK `profiles → auth.users`, chạy riêng khối "LOCAL AUTH SHIM" trong `setup-test-accounts.sql` (chỉ chạy trên DB test!) để insert `auth.users` với 8 UUID cố định ở mục 1, rồi insert profiles + roles + scopes.
3. Login: POST `/api/auth/login` với email bất kỳ ở trên, **mật khẩu để giá trị nào cũng được** (bypass bỏ qua kiểm mật khẩu). Không dùng bypass khi kiểm chứng xác thực mật khẩu thật.

> ⚠️ Không bật `AllowProfilePasswordBypass` và không insert trực tiếp `auth.users` trên môi trường thật/production. Đường 3B chỉ cho DB dùng-rồi-bỏ.

## 4. Kiểm tra nhanh sau khi cấp

```http
POST {{baseUrl}}/auth/login
Content-Type: application/json

{ "email": "qa.admin@etms.local", "password": "<configured-locally>" }
```
Kỳ vọng `200` + `accessToken` + `user.role` chứa `admin`. Lặp cho từng tài khoản; `qa.locked` phải trả `401`.

> Đối chiếu code: `LoginAsync` còn thử fallback theo email khi Supabase trả về không có user mà bypass đang bật. Vì vậy khi kiểm thử Supabase Auth thật phải đặt `Auth:AllowProfilePasswordBypass=false`; việc đã cấu hình Supabase không tự vô hiệu hóa bypass.

Seed chính chạy trong transaction và yêu cầu đủ tám profile; đường local phải chạy riêng block shim trước, sau đó chạy file seed đầy đủ.
