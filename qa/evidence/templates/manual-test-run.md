# Manual Test Run — <Module> — <yyyy-MM-dd>

| | |
| --- | --- |
| Người test | |
| Ngày giờ | |
| Build/commit | |
| Môi trường | https://localhost:7154 (Development) |
| Đường cấp tài khoản | (A) Supabase Auth / (B) Bypass local |
| Ghi chú chung | |

## Kết quả theo test case

| Test Case ID | Tài khoản (role) | Request (method + path) | Status nhận | Kỳ vọng | Pass/Fail | Evidence (file/ảnh) | Ghi chú / Defect |
| --- | --- | --- | :-: | :-: | :-: | --- | --- |
| TC-___-01 | | | | | | | |
| TC-___-02 | | | | | | | |
| TC-___-03 | | | | | | | |

## Tổng kết đợt

- Tổng ca chạy: 
- Pass: 
- Fail: 
- Blocked/Skip (N/A — tính năng chưa triển khai): 
- Defect mới (link `../../defects/`): 

## Kết luận

> (Đạt / Không đạt exit criteria; rủi ro còn lại; đề xuất.)

## Baseline và manifest dữ liệu

- Snapshot trước Auth/seed, sau seed, sau teardown (đường dẫn):
- Project/database, thời điểm backup/PITR quan sát được:
- Auth user được giữ lại; profile/role/scope trước và sau seed:

| Entity | ID chính xác | Creator/user QA | Được tạo hay đã tồn tại trước run? | Trạng thái/quyền trước run | Cleanup/khôi phục | Evidence |
| --- | --- | --- | --- | --- | --- | --- |
| task | | | | | Archive qua API | |
| department | | | | | Deactivate phòng nháp qua API | |
| user role/scope/profile | | | | | Giữ fixture hoặc phục hồi đúng baseline | |

Không lưu token/mật khẩu. Task mã CV-* vẫn phải ghi ID; không cleanup theo wildcard. Sau teardown ghi kết quả so sánh ID/revision task gốc, phần dữ liệu QA giữ lại và mọi chênh lệch chưa giải thích.
