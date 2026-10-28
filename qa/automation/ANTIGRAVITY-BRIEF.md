# Antigravity Brief — Tự động hoá UI test (Playwright) cho ETMS

Tài liệu giao việc cho agent (Antigravity) để sinh và chạy bộ **UI/E2E Playwright** từ test case có sẵn. Đọc cùng: `SELECTORS.md` (nhãn/selector/bẫy thật) và `../test-cases/ui/*` (ca kiểm thử + kết quả mong đợi).

## 1. Bối cảnh dự án
- Full-stack: **ASP.NET Core 10 API** (`backend/EnterpriseTask`) + **Angular 21** (`enterprise-task-ms`) + **Supabase PostgreSQL**.
- Frontend chạy `http://localhost:4200`; backend `https://localhost:7154` (Development). Chi tiết: `../03-environment-setup.md`.
- Trạng thái tính năng: P0→P1-06 đã xong; P2–P5 (file/realtime/notification/report/AI) **chưa có runtime** → không viết test kỳ vọng cho chúng. Xem `../04-traceability-matrix.md`.

## 2. Nguồn chân lý cho test
- **Ca kiểm thử + kết quả mong đợi**: `../test-cases/ui/` (8 file, ~71 ca, mỗi ca có Tài khoản/Tiền điều kiện/Thao tác/Kết quả mong đợi/Evidence).
- **Selector & nhãn thật, auth, bẫy**: `SELECTORS.md`. App **không có `data-testid`** → dùng `getByRole`/`getByText` với nhãn tiếng Việt trong SELECTORS.
- **Tài khoản test (8 role)**: `../01-test-accounts.md` (email/mật khẩu/role/scope).
- **Ma trận quyền**: `../02-rbac-permission-matrix.md`.

## 3. Yêu cầu kỹ thuật Playwright
- Dự án Playwright **đã có sẵn** tại `qa/automation/playwright/`: `playwright.config.ts`, `fixtures/auth.ts` (`loginAs`/`shot`/`ACCOUNTS`), `package.json`, và **8 file spec skeleton** trong `e2e/` với **71 `test()`** đã có ID + tiêu đề + `loginAs(role)` + `goto(route)` + selector gợi ý (comment) + `await shot('ID')`; phần assert để trống dưới `// TODO`. Nhiệm vụ là **điền assertion**, không tạo lại.
- `use`: `baseURL: 'http://localhost:4200'`, **`ignoreHTTPSErrors: true`** (API https tự ký), `screenshot: 'on'`, `trace: 'on-first-retry'`, `video: 'retain-on-failure'`.
- **Auth nhanh theo role**: dùng helper trong `fixtures/auth.ts` — gọi API `POST /api/auth/login` rồi set 3 key localStorage (`etms-auth-token`, `etms-refresh-token`, `etms-auth-user`) qua `addInitScript`, tránh đăng nhập UI lặp lại. Chỉ test `TC-UI-LOGIN` mới thao tác form login thật.
- **Evidence = ảnh từng màn**: mỗi test chụp `await page.screenshot({ path: ... })` với tên **theo ID ca** (vd `TC-UI-TB-08.png`) vào `qa/evidence/runs/<yyyy-MM-dd>-ui-pw/`. Bật `trace` để debug.
- Một file spec cho mỗi file TC-UI (login.spec.ts, dashboard.spec.ts, taskboard.spec.ts, taskdetail.spec.ts, projects.spec.ts, departments.spec.ts, idr.spec.ts, admin.spec.ts). Mỗi `test()` ứng với 1 ca `TC-UI-xxx-nn`, tiêu đề test chứa đúng ID đó.

## 4. Quy tắc assert
- Assert theo **Kết quả mong đợi** trong test case, dùng nhãn thật ở `SELECTORS.md` (vd `expect(page.getByRole('button',{name:'Đăng nhập vào dashboard'}))`).
- Tôn trọng **phân quyền**: ẩn menu admin với non-admin; `/admin/*` redirect `/dashboard` cho non-admin; scope dữ liệu theo phòng ban.
- **⚠️ canEditTask gate theo phòng ban, không theo permission**: watcher cùng phòng CÓ THỂ kéo-thả trên FE nhưng API trả 403 → assert là thao tác thất bại/revert + thông báo lỗi (không assert "nút bị khoá"). Ghi lại như điểm nghi defect.
- Các tính năng chưa có runtime (thông báo realtime, search header, `/departments` mẫu, đính kèm/report/AI) → **skip hoặc chỉ assert trạng thái tĩnh**, không coi là FAIL.
- Ca "phá" (archive/lock/deactivate) chỉ chạm **dữ liệu QA** (`QA-*`, phòng nháp); tạo dữ liệu test prefix `SMOKE`/`PW` để dọn được bằng `../scripts/teardown-test-data.sql`.

## 5. Tiền điều kiện khi chạy
1. Backend chạy (`dotnet run ... --launch-profile https`), `GET /api/health/database` = Healthy.
2. Frontend chạy (`npm start`), mở được `http://localhost:4200`.
3. 8 tài khoản QA đã tồn tại (đã tạo trên Supabase Auth — xem `../01-test-accounts.md`). `qa.locked` đang bị khóa.
4. (Tùy chọn) seed dữ liệu: `../scripts/setup-test-accounts.sql` + `seed-confidential-task-v2.sql` cho ca liên quan.

## 6. Prompt để dán vào Antigravity

```
Bạn là QA automation engineer. Repo: EnterpriseTaskMS (Angular 21 FE tại enterprise-task-ms, ASP.NET Core API tại backend/EnterpriseTask, Supabase).
Nhiệm vụ: HOÀN THIỆN bộ UI E2E Playwright ĐÃ CÓ SẴN SKELETON — điền assertion cho từng test, chạy, chụp ảnh từng màn, báo cáo. KHÔNG viết lại từ đầu, KHÔNG đổi ID test.

ĐỌC TRƯỚC (bắt buộc, đúng thứ tự):
1. qa/automation/ANTIGRAVITY-BRIEF.md   (ngữ cảnh + quy tắc)
2. qa/automation/SELECTORS.md           (route, auth, nhãn/selector thật, bẫy)
3. qa/test-cases/ui/*.md                (71 ca + KẾT QUẢ MONG ĐỢI, mỗi ca ID TC-UI-xxx-nn)
4. qa/01-test-accounts.md               (8 tài khoản: email/mật khẩu/role/scope)
5. qa/02-rbac-permission-matrix.md      (kỳ vọng phân quyền)

HIỆN TRẠNG (dùng lại — đừng tạo trùng):
- qa/automation/playwright/ : playwright.config.ts, fixtures/auth.ts (loginAs, shot, ACCOUNTS), package.json.
- qa/automation/playwright/e2e/*.spec.ts : 8 file, 71 test() đã có ID + tiêu đề + loginAs(role) + goto(route) + selector gợi ý (comment) + await shot('ID'); phần assert để trống dưới // TODO. Vài ca (login, dashboard) đã implement làm mẫu.

LÀM:
- cd qa/automation/playwright; npm install; npx playwright install chromium.
- Với MỖI test có // TODO: điền assertion đúng theo "Kết quả mong đợi" của ca tương ứng trong qa/test-cases/ui/, dùng nhãn tiếng Việt thật trong SELECTORS.md (ưu tiên getByRole/getByText/getByPlaceholder; app KHÔNG có data-testid). Giữ nguyên ID test, giữ await shot('ID').
- Tôn trọng bẫy (SELECTORS.md): baseURL http://localhost:4200 (không 127.0.0.1); ignoreHTTPSErrors cho API https; adminGuard redirect /dashboard cho non-admin; canEditTask gate theo PHÒNG BAN → watcher cùng phòng kéo-thả được trên FE nhưng API trả 403 (assert thao tác thất bại/revert + báo lỗi, KHÔNG assert nút bị khoá; ghi vào báo cáo là nghi defect); tính năng chưa có runtime (thông báo realtime, search header, /departments mock, đính kèm/report/AI) thì assert tĩnh hoặc test.skip kèm lý do.
- Dữ liệu test tạo mới prefix SMOKE hoặc PW (dọn bằng qa/scripts/teardown-test-data.sql). Ca phá (archive/lock/deactivate) CHỈ chạm dữ liệu QA (QA-*, phòng nháp), không đụng dữ liệu thật khác. Đây là Supabase production → giữ fullyParallel:false (đã set).
- Nếu một ca phụ thuộc trạng thái dữ liệu chưa chắc có (vd task đã đóng cho TD-14, dự án rỗng cho PRJ-05), tự seed tối thiểu qua API hoặc đánh dấu test.fixme với lý do rõ ràng — đừng để test đỏ giả.
- KHÔNG sửa code sản phẩm. Muốn selector ổn định hơn thì LIỆT KÊ data-testid đề xuất trong báo cáo, đừng tự thêm trừ khi được đồng ý.

CHẠY & GIAO NỘP:
- npx playwright test  (và npx playwright show-report).
- Ảnh evidence: qa/evidence/runs/<yyyy-MM-dd>-ui-pw/<ID ca>.png (hàm shot đã lo).
- Báo cáo ngắn (markdown): bảng ID ca -> PASS/FAIL/skip; danh sách điểm nghi defect (nhất là canEditTask ở TB-09); danh sách data-testid nên thêm; ca nào phải seed/fixme và vì sao.
```

## 7. Mình (assistant) có thể làm thêm gì
- Viết sẵn **skeleton toàn bộ spec** (file + danh sách `test()` theo từng ID, kèm selector gợi ý) để Antigravity chỉ việc điền assertion — giảm rủi ro nó hiểu sai nhãn.
- Đề xuất **danh sách `data-testid`** nên thêm vào template (kèm vị trí) nếu bạn muốn selector bền hơn.
- Bổ sung **auth `storageState` theo role** (file JSON) nếu muốn chạy song song nhanh hơn addInitScript.
