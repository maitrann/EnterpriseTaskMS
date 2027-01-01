> P2-01 update (2026-10-28): authorized paged plain-text comments, internal visibility, same-visibility replies and eligible deduped mentions with atomic DB events are implemented. See [verification and deployment limits](../progress/P2-01.md). Migration 0007 passed local empty/upgrade checks and is applied to the existing Supabase DB (last 0007, pending []); live backend read smoke passes.

> **Current status is in [docs/STATUS.md](../STATUS.md)** (updated 2026-12-27). Status notes below are historical; goals and acceptance criteria still apply.

# Prompt 11 - SRS Traceability Matrix and Gap Report

> P1-06 update (2026-10-21): DB-owned checklist integrity, parent rollup/suggestion, manual/auto mode and rollback/concurrency evidence now exist. See [P1-06 contracts and limits](../progress/P1-06.md). Older missing-aggregate findings are superseded.

> P1-05 update (2026-10-21): task/project/request main lists now use scoped server paging/filter/search/sort with URL restoration. See [current P1-05 contracts, tests and limits](../progress/P1-05.md). This supersedes older unbounded-list findings below.

> Current P1-04 evidence (2026-10-21): implemented typed/confirmed task lifecycle, revision, audited archive and defined duplicate contract. 103 backend tests + 1 browser E2E pass; 18 frontend tests pass. Initial bundle 392.15 kB (<500 kB); NuGet vulnerable-package scan clean. Local non-vector RLS/trigger coverage is focused, not full hosted Supabase verification. See [current progress and limits](../progress/P1-04.md). Older dated evidence below is historical.

> Historical baseline (2026-10-20): 91 backend tests (including 15 HTTP/PostgreSQL), 2 frontend tests and production build passed; advisory/bundle warnings remained. See [runtime evidence and test boundaries](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). Older stage-specific verification below is historical.

## Scope and Method

- Inputs: `docs/audit/01-repository-inventory.md` through `docs/audit/10-tests-security-nfr.md`; all ten reports are present.
- This report consolidates those audits. It does not upgrade a status merely because a table, interface, model, placeholder, or disabled menu exists.
- `Overall` is `IMPLEMENTED` only where the required backend, frontend, database/API path is usable end-to-end without a known blocking gap.
- Completion rate counts only `IMPLEMENTED`. The weighted progress indicator uses `IMPLEMENTED = 1`, `PARTIAL = 0.5`, and all other states `= 0`.
- The supplied checklist has 34 MVP and 7 Advanced requirements. `SEARCH-01` and `TEST-01` are added because Prompt 11 explicitly requires `SEARCH-xx` and `TEST-xx` traceability groups.
- Paths beginning with `EnterpriseTask.*` are relative to `backend/EnterpriseTask/`; frontend paths such as `core/`, `features/`, and `src/` are relative to `enterprise-task-ms/src/app/` unless the full path is shown. SQL names refer to `supabase_schema_v2_clean.sql`. No secrets or connection values are reproduced.

## Traceability Matrix

| ID | Module | Requirement | Priority | Backend status / evidence | Frontend status / evidence | Database status / evidence | API status | Test status | Documentation | Overall | Gap | Next action | Effort | Impact |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| AUTH-01 | Auth | Login and JWT/access token | MVP | IMPLEMENTED - `EnterpriseTask.Api/Controllers/AuthController.cs` (`Login`, `Me`); `EnterpriseTask.Infrastructure/Auth/JwtAuthService.cs` | PARTIAL - `core/services/auth.service.ts`, `auth.interceptor.ts`; restores local data rather than calling `/me` | IMPLEMENTED - `profiles`, `auth.users` reference | IMPLEMENTED - `POST /api/auth/login`, `GET /api/auth/me` | MISSING - no backend auth/API tests | PARTIAL - setup documented, acceptance test absent | IMPLEMENTED | Session restoration and automated verification remain, but login is usable end-to-end | Restore through `/me`; add login/expiry tests | M | High |
| AUTH-02 | Auth | Refresh and revoke token | MVP | PARTIAL - hashed rotating refresh sessions and family logout in `JwtAuthService` | PARTIAL - tokens in localStorage; interceptor refresh and logout API | IMPLEMENTED - `0002_auth_refresh_sessions.sql` | IMPLEMENTED - POST refresh/logout | PARTIAL - HTTP/DB rotation/replay/concurrency/logout/expiry/rollback pass; external login untested | IMPLEMENTED - setup and implementation evidence | PARTIAL | Focused session lifecycle passes; production RLS, external login and FE concurrent refresh remain unverified | Extend production/auth-provider coverage and frontend concurrent refresh tests | L | High |
| USER-01 | User | User CRUD and account lock | MVP | PARTIAL - user list/detail, lock/unlock and role/scope commands | PARTIAL - `/admin/users`, PrimeNG paged list and grants | IMPLEMENTED - profiles and grant/scope tables | PARTIAL - admin endpoints exist; profile create/update absent | PARTIAL - lock/last-admin domain policies; no DB/HTTP suite | IMPLEMENTED - P1-02 evidence | PARTIAL | Profile create/update, user/RBAC audit and integration tests remain | Complete missing profile/audit paths and DB/HTTP tests | L | High |
| DEPT-01 | Department | Hierarchy and manager management | MVP | PARTIAL - list/tree/create/update/manager/deactivate with transaction-bound audit | IMPLEMENTED - `/admin/departments` management UI | IMPLEMENTED - hierarchy/manager and audit schema | IMPLEMENTED - admin read/write endpoints | PARTIAL - domain/controller plus HTTP/DB audit lifecycle, cycle denial and audit-failure rollback pass | IMPLEMENTED - P1-03A-E evidence | PARTIAL | Direct audit assertions pass; deactivate-in-use, production RLS and concurrency suite incomplete | Extend department invariants/concurrency and production RLS integration coverage | L | Medium |
| RBAC-01 | RBAC | Role and permission management | MVP | PARTIAL - catalog reads, user role/scope grant/removal; no catalog CRUD or role-permission editing | PARTIAL - admin user grants UI and role service | IMPLEMENTED - role/permission/grant tables | PARTIAL - catalog GET and user grant endpoints | PARTIAL - role/lock domain tests only | IMPLEMENTED - P1-02 evidence | PARTIAL | Role/permission CRUD, role-permission editing and admin audit incomplete | Complete missing management and integration/audit coverage | XL | High |
| RBAC-02 | RBAC | Self/related/department/all scope | MVP | IMPLEMENTED - named policies plus resource SQL and UserScope | PARTIAL - admin scope controls and guards; server remains authoritative | IMPLEMENTED - scope/helper tables | PARTIAL - management and scoped APIs exist; broad HTTP verification absent | PARTIAL - real JWT/policy and SQL confidential list/comment denial/assignment access tests pass; broad matrix pending | IMPLEMENTED - P1-01/P1-02 evidence | PARTIAL | Focused resource authorization passes; full scoped-manager/user scope mutation and RLS matrix remains | Expand scope mutation, cross-department and production RLS tests | L | Critical |
| TASK-01 | Task | CRUD and generated code | MVP | IMPLEMENTED - scoped detail, validated update/revision, UUID code and audited archive | IMPLEMENTED - typed confirmed mutations, error/draft retention and reload | IMPLEMENTED - unique code, archive/revision migration | IMPLEMENTED - detail/create/update/archive, explicit no-delete policy | IMPLEMENTED - HTTP/DB, concurrency, rollback and real browser lifecycle | IMPLEMENTED - copy/archive contracts and limits documented | IMPLEMENTED | Hosted Supabase/full policy matrix unverified; see P1-04 progress | Continue P1-05 server list contracts | L | High |
| TASK-02 | Task | Assignment/co-assignee/watcher | MVP | IMPLEMENTED - `CreateTaskHandler`; `PostgresTaskCommands` writes all assignment types | IMPLEMENTED - create/edit controls and task actions expose assignment fields | IMPLEMENTED - `task_assignments`, `task_assignment_type` | IMPLEMENTED - create/update/assignee routes | PARTIAL - retain unchanged assignment without assign grant, reject changed people without grant, persisted assignment edits | PARTIAL | IMPLEMENTED | Usable end-to-end; lacks assignment-specific audit and regression tests | Add assignment audit and authorization tests | M | High |
| TASK-03 | Task | Status workflow | MVP | PARTIAL - canonical IDs, transition policy, conflict/close/reopen permission and timestamps | PARTIAL - confirmed status API and real CDK drag/reload E2E | PARTIAL - local production trigger fixture, deployed lookup equivalence unverified | PARTIAL - HTTP status/timestamp/reopen flow tested | PARTIAL - domain matrix plus focused HTTP/browser; exhaustive actor/transition matrix pending | IMPLEMENTED - current and historical evidence recorded | PARTIAL | Broader transition/actor and deployed lookup equivalence remain | Extend focused tests with remaining status invariants | M | Critical |
| TASK-04 | Task | Filter/search/sort task list | MVP | IMPLEMENTED - bounded scoped query/count with literal keyword search and deterministic sorting | IMPLEMENTED - server filters, page controls, URL restoration, loading/error/retry | IMPLEMENTED - existing active/scope indexes; representative SQL plans recorded | IMPLEMENTED - page/pageSize/filter/search/sort envelope | IMPLEMENTED - HTTP scope/count/stability/validation plus FE and browser paging | IMPLEMENTED - P1-05 contract and limits | IMPLEMENTED | Deep OFFSET and production load remain performance limits | Continue P1-06 integrity; measure larger datasets before indexes | L | High |
| TASK-05 | Task | Confidential task access | MVP | IMPLEMENTED - query, access reader and policy queries enforce related/admin rules | IMPLEMENTED - inaccessible rows are not surfaced; edit UI is additionally gated | IMPLEMENTED - `tasks.is_confidential`, `can_access_task` | IMPLEMENTED - checks apply to implemented task operations | PARTIAL - real JWT/policy and SQL confidential list/comment denial/assignment access tests pass; broad matrix pending | IMPLEMENTED - audits 02/03/10 document the rule | IMPLEMENTED | Focused confidential list/comment denial and assignment access pass; other mutations/RLS unverified | Extend confidential access matrix to update/duplicate/subtask endpoints and production RLS | M | Critical |
| TASK-06 | Task | Copy/similar task | MVP | IMPLEMENTED - independent copy, reset status/progress/checklist; optional reset people | IMPLEMENTED - confirmed copy/similar, new UUID detail | IMPLEMENTED - source/target records and unique code | IMPLEMENTED - typed duplicate; files excluded, unsupported clone returns 409 | IMPLEMENTED - reset/exclusion/concurrent codes and browser reload | IMPLEMENTED - explicit copy contract | IMPLEMENTED | Storage file cloning excluded by contract; no history/comment/extension copy | Secure attachments in P2-02 | M | Medium |
| SUBTASK-01 | Subtask | CRUD and due-date rule | MVP | IMPLEMENTED - transactional scoped CRUD, assignment validation, clearing, frozen-parent and due/override checks | IMPLEMENTED - confirmed commands/error retention, locked closed checklist and canonical refresh | IMPLEMENTED - 0006 normalization/integrity/locking triggers | IMPLEMENTED - existing CRUD plus explicit clear flags | IMPLEMENTED - HTTP/DB permission/date/IDOR/rollback, FE refresh and browser checklist | IMPLEMENTED - P1-06 rules/migration documented | IMPLEMENTED | Broad hosted auth/authorization matrix remains a separate security acceptance scope | Continue collaboration P2-01 | M | High |
| SUBTASK-02 | Subtask | Parent progress calculation | MVP | IMPLEMENTED - DB-authoritative average/suggestion, mode API with revision | IMPLEMENTED - server progress, auto/manual mode, explicit review suggestion | IMPLEMENTED - one parent update per statement and backfill in 0006 | IMPLEMENTED - refreshed task snapshot after commands; mode endpoint | IMPLEMENTED - empty/50/100, concurrent API/direct SQL/bulk, rollback and browser reload | IMPLEMENTED - ownership/rounding/mode/limits documented | IMPLEMENTED | Global write lock throughput and recursive task-tree rollup are outside this increment | Measure production load before changing locking | M | High |
| COLLAB-01 | Collaboration | Comment and mention | MVP | IMPLEMENTED - parameterized scoped comments, canonical replies and eligible mentions | IMPLEMENTED - paged comment list/composer, mention picker and replies | IMPLEMENTED - migration 0007, one trigger-owned event writer and transactional mention notifications | IMPLEMENTED - paged GET, canonical POST and eligible candidate GET | IMPLEMENTED - HTTP/DB visibility/IDOR/dedupe/no-access-grant/rollback and browser XSS/reload | IMPLEMENTED - [P2-01 evidence](../progress/P2-01.md) | IMPLEMENTED | Hosted RLS matrix and P2-04 delivery remain separate; no edit/delete | 0007 deployed and live read smoke passes; continue P2-02/P2-03 | L | High |
| COLLAB-02 | Collaboration | Internal/public note | MVP | IMPLEMENTED - task access plus role/scope/primary relationship, enforced on read/write | IMPLEMENTED - internal toggle/badge and server capabilities; plain-text interpolation | IMPLEMENTED - API/RLS parity, immutable comment privileges and internal activity/notification concealment | IMPLEMENTED - visibility before count/paging, same-visibility replies | IMPLEMENTED - positive/negative role/relationship/scope, legacy-read and authenticated SQL checks | IMPLEMENTED - [P2-01 contracts and limits](../progress/P2-01.md) | IMPLEMENTED | Full hosted acceptance remains; public means task-visible, not anonymous | Keep visibility predicates in future AI/notification consumers | M | Medium |
| FILE-01 | File | Secure attachment upload/download | MVP | IMPLEMENTED - task-scoped private storage, authorized APIs and durable compensation | IMPLEMENTED - progress, reload, download/delete and Vietnamese errors | IMPLEMENTED - additive 0008, file permissions, safe-column RLS and reserved-bucket policy | IMPLEMENTED - scoped upload/list/download/delete | IMPLEMENTED - HTTP/DB failure/RLS tests, 6 FE tests and 4 hosted E2E cases | IMPLEMENTED - [contracts/evidence](../progress/P2-02.md) | IMPLEMENTED | Task attachments only; antivirus/inter-request UI excluded; provider outage cleanup is durable/eventual | Expand formats/scanning and request attachments only in separate work | XL | Critical |
| NOTIF-01 | Notification | Persistent realtime notification | MVP | PARTIAL - 0007 persists eligible mention notifications; no notification service/SignalR | MISSING - service empty; badge hard-coded to `3` | IMPLEMENTED - notification tables/preferences exist | MISSING | MISSING | PARTIAL | MISSING | Mention producer only; general delivery channel, subscription and live UI remain absent | Implement transactional notification creation and authenticated SignalR delivery | XL | High |
| NOTIF-02 | Notification | Read/unread and email fallback | MVP | MISSING - no read/email service | MISSING - no list/read actions | IMPLEMENTED - notification/read-preference schema exists | MISSING | MISSING | PARTIAL | MISSING | Badge is cosmetic; no persistence API or fallback channel | Add list/page/read APIs, UI, email provider and failure policy | L | High |
| JOB-01 | Job | Due-soon reminder | MVP | IMPLEMENTED - `DeadlineReminderWorker` hosted service | IMPLEMENTED - tagged in the notification bell | IMPLEMENTED - migration 0011, permanent dedupe key | NOT_APPLICABLE | IMPLEMENTED - `DeadlineReminderTests` | IMPLEMENTED - P3-01 progress note | IMPLEMENTED | No email or per-user settings | Email fallback when a provider is chosen | L | High |
| JOB-02 | Job | Automatic overdue flag | MVP | MISSING - no system job/command | PARTIAL - UI can display statuses but cannot create system processing | PARTIAL - overdue status and `overdue_at` exist | MISSING | MISSING | PARTIAL | MISSING | Tasks never become overdue automatically | Implement batched UTC worker with locking/idempotency | L | High |
| DASH-01 | Dashboard | Personal dashboard | MVP | PARTIAL - scoped `GET /api/dashboard/summary` (2026-12-26) | PARTIAL - server KPIs with loading/error/empty states | PARTIAL - source tables/indexes exist | PARTIAL - summary endpoint, no date range | MISSING | PARTIAL - API integration and component tests | PARTIAL | No date range, trends or separate personal view for elevated roles; see [P3-02](../progress/P3-02.md) | Add date range/trends and measured query plans | M | Medium |
| DASH-02 | Dashboard | Manager dashboard | MVP | PARTIAL - department cards are scoped but not a full manager dashboard | PARTIAL - department and dashboard cards exist | PARTIAL - department/task data supports aggregation | PARTIAL | MISSING | PARTIAL | PARTIAL | Missing server metrics, trends and explicit dashboard permission | Add scoped manager aggregates and permission checks | L | High |
| DASH-03 | Dashboard | Admin/director dashboard | MVP | MISSING - no admin aggregate endpoint | MISSING - no dedicated admin/director screen | PARTIAL - source data exists | MISSING | MISSING | PARTIAL | MISSING | No system-wide operational dashboard | Define KPIs and build aggregate API/UI with limits | L | Medium |
| REPORT-01 | Report | Filtered reports | MVP | MISSING - no report queries/controller | MISSING - disabled menu and empty `report.service.ts` | PARTIAL - data/index foundation exists | MISSING | MISSING | PARTIAL | MISSING | Reporting is only a menu placeholder | Add scoped report query contract and screen | L | High |
| REPORT-02 | Report | Excel/PDF export | MVP | MISSING - no exporter/controller | MISSING | PARTIAL - data exists, no export persistence needed | MISSING | MISSING | PARTIAL | MISSING | No format generation, scope/filter enforcement or size limits | Add streaming scoped export plus authorization tests | L | High |
| AUDIT-01 | Audit | Important action audit trail | MVP | IMPLEMENTED - normalising audit trigger, transaction-bound actor/correlation/IP/UA, triggers for assignments/extensions/user RBAC/inter-requests, append-only guard | IMPLEMENTED - task "Lịch sử thay đổi" timeline and /admin/audit screen | IMPLEMENTED - migration 0009 scope/retention columns, redaction, scoped RLS | IMPLEMENTED - GET /api/tasks/{id}/timeline, GET /api/audit-logs | IMPLEMENTED - 11 HTTP/DB tests + 8 Vitest + hosted E2E 4/4 (2026-12-13) | IMPLEMENTED - P2-03 progress note | IMPLEMENTED (settings audit pending) | Settings-table audit (no settings API yet) and purge job remain | Purge in P3-01; audit settings when their API exists | L | High |
| REQUEST-01 | Request | Inter-department request | Advanced | IMPLEMENTED - controller, queries, commands and owner handler cover list/create/status/assign/message/close | PARTIAL - REST workflow with rollback/error state; mock-shaped identity/options remain | IMPLEMENTED - request/message/status tables and policies | IMPLEMENTED - primary workflow endpoints exist | MISSING | IMPLEMENTED - audits 04/07/09 map workflow | PARTIAL | Strong demo path, but FE identity/DTO drift and no automated verification prevent a clean end-to-end verdict | Align FE DTOs to authenticated actor and add workflow integration/E2E tests | M | High |
| REQUEST-02 | Request | SLA tracking | Advanced | PARTIAL - fields/options exist; no scheduler/escalation service | PARTIAL - request UI displays workflow data, not verified SLA escalation | IMPLEMENTED - SLA/status fields and settings exist | PARTIAL - fields flow in request API, management/escalation absent | MISSING | PARTIAL | PARTIAL | SLA is stored, not actively monitored or escalated | Add SLA policy, UTC worker, notifications and breach tests | L | High |
| AI-01 | AI | Smart Task Creator | MVP | MISSING - no provider/service/controller | MISSING - no natural-language entry or editable AI draft | PARTIAL - request log/settings tables only | MISSING | MISSING | IMPLEMENTED - absence documented in audit 06 | MISSING | No runtime AI flow | Add provider abstraction, access/redaction policy, draft-only endpoint and UI confirmation | XL | Medium |
| AI-02 | AI | Task summarization | MVP | MISSING | MISSING | PARTIAL - `ai_task_insights.summary` and RLS exist | MISSING | MISSING | IMPLEMENTED | MISSING | Schema is unused; no access check before prompt construction | Add permission-aware summary endpoint, cache/log policy and UI | L | High |
| AI-03 | AI | Priority and risk suggestion | MVP | MISSING | MISSING | PARTIAL - insight fields exist | MISSING | MISSING | IMPLEMENTED | MISSING | No AI inference. Since 2027-01-01 covered by fixed rules with human confirmation, see [P3-10](../progress/P3-10.md) | Add explainable suggestion endpoint and editable UI | L | Medium |
| AI-04 | AI | Smart assignment | Advanced | MISSING | MISSING | PARTIAL - feature setting seed only | MISSING | MISSING | IMPLEMENTED | MISSING | No AI. Since 2027-01-01 covered by scoped rule-based ranking with explicit confirmation, see [P3-10](../progress/P3-10.md) | Add candidate retrieval, scoped ranking and explicit confirmation | XL | Medium |
| AI-05 | AI/Search | Semantic search/RAG | Advanced | MISSING - no embedding/index/query pipeline | MISSING - only plain client-side search | PARTIAL - pgvector and `embedding_index`; HNSW index commented | MISSING | MISSING | IMPLEMENTED | PARTIAL | Vector schema exists but is never populated or queried | Build authorized chunk/index lifecycle and semantic query API | XL | High |
| AI-06 | AI | Internal chatbot | Advanced | MISSING | MISSING | PARTIAL - generic AI logs exist, but no conversation model | MISSING | MISSING | IMPLEMENTED | MISSING | No retrieval, conversation, citation or access-control flow | Defer until authorized search is production-ready | XL | High |
| AI-07 | AI | Auto classification | Advanced | MISSING | MISSING | PARTIAL - request classification columns exist | MISSING | MISSING | IMPLEMENTED | PARTIAL | Columns suggest support, but no classifier writes them | Add provider workflow with confidence and human override | L | Medium |
| AI-08 | AI | Meeting/email to task | Advanced | MISSING | MISSING | PARTIAL - generic task source fields exist, but no ingestion model | MISSING | MISSING | IMPLEMENTED | MISSING | No email/calendar ingestion or consent model | Define source connector and draft-confirmation workflow | XL | Medium |
| SEARCH-01 | Search | Authorized keyword search | MVP | PARTIAL - literal scoped substring search on tasks/projects/requests | PARTIAL - list search implemented with URL state; header/global search unwired | PARTIAL - existing indexes; substring scans at scale remain | PARTIAL - bounded list-specific search, no global endpoint | PARTIAL - Unicode/wildcard/scope/list browser coverage | IMPLEMENTED - P1-05 boundaries | PARTIAL | Global/header search and scale validation remain | Implement header/global contract separately | L | High |
| NFR-01 | NFR | Server pagination and indexes | MVP | PARTIAL - users/tasks/projects/requests server-paged; departments unbounded | PARTIAL - main list server controls and URL query; department pagination local | PARTIAL - production non-vector indexes and representative EXPLAIN evidence | PARTIAL - bounded main lists, remaining option/department contracts | PARTIAL - stable paging/scope/count/EXPLAIN and browser checks | IMPLEMENTED - current limits recorded | PARTIAL | Department/options, deep OFFSET and production load remain | Extend remaining list contracts and profile realistic production data | L | High |
| NFR-02 | Security | Authorization at API | MVP | PARTIAL - named policies, permission SQL, active/role session checks | PARTIAL - auth/admin guards and exact-role helpers; UI is not security boundary | IMPLEMENTED - RLS/helpers plus backend SQL | PARTIAL - runtime policies exist; broad verification incomplete | PARTIAL - real JWT/policy and SQL confidential list/comment denial/assignment access tests pass; broad matrix pending | IMPLEMENTED - updated security audit | PARTIAL | Focused HTTP/DB auth passes; broad management/RLS and limiter identity tests pending | Add DB/HTTP authorization and limiter regression tests | L | Critical |
| NFR-03 | Resilience | Retry/logging/graceful AI failure | MVP | MISSING - default logs only; no retry/circuit breaker/provider fallback | PARTIAL - services often swallow errors, which is not graceful recovery | NOT_APPLICABLE for retry state; AI logs table is unused | MISSING | MISSING | PARTIAL | MISSING | Failures can become silent and AI/email resilience is absent | Add structured errors/logging, retry policy and explicit UI states | L | High |
| NFR-04 | AI Safety | AI suggestions require confirmation | MVP | MISSING - no AI flow or confirmation contract | MISSING | PARTIAL - settings/log schema cannot enforce confirmation | MISSING | MISSING | PARTIAL | MISSING | Cannot verify safety behavior because suggestions do not exist | Make all AI writes draft-only and test explicit user confirmation | M | High |
| TEST-01 | Test | Automated acceptance/security coverage | MVP | PARTIAL - domain/controller and HTTP/DB suites | PARTIAL - 27 frontend tests | NOT_APPLICABLE | PARTIAL - real JWT/TestServer/PostgreSQL and main-list browser checks | PARTIAL - 115 backend + 1 browser pass, no skips; focused local RLS/triggers and EXPLAIN | IMPLEMENTED - current and historical boundaries | PARTIAL | Broader hosted auth/RLS and CI remain | Extend acceptance with future runtime features | XL | Critical |

## Completion Analysis

Counts are recalculated from all 43 current matrix rows (36 MVP, 7 Advanced). Weighted progress (IMPLEMENTED=1, PARTIAL=0.5) is directional, not acceptance evidence. Partial items are not promoted solely for files or passing unit tests.

| Module | Implemented / total | Completion | Weighted progress |
| --- | ---: | ---: | ---: |
| Authentication | 1 / 2 | 50.0% | 75.0% |
| User/Department/RBAC | 0 / 4 | 0.0% | 50.0% |
| Task | 5 / 6 | 83.3% | 91.7% |
| Subtask | 2 / 2 | 100.0% | 100.0% |
| Collaboration/File | 3 / 3 | 100.0% | 100.0% |
| Notification/Jobs | 0 / 4 | 0.0% | 0.0% |
| Dashboard/Report/Audit | 0 / 6 | 0.0% | 25.0% |
| AI MVP | 0 / 3 | 0.0% | 0.0% |
| Search/NFR/Test | 0 / 6 | 0.0% | 33.3% |
| **All MVP** | 11 / 36 | 30.6% | 48.6% |
| **All Advanced** | 0 / 7 | 0.0% | 28.6% |

## Current Priority Gaps

1. P2-02 safe storage and P2-03 central audit. P1-04/P1-05/P1-06 and P2-01 core increments are implemented; 0007 is deployed with the new comment UI/API.
2. Extend focused local non-vector RLS/trigger tests to full hosted migration/auth context and broader role/scope coverage. P1-04 and old advisory/bundle warnings are resolved.
3. Remaining department/option paging, deep OFFSET and representative production-load verification; task/project/request main lists are now server-paged.
4. User profile CRUD, role/permission editing and user/RBAC audit.
5. Expand department integration coverage to deactivate-in-use, cross-company manager/parent rules and concurrency; audit persistence and cycle denial now have direct DB assertions.
6. Extend central timeline coverage beyond comment/subtask events; task comments/mentions/internal visibility and subtask parent progress are implemented.
7. Secure attachment storage/upload/download.
8. Persistent notifications/realtime/email and due/overdue/SLA workers.
9. Server dashboard/report/export paths.
10. AI runtime and authorized retrieval, after core authorization/audit gates.

Source status alignment, refresh endpoints, named policies, transactions, SQL migrations and the unit-test baseline are implemented foundations, not missing code. Focused HTTP/DB evidence now exists; broader migration/RLS/trigger/authorization scenarios remain open gaps.

## Features That Look Implemented but Are Not End-to-End

- Attachments: `attachments` table, RLS, duplicate SQL and filename fields exist, but there is no storage provider, upload/download API, file picker or authorization test.
- Notifications: eligible mention inserts now produce persistent rows transactionally (P2-01), but the bell remains static; general notification API, SignalR, read actions and email are P2-04.
- AI and semantic search: settings/log/insight/vector tables exist, but no provider, indexing job, controller, service or UI consumes them.
- Reports: a disabled sidebar item and empty service exist, but no report query or exporter exists.
- User/RBAC management: list/lock/role/scope APIs and admin UI exist; profile CRUD, role/permission editing and change audit remain incomplete.
- Dashboard: KPI cards render, but values are calculated from an unbounded client task snapshot rather than a server aggregate contract.
- Task core lifecycle is confirmed and browser-tested. Read paths still retain fixtures on network failure; paging and parent aggregation remain incomplete.
- Subtask progress is now DB-derived under the auto-sync flag; recursive task-tree rollup is not implemented.
- SLA: fields/settings exist and are displayed, but no clock, breach worker, escalation or notification is active.

## Unused or Misleading Code Paths

- `enterprise-task-ms/src/app/core/guards/role.guard.ts`, `report.service.ts` and `notification.service.ts` remain empty/unwired. User/role services are implemented and used by admin screens.
- NgRx packages/reducer remain in the repository, but unused initialization was removed; runtime state uses signals/services.
- `PasswordHasher.cs` is not used by the normal Supabase authentication path.
- `DatabaseSeeder` is an intentional no-op; create Supabase Auth users/profiles and bootstrap roles manually after forward migrations.
- `TaskWorkflowPolicy` reopen is now enabled only with task.reopen permission; general closed-content edit remains forbidden.
- AI settings, AI logs/insights and `embedding_index` are not consumed by runtime services.
- The database HNSW vector index is commented out.
- `GET /api/auth/me` exists, but frontend session restoration reads localStorage rather than invoking it.
- The development seed endpoint creates no users or credentials by design.

## Frontend/Backend Mismatches

- P1-04 task mutations, including cross-column drag/drop, await API persistence; request workflows retain separate optimistic behavior.
- Task/project/request lists now filter/search/page on the server with URL state. Department admin list remains unbounded; users were already server-paged.
- TaskApiClient now uses typed request/response models; legacy numeric IDs remain in mock models and are rejected before persistent general edits.
- C#/FE workflow constants now match canonical SQL seed IDs; local timestamp behavior is tested; deployed lookup equivalence remains unverified.
- Inter-department request UI relies on mock-shaped user fields/role strings while backend authorization derives identity and scope from JWT claims/database queries.
- Header search and notification badge look interactive but have no corresponding application API flow.
- `/api/auth/me` is available but not used for startup validation or token-expiry recovery.

## Portfolio Demo Risks

- Read paths can retain fixture state if API is offline; task mutations reject fixture IDs and require API confirmation. Paging remains a scalability gap.
- Canonical status/timestamps/reopen are covered on local fixture rows; deployed lookup equivalence remains unverified.
- Any attachment, notification, report/export or AI interaction will expose a non-functional placeholder immediately.
- A larger dataset will expose unbounded queries and client-derived dashboard metrics.
- Backend, focused local RLS/trigger and task browser E2E tests pass; hosted migrations/auth, broader acceptance and CI remain uncovered.
- JWT and real database/auth configuration require setup; migrations are forward-only and the seeder intentionally leaves identity bootstrap manual.
- Direct PostgreSQL access and Supabase RLS/helper assumptions need live integration verification; build success alone does not validate runtime authorization context.

## CV Claim Guidance

### Reasonable to Claim Now

- Built a layered ASP.NET Core and Angular task-management application backed by PostgreSQL/Supabase.
- Implemented JWT bearer login, protected controllers, parameterized SQL access, task-related data scope and confidential-task checks.
- Implemented task creation, multi-role assignment, tags, comments/subtasks and an inter-department request REST workflow.
- Designed a broad PostgreSQL schema with RBAC, task workflow, audit, notification, SLA and AI/vector-ready structures.
- Built Angular task board/detail, department/project and inter-department request screens integrated with core REST endpoints.

Qualify these as project implementation experience, not production readiness; mention that automated coverage and deployment automation are still in progress.

### Do Not Claim Yet

- Production-ready RBAC/security, because focused refresh/replay/logout and authorization HTTP/DB tests now pass, but production RLS, broader authorization and limiter-identity tests remain incomplete.
- Complete task workflow, because reopen/overdue paths are inactive and DB/HTTP status verification is pending; source status IDs are aligned.
- Realtime collaboration/notifications, background scheduling, email fallback or secure file management.
- Reporting, Excel/PDF export, server-side search/pagination or production-scale dashboards.
- Any implemented AI, RAG, chatbot, smart assignment, classification, or meeting/email ingestion capability.
- Comprehensive testing, CI/CD, containerized deployment, observability or production readiness.

## Verification Baseline

The original documentation-only reconciliation reran no commands. The subsequent HTTP/DB baseline below supersedes it: 91 backend tests pass with all integration tests enabled, frontend 2 tests and production build pass (warnings remain). Prior P1-03E results were backend build passing with 0 warnings/errors, 76 backend tests (72 domain, 4 controller), frontend build passing with an initial bundle warning, 2 frontend tests passing and a manual department browser mutation check. No npm lint script or automated browser E2E harness exists; the new disposable PostgreSQL/TestServer harness is documented below. Chronological results below describe their implementation stage; older failures or zero-test runs are historical, not the current baseline.

## Post-Roadmap Implementation Evidence

### P1-04A - Typed Detail and Persistent Edit - 2026-10-21

Implemented scoped `GET /api/tasks/{id}` using the same SQL access predicates as list reads, with an ID filter before materializing tasks/children. Inaccessible/missing details both return 404. General PUT now validates required name/status, title length, progress/hours and date ordering; updates `is_confidential` with security level; permits unchanged people without task.assign but requires that permission for assignee/co-assignee/watcher changes.

Frontend TaskApiClient has concrete mutation request/response DTOs and date/null conversion. Board loads fresh detail to edit, waits for PUT confirmation and detail reload before closing, prevents duplicate saves and preserves draft/error state. A failed GET after confirmed PUT reports a refresh warning rather than falsely reporting a failed save. Edit form files/notes are read-only until supported APIs exist. UI messages use accented Vietnamese.

- `scripts/Test-Integration.ps1 -NoRestore`: **98 passed, 0 skipped** (72 domain, 4 controller, 22 HTTP/DB); 7 new task tests prove fresh-client persistence/null clearing, access, validation, invalid transition, assignment permissions, confidential visibility and late-tag-failure rollback.
- `npm.cmd test -- --watch=false`: **14 passed**; 12 new task client/service/board/modal tests.
- Backend build passed. Frontend production build and existing warnings are recorded in the [P1-04 progress report](../progress/P1-04.md).
- Historical P1-04A boundary: browser/lifecycle work was pending at that increment. Superseded by [P1-04 completion and verification limits](../progress/P1-04.md).

### HTTP/DB Baseline - 2026-10-20

The dependency blockers from the earlier progress recheck are resolved: `dotnet restore` and frontend `npm.cmd ci` completed. No package versions in the application manifests were changed to restore the baseline. The only application-source seam added is `public partial class Program` for `WebApplicationFactory`.

- Full backend run with disposable PostgreSQL: **91 passed, 0 failed, 0 skipped** (72 domain, 4 direct controller, 15 HTTP/DB integration tests).
- `npm.cmd test -- --watch=false`: **2 passed**.
- `npm.cmd run build`: **passed**, existing initial-bundle warning remains at **582.78 kB / 500 kB**.
- NuGet restore/build still emits NU1902/NU1903 advisories for existing OpenAPI/cryptography dependencies; passing tests do not resolve those advisories. Dependency security upgrades remain separate follow-up work.
- Frontend feature/layout/shared files were scanned as UTF-8 for replacement characters and common mojibake markers; none found. This change modifies no frontend UI labels or DB-provided display text.

`EnterpriseTask.Api.Tests/Integration` exercises the real entry point, JWT bearer/session middleware, named policies and raw PostgreSQL services. Coverage includes anonymous/non-admin denial, confidential task list/comment scope, assigned-user access, missing permission, inactive/stale-role JWT rejection, persisted department audit with actor/before-after JSON, hierarchy-cycle conflict, refresh hashing/rotation/replay/concurrency, family logout isolation and rejected invalid/expired/inactive sessions. Fault-injection triggers prove department create/update rollback on audit failure and refresh revocation rollback on replacement failure.

Run the complete backend baseline with `./scripts/Test-Integration.ps1`; see [test setup and boundaries](../../backend/EnterpriseTask/EnterpriseTask.Api.Tests/README.md). PostgreSQL is a temporary local cluster, one fresh database per test. No live Supabase/application connection string is used. An ordinary unit-test command without `ETMS_TEST_PG_BIN` explicitly skips the 15 integration tests.

The fixture uses production type/table DDL and the unchanged refresh-session migration, but omits pgvector, Supabase RLS and application triggers. It does not prove external Supabase login, full migration lifecycle, task trigger behavior, complete role/scope management, E2E UI or production RLS. Failed audit/refresh writes are tested directly through production services against PostgreSQL; ordinary request paths use real HTTP middleware in TestServer. These remaining limits keep broad SRS statuses `PARTIAL`.

Current next work is P2-01 collaboration after P1-06 checklist integrity and parent progress. P1-04 and the old dependency/bundle warnings are resolved as documented in the current progress report.

### Progress Recheck - 2026-10-20

This check ran the existing test commands without changing application code or installing dependencies. It supersedes the historical passing baseline only for the current environment; the P1-03E results below remain historical evidence.

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore`: 72 domain tests passed, but the solution command exited 1 because `Microsoft.AspNetCore.OpenApi` version `10.0.8` could not be resolved for `EnterpriseTask.Api.Tests` (`NETSDK1064`). The four controller tests were not verified in this run.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms`: exited 1 during test bundle generation because `primeicons/primeicons.css` could not be resolved. Frontend assertions did not run. `primeicons` is declared in the dependency manifests; the required installed CSS file is absent in this workspace.
- These are dependency/build blockers, not evidence that previously passing assertions now fail. Restore/install dependencies and rerun the baseline before implementing the next feature. A fresh standalone production build was not run.

Recommended sequence: restore the executable baseline; add a small dedicated HTTP/DB integration fixture covering authorization and persisted department audit (then auth lifecycle/rollback); complete P1-04 general task edit persistence and typed contracts; continue P1-05 server list contracts and P1-06 subtask integrity. Keep missing code unchanged until implementation work is authorized.

### P0-01 - Reproducible Configuration and Schema Lifecycle

Evidence added after the initial traceability audit:

- Backend migration contract: `backend/EnterpriseTask/EnterpriseTask.Application/Common/IDatabaseHealthCheck.cs` - `IDatabaseMigrator`, `DatabaseMigrationStatus`, `DatabaseMigrationResult`.
- Backend migrator: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/PostgresDatabaseMigrator.cs` - embedded SQL migration discovery, `public.schema_migrations`, existing-schema baseline detection.
- Initial forward migration: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/Migrations/0001_initial_schema.sql` - generated from `supabase_schema_v2_clean.sql` with destructive `DROP` block removed.
- Migration docs: `docs/database/README.md` and `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/Migrations/README.md`.
- Sanitized config template: `backend/EnterpriseTask/EnterpriseTask.Api/appsettings.Local.example.json`.
- Dev-only API: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/DevelopmentController.cs` - `POST /api/dev/migrate`; `POST /api/dev/seed` remains no-op and creates no credentials.
- Health API: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/DatabaseHealthController.cs` and `PostgresDatabaseHealthCheck.cs` - returns `Misconfigured`, `Unhealthy`, or `Healthy` without exposing secrets.

Verification:

- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx` - passed.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-build` - exited 0; no backend test projects are present yet.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - still failed at the pre-existing stale `src/app/app.spec.ts` title assertion.
- Static migration safety check for `DROP TABLE|DROP TYPE|DROP FUNCTION|DROP VIEW|DROP TRIGGER` in `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/Migrations/*.sql` - no matches.
- Runtime missing-DB health check with JWT config set and no connection string - `GET /api/health/database` returned HTTP 503 with `status = Misconfigured`.

Traceability note: this improves the migration/config blocker recorded in Prompt 09/12, but does not change any SRS row to `IMPLEMENTED` until migration smoke tests run against both an empty database and an existing EnterpriseTask schema.

### P0-02 - Automated Test Baseline

Evidence added after P0-01:

- Backend test project: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/EnterpriseTask.Domain.Tests.csproj` added to `backend/EnterpriseTask/EnterpriseTask.slnx`.
- Domain progress tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Tasks/TaskProgressPolicyTests.cs` verifies `TaskProgressPolicy.Normalize()` clamps below `0`, preserves `0/50/100`, and clamps above `100`.
- Domain workflow tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Tasks/TaskWorkflowPolicyTests.cs` verifies current allowed/disallowed `TaskWorkflowPolicy.CanTransition()` behavior and explicit closed-task reopen branch.
- Frontend bootstrap test: `enterprise-task-ms/src/app/app.spec.ts` now asserts the actual app shell renders `router-outlet` instead of the stale starter `h1`.
- Stable test commands documented in `README.md`.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx` - restored and discovered `EnterpriseTask.Domain.Tests`; passed 26 tests.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed again: 26 passed, 0 failed.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed twice: 2 passed, 0 failed.

Traceability note: `TEST-01` improves from no executable backend tests and a failing frontend starter spec to a green baseline. It is still not fully `IMPLEMENTED` because API authorization/IDOR and database integration tests require a configured test database and are planned in later baseline expansion.

### P0-03 - Correct Task Status Semantics

Evidence added after P0-02:

- Backend canonical IDs: `backend/EnterpriseTask/EnterpriseTask.Domain/Tasks/TaskStatusIds.cs` now matches `public.task_statuses` seed order: `new=1`, `assigned=2`, `in_progress=3`, `pending_review=4`, `completed=5`, `closed=6`, `on_hold=7`, `cancelled=8`, `overdue=9`.
- Backend workflow policy: `backend/EnterpriseTask/EnterpriseTask.Domain/Tasks/TaskWorkflowPolicy.cs` no longer references non-seeded statuses such as accepted/rejected/waiting.
- Backend command behavior: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Tasks/PostgresTaskCommands.cs` validates status transitions through the canonical policy, checks `task.close`/`task.reopen` where applicable, returns `TaskCommandResult.Conflict` for invalid transitions, and sets `completed_at`/`closed_at` when status changes.
- API mapping: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/TasksController.cs` maps `TaskCommandResult.Conflict` to HTTP `409 Conflict`.
- Frontend constants: `enterprise-task-ms/src/app/core/constants/task-status.constants.ts` now uses the same canonical IDs and transitions as the backend.
- Frontend hardcoded overdue IDs were replaced with `TASK_STATUS_IDS.QUA_HAN` in task/project views.
- Tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Tasks/TaskWorkflowPolicyTests.cs` now locks the PostgreSQL seed order and current transition matrix.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 42 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Historical P0-03 note: semantic ID alignment was completed first. Current focused HTTP/DB timestamp/reopen/conflict and browser drag tests pass; TASK-03 stays PARTIAL for the broader actor/transition matrix and deployed lookup equivalence.

### P0-04 - Auth Hardening, Transactions and Error Contract

Evidence added after P0-03:

- Refresh-token persistence: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/Migrations/0002_auth_refresh_sessions.sql` adds `public.auth_refresh_sessions` with hashed token storage, family IDs, expiry, revocation and replacement tracking.
- Auth API contract: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/AuthController.cs` adds `POST /api/auth/refresh` and `POST /api/auth/logout`; login remains compatible and now also returns a refresh token.
- Auth service: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Auth/JwtAuthService.cs` issues random refresh tokens, stores SHA-256 hashes only, rotates refresh tokens on refresh, rejects revoked/expired/inactive sessions, and revokes a token family on logout.
- Rate limiting: `backend/EnterpriseTask/EnterpriseTask.Api/Program.cs` registers `AuthLogin` and `ApiMutation` rate-limit policies; auth and task/request mutation endpoints apply them with `[EnableRateLimiting]`.
- Transaction foundation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/PostgresCommandBase.cs` adds `ExecuteInTransactionAsync`; command/query helpers attach the current EF transaction to raw SQL commands.
- Transaction adoption: `PostgresTaskCommands.cs` wraps multi-step create/update/status-with-note/transfer/duplicate/extension-review flows; `PostgresInterDepartmentRequestCommands.cs` wraps message insert plus request latest-message update.
- Error contract: `TasksController.cs` and `InterDepartmentRequestsController.cs` now return RFC-style `ProblemDetails` for mutation conflicts and not-found results instead of empty `409`/`404` responses.
- Frontend auth adoption: `enterprise-task-ms/src/app/core/interceptors/auth.interceptor.ts` retries one failed API request after `401` by calling `/api/auth/refresh`; `auth.service.ts` stores refresh tokens and calls logout revocation.
- Frontend mutation handling: `task.service.ts` and `inter-department-request.service.ts` expose `mutationError` signals and roll back optimistic task/request state when covered API mutations fail.
- Configuration/docs: README files, `docs/database/README.md`, migration README and local appsettings examples document `Auth:RefreshTokenDays`, Supabase auth config and hashed refresh-session storage.

Verification:

- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed after backend transaction/rate-limit/refresh changes.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 42 tests.
- `npm.cmd run build` in `enterprise-task-ms` - passed after auth interceptor refresh changes.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.
- `git diff --check` - no whitespace errors; Windows CRLF warnings only.

Traceability note: `AUTH-02`, `NFR-02` and `NFR-03` move materially forward: refresh rotation/revocation, login/mutation throttling, explicit transaction boundaries for covered multi-step writes, ProblemDetails conflict/not-found responses, and FE rollback/error signaling are implemented. They should remain `PARTIAL` rather than `IMPLEMENTED` until DB-backed integration tests prove refresh-token replay/logout behavior and induced rollback cases against a configured test database.

### P1-01A - Named Authorization Policy Foundation

Evidence added after P0-04:

- Policy constants: `backend/EnterpriseTask/EnterpriseTask.Application/Common/AuthorizationPolicyNames.cs` defines `AuthenticatedUser`, `AdminOnly`, `ElevatedDataReader`, and `DepartmentDataReader`.
- Role/permission constants: `RoleCodes.cs` and `PermissionCodes.cs` centralize canonical role and permission code strings used by JWT claims and SQL-backed permission checks.
- Policy registration: `backend/EnterpriseTask/EnterpriseTask.Api/Program.cs` registers named ASP.NET Core authorization policies for authenticated users, admin-only routes, elevated data readers, and department data readers.
- Claim parsing foundation: `backend/EnterpriseTask/EnterpriseTask.Api/Auth/ClaimsPrincipalScopeReader.cs` centralizes user id, department id, and role-code parsing for `UserScope`.
- Scope semantics: `backend/EnterpriseTask/EnterpriseTask.Application/Common/UserScope.cs` now builds scopes from exact canonical role codes instead of substring matching.
- Controller foundation adoption: current protected controllers use `[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]` rather than unnamed `[Authorize]`.
- Permission usage: task command/handler code now references `PermissionCodes.*` instead of hard-coded permission strings.
- Tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Common/UserScopeTests.cs` verifies canonical elevated role detection and rejects role-name fragments such as `not-admin`.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 44 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.

Traceability note: this completes the low-risk policy foundation slice only. `P1-01` remains incomplete until the scope/IDOR regression suite and deeper controller/resource-policy adoption are implemented in follow-up slices.

### P1-01B - Task Scope Regression Tests

Evidence added after P1-01A:

- Domain task-scope contract: `backend/EnterpriseTask/EnterpriseTask.Domain/Tasks/TaskScopeContext.cs` captures the actor, elevated/data-scope flags, department grants, task relationships and confidentiality flag needed to evaluate task visibility.
- Domain task-scope policy: `backend/EnterpriseTask/EnterpriseTask.Domain/Tasks/TaskScopePolicy.cs` codifies the current backend SQL rule: admin/director can read all; creator/reporter/assignee can read related tasks including confidential tasks; managers can read non-confidential tasks in their own or granted departments; unrelated employees are denied.
- Regression tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Tasks/TaskScopePolicyTests.cs` covers elevated confidential access, creator/reporter/assignee confidential access, manager own-department access, scoped-manager granted-department access, manager denial for confidential department-only access and unrelated employee denial.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 53 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.

Traceability note: this gives `RBAC-02`, `TASK-05` and `NFR-02` executable regression coverage for the intended task-scope semantics without requiring a live database. `P1-01` remains `PARTIAL` until API/DB-backed IDOR tests prove that `PostgresTaskQueries`, `PostgresTaskAccessReader` and task mutation endpoints enforce the same policy against real rows.

### P1-01C - Controller Adoption

Evidence added after P1-01B:

- Permission abstraction: `backend/EnterpriseTask/EnterpriseTask.Application/Common/IPermissionChecker.cs` defines a controller-safe permission lookup contract.
- PostgreSQL permission checker: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Auth/PostgresPermissionChecker.cs` checks `user_roles`/`role_permissions`/`permissions` without exposing database concerns to API controllers.
- Authorization handler: `backend/EnterpriseTask/EnterpriseTask.Api/Auth/PermissionRequirement.cs` and `PermissionAuthorizationHandler.cs` allow ASP.NET Core authorization policies to enforce database-backed permission codes.
- Policy registration: `backend/EnterpriseTask/EnterpriseTask.Api/Program.cs` registers task-create, task-update, task-assign and comment-create policies.
- Controller adoption: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/TasksController.cs` now uses explicit permission policies on task mutation endpoints while retaining command-level resource/scope checks.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 53 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.

Traceability note: task controller mutations now fail earlier at the ASP.NET policy layer when the actor lacks the required permission, and command handlers still enforce resource-level access/IDOR checks. Inter-department request mutation policies are intentionally not adopted yet because `inter_request.create` and `inter_request.process` are not seeded in the current baseline migration; adopting them requires a later permission seed/backfill migration.

### P1-02A - User and Role Read/Admin Foundation

Evidence added after P1-01C:

- Common paging contract: `backend/EnterpriseTask/EnterpriseTask.Application/Common/PagedResult.cs` defines a reusable API page response shape.
- User query contract: `backend/EnterpriseTask/EnterpriseTask.Application/Users/IUserQueries.cs` and `UserDtos.cs` define paged user listing, user detail and filter DTOs.
- Role query contract: `backend/EnterpriseTask/EnterpriseTask.Application/Roles/IRoleQueries.cs` and `RoleDtos.cs` define role and permission read models.
- User read implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Users/PostgresUserQueries.cs` reads `profiles`, departments, managers, role codes/names and department scopes with search/filter/paging.
- Role read implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Roles/PostgresRoleQueries.cs` reads roles and attached permissions from `roles`, `permissions` and `role_permissions`.
- Admin APIs: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/UsersController.cs` adds admin-only `GET /api/users` and `GET /api/users/{id}`; `RolesController.cs` adds admin-only `GET /api/roles` and `GET /api/roles/permissions`.
- Frontend contracts: `enterprise-task-ms/src/app/core/services/user.service.ts`, `role.service.ts`, `user.model.ts` and `role.model.ts` now expose admin read services/models against the new APIs.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 53 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: `USER-01`, `RBAC-01` and `RBAC-02` move from missing user/role API contracts to a read-only admin foundation. They remain `PARTIAL`: create/update, lock/unlock, role grants, department-scope assignment, last-admin invariant, token invalidation and audit writes are intentionally deferred to later P1-02 slices.

### P1-02B - User Lock/Unlock and Active Session Enforcement

Evidence added after P1-02A:

- Lock invariant policy: `backend/EnterpriseTask/EnterpriseTask.Domain/Users/UserLockPolicy.cs` prevents self-lock and locking the last active administrator.
- Policy tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Users/UserLockPolicyTests.cs` covers self-lock denial, last-admin denial, non-last-admin lock and unlock allowance.
- User admin command contract: `backend/EnterpriseTask/EnterpriseTask.Application/Users/IUserAdministrationCommands.cs` defines active-state mutation results.
- User admin command implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Users/PostgresUserAdministrationCommands.cs` updates `profiles.is_active`, revokes active refresh sessions when locking a user and applies the lock invariants.
- Active session validator: `backend/EnterpriseTask/EnterpriseTask.Application/Auth/IUserSessionValidator.cs` and `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Auth/PostgresUserSessionValidator.cs` verify `profiles.is_active` during JWT validation.
- JWT enforcement: `backend/EnterpriseTask/EnterpriseTask.Api/Program.cs` now fails bearer-token validation when the authenticated profile is missing or inactive.
- Admin APIs: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/UsersController.cs` adds admin-only `POST /api/users/{id}/lock` and `POST /api/users/{id}/unlock`.
- Frontend service methods: `enterprise-task-ms/src/app/core/services/user.service.ts` exposes `lockUser()` and `unlockUser()` and updates local admin user state.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 57 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: locked users are now blocked at login, refresh and bearer-token validation; locking also revokes outstanding refresh sessions. `USER-01`, `RBAC-01` and `NFR-02` remain `PARTIAL` until DB/API integration tests prove lock/logout behavior against Supabase data and until role grants, department scopes and audit writes are implemented in later P1-02 slices.

### P1-02C - Role Grants

Evidence added after P1-02B:

- Role-grant invariant policy: `backend/EnterpriseTask/EnterpriseTask.Domain/Users/UserRoleGrantPolicy.cs` prevents removing the `admin` role from the last active administrator.
- Policy tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Users/UserRoleGrantPolicyTests.cs` verifies non-admin role removal, last-active-admin denial and admin-role removal when another active admin exists.
- User administration contract: `backend/EnterpriseTask/EnterpriseTask.Application/Users/IUserAdministrationCommands.cs` adds assign/remove role commands and a role assignment request DTO.
- PostgreSQL implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Users/PostgresUserAdministrationCommands.cs` inserts/deletes `user_roles`, validates user/role existence, preserves the last-admin invariant and revokes refresh sessions after role changes.
- JWT role invalidation: `IUserSessionValidator`, `PostgresUserSessionValidator`, `ClaimsPrincipalScopeReader` and `Program.cs` now compare role claims against current database roles during bearer-token validation, so role changes invalidate stale access tokens on the next request.
- Admin APIs: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/UsersController.cs` adds admin-only `POST /api/users/{id}/roles` and `DELETE /api/users/{id}/roles/{roleId}`.
- Frontend service methods: `enterprise-task-ms/src/app/core/services/user.service.ts` exposes `assignRole()` and `removeRole()` for the future admin UI.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 60 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: role grants are now implemented at API/service level with last-admin protection and stale-token invalidation. `RBAC-01`, `RBAC-02` and `NFR-02` remain `PARTIAL` until DB/API integration tests prove assign/remove behavior against Supabase data and until department-scope assignment, audit writes and admin UI are completed in later P1-02 slices.

### P1-02D - Department Scopes

Evidence added after P1-02C:

- User administration contract: `backend/EnterpriseTask/EnterpriseTask.Application/Users/IUserAdministrationCommands.cs` adds assign/remove department-scope commands and `UserDepartmentScopeAssignmentRequest`.
- PostgreSQL implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Users/PostgresUserAdministrationCommands.cs` inserts/deletes `user_department_scopes`, validates target user existence, validates active departments on assignment and revokes refresh sessions after scope changes.
- Admin APIs: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/UsersController.cs` adds admin-only `POST /api/users/{id}/department-scopes` and `DELETE /api/users/{id}/department-scopes/{departmentId}`.
- Frontend service methods: `enterprise-task-ms/src/app/core/services/user.service.ts` exposes `assignDepartmentScope()` and `removeDepartmentScope()` and updates local scoped department ids for future admin UI.

Verification:

- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 60 tests.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `npm.cmd run build` in `enterprise-task-ms` - passed.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: department-scope assignment is now implemented at API/service level and uses the existing `user_department_scopes` schema, so no migration is required. `RBAC-02` remains `PARTIAL` until DB/API integration tests prove scope mutations against Supabase data and until audit writes/admin UI are completed.

### P1-02E - Frontend Admin UI

Evidence added after P1-02D:

- Admin route guard: `enterprise-task-ms/src/app/core/guards/admin.guard.ts` restricts admin screens to users whose current auth role includes `admin`.
- Auth role helpers: `enterprise-task-ms/src/app/core/services/auth.service.ts` adds exact role-code parsing helpers used by the admin guard/sidebar.
- Admin route/sidebar: `enterprise-task-ms/src/app/app.routes.ts` adds lazy route `/admin/users`; `layout/sidebar/sidebar.component.*` adds an admin-only navigation group.
- Admin user screen: `enterprise-task-ms/src/app/features/admin/users/admin-users.component.*` adds a user administration UI for loading/filtering users, lock/unlock, assign/remove roles and assign/remove department scopes.
- PrimeNG admin table: `enterprise-task-ms/package.json`, `package-lock.json`, `src/app/app.config.ts`, `src/styles.scss` and `admin-users.component.*` add PrimeNG/Aura/PrimeIcons integration, render the admin user list with `p-table`, enable server-side lazy pagination with rows-per-page controls, and use `p-select`, `p-tag` and `p-button` for compact management actions.
- Self-management guard: `admin-users.component.*` disables lock/unlock, role changes and department-scope changes for the currently authenticated admin user to avoid invalidating the active token during normal UI use.
- Department options: `GET /api/departments/options` was added through `DepartmentsController`, `IDepartmentQueries`, `DepartmentOptionDto`, `PostgresDepartmentQueries`, `department-card.model.ts` and `DepartmentService` so the admin UI can select active departments by id/name.

Verification:

- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 60 tests.
- `npm.cmd run build` in `enterprise-task-ms` - passed; `admin-users-component` is emitted as a lazy chunk. The PrimeNG integration currently triggers a production initial bundle budget warning (`578.83 kB` vs `500 kB` warning budget), but it does not fail the build.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: P1-02 now has read/admin APIs, lock/unlock, role grants, department scopes and a frontend administration screen. `USER-01`, `RBAC-01`, `RBAC-02` and `NFR-02` remain `PARTIAL` until runtime DB/API tests are performed against Supabase, audit writes are introduced, and a future slice covers user profile create/update details if required.

### P1-03A - Department Read Contract and Tree Foundation

Evidence added after P1-02E:

- Department read DTOs: `backend/EnterpriseTask/EnterpriseTask.Application/Departments/DepartmentDtos.cs` adds `DepartmentListItemDto` and `DepartmentTreeNodeDto` with hierarchy, manager, active-state, member-count and active-task-count fields.
- Department query contract: `backend/EnterpriseTask/EnterpriseTask.Application/Departments/IDepartmentQueries.cs` adds `GetListAsync()` and `GetTreeAsync()` with `includeInactive` support.
- PostgreSQL implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Departments/PostgresDepartmentQueries.cs` reads department list data from `departments`, parent departments, manager profiles, active members and active task counts, then builds a defensive tree shape for admin hierarchy screens.
- Admin read APIs: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/DepartmentsController.cs` adds admin-only `GET /api/departments?includeInactive=` and `GET /api/departments/tree?includeInactive=` while preserving existing `/cards` and `/options`.
- Frontend contract: `enterprise-task-ms/src/app/core/models/department-card.model.ts` adds `DepartmentListItem` and `DepartmentTreeNode`; `DepartmentService` adds `departmentList`, `departmentTree`, `loadAdminList()` and `loadAdminTree()` for later admin UI adoption.

Verification:

- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed; existing NU1903 warnings remain in the test project.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 60 tests.
- `npm.cmd run build` in `enterprise-task-ms` - passed; existing PrimeNG initial bundle budget warning remains.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: `DEPT-01` now has an admin read/list/tree contract suitable for hierarchy management UI and command work. It remains `PARTIAL` until create/update/deactivate/manager assignment endpoints, hierarchy-cycle checks, scope/authorization tests and the department management UI are implemented in later P1-03 slices.

### P1-03B - Department Commands and Invariants

Evidence added after P1-03A:

- Domain hierarchy policy: `backend/EnterpriseTask/EnterpriseTask.Domain/Departments/DepartmentHierarchyPolicy.cs` defines parent-assignment and deactivation decisions for self-parent, cycle, active-task and active-child-department cases.
- Domain tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Departments/DepartmentHierarchyPolicyTests.cs` covers self-parent denial, descendant-as-parent cycle denial, null-parent allowance, active-task deactivation denial, active-child deactivation denial and safe deactivation allowance.
- Department command contract: `backend/EnterpriseTask/EnterpriseTask.Application/Departments/IDepartmentAdministrationCommands.cs` defines create, update, manager assignment and deactivate command APIs plus request/result DTOs.
- PostgreSQL command implementation: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Departments/PostgresDepartmentAdministrationCommands.cs` implements create/update/deactivate/manager assignment, validates company, same-company active parent departments, active managers, duplicate company code/name conflicts and hierarchy cycles, and blocks deactivation when active tasks or active child departments exist.
- API adoption: `backend/EnterpriseTask/EnterpriseTask.Api/Controllers/DepartmentsController.cs` adds admin-only, rate-limited `POST /api/departments`, `PUT /api/departments/{id}`, `PUT /api/departments/{id}/manager` and `POST /api/departments/{id}/deactivate`, with validation and ProblemDetails-style conflict/not-found responses.
- DI registration: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/DependencyInjection.cs` registers `IDepartmentAdministrationCommands`.
- Frontend service contract: `enterprise-task-ms/src/app/core/models/department-card.model.ts` and `DepartmentService` add create/update/assign-manager/deactivate request models and service methods for later department admin UI adoption.

Verification:

- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed; existing NU1903 warnings remain in the test project.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 66 tests.
- `npm.cmd run build` in `enterprise-task-ms` - passed; existing PrimeNG initial bundle budget warning remains.
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: `DEPT-01` now has backend mutation APIs and core hierarchy/deactivation invariants. It remains `PARTIAL` until DB/API integration tests prove the SQL behavior against Supabase data, manager assignment scope rules are refined if required, mutations are audited, and a frontend department management UI is implemented in later P1-03 slices.

### P1-03C - Department Policy Tests

Evidence added after P1-03B:

- Manager assignment policy: `backend/EnterpriseTask/EnterpriseTask.Domain/Departments/DepartmentManagerAssignmentPolicy.cs` defines the domain decision for clearing a manager, assigning an active manager and rejecting unavailable managers.
- Manager policy tests: `backend/EnterpriseTask/EnterpriseTask.Domain.Tests/Departments/DepartmentManagerAssignmentPolicyTests.cs` covers clear-manager, unavailable-manager denial and active-manager allowance.
- Expanded hierarchy tests: `DepartmentHierarchyPolicyTests.cs` now also covers non-descendant parent allowance, create-with-parent allowance and active-task deactivation precedence when active child departments also exist.
- Production adoption: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Departments/PostgresDepartmentAdministrationCommands.cs` now uses the manager assignment policy for create and manager-assignment commands instead of embedding that decision inline.

Verification:

- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed; existing NU1903 warnings remain in the test project.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed on rerun: 72 tests. A previous parallel build/test attempt hit a DLL file lock, not a test failure.

Traceability note: P1-03 now has executable domain coverage for hierarchy parent decisions, cycle prevention, safe deactivation decisions and manager assignment availability. `DEPT-01` remains `PARTIAL` until DB/API integration tests exercise these policies through real PostgreSQL rows and HTTP endpoints, and until the department management UI is implemented.

### P1-03D - Frontend Admin Department UI

Evidence added after P1-03C:

- Admin route: `enterprise-task-ms/src/app/app.routes.ts` adds admin-guarded lazy route `/admin/departments`.
- Admin navigation: `enterprise-task-ms/src/app/layout/sidebar/sidebar.component.ts` adds an admin-only department management menu item.
- Admin department screen: `enterprise-task-ms/src/app/features/admin/departments/admin-departments.component.*` adds a PrimeNG-based administration screen with summary cards, create/update form, parent department selector, manager selector, include-inactive toggle and a paginated department table.
- Department command adoption: the UI calls the P1-03B service methods in `DepartmentService` for create, update, manager assignment and deactivate, then refreshes the admin list/tree contracts.
- Backend protection remains authoritative: the frontend excludes the current department from the parent selector for usability, while backend P1-03B invariants still enforce self-parent and cycle prevention.

Verification:

- `npm.cmd run build` in `enterprise-task-ms` - passed; `admin-departments-component` is emitted as a lazy chunk. The existing PrimeNG initial bundle budget warning remains (`579.06 kB` vs `500 kB` warning budget).
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.

Traceability note: `DEPT-01` now has backend read/write contracts, policy tests and a frontend admin department management screen. It remains `PARTIAL` until DB/API integration tests prove the hierarchy and deactivation behavior against Supabase data, mutations are audited, and the UI is exercised in a browser/E2E flow.

### P1-03E - Department Audit and API Regression Coverage

Evidence added after P1-03D:

- Department audit writes: `backend/EnterpriseTask/EnterpriseTask.Infrastructure/Departments/PostgresDepartmentAdministrationCommands.cs` now writes `audit_logs` entries for `department.created`, `department.updated`, `department.manager_assigned` and `department.deactivated`.
- Transaction boundary: department mutations and their audit writes run inside `ExecuteInTransactionAsync`, so a failed audit insert rolls back the corresponding department write.
- Actor attribution: `IDepartmentAdministrationCommands` now accepts `UserScope`; `DepartmentsController` passes `currentUser.GetRequiredScope()` into every admin mutation so audit `actor_id` uses the authenticated admin user.
- API regression project: `backend/EnterpriseTask/EnterpriseTask.Api.Tests/EnterpriseTask.Api.Tests.csproj` is added to the solution.
- API controller tests: `DepartmentsControllerTests` covers create actor-scope propagation, update cycle conflict mapping, missing-manager mapping and deactivate active-child conflict mapping.
- Browser route guard verification: Angular dev server rendered `/login` when opening `/admin/departments` unauthenticated, confirming the admin route remains guard-protected.
- Browser mutation E2E verification: with the backend running at `https://localhost:7154` and frontend served from the CORS-allowed `http://localhost:4200` origin, an admin user logged in successfully, opened `/admin/departments`, created test department `E2E314284`, updated its name/description, and deactivated it. The UI refreshed from `4` active departments to `5` after create, then back to `4` active and `1` inactive after deactivate, with no browser console errors.
- Runtime CORS note: the same login failed from `http://127.0.0.1:4200` because backend CORS only allows `http://localhost:4200` and `https://localhost:4200`.

Verification:

- `dotnet restore backend\EnterpriseTask\EnterpriseTask.slnx` - passed after network approval.
- `dotnet build backend\EnterpriseTask\EnterpriseTask.slnx --no-restore` - passed: 0 warnings, 0 errors.
- `dotnet test backend\EnterpriseTask\EnterpriseTask.slnx --no-restore --no-build` - passed: 76 tests total (`4` API tests, `72` domain tests).
- `npm.cmd run build` in `enterprise-task-ms` - passed; existing PrimeNG initial bundle budget warning remains (`582.78 kB` vs `500 kB` warning budget).
- `npm.cmd test -- --watch=false` in `enterprise-task-ms` - passed: 2 tests.
- Browser E2E in the in-app browser - passed for login, department create, update and deactivate against the running backend. Test row was left inactive: `E2E314284`.

Traceability note: `DEPT-01` now has mutation audit coverage, controller-level API regression tests and a full authenticated browser mutation check. It remains `PARTIAL` only for direct live Supabase DB assertions over `audit_logs` and hierarchy/deactivation SQL behavior, because there is still no audit search API or dedicated DB integration test harness.

## Overall Verdict

The repository is a credible full-stack foundation and supports a focused task/request demo, but it is not yet an end-to-end implementation of the SRS. The most valuable next work is to add DB-backed integration tests for auth refresh/replay, transaction rollback and authorization scope, then complete server-side list contracts. Realtime/jobs/files/reports and AI should remain explicitly marked as roadmap capabilities until runtime paths and tests exist.

## Secure task attachments evidence — 2026-11-07

FILE-01 is implemented within the explicit task-attachment scope. Forward migration 0008 preserves legacy metadata and is applied to the existing Supabase DB, private bucket verified, pending []. Initial migration snapshots preserve 99 tasks / 48 subtasks / 82 comments and original attachment/profile/department data. New hosted QA data is namespaced PW-FILE and archived after each run; uploaded objects are deleted.

Final focused verification: 15/15 HTTP/DB/adapter/migration tests, including empty + populated upgrade, atomic failure/retry, broad direct Storage policy denial, dedicated permissions/confidential IDOR, spoofed content, traversal-safe keys, in-flight access revocation, stalled download-body cancellation and durable compensation. Independently exported storage commit: 5/5 tests. Frontend: 38/38 (6 attachment tests); production initial bundle 392.37 kB below the 500 kB warning budget. Hosted Playwright: 4/4 with real Storage bytes and download SHA-256, persistence after reload, progress, watcher restrictions, confidential manager concealment and confirmation/delete. Full baseline and exact final rerun boundaries are recorded in the [progress note](../progress/P2-02.md).

Object keys are server-generated and absent from DTOs. Files inherit task confidentiality; no legacy URL is fetched. Immediate failure compensation is tested, while simultaneous DB/Storage outages retain hidden intent rows and retry later: this is not a cross-service ACID transaction or an instantaneous-deletion guarantee. No malware scanner, complete format parser, general audit API, realtime/email or request-attachment UI is claimed.

## Central audit evidence - 2026-12-12

AUDIT-01 is implemented and verified locally on branch `p2-03-audit` (commits A `b113a14`, B `5d73320`). One BEFORE INSERT trigger normalises every audit row (actor, correlation id, IP, user agent, task/department scope, 365-day retention, redaction); new triggers cover assignments, extensions, user lock/role/scope and inter-department requests; audit rows are append-only; RLS limits managers to their departments. Read API: paged task timeline (task-access concealment, no IP/UA) and admin/manager audit log (directors refused). Local evidence: domain 72/72, API 76 passed + 1 browser skip with every DB test on schema 0009, frontend 46/46 and production build 392.51 kB. Migration 0009 was applied to the hosted Supabase project on 2026-12-13 with 0 of 19 business tables changed (count + md5 before/after) and hosted E2E 4/4 passed. Details: [P2-03 progress note](../progress/P2-03.md).
