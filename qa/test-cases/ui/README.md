# UI / E2E Test Cases — ETMS

Bộ test case kiểm thử **giao diện** (thao tác trên màn hình, text/toast/trạng thái/màu/điều hướng) — bổ sung cho bộ API ở thư mục cha. Mỗi ca có checkbox `- [ ]` để tick khi chạy tay. Hầu hết đã có kịch bản tự động, xem `../../automation/playwright/README.md`.

## Môi trường
- Frontend: **http://localhost:4200** (chạy `npm start` trong `enterprise-task-ms`). Truy cập bằng `localhost`, KHÔNG dùng `127.0.0.1` (CORS).
- Backend chạy ở `https://localhost:7154` (xem `../../03-environment-setup.md`).
- Tài khoản: dùng 8 tài khoản QA trong `../../01-test-accounts.md`.

## Danh sách màn hình
| File | Màn hình | Route |
| --- | --- | --- |
| `TC-UI-LOGIN.md` | Đăng nhập / Đăng xuất | `/login` |
| `TC-UI-DASHBOARD.md` | Dashboard + Header + Sidebar | `/dashboard` |
| `TC-UI-TASKBOARD.md` | Bảng công việc (Kanban) | `/tasks` |
| `TC-UI-TASKDETAIL.md` | Drawer chi tiết + Create/Edit modal | `/tasks` (drawer) |
| `TC-UI-PROJECTS.md` | Dự án | `/projects` |
| `TC-UI-DEPARTMENTS.md` | Phòng ban | `/departments` |
| `TC-UI-IDR.md` | Yêu cầu liên phòng ban | `/inter-department-requests` |
| `TC-UI-COMMENTS.md` | Bình luận trong chi tiết công việc | `/tasks` (drawer) |
| `TC-UI-ACCOUNTS.md` | Tạo tài khoản, đổi và đặt lại mật khẩu | `/admin/users`, menu tài khoản |
| `TC-UI-PLANNING.md` | Gia hạn, thứ tự việc, lịch, mẫu, báo cáo, dự án, khôi phục, sửa bình luận | nhiều màn |
| `TC-UI-SUGGESTIONS.md` | Nguy cơ trễ, gợi ý người nhận và mức ưu tiên | `/dashboard`, `/tasks` |
| `TC-UI-SEARCH.md` | Tìm không dấu, việc trùng, tạo việc từ một câu | `/tasks`, ô tìm kiếm trên cùng |
| `TC-UI-ADMIN.md` | Quản trị User + Department | `/admin/users`, `/admin/departments` |

## Cách ghi evidence
Mỗi ca khi chạy: chụp màn hình trạng thái kết quả, lưu vào `../../evidence/runs/<ngày>-ui/` với tên theo ID ca (vd `TC-UI-LOGIN-02-error.png`). Tick `- [x]` khi PASS; nếu FAIL ghi chú + tạo phiếu lỗi trong `../../defects/`.

## Quy ước mức ưu tiên
P1 = luồng chính/bảo mật hiển thị; P2 = chức năng phụ; P3 = trạng thái rỗng/giao diện.

## Lưu ý phạm vi (chưa có — không tính FAIL)
- Email (kể cả quên mật khẩu), các tính năng AI, xuất PDF.
