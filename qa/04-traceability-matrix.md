# Traceability Matrix — Test Case ↔ SRS/Roadmap

Truy vết độ phủ: mỗi nhóm test case ánh xạ tới mã SRS và work-item roadmap (`../docs/audit/`). Trạng thái tính năng lấy từ `../docs/progress/`.

> Bản public giữ kết quả tóm tắt và source kiểm thử. Báo cáo nghiệm thu chi tiết, ảnh và response dump được lưu local trong các đường dẫn đã ignore.

## Kết quả thực thi — 2026-10-23 (Supabase thật trong môi trường kiểm thử đã cấu hình, Windows PowerShell 5.1)

Bán tự động qua `scripts/Invoke-ApiSmoke.ps1` và runner lịch sử nội bộ. Các đường dẫn evidence dưới đây là lưu trữ local, không nằm trong bản public:
- `evidence/runs/smoke-20261022-155822/` — Login **8/8**, RBAC **22/22 PASS**.
- `evidence/runs/full-20261023-104738/` (run cuối) — Login **8/8**, RBAC **22/22**, IDOR/scope/confidential **11/11 PASS, 0 FAIL**.

Các ca đã được kiểm chứng tự động (PASS trên hệ thống thật):

| Test case | Nội dung xác minh | Kết quả | Run |
| --- | --- | :-: | --- |
| TC-AUTH-01 | Login 7 role active → 200, role claim đúng | ✅ PASS | full-20261023-104738 |
| TC-AUTH-04 | `qa.locked` login → 401 | ✅ PASS | full-20261023-104738 |
| TC-AUTH-05/06 | `GET /me` có token → 200; không token → 401 | ✅ PASS | full-20261023-104738 |
| TC-SEC-01 | Không token gọi API bảo vệ → 401 | ✅ PASS | full-20261023-104738 |
| TC-SEC-02 | watcher `POST /tasks` → 403 | ✅ PASS | full-20261023-104738 |
| TC-SEC-04 | non-admin (kể cả director) vào `/users`,`/roles`,`/departments` → 403 | ✅ PASS | full-20261023-104738 |
| TC-SEC-05 | IDOR đọc task cross-dept (mgrHr/empHr → IT) → 404 | ✅ PASS | full-20261023-104738 |
| TC-SEC-06 | IDOR ghi task cross-dept (empHr PUT IT, body hợp lệ) → 403 | ✅ PASS | full-20261023-104738 |
| TC-SEC-07 | Confidential che với người không liên quan (empHr/empIt/mgrHr → 404); admin/creator → 200 | ✅ PASS | full-20261023-104738 |
| TC-SEC-08 | COUNT/list không lộ task ngoài scope (leak=0 cả hai chiều) | ✅ PASS | full-20261023-104738 |
| TC-TASK-05 | watcher không tạo được task → 403 | ✅ PASS | full-20261023-104738 |
| TC-TASK-20 (phần che) | Task đã archive bị che với **mọi** actor kể cả admin → 404 | ✅ PASS (quan sát) | full-20261023-103744 |
| TC-LIST-01 | Envelope `{items,total,page,pageSize}` | ✅ PASS | full-20261023-104738 |
| TC-LIST-03 | `pageSize=101` → 400 | ✅ PASS | full-20261023-104738 |
| TC-LIST-10 | Scope nằm trong COUNT/list (không rò rỉ cross-dept) | ✅ PASS | full-20261023-104738 |

Luật truy cập đã đối chiếu nguồn (`PostgresTaskQueries.ScopeSql` + `can_access_task` 0005): admin/director thấy mọi task non-archived; người khác cần quan hệ (creator/reporter/assignee) hoặc manager-scope, **và** confidential chỉ mở cho admin/director/creator/reporter/assignee; task archived bị che với tất cả.

**Chưa chạy tự động (để test thủ công theo test case):** TC-AUTH-08..12 (refresh/logout/rate-limit/session-invalidation), TC-TASK-09/10 (revision/409), TC-TASK-12..19 (status workflow, assignee, duplicate), toàn bộ TC-SUBTASK, TC-USR-04..10 (lock/role/scope mutation), TC-DEP mutation, TC-IDR mutation, TC-LIST-05..08 (search/filter/sort sâu). Các ca "phá" (archive/lock/deactivate) vẫn nên chạy tay, chỉ chạm dữ liệu QA.

**Lưu ý dọn dữ liệu:** mỗi lần chạy smoke/full tạo 1 task `SMOKE-create`, boundary tạo 1 task `SMOKE-BND` (title 300 ký tự), và `QA-IT-CONF-001` hiện đã un-archive. Chạy `scripts/teardown-test-data.sql` khi muốn trả DB về gần nguyên trạng (khớp `SMOKE%` + `QA-*`).

### Boundary Value Analysis — 2026-10-23

Tự động qua `scripts/Run-Boundary.ps1`. Evidence: `evidence/runs/boundary-20261023-142457/` — **PASS 35 / FAIL 0 / SKIP 0**.

| Nhóm | Ca | Kết quả |
| --- | --- | :-: |
| Phân trang/list (`TaskListQuery`) | pageSize 0/1/100/101, page 0/1/deep, search 200/201, statusIds 1&9/10, sort/direction allowlist, dueFrom>dueTo | ✅ 15/15 PASS |
| Tạo task (`CreateTaskRequest`) | title rỗng/300/301, estHours<0, due<start | ✅ 5/5 PASS |
| Sửa task (`UpdateTaskRequest`) | statusId/expectedRevision bắt buộc, progress -1/101 | ✅ 4/4 PASS |
| Comment (`AddTaskCommentRequest`) | rỗng, 10001 | ✅ 2/2 PASS |
| Subtask (`Create/UpdateSubTaskRequest`) | title rỗng/301/trắng, progress -1/101, clear mâu thuẫn, progress/done bất nhất | ✅ 8/8 PASS |
| Khác | route id không GUID→404, login thiếu field→400 | ✅ 2/2 PASS |

Chi tiết từng ca + ràng buộc nguồn: `test-cases/TC-BOUNDARY.md`.

### UI/E2E (Playwright) — 2026-10-27

Tự động qua `automation/playwright/` (8 spec, assertion thật sau khi fix false-pass). Evidence: `automation/evidence/runs/2026-10-27-ui-pw/` — **71/71 PASS**, 71 ảnh chụp (185–390KB, không ảnh trắng).

| Màn hình (spec) | Ca | Kết quả |
| --- | --- | :-: |
| Login (`login.spec.ts`) | TC-UI-LOGIN-* | ✅ PASS |
| Dashboard (`dashboard.spec.ts`) | TC-UI-DASH-* | ✅ PASS |
| Task Board (`taskboard.spec.ts`) | TC-UI-TB-* (kéo-thả, watcher-drag chặn, transfer chặn) | ✅ PASS |
| Task Detail (`taskdetail.spec.ts`) | TC-UI-TD-* (subtask+tiến độ cha, archive TD-12) | ✅ PASS |
| Projects (`projects.spec.ts`) | TC-UI-PRJ-* | ✅ PASS |
| Departments (`departments.spec.ts`) | TC-UI-DEPT-* | ✅ PASS |
| Inter-Dept Requests (`idr.spec.ts`) | TC-UI-IDR-* | ✅ PASS |
| Admin Users/Departments (`admin.spec.ts`) | TC-UI-ADM-* (deactivate ràng buộc + thành công ADM-12) | ✅ PASS |

Phát hiện UI đáng lưu: `canEditTask` (FE) gate theo **phòng ban** → watcher cùng phòng khởi động kéo được nhưng API trả 403, FE báo "Bạn không có quyền", task **không chuyển cột** (đã verify) → **không phải defect**; đã sửa ngày 2026-12-26: máy chủ trả `canUpdate` / `canEdit` cho từng công việc, watcher không còn kéo hoặc sửa được trên FE. Chi tiết từng lần chạy được lưu trong báo cáo local; source test tương ứng vẫn được công bố.

---


| Module (file) | Test case IDs | SRS liên quan | Roadmap | Trạng thái runtime |
| --- | --- | --- | --- | --- |
| `TC-AUTH.md` | TC-AUTH-01..12 | AUTH-01, AUTH-02, NFR-02 | P0-04 | ✅ Implemented |
| `TC-TASK.md` | TC-TASK-01..20 | TASK-01, TASK-02, TASK-03, TASK-06 | P0-03, P1-04 | ✅ Implemented |
| `TC-SUBTASK.md` | TC-SUB-01..12 | SUBTASK-01, SUBTASK-02 | P1-06 | ✅ Implemented |
| `TC-LIST.md` | TC-LIST-01..12 | TASK-04, SEARCH-01, NFR-01 | P1-05 | ✅ Implemented (giới hạn: không trigram/full-text) |
| `TC-USER-ADMIN.md` | TC-USR-01..10 | USER-01, RBAC-01, RBAC-02 | P1-02 | ✅ (một phần: không catalog CRUD) |
| `TC-DEPT.md` | TC-DEP-01..10 | DEPT-01 | P1-03 | ✅ Implemented |
| `TC-IDR.md` | TC-IDR-01..09 | REQUEST-01, REQUEST-02 | (hiện có) | ✅ workflow cơ bản |
| `TC-SEC.md` | TC-SEC-01..12 | RBAC-02, TASK-05, NFR-02, NFR-03 | P1-01, P1-04, P1-05 | ✅ Implemented |
| Projects (trong TC-LIST) | TC-LIST-09..11 | TASK-04 | P1-05 | ✅ |

## Tính năng CHƯA có runtime → test case đánh dấu N/A (không FAIL)

| Vùng | SRS | Roadmap | Ghi chú |
| --- | --- | --- | --- |
| Comments mentions/visibility | COLLAB-01/02 | P2-01 | chỉ comment cơ bản |
| File upload/download | FILE-01 | P2-02 | chưa có storage |
| Audit UI/timeline đầy đủ | AUDIT-01 | P2-03 | chỉ activity cơ bản |
| Notifications/SignalR/email | NOTIF-01/02 | P2-04 | badge tĩnh |
| Jobs overdue/SLA | JOB-01/02 | P3-01 | chưa có worker |
| Dashboard server aggregate | DASH-01/02/03 | P3-02 | Tổng quan theo quyền xem đã do máy chủ tính (`docs/progress/P3-02.md`); chưa có xu hướng, khoảng thời gian |
| Report/Export | REPORT-01/02 | P3-03 | menu/ service rỗng |
| AI (draft/summary/risk/assign/RAG/chatbot/classify) | AI-01..08 | P4/P5 | chỉ có bảng cấu hình |

## Quy ước cập nhật

Khi chạy xong một đợt, cập nhật cột "Kết quả" trong từng file test case và liên kết tới run evidence (`evidence/runs/<ngày>/`). Chỉ cập nhật trạng thái "Pass hệ thống" khi có evidence tái lập.
