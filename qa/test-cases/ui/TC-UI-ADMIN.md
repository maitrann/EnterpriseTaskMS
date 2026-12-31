# TC-UI-ADMIN — Quản trị User & Department (admin-only)

Routes `/admin/users`, `/admin/departments` (adminGuard). Dùng `qa.admin`. Thông báo thao tác hiện dạng dải: "notice success" (xanh) / "notice error" (đỏ).

## Quản trị User — `/admin/users`

- [ ] **TC-UI-ADM-01 — Hiển thị bảng user** · P1
  - Thao tác: Mở `/admin/users`.
  - Kết quả mong đợi: Hero "Người dùng, role và scope phòng ban"; summary "Tổng user / Đang hoạt động / Đã khóa"; bảng PrimeNG cột "Người dùng / Trạng thái / Roles / Department scopes / Thao tác"; phân trang "Hiển thị {first}-{last} / {totalRecords}". Trạng thái hiện tag **Active (xanh)** / **Locked (đỏ)**; dòng của chính mình có pill "Đang đăng nhập".
  - Evidence: `TC-UI-ADM-01.png`

- [ ] **TC-UI-ADM-02 — Tìm kiếm + lọc trạng thái** · P2
  - Thao tác: Nhập email/họ tên vào ô tìm, chọn "Trạng thái", bấm "Áp dụng".
  - Kết quả mong đợi: Bảng lọc theo điều kiện (server-side lazy); nếu rỗng hiện "Không có user phù hợp với bộ lọc hiện tại."
  - Evidence: `TC-UI-ADM-02.png`

- [ ] **TC-UI-ADM-03 — Khóa / Mở khóa user** · P1
  - Thao tác: Ở 1 user khác (vd `qa.watcher`) bấm "Khóa" → rồi "Mở khóa".
  - Kết quả mong đợi: Hiện notice success; tag đổi Active↔Locked. (Có thể kiểm chéo: user vừa khóa đăng nhập → 401.)
  - Evidence: `TC-UI-ADM-03.png`

- [ ] **TC-UI-ADM-04 — Không thao tác trên chính mình** · P1
  - Kết quả mong đợi: Ở dòng admin đang đăng nhập, các nút Khóa/Gán role/Gán scope/xóa role đều **bị disable** (chống tự khóa / mất quyền); không có nút "Đặt lại mật khẩu"; nút "Sửa" vẫn dùng được.
  - Evidence: `TC-UI-ADM-04.png`

- [ ] **TC-UI-ADM-05 — Gán / gỡ role** · P1
  - Thao tác: Ở 1 user: chọn role ở "Chọn role" → "Gán"; rồi bấm "x" trên chip role để gỡ.
  - Kết quả mong đợi: Notice success; chip role cập nhật; số "{n} role" đổi.
  - Evidence: `TC-UI-ADM-05.png`

- [ ] **TC-UI-ADM-06 — Gán / gỡ department scope** · P1
  - Thao tác: Chọn phòng ban ở "Chọn phòng ban" → "Gán"; gỡ bằng "x".
  - Kết quả mong đợi: Notice success; chip scope cập nhật. (Kiểm chéo: scope mới ảnh hưởng phạm vi task user đó thấy.)
  - Evidence: `TC-UI-ADM-06.png`

## Quản trị Department — `/admin/departments`

- [ ] **TC-UI-ADM-07 — Hiển thị + form** · P1
  - Thao tác: Mở `/admin/departments`.
  - Kết quả mong đợi: Summary "Tổng / Đang hoạt động / Đã vô hiệu hóa"; form "Thêm phòng ban" (Company, Mã phòng ban, Tên, Phòng ban cha, Manager, Mô tả); bảng cột "Phòng ban / Parent / Manager / Số liệu / Trạng thái / Thao tác"; tag Active/Inactive.
  - Evidence: `TC-UI-ADM-07.png`

- [ ] **TC-UI-ADM-08 — Tạo phòng ban** · P1
  - Thao tác: Nhập Mã + Tên (vd code `QAUI`, tên "QA UI Dept") → "Tạo phòng ban".
  - Kết quả mong đợi: Notice success; phòng ban mới xuất hiện trong bảng.
  - Evidence: `TC-UI-ADM-08.png`

- [ ] **TC-UI-ADM-09 — Trùng mã/tên** · P1
  - Thao tác: Tạo lại phòng ban trùng code hoặc tên trong cùng company.
  - Kết quả mong đợi: Hiện **notice error** (xung đột trùng), không tạo.
  - Evidence: `TC-UI-ADM-09.png`

- [ ] **TC-UI-ADM-10 — Sửa + chọn Manager/Parent** · P2
  - Thao tác: Bấm "Sửa" 1 phòng ban → đổi Manager / Phòng ban cha → "Cập nhật phòng ban". (Company bị khóa khi sửa.)
  - Kết quả mong đợi: Notice success; bảng cập nhật Parent/Manager.
  - Evidence: `TC-UI-ADM-10.png`

- [ ] **TC-UI-ADM-11 — Chặn chu trình / self-parent** · P1
  - Thao tác: Đặt phòng ban cha = chính nó, hoặc tạo vòng cha-con.
  - Kết quả mong đợi: Hiện **notice error** (xung đột cấu trúc), không lưu.
  - Evidence: `TC-UI-ADM-11.png`

- [ ] **TC-UI-ADM-12 — Vô hiệu hóa (và ràng buộc)** · P1
  - Thao tác: Bấm "Vô hiệu hóa" một phòng ban nháp không có task/child; rồi thử trên phòng còn task/child active.
  - Kết quả mong đợi: Phòng nháp → Inactive (notice success); phòng còn task/child active → **notice error** (không cho vô hiệu). Nút "Vô hiệu hóa" disable với phòng đã Inactive.
  - Evidence: `TC-UI-ADM-12.png`

- [ ] **TC-UI-ADM-13 — Hiện phòng đã vô hiệu** · P3
  - Thao tác: Tick "Hiển thị phòng ban đã vô hiệu hóa".
  - Kết quả mong đợi: Bảng hiện cả phòng Inactive.
  - Evidence: `TC-UI-ADM-13.png`
