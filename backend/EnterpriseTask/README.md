# EnterpriseTask Backend

ASP.NET Core Web API for the Enterprise Task Management System. The backend exposes secured REST endpoints for authentication, tasks, projects, departments, inter-department requests, development database migrations and a no-op seed endpoint, and database health checks.

## Stack

- ASP.NET Core Web API
- JWT Bearer Authentication and authorization
- Supabase PostgreSQL
- EF Core DbContext configured with Npgsql
- PostgreSQL query/command services for data access
- Swagger/OpenAPI in development

## Configuration

The API reads the database connection string from `ConnectionStrings:DefaultConnection`.
It also supports `ConnectionStrings:Default` for compatibility with older local configs.
Do not commit the real Supabase password to `appsettings.json`.

For local development, use .NET user secrets from the API project:

```powershell
cd backend\EnterpriseTask\EnterpriseTask.Api
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=YOUR_SUPABASE_HOST;Port=5432;Database=postgres;Username=postgres;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true"
dotnet user-secrets set "Jwt:Secret" "CHANGE_ME_TO_A_LONG_LOCAL_DEV_SECRET_AT_LEAST_32_CHARS"
dotnet user-secrets set "Jwt:Issuer" "EnterpriseTaskMS"
dotnet user-secrets set "Jwt:Audience" "EnterpriseTaskMSUsers"
dotnet user-secrets set "Auth:RefreshTokenDays" "14"
dotnet user-secrets set "Supabase:Url" "https://YOUR_PROJECT_REF.supabase.co"
dotnet user-secrets set "Supabase:AnonKey" "YOUR_SUPABASE_ANON_PUBLIC_KEY"
```

Use the Supabase project URL without `/rest/v1`. The anon key is the public anon API key, not a secret service-role key.

You can also use an environment variable:

```powershell
$env:ConnectionStrings__DefaultConnection="Host=YOUR_SUPABASE_HOST;Port=5432;Database=postgres;Username=postgres;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true"
```

Check the database connection:

```http
GET /api/health/database
```

Apply forward-only SQL migrations in Development:

```http
POST /api/dev/migrate
```

The migration endpoint is disabled outside Development. It creates `public.schema_migrations`, applies embedded SQL migrations once, and records the initial migration as a baseline when an existing EnterpriseTask schema is detected. The old `supabase_schema_v2_clean.sql` script is a destructive reset script for disposable local/demo databases only.

`POST /api/dev/seed` is intentionally a no-op. Create users in Supabase Auth, ensure each `auth.users.id` has a matching `public.profiles.id`, then assign roles in `public.user_roles`; the backend does not create default passwords.

See `docs/database/README.md` for clean setup, Supabase Auth profile setup, existing database baseline, and recovery notes.

## Run

```powershell
dotnet run --project EnterpriseTask.Api --launch-profile https
```

In development, Swagger UI is available at `/swagger`.

## API Summary

| Area | Endpoints |
| --- | --- |
| Auth | `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout`, `GET /api/auth/me` |
| Tasks | `GET /api/tasks`, `POST /api/tasks`, `PUT /api/tasks/{id}`, status update, assignee transfer, comments, subtasks, duplication, extension review |
| Projects | project listing for frontend options and overview pages |
| Departments | scoped cards/options, admin list/tree/create/update/manager assignment/deactivate with audit |
| Inter-department requests | request list, status updates, close confirmation, request messages |
| Users and roles | Admin user list/detail, lock/unlock, role/scope grants; role and permission catalogs (catalog editing is not implemented) |
| Development | Development-only forward SQL migration and intentional no-op seed endpoints |
| Health | `GET /api/health/database` |

## Portfolio Wording

Recommended wording:

> Configured EF Core DbContext with Npgsql and implemented PostgreSQL query/command services for backend data access and processing.

Avoid saying the project uses EF Core entity modeling unless entity classes and explicit model mappings are added later.

## Tests

From the repository root, run `./scripts/Test-Integration.ps1` for the full unit + HTTP/PostgreSQL baseline. See [test setup and scope](EnterpriseTask.Api.Tests/README.md). The suite uses disposable local DBs and does not read the application/Supabase connection string.

## P1-04 runtime update (2026-10-21)

Task lifecycle now uses typed scoped detail, expectedRevision updates, UUID codes, audited archive-only deletion and explicit duplicate resets. 0005_task_lifecycle.sql is applied to the existing project DB (2026-10-21); apply it before using new code in another environment. 103 backend tests plus 1 browser E2E pass; NuGet vulnerable-package scan is clean. See [current progress and limits](../../docs/progress/P1-04.md).

P1-05 update (2026-10-21): GET tasks/projects/inter-department-requests now returns {items,total,page,pageSize}, default 25 and max 100, with scoped server filters/search/sort. Frontend URLs restore list state. No new DB migration required. See [P1-05 contract and verification](../../docs/progress/P1-05.md).

P1-05 verification: **109 backend/browser tests and 23 frontend tests pass**, with no skipped tests in the full -Browser run. Production initial bundle: **392.36 kB**, no budget warning. Next: P1-06 subtask/parent progress.

P1-06 update (2026-10-21): migration 0006 owns checklist normalization, transactional parent progress/suggestion, due/assignment/frozen-parent integrity and audit/activity. UI uses confirmed snapshots and auto/manual mode. Baseline: 116 backend/browser and 27 frontend tests pass; initial bundle stays under 500 kB. See [P1-06 rules and deployment evidence](../../docs/progress/P1-06.md).

Migration 0006 is applied to the existing DB; no pending migration. Counts preserved at 3 tasks/4 subtasks, parent/checklist consistency and rollback-only live trigger probe verified.
