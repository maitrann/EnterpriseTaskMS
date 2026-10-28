# Rà soát QA kit — 2026-10-22

Phạm vi: rà soát tĩnh script smoke/seed, hướng dẫn môi trường và đối chiếu luồng đăng nhập với code hiện tại. Chưa chạy nghiệm thu toàn bộ khoảng 95 test case.

Đã sửa:
- Smoke chỉ chấp nhận HTTP status trong expected, kể cả mode allowed; lỗi kết nối/5xx không được PASS.
- Login 200 phải có access token; login FAIL hoặc probe SKIP làm run kết thúc lỗi.
- Seed trong transaction, kiểm tra đủ tám profile và phòng DEMO IT/HR trước khi sửa dữ liệu; local shim chạy riêng trước trên DB dùng-rồi-bỏ.
- Sửa đường dẫn lệnh từ repo root, hướng dẫn psql dùng service thay connection string Npgsql, npm ci và yêu cầu tắt bypass khi kiểm thử Supabase thật.

Kiểm chứng đã chạy: parse PowerShell thành công; mô phỏng HTTP bằng hàm Invoke-WebRequest cục bộ (không gọi API/DB): tám login đúng oracle, toàn bộ 22 probe trả 500 đều FAIL, process exit 1. Evidence thô ở .test-artifacts/qa-oracle-500/ (ignored). Đây là kiểm tra oracle của công cụ QA, không phải kết quả smoke sản phẩm.

Chưa kiểm chứng: thực thi SQL seed, sự tồn tại tám tài khoản Supabase, quyền/scope thực tế sau seed, browser smoke trên DB hiện hữu. Chưa thay code sản phẩm trong lần rà soát này. Migration 0006 đã áp dụng ở đợt P1-06 trước, không chạy lại trong đợt này.

Bước tiếp: xác nhận tài khoản đã được tạo qua Supabase Auth và bypass tắt; sau đó seed role/scope đúng môi trường và chạy smoke thật. Lưu ý seed hiện bổ sung role/scope, không xóa các quyền dư đã có; phải đối chiếu ma trận quyền thực tế trước khi kết luận test âm có giá trị. Smoke có thể tạo task SMOKE-create và refresh session; cần ghi nhận/lưu trữ dữ liệu thử sau run.

## Bổ sung kiểm soát trước run

Đã thêm baseline-snapshot.sql, teardown-test-data.sql, manifest trong mẫu run và thứ tự chạy trong hướng dẫn. Teardown chỉ lập kế hoạch archive qua API và gỡ đúng role/scope mới thêm theo manifest; mặc định rollback. Không xóa task/auth user/profile, không quét CV-* để dọn. TC-SEC-09 có probe DELETE theo UUID QA trong transaction luôn rollback.

Kiểm chứng lần bổ sung: đối chiếu tên cột/kiểu ID với migration 0001/0005 và task query; kiểm tra tĩnh UTF-8 bảy file, rollback mặc định và không có DELETE task/wildcard CV trong teardown. Chưa chạy SQL hoặc test trên DB thật; không thay code sản phẩm. Người dùng xác nhận tám tài khoản Auth chưa được tạo.
