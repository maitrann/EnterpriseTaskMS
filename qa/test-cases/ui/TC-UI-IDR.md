# TC-UI-IDR — Yêu cầu liên phòng ban

Route `/inter-department-requests`. Màn hình lấy dữ liệu theo đúng tài khoản đăng nhập (chỉ thấy phiếu trong phạm vi).

- [ ] **TC-UI-IDR-01 — Hiển thị danh sách phiếu** · P1
  - Tài khoản: `qa.manager.hr`
  - Thao tác: Mở `/inter-department-requests`.
  - Kết quả mong đợi: Tiêu đề "Yêu cầu liên phòng ban"; filter "Loại yêu cầu / Bên nhận / Trạng thái / Xóa lọc"; nút "Tạo phiếu yêu cầu"; bảng phiếu có cột Bên gửi / Hạn xử lý / Tin nhắn mới nhất và các nút Chi tiết / Tiếp nhận / Phân công / Cập nhật trạng thái.
  - Evidence: `TC-UI-IDR-01.png`

- [ ] **TC-UI-IDR-02 — Phân vùng theo scope** · P1
  - Tài khoản: `qa.employee.hr`
  - Kết quả mong đợi: Chỉ thấy phiếu thuộc phạm vi của mình; không thấy phiếu ngoài scope.
  - Evidence: `TC-UI-IDR-02.png`

- [ ] **TC-UI-IDR-03 — Tạo phiếu yêu cầu** · P1
  - Tài khoản: `qa.employee.it`
  - Thao tác: "Tạo phiếu yêu cầu" → điền Loại yêu cầu, Bên nhận, Mức ưu tiên, Tiêu đề, Mô tả, Ghi chú mở đầu → "Lưu phiếu".
  - Kết quả mong đợi: Modal "Tạo yêu cầu liên phòng ban theo mẫu" đóng sau khi lưu; phiếu mới xuất hiện trong danh sách (đúng query hiện tại).
  - Evidence: `TC-UI-IDR-03.png`

- [ ] **TC-UI-IDR-04 — Tiếp nhận + Phân công** · P2
  - Tài khoản: `qa.manager.hr` (bên nhận)
  - Thao tác: "Tiếp nhận" một phiếu → "Phân công" → chọn "Người xử lý" → "Lưu phân công".
  - Kết quả mong đợi: Trạng thái/owner cập nhật; danh sách tải lại.
  - Evidence: `TC-UI-IDR-04.png`

- [ ] **TC-UI-IDR-05 — Cập nhật trạng thái hợp lệ** · P1
  - Thao tác: "Cập nhật trạng thái" → chọn "Trạng thái mới" hợp lệ → "Lưu trạng thái".
  - Kết quả mong đợi: Trạng thái đổi; hiển thị cập nhật.
  - Evidence: `TC-UI-IDR-05.png`

- [ ] **TC-UI-IDR-06 — Trao đổi hai chiều** · P2
  - Thao tác: Mở "Chi tiết" → khu "Hội đáp hai chiều" → nhập "Nội dung phản hồi" → "Thêm trao đổi".
  - Kết quả mong đợi: Tin nhắn mới xuất hiện; cột "Tin nhắn mới nhất" cập nhật.
  - Evidence: `TC-UI-IDR-06.png`

- [ ] **TC-UI-IDR-07 — Đóng phiếu** · P2
  - Thao tác: "Xác nhận đóng phiếu".
  - Kết quả mong đợi: Phiếu chuyển trạng thái đóng; thao tác tiếp theo không hợp lệ bị chặn (báo lỗi trạng thái).
  - Evidence: `TC-UI-IDR-07.png`

- [ ] **TC-UI-IDR-08 — SLA hiển thị** · P3
  - Kết quả mong đợi: Khu SLA hiện thông tin theo loại yêu cầu (procurement/asset/it-support/payment/recruitment/communication-design/legal). Chỉ hiển thị, chưa có cảnh báo breach tự động.
  - Evidence: `TC-UI-IDR-08.png`

- [ ] **TC-UI-IDR-09 — Chỉ báo thành công khi máy chủ đã lưu** · P1
  - Thao tác: Mở "Cập nhật trạng thái", để người khác đổi trạng thái phiếu, rồi bấm "Lưu trạng thái" (hoặc ngắt mạng trước khi lưu).
  - Kết quả mong đợi: Hộp thoại vẫn mở, hiện "Chưa lưu…" hoặc "Chưa xác nhận được…"; không có thông báo thành công; nội dung đã gõ còn nguyên.
  - Tự động: `BrowserTaskTests` và `inter-department-request.component.spec.ts`.
- [ ] **TC-UI-IDR-10 — Người gửi sửa rồi rút phiếu** · P1
  - Thao tác: Người gửi sửa mô tả của phiếu mới, rồi rút phiếu; xem một phiếu đã được tiếp nhận.
  - Kết quả mong đợi: Phiếu chuyển sang "Đã rút" và bên nhận không tiếp nhận được nữa; phiếu đã tiếp nhận thì không sửa được nhưng vẫn rút được.
- [ ] **TC-UI-IDR-11 — Tệp đính kèm của phiếu** · P1
  - Thao tác: Người gửi tạo phiếu kèm tệp; bên nhận mở phiếu và tải tệp; người gửi rút phiếu.
  - Kết quả mong đợi: Bên nhận tải được đúng nội dung nhưng không xóa được tệp của bên gửi; phiếu đã rút thì vẫn xem được tệp nhưng không thêm được nữa.
