# TC-UI-TASKBOARD — Bảng công việc (Kanban)

Route `/tasks`. Cột theo trạng thái với màu: Mới tạo (xám), Đã phân công (xám xanh), **Đang xử lý (vàng)**, **Chờ xác nhận (tím)**, **Đã hoàn thành (xanh lá)**, **Đã đóng (lục lam)**, Tạm dừng (xám), **Đã hủy (đỏ)**, **Quá hạn (đỏ)**.

- [ ] **TC-UI-TB-01 — Hiển thị bảng + tổng số** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở `/tasks`.
  - Kết quả mong đợi: Hero "Trung tâm điều phối"; toolbar có ô tìm, filter "Mức ưu tiên", pill "**{N} công việc**", nút "Tạo công việc", "Xóa bộ lọc"; các cột trạng thái có tiêu đề + số đếm; thanh phân trang "Trang 1 / … · N công việc".
  - Evidence: `TC-UI-TB-01.png`

- [ ] **TC-UI-TB-02 — Trạng thái loading / rỗng** · P3
  - Kết quả mong đợi: Khi đang tải hiện "Đang tải công việc..."; nếu không có kết quả hiện "Không có công việc phù hợp với bộ lọc."; cột rỗng hiện "Không có công việc / Khung này đang trống…".
  - Evidence: `TC-UI-TB-02.png`

- [ ] **TC-UI-TB-03 — Tìm kiếm (debounce)** · P2
  - Thao tác: Gõ một từ khoá vào ô "Tìm tên, mã hoặc mô tả…".
  - Kết quả mong đợi: Sau ~0.3s danh sách lọc theo từ khoá; pill tổng số cập nhật; URL thay đổi (giữ query).
  - Evidence: `TC-UI-TB-03.png`

- [ ] **TC-UI-TB-04 — Lọc + sắp xếp (server filters)** · P2
  - Thao tác: Chọn Phòng ban, Người xử lý, "Hạn từ/đến", đổi "Sắp xếp" = Hạn xử lý, "Thứ tự" = Tăng dần.
  - Kết quả mong đợi: Danh sách lọc/đổi thứ tự đúng; đổi filter đưa về **trang 1**; URL phản ánh query.
  - Evidence: `TC-UI-TB-04.png`

- [ ] **TC-UI-TB-05 — Phân trang + số dòng** · P2
  - Thao tác: Đổi "Số dòng" = 10 → bấm "Trang sau"/"Trang trước".
  - Kết quả mong đợi: Nhảy trang đúng; nhãn "Trang X / Y · N công việc" cập nhật; nút bị disable ở trang đầu/cuối.
  - Evidence: `TC-UI-TB-05.png`

- [ ] **TC-UI-TB-06 — Khôi phục trạng thái qua URL** · P2
  - Thao tác: Sau khi đặt filter + trang, **reload** trang; bấm Back/Forward của trình duyệt.
  - Kết quả mong đợi: Bộ lọc, trang, sắp xếp được khôi phục đúng theo URL.
  - Evidence: `TC-UI-TB-06.png`

- [ ] **TC-UI-TB-07 — Xóa bộ lọc** · P3
  - Thao tác: Bấm "Xóa bộ lọc".
  - Kết quả mong đợi: Mọi filter về mặc định, danh sách tải lại từ đầu.
  - Evidence: `TC-UI-TB-07.png`

- [ ] **TC-UI-TB-08 — Kéo-thả đổi trạng thái (có quyền)** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Kéo một thẻ từ cột "Đã phân công" sang "Đang xử lý".
  - Kết quả mong đợi: Thẻ chuyển cột; có thông báo chuyển trạng thái; **reload** vẫn giữ trạng thái mới (đã lưu qua API). Chỉ kéo được sang cột hợp lệ theo workflow.
  - Evidence: `TC-UI-TB-08.png`

- [ ] **TC-UI-TB-09 — Watcher: FE cho kéo nhưng API chặn / không tạo** · P1
  - Tài khoản: `qa.watcher` (phòng IT)
  - Thao tác: Thử kéo 1 thẻ **cùng phòng IT** sang cột khác; riêng bấm "Tạo công việc" rồi lưu.
  - Kết quả mong đợi: **Lưu ý `canEditTask` của FE gate theo PHÒNG BAN, không theo permission** → watcher cùng phòng **vẫn kéo được trên FE**, nhưng khi thả, API `status` trả **403** → thẻ phải **revert về cột cũ + báo lỗi** (reload không đổi). "Tạo công việc" → lưu → **403** trong modal. Ghi lại hành vi thực tế; nếu FE không revert/không báo lỗi → **defect** (FE nên gate theo quyền, không chỉ phòng ban).
  - Evidence: `TC-UI-TB-09.png`

- [ ] **TC-UI-TB-10 — Phân vùng theo scope (cross-dept)** · P1
  - Tài khoản: `qa.manager.hr`
  - Kết quả mong đợi: Board **chỉ** hiện công việc thuộc phạm vi HR; không thấy task phòng IT; pill tổng số khớp phạm vi.
  - Evidence: `TC-UI-TB-10.png`
