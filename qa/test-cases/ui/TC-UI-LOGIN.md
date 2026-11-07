# TC-UI-LOGIN — Đăng nhập / Đăng xuất

Route `/login`. Form prefill sẵn tài khoản mẫu (`admin@etms.local` / `Admin@123`) — xoá và nhập tài khoản QA thật khi test. Nút submit: **"Đăng nhập vào dashboard"**.

- [ ] **TC-UI-LOGIN-01 — Hiển thị trang đăng nhập** · P2
  - Tài khoản: — (chưa đăng nhập)
  - Thao tác: Mở `http://localhost:4200/login`.
  - Kết quả mong đợi: Thấy 2 cột — bên trái tiêu đề "Đăng nhập để kiểm thử workflow…" + thẻ "Tài khoản demo"; bên phải form "Đăng nhập hệ thống" với ô **Email**, **Mật khẩu**, link "Quên mật khẩu?", nút "Đăng nhập vào dashboard".
  - Evidence: `TC-UI-LOGIN-01.png`

- [ ] **TC-UI-LOGIN-02 — Đăng nhập thành công (admin)** · P1
  - Tài khoản: `qa.admin@etms.local` / `<configured-locally>`
  - Thao tác: Nhập email + mật khẩu → bấm "Đăng nhập vào dashboard".
  - Kết quả mong đợi: Không hiện hộp lỗi; **điều hướng vào ứng dụng** (Task Board `/tasks` hoặc Dashboard); header hiện tên user + vai trò "admin"; sidebar hiện nhóm **Quản trị** (admin mới thấy).
  - Evidence: `TC-UI-LOGIN-02.png`

- [ ] **TC-UI-LOGIN-03 — Email sai định dạng** · P2
  - Tài khoản: —
  - Thao tác: Nhập `abc` vào Email, chạm sang ô khác / submit.
  - Kết quả mong đợi: Dưới ô Email hiện "**Vui lòng nhập email hợp lệ.**"; không gọi API.
  - Evidence: `TC-UI-LOGIN-03.png`

- [ ] **TC-UI-LOGIN-04 — Bỏ trống mật khẩu** · P2
  - Thao tác: Nhập email hợp lệ, để trống mật khẩu, submit.
  - Kết quả mong đợi: Dưới ô Mật khẩu hiện "**Mật khẩu không được để trống.**"
  - Evidence: `TC-UI-LOGIN-04.png`

- [ ] **TC-UI-LOGIN-05 — Sai mật khẩu** · P1
  - Tài khoản: `qa.admin@etms.local` / mật khẩu sai
  - Thao tác: Submit.
  - Kết quả mong đợi: Hiện **hộp lỗi đỏ** với thông báo đăng nhập thất bại (vd "Email hoặc mật khẩu không đúng" / "Đăng nhập thất bại."); vẫn ở trang login.
  - Evidence: `TC-UI-LOGIN-05.png`

- [ ] **TC-UI-LOGIN-06 — Tài khoản bị khóa** · P1
  - Tài khoản: `qa.locked@etms.local` / `<configured-locally>`
  - Thao tác: Submit.
  - Kết quả mong đợi: Hiện hộp lỗi (không vào được hệ thống); vẫn ở `/login`.
  - Evidence: `TC-UI-LOGIN-06.png`

- [ ] **TC-UI-LOGIN-07 — Chặn truy cập khi chưa đăng nhập** · P1
  - Thao tác: Khi chưa đăng nhập, gõ thẳng URL `http://localhost:4200/tasks`.
  - Kết quả mong đợi: Bị điều hướng về `/login` (authGuard).
  - Evidence: `TC-UI-LOGIN-07.png`

- [ ] **TC-UI-LOGIN-08 — Đăng xuất** · P1
  - Tài khoản: bất kỳ đã đăng nhập
  - Thao tác: Bấm thẻ user ở góc phải header → dropdown → "Đăng xuất".
  - Kết quả mong đợi: Về `/login`; gõ lại `/tasks` bị đẩy về `/login` (session đã xoá).
  - Evidence: `TC-UI-LOGIN-08.png`

- [ ] **TC-UI-LOGIN-09 — Đã đăng nhập mở /login** · P3
  - Thao tác: Đang đăng nhập, mở `/login`.
  - Kết quả mong đợi: Tự điều hướng vào `/tasks` (không ở lại trang login).
  - Evidence: `TC-UI-LOGIN-09.png`
