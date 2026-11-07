# Evidence

Nơi lưu **bằng chứng local** của các đợt test. Repository chỉ giữ README và template; `runs/`, ảnh, response dump và log không được commit. Tài liệu progress công khai ghi kết quả tóm tắt và lệnh tái chạy, không thay thế raw evidence khi nghiệm thu nội bộ.

## Cấu trúc

- `templates/manual-test-run.md` — mẫu phiếu ghi kết quả một đợt test thủ công. Copy vào `runs/<ngày>/` rồi điền.
- `templates/bug-report.md` — mẫu phiếu lỗi. Mỗi FAIL tạo 1 phiếu trong `../defects/`.
- `runs/` — kết quả theo đợt. `Invoke-ApiSmoke.ps1` tự tạo `runs/smoke-<timestamp>/` (README.md + *.json). Đợt thủ công: tạo `runs/<yyyy-MM-dd>-<tên>/` chứa phiếu + ảnh chụp + log.

## Quy ước đặt tên run

```
runs/2026-10-22-smoke-rbac/        # chạy smoke
runs/2026-10-22-manual-task/       # test thủ công module TASK
    ├── manual-test-run.md
    ├── TC-TASK-20-archive.png
    └── network-log.har
```

## Checklist evidence tối thiểu cho mỗi test case

- [ ] ID test case + tiêu đề
- [ ] Ngày giờ + người test + tài khoản (role)
- [ ] Request: method + URL + body (ẩn token)
- [ ] Response: HTTP status + body rút gọn
- [ ] Ảnh chụp UI (nếu là ca E2E) hoặc trích log
- [ ] Kết quả: Pass / Fail (+ link phiếu lỗi nếu Fail)
