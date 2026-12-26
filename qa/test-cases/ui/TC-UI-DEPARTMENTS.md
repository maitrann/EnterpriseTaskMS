# TC-UI-DEPARTMENTS — Phòng ban

Route `/departments`. **Quan trọng:** số liệu trên màn này lấy từ `GET /api/departments/cards`; các nút vẫn chưa nối chức năng. Quản lý phòng ban **thật** ở `/admin/departments` (xem `TC-UI-ADMIN.md`).

- [ ] **TC-UI-DEP-01 — Hiển thị bố cục phòng ban** · P2
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/departments`.
  - Kết quả mong đợi: Hero "Phòng ban và cơ cấu"; dải summary; lưới thẻ phòng ban, mỗi thẻ có: tên, tỷ lệ đúng hạn (hoặc "Chưa có hạn"), mô tả, các ô "Thành viên / Đang mở / Đã hoàn tất / Đầu mối" (trưởng phòng đã gán, hoặc "Chưa phân công"), "Tỷ lệ hoàn tất", nút "Xem chi tiết".
  - Evidence: `TC-UI-DEP-01.png`

- [ ] **TC-UI-DEP-02 — Nút mẫu chưa hoạt động (ghi nhận)** · P3
  - Thao tác: Bấm "Thêm phòng ban mẫu" và "Xem chi tiết".
  - Kết quả mong đợi: Không có hành động thật. Đây là **giới hạn đã biết**, không tính FAIL; để quản lý thật dùng `/admin/departments`.
  - Evidence: `TC-UI-DEP-02.png`
