-- P3-01 deadline reminders. Forward-only and additive: one function and tighter
-- function grants, no table change.
--
-- Called by the API background worker with the business day (Vietnam time) of the scan. A task
-- reaches up to three stages: "soon" (p_soon_days before the deadline or less), "today", "overdue".
-- People who work on the task get all three; whoever gave the task only hears that it is overdue.
--
-- Idempotent: unlike emit_notification(), whose key lives for one transaction, the key here is
-- task + deadline + stage and is permanent (unique index from 0010). Restarts, retries and several
-- API instances therefore never repeat a reminder, while an extended deadline starts afresh.
-- Text stays generic as in 0010: readers resolve the task through normal access checks.
CREATE OR REPLACE FUNCTION public.emit_deadline_reminders(p_today date, p_soon_days int) RETURNS int
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r record; sent int := 0;
BEGIN
  -- One scan at a time across all API instances; the others skip this round (NULL).
  IF NOT pg_try_advisory_xact_lock(7312411) THEN RETURN NULL; END IF;

  FOR r IN
    WITH due AS (
      SELECT t.id, t.due_date, t.created_by, t.reporter_id,
             CASE WHEN t.due_date < p_today THEN 'overdue' WHEN t.due_date = p_today THEN 'today' ELSE 'soon' END AS stage
      FROM public.tasks t LEFT JOIN public.task_statuses s ON s.id = t.status_id
      WHERE t.archived_at IS NULL AND t.due_date <= p_today + p_soon_days
        AND coalesce(s.code::text, 'new') NOT IN ('completed', 'closed', 'cancelled', 'on_hold')
    ), recipient AS (
      SELECT d.id, d.due_date, d.stage, a.user_id
      FROM due d JOIN public.task_assignments a ON a.task_id = d.id AND a.assignment_type IN ('assignee', 'co_assignee')
      UNION
      SELECT d.id, d.due_date, d.stage, giver.user_id
      FROM due d CROSS JOIN LATERAL (VALUES (d.created_by), (d.reporter_id)) giver(user_id)
      WHERE d.stage = 'overdue'
    )
    INSERT INTO public.notifications(user_id, type, title, reference_type, reference_id, dedupe_key)
    SELECT p.id, (CASE x.stage WHEN 'overdue' THEN 'task_overdue' ELSE 'task_due_soon' END)::public.notification_type,
           CASE x.stage WHEN 'overdue' THEN 'Công việc đã quá hạn'
                        WHEN 'today' THEN 'Công việc đến hạn hôm nay'
                        ELSE 'Công việc còn ' || (x.due_date - p_today) || ' ngày là đến hạn' END,
           'task', x.id::text, 'deadline:' || x.id || ':' || to_char(x.due_date, 'YYYY-MM-DD') || ':' || x.stage
    FROM recipient x JOIN public.profiles p ON p.id = x.user_id AND p.is_active
    ON CONFLICT (user_id, dedupe_key) WHERE dedupe_key IS NOT NULL DO NOTHING
    RETURNING id, user_id
  LOOP
    sent := sent + 1;
    PERFORM pg_notify('etms_notifications', json_build_object('userId', r.user_id, 'id', r.id)::text);
  END LOOP;
  RETURN sent;
END $$;

-- Internal functions that trust their arguments must not be callable by API clients. Supabase grants
-- EXECUTE on every new public function to anon and authenticated by default, so revoking it from PUBLIC
-- (0007, 0010) was not enough: anon could still write notifications and audit rows through /rest/v1/rpc.
DO $$
DECLARE f regprocedure; client text;
BEGIN
  FOR f IN SELECT p.oid::regprocedure FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace AND p.proname IN
    ('emit_deadline_reminders', 'emit_notification', 'task_notification_recipients', 'write_audit',
     'can_access_task_as', 'can_view_task_internal_as', 'can_read_task_comment_as')
  LOOP
    EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC', f);
    FOR client IN SELECT rolname FROM pg_roles WHERE rolname IN ('anon', 'authenticated') LOOP
      EXECUTE format('REVOKE ALL ON FUNCTION %s FROM %I', f, client);
    END LOOP;
  END LOOP;
END $$;
