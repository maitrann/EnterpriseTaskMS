# RBAC / Endpoint Authorization Matrix — ETMS

Nguồn: `Program.cs` (policy), các Controller (`[Authorize(Policy=...)]`), seed `role_permissions` (migration 0001), và kiểm tra scope/confidential trong handler/SQL.

## 1. Policy → yêu cầu

| Policy | Yêu cầu |
| --- | --- |
| `AuthenticatedUser` | Đã đăng nhập (JWT hợp lệ, session còn hiệu lực) |
| `AdminOnly` | Role `admin` |
| `ElevatedDataReader` | Role `admin` hoặc `director` |
| `DepartmentDataReader` | Role `admin`, `director` hoặc `manager` |
| `TaskCreate` | Permission `task.create` |
| `TaskUpdate` | Permission `task.update` |
| `TaskAssign` | Permission `task.assign` |
| `CommentCreate` | Permission `comment.create` |

Ghi chú: 401 = chưa đăng nhập/session hết hiệu lực; 403 = đăng nhập nhưng thiếu quyền; 404 = tài nguyên không tồn tại **hoặc bị che giấu** (ngoài scope / confidential).

## 2. Endpoint → policy (tầng HTTP)

| Method & Route | Policy HTTP | Kiểm tra thêm trong handler |
| --- | --- | --- |
| POST `/api/auth/login` | AllowAnonymous + rate limit `AuthLogin` (10/phút/IP) | user active |
| POST `/api/auth/refresh` | AllowAnonymous + `AuthLogin` | token hợp lệ/chưa thu hồi/chưa hết hạn, user active |
| POST `/api/auth/logout` | AllowAnonymous + `AuthLogin` | thu hồi cả family |
| GET `/api/auth/me` | AuthenticatedUser | — |
| GET `/api/tasks` | AuthenticatedUser | scope/confidential/archive trong SQL trước phân trang |
| GET `/api/tasks/{id}` | AuthenticatedUser | không truy cập được → **404** (che giấu) |
| GET `/api/tasks/activities` | AuthenticatedUser | scope theo taskId |
| GET `/api/tasks/form-options` | AuthenticatedUser | scope |
| POST `/api/tasks` | **TaskCreate** + `ApiMutation` | scope phòng ban/dự án; gán người cần `task.assign` |
| PUT `/api/tasks/{id}` | **TaskUpdate** + `ApiMutation` | resource scope; `expectedRevision` lệch → 409; parent cycle → 409 |
| POST `/api/tasks/{id}/status` | **TaskUpdate** + `ApiMutation` | transition hợp lệ; close/reopen theo workflow + quyền close/reopen |
| POST `/api/tasks/{id}/assignee` | **TaskAssign** + `ApiMutation` | người nhận active + trong scope |
| POST `/api/tasks/{id}/duplicate` | **TaskCreate** + `ApiMutation` | quyền xem nguồn; giữ người cần `task.assign` |
| POST `/api/tasks/{id}/archive` | AuthenticatedUser (chỉ) | **permission `task.archive`** kiểm trong lệnh (mặc định chỉ admin); cha còn task con hoạt động → 409 |
| PUT `/api/tasks/{id}/progress-mode` | **TaskUpdate** + `ApiMutation` | `expectedRevision` lệch → 409 |
| POST `/api/tasks/{id}/comments` | **CommentCreate** + `ApiMutation` | task access |
| POST `/api/tasks/{id}/extension-requests` | AuthenticatedUser + `ApiMutation` | task access |
| POST `/api/tasks/{id}/extension-requests/{rid}/review` | **TaskUpdate** + `ApiMutation` | task access |
| POST `/api/tasks/{id}/subtasks` | **TaskUpdate** + `ApiMutation` | task access; hạn ≤ hạn cha (trừ override) |
| PUT `/api/tasks/{id}/subtasks/{sid}` | **TaskUpdate** + `ApiMutation` | subtask thuộc đúng task; progress/done nhất quán |
| DELETE `/api/tasks/{id}/subtasks/{sid}` | **TaskUpdate** + `ApiMutation` | subtask thuộc đúng task |
| GET `/api/projects` | AuthenticatedUser | scope trước phân trang |
| GET `/api/departments/cards` | AuthenticatedUser | theo scope user |
| GET `/api/departments/options` | AuthenticatedUser | — |
| GET `/api/departments` | **AdminOnly** | — |
| GET `/api/departments/tree` | **AdminOnly** | — |
| POST `/api/departments` | **AdminOnly** + `ApiMutation` | duplicate code/name → 409 |
| PUT `/api/departments/{id}` | **AdminOnly** + `ApiMutation` | self-parent/cycle → 409 |
| PUT `/api/departments/{id}/manager` | **AdminOnly** + `ApiMutation` | manager active |
| POST `/api/departments/{id}/deactivate` | **AdminOnly** + `ApiMutation` | active tasks/children → 409 |
| GET `/api/inter-department-requests` | AuthenticatedUser | scope trước phân trang |
| GET `/api/inter-department-requests/*-options`, `/sla-policies` | AuthenticatedUser | — |
| POST `/api/inter-department-requests` | AuthenticatedUser + `ApiMutation` | scope |
| POST `/api/inter-department-requests/{id}/acknowledge|assign-owner|status|messages|close` | AuthenticatedUser + `ApiMutation` | scope + trạng thái hợp lệ (InvalidState → 409) |
| GET `/api/users`, `/api/users/{id}` | **AdminOnly** | — |
| POST `/api/users/{id}/lock|unlock` | **AdminOnly** + `ApiMutation` | self-lock → 409, last-admin → 409 |
| POST/DELETE `/api/users/{id}/roles`, `/department-scopes` | **AdminOnly** + `ApiMutation` | role/dept tồn tại |
| GET `/api/roles`, `/api/roles/permissions` | **AdminOnly** | — |
| GET `/api/health/database` | AllowAnonymous | — |
| POST `/api/dev/migrate`, `/api/dev/seed` | Chỉ `Development`; ngoài Dev → 404 | seed là no-op |

## 3. Ma trận kỳ vọng Role × Endpoint (mẫu rút gọn cho TC-SEC)

Giá trị = HTTP status kỳ vọng khi gọi với tài nguyên **thuộc scope hợp lệ** của chính role (trừ cột ghi chú).

| Endpoint | admin | director | manager(IT) | employee(IT) | watcher | chưa login |
| --- | :-: | :-: | :-: | :-: | :-: | :-: |
| GET /tasks | 200 | 200 | 200 (chỉ IT) | 200 (self/related) | 200 | 401 |
| POST /tasks | 200/201 | 200/201 | 200/201 | 200/201 | **403** | 401 |
| PUT /tasks/{id} | 204 | 204 | 204 | 204 | **403** | 401 |
| POST /tasks/{id}/assignee | 204 | 204 | 204 | **403** | **403** | 401 |
| POST /tasks/{id}/archive | 204 | **403** | **403** | **403** | **403** | 401 |
| POST /tasks/{id}/comments | 200 | 200 | 200 | 200 | 200 | 401 |
| GET /users | 200 | **403** | **403** | **403** | **403** | 401 |
| POST /departments | 201 | **403** | **403** | **403** | **403** | 401 |
| GET /departments (admin list) | 200 | **403** | **403** | **403** | **403** | 401 |
| GET /projects | 200 | 200 | 200 | 200 | 200 | 401 |
| GET /inter-department-requests | 200 | 200 | 200 | 200 | 200 | 401 |

Ma trận IDOR (tài nguyên **ngoài scope**): ví dụ `qa.manager.hr` GET/PUT một task thuộc IT → kỳ vọng **404** (che giấu) cho GET-by-id; list không trả task IT. `qa.employee.hr` thao tác task IT của người khác → **404/403**. Task `is_confidential=true` ngoài vai trò liên quan → **404**.

> Dùng ma trận này làm "oracle" cho `scripts/Invoke-ApiSmoke.ps1` và cho TC-SEC.
