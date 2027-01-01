# Enterprise Task Management System

[![CI](https://github.com/maitrann/EnterpriseTaskMS/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/maitrann/EnterpriseTaskMS/actions/workflows/ci.yml)

A portfolio implementation of enterprise task workflows with an ASP.NET Core API, Angular UI and PostgreSQL/Supabase. The repository includes application code, forward SQL migrations, authorization rules and reproducible tests. It does not provision a public demo account or contain deployment credentials.

## Screenshots

Real screens reading a demo database; the people, companies and figures are fictional.

![Dashboard with totals, deadline warnings and department load](docs/screenshots/dashboard.png)

| Task board | Task detail |
| --- | --- |
| ![Kanban board grouped by status](docs/screenshots/task-board.png) | ![Task drawer with progress and actions](docs/screenshots/task-detail.png) |
| **Inter-department requests** | **Dark mode** |
| ![Requests with department load and SLA](docs/screenshots/requests.png) | ![Dashboard in dark mode](docs/screenshots/dashboard-dark.png) |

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
- Paged comments that authors can correct or delete, replies, internal-note visibility and eligible mentions that never grant task access.
- Private task attachments: upload progress, bounded type/size validation, authorized download/delete, hash verification and durable cleanup after failures.
- Deadline extension requests with approve/reject review.
- User lock/unlock, role/scope grants, department hierarchy/manager administration; departments whose only tasks are archived can be deactivated.
- Inter-department requests (acknowledge, assign owner, status, messages, close) with SLA due time, and projects that leaders create, staff and close ([design](docs/progress/P3-07.md)).
- Central audit trail: every change is written in the same transaction as the business change, append-only, with sensitive values redacted; per-task timeline and a scoped audit-log screen (admins see all, managers their departments).
- Dashboard totals, deadline warnings and department load computed by the server over every task the user may read; finished tasks never count as overdue and hidden confidential tasks are never counted. Project progress uses the same definitions.
- Persistent notifications for task assigned, status changed, new comment, mention and inter-department request updates: own-only list, unread count, mark read/all read, and live delivery over SignalR (PostgreSQL LISTEN/NOTIFY to `/hubs/notifications`), with polling as a fallback.
- Automatic deadline reminders from a background worker: 3 days before, on the day and once overdue; idempotent across restarts and several API instances. Inter-department requests warn ahead by request type and again once overdue ([design](docs/progress/P3-01.md)).
- Planning tools: colour labels, a month calendar of deadlines, dependencies between tasks (no circles, no finishing out of order, hidden tasks counted but never named) and boards that refresh themselves when someone else changes a task ([design](docs/progress/P3-04.md)).

Authorization is enforced in the backend and SQL paths. Frontend guards are for usability. Attachment keys are server-generated, credentials remain server-side and confidential attachments inherit task access rules.

- Task reports by period, department and person for admins, directors and managers, with a five-sheet Excel export that follows the same access rules ([design](docs/progress/P3-03.md)).
- Quick filters, private saved filters and per-department column limits that warn without blocking ([design](docs/progress/P3-05.md)).
- Task templates and weekly or monthly recurring tasks, created once per period even after a restart ([design](docs/progress/P3-06.md)).
- Rule-based advice, without any AI model or outside service: which tasks are likely to miss their deadline and why, who has room for new work, and a fitting priority. Each rule explains itself, counts only tasks the reader may open, and changes nothing until the person saves ([design](docs/progress/P3-10.md)).
- Forgiving Vietnamese text, also without AI: search without diacritics and in any word order, a "did you mean" for typing mistakes, a warning about open work with the same title, and a form filled from one sentence that asks instead of guessing ([design](docs/progress/P3-11.md)).

## Current boundaries

The application is under active development. Email notification fallback, PDF export, AI features and editing the permissions of each role remain roadmap items. Attachment formats are limited to PDF, PNG, JPEG and UTF-8 TXT (10 MiB maximum); antivirus scanning is outside the implemented scope. Password reset by email is not implemented; administrators create accounts and reset passwords ([design](docs/progress/P3-08.md)). Every screen reads from the API and reports load failures; no sample data or account is bundled.

**What is done, what is missing and what comes next: [docs/STATUS.md](docs/STATUS.md)** (Vietnamese).

See the [traceability matrix](docs/audit/11-srs-traceability-matrix.md), [roadmap](docs/audit/12-implementation-roadmap.md) and [attachment contracts/evidence](docs/progress/P2-02.md) for verified scope rather than treating every schema table or screen as a completed feature.

## Run locally

Prerequisites: .NET 10 SDK, compatible Node.js/npm, and your own PostgreSQL/Supabase environment.

1. Restore backend dependencies: `dotnet restore backend/EnterpriseTask/EnterpriseTask.slnx`.
2. Use [the sanitized configuration example](backend/EnterpriseTask/EnterpriseTask.Api/appsettings.Local.example.json) to configure **user-secrets or environment variables**, not tracked appsettings files. Supply your own database connection, JWT signing secret, Supabase URL/public key and server-only Storage key. Keep profile-password bypass disabled for real Auth verification.
3. Provision a **private** Storage bucket (`task-attachments` by default). Follow [migration and recovery guidance](docs/database/README.md) and apply forward migrations through `0019` before running the current API (0009 = central audit, 0010 = notifications, 0011 = deadline reminders, 0012 = task dependencies, 0013 = saved filters and column limits, 0014 = task templates, 0015 = request reminders, 0016 = extension and request notifications, 0017 = corrections, 0018 = temporary passwords, 0019 = request attachments). Realtime notifications need a session-mode or direct PostgreSQL connection for `LISTEN` (the Supabase transaction pooler on port 6543 does not support it); if `ConnectionStrings:DefaultConnection` uses that pooler, set `Notifications:Realtime:ListenConnectionString` to a session-mode connection in user-secrets. In Development, `POST /api/dev/migrate` invokes the migration runner; `GET /api/health/database` reports readiness. The root clean-schema script is a destructive reference for disposable databases, not an upgrade command.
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

To fill a **demo** database with a small, realistic data set (36 tasks, 6 projects, 10 requests, with matching audit history), see [scripts/demo-data/reset-demo-data.sql](scripts/demo-data/reset-demo-data.sql). It deletes the existing business data, so it refuses to run until you confirm it inside the file.

## Tests and evidence

```powershell
# Backend unit + real HTTP/PostgreSQL integration + browser workflow
pwsh scripts/Test-Integration.ps1 -Browser

# Frontend, from enterprise-task-ms
npm.cmd test -- --watch=false
npm.cmd run build
```

GitHub Actions runs the same backend, browser and frontend checks on every push, without secrets. The integration runner creates disposable databases. Ordinary test runs explicitly skip PostgreSQL/browser tests when their opt-in settings are absent. On Windows, stop the running API before rebuilding to avoid executable/DLL locks.

Latest full run (CI, 2027-01-01): **133 domain tests** and **158 API/integration tests** pass, including two browser workflows, one of which signs in as each of the five roles (skipped unless `-Browser` is given); **172 frontend tests** pass; the production build's initial bundle is about 369 kB, below the 500 kB warning budget. The Playwright suite (`qa/automation/playwright`, 16 specs, 113 tests) runs in CI through `scripts/Test-Playwright.ps1`, which starts a disposable PostgreSQL with the demo data, the real API and web app, and in-memory stand-ins for Supabase Auth and Storage. An earlier version ran against the real Supabase project on 2026-12-14. Details per work item are in [docs/progress](docs/progress/) (P2-03 audit, P2-04 notifications, P3-01 reminders, P3-03 reports, P3-04 planning tools, P3-05 board settings, P3-10 rule-based advice, P3-11 search and quick entry).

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
