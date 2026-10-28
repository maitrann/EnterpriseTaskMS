Implement P2-01 (Comments, Mentions and Note Visibility) from docs/audit/12-implementation-roadmap.md.

First read docs/audit/01 through 12 and inspect the current source before editing. List the existing vs proposed files you will change and why. Implement ONLY this work item end-to-end (backend + frontend + DB + API). Preserve the current architecture: ASP.NET Core clean layering (Api -> Application -> Infrastructure/Domain), Angular 21 standalone/signals, PostgreSQL via RAW PARAMETERIZED SQL in the Postgres*Commands/Postgres*Queries services (do NOT introduce EF entity modeling). Add a forward-only incremental migration (next number after 0006, i.e. 0007); never reset or run the destructive supabase_schema_v2_clean.sql; verify both empty-DB and upgrade paths.

VERIFIED BASELINE (build on this, do not re-architect):
- `task_comments` table exists with `is_internal BOOLEAN DEFAULT FALSE`. `PostgresTaskCommands.AddCommentAsync` already checks the `comment.create` permission + task access and inserts ONLY `content` (is_internal is ignored today).
- Comments are currently surfaced only as a `ProcessingNotes` string[] in `PostgresTaskQueries.GetTasksAsync`; there is NO dedicated comment list endpoint and author/time/internal/mentions are not exposed.
- `task_comment_mentions` table + RLS policies exist, but NO backend code parses or inserts mentions.
- `task_activities` is read by `GetActivitiesAsync` but is NOT written by backend code (the DB trigger writes `audit_logs`). Pick ONE authoritative mechanism for the comment audit/activity event and document it (mirror P1-06's single-aggregate approach).

SCOPE & RULES:
- Comment read: require task access - reuse the existing ScopeSql / can_access_task predicate; apply the scope predicate BEFORE paging. Expose author, created_at, is_internal, mentioned users, and reply/parent relation.
- Internal notes (`is_internal = true`): visible ONLY to admin, director, manager-in-scope, and the task's creator/reporter/assignee. Hidden from every other actor, including watchers and any other viewer who can otherwise read the task. Implement this rule in the backend read path and cover it with positive and negative tests.
- Mentions: ONLY users who already have access to the task are eligible to be mentioned and notified. A mention MUST NOT grant task access (explicit negative test required). Deduplicate mentions per comment. Reject/ignore mentions of ineligible users with a clear rule.
- Rendering/XSS: render comment content as PLAIN TEXT via Angular interpolation (`{{ }}`); never bind comment content with `[innerHTML]`. Store content raw; the backend must not return it as trusted/sanitized HTML. Add a test that a comment containing `<script>`/HTML markup is displayed as literal text, not executed.
- API contract: paged `GET /tasks/{id}/comments`; `POST` create/reply carrying visibility (is_internal) and mentionedUserIds; return canonical rendered data (do not trust client-supplied mention/visibility beyond the input values, and re-validate server-side).
- Emit the notification/audit event the roadmap expects (consumed later by P2-04) within the SAME business transaction as the comment insert.
- OUT OF SCOPE for P2-01: comment edit/delete, attachments, SignalR/realtime, email. Do not implement adjacent roadmap items.

Frontend: update the task-detail-drawer comment/activity area (currently rendering `processingNotes`) to a real comment list (author, time, internal badge, mentions, replies) plus a composer with a visibility (internal/public) toggle and a mention picker limited to task-eligible users. Update the comment/activity models and the timeline component. Keep comment text rendering plain-text only.

Authorization is enforced in the BACKEND. Add positive AND negative tests: internal-note visibility/IDOR, mention eligibility + dedupe + no-access-grant, XSS plain-text rendering, and pagination (scope-before-paging). Run `dotnet build`, discovered `dotnet test`, `npm.cmd run build`, and non-watch frontend tests. Update docs/audit/11-srs-traceability-matrix.md with concrete evidence ONLY after verification. Do not upgrade unrelated packages or refactor unrelated modules; keep generated artifacts out of the commit.

Commit boundary (two commits):
1) comment persistence + internal/public visibility + paged read API + FE comment list.
2) mentions + replies + mention notifications.

Finish with: changed files (existing vs new), migration result (empty + upgrade paths), test commands and results, remaining risks, and an explicit confirmation that a mention cannot grant task access.
