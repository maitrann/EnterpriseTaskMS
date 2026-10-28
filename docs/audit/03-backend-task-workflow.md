# 03 - Backend Task Workflow Audit

> P1-06 current update (2026-10-21): checklist integrity/normalization, DB parent progress/suggestion, auto/manual mode and scoped activity refresh are implemented. See [current rules and evidence](../progress/P1-06.md); older absent-rollup statements are historical.

> P1-05 current update (2026-10-21): task/project/request main lists are bounded and use scoped server filters/search/sort with URL restoration. See [P1-05 progress and verification limits](../progress/P1-05.md); earlier unbounded main-list findings are superseded.

Current source and runtime evidence: 2026-10-21. [P1-04 contracts, commands and exact verification limits](../progress/P1-04.md) supersede the earlier partial-edit audit.

| Capability | Status | Evidence / remaining gap |
| --- | --- | --- |
| Task lifecycle | IMPLEMENTED (P1-04) | Scoped list/detail/create/update, typed DTOs, revision conflict, UUID-based unique code, confirmed UI lifecycle and audited archive-only deletion policy |
| Duplicate | IMPLEMENTED | Independent copy resets status/progress/hours/checklist; optional reset people; no file/history/comment/extension cloning; unsupported file-copy option returns 409 |
| Assignment/confidential | PARTIAL broadly | Every command checks permission/resource scope; people changes require task.assign; focused HTTP and authenticated-role RLS tests pass; complete authorization matrix remains |
| Status | IMPLEMENTED core | Canonical IDs, domain transitions, timestamp tests; task.close/task.reopen gates. General closed content edits return 409; no claim all collaboration is frozen |
| Task parent | PARTIAL | Parent access/self/cycle and active-child archive guards; flat checklist aggregate implemented in P1-06; recursive task-tree progress remains outside scope |
| Subtasks | PARTIAL | Persistent CRUD/normalization and production triggers installed in fixture; parent aggregation/suggestion and focused integrity acceptance implemented in P1-06 |
| Comments/extensions | PARTIAL | Confirmed REST mutations; pending extension duplicate denied; full mentions/visibility and audit timeline remain P2 work |
| Transactions | IMPLEMENTED for commands | Actor context, serialized task check/write, late-tag rollback and audit actor tests; no complete failure matrix for every command |
| Lists/files/jobs | PARTIAL/MISSING | Task list server-paged (P1-05); no storage/upload or scheduled overdue worker |

## Canonical status policy

| ID | Status | Allowed next |
| --- | --- | --- |
| 1 | new | assigned, cancelled |
| 2 | assigned | in_progress, on_hold, cancelled |
| 3 | in_progress | pending_review, completed, on_hold, cancelled |
| 4 | pending_review | in_progress, completed, cancelled |
| 5 | completed | closed, cancelled |
| 6 | closed | in_progress only with task.reopen |
| 7 | on_hold | assigned, in_progress, cancelled |
| 8 | cancelled | none |
| 9 | overdue | in_progress, completed, cancelled |

Scope and task.update are required alongside special transition permissions. No regular transition sets overdue; no scheduler exists. Progress aggregation remains separate P1-06 work.

## Evidence

103 backend tests plus 1 real browser lifecycle test and 18 frontend tests pass. SQL tests cover fresh-client edit readback/nulls, validation, assignment/confidential scope, rollback, concurrent create/copy codes, archive/audit/RLS, stale revision, parent cycles and close/reopen timestamps. The fixture installs non-vector production RLS/functions/triggers with local auth shims; assertions are focused. Hosted Supabase/password login, pgvector and full deployed migration equivalence remain unverified.
