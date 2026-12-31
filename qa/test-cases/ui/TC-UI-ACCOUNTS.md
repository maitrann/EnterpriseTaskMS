# TC-UI-ACCOUNTS: Tài khoản (P3-08)

Tự động: `accounts.spec.ts`. Chỉ chạy trên dữ liệu dùng xong bỏ, vì ca này tạo tài khoản thật.

- [ ] **TC-UI-ACC-01 — Tạo tài khoản, tự đổi mật khẩu, quản trị đặt lại** · P0
  - Thao tác: Quản trị viên tạo tài khoản; người mới đăng nhập bằng mật khẩu tạm và bị buộc đổi mật khẩu (thử nhập sai mật khẩu hiện tại trước); quản trị viên đặt lại mật khẩu.
  - Kết quả mong đợi: Mật khẩu tạm không hiện lại sau khi lưu; nhập sai mật khẩu hiện tại thì bị từ chối; sau khi đặt lại, mật khẩu tự đặt không dùng được nữa.
- [ ] **TC-UI-ACC-02 — Email trùng và người không có quyền** · P1
  - Kết quả mong đợi: Báo "Email này đã có tài khoản." và giữ nội dung đã nhập; API trả 403 cho trưởng phòng, 401 khi chưa đăng nhập.
