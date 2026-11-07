> Secure task attachments update (2026-11-07): private Supabase Storage, authorized task upload/download/delete, durable cleanup, safe-column RLS and Vietnamese progress/error UI are implemented and verified. See [P2-02 evidence and remaining limits](../progress/P2-02.md). Older attachment/storage absence statements below describe the earlier baseline.

# 07 - Frontend Core Screens Audit

> P1-06 current update (2026-10-21): checklist integrity/normalization, DB parent progress/suggestion, auto/manual mode and scoped activity refresh are implemented. See [current rules and evidence](../progress/P1-06.md); older absent-rollup statements are historical.

> P1-05 current update (2026-10-21): task/project/request main lists are bounded and use scoped server filters/search/sort with URL restoration. See [P1-05 progress and verification limits](../progress/P1-05.md); earlier unbounded main-list findings are superseded.

> Current P1-04 evidence (2026-10-21): implemented typed/confirmed task lifecycle, revision, audited archive and defined duplicate contract. 103 backend tests + 1 browser E2E pass; 18 frontend tests pass. Initial bundle 392.15 kB (<500 kB); NuGet vulnerable-package scan clean. Local non-vector RLS/trigger coverage is focused, not full hosted Supabase verification. See [current progress and limits](../progress/P1-04.md). Older dated evidence below is historical.

> Historical runtime baseline (2026-10-20): 91 backend tests pass including 15 HTTP/PostgreSQL integration tests; 2 frontend tests and production build pass. Existing NuGet advisory and frontend bundle warnings remain. See [current evidence and scope](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). The original documentation-review notice below describes that earlier review only.

> Historical baseline (2026-10-20): 91 backend tests (including 15 HTTP/PostgreSQL), 2 frontend tests and production build passed; advisory/bundle warnings remained. See [runtime evidence and test boundaries](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). Older stage-specific verification below is historical.

## Routes and connected behavior

| Screen | Current behavior | Remaining gap |
| --- | --- | --- |
| Login | Calls real `/api/auth/login`; stores API access/refresh tokens and user; interceptor refreshes qualifying 401s | No offline mock login; restore reads localStorage rather than `/me`; concurrent refresh unverified |
| Forgot password | Local success-shaped response | No reset email/backend flow |
| Dashboard | Computes KPI/deadline data from task signals | No dedicated server aggregates or complete loading/error/filter contract |
| Tasks | Board/detail/create, action-specific REST calls, subtasks/comments/extensions; canonical status IDs | P1-04 lifecycle confirmed through API; server paging/search/sort implemented in P1-05; parent progress implemented in P1-06 |
| Projects | API list plus client progress rollup | Main list server-paged; task-derived overview is a bounded snapshot; full project management absent |
| Department cards | API cards and mock fallback | Legacy API ignores extra scopes/inactive filtering and uses placeholder SLA/lead calculation |
| Inter-department requests | REST workflow/messages and optimistic state | Mock-shaped identity/options, DTO alignment and full workflow tests remain |
| Admin users | `/admin/users`, `adminGuard`, PrimeNG lazy table with server pagination; lock/unlock, assign/remove role and scope | User profile CRUD, role-permission editing, audit and integration coverage incomplete |
| Admin departments | `/admin/departments`, `adminGuard`, create/update/manager/deactivate, parent selection, inactive filter, PrimeNG table | Pagination is client-side over list data; focused hierarchy cycle/DB audit assertions pass; broader invariants/RLS pending |

## State and UI infrastructure

`app.config.ts` registers router, HttpClient interceptor and mock providers. PrimeNG/Aura is provided by lazy `layout/shell.routes.ts`; unused NgRx initialization was removed. PrimeIcons remains in global styles. Signals/services remain the main runtime state; `task.effects.ts` is commented out. `user.service.ts` and `role.service.ts` are implemented and used by admin screens. `role.guard.ts`, `report.service.ts` and `notification.service.ts` remain empty/unwired.

Status definitions now match canonical database IDs (new 1 through overdue 9). The former duplicate/misaligned ID finding is resolved in source. Mixed frontend entity IDs and GUID backend routes still require careful contract handling, especially with mock data.

Selected read paths retain mock data on API failure. Task mutations await server confirmation and expose errors; inter-department request flows retain their own optimistic helpers. `TaskService.updateTask()` now confirms persistence before publishing edited state. Edit form exposes files/notes as read-only; uploads and comment editing remain absent.

## UX and verification limits

Reports remain a disabled menu; notification count is static; no realtime, upload/download or AI flow exists. Dashboard/list loading/error/empty states, URL query state, accessibility/focus management and broader component tests remain follow-up work.

Frontend has 27 passing tests covering shell, task DTO/client/service, board and edit modal. BrowserTaskTests adds a real Edge/Angular/Kestrel/PostgreSQL lifecycle: create, edit, reload, copy, status drag/reload and archive/reload. It uses a fixture JWT and transport proxy; external password login/admin E2E are not implied. Prior department manual evidence remains historical. Production build initial bundle is 392.36 kB under the unchanged 500 kB warning budget. See [current evidence](../progress/P1-04.md).
