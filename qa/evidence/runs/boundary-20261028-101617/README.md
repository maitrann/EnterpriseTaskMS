# Boundary (BVA) Evidence 20261028-101617

- BaseUrl: `https://localhost:7154/api`
- PowerShell: 5.1.19041.6456
- Time: 2026-10-28 10:16:28 +07:00
- Task id dung cho comment/subtask: aed71dd1-a5a3-4519-971d-5a7a11f92383
- Ket qua: PASS 35 / FAIL 0 / SKIP 0 (tong 35)

| ID | Ca | Method | Path | Status | Expected | Mode | Ket qua |
| --- | --- | :-: | --- | :-: | :-: | :-: | :-: |
| TC-BND-01 | pageSize=0 | GET | `/tasks?pageSize=0` | 400 | 400 | exact | PASS |
| TC-BND-02 | pageSize=1 | GET | `/tasks?pageSize=1` | 200 | 200 | exact | PASS |
| TC-BND-03 | pageSize=100 | GET | `/tasks?pageSize=100` | 200 | 200 | exact | PASS |
| TC-BND-04 | pageSize=101 | GET | `/tasks?pageSize=101` | 400 | 400 | exact | PASS |
| TC-BND-05 | page=0 | GET | `/tasks?page=0` | 400 | 400 | exact | PASS |
| TC-BND-06 | page=1 | GET | `/tasks?page=1` | 200 | 200 | exact | PASS |
| TC-BND-07 | page=100000 (deep) | GET | `/tasks?page=100000` | 200 | 200 | exact | PASS |
| TC-BND-08 | search len=200 | GET | `/tasks?search=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa...` | 200 | 200 | exact | PASS |
| TC-BND-09 | search len=201 | GET | `/tasks?search=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa...` | 400 | 400 | exact | PASS |
| TC-BND-10 | statusIds=1&9 | GET | `/tasks?statusIds=1&statusIds=9` | 200 | 200 | exact | PASS |
| TC-BND-11 | statusIds=10 | GET | `/tasks?statusIds=10` | 400 | 400 | exact | PASS |
| TC-BND-13 | sort invalid | GET | `/tasks?sort=zzz` | 400 | 400 | exact | PASS |
| TC-BND-14 | direction invalid | GET | `/tasks?direction=sideways` | 400 | 400 | exact | PASS |
| TC-BND-15 | dueFrom>dueTo | GET | `/tasks?dueFrom=2026-12-31&dueTo=2026-01-01` | 400 | 400 | exact | PASS |
| TC-BND-20 | create title empty | POST | `/tasks` | 400 | 400 | exact | PASS |
| TC-BND-22 | create title 301 | POST | `/tasks` | 400 | 400 | exact | PASS |
| TC-BND-23 | create estHours=-0.01 | POST | `/tasks` | 400 | 400 | exact | PASS |
| TC-BND-24 | create due<start | POST | `/tasks` | 400 | 400 | exact | PASS |
| TC-BND-21 | create title=300 (allowed) | POST | `/tasks` | 201 | 200|201 | exact | PASS |
| TC-BND-31 | update statusId missing | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383` | 400 | 400 | exact | PASS |
| TC-BND-32 | update expectedRevision missing | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383` | 400 | 400 | exact | PASS |
| TC-BND-33 | update progress=-1 | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383` | 400 | 400 | exact | PASS |
| TC-BND-35 | update progress=101 | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383` | 400 | 400 | exact | PASS |
| TC-BND-40 | comment empty | POST | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/comments` | 400 | 400 | exact | PASS |
| TC-BND-42 | comment 10001 | POST | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/comments` | 400 | 400 | exact | PASS |
| TC-BND-50 | subtask title empty | POST | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks` | 400 | 400 | exact | PASS |
| TC-BND-51 | subtask title 301 | POST | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks` | 400 | 400 | exact | PASS |
| TC-BND-52 | subtask progress=-1 | POST | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks` | 400 | 400 | exact | PASS |
| TC-BND-53 | subtask progress=101 | POST | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks` | 400 | 400 | exact | PASS |
| TC-BND-54 | subtask title blank (PUT) | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks/0000...` | 400 | 400 | exact | PASS |
| TC-BND-55 | subtask clearAssignee+assignee | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks/0000...` | 400 | 400 | exact | PASS |
| TC-BND-56 | subtask clearDueDate+dueDate | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks/0000...` | 400 | 400 | exact | PASS |
| TC-BND-57 | subtask progress/done disagree | PUT | `/tasks/aed71dd1-a5a3-4519-971d-5a7a11f92383/subtasks/0000...` | 400 | 400 | exact | PASS |
| TC-BND-62 | route id not guid | GET | `/tasks/abc` | 404 | 404 | exact | PASS |
| TC-BND-61 | login missing fields | POST | `/auth/login` | 400 | 400|401 | exact | PASS |

> Moi ca so status voi danh sach expected (mode exact). Ca invalid ky vong 400 chay o validation nen khong tao/sua du lieu; ca bien tren hop le (BND-21) phai tra 201/200. SKIP = chua co task id de kiem comment/subtask.