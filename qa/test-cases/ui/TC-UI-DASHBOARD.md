# TC-UI-DASHBOARD — Dashboard, Header, Sidebar

Route `/dashboard`. KPI/cảnh báo do máy chủ tính (`GET /api/dashboard/summary`) trên toàn bộ công việc tài khoản được xem. Định nghĩa số liệu: `docs/progress/P3-02.md`.

## Dashboard

- [ ] **TC-UI-DASH-01 — Hiển thị tổng quan** · P2
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/dashboard`.
  - Kết quả mong đợi: Hero "Dashboard điều hành"; hàng **KPI**; panel "Cảnh báo deadline", "Tải theo phòng ban", "Công việc cần chú ý"; có dòng "Số liệu được máy chủ tính trên toàn bộ công việc…". "Tổng" = "Đang mở" + "Đã hoàn tất" + số đã hủy; việc đã hoàn thành không bị tính "Trễ hạn". Khi API lỗi: hiện thông báo và nút "Thử lại", không hiện số nào.
  - Evidence: `TC-UI-DASH-01.png`

- [ ] **TC-UI-DASH-02 — Nút điều hướng nhanh** · P2
  - Thao tác: Bấm "Mở task board" → rồi quay lại, bấm "Xem phòng ban"; bấm "Xem tất cả" ở panel công việc.
  - Kết quả mong đợi: Lần lượt điều hướng tới `/tasks`, `/departments`, `/tasks`.
  - Evidence: `TC-UI-DASH-02.png`

- [ ] **TC-UI-DASH-03 — Thẻ công việc nổi bật** · P3
  - Kết quả mong đợi: Mỗi thẻ hiện badge mức ưu tiên (Thấp/Trung bình/Cao/Khẩn cấp), mã công việc (bấm để mở chi tiết), tiêu đề, "Tiến độ %", "Deadline dd/MM/yyyy" (hoặc "Chưa có").
  - Evidence: `TC-UI-DASH-03.png`

## Header

- [ ] **TC-UI-DASH-04 — Thông tin user ở header** · P2
  - Tài khoản: `qa.director`
  - Kết quả mong đợi: Thẻ user hiện tên + vai trò "director" + avatar chữ cái; brand "Enterprise Task / Điều phối công việc văn phòng".
  - Evidence: `TC-UI-DASH-04.png`

- [ ] **TC-UI-DASH-05 — Chuyển giao diện sáng/tối** · P3
  - Thao tác: Bấm nút ☾/☀ trên header.
  - Kết quả mong đợi: Giao diện đổi tông sáng↔tối; icon đổi tương ứng; tải lại trang vẫn giữ chế độ đã chọn.
  - Evidence: `TC-UI-DASH-05.png`

- [ ] **TC-UI-DASH-06 — Chuông thông báo** · P3
  - Kết quả mong đợi: Badge trên chuông bằng số thông báo chưa đọc của tài khoản (`GET /api/notifications/unread-count`, tối đa "99+"); không có thông báo chưa đọc thì không có badge.
  - Evidence: `TC-UI-DASH-06.png`
## Sidebar (phân quyền hiển thị)

- [ ] **TC-UI-DASH-07 — Menu đầy đủ với admin** · P1
  - Tài khoản: `qa.admin`
  - Kết quả mong đợi: Sidebar hiện nhóm **Quản trị** (mục `Quản trị User`/`Quản trị Department` → `/admin/users`, `/admin/departments`); mục đang mở có pill "Live".
  - Evidence: `TC-UI-DASH-07.png`

- [ ] **TC-UI-DASH-08 — Ẩn menu quản trị với non-admin** · P1
  - Tài khoản: `qa.manager.it` (và lặp với `qa.employee.it`, `qa.watcher`)
  - Kết quả mong đợi: Sidebar **không** hiện nhóm/mục Quản trị.
  - Evidence: `TC-UI-DASH-08.png`

- [ ] **TC-UI-DASH-09 — Chặn vào trang admin bằng URL (non-admin)** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Gõ thẳng `http://localhost:4200/admin/users`.
  - Kết quả mong đợi: Bị chặn, không vào được màn admin (adminGuard điều hướng đi — vd về dashboard/login). Ghi lại nơi bị đẩy tới.
  - Evidence: `TC-UI-DASH-09.png`

## Đối chiếu số liệu

- [ ] **TC-UI-DASH-10 — KPI khớp danh sách công việc** · P1
  - Tài khoản: `qa.admin`, `qa.director`, `qa.manager.it`, `qa.employee.it`
  - Kết quả mong đợi: "Tổng công việc", "Đã hoàn tất" bằng tổng của `GET /api/tasks` với bộ lọc tương ứng; "Đang mở" = tổng − hoàn tất − đã hủy; ba nhóm deadline cộng lại bằng "Đang mở".
  - Evidence: `TC-UI-DASH-10-<role>.png`

- [ ] **TC-UI-DASH-11 — Tìm kiếm ở thanh đầu trang** · P2
  - Thao tác: Gõ từ khóa rồi nhấn Enter từ bất kỳ màn nào.
  - Kết quả mong đợi: Mở `/tasks?search=<từ khóa>&view=all`, tìm trên mọi trạng thái; ô trống thì không làm gì.
  - Evidence: `TC-UI-DASH-11.png`
