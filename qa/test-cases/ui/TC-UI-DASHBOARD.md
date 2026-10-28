# TC-UI-DASHBOARD — Dashboard, Header, Sidebar

Route `/dashboard`. Lưu ý: KPI/cảnh báo dùng dữ liệu đã tải (chưa phải aggregate server — có dòng ghi chú "…chưa phải thống kê toàn bộ trên máy chủ").

## Dashboard

- [ ] **TC-UI-DASH-01 — Hiển thị tổng quan** · P2
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/dashboard`.
  - Kết quả mong đợi: Hero "Dashboard điều hành"; hàng **KPI**; panel "Cảnh báo deadline", "Tải theo phòng ban", "Công việc cần chú ý"; có dòng muted "…dựa trên phần dữ liệu đã tải…".
  - Evidence: `TC-UI-DASH-01.png`

- [ ] **TC-UI-DASH-02 — Nút điều hướng nhanh** · P2
  - Thao tác: Bấm "Mở task board" → rồi quay lại, bấm "Xem phòng ban"; bấm "Xem tất cả" ở panel công việc.
  - Kết quả mong đợi: Lần lượt điều hướng tới `/tasks`, `/departments`, `/tasks`.
  - Evidence: `TC-UI-DASH-02.png`

- [ ] **TC-UI-DASH-03 — Thẻ công việc nổi bật** · P3
  - Kết quả mong đợi: Mỗi thẻ hiện badge mức ưu tiên (Thấp/Trung bình/Cao/Khẩn cấp), `#id`, tiêu đề, "Tiến độ %", "Deadline dd/MM/yyyy" (hoặc "Chưa có").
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

- [ ] **TC-UI-DASH-06 — Chuông thông báo (badge tĩnh)** · P3
  - Kết quả mong đợi: Có nút chuông với **badge số "3" cố định**; bấm vào **không** mở danh sách (tính năng thông báo chưa làm). Ghi nhận là giới hạn đã biết, không phải lỗi.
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
