# Full Smoke Evidence 20261022-164400

- BaseUrl: `https://localhost:7154/api`
- PowerShell: 5.1.19041.6456
- Time: 2026-10-22 16:44:17 +07:00
- Login: 8/8
- RBAC probes: PASS 22 / FAIL 0 / SKIP 0
- IDOR/scope probes: PASS 0 / FAIL 0 / SKIP 0 / INFO 0

## Discovery

| Key | Value |
| --- | --- |
| IT deptId | 1 |
| HR deptId | 2 |
| IT task id (code) | 144e16a8-7fba-4afb-8e25-274efa9babc5 (CV-20832bf2e11943d989f7eda52e2e3ce9) |
| HR task id (code) | bc5d736f-22fa-415d-b168-d7b06347cb68 (CV-000002) |
| Confidential task id |  |
| admin task count | 5 |

## Login per account

| Account | Email | Status | Expected | Role | Result |
| --- | --- | :-: | :-: | --- | :-: |
| admin | qa.admin@etms.local | 200 | 200 | admin | PASS |
| director | qa.director@etms.local | 200 | 200 | director | PASS |
| mgrIt | qa.manager.it@etms.local | 200 | 200 | manager | PASS |
| mgrHr | qa.manager.hr@etms.local | 200 | 200 | manager | PASS |
| empIt | qa.employee.it@etms.local | 200 | 200 | employee | PASS |
| empHr | qa.employee.hr@etms.local | 200 | 200 | employee | PASS |
| watcher | qa.watcher@etms.local | 200 | 200 | watcher | PASS |
| locked | qa.locked@etms.local | 401 | 401 |  | PASS |

## RBAC probes

| Case | Account | Method | Path | Status | Expected | Result |
| --- | --- | :-: | --- | :-: | :-: | :-: |
| no-token GET /tasks |  | GET | `/tasks` | 401 | 401 | PASS |
| no-token GET /users |  | GET | `/users` | 401 | 401 | PASS |
| admin GET /me | admin | GET | `/auth/me` | 200 | 200 | PASS |
| admin GET /tasks | admin | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| mgrIt GET /tasks | mgrIt | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| empIt GET /tasks | empIt | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| watcher GET /tasks | watcher | GET | `/tasks?page=1&pageSize=25` | 200 | 200 | PASS |
| mgrIt pageSize=101 ->400 | mgrIt | GET | `/tasks?pageSize=101` | 400 | 400 | PASS |
| mgrIt POST /tasks allowed | mgrIt | POST | `/tasks` | 201 | 200|201|400|409 | PASS |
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

## IDOR / scope / confidential probes

| Case | Account | Method | Path | Status | Expected | Result | Detail |
| --- | --- | :-: | --- | :-: | :-: | :-: | --- |

> INFO rows (in-scope confidential access) are observations, not pass/fail: they reveal whether confidential tasks are concealed from in-scope manager/employee. A cross-department actor (mgrHr/empHr) returning 200 on any task would be a real leak (FAIL).