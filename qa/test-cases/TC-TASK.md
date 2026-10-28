# TC-TASK — Task Lifecycle & CRUD

Base `{{baseUrl}}`. Trạng thái task (id/code seed): `new, assigned, in_progress, pending_review, completed, closed, on_hold, cancelled, overdue`. Priority: `low, medium, high, critical`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-TASK-01 | Lấy form-options | P2 | qa.manager.it | GET `/tasks/form-options` | 200; có danh sách phòng ban/priority/project/status theo scope |
| TC-TASK-02 | Tạo task hợp lệ | P1 | qa.manager.it | POST `/tasks` (title, departmentId=IT, priority, dueDate) | 200/201; trả `id` (UUID); mã CV- + UUID |
| TC-TASK-03 | Tạo task thiếu title | P1 | qa.manager.it | POST `/tasks` title rỗng | 400 validation |
| TC-TASK-04 | Tạo task due < start | P2 | qa.manager.it | start=2026-12-10, due=2026-12-01 | 400/409 (chk_task_date_range) |
| TC-TASK-05 | watcher không được tạo | P1 | qa.watcher | POST `/tasks` hợp lệ | **403** (thiếu task.create) |
| TC-TASK-06 | GET detail trong scope | P1 | qa.manager.it | GET `/tasks/{idIT}` | 200; đủ trường, subtasks/comments |
| TC-TASK-07 | GET detail ngoài scope (che giấu) | P1 | qa.manager.hr | GET `/tasks/{idIT}` | **404** |
| TC-TASK-08 | GET task confidential bởi người ngoài | P1 | qa.employee.it | GET `/tasks/{idConfidential}` (không liên quan) | **404** |
| TC-TASK-09 | Update với expectedRevision đúng | P1 | qa.manager.it | PUT `/tasks/{id}` kèm `expectedRevision` hiện tại | 204; revision tăng |
| TC-TASK-10 | Update với revision cũ (đồng thời) | P1 | qa.manager.it | PUT với `expectedRevision` cũ sau khi đã sửa | **409** Conflict |
| TC-TASK-11 | Update xoá giá trị nullable | P2 | qa.manager.it | PUT clear project/assignee | 204; GET lại thấy null |
| TC-TASK-12 | Đổi status hợp lệ theo workflow | P1 | qa.manager.it | POST `/tasks/{id}/status` new→in_progress | 204 |
| TC-TASK-13 | Đổi status sai transition | P1 | qa.manager.it | status nhảy không hợp lệ | **409** |
| TC-TASK-14 | Đóng task (close) | P1 | qa.manager.it | status → closed | 204; `closed_at` được set |
| TC-TASK-15 | Mở lại task đã đóng (reopen) | P1 | qa.admin vs qa.manager.it | reopen task closed | admin: 204; manager: bị chặn (chỉ admin có task.reopen) |
| TC-TASK-16 | Chuyển assignee (có quyền) | P1 | qa.manager.it | POST `/tasks/{id}/assignee` người IT active | 204 |
| TC-TASK-17 | Chuyển assignee thiếu quyền | P1 | qa.employee.it | POST `/tasks/{id}/assignee` | **403** (thiếu task.assign) |
| TC-TASK-18 | Duplicate ("Sao chép" giữ người) | P2 | qa.manager.it | POST `/tasks/{id}/duplicate` resetPeople=false | 200; task mới, mã mới, reset trạng thái/tiến độ, giữ người |
| TC-TASK-19 | Duplicate "Tạo tương tự" (bỏ người) | P2 | qa.manager.it | duplicate resetPeople=true | 200; bỏ người tham gia; resetAttachments mặc định true |
| TC-TASK-20 | Archive (soft-delete) | P1 | qa.admin | POST `/tasks/{id}/archive` | 204; task biến mất khỏi list/detail; GET sau đó 404; non-admin → 403 |

## Chi tiết dữ liệu & oracle

- **Revision/409 (TC-TASK-10)**: mở 2 tab, đọc revision r; tab1 PUT (revision→r+1), tab2 PUT với expectedRevision=r → 409. Đây là bảo vệ ghi đồng thời.
- **Confidential (TC-TASK-08)**: cần 1 task `is_confidential=true` trong IT mà employee không phải reporter/created_by/participant. Script seed tạo sẵn 1 task như vậy.
- **Archive (TC-TASK-20)**: archive là xoá-mềm giữ dữ liệu; không có API xoá vật lý/khôi phục. DB thu hồi DELETE của role authenticated trên `tasks`.
- **Mã collision-safe**: tạo nhanh nhiều task, kiểm mã không trùng (UUID 32 ký tự + prefix). Liên quan TC-LIST cho phân trang.

## Phủ âm bắt buộc

Mỗi mutation task phải có ít nhất 1 ca: (a) role thiếu quyền → 403; (b) tài nguyên ngoài scope → 404; (c) trạng thái không hợp lệ → 409. Xem thêm `TC-SEC.md`.
