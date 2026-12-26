# UI / E2E Test Cases — ETMS (chạy thủ công trên trình duyệt)

Bộ test case kiểm thử **giao diện** (thao tác trên màn hình, text/toast/trạng thái/màu/điều hướng) — bổ sung cho bộ API ở thư mục cha. Mỗi ca có checkbox `- [ ]` để tick khi chạy.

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
| `TC-UI-DEPARTMENTS.md` | Phòng ban (màn hình mẫu) | `/departments` |
| `TC-UI-IDR.md` | Yêu cầu liên phòng ban | `/inter-department-requests` |
| `TC-UI-ADMIN.md` | Quản trị User + Department | `/admin/users`, `/admin/departments` |

## Cách ghi evidence
Mỗi ca khi chạy: chụp màn hình trạng thái kết quả, lưu vào `../../evidence/runs/<ngày>-ui/` với tên theo ID ca (vd `TC-UI-LOGIN-02-error.png`). Tick `- [x]` khi PASS; nếu FAIL ghi chú + tạo phiếu lỗi trong `../../defects/`.

## Quy ước mức ưu tiên
P1 = luồng chính/bảo mật hiển thị; P2 = chức năng phụ; P3 = trạng thái rỗng/giao diện.

## Lưu ý phạm vi (tính năng chưa có runtime — không tính FAIL)
- **Thông báo**: chuông ở header có **badge tĩnh "3"**, không có danh sách/realtime → chỉ kiểm hiển thị tĩnh.
- **Tìm kiếm ở header**: ô search tổng chỉ là giao diện, chưa nối chức năng.
- **Màn "Phòng ban" (`/departments`)**: số liệu thật từ API, nhưng nút "Thêm phòng ban mẫu"/"Xem chi tiết" chưa hoạt động. Quản lý phòng ban thật ở `/admin/departments`.
- File đính kèm, báo cáo/xuất, AI: chưa có.
