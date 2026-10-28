# TC-UI-DEPARTMENTS — Phòng ban (màn hình mẫu)

Route `/departments`. **Quan trọng:** màn này đang dùng **dữ liệu mẫu** để chốt bố cục ("…dùng dữ liệu mẫu… trước khi nối backend"); các nút chưa nối chức năng. Quản lý phòng ban **thật** ở `/admin/departments` (xem `TC-UI-ADMIN.md`).

- [ ] **TC-UI-DEP-01 — Hiển thị bố cục phòng ban** · P2
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/departments`.
  - Kết quả mong đợi: Hero "Phòng ban và cơ cấu"; dải summary; lưới thẻ phòng ban, mỗi thẻ có: tên, SLA pill, mô tả, các ô "Thành viên / Đang xử lý / Đã hoàn tất / Đầu mối", "Tỷ lệ hoàn tất", nút "Xem chi tiết".
  - Evidence: `TC-UI-DEP-01.png`

- [ ] **TC-UI-DEP-02 — Nút mẫu chưa hoạt động (ghi nhận)** · P3
  - Thao tác: Bấm "Thêm phòng ban mẫu" và "Xem chi tiết".
  - Kết quả mong đợi: Không có hành động thật (màn mẫu). Đây là **giới hạn đã biết**, không tính FAIL; để quản lý thật dùng `/admin/departments`.
  - Evidence: `TC-UI-DEP-02.png`
