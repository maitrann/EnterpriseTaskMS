# TC-UI-PROJECTS — Dự án

Route `/projects`. Có thanh điều khiển danh sách (server-list-controls) + filter Phòng ban/Trạng thái. Chọn dự án bên trái → xem tổng quan + danh sách công việc bên phải.

- [ ] **TC-UI-PRJ-01 — Hiển thị danh sách dự án** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/projects`.
  - Kết quả mong đợi: Hero "Phân hệ dự án"; cột "Danh sách dự án" với mỗi dòng: mã, tên, "{n} công việc · {x}%". Số liệu do máy chủ tính trên mọi công việc người dùng được xem trong dự án; dự án chưa có công việc hiện "Chưa có công việc", không hiện 0%.
  - Evidence: `TC-UI-PRJ-01.png`

- [ ] **TC-UI-PRJ-02 — Lọc theo phòng ban / trạng thái** · P2
  - Thao tác: Chọn filter "Phòng ban", "Trạng thái" (Lập kế hoạch/Đang thực hiện/Tạm dừng/Hoàn thành/Đã hủy).
  - Kết quả mong đợi: Danh sách dự án lọc đúng; phân trang qua server-list-controls hoạt động.
  - Evidence: `TC-UI-PRJ-02.png`

- [ ] **TC-UI-PRJ-03 — Xem chi tiết dự án** · P1
  - Thao tác: Bấm 1 dự án.
  - Kết quả mong đợi: Panel phải hiện mã (pill), tên, mô tả; meta "Phòng ban / Chủ trì / Kết thúc"; 3 KPI: "Tiến độ dự án %" (có thanh progress), "Công việc đang mở" (kèm "{x}/{n} đã hoàn tất"), "Trễ hạn"; bảng "Công việc thuộc dự án" (mã, tên, người, trạng thái, hạn, %).
  - Evidence: `TC-UI-PRJ-03.png`

- [ ] **TC-UI-PRJ-04 — Mở task từ dự án** · P2
  - Thao tác: Bấm 1 dòng công việc trong bảng.
  - Kết quả mong đợi: Mở **drawer chi tiết** của công việc đó.
  - Evidence: `TC-UI-PRJ-04.png`

- [ ] **TC-UI-PRJ-05 — Dự án rỗng** · P3
  - Kết quả mong đợi: Dự án không có công việc hiện "Dự án chưa có công việc / Tạo công việc mới và chọn dự án này…".
  - Evidence: `TC-UI-PRJ-05.png`

- [ ] **TC-UI-PRJ-06 — Màu hạn xử lý** · P3
  - Kết quả mong đợi: Cột "hạn" của công việc đổi màu theo mức độ sát/quá hạn (getDueClass). Ghi nhận màu quan sát được.
  - Evidence: `TC-UI-PRJ-06.png`
