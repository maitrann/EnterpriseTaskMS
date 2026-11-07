# TC-UI-COMMENTS — Bình luận / Mention / Internal-note (P2-01)

Màn: Task Detail Drawer → khối `<app-task-comments>` (thay cho "Phản hồi xử lý" cũ).
Spec tự động: `automation/playwright/e2e/comments.spec.ts`. Probe API: `scripts/Run-Comments.ps1`.
Dữ liệu: mỗi lần chạy tạo 1 task QA mới `PW-CMT-*` (assignee `qa.employee.it`, watcher `qa.watcher`).
Evidence = ảnh `automation/evidence/runs/<ngày>-ui-pw/TC-UI-CMT-*.png`.

| Ca | Tài khoản | Tiền điều kiện | Thao tác | Kết quả mong đợi (hiển thị) |
| --- | --- | --- | --- | --- |
| **TC-UI-CMT-01** | qa.manager.it | Mở drawer task `PW-CMT-*` | Nhập nội dung vào ô "Nhập nội dung phản hồi" → bấm **Gửi phản hồi** | Toast/`role=status` **"Đã gửi bình luận."**; bình luận hiện trong danh sách (`.comment .comment-content`), ô nhập trống lại |
| **TC-UI-CMT-02** | qa.manager.it | Mở drawer; có quyền internal | Tick **"Ghi chú nội bộ"** → nhập nội dung → Gửi | Bình luận hiện kèm badge **"Nội bộ"** |
| **TC-UI-CMT-03** | qa.manager.it | Mở drawer | Gửi nội dung chứa `<img onerror=alert(1)>`/`<script>` | Nội dung hiển thị **nguyên văn dạng text** (thấy chuỗi `<script>`), **không** tạo thẻ con, **không** bật dialog/alert |
| **TC-UI-CMT-04** | qa.watcher | Đã có 1 ghi chú nội bộ (CMT-02) | Mở drawer cùng task | **Không** thấy badge "Nội bộ"/nội dung internal; nếu có ô soạn thì nút tick **"Ghi chú nội bộ" bị disable** |
| **TC-UI-CMT-05** | qa.manager.it | Mở drawer | Mở "Nhắc người có quyền xem" → Tìm người → chọn 1 người → Gửi | Bình luận mới nhất (trên cùng) có **@badge** người được nhắc |

**Phủ bởi probe API (`Run-Comments.ps1`)** — bổ sung tầng bảo mật không thấy trên UI:
internal che với watcher/out-of-scope (404/chỉ public), watcher POST internal → 403, mention user ngoài quyền → 409 **và không cấp quyền** (vẫn 404), reply sai visibility → 409, mention-picker internal loại watcher, scope-before-paging, boundary content rỗng/>10000 → 400.

**Ghi chú:** comment là **immutable** (không có API edit/delete — đã REVOKE). Task `PW-CMT-*` dọn bằng teardown (khớp `PW-%`).
