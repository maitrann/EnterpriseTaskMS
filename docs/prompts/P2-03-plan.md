# P2-03 - Central Audit and Timeline: implementation plan (draft for review)

Status: **plan only, no code changed.** Source: `docs/audit/12-implementation-roadmap.md` (P2-03), audit 05 coverage matrix,
and a reading of the current source on 2026-12-12 (commit `3aa9753`).

## 1. Goal and acceptance (from roadmap)

- Capture important changes consistently and make them queryable.
- **Acceptance:** each required mutation creates exactly one correlated event; queries never leak metadata of entities the caller cannot access.
- **Tests:** event coverage, rollback / no phantom event, redaction, scope, pagination.
- **DoD:** audit 05 coverage matrix satisfied, retention and redaction documented.
- **Commit boundary:** (1) audit writer + transaction integration, (2) read API + UI.

## 2. What exists today (verified in source)

| Area | Current state | Gap |
|---|---|---|
| Table `audit_logs` (0001) | actor, action, entity_name, entity_id, old/new jsonb, ip, user_agent, created_at; 3 indexes | No correlation id, no scope columns (task/department), no event source, no retention field |
| Actor context | Task commands call `set_config('request.jwt.claim.sub', actor, true)`; triggers read `auth.uid()` | User-admin and inter-request commands never set it, so triggers there would record `NULL` actor |
| Task trigger `audit_task_changes` (0001) | Logs create (full `to_jsonb(NEW)`), status, due date, priority | Title, description, department, security level, estimate, project changes not audited; **create stores the whole row with no redaction** |
| Task archive | Explicit `task.archived` insert in `PostgresTaskCommands.ArchiveAsync` | OK |
| Subtasks / progress (0006) | Trigger writes audit + activity | OK |
| Comments / mentions (0007) | Trigger writes audit + activity | OK |
| Attachments (0008) | Trigger writes audit + activity | OK |
| Departments | Explicit transaction-bound audit in `PostgresDepartmentAdministrationCommands` | OK, but uses its own insert, not a shared writer |
| Task assignments (assign, co-assignee, watcher, transfer) | `task_assignments` written in `PostgresTaskCommands` (lines ~470, 721-817) | **No audit** |
| Extension request / review | Commands exist | **No audit** |
| User lock/unlock, role assign/remove, scope assign/remove | `PostgresUserAdministrationCommands` (5 methods) | **No audit** (critical RBAC changes) |
| Inter-department requests (create, acknowledge, assign owner, status, message, close) | `PostgresInterDepartmentRequestCommands` | **No audit** |
| Timeline read | `GET api/tasks/activities?taskId=` → `GetActivitiesAsync` | **Unpaged**; repeats its own scope SQL instead of the shared task scope |
| Audit read API / UI | none | Missing |
| RLS on `audit_logs` (0001) | SELECT for **any** admin/director/manager, all rows | **A manager can read audit rows of other departments** via direct Supabase access. To be scoped |
| Delete / update protection | No API route; RLS has no UPDATE/DELETE policy | Not enforced at the DB level for the service role |
| Permission `audit.view` | Seeded in 0001 | Not used by any endpoint |

## 3. Design

### 3.1 One writer, inside the mutation transaction
- New SQL function `public.write_audit(action, entity_name, entity_id, old jsonb, new jsonb, task_id, department_id)`.
  - Reads the actor from `request.jwt.claim.sub` and the correlation id from `app.correlation_id` (both transaction-local).
  - Passes old/new through `public.audit_redact(jsonb)`.
  - Inserts into `audit_logs`.
- Existing triggers (task, subtask, comment, attachment) are re-pointed to `write_audit` with **no behaviour change** other than redaction and the new columns.
- C#: a small `IAuditContext` helper in Infrastructure.
  - It sets actor + correlation id at the start of every command transaction.
  - It reuses the pattern `PostgresTaskCommands.ExecuteTaskAsync` already uses, extended to user-admin, inter-request and department commands.
- Because every write happens in the same transaction as the business change, a rollback removes the audit row too: no phantom events.

### 3.2 Redaction rule
- Allow-list per entity: only listed fields are stored.
- Never stored:
  - password, token, refresh token, hash, storage/object key, signed URL, file bytes;
  - comment body and request message body (only id + length).
- Task create stops storing `to_jsonb(NEW)` and stores the allow-listed fields only.

### 3.3 Correlation
- One `correlation_id` per API request (generated in a middleware, also returned in the `X-Correlation-Id` header).
- Example: when one "update task" call changes status, due date and assignee, its 3 rows share the id.
- The UI groups them into one timeline entry.

### 3.4 Read side
- `GET api/tasks/{taskId}/timeline?page&pageSize`
  - Paged, ordered newest first.
  - Reuses the shared task access path (`ITaskAccessReader` / `can_access_task`).
  - Comment and internal-note rows keep using `can_read_task_comment_as`.
  - The old `GET api/tasks/activities` stays for compatibility but becomes bounded (page size max 100).
- `GET api/audit-logs?actorId&entityName&entityId&action&from&to&page&pageSize`
  - Requires `audit.view`.
  - Admin sees everything. Manager sees only rows whose `department_id` is inside his department scope. Everyone else gets 403.
  - Max range 92 days, page size max 100.
- No secret, token or file byte ever appears in a response (redaction happens on write, the DTO is an allow-list on read).

## 4. Migration `0009_central_audit.sql` (forward-only, additive)

1. `ALTER TABLE audit_logs ADD COLUMN`:
   - `correlation_id uuid`
   - `task_id uuid NULL` (scope helper)
   - `department_id bigint NULL` (scope helper)
   - `source text NOT NULL DEFAULT 'app'`
   - `retain_until timestamptz NULL`
2. Indexes:
   - `(task_id, created_at DESC)`
   - `(department_id, created_at DESC)`
   - `(correlation_id)`
   - `(action, created_at DESC)`
3. Functions: `audit_redact(jsonb, text)` and `write_audit(...)`.
4. `CREATE OR REPLACE` the existing audit trigger functions so they call `write_audit`: task, subtask, comment, mention, attachment.
5. New audit triggers:
   - `task_assignments`: insert/delete → `task.assignee_added` / `task.assignee_removed`, with assignment type.
   - Extended `audit_task_changes` for title, description (length only), department, project, security level, estimate.
6. Append-only guard: a `BEFORE UPDATE OR DELETE` trigger on `audit_logs` that raises, plus no UPDATE/DELETE RLS policy.
7. RLS: replace "Admins and managers can read audit logs" with a scoped policy:
   - admin, or manager whose scope covers `department_id`;
   - task rows also require `can_access_task(task_id)`.
8. Backfill: set `task_id` / `department_id` on existing rows where `entity_name='task'`. This is metadata only and needs no data rewrite.
9. Retention: set `retain_until` on new rows. **No deletion job in P2-03**: the purge job belongs to P3-01 scheduled jobs and is only documented here.

Rollback strategy: forward-only as the project requires. A follow-up `0010` can drop new columns/functions; triggers are recreated with `CREATE OR REPLACE`, so the previous behaviour can be restored from 0001/0006/0007/0008 definitions.

## 5. Files expected to change

**Database**
- new `Infrastructure/Persistence/Migrations/0009_central_audit.sql`
- `Infrastructure/Persistence/Migrations/README.md` (migration list)

**Backend, Application layer**
- new `Application/Audit/AuditDtos.cs` (AuditLogDto, TimelineEntryDto, AuditLogQuery)
- new `Application/Audit/IAuditQueries.cs`
- new `Application/Audit/AuditActions.cs` (constant action names)
- `Application/Common/PermissionCodes.cs` (+ `AuditView = "audit.view"`)
- `Application/Common/AuthorizationPolicyNames.cs` (+ audit reader policy)

**Backend, Infrastructure layer**
- new `Infrastructure/Audit/AuditContext.cs` (sets actor + correlation id in the transaction)
- new `Infrastructure/Audit/PostgresAuditQueries.cs`
- `Infrastructure/Users/PostgresUserAdministrationCommands.cs` (call `write_audit` for 5 mutations)
- `Infrastructure/InterDepartmentRequests/PostgresInterDepartmentRequestCommands.cs` (6 mutations)
- `Infrastructure/Tasks/PostgresTaskCommands.cs` (extension request/review audit; use AuditContext; archive uses `write_audit`)
- `Infrastructure/Departments/PostgresDepartmentAdministrationCommands.cs` (switch its own insert to `write_audit`, same events)
- `Infrastructure/Tasks/PostgresTaskQueries.cs` (paged timeline, shared scope path)
- `Infrastructure/DependencyInjection.cs`

**Backend, API layer**
- new `Api/Controllers/AuditLogsController.cs`
- new `Api/Middleware/CorrelationIdMiddleware.cs`
- `Api/Controllers/TasksController.cs` (timeline endpoint, bounded activities)
- `Api/Program.cs` (middleware + policy registration)

**Frontend (Angular)**
- `core/models/task-activity.model.ts` (correlation, paging)
- new `core/services/audit.service.ts`
- `features/task/components/task-activity-timeline/*` (paging, grouped entries, Vietnamese labels for new actions)
- new `features/admin/audit-log/*` (PrimeNG table with filters; route `/admin/audit` guarded by the `audit.view` role guard)
- `app.routes.ts`

**Tests:** see section 6.

**Docs:** `docs/progress/P2-03.md` (evidence), and `docs/audit/05`, `09`, `10`, `11` updated **only after** the tests pass.

## 6. Test list

### 6.1 Domain / unit (xUnit)
- `audit_redact` allow-list for each entity: password/token/key/body never kept (SQL test through the Postgres fixture).
- Action name constants match the values used by triggers.

### 6.2 Integration on disposable PostgreSQL (`PostgresFixture`)

**Coverage:** each mutation produces exactly one row with the correct action, actor, entity, task_id/department_id and correlation id:
- task create / update of each audited field / status / due date / priority / archive / duplicate
- assign, co-assignee, watcher, transfer
- extension request + review
- user lock / unlock, role assign / remove, scope assign / remove
- inter-request create / acknowledge / assign owner / status / message / close
- department create / update / manager / deactivate (regression: same events as before)
- comment, mention, attachment (regression after re-pointing triggers)

**Correlation:** one "update task" call that changes 3 fields → 3 rows, same correlation id.

**No phantom events:**
- the command fails after the audit insert (forced constraint error) → zero audit rows;
- the user-admin command fails → zero audit rows.

**Append-only:** UPDATE and DELETE on `audit_logs` raise, including for the table owner role used by the app.

**Redaction:**
- task create row has no description text;
- comment rows have no body;
- attachment rows have no storage key.

**Pagination:** timeline page 1/2 ordering is stable; pageSize 0/101 → 400; `from > to` → 400; range over 92 days → 400.

**Migration:** 0009 applies on a DB already at 0008; backfill sets task_id; re-running the migration runner is a no-op.

### 6.3 Authorization (negative cases included)
- `GET api/audit-logs` as admin → 200 with all rows.
- `GET api/audit-logs` as manager (IT) → only IT department rows. A filter on an HR entity id returns 0 rows, with no count leak.
- `GET api/audit-logs` as employee, watcher, director without `audit.view` → 403 (decide on director, see section 8).
- Unauthenticated → 401; locked user → 401.
- Timeline IDOR:
  - employee of HR requests the timeline of an IT task → 404 (same as task detail);
  - a confidential task by an unrelated same-department user → 404;
  - an archived task → 404 for everyone (current rule).
- Internal-note rows are hidden from users who cannot read internal notes (regression of P2-01).
- RLS policy test (local Postgres with `request.jwt.claim.sub`): manager cannot SELECT other-department audit rows directly.

### 6.4 Frontend (Vitest)
- Timeline component: groups by correlation id, renders the new action labels, and has a "load more" paging button.
- Audit screen: filter form builds the right query, shows the empty state, shows the 403 state.

### 6.5 Browser E2E (Playwright, against a running API)
- Change task status + assignee → timeline shows one grouped entry with both changes.
- Admin opens `/admin/audit`, filters by actor, sees the lock/unlock event made in the same test.
- Manager opens `/admin/audit` and sees no other-department rows.
- Test data uses unique `PW-AUD-*` tasks and soft teardown (archive), like P2-02.

## 7. Order of work (two commits, per roadmap)

1. **Commit A: writer and transaction integration**
   - Migration 0009 and AuditContext.
   - Hook the commands (user admin, inter-request, assignments, extensions) and re-point the triggers.
   - Tests 6.1, 6.2, and the RLS part of 6.3.
2. **Commit B: read API and UI**
   - Timeline and audit-logs endpoints, then the Angular timeline and the admin audit screen.
   - Tests 6.3, 6.4, 6.5.
   - `docs/progress/P2-03.md` and traceability updates.

Commands (as in the P2-02 evidence):
- `dotnet build backend/EnterpriseTask/EnterpriseTask.slnx --no-restore`
- `pwsh scripts/Test-Integration.ps1 -NoRestore -Browser`
- in `enterprise-task-ms`: `npm.cmd test -- --watch=false`, `npm.cmd run build`

## 8. Decisions (owner, 2026-12-12)

1. **Who may read the system audit log:** admin sees all rows; manager sees only rows of departments in his scope; director has no access to `/admin/audit` (director still sees task timelines through normal task access). Tests in 6.3 follow this.
2. **Retention:** 365 days. `retain_until = created_at + interval '365 days'` on every new row and on the backfill. The purge job is P3-01, not P2-03.
3. **IP address / user agent: recorded.**
   - `CorrelationIdMiddleware` also reads the client IP (respecting the configured forwarded headers only) and the user agent (truncated to 300 chars).
   - `AuditContext` passes them with `set_config('app.client_ip' / 'app.user_agent', ..., true)` and `write_audit` stores them.
   - Rows written by DB-only paths (migration backfill) keep them `NULL`.
   - These two fields are returned **only** by `GET api/audit-logs` (admin/manager), never by the task timeline. This is personal data and is documented in `docs/progress/P2-03.md` together with the 365-day retention.
   - Extra tests: values are stored for an API call; the timeline DTO does not contain them.
4. **Browser E2E environment:** the current Supabase project "TranSystem", as for P2-01/P2-02.
   - Integration tests still run only on disposable local PostgreSQL.
   - **Applying 0009 to TranSystem needs a separate explicit approval from the owner**, after Commit A passes locally.
   - Before applying: run the read-only pre-check (current migration = 0008, pending = [0009]) and record before/after business-row hashes as in P2-02.
   - E2E data uses `PW-AUD-*` fixtures with soft teardown.

## 9. Risks

- Re-pointing existing triggers could change P2-01/P2-02 behaviour. This is mitigated by running their regression suites in Commit A.
- Tightening the `audit_logs` RLS may break any direct Supabase read path in the frontend. The current code reads through the API only; to verify with a search before merging.
- Extra trigger work on `tasks`/`task_assignments` adds write latency. Expected small; to measure with the existing list query plan tests.
- The P1-02 audit "contract introduced minimally" now lands here. User profile create/update is still not implemented (P1-02), so it is not audited yet.
