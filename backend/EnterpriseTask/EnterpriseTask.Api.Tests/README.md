# Backend HTTP/PostgreSQL Tests

Run from the repository root:

```powershell
dotnet restore backend/EnterpriseTask/EnterpriseTask.slnx
dotnet test backend/EnterpriseTask/EnterpriseTask.slnx --no-restore
```

Without `ETMS_TEST_PG_BIN`, the 39 PostgreSQL integration tests (plus the optional browser test) are explicitly skipped, not passed. The 72 domain and 4 direct controller tests still execute. A unit-only run is not the full backend baseline.

## Full baseline with disposable PostgreSQL

```powershell
./scripts/Test-Integration.ps1
```

On Windows x64, the runner installs the pinned PostgreSQL binary package using `tools/integration-tests/package-lock.json` when necessary. Node/npm and .NET 10 must be available. The [binary package](https://github.com/leinelissen/embedded-postgres) is test tooling only; it is not a frontend or production dependency. To use already-installed PostgreSQL binaries on any supported platform:

```powershell
./scripts/Test-Integration.ps1 -PostgresBin 'C:/path/to/postgres/bin'
```

After restoring packages, `-NoRestore` avoids another NuGet restore. The runner restores the previous environment variable when finished. PostgreSQL must be allowed to start child processes and bind a loopback port; Windows restricted-token sandboxes can prevent `initdb` from starting.

The fixture creates a new temporary cluster with a random loopback port and generated password, then one uniquely named database per test. It stops PostgreSQL and deletes only its own cluster/database data. It never reads an application/Supabase connection string or accepts an external DB URL. Tests do not need real accounts, passwords or API secrets.

## Coverage and boundaries

- Real `Program` through `WebApplicationFactory`, real JWT bearer validation, current-profile/role checks, named authorization policies and PostgreSQL query/command services. No fake authentication handler or in-memory database.
- Anonymous 401, non-admin 403 with no side effects, confidential task list/comment denial, assigned-user access and missing comment permission.
- Locked users/stale role claims denied on subsequent HTTP calls.
- Department create/update/manager/deactivate writes persisted audit actor, entity and before/after JSON. Hierarchy cycles return 409 without mutation/audit.
- HTTP refresh rotation stores hashes, rejects replay, issues usable access tokens; concurrent refresh has one winner; logout revokes the target family and preserves unrelated sessions; unknown/expired/inactive sessions are rejected.
- Fault-injection triggers verify that failed department audit rolls back create/update, and failed refresh replacement rolls back revocation so retry can succeed. These failure tests call production commands/services directly against PostgreSQL; successful/rejected request paths use HTTP.

Initial types/table DDL is extracted from production 0001, excluding pgvector. The fixture installs production non-vector functions, triggers and RLS policies with local auth.users/auth.uid() shims, then applies 0002/0005. Ordinary API connections use the test owner; direct SET LOCAL ROLE authenticated tests assert actual task RLS denial, archive concealment and no physical DELETE. Focused assertions cover audit actor and assigned-task trigger rollback; this does not prove every policy/trigger or hosted Supabase behavior.

Ordinary HTTP requests use locally signed fixture JWTs. Refresh sessions are seeded as hashed fixture records; the external Supabase password-login endpoint is not mocked or called. Do not infer access-token revocation on logout: the current contract revokes refresh families, while access tokens retain their lifetime/profile/role checks.

Frontend baseline remains:

```powershell
cd enterprise-task-ms
npm.cmd ci
npm.cmd test -- --watch=false
npm.cmd run build
```

Static frontend labels must remain valid UTF-8 Vietnamese with correct accents. P1-04A adds accented edit/loading/error feedback; DB-provided display text is unchanged.

## P1-04 regression and browser coverage

TaskEditingTests adds 7 HTTP/DB edit tests; TaskLifecycleTests adds 5 lifecycle/RLS tests. Baseline: 103 backend tests pass (72 domain + 4 controller + 27 HTTP/DB). Default runner intentionally skips BrowserTaskTests; `./scripts/Test-Integration.ps1 -NoRestore -Browser` includes it for 104 tests. Frontend: 18 tests pass.

Browser requires frontend npm dependencies, Node and installed Microsoft Edge. Playwright starts Angular, Kestrel and a disposable database. It uses a fixture JWT and a transparent local transport proxy, then verifies create/edit/reload/copy/CDK status drag/reload/archive/reload plus retained DB data. No business response mocks, hosted Supabase login or deployed CORS test. Screenshot: .test-artifacts/p104-browser.png (ignored).

See [P1-04 evidence and limits](../../../docs/progress/P1-04.md).

## P1-05 paging evidence

TaskPagingTests (3), MainListPagingTests (1) and ListQueryPlanTests (1) cover bounded task/project/request contracts, scoped total/items, stable ties, Unicode/literal search, combined filters, bad query 400 and representative EXPLAIN ANALYZE. Fixture now installs the production non-vector indexes as well as tables/functions/triggers/RLS. BrowserTaskTests additionally checks page navigation, finding a task outside the first page, URL reload and project/request empty states. See [P1-05 details](../../../docs/progress/P1-05.md).

Current full P1-05 run: **109/109 pass, 0 skipped** (72 domain + 4 controller + 32 HTTP/DB + 1 browser); frontend **23/23** and production build pass. Earlier P1-04 counts above are stage-specific history.

## P1-06 integrity evidence

SubtaskIntegrityTests adds 7 tests for canonical progress/completion, auto/manual mode, explicit clearing, scope/assignment/due exceptions, concurrent API plus authenticated SQL, consistent parent/checklist read snapshots, one parent update per bulk statement, frozen parents and rollback of child/parent/activity/audit. The migration-backfill test starts without 0006 and injects failure to prove data and disabled-guard changes roll back, then verifies legacy closed rows are normalized without reopening. BrowserTaskTests also covers 0/100/50, mode switching, reload and deleting the last item. See [P1-06 evidence](../../../docs/progress/P1-06.md).

P1-06 baseline: **116/116 backend/browser pass, no skips; 27/27 frontend pass**. Focused P1-06 tests are re-run after the final snapshot/migration runner hardening. Previous P1-04/P1-05 counts remain historical.
