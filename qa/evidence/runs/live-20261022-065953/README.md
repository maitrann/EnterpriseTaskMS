# Live QA run — baseline trước Auth/seed

Thời điểm DB: 2026-10-22 06:59:55 UTC (13:59:55 Asia/Bangkok).

Đã thực thi baseline-snapshot.sql qua Npgsql bằng cấu hình DB hiện hữu, transaction Repeatable Read Read Only. Kết quả chi tiết: baseline-before.json.

| Entity | Tổng | Active |
| --- | ---: | ---: |
| tasks | 3 | 3 |
| subtasks | 4 | 4 (đếm toàn bộ, không có trạng thái active riêng) |
| profiles | 7 | 7 |
| departments | 7 | 6 |

Ba task gốc có revision 0; không có profile trong danh sách tám email QA. Chưa tạo Auth user, chưa seed, chưa smoke hoặc mutation trên DB. Không thay code sản phẩm.

Trở ngại: cấu hình hiệu lực của backend Development không có Supabase:Url, Supabase:AnonKey hay khóa Admin API; Auth:AllowProfilePasswordBypass không bật. Vì vậy chưa thể tạo Auth user hoặc kiểm thử đăng nhập mật khẩu thật. Không dùng SQL shim trên Supabase. Không lưu secret vào evidence.

Cần cấu hình Supabase URL + AnonKey cho backend và quyền tạo user qua Admin API (service_role/secret key lưu trong user-secrets), hoặc tạo tám user qua Dashboard. Không gửi secret trong chat. Khi có cấu hình, chụp lại baseline ngay trước mutation nếu đã có thay đổi kể từ snapshot này, rồi tạo Auth user, snapshot trước seed, seed, smoke và archive dữ liệu thử theo manifest.

Chưa xác minh trạng thái backup/PITR vì không có quyền Dashboard/Management API; snapshot số đếm không phải bản backup.
