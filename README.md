# Enterprise Task Management System

Full-stack task management system for internal enterprise workflows. The project demonstrates an ASP.NET Core Web API backend, an Angular frontend, JWT authentication, and PostgreSQL/Supabase integration.

## Tech Stack

- Backend: ASP.NET Core Web API, JWT Bearer Authentication, Swagger/OpenAPI
- Data: Supabase PostgreSQL, EF Core DbContext configured with Npgsql, PostgreSQL query/command services
- Frontend: Angular, Angular Router, HttpClient, Signals, Guards, Interceptors
- Tooling: .NET user secrets, Angular CLI, npm

## Key Features

- Login/logout flow with JWT token storage and backend token validation
- Protected Angular routes and API authorization
- Task board with status groups, priority, progress, deadlines, assignee transfer, and task duplication
- Task detail drawer with subtasks, processing notes, comments, activity timeline, extension requests, and completion confirmation
- Project overview with task progress rollup
- Department dashboard and inter-department request workflow
- Mock data fallback for frontend development when the API is not running
- Swagger UI for API exploration during development

## Demo Flow

1. Open the Angular app and sign in with a configured Supabase Auth account whose id matches an active application profile and assigned roles.
2. Review workload and deadline summaries on the dashboard.
3. Open the task board, create or update a task, move it through workflow actions, and inspect the detail drawer.
4. Add subtasks, update progress, request an extension, or transfer the assignee.
5. Open projects to see task progress grouped by project.
6. Open inter-department requests to review cross-department workflow and SLA status.
7. Open Swagger at the backend URL to test secured endpoints with a Bearer token.

## Authentication and Mock Fixtures

Mock data fixtures (not an offline login flow):

- Admin: `admin@etms.local` / `Admin@123`
- Other seeded mock users use `Mock@123`

Actual login always calls the API; fixture credentials are not automatically provisioned and do not provide offline authentication. The backend seed endpoint is intentionally a no-op. Create Supabase Auth users with matching active `public.profiles` rows, then bootstrap roles in `public.user_roles`. Do not commit real passwords.

## Current Status

Admin user and department screens are available at `/admin/users` and `/admin/departments`. User management includes list/detail, lock/unlock and role/scope grants; it is not full user/role/permission CRUD. Department administration includes create/update, hierarchy/manager assignment, deactivate and transaction-bound audit. P1-04 task lifecycle uses typed confirmed API mutations, revision conflicts, UUID codes, scoped detail, audited archive and defined duplicate resets; file upload, realtime/notifications, scheduled jobs, reports/exports and AI are not implemented runtime features.

See [current traceability](docs/audit/11-srs-traceability-matrix.md) and [roadmap](docs/audit/12-implementation-roadmap.md). On 2026-10-21, 103 backend tests plus 1 real browser task E2E and 18 frontend tests pass. Production initial bundle is 392.15 kB under the unchanged 500 kB warning budget; NuGet scan reports no vulnerable packages. Local non-vector RLS/trigger tests are focused, not full hosted Supabase verification. Migration 0005 has been applied to the existing project DB; new environments must apply it before running the code. See [P1-04 evidence and next work](docs/progress/P1-04.md).

## Screenshots

Portfolio screenshots live in `docs/screenshots/`.

![Login](docs/screenshots/login.png)

Recommended screenshots to add after running through the authenticated demo flow:

- `dashboard.png`: overview cards and deadline summary
- `task-board.png`: task board grouped by workflow status
- `task-detail.png`: task detail drawer with subtasks and activity history
- `projects.png`: project progress overview
- `inter-department-requests.png`: request workflow and SLA view

## Run Locally

### Backend

```powershell
cd backend\EnterpriseTask\EnterpriseTask.Api
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=YOUR_SUPABASE_HOST;Port=5432;Database=postgres;Username=postgres;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true"
dotnet user-secrets set "Jwt:Secret" "CHANGE_ME_TO_A_LONG_LOCAL_DEV_SECRET_AT_LEAST_32_CHARS"
dotnet user-secrets set "Jwt:Issuer" "EnterpriseTaskMS"
dotnet user-secrets set "Jwt:Audience" "EnterpriseTaskMSUsers"
dotnet user-secrets set "Auth:RefreshTokenDays" "14"
dotnet user-secrets set "Supabase:Url" "https://YOUR_PROJECT_REF.supabase.co"
dotnet user-secrets set "Supabase:AnonKey" "YOUR_SUPABASE_ANON_PUBLIC_KEY"
dotnet run --launch-profile https
```

Swagger UI is available at `/swagger` in development.

Apply database migrations in Development:

```http
POST /api/dev/migrate
```

Check database/migration health:

```http
GET /api/health/database
```

See `docs/database/README.md` for the forward-only migration workflow, Supabase Auth profile setup, and recovery notes. `supabase_schema_v2_clean.sql` remains a destructive reset script for disposable local/demo databases only.

### Frontend

```powershell
cd enterprise-task-ms
npm install
npm start
```

The frontend runs at `http://localhost:4200` and calls the API base URL defined in `src/app/core/constants/app.constants.ts`.

## Test Commands

Backend:

```powershell
dotnet test backend\EnterpriseTask\EnterpriseTask.slnx
```

For the HTTP/DB baseline (103 backend tests, including 27 integration tests), run; add -Browser for the additional real browser E2E:

```powershell
./scripts/Test-Integration.ps1
```

Without the PostgreSQL binary setting, the ordinary command explicitly skips integration tests. See [test setup and boundaries](backend/EnterpriseTask/EnterpriseTask.Api.Tests/README.md).

Frontend:

```powershell
cd enterprise-task-ms
npm.cmd test -- --watch=false
```

## API Summary

| Area | Endpoints |
| --- | --- |
| Auth | `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout`, `GET /api/auth/me` |
| Tasks | `GET /api/tasks`, `POST /api/tasks`, `GET /api/tasks/{id}`, `PUT /api/tasks/{id}`, task status, assignee, comments, subtasks, duplication, extension review |
| Projects | `GET /api/projects` |
| Departments | Scoped cards/options; admin list/tree/create/update/manager assignment/deactivate with audit |
| Inter-department requests | list, update status, confirm close, messages/workflow endpoints |
| Users and roles | Admin user list/detail, lock/unlock, role/scope grants; role and permission catalogs (catalog editing is not implemented) |
| Development | Development-only forward SQL migration and intentional no-op seed endpoints |
| Health | `GET /api/health/database` |

## Portfolio Notes

Use this wording for the data layer:

> Configured EF Core DbContext with Npgsql and implemented PostgreSQL query/command services for backend data access and processing.

Avoid claiming this project uses EF Core entity modeling unless entity classes and model mappings are added later. The frontend includes NgRx dependencies and a small reducer, but the main application state currently uses Angular signals and services, so NgRx should not be emphasized in the portfolio description.

P1-05 update (2026-10-21): GET tasks/projects/inter-department-requests now returns {items,total,page,pageSize}, default 25 and max 100, with scoped server filters/search/sort. Frontend URLs restore list state. No new DB migration required. See [P1-05 contract and verification](docs/progress/P1-05.md).

P1-05 verification: **109 backend/browser tests and 23 frontend tests pass**, with no skipped tests in the full -Browser run. Production initial bundle: **392.36 kB**, no budget warning. Next: P1-06 subtask/parent progress.

P1-06 update (2026-10-21): migration 0006 owns checklist normalization, transactional parent progress/suggestion, due/assignment/frozen-parent integrity and audit/activity. UI uses confirmed snapshots and auto/manual mode. Baseline: 116 backend/browser and 27 frontend tests pass; initial bundle stays under 500 kB. See [P1-06 rules and deployment evidence](docs/progress/P1-06.md).

Migration 0006 is applied to the existing DB; no pending migration. Counts preserved at 3 tasks/4 subtasks, parent/checklist consistency and rollback-only live trigger probe verified.
