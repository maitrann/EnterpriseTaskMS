> P2-03 central audit update (2026-12-12, deployed 2026-12-13): migration 0009 adds audit scope/retention columns, a normalising/redacting audit trigger, append-only protection, scoped audit RLS, and the task timeline and audit-log APIs; every disposable-PostgreSQL test now runs on 0009. Deployed to hosted Supabase on 2026-12-13 (hosted E2E 4/4). See [P2-03 evidence](../progress/P2-03.md).

> Secure task attachments update (2026-11-07): private Supabase Storage, authorized task upload/download/delete, durable cleanup, safe-column RLS and Vietnamese progress/error UI are implemented and verified. See [P2-02 evidence and remaining limits](../progress/P2-02.md). Older attachment/storage absence statements below describe the earlier baseline.

# 09 - Database, API Contract and Infrastructure Audit

> P1-06 current update (2026-10-21): checklist integrity/normalization, DB parent progress/suggestion, auto/manual mode and scoped activity refresh are implemented. See [current rules and evidence](../progress/P1-06.md); older absent-rollup statements are historical.

> P1-05 current update (2026-10-21): task/project/request main lists are bounded and use scoped server filters/search/sort with URL restoration. See [P1-05 progress and verification limits](../progress/P1-05.md); earlier unbounded main-list findings are superseded.

> Current P1-04 evidence (2026-10-21): implemented typed/confirmed task lifecycle, revision, audited archive and defined duplicate contract. 103 backend tests + 1 browser E2E pass; 18 frontend tests pass. Initial bundle 392.15 kB (<500 kB); NuGet vulnerable-package scan clean. Local non-vector RLS/trigger coverage is focused, not full hosted Supabase verification. See [current progress and limits](../progress/P1-04.md). Older dated evidence below is historical.

> Historical runtime baseline (2026-10-20): 91 backend tests pass including 15 HTTP/PostgreSQL integration tests; 2 frontend tests and production build pass. Existing NuGet advisory and frontend bundle warnings remain. See [current evidence and scope](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). The original documentation-review notice below describes that earlier review only.

> Historical baseline (2026-10-20): 91 backend tests (including 15 HTTP/PostgreSQL), 2 frontend tests and production build passed; advisory/bundle warnings remained. See [runtime evidence and test boundaries](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). Older stage-specific verification below is historical.

## Schema lifecycle

The backend uses EF Core/Npgsql for connection management and parameterized raw SQL for data access. `ApplicationDbContext` has no complete entity mappings or EF-generated migration history. Forward-only embedded SQL migrations are implemented by `PostgresDatabaseMigrator`:

- `0001_initial_schema.sql`: initial schema without the destructive reset block; recorded as a baseline if `public.tasks` exists.
- `0002_auth_refresh_sessions.sql`: hashed refresh sessions, families and replacement links.
- `0005_task_lifecycle.sql`: archive/revision/index/trigger, archive permission, no authenticated physical task DELETE and active-resource access function. Apply before using new task code.
- `public.schema_migrations`: applied version history; Development-only `POST /api/dev/migrate` invokes migration.
- `POST /api/dev/seed`: intentional no-op, no default users/passwords. Supabase Auth/profile/initial roles are bootstrapped manually.
- `/api/health/database`: configuration/connectivity/migration status without exposing connection values.

The legacy `supabase_schema_v2_clean.sql` is destructive and for disposable databases only. Baseline detection is not a complete schema-equivalence check; empty/existing-schema and failure recovery tests remain required. See [database setup](../database/README.md).

## API and caller map

| Capability | Current contract / caller | Remaining gap |
| --- | --- | --- |
| Auth | login/me/refresh/logout; `AuthService`, interceptor | Restoration does not call `/me`; focused refresh/logout HTTP/DB tests pass, external login/FE concurrency untested |
| Users | Admin paged GET/detail, lock/unlock, role/scope grant/remove; `UserService`, admin UI | Profile create/update, audit and integration suite |
| Roles/permissions | Admin `GET /api/roles`, `/api/roles/permissions`; `RoleService` | Catalog CRUD and `/api/roles/{id}/permissions` mutation absent |
| Departments | Cards/options; admin list/tree/create/update/manager/deactivate; `DepartmentService`, admin UI | List unbounded; UI pagination local; direct audit/cycle/rollback assertions pass, broader invariants/RLS pending |
| Tasks | List/activities/options/create/update/status/assignee/duplicate/comments/extensions/subtasks; `TaskApiClient` | Typed scoped detail/edit, archive and duplicate now work; server paging/filter/search implemented in P1-05 |
| Projects | `GET /api/projects`; `ProjectService` | List only, unbounded |
| Inter-department requests | List/options/create/owner/status/message/close | Unbounded list; mock-shaped FE identity/options; no SLA worker |
| Files/notifications/reports/AI | Schema foundations only | No runtime provider/API path |
| Audit | Task trigger and explicit transactional department audit writes | No general scoped audit query API/UI or user/RBAC audit |

## Infrastructure and contracts

Named authorization policies and `PostgresPermissionChecker` coexist with resource SQL checks. Bearer validation rechecks profile/roles. Login/mutation rate-limit policies exist, but the limiter runs before authentication; actor partitioning needs verification. CORS is restricted to localhost:4200 HTTP/HTTPS. Swagger/OpenAPI are Development-only.

`PostgresCommandBase.ExecuteInTransactionAsync` is used by multi-step task commands, request messaging, refresh rotation and department mutations. Static transaction boundaries are evidence of implementation, not proof of rollback/atomicity under failures. A disposable PostgreSQL/TestServer harness now covers focused auth, audit and rollback paths; full migration/RLS/trigger coverage is still absent.

User list supports server pagination; task/project/request lists now do too; department admin list remains unbounded. Status conflicts map to 409; P1-04A update validates name/status/progress/hours/dates with 400 responses. Department administration uses ProblemDetails-style result mapping, but there is no fully centralized error contract or API versioning. Task revision, archive-only policy and UUID-based generated codes are implemented in P1-04. Existing indexes require representative query-plan checks; vector schema has no runtime pipeline.

No runtime cache, SignalR, scheduler, file storage, email, AI provider, structured tracing/metrics, Docker or CI workflow was found. `appsettings.Local.example.json` is a sanitized reference; real values belong in user secrets/environment. JWT settings are required at startup; absent DB configuration is represented in health, not equivalent to a mandatory connection-string startup exception.

## Verification

Domain tests and department controller unit tests exist, along with two frontend shell tests. Prior P1-03E evidence reports backend build/test and frontend build/test passing, with a frontend bundle warning and a manual department browser mutation check. A subsequent run passed 91 backend tests, including 15 real HTTP/PostgreSQL tests, and 2 frontend tests/build. Direct audit assertions and department/refresh rollback pass. Full production SQL/RLS auth context, migration safety, task triggers and broader mutations remain unverified.
