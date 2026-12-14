# P2-04 - Persistent Notifications, Realtime and Email Fallback: implementation plan (draft for review)

Status: DRAFT, 2026-12-14. No code written yet. Needs owner decisions in section 8 before work starts.

## 1. Goal and acceptance (from roadmap)

- SRS: NOTIF-01 (persistent realtime notification), NOTIF-02 (read/unread and email fallback).
- Acceptance: an event commits its notification inside the business transaction; badge/list update live;
  reconnect refreshes the count; read state persists; email fallback honours preference and deduplicates.
- Dependencies done: P0-04, P1-01, P2-01, P2-03. P3-01 (due/overdue/SLA workers) will reuse this channel.
- Risk high, size XL. Three commits: REST, realtime, email outbox.

## 2. What exists today (verified in source, 2026-12-14)

| Area | Today |
|---|---|
| `notifications` table (0001) | id, user_id, type (enum of 8), title, content, reference_type, reference_id, is_read, read_at, created_at. Indexes `(user_id,is_read)`, `(created_at)`. No dedupe key. |
| `notification_preferences` (0001) | realtime_enabled, email_enabled (default TRUE), due_soon_hours. Row seeded per profile. |
| RLS | read/update own; **"Authenticated can insert notifications" WITH CHECK (true)** - any signed-in user can insert a notification for anyone. 0007 adds a RESTRICTIVE read policy hiding mention rows whose comment the reader can no longer see. |
| Producers | Only `emit_comment_mention` trigger (0007). Its title text is correct UTF-8 in the file (the earlier "broken" reading was a PowerShell console artefact); hosted rows still to be checked read-only before deploy. |
| Backend | No notification controller, service, hub, email, or outbox. One hosted service exists (`AttachmentCleanupWorker`) - pattern to copy for the outbox worker. |
| Frontend | `notification.service.ts` empty; model uses `number` ids (DB uses UUID); header badge hard-coded `3`, button has no handler. No `@microsoft/signalr`. |
| Audit (P2-03) | Notification rows are not audited; that stays (they are derived data, the business event is already audited). |

## 3. Design

### 3.1 One writer, inside the business transaction
- A SQL function `public.emit_notification(user, type, title, reference_type, reference_id, dedupe_key)` used by
  triggers, same style as P2-03 `write_audit`. Business change and notification commit or roll back together.
- Recipients and events (first scope, all from existing tables):
  | Event | Source | Recipient | Not sent to |
  |---|---|---|---|
  | task_assigned | insert into `task_assignments` role assignee/co_assignee | that user | the actor |
  | task_status_changed | `tasks.status_id` update | assignee + creator | the actor |
  | task_comment | new comment (P2-01) | assignee + creator who can read the comment (internal notes respect visibility) | author |
  | task_mention | already exists (0007) | kept as is | - |
  | inter_request_updated | IDR status / owner change | requester + owner | the actor |
  - Due-soon / overdue / SLA stay in P3-01.
- Text kept generic (no task title or comment body in `content`), so a notification never leaks more than the
  reference; opening it rechecks task access (existing endpoints already do).
- Dedupe: new column `dedupe_key` + partial unique index `(user_id, dedupe_key)`; insert uses ON CONFLICT DO NOTHING.

### 3.2 Read API (commit 1)
- `GET /api/notifications?page&pageSize&unreadOnly` - own rows only, newest first.
- `GET /api/notifications/unread-count`
- `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`
- `GET/PUT /api/notifications/preferences` (realtime_enabled, email_enabled).
- Every query filters `user_id = current user`; someone else's id returns 404 (not 403), no information leak.

### 3.3 Realtime (commit 2)
- ASP.NET Core SignalR hub `/hubs/notifications`, JWT from `access_token` query string only for the hub path.
- Group = user id taken from the validated token, never from the client.
- After commit, the API pushes `{ id, type }` only; the client then calls the REST endpoints (keeps one source of truth).
  - Rows created by DB triggers are picked up by a small dispatcher: Postgres `LISTEN/NOTIFY` from the
    emit function -> hosted service -> hub. Fallback if LISTEN is unreliable through the Supabase pooler:
    the client refetches the count on reconnect and every 60 s.
- Angular: one shared connection in `NotificationService`, started after login, stopped on logout/token expiry;
  bell bound to the unread count; dropdown list with load more, mark read, read all, empty/error states,
  click navigates to the task/request.

### 3.4 Email fallback (commit 3)
- Table `notification_outbox` (notification_id unique, status, attempts, next_attempt_at, last_error).
- Emit function enqueues an outbox row only when the recipient has `email_enabled` and the type is "important"
  (assigned, mention, request updated).
- Hosted `NotificationEmailWorker`: sends after a short delay (e.g. 5 min) only if still unread, retries with
  backoff up to 5 times, then marks failed. Unique `notification_id` = never two emails for one notification.
- Provider behind `IEmailSender`; credentials only in user secrets / env. Tests use a fake sender.

## 4. Migration `0010_notifications.sql` (forward-only, additive)
- `notifications.dedupe_key` + partial unique index; index `(user_id, created_at DESC)`.
- Replace the open INSERT policy with none for `authenticated` (writes only through SECURITY DEFINER emit function).
- `emit_notification(...)`, triggers for the events in 3.1, `pg_notify('notifications', ...)`.
- Fix the mention title text (re-create `emit_comment_mention` with correct UTF-8 text).
- `notification_outbox` table + RLS (no client access) - in commit 3.

## 5. Files expected to change
- Backend: `Application/Notifications/*` (DTOs, interfaces), `Infrastructure/Notifications/*` (queries, commands,
  dispatcher, email worker, sender), `Api/Controllers/NotificationsController.cs`, `Api/Hubs/NotificationsHub.cs`,
  `Program.cs`, `DependencyInjection.cs`, `AuthorizationPolicyNames` if needed, migration 0010 + README.
- Frontend: `notification.model.ts` (UUID), `notification.service.ts`, `header.component.*`, new
  `notification-dropdown` component, a preferences toggle in profile/settings, `@microsoft/signalr` package (new dependency - needs approval).
- Tests and docs: `docs/progress/P2-04.md`, audit 04/08/11/12 status rows.

## 6. Test list
- Integration (disposable Postgres): each event creates exactly one row for the right users and none for the actor;
  rollback of the business change leaves no notification; dedupe; internal comment not notified to users who cannot read it.
- Authorization (negative): list/read/read-all of another user's notification -> 404 and nothing changes;
  anonymous -> 401; authenticated role cannot INSERT into `notifications` directly (RLS).
- Hub: no token -> rejected; user only receives own group events; revoked/expired token disconnects.
- Outbox: preference off -> no outbox row; failure -> retry with backoff then failed; read before delay -> no email; no duplicates.
- Vitest: service, bell count, dropdown states (empty, error, load more), mark read.
- Playwright (hosted): user A assigns task to B, B's badge increases without reload, mark read persists after reload.

## 7. Order of work
1. Commit 1 - migration 0010 (emit + triggers + RLS), REST API, bell + dropdown with polling refresh.
2. Commit 2 - SignalR hub, dispatcher, live badge.
3. Commit 3 - outbox, email worker, preferences UI.
Each commit: local full test run; hosted deploy of a migration only with owner approval and before/after snapshot.

## 8. Decisions (owner, 2026-12-14)
1. Email: **postponed** - this round delivers commits 1 and 2 only; commit 3 (outbox + email) waits for a provider account.
2. Event scope: **all five** events in table 3.1.
3. SignalR: **approved** - add `@microsoft/signalr` (npm) and server SignalR.

## 9. Risks
- Supabase pooler may not keep `LISTEN` connections; mitigated by refetch-on-reconnect and 60 s polling.
- Closing the open INSERT policy could break any hidden client-side insert (none found in source; verify on TranSystem).
- Email credentials and deliverability (spam folder) on a free provider.
- Hosted latency (see full E2E run 2026-12-14) - realtime test needs generous timeouts.
