# TC-UI-TASKDETAIL — Drawer chi tiết + Create/Edit modal

Mở từ `/tasks`: bấm thẻ → **drawer chi tiết**; nút "Tạo công việc" → **modal tạo**; icon sửa trên thẻ → **modal sửa**.

## Modal tạo công việc

- [ ] **TC-UI-TD-01 — Mở modal tạo** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Bấm "Tạo công việc".
  - Kết quả mong đợi: Modal "Tạo công việc mới"; có "Mã công việc" điền sẵn, trạng thái khởi tạo "Mới tạo", người tạo "Tài khoản đang đăng nhập"; nhóm trường: Thông tin cơ bản, Phân công xử lý, Mốc thời gian & ưu tiên, Đính kèm & gắn thẻ; ô Tệp đính kèm ghi "Chưa hỗ trợ tải tệp khi tạo công việc."
  - Evidence: `TC-UI-TD-01.png`

- [ ] **TC-UI-TD-02 — Tạo công việc hợp lệ** · P1
  - Thao tác: Nhập Tên công việc, chọn Phòng ban, Mức ưu tiên, Deadline → Lưu.
  - Kết quả mong đợi: Modal đóng; đủ người xử lý, loại công việc và hạn thì công việc nằm ở cột "Đã phân công", thiếu thì ở "Mới tạo"; (xác nhận đã lưu — reload vẫn còn).
  - Evidence: `TC-UI-TD-02.png`

- [ ] **TC-UI-TD-03 — Thiếu tên công việc** · P2
  - Thao tác: Để trống "Tên công việc" → Lưu.
  - Kết quả mong đợi: Bị chặn/validation; không tạo; (nếu gọi API) hiện lỗi trong modal.
  - Evidence: `TC-UI-TD-03.png`

## Modal sửa công việc

- [ ] **TC-UI-TD-04 — Sửa và lưu** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Mở "Chỉnh sửa công việc", đổi tiêu đề/mức ưu tiên → Lưu.
  - Kết quả mong đợi: Chờ xác nhận API rồi đóng; board cập nhật; reload vẫn giữ thay đổi. Trường "Tiến độ hoàn thành" ghi chú "Tiến độ được đồng bộ từ nhiệm vụ con…" (slider khóa khi auto-sync).
  - Evidence: `TC-UI-TD-04.png`

- [ ] **TC-UI-TD-05 — Lỗi khi lưu giữ nguyên nháp** · P2
  - Thao tác: Gây lỗi lưu (vd sửa 1 task vừa bị người khác đổi → revision cũ).
  - Kết quả mong đợi: Hiện **thông báo lỗi** trong modal; nội dung đang nhập **không bị mất**; không đóng modal.
  - Evidence: `TC-UI-TD-05.png`

## Drawer chi tiết — thao tác nghiệp vụ

- [ ] **TC-UI-TD-06 — Mở drawer** · P1
  - Thao tác: Bấm 1 thẻ.
  - Kết quả mong đợi: Drawer mở với "Tiến độ tổng thể", khối "Thao tác công việc" (Tiếp nhận/Nhận việc, Phản hồi, Gia hạn, Chuyển xử lý, Kết thúc, Tái sử dụng), "Thông tin xử lý", "Phản hồi xử lý", "Lịch sử gia hạn", "Nhiệm vụ con", "Lịch sử hoạt động".
  - Evidence: `TC-UI-TD-06.png`

- [ ] **TC-UI-TD-07 — Gửi phản hồi** · P2
  - Thao tác: Nhập "Nhập nội dung phản hồi" → "Gửi phản hồi".
  - Kết quả mong đợi: Trong lúc gọi API hiện "Đang lưu thao tác..."; phản hồi xuất hiện ở "Phản hồi xử lý".
  - Evidence: `TC-UI-TD-07.png`

- [ ] **TC-UI-TD-08 — Chuyển người xử lý (có quyền)** · P1
  - Tài khoản: `qa.manager.it`
  - Thao tác: Khối "Chuyển xử lý" → chọn người → "Chuyển người xử lý".
  - Kết quả mong đợi: Thành công; người phụ trách cập nhật.
  - Evidence: `TC-UI-TD-08.png`

- [ ] **TC-UI-TD-09 — Employee không chuyển người** · P1
  - Tài khoản: `qa.employee.it`
  - Thao tác: Mở một công việc được giao cho mình; gọi thẳng API chuyển người.
  - Kết quả mong đợi: Không có ô "Chuyển xử lý"; API trả 403.
  - Evidence: `TC-UI-TD-09.png`

- [ ] **TC-UI-TD-10 — Nhiệm vụ con + tiến độ cha** · P1
  - Thao tác: Thêm 2 nhiệm vụ con ("Thêm nhiệm vụ con…" → "Thêm"); đặt 1 cái 100%, 1 cái 0%.
  - Kết quả mong đợi: "Tiến độ tổng thể" của cha = 50% (auto-sync); khi tất cả done → hiện nút "Gửi chờ phê duyệt".
  - Evidence: `TC-UI-TD-10.png`

- [ ] **TC-UI-TD-11 — Chế độ tiến độ thủ công** · P2
  - Thao tác: Tắt toggle "Tự đồng bộ tiến độ công việc" → chỉnh tiến độ tay.
  - Kết quả mong đợi: Tiến độ cha giữ giá trị nhập tay, không bị checklist ghi đè; bật lại → tính lại từ checklist.
  - Evidence: `TC-UI-TD-11.png`

- [ ] **TC-UI-TD-12 — Lưu trữ công việc (archive)** · P1
  - Tài khoản: `qa.admin`
  - Thao tác: "Lưu trữ công việc" → đọc cảnh báo "Công việc sẽ được ẩn khỏi danh sách…" → "Xác nhận lưu trữ".
  - Kết quả mong đợi: Công việc biến mất khỏi board; drawer đóng; reload không còn. Với non-admin, thao tác archive bị từ chối (403).
  - Evidence: `TC-UI-TD-12.png`

- [ ] **TC-UI-TD-13 — Sao chép / Tạo tương tự** · P2
  - Thao tác: Khối "Tái sử dụng" → "Sao chép công việc" (giữ người) hoặc "Tạo công việc tương tự" (bỏ người).
  - Kết quả mong đợi: Tạo task mới mã khác, reset trạng thái/tiến độ; "Sao chép" giữ người, "Tạo tương tự" bỏ người.
  - Evidence: `TC-UI-TD-13.png`

- [ ] **TC-UI-TD-14 — Không sửa checklist khi task đã đóng** · P2
  - Kết quả mong đợi: Với task đã đóng/hủy, khu nhiệm vụ con hiện "Không thể sửa nhiệm vụ con khi công việc đã đóng hoặc hủy."; task đã đóng có nút "Mở lại công việc" (chỉ admin thực hiện được).
  - Evidence: `TC-UI-TD-14.png`
