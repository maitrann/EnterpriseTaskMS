# TC-SUBTASK — Subtask Integrity & Parent Progress (P1-06)

Checklist nằm trong bảng `subtasks`; tiến độ cha suy ra bằng trigger DB. Base `{{baseUrl}}`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-SUB-01 | Thêm subtask | P1 | qa.manager.it | POST `/tasks/{id}/subtasks` (title ≤300) | 200; trả id subtask; đọc lại detail có subtask |
| TC-SUB-02 | Rollup 0/50/100% (auto) | P1 | qa.manager.it | 2 subtask: 0%+100% | tiến độ cha = round(avg)=50 |
| TC-SUB-03 | Hoàn tất tất cả → gợi ý | P1 | qa.manager.it | set tất cả subtask done | `parent_completion_suggested=true`; UI hiện "Gửi chờ phê duyệt" |
| TC-SUB-04 | Xoá subtask cuối → về 0 | P1 | qa.manager.it | DELETE subtask cuối | tiến độ cha = 0 |
| TC-SUB-05 | Tắt auto-sync giữ tiến độ tay | P1 | qa.manager.it | PUT `/tasks/{id}/progress-mode` `{autoSync:false,expectedRevision}` rồi PUT task progress=70 | giữ 70; cập nhật checklist không ghi đè |
| TC-SUB-06 | Bật lại auto-sync tính ngay | P1 | qa.manager.it | progress-mode autoSync:true | tiến độ cha = tính lại từ checklist hiện tại |
| TC-SUB-07 | progress-mode revision cũ | P1 | qa.manager.it | gửi `expectedRevision` lệch | **409** |
| TC-SUB-08 | Nhất quán progress/done | P1 | qa.manager.it | PUT subtask progress=100 done=false | **400** (mâu thuẫn) |
| TC-SUB-09 | Clear assignee/dueDate | P2 | qa.manager.it | PUT subtask `clearAssignee:true`+assignee khác null | 400; chỉ cờ clear đơn lẻ mới 204 |
| TC-SUB-10 | Hạn subtask > hạn cha | P1 | qa.employee.it vs qa.admin | due subtask vượt due cha | employee: **409/403**; admin (override): 204 |
| TC-SUB-11 | Subtask không thuộc task | P1 | qa.manager.it | PUT `/tasks/{idA}/subtasks/{sidB}` | **404** |
| TC-SUB-12 | Sửa checklist khi cha đã đóng | P1 | qa.manager.it | cha ở `closed`, thêm/sửa subtask | từ chối (cần mở lại trước) |

## Oracle & ghi chú

- **Một lần rollup/câu lệnh (TC-SUB-02/04)**: trigger AFTER STATEMENT cập nhật mỗi cha đúng 1 lần, revision tăng theo lần cập nhật. Kiểm revision sau mỗi thao tác.
- **Transaction rollback**: nếu bước ghi parent lỗi, subtask + progress + revision + audit rollback cùng nhau (khó dựng thủ công; tham chiếu test dev SubtaskIntegrityTests).
- **Override hạn (TC-SUB-10)**: admin/manager hoặc quyền `task.override_subtask_due_date` mới được vượt; employee không có.
- **Snapshot FE**: drawer chỉ tin `progress`/`suggestion` đọc lại từ server, không tự tính — kiểm bằng reload sau mỗi thao tác.
