# Smoke thật với Supabase Auth — 2026-10-22

Đã lưu cấu hình vào .NET user-secrets của backend, không ghi khóa vào repo/evidence. Supabase publishable key được ánh xạ vào Supabase:AnonKey theo code hiện tại; secret key dành cho helper Admin API. Bypass tắt. JWKS URL chỉ được lưu cấu hình, backend vẫn phát/xác minh JWT riêng của ứng dụng.

## Kết quả

- Baseline trước tạo Auth user: 3 task active, 4 subtask, 7 profile, 7 department (6 active).
- Tạo đủ 8 user qua Supabase Admin API, email được xác nhận; manifest created-auth-users.json. Snapshot profile trước seed: profiles-before-seed.json.
- Seed transaction thành công. Mỗi QA user có đúng một role dự kiến; roles-after-seed.json. qa.locked inactive.
- Smoke qua backend HTTPS, đăng nhập mật khẩu thật: 8/8 kết quả login đúng kỳ vọng (7 thành công, locked 401); 22/22 probe PASS, 0 FAIL, 0 SKIP. Xem smoke-20261022-142019/.
- Probe tạo task thực sự tạo SMOKE-create; ID 201a95ed-27e8-4cb9-bb13-8bcbd9fa0245, creator qa.manager.it. Task này và 3 task seed đã archive qua API admin; không physical DELETE.
- Sau cleanup: 7 task tổng, 3 active; 4 subtask; 15 profile; 7 department, 6 active. Ba task gốc còn active và revision giữ nguyên 0. Xem after-cleanup.json và task-manifest.json; snapshot đầy đủ sau cleanup ở ../live-20261022-072339/baseline-before.json.
- Giữ tám tài khoản/role/scope để tái sử dụng; qa.locked vẫn khóa. Không thay code sản phẩm.

## Giới hạn và sự cố công cụ

Chưa browser E2E trên DB thật, chưa chạy toàn bộ test case P1-06/RLS/trigger. Smoke allowed-mode không phải nghiệm thu chức năng đầy đủ. Chưa xác minh backup/PITR. Smoke đăng nhập tạo refresh session; script chưa logout toàn bộ session, không tuyên bố đã dọn các session này. Session cleanup cuối cùng đã logout 204.

Lần cleanup dùng HTTP bị redirect làm mất Bearer, nhận 401, đã sửa helper dùng HTTPS. Gọi lại archive task đã archive nhận 404 theo policy; snapshot cuối xác nhận 4 task QA đều archive. Automatic approval review đã từ chối cleanup bằng điều kiện tên/thời gian vì phạm vi chưa đủ chặt; sau đó tra cứu chỉ đọc và giới hạn đúng ID smoke trước cleanup.

Khóa quản trị đã xuất hiện trong chat: cần thu hồi/rotate ở Supabase sau kiểm thử và cập nhật user-secrets bằng khóa mới, không gửi lại khóa trong chat.
