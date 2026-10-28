# 01 - Repository Inventory

> P1-06 current update (2026-10-21): checklist integrity/normalization, DB parent progress/suggestion, auto/manual mode and scoped activity refresh are implemented. See [current rules and evidence](../progress/P1-06.md); older absent-rollup statements are historical.

> P1-05 current update (2026-10-21): task/project/request main lists are bounded and use scoped server filters/search/sort with URL restoration. See [P1-05 progress and verification limits](../progress/P1-05.md); earlier unbounded main-list findings are superseded.

> Current P1-04 evidence (2026-10-21): implemented typed/confirmed task lifecycle, revision, audited archive and defined duplicate contract. 103 backend tests + 1 browser E2E pass; 18 frontend tests pass. Initial bundle 392.15 kB (<500 kB); NuGet vulnerable-package scan clean. Local non-vector RLS/trigger coverage is focused, not full hosted Supabase verification. See [current progress and limits](../progress/P1-04.md). Older dated evidence below is historical.

> Historical runtime baseline (2026-10-20): 91 backend tests pass including 15 HTTP/PostgreSQL integration tests; 2 frontend tests and production build pass. Existing NuGet advisory and frontend bundle warnings remain. See [current evidence and scope](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). The original documentation-review notice below describes that earlier review only.

> Historical baseline (2026-10-20): 91 backend tests (including 15 HTTP/PostgreSQL), 2 frontend tests and production build passed; advisory/bundle warnings remained. See [runtime evidence and test boundaries](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). Older stage-specific verification below is historical.

## Architecture and source map

| Area | Current source / behavior |
| --- | --- |
| Backend | `backend/EnterpriseTask`: ASP.NET Core `net10.0`; API -> Infrastructure -> Application/Domain |
| Application / Domain | Contracts, handlers, user scope, task workflow/progress/access policies, user lock/role and department hierarchy/manager policies |
| Persistence | EF Core/Npgsql DbContext supplies the connection; PostgreSQL query/command services use parameterized raw SQL |
| Frontend | `enterprise-task-ms`: Angular 21 standalone routes, HttpClient, signals/services; NgRx packages/reducer retained but initialization removed, effects inactive |
| UI | PrimeNG/Aura/PrimeIcons for administration; task board/detail, dashboard, projects, department cards, inter-department requests |
| Tests | `EnterpriseTask.Domain.Tests` and `EnterpriseTask.Api.Tests`; frontend now includes bootstrap/shell and task API/service/board/modal tests |
| Docs | `docs/audit`, `docs/database`, `docs/screenshots`; the old `docs/enterprise_task_codex_audit_prompts` path is not the current audit location |

No repository `AGENTS.md` was found. Generated dependencies/build directories are excluded from this inventory.

## Backend startup and endpoints

`EnterpriseTask.Api/Program.cs` registers controllers, current-user context, infrastructure, bearer authentication, session validation, named role/permission policies, rate limiting, CORS and development Swagger. Actual middleware order is HTTPS redirection -> CORS -> rate limiter -> authentication -> authorization -> controllers. The mutation limiter is therefore not verified to partition by authenticated actor; HTTP coverage remains pending.

JWT secret, issuer and audience are required; the secret must be at least 32 UTF-8 bytes. Database configuration is represented by `DatabaseConnectionOptions`, and health distinguishes missing configuration from connectivity failures. DI also registers user/role readers, user/department administration, the SQL migrator and a no-op seeder.

| Controller | Current route coverage |
| --- | --- |
| Auth | `POST /api/auth/login`, `/refresh`, `/logout`; `GET /api/auth/me` |
| Tasks | Scoped list/detail, activities, form options, create/update, status, assignee, duplicate, comments, extension requests and subtasks |
| Users | Admin-only paged list/detail, lock/unlock, assign/remove role and department scope |
| Roles | Admin-only role list and permission list; role/permission CRUD and role-permission mutation absent |
| Departments | Scoped cards, active options; admin list/tree, create/update, manager assignment and deactivate |
| Projects / InterDepartmentRequests | Project list; request list/options/create/owner/status/message/close workflow |
| Development / DatabaseHealth | Development-only migrate/seed; database/migration health |

## Frontend routing and state

`src/app/app.routes.ts` defines login/forgot-password and an auth-guarded shell. Children include dashboard, tasks, projects, departments, inter-department requests, plus admin-guarded `/admin/users` and `/admin/departments`.

`app.config.ts` provides HttpClient with `authInterceptor`, PrimeNG, NgRx state and mock data sources. Authentication calls the real login endpoint; mock credentials do not provide an offline login fallback. Task/project/department/request services retain mock initial/fallback data in selected read paths. Task state primarily uses `TaskStateStore` and `TaskService`, not NgRx effects.

API base is `https://localhost:7154/api` in `core/constants/app.constants.ts`. CORS permits `http://localhost:4200` and `https://localhost:4200`, not the equivalent `127.0.0.1` origin. Tokens and restored user data are in localStorage; the interceptor attempts refresh after qualifying 401 responses.

## Database lifecycle and remaining infrastructure

`Persistence/Migrations/0001_initial_schema.sql` and `0002_auth_refresh_sessions.sql` are embedded forward-only SQL migrations, tracked by `public.schema_migrations`. `PostgresDatabaseMigrator` baselines the initial migration when `public.tasks` already exists. There are no EF model-generated migrations. See [database setup](../database/README.md) for limitations and recovery.

`supabase_schema_v2_clean.sql` remains a destructive reset/reference script for disposable databases. The seed endpoint is intentionally a no-op; Supabase Auth users/profiles and role bootstrap require manual setup.

No runtime SignalR, scheduled jobs, cache, storage/upload, email, AI provider, embedding pipeline, report/export, Docker or CI workflow was found. Schema tables alone do not establish those features. Focused API/SQL authorization and department/refresh rollback now have disposable PostgreSQL coverage. Full migration baselining, Supabase RLS and application triggers remain outside the suite.
