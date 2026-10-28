# Database Setup and Migration Lifecycle

The current backend uses an EF Core `DbContext` for the PostgreSQL connection and raw SQL query/command services for application data access. Schema changes are managed as forward-only SQL migrations embedded in `EnterpriseTask.Infrastructure`.

## Local Configuration

Do not commit real connection strings, JWT secrets, Supabase keys, passwords, or access tokens.

Use .NET user secrets from the API project:

```powershell
cd backend\EnterpriseTask\EnterpriseTask.Api
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=YOUR_SUPABASE_HOST;Port=5432;Database=postgres;Username=postgres;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true"
dotnet user-secrets set "Jwt:Secret" "CHANGE_ME_TO_A_LOCAL_SECRET_WITH_AT_LEAST_32_UTF8_BYTES"
dotnet user-secrets set "Jwt:Issuer" "EnterpriseTaskMS"
dotnet user-secrets set "Jwt:Audience" "EnterpriseTaskMSUsers"
dotnet user-secrets set "Auth:RefreshTokenDays" "14"
dotnet user-secrets set "Supabase:Url" "https://YOUR_PROJECT_REF.supabase.co"
dotnet user-secrets set "Supabase:AnonKey" "YOUR_SUPABASE_ANON_PUBLIC_KEY"
```

`backend/EnterpriseTask/EnterpriseTask.Api/appsettings.Local.example.json` is a sanitized reference only. Prefer user secrets or environment variables for real values.

Use the Supabase project URL without `/rest/v1`. The anon key is the public anon API key, not a secret service-role key.

## Applying Migrations in Development

Start the API in Development, then call:

```http
POST /api/dev/migrate
```

The endpoint is hidden outside Development. It:

- Creates `public.schema_migrations` if needed.
- Applies embedded `Persistence/Migrations/*.sql` files in version order.
- Records each migration once.
- Records `0001_initial_schema.sql` as a baseline without running it when an existing EnterpriseTask schema is detected.

Check status with:

```http
GET /api/health/database
```

The health response distinguishes:

- `Misconfigured`: missing database configuration.
- `Unhealthy`: configured but cannot connect.
- `Healthy`: connected and able to read migration status.

No secret or connection string value is returned.

## Existing Database Baseline

If the database already has the current EnterpriseTask schema, do not run the old reset script. Call `POST /api/dev/migrate` once. The migrator detects `public.tasks` and records the initial migration as a baseline.

This skips the initial schema script for an existing database. Detection checks for `public.tasks`; it does not prove the rest of the schema matches the baseline. Compare the existing schema with the initial migration before baselining. Later migrations still execute, and migration SQL plus history insertion are not wrapped in one shared transaction by the current runner. Keep backups and use the recovery procedure below; empty/existing-schema and failure recovery integration tests remain pending.

## Clean Database Setup

For a new Supabase database (Supabase Auth objects and required extension support must already be available; this is not a standalone vanilla PostgreSQL bootstrap):

1. Configure user secrets or environment variables.
2. Start the API in Development.
3. Call `POST /api/dev/migrate`.
4. Create users in Supabase Auth and ensure each has a matching active `public.profiles` row with the same id (see below).
5. Bootstrap the initial admin role in `public.user_roles`; subsequent supported role/scope changes can use the admin user UI.

`POST /api/dev/seed` is intentionally a no-op. It does not create default users or passwords.

## Supabase Auth Login Data

Authentication uses Supabase Auth first, then loads the application profile from public tables:

1. Supabase Auth validates `auth.users.email` and password.
2. The API receives `auth.users.id`.
3. The API loads the matching row from `public.profiles`.
4. The API loads roles from `public.user_roles`.

For each login user, make sure `public.profiles.id` matches `auth.users.id`:

```sql
insert into public.profiles (id, email, full_name, is_active)
values (
  'AUTH_USER_UUID',
  'admin.truong.tran@etms.local',
  'Truong Tran',
  true
)
on conflict (id) do update set
  email = excluded.email,
  full_name = excluded.full_name,
  is_active = true;
```

Assign an admin role for local testing:

```sql
insert into public.user_roles (user_id, role_id)
select
  'AUTH_USER_UUID',
  r.id
from public.roles r
where r.code = 'admin'
on conflict do nothing;
```

Replace `AUTH_USER_UUID` with the actual user id from `auth.users`.

## Refresh Token Sessions

`0002_auth_refresh_sessions.sql` creates `public.auth_refresh_sessions` for local API-issued refresh tokens. The API stores SHA-256 hashes only. Access tokens remain short-lived JWTs; refresh tokens rotate through `POST /api/auth/refresh`, and `POST /api/auth/logout` revokes the refresh-token family. This is not an access-token blacklist: a previously issued access token can remain valid until expiry while its profile/roles still validate. Bearer validation rechecks active profile and current role claims; focused refresh/replay/concurrency, family logout and replacement-failure rollback now pass HTTP/PostgreSQL tests. External Supabase login, production RLS and full migration lifecycle remain unverified by that suite.

## Recovery Notes

Migrations are forward-only. If a migration fails:

1. Stop deployment.
2. Inspect `public.schema_migrations` to confirm whether the failed version was recorded.
3. Restore from database backup if the migration partially changed data before failure.
4. Fix the migration in a new forward migration when possible.
5. Do not edit already-applied migration files in shared environments.

## Legacy Reset Script

`supabase_schema_v2_clean.sql` is still useful as a local reference and for disposable demo databases only. It contains destructive `DROP ... CASCADE` statements and must not be used as an incremental migration path.

## Isolated Integration Tests

Run `./scripts/Test-Integration.ps1` from the repository root. The fixture creates a disposable local PostgreSQL cluster and a fresh database per test, never consuming the application connection string. It uses production non-vector table/type/function/trigger/RLS SQL and migrations 0002/0005 with local auth.users/auth.uid() shims. Focused authenticated-role RLS and task-trigger assertions pass. It does not validate every policy/trigger, pgvector, hosted Supabase login or deployed migration equivalence. See [test setup and coverage](../../backend/EnterpriseTask/EnterpriseTask.Api.Tests/README.md).

## P1-04 task lifecycle migration

Apply **0005_task_lifecycle.sql** in sequence through the existing migration runner before using the new task code on an existing database. It adds archived_at/archived_by/revision, an active-task index and revision trigger, task.archive permission (admin by default), revokes authenticated DELETE on tasks and replaces can_access_task to conceal archived resources. No reset or destructive backfill is performed. Applied to the existing project database on 2026-10-21 with explicit user authorization. Its history already contained 0003_collision_safe_task_code and 0004_task_archive_policy; the new lifecycle migration was therefore numbered 0005 to preserve history. SQL and the ledger record were committed atomically. Runtime status reports last=0005 and no pending migrations; task list/detail queries succeed and all 3 existing task rows remain. This is migration/read verification, not a full hosted authorization acceptance suite. Archive is retained-data deletion through POST /api/tasks/{id}/archive; no physical delete/restore API. The old clean schema script alone does not contain this feature migration.

## P1-06 checklist integrity migration

0006_subtask_integrity.sql requires 0005. Apply SQL and the schema_migrations record in one transaction. It normalizes existing checklist progress/done/status/timestamps and backfills parent progress/suggestion while preserving task statuses and row counts. Legacy status/due guards are disabled only for this backfill under exclusive tasks/subtasks table locks, then re-enabled. It installs statement-level locking/rollup, per-row integrity and transactional audit/activity triggers. Failure rollback (including guard state) is tested; see [P1-06 rules and deployment evidence](../progress/P1-06.md).

Deployment verification (2026-10-21): 0006 is applied to the existing project database (PostgreSQL 17.6), ledger last=0006/pending=[]. Task/subtask counts remain 3/4, child/parent inconsistency counts are zero, validation guards are enabled and runtime list/detail reads succeed. A live trigger probe ran inside a savepoint and was fully rolled back. No trial task/checklist records were committed.
