> P2-03 central audit update (2026-12-12, deployed 2026-12-13): migration 0009 adds audit scope/retention columns, a normalising/redacting audit trigger, append-only protection, scoped audit RLS, and the task timeline and audit-log APIs; every disposable-PostgreSQL test now runs on 0009. Deployed to hosted Supabase on 2026-12-13 (hosted E2E 4/4). See [P2-03 evidence](../progress/P2-03.md).

> Secure task attachments update (2026-11-07): private Supabase Storage, authorized task upload/download/delete, durable cleanup, safe-column RLS and Vietnamese progress/error UI are implemented and verified. See [P2-02 evidence and remaining limits](../progress/P2-02.md). Older attachment/storage absence statements below describe the earlier baseline.

# 10 - Tests, Security and NFR Audit

> P1-06 current update (2026-10-21): checklist integrity/normalization, DB parent progress/suggestion, auto/manual mode and scoped activity refresh are implemented. See [current rules and evidence](../progress/P1-06.md); older absent-rollup statements are historical.

> P1-05 current update (2026-10-21): task/project/request main lists are bounded and use scoped server filters/search/sort with URL restoration. See [P1-05 progress and verification limits](../progress/P1-05.md); earlier unbounded main-list findings are superseded.

> Current P1-04 evidence (2026-10-21): implemented typed/confirmed task lifecycle, revision, audited archive and defined duplicate contract. 103 backend tests + 1 browser E2E pass; 18 frontend tests pass. Initial bundle 392.15 kB (<500 kB); NuGet vulnerable-package scan clean. Local non-vector RLS/trigger coverage is focused, not full hosted Supabase verification. See [current progress and limits](../progress/P1-04.md). Older dated evidence below is historical.

> Historical runtime baseline (2026-10-20): 91 backend tests pass including 15 HTTP/PostgreSQL integration tests; 2 frontend tests and production build pass. Existing NuGet advisory and frontend bundle warnings remain. See [current evidence and scope](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). The original documentation-review notice below describes that earlier review only.

> Historical baseline (2026-10-20): 91 backend tests (including 15 HTTP/PostgreSQL), 2 frontend tests and production build passed; advisory/bundle warnings remained. See [runtime evidence and test boundaries](11-srs-traceability-matrix.md#httpdb-baseline---2026-10-20). Older stage-specific verification below is historical.

## Test inventory and evidence boundary

Current baseline: **115 backend tests pass** (72 domain, 4 controller, 39 HTTP/DB); **1 additional browser E2E passes**, and **27 frontend tests pass**. Run `scripts/Test-Integration.ps1 -Browser` for all 116 backend/browser tests. Without ETMS_TEST_PG_BIN the 39 DB tests skip; without ETMS_TEST_BROWSER=1 the browser test skips explicitly.

The fixture installs non-vector production DDL/functions/triggers/RLS plus migrations 0002/0005 with local auth shims. Ordinary API requests use an owner connection, while focused direct authenticated-role tests prove task RLS denials/archived concealment/spoofed insert/no DELETE. Trigger assertions cover audit actor and assigned invariant rollback. Browser uses real Angular/Kestrel/DB with a fixture JWT and a local transport proxy. Full hosted Supabase/password login, pgvector, every policy/trigger, broader admin E2E and deployment CORS remain unverified.

Production frontend build: 392.36 kB initial, below unchanged 500 kB warning budget. NuGet vulnerable include-transitive scan reports no vulnerable packages from current feeds after patch upgrades. No CI/security workflow or npm lint script exists. See [commands and evidence](../progress/P1-04.md).

## Security and NFR status

| Area | Implemented evidence | Remaining gap |
| --- | --- | --- |
| JWT/session | Signature/issuer/audience/lifetime validation; active-profile/current-role checks per bearer validation | No access-token blacklist on logout; focused session lifecycle HTTP/DB tests pass, production RLS/external login pending |
| Refresh | SHA-256 token hashes, transaction-bound rotation and family logout revocation | HTTP/DB replay/concurrency/family tests pass; FE concurrent refresh and production RLS remain unverified |
| Rate limiting | Login 10/min/IP; annotated mutation endpoints 120/min/key | Limiter precedes authentication; authenticated-user key behavior requires HTTP verification |
| Authorization | Named role/permission policies, parameterized resource SQL and domain scope tests | Focused real HTTP/DB confidential/permission tests pass; full IDOR matrix and production RLS remain pending |
| Administration | Last-admin/self-lock rules; department hierarchy/manager invariants; department audit in mutation transaction | Direct department audit and failure rollback assertions pass; concurrent invariants, production trigger context and user/RBAC audit remain |
| Transaction safety | Shared transaction helper used by covered multi-step task/request/auth/department operations | Injected department audit and refresh replacement rollback tests pass; other commands remain unverified |
| Token storage | API tokens in localStorage | XSS/device access exposure remains; no security regression tests |
| Lists/performance | User list server pagination; Angular budgets configured (initial warning 500 kB/error 1 MB) | Task/project/request lists now bounded; department admin remains unbounded; no load/query-plan verification; initial budget warning resolved (392.15 kB) |
| Errors/usability | Task mutations await API confirmation; request optimistic helpers expose error state | General edit confirms PUT, reloads detail, blocks duplicates and renders errors; other actions/selected reads still need coverage |
| Health/config | DB configuration/connectivity/migration health; user-secret docs and sanitized config template | Migration/production startup/health integration suite pending |
| Observability/resilience | Default framework logging, broad CancellationToken propagation | No tracing/metrics, shared retry/idempotency or provider fallback |
| CORS | localhost:4200 HTTP/HTTPS | 127.0.0.1 is not allowed; deployment origins require configuration work |
| Files/realtime/jobs/AI/export | Schema or placeholders | No runtime capability or corresponding acceptance suite |

## Acceptance coverage and next tests

P1-04 persistence has HTTP/DB, frontend and browser evidence. This is not comprehensive security acceptance: complete IDOR/RLS matrix, auth/admin browser flows, deployment migration/health, concurrent administration invariants and external identity remain. P1-05/P1-06 are implemented; next collaboration increment is P2-01, while broader security/administration gaps remain. Cover realtime/jobs/files/AI/exports once those runtime features exist.
