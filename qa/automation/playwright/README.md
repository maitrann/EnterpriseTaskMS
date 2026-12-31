# ETMS UI E2E (Playwright)

Kịch bản theo `../../test-cases/ui/`, thao tác trên app thật như người dùng.

## Chạy trên môi trường riêng (nên dùng)
```powershell
./scripts/Test-Playwright.ps1                                   # chạy cả bộ
./scripts/Test-Playwright.ps1 -Arguments 'e2e/login.spec.ts'    # chạy 1 file
```
Lệnh này dựng PostgreSQL tạm có dữ liệu demo, API và web riêng, chạy bằng Microsoft Edge rồi xóa hết. Không đụng tới Supabase, và app đang mở ở cổng 7154/4200 vẫn dùng bình thường. Cần chạy `npm ci` trong thư mục này và `enterprise-task-ms`, cùng chứng chỉ phát triển của .NET (`dotnet dev-certs https --trust`). Kết quả nằm trong `.test-artifacts/playwright` (nhật ký, báo cáo HTML, ảnh và trace của ca hỏng).

**Giới hạn:** phần đăng nhập và lưu tệp của Supabase được giả lập, nên bộ này không kiểm tra giới hạn tần suất, quy tắc mật khẩu hay chính sách lưu trữ của Supabase thật. Bộ này cũng chạy trong CI mỗi lần push.

## Chạy trên máy chủ đang mở
> Các ca tạo, khóa và xóa dữ liệu thật. Đừng chạy cả bộ trên cơ sở dữ liệu demo.

## Cài đặt
```powershell
cd qa\automation\playwright
npm install
npx playwright install chromium
```

## Tiền điều kiện khi chạy
1. Backend chạy `https://localhost:7154` (Development), DB Healthy.
2. Frontend chạy `http://localhost:4200` (`cd enterprise-task-ms; npm start`).
3. 8 tài khoản QA đã tồn tại (xem `../../01-test-accounts.md`); `qa.locked` đang khóa.

## Chạy
```powershell
npm test                 # chạy toàn bộ e2e
npm run report           # mở báo cáo HTML
npx playwright test e2e/login.spec.ts   # chạy 1 file
```

## Cấu trúc
- `playwright.config.ts` — baseURL `http://localhost:4200`, `ignoreHTTPSErrors`, screenshot on, trace. `fullyParallel: false` để tránh đụng dữ liệu trên Supabase thật (bật song song nếu dùng DB test riêng).
- `fixtures/auth.ts` — `loginAs(page, role)` (auth nhanh qua API + localStorage), `ACCOUNTS`, `shot(page, caseId)` chụp evidence theo ID ca.
- `e2e/login.spec.ts` — **mẫu**: TC-UI-LOGIN (form thật) + 2 ca Dashboard (auth nhanh). Nhân bản mẫu này cho từng file `TC-UI-*.md`.

## Quy ước
- Mỗi `test()` = 1 ca `TC-UI-xxx-nn`, tiêu đề test chứa đúng ID.
- Evidence ảnh → `../../evidence/runs/<yyyy-MM-dd>-ui-pw/<ID>.png` (hàm `shot`).
- Selector/nhãn thật: `../SELECTORS.md`. App không có `data-testid` → dùng `getByRole/getByText/getByPlaceholder`.
- Dữ liệu test tạo mới nên prefix `SMOKE`/`PW` để dọn bằng `../../scripts/teardown-test-data.sql`.
