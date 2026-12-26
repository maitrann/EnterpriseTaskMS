# TC-UI-DEPARTMENTS — Phòng ban

Route `/departments`. **Quan trọng:** số liệu trên màn này lấy từ `GET /api/departments/cards`. "Xem công việc" mở bảng công việc lọc theo phòng ban. Quản lý phòng ban **thật** ở `/admin/departments` (xem `TC-UI-ADMIN.md`).

- [ ] **TC-UI-DEP-01 — Hiển thị bố cục phòng ban** · P2
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/departments`.
  - Kết quả mong đợi: Hero "Phòng ban và cơ cấu"; dải summary; lưới thẻ phòng ban, mỗi thẻ có: tên, tỷ lệ đúng hạn (hoặc "Chưa có hạn"), mô tả, các ô "Thành viên / Đang mở / Đã hoàn tất / Đầu mối" (trưởng phòng đã gán, hoặc "Chưa phân công"), "Tỷ lệ hoàn tất", nút "Xem công việc".
  - Evidence: `TC-UI-DEP-01.png`

- [ ] **TC-UI-DEP-02 — Mở công việc của phòng ban** · P2
  - Tài khoản: `qa.manager.it`
  - Thao tác: Bấm "Xem công việc" trên một thẻ.
  - Kết quả mong đợi: Chuyển tới `/tasks?departmentId=<id>&view=all`, chỉ có công việc của phòng đó. Không thấy nút "Quản lý phòng ban".
  - Evidence: `TC-UI-DEP-02.png`

- [ ] **TC-UI-DEP-03 — Admin mở màn quản trị phòng ban** · P3
  - Tài khoản: `qa.admin`
  - Kết quả mong đợi: Nút "Quản lý phòng ban" mở `/admin/departments`.
  - Evidence: `TC-UI-DEP-03.png`
