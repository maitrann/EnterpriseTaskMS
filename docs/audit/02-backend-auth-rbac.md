# 02 - Backend Authentication, User, Department and RBAC Audit

> P1-06 current update (2026-10-21): checklist integrity/normalization, DB parent progress/suggestion, auto/manual mode and scoped activity refresh are implemented. See [current rules and evidence](../progress/P1-06.md); older absent-rollup statements are historical.

> P1-05 current update (2026-10-21): task/project/request main lists are bounded and use scoped server filters/search/sort with URL restoration. See [P1-05 progress and verification limits](../progress/P1-05.md); earlier unbounded main-list findings are superseded.

> Current P1-04 evidence (2026-10-21): implemented typed/confirmed task lifecycle, revision, audited archive and defined duplicate contract. 103 backend tests + 1 browser E2E pass; 18 frontend tests pass. Initial bundle 392.15 kB (<500 kB); NuGet vulnerable-package scan clean. Local non-vector RLS/trigger coverage is focused, not full hosted Supabase verification. See [current progress and limits](../progress/P1-04.md). Older dated evidence below is historical.

> Historical runtime baseline (2026-10-20): 91 backend tests pass including 15 HTTP/PostgreSQL integration tests; 2 frontend tests and production build pass. Existing NuGet advisory and frontend bundle warnings remain. See [current evidence and scope](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). The original documentation-review notice below describes that earlier review only.

> Historical baseline (2026-10-20): 91 backend tests (including 15 HTTP/PostgreSQL), 2 frontend tests and production build passed; advisory/bundle warnings remained. See [runtime evidence and test boundaries](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). Older stage-specific verification below is historical.

## Current capability matrix

| Capability | Status | Source evidence and remaining gap |
| --- | --- | --- |
| Login/JWT | IMPLEMENTED | `AuthController`, `JwtAuthService`: Supabase Auth -> matching active profile -> local API JWT and refresh token; optional profile bypass is configuration-controlled |
| Refresh/logout | PARTIAL | `RefreshAsync` rotates stored hashed tokens in a transaction; `LogoutAsync` revokes a refresh family; `0002_auth_refresh_sessions.sql` stores SHA-256 hashes. Focused HTTP/DB replay/concurrency/logout tests pass; external login/production RLS pending |
| Session enforcement | PARTIAL | `Program.cs` invokes `PostgresUserSessionValidator` on bearer validation; checks active profile and current roles against claims. Lock/role changes revoke refresh sessions. HTTP/DB locked-profile/stale-role bearer tests pass; admin mutation lifecycle coverage remains incomplete |
| User administration | PARTIAL | `UsersController`, `PostgresUserQueries`, `PostgresUserAdministrationCommands`: paged list/detail, lock/unlock, role/scope assignment. Profile create/update and admin audit writes remain absent |
| Lock and last-admin invariants | PARTIAL | `UserLockPolicy` and `UserRoleGrantPolicy` have domain tests; self-lock and last-active-admin removal are denied. Concurrent DB enforcement unverified |
| Department administration | PARTIAL | `DepartmentsController`, department queries/commands: list/tree/create/update/manager/deactivate, hierarchy and manager policies, transaction-bound audit. Direct HTTP/DB audit lifecycle, cycle denial and audit rollback assertions pass; full invariants/RLS suite pending |
| Role/permission catalog | PARTIAL | `RolesController`: `GET /api/roles`, `GET /api/roles/permissions`; no catalog create/update/delete or role-permission mutation |
| Assign/remove user roles and scopes | PARTIAL | Admin-only user endpoints write `user_roles` / `user_department_scopes`; UI under `/admin/users`. No complete DB-backed authorization/audit suite |
| Named authorization | PARTIAL | `AuthorizationPolicyNames`, `PermissionAuthorizationHandler`, `PostgresPermissionChecker`; role policies plus task create/update/assign/comment permission policies. Resource SQL checks still required |
| Task/confidential scope | PARTIAL | Task queries/access readers enforce related/department/all/confidential rules; `TaskScopePolicyTests` and `UserScopeTests` cover decisions, not actual SQL/HTTP execution |
| Department cards | PARTIAL | Legacy cards use elevated/own-department scope, do not filter inactive departments or include extra department scopes; admin list/options have separate active filtering |
| Administration audit | PARTIAL | Department mutations write audit rows transactionally; user lock/role/scope audit and audit query API remain missing |
| Rate limiting | PARTIAL | `AuthLogin` fixed window: 10/minute/IP; `ApiMutation`: 120/minute/key on annotated endpoints. Middleware precedes authentication; actor partitioning and HTTP limits need verification |

## Actual authentication and authorization flow

`POST /api/auth/login` normalizes email, validates through Supabase Auth, loads `profiles` and roles, rejects inactive users and returns access/refresh tokens. The optional `Auth:AllowProfilePasswordBypass` path must not be confused with ordinary Supabase login.

JWT validation checks issuer, audience, signature and lifetime (two-minute clock skew), then reads current profile/role state. Refresh tokens are rotated through `/api/auth/refresh`; `/api/auth/logout` revokes the matching refresh family. Logout does not introduce an access-token blacklist: an already-issued JWT can remain usable until expiry if profile and roles still validate. Replay rejection is now tested through HTTP/DB, but automatic revocation of the whole family on replay is not established by this review.

Controllers use named policies and commands retain resource-level SQL checks. `UserScope` provides role/department context. Frontend guards only control navigation; they do not replace API authorization. Closing/reopening still needs explicit business permission verification; `task.close`/`task.reopen` seeds alone do not implement complete command paths.

## Remaining verification and implementation gaps

- Extend the passing HTTP/DB refresh/replay, locked/stale-role bearer and confidential task tests to user lock/role/scope mutation commands, full RLS context and last-admin concurrency.
- Verify rate-limiter identity keys and concurrent frontend refresh behavior; tokens remain in localStorage.
- Complete user profile CRUD, role/permission CRUD and role-permission editing only in later code work.
- Add user/RBAC audit writes and scoped audit retrieval. Department audit is already implemented.
- Preserve intentional manual bootstrap: the no-op seeder creates no default credentials.

Existing coverage includes domain policies, four department controller unit tests with recording fakes and 15 real HTTP/PostgreSQL tests. The new tests exercise middleware/SQL for a focused set of paths, not complete authorization acceptance or Supabase RLS.
