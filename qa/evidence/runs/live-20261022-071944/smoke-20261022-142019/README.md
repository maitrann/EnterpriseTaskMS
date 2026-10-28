# Smoke RBAC Evidence — 20261022-142019

- BaseUrl: `https://localhost:7154/api`
- Thời điểm: 2026-10-22 14:20:36 +07:00
- Login pass: **8/8**
- Probe: **PASS 22 / FAIL 0 / SKIP 0** (tổng 22)

## Đăng nhập theo tài khoản

| Account | Email | Status | Expected | Role | Kết quả |
| --- | --- | :-: | :-: | --- | :-: |
| admin | qa.admin@etms.local | 200 | 200 | admin | PASS |
| director | qa.director@etms.local | 200 | 200 | director | PASS |
| mgrIt | qa.manager.it@etms.local | 200 | 200 | manager | PASS |
| mgrHr | qa.manager.hr@etms.local | 200 | 200 | manager | PASS |
| empIt | qa.employee.it@etms.local | 200 | 200 | employee | PASS |
| empHr | qa.employee.hr@etms.local | 200 | 200 | employee | PASS |
| watcher | qa.watcher@etms.local | 200 | 200 | watcher | PASS |
| locked | qa.locked@etms.local | 401 | 401 |  | PASS |

## Probe phân quyền

| Ca | Account | Method | Path | Status | Expected | Kết quả |
| --- | --- | :-: | --- | :-: | :-: | :-: |
| no-token GET /tasks |  | GET | `/tasks` | 401 | 401 | PASS |
| no-token GET /users |  | GET | `/users` | 401 | 401 | PASS |
| admin GET /me | admin | GET | `/auth/me` | 200 | 200 | PASS |
| admin GET /tasks | admin | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| mgrIt GET /tasks | mgrIt | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| empIt GET /tasks | empIt | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| watcher GET /tasks | watcher | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| mgrIt pageSize=101 ->400 | mgrIt | GET | `/tasks?pageSize=101` | 400 | 400 | PASS |
| mgrIt POST /tasks (allowed) | mgrIt | POST | `/tasks` | 201 | 200|201|400|409 | PASS |
| watcher POST /tasks ->403 | watcher | POST | `/tasks` | 403 | 403 | PASS |
| admin GET /users | admin | GET | `/users?page=1&pageSize=10` | 200 | 200 | PASS |
| director GET /users ->403 | director | GET | `/users` | 403 | 403 | PASS |
| mgrIt GET /users ->403 | mgrIt | GET | `/users` | 403 | 403 | PASS |
| admin GET /roles | admin | GET | `/roles` | 200 | 200 | PASS |
| empIt GET /roles ->403 | empIt | GET | `/roles` | 403 | 403 | PASS |
| admin GET /departments | admin | GET | `/departments` | 200 | 200 | PASS |
| mgrIt GET /departments ->403 | mgrIt | GET | `/departments` | 403 | 403 | PASS |
| mgrIt POST /departments ->403 | mgrIt | POST | `/departments` | 403 | 403 | PASS |
| empIt GET /departments/cards | empIt | GET | `/departments/cards` | 200 | 200 | PASS |
| mgrIt GET /projects | mgrIt | GET | `/projects?page=1` | 200 | 200 | PASS |
| empHr GET /inter-dept-req | empHr | GET | `/inter-department-requests?page=1` | 200 | 200 | PASS |
| anon GET /health/database |  | GET | `/health/database` | 200 | 200 | PASS |

> Ghi chú: mode 'allowed' chỉ chấp nhận mã trong expected; không chứng minh chức năng tạo task thành công. Lỗi kết nối, 5xx và mã ngoài danh sách luôn FAIL.
