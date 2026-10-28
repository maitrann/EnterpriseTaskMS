# Environment Setup — ETMS (cho QA)

## 1. Yêu cầu

- .NET SDK 10, Node.js + npm (cho frontend), PowerShell 7 (`pwsh`) để chạy smoke script.
- Truy cập 1 PostgreSQL: Supabase của dự án **hoặc** PostgreSQL cục bộ dùng-rồi-bỏ.
- (Tuỳ chọn) Trình điều khiển REST: VS Code REST Client (đọc `api/*.http`) hoặc Postman.

## 2. Cấu hình backend (user-secrets, Development)

```powershell
cd ..\backend\EnterpriseTask\EnterpriseTask.Api

# Bắt buộc
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=YOUR_HOST;Port=5432;Database=postgres;Username=postgres;Password=YOUR_PWD;SSL Mode=Require;Trust Server Certificate=true"
dotnet user-secrets set "Jwt:Secret" "QA_LOCAL_DEV_SECRET_AT_LEAST_32_CHARS_123456"
dotnet user-secrets set "Jwt:Issuer" "EnterpriseTaskMS"
dotnet user-secrets set "Jwt:Audience" "EnterpriseTaskMSUsers"
dotnet user-secrets set "Auth:RefreshTokenDays" "14"

# Chọn 1 trong 2 cách auth:
# (A) Supabase Auth thật (login bằng mật khẩu):
dotnet user-secrets set "Supabase:Url" "https://YOUR_PROJECT_REF.supabase.co"
dotnet user-secrets set "Supabase:AnonKey" "YOUR_ANON_KEY"

# (B) Bypass local (chỉ DB dùng-rồi-bỏ, bỏ trống Supabase ở trên):
dotnet user-secrets set "Auth:AllowProfilePasswordBypass" "true"
```

> `Jwt:Secret` phải ≥ 32 byte UTF-8, nếu không API ném lỗi khi khởi động. `Jwt:ExpireMinutes` mặc định 120 (access token).

## 3. Chạy backend

```powershell
cd ..\backend\EnterpriseTask\EnterpriseTask.Api
dotnet run --launch-profile https
```

- https: `https://localhost:7154`, http: `http://localhost:5264`.
- Swagger (Development): `https://localhost:7154/swagger` — có nút Authorize để dán Bearer token.

### Áp migration & kiểm tra DB

```http
GET  https://localhost:7154/api/health/database      # kỳ vọng status "Healthy"
POST https://localhost:7154/api/dev/migrate           # kỳ vọng last=0006, pending=[]
```

`POST /api/dev/seed` cố ý là **no-op** (không tạo user/mật khẩu).

## 4. Tạo tài khoản & dữ liệu test

Theo `01-test-accounts.md`:
- Đường (A): tạo 8 user trên Supabase Auth → chạy `scripts/setup-test-accounts.sql` (khối email-lookup) → chạy khối LOCK cho `qa.locked`.
- Đường (B): chạy khối "LOCAL AUTH SHIM" trong `scripts/setup-test-accounts.sql` (insert auth.users + profiles + roles + scopes + dữ liệu mẫu).

Chạy SQL bằng `psql`, Supabase SQL Editor, hoặc bất kỳ client PostgreSQL nào:
```powershell
psql "Host=...;Port=5432;Database=postgres;Username=postgres;Password=..." -f .\scripts\setup-test-accounts.sql
```

## 5. Chạy frontend (cho UI E2E)

```powershell
cd ..\enterprise-task-ms
npm install
npm start      # http://localhost:4200  (truy cập bằng localhost, KHÔNG dùng 127.0.0.1 vì CORS)
```
FE gọi API base `https://localhost:7154/api` (`src/app/core/constants/app.constants.ts`). Nếu dùng profile http, cần đổi hằng này hoặc chạy backend https.

## 6. Mẹo xử lý chứng chỉ https tự ký

- `pwsh`: `Invoke-RestMethod ... -SkipCertificateCheck` (smoke script đã bật sẵn).
- Trình duyệt: chấp nhận cảnh báo chứng chỉ `localhost` một lần.
- Hoặc tin chứng chỉ dev: `dotnet dev-certs https --trust`.

## 7. Bộ test tự động của dev (tham chiếu regression)

```powershell
# từ repo root — dùng DB tạm, không đụng connection string ứng dụng
..\scripts\Test-Integration.ps1 -NoRestore -Browser
cd ..\enterprise-task-ms; npm.cmd test -- --watch=false; npm.cmd run build
```
QA dùng kết quả này làm mốc regression; bộ QA ở đây tập trung vào test thủ công/bán tự động có evidence.

## 8. Baseline snapshot (chụp mốc trước/sau khi test trên Supabase thật)

Vì test chạy thẳng trên Supabase đang kết nối (DB duy nhất của dự án), **chụp mốc trước khi bắt đầu** và **đối chiếu sau khi teardown** để chắc chắn không còn rác và dữ liệu gốc không bị ảnh hưởng ngoài ý muốn.

Chạy trên SQL Editor của Supabase (role postgres/service) và lưu kết quả vào `evidence/runs/<ngày>/baseline-before.txt` / `baseline-after.txt`:

```sql
-- Đếm tổng quát
SELECT
  (SELECT count(*) FROM public.tasks)                         AS tasks_total,
  (SELECT count(*) FROM public.tasks WHERE code LIKE 'QA-%'
      OR title LIKE 'QA %' OR title LIKE 'SMOKE%')             AS tasks_qa,
  (SELECT count(*) FROM public.subtasks)                      AS subtasks_total,
  (SELECT count(*) FROM public.profiles)                      AS profiles_total,
  (SELECT count(*) FROM public.profiles
      WHERE email LIKE 'qa.%@etms.local')                     AS profiles_qa,
  (SELECT count(*) FROM public.departments)                   AS departments_total;
```

Kỳ vọng:
- **Trước test**: `tasks_qa` nên = 0 (chưa chạy seed) hoặc = 3 (đã chạy seed QA-IT-001/QA-IT-CONF-001/QA-HR-001). Ghi lại `tasks_total` gốc (doc hiện ghi 3 task / 4 subtask).
- **Sau test + teardown**: `tasks_qa` = 0; `tasks_total` và `subtasks_total` trở về bằng mốc trước (trừ phần seed QA đã xoá); `profiles_qa` = 8 (giữ tài khoản).

Nếu Supabase plan có **PITR/backup**, ghi lại thời điểm ngay trước khi chạy đợt test để có thể khôi phục nếu cần. Script dọn dữ liệu: `scripts/teardown-test-data.sql`.
