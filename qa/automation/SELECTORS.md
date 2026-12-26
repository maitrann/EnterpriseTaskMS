# SELECTORS & UI Facts — cho tự động hoá Playwright

Tổng hợp **sự thật giao diện** (đọc từ source) để viết selector ổn định. App **không có `data-testid`**, nên ưu tiên `getByRole` + text tiếng Việt thật dưới đây.

## Base & routes
- Frontend: `http://localhost:4200` (dùng `localhost`, KHÔNG `127.0.0.1` — CORS backend chỉ cho localhost).
- API: `https://localhost:7154/api` (https tự ký → Playwright cần `ignoreHTTPSErrors: true`).
- Routes: `/login`, `/forgot-password`, `/dashboard` (mặc định sau đăng nhập), `/tasks`, `/projects`, `/departments`, `/inter-department-requests`, `/admin/users`, `/admin/departments`. URL lạ → redirect về `/` (→ `/dashboard`).

## Auth (quan trọng cho fixture)
- Đăng nhập UI: điền Email + Mật khẩu → nút **"Đăng nhập vào dashboard"** → thành công điều hướng `'/dashboard'`.
- `AuthService.login()` lưu localStorage:
  - `etms-auth-token` = accessToken
  - `etms-refresh-token` = refreshToken
  - `etms-auth-user` = `JSON.stringify(user)` (object AuthUserDto, `createdAt` dạng ISO string)
- `isLoggedIn` = có `user` **và** có `etms-auth-token`. → Có thể **bỏ qua UI login** bằng cách gọi API `POST /api/auth/login` rồi set 3 key localStorage trước khi load app (xem `fixtures/auth.ts`).
- API login response (camelCase): `{ accessToken, expiresAt, refreshToken, user:{ id, username, email, fullName, role, avatarUrl, departmentId, isActive, createdAt } }`.
- `role` là chuỗi gộp bằng dấu phẩy (vd `"admin"`, hoặc nhiều role). `isAdmin()` = role chứa `admin`.
- Đăng xuất: header → thẻ user → dropdown **"Đăng xuất"** → về `/login` và xoá 3 key.

## Phân quyền hiển thị (để assert đúng)
- **Sidebar**: nhóm admin ẩn khi `!isAdmin()`. Mục đang mở có pill **"Live"**, mục chưa làm có pill **"Soon"**.
- **adminGuard**: non-admin vào `/admin/*` → **redirect `/dashboard`**, không vào được.
- **Quyền trên công việc do máy chủ quyết định** (từ 2026-12-26, thay cho canEditTask theo phòng ban): thẻ kéo được khi canUpdate, sửa được khi canEdit; nút tạo / giao / đóng / mở lại theo permissions của /tasks/form-options. Hành vi cũ, nay không còn:
  - **watcher** cùng phòng vẫn **kéo-thả được trên FE** và thấy nút sửa — nhưng khi thả, API `status` trả **403** → cần revert/thông báo lỗi. (Đây là **điểm cần kiểm/nghi defect**: FE nên gate theo permission, không chỉ phòng ban.)
  - employee cùng phòng sửa được nội dung (API cho phép), nhưng **chuyển người** vẫn 403 (thiếu `task.assign`).
- Scope dữ liệu: manager.HR chỉ thấy task/phiếu phạm vi HR; manager.IT chỉ thấy IT.

## Nhãn/điểm neo theo màn hình

### Login (`/login`)
- Heading form: `Đăng nhập hệ thống`. Ô `#login-email`, `#login-password`. Nút `Đăng nhập vào dashboard`. Link `Quên mật khẩu?`.
- Lỗi field: `Vui lòng nhập email hợp lệ.` / `Mật khẩu không được để trống.`
- Lỗi submit (box đỏ `.error-box`): vd `Đăng nhập thất bại. Hãy kiểm tra lại thông tin đăng nhập.`

### Header / Sidebar (mọi trang sau đăng nhập)
- Brand `Điều phối công việc văn phòng`. Thẻ user hiện tên + role; dropdown `Đăng xuất`.
- Nút theme ☾/☀ (đổi sáng/tối, nhớ qua reload). Chuông: badge tĩnh `3` (bấm không mở list).
- Sidebar workspace: `Khối văn phòng`.

### Dashboard (`/dashboard`)
- Kicker `Dashboard điều hành`. Link `Mở task board` → `/tasks`, `Xem phòng ban` → `/departments`, `Xem tất cả` → `/tasks`. Panel: `Cảnh báo deadline`, `Tải theo phòng ban`, `Công việc cần chú ý`.

### Task Board (`/tasks`)
- Kicker `Trung tâm điều phối`. Ô tìm placeholder `Tìm tên, mã hoặc mô tả công việc...`. Pill `{N} công việc`. Nút `Tạo công việc`, `Xóa bộ lọc`.
- Filter server: Phòng ban/Dự án/Người xử lý/Hạn từ/Hạn đến/Sắp xếp/Thứ tự. Phân trang: `Trang trước`/`Trang sau`, nhãn `Trang X / Y · N công việc`, Số dòng 10/25/50/100.
- Trạng thái list: `Đang tải công việc...` / `Không có công việc phù hợp với bộ lọc.` / nút `Thử lại`.
- Cột (nhãn + màu): Mới tạo (xám), Đã phân công (xám xanh), **Đang xử lý (vàng #F59E0B)**, **Chờ xác nhận (tím #8B5CF6)**, **Đã hoàn thành (xanh #10B981)**, **Đã đóng (lục lam)**, Tạm dừng (xám), **Đã hủy (đỏ #EF4444)**, **Quá hạn (đỏ)**. Cột rỗng: `Không có công việc` / `Khung này đang trống theo bộ lọc hiện tại.`
- Kéo-thả bằng CDK drag (class `.task-item` có `cdkDrag`). Hợp lệ theo workflow (xem `task-status.constants.ts` TASK_STATUS_TRANSITIONS).

### Task Detail Drawer + modals
- Create modal: tiêu đề `Tạo công việc mới`, nút `Tạo`/`Đóng`, ghi chú `Chưa hỗ trợ tải tệp khi tạo công việc.`
- Edit modal: `Chỉnh sửa công việc`, ghi chú tiến độ `Tiến độ được đồng bộ từ nhiệm vụ con…`.
- Drawer: `Thao tác công việc`, nút `Nhận việc`, `Gửi phản hồi`, `Chuyển người xử lý`, `Hoàn thành`, `Hủy`, `Sao chép công việc`, `Tạo công việc tương tự`, `Lưu trữ công việc` → confirm `Công việc sẽ được ẩn khỏi danh sách. Dữ liệu và lịch sử vẫn được giữ lại.` → `Xác nhận lưu trữ`/`Giữ lại`. Khi lưu: `Đang lưu thao tác...`. Task đóng: `Mở lại công việc`.
- Subtask: `Nhiệm vụ con`, toggle `Tự đồng bộ tiến độ công việc`, add placeholder `Thêm nhiệm vụ con...`, nút `Thêm`/`Xóa`, `Gửi chờ phê duyệt`, chặn `Không thể sửa nhiệm vụ con khi công việc đã đóng hoặc hủy.`
- `Lịch sử hoạt động`.

### Projects (`/projects`)
- Kicker `Phân hệ dự án`. Danh sách dự án (mã/tên/`{n} công việc · {x}%`). Chi tiết: KPI `Tiến độ dự án`, `Công việc đang mở`, `Trễ hạn`; bảng `Công việc thuộc dự án`. Rỗng: `Dự án chưa có công việc`.

### Departments (`/departments`) — MÀN MẪU
- Số liệu thật từ API; nút `Thêm phòng ban mẫu`, `Xem chi tiết` **chưa hoạt động**. Quản lý thật ở `/admin/departments`.

### Inter-Department Requests (`/inter-department-requests`)
- Tiêu đề `Yêu cầu liên phòng ban`. Nút `Tạo phiếu yêu cầu`. Thao tác dòng: `Chi tiết`, `Tiếp nhận`, `Phân công`, `Cập nhật trạng thái`. Modal tạo `Tạo yêu cầu liên phòng ban theo mẫu` → `Lưu phiếu`. Phân công → `Lưu phân công`. Trạng thái → `Lưu trạng thái`. Trao đổi `Hội đáp hai chiều` → `Thêm trao đổi`. Đóng: `Xác nhận đóng phiếu`.

### Admin Users (`/admin/users`, admin-only)
- PrimeNG `p-table` cột: `Người dùng / Trạng thái / Roles / Department scopes / Thao tác`. Tag `Active`(success)/`Locked`(danger). Pill `Đang đăng nhập` ở dòng bản thân (nút bị disable). Nút `Khóa`/`Mở khóa`, `Gán` (role & scope), chip `x` để gỡ. Notice: `.notice.success` / `.notice.error`. Rỗng: `Không có user phù hợp với bộ lọc hiện tại.` Phân trang template `Hiển thị {first}-{last} / {totalRecords}`.

### Admin Departments (`/admin/departments`, admin-only)
- Form: `Company`(khóa khi sửa), `Mã phòng ban`, `Tên phòng ban`, `Phòng ban cha`, `Manager`, `Mô tả`; nút `Tạo phòng ban`/`Cập nhật phòng ban`, `Làm mới form`. Checkbox `Hiển thị phòng ban đã vô hiệu hóa`. Bảng cột `Phòng ban/Parent/Manager/Số liệu/Trạng thái/Thao tác`, tag `Active`/`Inactive`, nút `Sửa`/`Vô hiệu hóa`. Notice success/error. Rỗng: `Không có phòng ban phù hợp.`

## Bẫy/giới hạn (đừng coi là FAIL)
- Chuông thông báo: badge tĩnh `3`, chưa có list/realtime.
- Ô search ở header: chỉ giao diện.
- `/departments`: số liệu thật, các nút chưa nối chức năng.
- Đính kèm/báo cáo/AI: chưa có.
- `watcher` kéo-thả được trên FE nhưng API 403 (xem mục phân quyền) — kiểm và quyết định là defect hay chấp nhận.

## Tương tác ĐÚNG (Playwright) — các điểm hay sai

> Thực tế từ code: nhãn field là `<label class="field-label">` **tách riêng**, còn `app-custom-select` chỉ chứa helperLabel generic (vd "Chọn một người"). Vì vậy **KHÔNG** lọc `app-custom-select` bằng text nhãn field. `app-custom-select` render **PrimeNG `p-select`**, overlay append ra `body`.

### Chọn giá trị ở `app-custom-select` (modal tạo/sửa task)
Nhắm qua `<label class="field-label">` rồi tới ô kề bên:
```ts
async function pickSelect(page, labelText: string, optionName?: string) {
  const field = page.locator('label.field-label', { hasText: labelText }).locator('xpath=..');
  await field.locator('app-custom-select').getByRole('combobox').click();   // mở p-select
  const overlay = page.locator('.p-select-overlay').last();                 // overlay ở body
  if (optionName) await overlay.getByRole('option', { name: optionName }).click();
  else await overlay.getByRole('option').first().click();
}
// VD trong modal tạo: await pickSelect(page, 'Phòng ban phụ trách'); await pickSelect(page, 'Người xử lý chính');
// Edit modal có thêm: 'Trạng thái', 'Mức ưu tiên'.
```
Nếu `getByRole('combobox')` không bắt được, fallback `field.locator('app-custom-select .p-select').click()`.

### Chọn người ở drawer "Chuyển xử lý" (không có field-label)
```ts
const box = page.locator('.action-box', { hasText: 'Chuyển xử lý' });
await box.locator('app-custom-select').getByRole('combobox').click();
await page.locator('.p-select-overlay').last().getByRole('option').first().click();
await box.locator('textarea[placeholder="Lý do chuyển người xử lý"]').fill('E2E');
await box.getByRole('button', { name: 'Chuyển người xử lý' }).click();
```

### Kéo-thả trạng thái (CDK drag-drop — cần mouse thủ công)
`#task-column-{statusId}` là ĐÚNG (id droplist = `task-column-${statusId}`, vd `#task-column-3` = "Đang xử lý"). Nhưng CDK dùng pointer-events nên `dragTo()` thường KHÔNG kích hoạt — dùng mouse từng bước:
```ts
const card = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
const target = page.locator('#task-column-3');
const b1 = await card.boundingBox(); const b2 = await target.boundingBox();
await page.mouse.move(b1.x + b1.width/2, b1.y + b1.height/2);
await page.mouse.down();
await page.mouse.move(b2.x + b2.width/2, b2.y + b2.height/2, { steps: 12 });
await page.mouse.up();
await expect(page.locator('.transition-note')).toBeVisible();
```

### Task card & mở drawer
- Thẻ: `.task-item` (wrapper kéo-thả) chứa `app-task-card` → `article.card`. Tiêu đề `.title` (h4), mã `.task-code`, nút sửa **`.edit-btn`** (chữ "Cập nhật", disabled khi không có quyền).
- Mở drawer: click `article.card` (hoặc `.title`). Mở modal sửa: click `.edit-btn`.
- Ô tiêu đề trong modal: `#task-title` (có thật ở cả create & edit). Nút lưu edit: kiểm text thật trong `.modal-footer` (vd "Lưu thay đổi" — xác nhận lại trên UI).

### Seed data bắt buộc (nếu không có, ĐỪNG dùng `if(count>0)` để bỏ qua)
Gọi `ensureSeedTasks(request)` trong `test.beforeAll` (đã thêm ở `fixtures/auth.ts`): tạo `PW-TASK-001` (IT, gán empIt) và `PW-TASK-CLOSED` (đã đóng). Sau đó các ca TB-08/TD-09/TD-14... có dữ liệu tất định và phải assert thật.
