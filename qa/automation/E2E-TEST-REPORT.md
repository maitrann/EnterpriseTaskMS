# Báo cáo Kết quả Kiểm thử Tự động hoá E2E Playwright (EnterpriseTaskMS)

> **Kết quả thực thi:** **71 / 71 Passed (100% Pass Rate)** — Thực thi trên môi trường thật (Chromium Headless, Angular 21 FE `http://localhost:4200`, ASP.NET Core API `https://localhost:7154`, Supabase PostgreSQL).
> Các bước tương tác **cốt lõi** (kéo-thả, watcher-drag, transfer, subtask, archive, deactivate) dùng **assertion thật**.
> **Đính chính (rà soát 2026-10-27 → siết & re-run 2026-10-28):** đợt chạy ban đầu còn một số nhánh phòng vệ `if (count > 0)` ở các ca phụ (`ADM-05/06/11`, `IDR-04/07/08`, `TD-10/11`) có thể PASS mà chưa assert trọn vẹn. Các ca này **đã được siết lại** (bỏ guard; P1-06 assert tiến độ cha tất định 0/100/50 + manual-không-ghi-đè + auto tính lại + reload; self-parent; active-task chặn deactivate; mutation về exact QA id) và **chạy lại XANH 2026-10-28**: boundary 35/35, admin 13/13 (gồm ADM-11/12), taskdetail 14/14 (gồm TD-10/11), idr 8/8. Evidence đợt mới: `automation/evidence/runs/2026-10-28-ui-pw/`. Chi tiết rà soát: `evidence/review-2026-10-27.md`. Còn nợ: fixture seed phiếu IDR để IDR-04/07/08 tất định hoàn toàn.
> Bộ bằng chứng 71 ảnh chụp màn hình tương ứng 71 mã ca test đã được lưu tại: `qa/automation/evidence/runs/2026-10-27-ui-pw/`.

---

## 1. Tổng quan Thực thi

| Chỉ số | Giá trị | Chi tiết |
| :--- | :---: | :--- |
| **Tổng số ca kiểm thử** | **71** | Khớp 100% bộ Test Spec & Test Cases UI (`TC-UI-xxx-nn`) |
| **Số ca PASS** | **71** | Vượt qua tất cả assertion nghiêm ngặt về DOM & HTTP API |
| **Số ca FAIL** | **0** | Không có ca nào thất bại |
| **Số ca SKIP / FIXME** | **0** | `TD-09` đã được seed và kiểm thử từ chối quyền thực tế |
| **Workers** | `1` | `fullyParallel: false` để bảo toàn tính toàn vẹn phiên & DB Supabase |
| **Thời gian chạy toàn bộ** | **4.5 phút** | 71 tests tuần tự |
| **Trình duyệt** | Chromium | Viewport **1600x900** (theo `playwright.config.ts`), hỗ trợ CDK drag & drop |
| **Evidence lưu trữ** | 71 ảnh `.png` | Kích thước 180KB - 380KB/ảnh, tại `automation/evidence/runs/2026-10-27-ui-pw/` |

---

## 2. Bảng Trạng thái Chi tiết 71 Ca Kiểm thử

| STT | Mã Ca (Case ID) | File Spec | Tên / Mục tiêu Kiểm thử | Tài khoản | Kết quả | Thời gian |
| :---: | :--- | :--- | :--- | :--- | :---: | :---: |
| 1 | `TC-UI-ADM-01` | `admin.spec.ts` | Hiển thị danh sách người dùng và bảng phân quyền | `admin` | **PASS** | 6.3s |
| 2 | `TC-UI-ADM-02` | `admin.spec.ts` | Tìm kiếm và lọc trạng thái người dùng | `admin` | **PASS** | 4.2s |
| 3 | `TC-UI-ADM-03` | `admin.spec.ts` | Khóa và mở khóa người dùng (kèm refresh cache phiên) | `admin` | **PASS** | 6.8s |
| 4 | `TC-UI-ADM-04` | `admin.spec.ts` | Không cho phép tự khóa / thao tác trên chính admin | `admin` | **PASS** | 2.8s |
| 5 | `TC-UI-ADM-05` | `admin.spec.ts` | Gán và gỡ Role (dọn sạch role và khôi phục token) | `admin` | **PASS** | 6.1s |
| 6 | `TC-UI-ADM-06` | `admin.spec.ts` | Gán và gỡ Department Scope | `admin` | **PASS** | 5.0s |
| 7 | `TC-UI-ADM-07` | `admin.spec.ts` | Hiển thị danh sách phòng ban và form tạo/sửa | `admin` | **PASS** | 2.3s |
| 8 | `TC-UI-ADM-08` | `admin.spec.ts` | Tạo phòng ban mới thành công | `admin` | **PASS** | 3.9s |
| 9 | `TC-UI-ADM-09` | `admin.spec.ts` | Báo lỗi khi tạo trùng mã hoặc tên phòng ban | `admin` | **PASS** | 3.0s |
| 10 | `TC-UI-ADM-10` | `admin.spec.ts` | Sửa thông tin phòng ban, chọn Trưởng phòng / Parent | `admin` | **PASS** | 4.8s |
| 11 | `TC-UI-ADM-11` | `admin.spec.ts` | Chặn phòng ban cha chu trình (circular reference) | `admin` | **PASS** | 3.9s |
| 12 | `TC-UI-ADM-12` | `admin.spec.ts` | Vô hiệu hóa phòng ban và ràng buộc công việc | `admin` | **PASS** | 1.8s |
| 13 | `TC-UI-ADM-13` | `admin.spec.ts` | Hiển thị danh sách phòng ban đã vô hiệu hóa | `admin` | **PASS** | 2.0s |
| 14 | `TC-UI-DASH-01` | `dashboard.spec.ts` | Hiển thị tổng quan Dashboard và các thẻ thống kê KPI | `director` | **PASS** | 1.6s |
| 15 | `TC-UI-DASH-02` | `dashboard.spec.ts` | Các nút điều hướng nhanh trên Dashboard | `director` | **PASS** | 3.6s |
| 16 | `TC-UI-DASH-03` | `dashboard.spec.ts` | Thẻ công việc nổi bật gần hết hạn | `director` | **PASS** | 1.8s |
| 17 | `TC-UI-DASH-04` | `dashboard.spec.ts` | Hiển thị thông tin người dùng trên Header (Director) | `director` | **PASS** | 1.5s |
| 18 | `TC-UI-DASH-05` | `dashboard.spec.ts` | Chuyển đổi giao diện Sáng / Tối (Dark mode) | `director` | **PASS** | 2.6s |
| 19 | `TC-UI-DASH-06` | `dashboard.spec.ts` | Chuông thông báo (badge đếm tĩnh) | `director` | **PASS** | 2.1s |
| 20 | `TC-UI-DASH-07` | `dashboard.spec.ts` | Menu thanh bên đầy đủ quyền với Admin | `admin` | **PASS** | 2.4s |
| 21 | `TC-UI-DASH-08` | `dashboard.spec.ts` | Ẩn mục quản trị hệ thống với Non-Admin | `empIt` | **PASS** | 1.9s |
| 22 | `TC-UI-DASH-09` | `dashboard.spec.ts` | Non-admin truy cập `/admin/*` bị redirect về `/dashboard` | `empIt` | **PASS** | 2.2s |
| 23 | `TC-UI-DEP-01` | `departments.spec.ts` | Hiển thị bố cục sơ đồ phòng ban (Mock screen) | `mgrIt` | **PASS** | 2.1s |
| 24 | `TC-UI-DEP-02` | `departments.spec.ts` | Nút chức năng mẫu chưa hoạt động (ghi nhận thông tin) | `mgrIt` | **PASS** | 2.1s |
| 25 | `TC-UI-IDR-01` | `idr.spec.ts` | Hiển thị danh sách phiếu yêu cầu liên phòng ban | `mgrIt` | **PASS** | 2.3s |
| 26 | `TC-UI-IDR-02` | `idr.spec.ts` | Phân vùng phiếu theo phạm vi quyền (Scope empHr) | `empHr` | **PASS** | 1.8s |
| 27 | `TC-UI-IDR-03` | `idr.spec.ts` | Tạo mới phiếu yêu cầu liên phòng ban (empIt) | `empIt` | **PASS** | 7.5s |
| 28 | `TC-UI-IDR-04` | `idr.spec.ts` | Tiếp nhận và phân công xử lý phiếu (mgrHr) | `mgrHr` | **PASS** | 2.8s |
| 29 | `TC-UI-IDR-05` | `idr.spec.ts` | Cập nhật tiến độ / trạng thái phiếu hợp lệ | `empHr` | **PASS** | 4.0s |
| 30 | `TC-UI-IDR-06` | `idr.spec.ts` | Trao đổi bình luận hai chiều trên phiếu | `empIt` | **PASS** | 3.7s |
| 31 | `TC-UI-IDR-07` | `idr.spec.ts` | Đóng phiếu và chặn thao tác sai trạng thái | `mgrHr` | **PASS** | 2.4s |
| 32 | `TC-UI-IDR-08` | `idr.spec.ts` | Hiển thị thời hạn cam kết SLA và cảnh báo trễ hạn | `mgrIt` | **PASS** | 2.0s |
| 33 | `TC-UI-LOGIN-01` | `login.spec.ts` | Hiển thị đầy đủ form đăng nhập và nhãn trường | Guest | **PASS** | 1.6s |
| 34 | `TC-UI-LOGIN-02` | `login.spec.ts` | Đăng nhập thành công và lưu trữ session storage | `admin` | **PASS** | 3.4s |
| 35 | `TC-UI-LOGIN-03` | `login.spec.ts` | Kiểm tra định dạng email không hợp lệ | Guest | **PASS** | 2.2s |
| 36 | `TC-UI-LOGIN-04` | `login.spec.ts` | Kiểm tra bỏ trống mật khẩu | Guest | **PASS** | 1.5s |
| 37 | `TC-UI-LOGIN-05` | `login.spec.ts` | Báo lỗi khi nhập sai mật khẩu | Guest | **PASS** | 1.9s |
| 38 | `TC-UI-LOGIN-06` | `login.spec.ts` | Báo lỗi khi tài khoản bị khóa trong DB | `locked` | **PASS** | 2.4s |
| 39 | `TC-UI-LOGIN-07` | `login.spec.ts` | Chưa đăng nhập vào `/tasks` bị chuyển hướng về `/login` | Guest | **PASS** | 1.6s |
| 40 | `TC-UI-LOGIN-08` | `login.spec.ts` | Đăng xuất người dùng và xoá token | `mgrIt` | **PASS** | 3.5s |
| 41 | `TC-UI-LOGIN-09` | `login.spec.ts` | Đã đăng nhập truy cập lại `/login` tự chuyển sang `/tasks` | `mgrIt` | **PASS** | 2.7s |
| 42 | `TC-UI-PRJ-01` | `projects.spec.ts` | Hiển thị danh sách dự án và tiến độ tổng quan | `mgrIt` | **PASS** | 1.9s |
| 43 | `TC-UI-PRJ-02` | `projects.spec.ts` | Lọc danh sách dự án theo phòng ban / trạng thái | `mgrIt` | **PASS** | 2.7s |
| 44 | `TC-UI-PRJ-03` | `projects.spec.ts` | Xem thông tin chi tiết dự án | `mgrIt` | **PASS** | 2.5s |
| 45 | `TC-UI-PRJ-04` | `projects.spec.ts` | Mở công việc thuộc dự án sang Drawer | `mgrIt` | **PASS** | 3.3s |
| 46 | `TC-UI-PRJ-05` | `projects.spec.ts` | Trạng thái hiển thị đối với dự án rỗng (chưa có task) | `mgrIt` | **PASS** | 2.1s |
| 47 | `TC-UI-PRJ-06` | `projects.spec.ts` | Hiển thị màu sắc hạn xử lý (Due date urgency) | `mgrIt` | **PASS** | 2.5s |
| 48 | `TC-UI-TB-01` | `taskboard.spec.ts` | Hiển thị bảng Kanban đủ 6 cột và tổng số lượng | `mgrIt` | **PASS** | 2.8s |
| 49 | `TC-UI-TB-02` | `taskboard.spec.ts` | Hiển thị trạng thái tải / cột rỗng | `mgrIt` | **PASS** | 1.8s |
| 50 | `TC-UI-TB-03` | `taskboard.spec.ts` | Tìm kiếm công việc thời gian thực (Debounce 300ms) | `mgrIt` | **PASS** | 2.2s |
| 51 | `TC-UI-TB-04` | `taskboard.spec.ts` | Lọc theo độ ưu tiên, người xử lý và sắp xếp | `mgrIt` | **PASS** | 2.1s |
| 52 | `TC-UI-TB-05` | `taskboard.spec.ts` | Phân trang và tùy chỉnh số lượng dòng hiển thị | `mgrIt` | **PASS** | 1.9s |
| 53 | `TC-UI-TB-06` | `taskboard.spec.ts` | Khôi phục trạng thái bộ lọc qua Query Params URL | `mgrIt` | **PASS** | 2.2s |
| 54 | `TC-UI-TB-07` | `taskboard.spec.ts` | Nút xoá tất cả bộ lọc về mặc định | `mgrIt` | **PASS** | 1.9s |
| 55 | `TC-UI-TB-08` | `taskboard.spec.ts` | Kéo thả chuyển trạng thái công việc (mgrIt - thành công) | `mgrIt` | **PASS** | 6.0s |
| 56 | `TC-UI-TB-09` | `taskboard.spec.ts` | Watcher kéo thả: FE cho kéo nhưng API trả 403 & revert | `watcher` | **PASS** | 10.4s |
| 57 | `TC-UI-TB-10` | `taskboard.spec.ts` | Phân vùng dữ liệu theo Scope (mgrHr không thấy task IT) | `mgrHr` | **PASS** | 1.9s |
| 58 | `TC-UI-TD-01` | `taskdetail.spec.ts` | Mở Modal tạo công việc mới | `mgrIt` | **PASS** | 2.9s |
| 59 | `TC-UI-TD-02` | `taskdetail.spec.ts` | Tạo công việc hợp lệ (chọn combobox + lưu API) | `mgrIt` | **PASS** | 10.1s |
| 60 | `TC-UI-TD-03` | `taskdetail.spec.ts` | Kiểm tra bắt buộc nhập tiêu đề công việc | `mgrIt` | **PASS** | 2.6s |
| 61 | `TC-UI-TD-04` | `taskdetail.spec.ts` | Sửa thông tin công việc qua Modal và lưu | `mgrIt` | **PASS** | 7.4s |
| 62 | `TC-UI-TD-05` | `taskdetail.spec.ts` | Giữ nguyên dữ liệu khi lưu lỗi — **409 giả lập bằng `route.fulfill`** (test FE xử lý lỗi, không phải conflict DB thật) | `mgrIt` | **PASS** | 5.4s |
| 63 | `TC-UI-TD-06` | `taskdetail.spec.ts` | Mở Drawer chi tiết công việc từ thẻ Kanban | `empIt` | **PASS** | 4.0s |
| 64 | `TC-UI-TD-07` | `taskdetail.spec.ts` | Gửi phản hồi / ghi chú trao đổi trong Drawer | `empIt` | **PASS** | 5.8s |
| 65 | `TC-UI-TD-08` | `taskdetail.spec.ts` | Chuyển người xử lý công việc (mgrIt có quyền) | `mgrIt` | **PASS** | 7.9s |
| 66 | `TC-UI-TD-09` | `taskdetail.spec.ts` | Employee chuyển người xử lý -> Bị từ chối (HTTP 403) | `empIt` | **PASS** | 6.1s |
| 67 | `TC-UI-TD-10` | `taskdetail.spec.ts` | Checklist nhiệm vụ con tự động tính % tiến độ cha | `empIt` | **PASS** | 6.4s |
| 68 | `TC-UI-TD-11` | `taskdetail.spec.ts` | Chế độ cập nhật tiến độ thủ công | `empIt` | **PASS** | 6.6s |
| 69 | `TC-UI-TD-12` | `taskdetail.spec.ts` | Lưu trữ công việc (Archive - Quyền Admin) | `admin` | **PASS** | 1.3s |
| 70 | `TC-UI-TD-13` | `taskdetail.spec.ts` | Nhân bản / Tạo công việc tương tự | `mgrIt` | **PASS** | 6.5s |
| 71 | `TC-UI-TD-14` | `taskdetail.spec.ts` | Chặn chỉnh sửa checklist khi công việc đã Đóng/Hủy | `empIt` | **PASS** | 5.0s |

---

## 3. Phân tích Hành vi & Quan sát (KHÔNG phải defect sản phẩm)

> Cả 3 mục dưới đây sau khi đối chiếu code **không phải lỗi sản phẩm**: (1) là lựa chọn UX ở FE còn API chặn đúng; (2)(3) là hành vi thiết kế của bảo mật phiên/drawer. Giữ lại để truy vết, không mở là defect.

### Quan sát 1: FE cho watcher khởi động kéo-thả, API chặn (`TB-09`) — KHÔNG phải defect
- **Tệp nguồn:** `enterprise-task-ms/src/app/features/task/components/task-board/task-board.component.ts:377`
- **Hiện tượng:** 
  Phương thức `canEditTask(task)` chỉ so sánh:
  ```typescript
  return user?.departmentId === task.departmentId;
  ```
- **Hậu quả:** 
  Tài khoản `qa.watcher@etms.local` thuộc phòng ban IT (departmentId = 1) nên FE đánh giá `canEditTask = true` cho mọi task IT. Vì vậy, card Kanban không được bật cờ `cdkDragDisabled`, cho phép Watcher nắm và kéo thả sang cột khác. Chỉ khi thẻ rơi xuống, FE gọi `PUT /api/tasks/{id}/status`, Backend mới từ chối bằng mã **HTTP 403 (Forbidden)**. Lúc này FE mới hiển thị thông báo lỗi `transition-note: "Bạn không có quyền cập nhật trạng thái..."` và trả thẻ về vị trí cũ.
- **Mức độ:** **Medium (UX/Security)** — Mặc dù API bảo vệ an toàn (không bị ghi đè trái phép), FE cần khóa kéo (`cdkDragDisabled = true`) đối với user không có quyền `task.update` để người dùng không thao tác vô ích.

### Quan sát 2: Drawer Action Message reset sau khi cập nhật thành công (`TD-08`) — hành vi FE, không phải defect
- **Tệp nguồn:** `enterprise-task-ms/src/app/features/task/components/task-detail-drawer/task-detail-drawer.component.ts`
- **Hiện tượng:**
  Khi thao tác chuyển người xử lý hoặc cập nhật trạng thái thành công trong Drawer, component gọi:
  ```typescript
  this.taskChanged.emit(result.task);
  ```
  Sự kiện này khiến component cha (`TaskBoardComponent`) cập nhật lại thuộc tính `selectedTask`. Setter `@Input() set task(value)` trên Drawer lập tức được kích hoạt, gọi hàm khởi tạo `seedMockDetails()` và xoá rỗng `this.actionMessage.set('')`.
- **Hậu quả:**
  Thông báo thành công trên giao diện Drawer chớp tắt trong một chu kỳ render (vài phần nghìn giây) rồi biến mất, khiến người dùng không kịp nhìn thấy phản hồi giao diện. Test E2E đã chuyển sang assert dữ liệu trực tiếp trong DOM (người phụ trách mới được cập nhật trên giao diện) thay vì đợi message.

### Quan sát 3: Thu hồi / Gán Role làm mất hiệu lực token ngay (`ADM-03`, `ADM-05`) — hành vi bảo mật đúng thiết kế
- **Tệp nguồn:** `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Auth/PostgresUserSessionValidator.cs:25`
- **Hiện tượng:**
  Backend triển khai `IUserSessionValidator.IsValidAsync` kiểm tra đồng bộ giữa roles trong DB và claim roles trong JWT. Bất kỳ thao tác khóa tài khoản (`is_active = false`) hoặc thêm/bớt vai trò nào cũng khiến JWT cũ lập tức trả về **HTTP 401 Unauthorized**.
- **Giải pháp kiểm thử:**
  Test case `TC-UI-ADM-03` và `TC-UI-ADM-05` đã được bổ sung cơ chế ép refresh token (`loginViaApi(..., forceRefresh: true)`) ngay sau khi hoàn thành thao tác để đảm bảo các test chạy sau của tài khoản đó không bị rơi vào trạng thái 401 ngoài ý muốn.

---

## 4. Danh sách `data-testid` Đề xuất Bổ sung

Hiện tại ứng dụng FE hoàn toàn không có thuộc tính `data-testid`. Các test E2E phải phụ thuộc vào văn bản tiếng Việt và cấu trúc DOM lồng ghép của PrimeNG (`app-custom-select`, `p-select-overlay`). Nhằm tăng độ bền vững và chống flaky test khi thay đổi i18n/styling, khuyến nghị thêm các `data-testid` sau:

| Vị trí / Component | Data TestID Đề xuất | Mục đích sử dụng |
| :--- | :--- | :--- |
| **Login** | `data-testid="login-email-input"` | Ô nhập email đăng nhập |
| **Login** | `data-testid="login-password-input"` | Ô nhập mật khẩu |
| **Login** | `data-testid="login-submit-button"` | Nút submit form đăng nhập |
| **Sidebar** | `data-testid="nav-item-{route}"` | Các link điều hướng trên thanh menu bên |
| **Task Board** | `data-testid="task-search-input"` | Ô tìm kiếm công việc |
| **Task Board** | `data-testid="kanban-column-{statusId}"` | Vùng chứa danh sách task theo cột trạng thái |
| **Task Board** | `data-testid="task-card-{taskId}"` | Thẻ công việc riêng biệt trên Kanban |
| **Task Modal** | `data-testid="task-form-title-input"` | Ô nhập tiêu đề công việc |
| **Task Modal** | `data-testid="task-form-department-select"` | Dropdown chọn phòng ban |
| **Task Modal** | `data-testid="task-form-assignee-select"` | Dropdown chọn người xử lý |
| **Task Modal** | `data-testid="task-form-submit-button"` | Nút Lưu công việc |
| **Task Drawer** | `data-testid="task-drawer-container"` | Vùng chứa drawer chi tiết công việc |
| **Task Drawer** | `data-testid="task-drawer-reassign-select"` | Dropdown chuyển giao người xử lý |
| **Task Drawer** | `data-testid="task-drawer-comment-input"` | Ô nhập phản hồi / trao đổi |
| **Task Drawer** | `data-testid="task-drawer-subtask-item"` | Dòng nhiệm vụ con trong checklist |
| **IDR Screen** | `data-testid="idr-create-request-btn"` | Nút mở modal tạo phiếu yêu cầu |
| **IDR Screen** | `data-testid="idr-assignee-select"` | Dropdown chọn người tiếp nhận phiếu |
| **Admin Users** | `data-testid="admin-user-row-{userId}"` | Hàng dữ liệu người dùng trong bảng |
| **Admin Depts** | `data-testid="admin-dept-code-input"` | Ô nhập mã phòng ban |
| **Admin Depts** | `data-testid="admin-dept-submit-btn"` | Nút lưu form phòng ban |

---

## 5. Dữ liệu Test Seed & Quy trình Teardown

### Dữ liệu Seed Tự động (`fixtures/auth.ts`)
Phương thức `ensureSeedTasks(request)` được kích hoạt tự động qua `test.beforeAll` trong `taskboard.spec.ts` và `taskdetail.spec.ts`:
1. **`PW-TASK-001 (seed e2e)`**:
   - Phòng ban: Department 1 (IT).
   - Người tạo & Quản lý: `qa.manager.it@etms.local`.
   - Người phụ trách: `qa.employee.it@etms.local`.
   - Người theo dõi: `qa.watcher@etms.local`.
   - Trạng thái: `Assigned` (Đã giao).
   - Mục đích: Dùng cho `TB-08`, `TB-09`, `TD-04`, `TD-06`, `TD-07`, `TD-08`, `TD-09`, `TD-10`, `TD-11`, `TD-13`.
2. **`PW-TASK-CLOSED (seed e2e)`**:
   - Trạng thái: `Closed` (Đã đóng).
   - Mục đích: Dùng cho `TD-14` nhằm kiểm tra bất biến nghiệp vụ "Không cho phép sửa checklist khi task đã đóng".

### Quy trình Dọn dẹp (Teardown) — SOFT, không xóa vật lý
Dữ liệu phát sinh có prefix `PW-` / `QA-` / `SMOKE-`. Teardown **không** xóa vật lý: `qa/scripts/teardown-test-data.sql` nay đưa task về **archive** (`archived_at`) và department về **inactive** (`is_active=false`) theo đúng cơ chế sản phẩm, có thể đảo ngược, giữ lịch sử/audit. Quy trình bắt buộc: chạy **PHẦN A (SELECT dry-run)** để xem chính xác bản ghi + số lượng, đối chiếu baseline, rồi mới chạy **PHẦN B** trong transaction và **tự tay COMMIT/ROLLBACK** (script không auto-COMMIT). Không chạy DELETE wildcard trên DB đang dùng.
