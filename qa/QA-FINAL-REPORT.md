# Báo cáo QA cuối — Enterprise Task Management System (ETMS)

| | |
| --- | --- |
| Dự án | EnterpriseTaskMS — ASP.NET Core 10 API + Angular 21 + Supabase PostgreSQL |
| Baseline sản phẩm | P0 → P1-06 hoàn thành (xem `../docs/progress/`, `04-traceability-matrix.md`) |
| Môi trường kiểm thử | **Supabase thật (project production "TranSystem")**; API `https://localhost:7154`, FE `http://localhost:4200` |
| Loại kiểm thử | API (RBAC/IDOR/scope/confidential), Boundary (BVA), UI/E2E (Playwright) |
| Kỳ kiểm thử | 2026-10-22 → 2026-10-28 |
| Người thực hiện | QA (bán tự động) + Antigravity/Playwright cho UI |
| Kết luận | Không phát hiện defect sản phẩm. Sau rà soát `evidence/review-2026-10-27.md`, các assertion UI đã được siết chặt và **chạy lại XANH 2026-10-28** (boundary 35/35, admin 13/13, taskdetail 14/14, idr 8/8). Còn nợ: fixture seed phiếu IDR để IDR-04/07/08 tất định hoàn toàn. |

---

## 1. Phạm vi

**Trong phạm vi (đã có runtime):** Auth/session, RBAC theo role + scope phòng ban + IDOR + confidential concealment, Task lifecycle (CRUD/revision/status/archive/duplicate), Subtask + tiến độ cha, Paging/filter/search server-side, User admin, Department hierarchy, Inter-department requests, boundary validation, và toàn bộ UI 8 màn hình.

**Ngoài phạm vi (chưa triển khai — đánh dấu N/A, không tính FAIL):** file upload/storage (P2-02), comments mentions/visibility nâng cao (P2-01), audit UI đầy đủ (P2-03), notifications/SignalR/email (P2-04), scheduled jobs (P3-01), server-side dashboards (P3-02), report/export (P3-03), toàn bộ AI (P4/P5), role/permission catalog CRUD, kiểm thử tải/stress, và xác minh đầy đủ hosted Supabase RLS production.

## 2. Tài khoản kiểm thử (8 role)

`admin / director / manager(IT) / manager(HR) / employee(IT) / employee(HR) / watcher / employee(khóa)` — chi tiết email/mật khẩu/scope ở `01-test-accounts.md`. Tạo qua Supabase Auth; `qa.locked` ở trạng thái khóa.

## 3. Kết quả tổng hợp

| Bộ kiểm thử | Phạm vi | Kết quả | Evidence |
| --- | --- | :-: | --- |
| **API Smoke (RBAC)** | Login 8 role + 22 probe phân quyền | **Login 8/8, Probe 22/22 PASS** | `evidence/runs/smoke-20261022-155822/` |
| **API Full (RBAC + IDOR/scope/confidential)** | 8 login + 22 RBAC + 11 IDOR (+2 INFO) | **41/41 PASS** (gồm & thay thế smoke) | `evidence/runs/full-20261023-104738/` |
| **Boundary (BVA)** | 35 ca biên theo ràng buộc code | **35/35 PASS** (oracle exact, 2026-10-28) | `evidence/runs/boundary-20261028-101617/` |
| **UI/E2E (Playwright)** | 71 ca × 8 màn hình | **71/71 PASS** — nhóm siết lại (admin/taskdetail/idr) đã re-run xanh 2026-10-28 | `automation/evidence/runs/2026-10-28-ui-pw/` |

> Trình bày theo từng bộ, **không gộp** thành một con số (smoke bị run full bao trùm nên cộng dồn sẽ trùng): run **full cuối** = 41 kiểm tra API (8+22+11); **boundary** 35; **UI/E2E** 71. Sau rà soát 2026-10-27, nhóm assertion phụ đã được siết chặt và chạy lại xanh 2026-10-28 (admin 13/13 gồm ADM-11/12, taskdetail 14/14 gồm P1-06 TD-10/11 tất định, idr 8/8). Xem §4 và `evidence/review-2026-10-27.md`.

### 3.1 API — RBAC & phân quyền (đã kiểm chứng)
- Chặn chưa đăng nhập (401), phân quyền theo role (watcher không mutate, employee không assign, non-admin kể cả director không vào admin API → 403), validation (pageSize 101 → 400), health anonymous (200).
- `qa.locked` đăng nhập → 401 (đúng).

### 3.2 API — IDOR / scope / confidential (đã kiểm chứng)
- Đọc/ghi task cross-department → **404/403** (che giấu); không rò rỉ qua list/COUNT (`leak=0` cả hai chiều).
- Confidential: admin/director + creator/reporter/assignee thấy (200); người không liên quan kể cả cùng phòng → **404**.
- **Archived concealment**: task đã lưu trữ bị che với **mọi** actor kể cả admin (đúng thiết kế).
- Đối chiếu nguồn: `PostgresTaskQueries.ScopeSql` + `can_access_task()` (migration 0005) khớp hành vi quan sát.

### 3.3 Boundary (BVA) — theo đúng DataAnnotations
Phân trang (pageSize 0/1/100/101, page 0/1/deep), search 200/201, statusIds 1&9/10, sort/direction allowlist, dueFrom>dueTo; create/update task (title rỗng/300/301, progress -1/0/100/101, estHours<0, statusId/expectedRevision bắt buộc, due<start); comment 10000/10001; subtask (title rỗng/301/trắng, progress -1/101, clear mâu thuẫn, progress-done bất nhất); route GUID sai → 404; login thiếu field → 400. **Tất cả trả đúng mã kỳ vọng.**

### 3.4 UI/E2E (Playwright) — 8 màn hình
Login/Dashboard/Task Board/Task Detail/Projects/Departments/IDR/Admin. Các ca tương tác/destructive có assertion thật: kéo-thả trạng thái, watcher-drag bị chặn, employee-transfer bị chặn, subtask + **tiến độ cha tất định (0/100/50, manual không bị ghi đè, auto tính lại, reload)**, archive, deactivate phòng ban (ràng buộc active-task + thành công), self-parent bị loại ở dropdown. Auth nhanh qua API + localStorage; dữ liệu seed tất định (`PW-TASK-*`, `PW-TASK-P106-*`, phòng `AAA Busy/Draft`). Mutation khoanh về QA fixture (không nhắm `.first()`/người·phòng thật).

## 4. Phát hiện & quan sát

| # | Nội dung | Đánh giá |
| --- | --- | --- |
| F1 | `canEditTask` (FE) gate theo **phòng ban**, không theo permission → watcher cùng phòng **khởi động kéo được trên FE**. | **Không phải defect**: API trả 403, FE hiện "Bạn không có quyền" và task **không chuyển cột** (đã verify TB-09). Là lựa chọn UX; có thể cân nhắc disable kéo cho role không đủ quyền để UX rõ hơn. |
| F2 | Phân tầng truy cập: **confidential chưa archive** mở cho admin/director + creator/reporter/assignee (evidence admin confidential = **200**); người không liên quan kể cả cùng phòng → 404. **Task đã archive** bị che với **mọi** actor **kể cả admin** → 404. | Đúng thiết kế, khớp `can_access_task()` (migration 0005). Đính chính bản trước: admin/director **vẫn thấy** confidential chưa archive; chỉ "archived ẩn với tất cả" mới áp dụng cho admin. |
| F3 | Thông báo (chuông) badge tĩnh "3"; ô search header chỉ giao diện; màn `/departments` dùng dữ liệu mẫu. | Giới hạn đã biết (tính năng chưa triển khai), không tính FAIL. Quản lý phòng ban thật ở `/admin/departments`. |
| F4 | App gần như không có `data-testid`. | Khuyến nghị bổ sung `data-testid` ở các control chính (task-card, nút action, custom-select) để selector E2E bền hơn. |
| F5 | **Rủi ro công cụ QA** (không phải defect sản phẩm), phát hiện ở rà soát 2026-10-27: (a) một số ca UI phụ (ADM-05/06/11, IDR-04/07/08, TD-10/11) còn nhánh `if(count>0)` → PASS mà chưa assert trọn vẹn; (b) P1-06 trên UI chưa assert tiến độ cha 0/50/100 + manual-not-overwritten + reload; (c) oracle boundary cũ dùng allowed-mode (500/404/409 có thể PASS nhầm); (d) vài mutation nhắm `.first()`/phòng·người thật; (e) teardown xóa vật lý theo wildcard + auto-COMMIT. | **ĐÃ XỬ LÝ & RE-RUN XANH 2026-10-28**: siết assertion (bỏ guard, thêm số tiến độ cha tất định, self-parent, active-task-block), khoanh mutation về exact QA id/fixture, oracle boundary exact expected, teardown soft archive (dry-run + không auto-COMMIT). Còn lại: fixture seed phiếu IDR cho IDR-04/07/08. Chi tiết: `evidence/review-2026-10-27.md`. |

**Hành vi đã kiểm chứng (assertion mới pass trên app thật):** P1-06 tiến độ cha tính đúng 0/100/50 ở auto-sync, **không bị child ghi đè ở chế độ thủ công**, tính lại khi bật auto, giữ chế độ sau reload; UI **loại chính phòng** khỏi dropdown "Phòng ban cha" (chống self-parent); **phòng có task active bị chặn vô hiệu hóa**.

**Không phát hiện lỗi chức năng/bảo mật (defect) sản phẩm nào** trong phạm vi kiểm thử; các điểm F5 là độ phủ/an toàn của **bộ công cụ QA**, đã khắc phục và xác nhận bằng re-run.

## 5. Giới hạn & rủi ro còn lại
- Kiểm thử chạy trên **Supabase production thật** → có tạo dữ liệu test (`QA-*`, `SMOKE*`, `PW-TASK*`, phòng `QA*`). Dọn bằng `scripts/teardown-test-data.sql` theo quy trình **soft** (dry-run SELECT → archive/deactivate trong transaction → tự COMMIT); **không** xóa vật lý/ wildcard. Các ca mutation đã siết về exact QA id/fixture và **re-run xanh 2026-10-28** (không nhắm `.first()`/người·phòng thật).
- RLS/trigger hosted Supabase chưa được kiểm chứng đầy đủ (chỉ đối chiếu logic nguồn + hành vi API); chưa kiểm thử tải/stress.
- Một số ràng buộc workflow (vd đóng task qua nhiều bước) được seed bằng admin đi hết workflow; nếu chính sách đổi (yêu cầu tiến độ 100%) cần điều chỉnh seed.

## 6. Hồ sơ & vị trí
- Kế hoạch/ca kiểm thử: `00-master-test-plan.md`, `test-cases/`, `test-cases/ui/`, `test-cases/TC-BOUNDARY.md`.
- Tài khoản/RBAC/traceability: `01-test-accounts.md`, `02-rbac-permission-matrix.md`, `04-traceability-matrix.md`.
- Tự động hoá API: `scripts/Invoke-ApiSmoke.ps1`, `Run-Smoke-Full4.ps1`, `Run-Boundary.ps1`.
- Tự động hoá UI: `automation/playwright/` (config, `fixtures/auth.ts`, 8 spec `e2e/*.spec.ts`), tài liệu `automation/ANTIGRAVITY-BRIEF.md` + `SELECTORS.md` + `FIX-PROMPT.md`.
- Evidence: `evidence/runs/` (API/boundary) và `automation/evidence/runs/<ngày>-ui-pw/` (UI, 71 ảnh/đợt).
- Dọn dữ liệu: `scripts/teardown-test-data.sql`, `seed-*.sql`.

## 7. Khuyến nghị
1. Dọn dữ liệu bằng `teardown-test-data.sql` theo quy trình soft (dry-run trước, tự COMMIT); ưu tiên teardown theo **exact ID** qua API khi có.
2. (Tùy chọn) Bổ sung `data-testid` cho control chính → E2E bền hơn, giảm phụ thuộc nhãn tiếng Việt.
3. Khi triển khai các phase sau (P2–P5), mở rộng bộ test tương ứng (đã có khung sẵn trong roadmap/traceability).
4. Cân nhắc một môi trường Supabase **tách riêng cho test** để chạy thoải mái các ca phá mà không ảnh hưởng dữ liệu production.

---
*Báo cáo tổng hợp từ các đợt chạy có evidence tái lập; cập nhật lần cuối theo đợt UI 2026-10-27.*
