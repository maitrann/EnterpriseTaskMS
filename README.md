# Enterprise Task Management System

A portfolio implementation of enterprise task workflows with an ASP.NET Core API, Angular UI and PostgreSQL/Supabase. The repository includes application code, forward SQL migrations, authorization rules and reproducible tests. It does not provision a public demo account or contain deployment credentials.

## Stack and architecture

- **Backend:** .NET 10 / ASP.NET Core, JWT bearer sessions, refresh rotation, OpenAPI.
- **Data:** PostgreSQL with parameterized SQL command/query services. EF Core/Npgsql supplies connection and transaction infrastructure; this is not an EF entity-model implementation.
- **Frontend:** Angular 21 standalone components, signals, services and HttpClient.
- **Supabase:** Auth, PostgreSQL and private Storage, accessed through server-side integrations.
- **Verification:** xUnit, disposable PostgreSQL, Angular/Vitest and Playwright.

## Implemented workflows

- Scoped task create/edit/detail, revision conflicts, archive, duplicate and workflow transitions.
- Server-side task/project/request pagination, search and filters, with URL state restoration.
- Persistent subtasks, database integrity rules and automatic/manual parent-progress synchronization.
- Paged comments, replies, internal-note visibility and eligible mentions that never grant task access.
- Private task attachments: upload progress, bounded type/size validation, authorized download/delete, hash verification and durable cleanup after failures.
- User lock/unlock, role/scope grants, department hierarchy/manager administration and department audit.
- Inter-department requests and project overview screens.

Authorization is enforced in the backend and SQL paths. Frontend guards are for usability. Attachment keys are server-generated, credentials remain server-side and confidential attachments inherit task access rules.

## Current boundaries

The application is under active development. General realtime notifications, email delivery, scheduled jobs, reports/exports, AI features and complete user/role catalog editing remain roadmap items. Mention notifications are persisted, but a general notification UI/live transport is not implemented. Attachment formats are limited to PDF, PNG, JPEG and UTF-8 TXT (10 MiB maximum); antivirus and inter-request file UI are outside the implemented scope. Some legacy frontend reads retain fixtures; actual sign-in always calls the API.

See the [traceability matrix](docs/audit/11-srs-traceability-matrix.md), [roadmap](docs/audit/12-implementation-roadmap.md) and [attachment contracts/evidence](docs/progress/P2-02.md) for verified scope rather than treating every schema table or screen as a completed feature.

## Run locally

Prerequisites: .NET 10 SDK, compatible Node.js/npm, and your own PostgreSQL/Supabase environment.

1. Restore backend dependencies: `dotnet restore backend/EnterpriseTask/EnterpriseTask.slnx`.
2. Use [the sanitized configuration example](backend/EnterpriseTask/EnterpriseTask.Api/appsettings.Local.example.json) to configure **user-secrets or environment variables**, not tracked appsettings files. Supply your own database connection, JWT signing secret, Supabase URL/public key and server-only Storage key. Keep profile-password bypass disabled for real Auth verification.
3. Provision a **private** Storage bucket (`task-attachments` by default). Follow [migration and recovery guidance](docs/database/README.md) and apply forward migrations through `0008` before using the current attachment API. In Development, `POST /api/dev/migrate` invokes the migration runner; `GET /api/health/database` reports readiness. The root clean-schema script is a destructive reference for disposable databases, not an upgrade command.
4. Run the API:

   ```powershell
   dotnet run --project backend/EnterpriseTask/EnterpriseTask.Api --launch-profile https
   ```

5. Install/start the frontend:

   ```powershell
   cd enterprise-task-ms
   npm.cmd ci
   npm.cmd start
   ```

Default local URLs: frontend `http://localhost:4200`, API `https://localhost:7154/api`, development Swagger `https://localhost:7154/swagger`. Create your own Auth users and matching profiles/roles; the development seeder does not create default login credentials.

## Tests and evidence

```powershell
# Backend unit + real HTTP/PostgreSQL integration + browser workflow
pwsh scripts/Test-Integration.ps1 -Browser

# Frontend, from enterprise-task-ms
npm.cmd test -- --watch=false
npm.cmd run build
```

The integration runner creates disposable databases. Ordinary test runs explicitly skip PostgreSQL/browser tests when their opt-in settings are absent. On Windows, stop the running API before rebuilding to avoid executable/DLL locks.

Verification recorded on 2026-11-07: **137 distinct backend cases** have passing evidence across the baseline and focused reruns; **38 frontend tests** pass; **4 hosted attachment E2E cases** pass against real Storage. The expanded baseline initially had a browser reload timing failure, then passed its corrected targeted rerun; these figures do not claim a single all-green 137-case batch. The production initial bundle was 392.37 kB, below the existing 500 kB warning budget. Details and limitations are recorded in [the progress report](docs/progress/P2-02.md).

[QA setup](qa/README.md) includes reusable test cases, account-role examples, scripts and API collections. Real QA credentials belong in ignored local configuration; raw screenshots, response snapshots, videos and run reports stay local. Only anonymized, deliberately selected screenshots should be added to `docs/screenshots/`.

## Repository contents

| Path | Purpose |
| --- | --- |
| `backend/EnterpriseTask/` | API, application/domain rules, infrastructure and tests |
| `enterprise-task-ms/` | Angular application and frontend tests |
| `docs/audit/`, `docs/progress/` | Architecture review, traceability, contracts and dated verification |
| `qa/` | Reusable QA plans, examples and automation source |
| `scripts/`, `tools/integration-tests/` | Reproducible disposable integration-test tooling |

See [publication policy](docs/PUBLICATION.md) for what is committed, what stays local and the limitation of removing files from Git history.
