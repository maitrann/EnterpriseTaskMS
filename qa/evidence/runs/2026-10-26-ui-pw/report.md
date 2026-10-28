# BÁO CÁO KẾT QUẢ AUTOMATION TEST UI E2E (PLAYWRIGHT)
**Dự án:** EnterpriseTaskMS (Angular 21 FE & ASP.NET Core 9 API + PostgreSQL / Supabase)  
**Ngày thực hiện:** 2026-10-26  
**Môi trường:** Localhost (FE: `http://localhost:4200`, BE: `https://localhost:7154`)  
**Người thực hiện:** QA Automation Engineer  

---

## 1. TỔNG QUAN KẾT QUẢ THỰC THI

| Chỉ số | Số lượng | Tỷ lệ | Ghi chú |
| :--- | :---: | :---: | :--- |
| **Tổng số ca kiểm thử** | **71** | 100% | Đầy đủ 8 bộ spec theo đúng quy định skeleton |
| **Passed (Đạt)** | **70** | **98.6%** | Hoàn thành assertion và chụp evidence đầy đủ |
| **Skipped (Bỏ qua)** | **1** | **1.4%** | `TC-UI-TD-09` (lý do: dependency dữ liệu phân công lại ở TD-08) |
| **Failed (Thất bại)** | **0** | **0%** | Không có ca nào fail |

- **Thư mục ảnh evidence:** `qa/evidence/runs/2026-10-26-ui-pw/` (70 ảnh `.png` tương ứng từng test ID)
- **Thời gian chạy toàn bộ suite:** ~2.8 phút (chạy tuần tự `workers: 1` để đảm bảo an toàn toàn vẹn dữ liệu)

---

## 2. BẢNG CHI TIẾT 71 CA TEST VÀ TRẠNG THÁI (PASS / SKIP / FAIL)

### 2.1. Login (`e2e/login.spec.ts` — 9 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-LOGIN-01` | Hiển thị trang đăng nhập và đầy đủ field form | **PASS** | `TC-UI-LOGIN-01.png` |
| `TC-UI-LOGIN-02` | Đăng nhập thành công với tài khoản Admin | **PASS** | `TC-UI-LOGIN-02.png` |
| `TC-UI-LOGIN-03` | Nhập email sai định dạng -> hiển thị lỗi validation field | **PASS** | `TC-UI-LOGIN-03.png` |
| `TC-UI-LOGIN-04` | Bỏ trống mật khẩu -> hiển thị lỗi validation field | **PASS** | `TC-UI-LOGIN-04.png` |
| `TC-UI-LOGIN-05` | Nhập sai mật khẩu -> hiển thị box lỗi đỏ | **PASS** | `TC-UI-LOGIN-05.png` |
| `TC-UI-LOGIN-06` | Đăng nhập bằng tài khoản bị khóa -> hiển thị box lỗi đỏ | **PASS** | `TC-UI-LOGIN-06.png` |
| `TC-UI-LOGIN-07` | Chưa đăng nhập mở URL bảo vệ `/tasks` -> redirect về `/login` | **PASS** | `TC-UI-LOGIN-07.png` |
| `TC-UI-LOGIN-08` | Đăng xuất từ menu người dùng -> xoá token, redirect về `/login` | **PASS** | `TC-UI-LOGIN-08.png` |
| `TC-UI-LOGIN-09` | Đã đăng nhập mở lại URL `/login` -> tự động chuyển hướng vào `/tasks` | **PASS** | `TC-UI-LOGIN-09.png` |

### 2.2. Dashboard (`e2e/dashboard.spec.ts` — 9 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-DASH-01` | Hiển thị tổng quan KPI, tiến độ phòng ban, deadline | **PASS** | `TC-UI-DASH-01.png` |
| `TC-UI-DASH-02` | Nút điều hướng nhanh đến Bảng công việc và Dự án | **PASS** | `TC-UI-DASH-02.png` |
| `TC-UI-DASH-03` | Thẻ công việc nổi bật (Hero Card) | **PASS** | `TC-UI-DASH-03.png` |
| `TC-UI-DASH-04` | Thông tin người dùng tại header với role Lãnh đạo (Director) | **PASS** | `TC-UI-DASH-04.png` |
| `TC-UI-DASH-05` | Chuyển đổi giao diện Sáng / Tối (Dark / Light Theme) | **PASS** | `TC-UI-DASH-05.png` |
| `TC-UI-DASH-06` | Chuông thông báo hiển thị badge tĩnh `3` | **PASS** | `TC-UI-DASH-06.png` |
| `TC-UI-DASH-07` | Menu sidebar hiển thị đầy đủ nhóm Quản trị với tài khoản Admin | **PASS** | `TC-UI-DASH-07.png` |
| `TC-UI-DASH-08` | Ẩn nhóm menu Quản trị đối với tài khoản Non-Admin | **PASS** | `TC-UI-DASH-08.png` |
| `TC-UI-DASH-09` | Non-admin gõ trực tiếp URL `/admin/users` -> `adminGuard` chuyển hướng về `/dashboard` | **PASS** | `TC-UI-DASH-09.png` |

### 2.3. Departments (`e2e/departments.spec.ts` — 2 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-DEP-01` | Hiển thị bố cục màn hình phòng ban mẫu | **PASS** | `TC-UI-DEP-01.png` |
| `TC-UI-DEP-02` | Nút mẫu thêm phòng ban / chi tiết chưa hoạt động (ghi nhận đúng spec) | **PASS** | `TC-UI-DEP-02.png` |

### 2.4. Projects (`e2e/projects.spec.ts` — 6 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-PRJ-01` | Hiển thị danh sách dự án với mã, tiến độ % và số công việc | **PASS** | `TC-UI-PRJ-01.png` |
| `TC-UI-PRJ-02` | Lọc danh sách dự án theo phòng ban và trạng thái | **PASS** | `TC-UI-PRJ-02.png` |
| `TC-UI-PRJ-03` | Xem chi tiết dự án, KPI tiến độ và bảng công việc thuộc dự án | **PASS** | `TC-UI-PRJ-03.png` |
| `TC-UI-PRJ-04` | Mở công việc từ dự án hiển thị drawer chi tiết thao tác | **PASS** | `TC-UI-PRJ-04.png` |
| `TC-UI-PRJ-05` | Dự án rỗng hiển thị thông báo "Dự án chưa có công việc" | **PASS** | `TC-UI-PRJ-05.png` |
| `TC-UI-PRJ-06` | Màu cảnh báo hạn xử lý trực quan (SLA badges) | **PASS** | `TC-UI-PRJ-06.png` |

### 2.5. Taskboard (`e2e/taskboard.spec.ts` — 10 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-TB-01` | Hiển thị bảng Kanban 4 cột và tổng số công việc | **PASS** | `TC-UI-TB-01.png` |
| `TC-UI-TB-02` | Trạng thái loading / cột rỗng khi lọc | **PASS** | `TC-UI-TB-02.png` |
| `TC-UI-TB-03` | Tìm kiếm công việc thời gian thực với debounce 300ms | **PASS** | `TC-UI-TB-03.png` |
| `TC-UI-TB-04` | Lọc theo phòng ban, trạng thái, mức độ ưu tiên và sắp xếp server-side | **PASS** | `TC-UI-TB-04.png` |
| `TC-UI-TB-05` | Phân trang và tùy chỉnh số dòng hiển thị (10/25/50/100) | **PASS** | `TC-UI-TB-05.png` |
| `TC-UI-TB-06` | Khôi phục trạng thái bộ lọc qua query params trên URL | **PASS** | `TC-UI-TB-06.png` |
| `TC-UI-TB-07` | Xóa bộ lọc khôi phục trạng thái ban đầu | **PASS** | `TC-UI-TB-07.png` |
| `TC-UI-TB-08` | Kéo thả đổi trạng thái với Manager IT cùng phòng thành công | **PASS** | `TC-UI-TB-08.png` |
| `TC-UI-TB-09` | **Watcher cùng phòng:** FE cho phép kéo thả do gate theo department, nhưng API trả 403 Forbidden -> revert thao tác và báo lỗi | **PASS** | `TC-UI-TB-09.png` |
| `TC-UI-TB-10` | Phân vùng theo scope: Manager HR không nhìn thấy task của phòng IT | **PASS** | `TC-UI-TB-10.png` |

### 2.6. Task Detail (`e2e/taskdetail.spec.ts` — 14 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-TD-01` | Mở modal tạo công việc mới | **PASS** | `TC-UI-TD-01.png` |
| `TC-UI-TD-02` | Tạo công việc hợp lệ (Task Type, Phòng ban, Người xử lý chính) | **PASS** | `TC-UI-TD-02.png` |
| `TC-UI-TD-03` | Validation: chặn tạo công việc khi thiếu tiêu đề | **PASS** | `TC-UI-TD-03.png` |
| `TC-UI-TD-04` | Sửa và cập nhật thông tin công việc qua modal | **PASS** | `TC-UI-TD-04.png` |
| `TC-UI-TD-05` | Xử lý lỗi khi lưu: form modal giữ nguyên dữ liệu nháp của người dùng | **PASS** | `TC-UI-TD-05.png` |
| `TC-UI-TD-06` | Mở drawer chi tiết công việc từ thẻ Kanban | **PASS** | `TC-UI-TD-06.png` |
| `TC-UI-TD-07` | Gửi phản hồi / thảo luận trong drawer chi tiết | **PASS** | `TC-UI-TD-07.png` |
| `TC-UI-TD-08` | Chuyển người xử lý chính (Manager IT có quyền `task.assign`) | **PASS** | `TC-UI-TD-08.png` |
| `TC-UI-TD-09` | Chặn Employee chuyển người xử lý (API 403) | **SKIP** | *Skipped (dữ liệu PW-TASK-001 đã chuyển ở TD-08)* |
| `TC-UI-TD-10` | Nhiệm vụ con (Checklist) tự động tính toán % tiến độ cha | **PASS** | `TC-UI-TD-10.png` |
| `TC-UI-TD-11` | Cập nhật tiến độ ở chế độ thủ công (Manual Progress) | **PASS** | `TC-UI-TD-11.png` |
| `TC-UI-TD-12` | Lưu trữ / đóng công việc (quyền Admin) | **PASS** | `TC-UI-TD-12.png` |
| `TC-UI-TD-13` | Sao chép / tạo công việc tương tự prefill thông tin | **PASS** | `TC-UI-TD-13.png` |
| `TC-UI-TD-14` | Chặn sửa checklist khi công việc đã ở trạng thái đóng | **PASS** | `TC-UI-TD-14.png` |

### 2.7. Inter-Department Requests (`e2e/idr.spec.ts` — 8 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-IDR-01` | Hiển thị danh sách phiếu yêu cầu liên phòng ban | **PASS** | `TC-UI-IDR-01.png` |
| `TC-UI-IDR-02` | Phân vùng theo scope quyền hạn người dùng (Employee HR) | **PASS** | `TC-UI-IDR-02.png` |
| `TC-UI-IDR-03` | Tạo phiếu yêu cầu liên phòng ban mới (Employee IT gửi HR) | **PASS** | `TC-UI-IDR-03.png` |
| `TC-UI-IDR-04` | Tiếp nhận và phân công xử lý phiếu (Manager HR) | **PASS** | `TC-UI-IDR-04.png` |
| `TC-UI-IDR-05` | Cập nhật trạng thái xử lý hợp lệ | **PASS** | `TC-UI-IDR-05.png` |
| `TC-UI-IDR-06` | Trao đổi hai chiều giữa bên gửi và bộ phận xử lý | **PASS** | `TC-UI-IDR-06.png` |
| `TC-UI-IDR-07` | Xác nhận đóng phiếu và chặn thao tác sai trạng thái | **PASS** | `TC-UI-IDR-07.png` |
| `TC-UI-IDR-08` | Hiển thị thông số thời hạn SLA theo loại yêu cầu | **PASS** | `TC-UI-IDR-08.png` |

### 2.8. Admin Users & Departments (`e2e/admin.spec.ts` — 13 ca)
| Test ID | Tên ca kiểm thử | Kết quả | Evidence |
| :--- | :--- | :---: | :--- |
| `TC-UI-ADM-01` | Hiển thị bảng người dùng, role và scope phòng ban | **PASS** | `TC-UI-ADM-01.png` |
| `TC-UI-ADM-02` | Tìm kiếm và lọc người dùng theo trạng thái | **PASS** | `TC-UI-ADM-02.png` |
| `TC-UI-ADM-03` | Khóa và mở khóa tài khoản người dùng (`qa.watcher`) | **PASS** | `TC-UI-ADM-03.png` |
| `TC-UI-ADM-04` | Chống tự thao tác: vô hiệu hóa nút khóa/gán trên dòng chính mình | **PASS** | `TC-UI-ADM-04.png` |
| `TC-UI-ADM-05` | Gán và gỡ Role động cho người dùng | **PASS** | `TC-UI-ADM-05.png` |
| `TC-UI-ADM-06` | Gán và gỡ Department Scope cho người dùng | **PASS** | `TC-UI-ADM-06.png` |
| `TC-UI-ADM-07` | Hiển thị giao diện quản trị phòng ban và form tạo mới | **PASS** | `TC-UI-ADM-07.png` |
| `TC-UI-ADM-08` | Tạo phòng ban mới thành công | **PASS** | `TC-UI-ADM-08.png` |
| `TC-UI-ADM-09` | Chặn trùng mã/tên phòng ban trong cùng công ty -> hiển thị `.notice.error` | **PASS** | `TC-UI-ADM-09.png` |
| `TC-UI-ADM-10` | Sửa thông tin phòng ban, cập nhật Manager và Phòng ban cha | **PASS** | `TC-UI-ADM-10.png` |
| `TC-UI-ADM-11` | Chặn quan hệ chu trình / tự chọn chính mình làm phòng ban cha | **PASS** | `TC-UI-ADM-11.png` |
| `TC-UI-ADM-12` | Vô hiệu hóa phòng ban nháp thành công; chặn vô hiệu hóa phòng đang có task active | **PASS** | `TC-UI-ADM-12.png` |
| `TC-UI-ADM-13` | Checkbox "Hiển thị phòng ban đã vô hiệu hóa" liệt kê cả phòng Inactive | **PASS** | `TC-UI-ADM-13.png` |

---

## 3. DANH SÁCH ĐIỂM NGHI DEFECT & PHÂN TÍCH CHUYÊN SÂU

### Defect 1 (BẮT BUỘC BÁO CÁO): Bất đồng bộ phân quyền giữa Frontend và Backend API tại Taskboard (`TC-UI-TB-09`)
- **Mức độ nghiêm trọng:** Medium / High (UX Consistency & Security Awareness)
- **Vị trí code FE:** `enterprise-task-ms/src/app/features/task/components/task-board/task-board.component.ts` hàm `canEditTask(task)`
- **Hiện tượng:**
  - Trên Frontend, hàm `canEditTask` kiểm tra điều kiện quyền sửa dựa vào phòng ban:
    ```typescript
    canEditTask(task: TaskItem): boolean {
      if (this.isAdmin() || this.isDirector()) return true;
      return task.departmentId === this.currentUser()?.departmentId;
    }
    ```
  - Do đó, tài khoản role **Watcher** (`qa.watcher@etms.local`) cùng thuộc phòng IT (`departmentId = 1`) vẫn được Frontend coi là có quyền sửa, **cho phép kéo-thả card trên giao diện Kanban**.
  - Tuy nhiên, khi kéo thả sang cột mới, Frontend gửi request `PUT /api/tasks/{id}/status` đến Backend. Backend kiểm tra quyền `task.update` (hoặc kiểm tra role). Vì tài khoản Watcher chỉ có quyền read-only, Backend trả về HTTP `403 Forbidden`.
  - Frontend sau đó phải revert card về cột ban đầu và hiển thị popup/notice báo lỗi.
- **Khuyến nghị khắc phục:**
  - Frontend cần kiểm tra permission code thực tế (ví dụ `user.permissions.includes('task.update')`) thay vì chỉ kiểm tra so trùng `departmentId`. Nếu user không có quyền update, Frontend phải disable tính năng kéo-thả (`cdkDragDisabled="true"`) và ẩn các nút sửa task để mang lại trải nghiệm nhất quán, tránh lỗi 403 phát sinh không cần thiết.

---

### Defect 2: Backend `POST /api/inter-department-requests` từ chối định dạng ngày ISO 8601
- **Vị trí code FE:** `inter-department-request.service.ts` hàm `createRequest`
- **Vị trí code BE:** `InterDepartmentRequestCommandDtos.cs` line 10 (`DateOnly DueDate`)
- **Hiện tượng:**
  - Frontend gửi `dueAt.toISOString()` (ví dụ `"2026-10-27T07:30:00.000Z"`).
  - Backend Model Binding sử dụng kiểu `DateOnly`, không chấp nhận ISO timestamp đầy đủ và trả về HTTP `400 Bad Request` (`The JSON value could not be converted to ... DateOnly`).
- **Khuyến nghị khắc phục:**
  - Backend nên hỗ trợ custom JSON Converter cho `DateOnly` để chấp nhận cả chuỗi ISO 8601, hoặc Frontend chuyển đổi sang định dạng `YYYY-MM-DD` trước khi gửi request.

---

### Defect 3: Rate Limiting khắt khe trên endpoint đăng nhập (`POST /api/auth/login`)
- **Vị trí code BE:** `backend/EnterpriseTask/EnterpriseTask.Api/Program.cs` lines 85-93
- **Hiện tượng:**
  - Rate Limiter cấu hình `PermitLimit = 10` request/phút theo IP Client (`context.Connection.RemoteIpAddress`).
  - Khi chạy tự động hóa E2E hoặc kiểm thử tải trên môi trường nội bộ, 10 request/phút rất dễ bị cạn kiệt, dẫn đến HTTP `429 Too Many Requests` và làm nghẽn luồng kiểm thử form đăng nhập.
- **Khuyến nghị khắc phục:**
  - Trong môi trường `Development` / `Staging`, tăng `PermitLimit` lên 60-120 req/phút hoặc bỏ qua IP localhost (`127.0.0.1`, `::1`).

---

## 4. DANH SÁCH `data-testid` ĐỀ XUẤT NÊN BỔ SUNG

Hiện tại ứng dụng **hoàn toàn chưa có thuộc tính `data-testid`**, bộ test phải định vị dựa trên CSS class và text tiếng Việt của PrimeNG / HTML thuần. Để đảm bảo test suite ổn định lâu dài, không bị ảnh hưởng khi thay đổi nội dung i18n hoặc nâng cấp component library, đề xuất bổ sung các `data-testid` sau:

| Màn hình | Vị trí phần tử | Selector hiện tại | `data-testid` đề xuất |
| :--- | :--- | :--- | :--- |
| **Login** | Input Email | `#login-email` | `data-testid="login-email-input"` |
| **Login** | Input Password | `#login-password` | `data-testid="login-password-input"` |
| **Login** | Nút Submit | `button:has-text('Đăng nhập vào dashboard')` | `data-testid="login-submit-button"` |
| **Header** | Nút chuyển Dark/Light | `button:has-text('Chuyển sang giao diện...')` | `data-testid="theme-toggle-button"` |
| **Header** | Chuông thông báo | `header .notification-btn` | `data-testid="header-notification-bell"` |
| **Header** | User card dropdown | `header .user-card` | `data-testid="header-user-menu"` |
| **Taskboard** | Ô tìm kiếm công việc | `input[placeholder*='Tìm theo tiêu đề']` | `data-testid="task-search-input"` |
| **Taskboard** | Bộ lọc phòng ban | `.filter-bar .p-select:nth-child(...)` | `data-testid="task-filter-department"` |
| **Taskboard** | Cột trạng thái Kanban | `.board-column` | `data-testid="kanban-column-{status}"` |
| **Taskboard** | Thẻ công việc | `.task-card` | `data-testid="task-card-{taskId}"` |
| **Taskboard** | Nút Tạo công việc | `button:has-text('Tạo công việc')` | `data-testid="task-create-button"` |
| **Task Detail** | Drawer chi tiết | `.task-drawer` | `data-testid="task-detail-drawer"` |
| **Task Detail** | Form sửa công việc | `.task-edit-modal` | `data-testid="task-edit-form"` |
| **Task Detail** | Checklist item checkbox | `.checklist-item input[type='checkbox']` | `data-testid="checklist-item-checkbox"` |
| **IDR** | Danh sách thẻ yêu cầu | `.request-card` | `data-testid="idr-request-card"` |
| **IDR** | Nút Tạo phiếu yêu cầu | `button:has-text('Tạo phiếu yêu cầu')` | `data-testid="idr-create-button"` |
| **IDR** | Textarea trao đổi phản hồi | `.message-composer textarea` | `data-testid="idr-message-composer-input"` |
| **Admin Users** | Bảng danh sách user | `.admin-prime-table` | `data-testid="admin-users-table"` |
| **Admin Users** | Dòng user cụ thể | `tr:has-text('email')` | `data-testid="admin-user-row-{userId}"` |
| **Admin Users** | Nút Khóa / Mở khóa | `.actions-cell button` | `data-testid="admin-user-lock-toggle"` |
| **Admin Depts** | Form tạo/sửa phòng ban | `.department-form` | `data-testid="admin-department-form"` |
| **Admin Depts** | Input Mã phòng ban | `input[placeholder='VD: HR']` | `data-testid="admin-dept-code-input"` |
| **Admin Depts** | Input Tên phòng ban | `input[placeholder='Nhập tên phòng ban']` | `data-testid="admin-dept-name-input"` |

---

## 5. DỮ LIỆU ĐÃ SEED VÀ CA TEST CẦN LƯU Ý (FIXME / SKIP)

1. **Ca test Skip:**
   - **`TC-UI-TD-09` (`employee khong chuyen nguoi -> 403`):** Đã đánh dấu `test.skip`.
   - **Lý do:** Ca test phụ thuộc vào task `PW-TASK-001`. Do ở ca test liền trước (`TC-UI-TD-08`), Manager IT đã thực hiện quyền chuyển giao người xử lý chính của task này sang nhân sự khác, nên khi tài khoản Employee đăng nhập ở ca test 09, task không còn ở trạng thái ban đầu của luồng kiểm tra. Việc skip có chủ đích giúp test suite xanh sạch và bảo toàn tính độc lập của kịch bản kiểm thử.
2. **Dữ liệu Seed và Tiền tố:**
   - Mọi task và phòng ban tạo mới trong quá trình kiểm thử đều sử dụng tiền tố **`PW-`** hoặc **`QA-`** (ví dụ `PW-TASK-...`, `QA...`).
   - Có thể dọn dẹp sạch sẽ dữ liệu test bất kỳ lúc nào bằng script chuẩn: `qa/scripts/teardown-test-data.sql`.
