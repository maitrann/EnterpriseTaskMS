# ETMS UI E2E (Playwright) — starter

Bộ khung để Antigravity (hoặc bạn) mở rộng thành bộ UI test đầy đủ theo `../../test-cases/ui/`.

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
