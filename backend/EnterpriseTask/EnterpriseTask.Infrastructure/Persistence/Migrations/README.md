# Database Migrations

This folder contains forward-only SQL migrations embedded in `EnterpriseTask.Infrastructure`.

Rules:

- Use `NNNN_description.sql` naming.
- Never add destructive reset statements such as `DROP TABLE ... CASCADE`.
- Make data migrations idempotent where possible.
- Keep feature schema changes in their own migration and commit boundary.
- Apply migrations through the development endpoint or a future deployment runner, not by re-running `supabase_schema_v2_clean.sql`.

`0001_initial_schema.sql` is generated from the current clean schema with the destructive drop block removed. The runtime migrator records it as a baseline when it detects an existing EnterpriseTask schema, so populated local databases are not reset.

`0002_auth_refresh_sessions.sql` adds the refresh-token session table used by `POST /api/auth/refresh` and `POST /api/auth/logout`. It stores only token hashes, not plaintext refresh tokens.

0005_task_lifecycle.sql is required by P1-04: archive metadata, revision trigger, active index, archive permission, authenticated DELETE revocation and active-resource RLS helper. Apply before running new code on an existing DB; the clean schema reference does not replace this migration. Applied on the existing project DB on 2026-10-21; task counts preserved, runtime readback succeeds, no pending migration. Version 0005 is intentional: the existing DB already records 0003_collision_safe_task_code and 0004_task_archive_policy. Those historical versions were retained; no ledger overwrite or reset. The active index name reuses the existing archive index to avoid a duplicate.

0006_subtask_integrity.sql owns flat-checklist normalization/aggregate/integrity. Apply the full SQL plus ledger record atomically. Its backfill uses exclusive table locks and temporarily disables only the named legacy guards, re-enabling them before completion. It does not delete task/checklist rows or change task workflow status. Existing child progress/done/status/timestamp and derived parent fields may be normalized. See docs/progress/P1-06.md for exact mode/empty-set/override rules.

0006 deployed to the existing project DB on 2026-10-21. Rows preserved (3 tasks/4 subtasks), consistency/guards verified, last=0006/pending=[]. Savepoint trigger probe rolled back.

## 0007 — task comments (P2-01)

Apply forward before deploying the new comment API/UI. Adds same-task parent FK, comment/activity linkage, bounded paging indexes, internal visibility, immutable authenticated comment privileges and DB-owned comment/mention event triggers. Raw content is retained; no HTML trust/sanitization flag is introduced. No destructive reset/backfill of old comment events.

One comment INSERT emits one audit/activity event; one distinct eligible non-self mention emits one notification. All share the command transaction. Explicit-actor helper execution is restricted to backend owner; authenticated RLS wrappers bind auth.uid(). See [P2-01 verification and hosted deployment boundary](../../../../../docs/progress/P2-01.md). Empty non-vector/auth-shim and upgrade/rollback/retry paths are tested; 0007 was applied atomically to the existing Supabase DB on 2026-10-28, preserving task/subtask/comment hashes with no pending migration.

## Secure task attachments (0008)

Apply `0008_secure_task_attachments.sql` before attachment endpoints. It adds storage intent/hash/status metadata without replacing legacy rows or URLs, and grants file.upload/file.delete to roles already holding task.update. The checksum is immutable after deployment; subsequent changes require a new migration. Provision a PRIVATE Supabase Storage bucket (`task-attachments`), configure the server-only service key via user-secrets/environment, and do not add client Storage grants. When storage.objects exists, the migration installs a restrictive backend-only bucket policy. Empty local PostgreSQL tests shim Supabase Auth and pgvector only; see [contracts, compensation/recovery and verification](../../../../../docs/progress/P2-02.md). Old metadata is explicitly non-downloadable until bytes are uploaded through the API; never fetch a legacy file_url.

## Notifications (0010)

Apply `0010_notifications.sql` before the P2-04 notification API. Additive: `notifications.actor_id` and `dedupe_key` (partial unique per user), list/unread indexes, one SECURITY DEFINER writer `emit_notification()` and AFTER triggers for task assigned (assignee/co-assignee), task status changed, new comment (only recipients who can read it), mention (0007 producer re-pointed, same text) and inter-department request status/owner change. The actor is never notified; inactive users and watchers are skipped; text is generic. The 0001 policy that let any authenticated user insert a notification for anyone is dropped, INSERT/DELETE are revoked and UPDATE is limited to `is_read`/`read_at`. Each new row also sends `pg_notify('etms_notifications', {userId,id})` for realtime delivery (commit 2). Requires 0007 and 0009. See [P2-04 evidence](../../../../../docs/progress/P2-04.md).

## Deadline reminders (0011)

Apply `0011_deadline_reminders.sql` before running the API with `Notifications:Reminders:Enabled` (default true). Adds `emit_deadline_reminders(day, soonDays)`, called by the background worker: permanent dedupe key per recipient, task, deadline and stage; an advisory lock lets one API instance scan at a time. Also revokes EXECUTE on seven internal functions from `anon`/`authenticated`, which Supabase grants by default. Requires 0010. See [P3-01](../../../../../docs/progress/P3-01.md).

## Task dependencies and change signal (0012)

Apply `0012_task_dependencies.sql` before running this version of the API: every task read counts unfinished predecessors. Adds `task_dependencies` (API access only), triggers that refuse circles and early completion, audit entries, and an empty `pg_notify('etms_tasks')` after task changes. Requires 0009. Applied to the project database on 2026-12-27. See [P3-04](../../../../../docs/progress/P3-04.md).

## Central audit (0009)

Apply `0009_central_audit.sql` before the P2-03 timeline and audit-log endpoints. It is additive: nullable scope/retention columns on `audit_logs`, a BEFORE INSERT trigger that fills actor, correlation id, IP, user agent, task/department scope and `retain_until` and redacts secrets and free text, an append-only guard (UPDATE/DELETE raise 42501 except the actor ON DELETE SET NULL cascade), audit triggers for assignments, extensions, user lock/role/scope and inter-department requests, and a department-scoped RLS read policy replacing the previous any-manager policy. Existing rows get task/department/retention metadata (`source='backfill'`); business tables are not modified. Test setup that must clear audit rows disables `trg_audit_logs_append_only` as table owner. See [P2-03 evidence](../../../../../docs/progress/P2-03.md).

## Board settings (0013)

Adds `saved_task_views` and `task_column_limits`, both reachable only through the API. Additive: an older API ignores them. Applied to the project database on 2026-12-27. See [P3-05](../../../../../docs/progress/P3-05.md).

## Task templates (0014)

Adds `task_templates` and `task_template_runs`, both reachable only through the API. Additive: an older API ignores them. Applied to the project database on 2026-12-28. See [P3-06](../../../../../docs/progress/P3-06.md).

## Request reminders (0015)

Adds two notification types and `emit_request_reminders()`. Requires 0010. Apply it before running this version of the API: the reminder worker calls the function. Applied to the project database on 2026-12-28. See [P3-01](../../../../../docs/progress/P3-01.md).

## Extension and request notifications (0016)

Adds two notification types and four triggers. Requires 0007 and 0010. Applied to the project database on 2026-12-30. See [P3-07](../../../../../docs/progress/P3-07.md).

## Corrections (0017)

Adds edited and deleted marks to comments, the `cancelled` request status, and replaces two notification functions. Requires 0007, 0010 and 0015. Apply it before running this version of the API: comment reads use the new columns. Applied to the project database on 2026-12-30. See [P3-08](../../../../../docs/progress/P3-08.md).

## Temporary passwords (0018) and request attachments (0019)

0018 adds `profiles.must_change_password` (false for existing accounts). Every signed-in request reads it, so apply it before running this version of the API. 0019 requires 0008 and 0010; it widens one check constraint, adds an access function and replaces the attachment event trigger function. Applied to the project database on 2026-12-31. See [P3-09](../../../../../docs/progress/P3-09.md).
