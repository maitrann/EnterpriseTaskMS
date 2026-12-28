-- P3-01 reminders for inter-department requests. Forward-only and additive: two notification types and one function.
--
-- Two stages: "soon" (the policy's warn_hours before the deadline) and "overdue". The person handling the request and the
-- head of the receiving department get both. The requester hears that it is overdue, and also gets the early warning
-- while the request is waiting for them. Finished requests are left alone.
-- As in 0011, the key request + deadline + stage is permanent, so no restart or second instance repeats a reminder.
ALTER TYPE public.notification_type ADD VALUE IF NOT EXISTS 'request_due_soon';
ALTER TYPE public.notification_type ADD VALUE IF NOT EXISTS 'request_overdue';

CREATE OR REPLACE FUNCTION public.emit_request_reminders(p_now timestamptz) RETURNS int
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r record; sent int := 0;
BEGIN
  IF NOT pg_try_advisory_xact_lock(7312414) THEN RETURN NULL; END IF;

  FOR r IN
    WITH open_request AS (
      SELECT q.id, q.status::text AS status, q.owner_id, q.requester_user_id, d.manager_id, coalesce(p.warn_hours, 4) AS warn_hours,
             coalesce(q.sla_due_at, (q.due_date + time '17:00') AT TIME ZONE 'Asia/Ho_Chi_Minh') AS due_at
      FROM public.inter_department_requests q
      LEFT JOIN public.departments d ON d.id = q.target_department_id
      LEFT JOIN public.inter_request_sla_policies p ON p.key = q.sla_policy_key
      WHERE q.status::text NOT IN ('done', 'closed', 'rejected')
    ), due AS (
      SELECT o.*, CASE WHEN o.due_at < p_now THEN 'overdue' ELSE 'soon' END AS stage
      FROM open_request o WHERE o.due_at - make_interval(hours => o.warn_hours) <= p_now
    ), recipient AS (
      SELECT d.id, d.due_at, d.stage, person.user_id
      FROM due d CROSS JOIN LATERAL (VALUES (d.owner_id), (d.manager_id),
        (CASE WHEN d.stage = 'overdue' OR d.status = 'waiting-requester' THEN d.requester_user_id END)) person(user_id)
      GROUP BY 1, 2, 3, 4
    )
    INSERT INTO public.notifications(user_id, type, title, reference_type, reference_id, dedupe_key)
    SELECT p.id, (CASE x.stage WHEN 'overdue' THEN 'request_overdue' ELSE 'request_due_soon' END)::public.notification_type,
           CASE x.stage WHEN 'overdue' THEN 'Yêu cầu liên phòng đã quá hạn' ELSE 'Yêu cầu liên phòng sắp đến hạn' END,
           'inter_department_request', x.id::text, 'request_deadline:' || x.id || ':' || extract(epoch FROM x.due_at)::bigint || ':' || x.stage
    FROM recipient x JOIN public.profiles p ON p.id = x.user_id AND p.is_active
    ON CONFLICT (user_id, dedupe_key) WHERE dedupe_key IS NOT NULL DO NOTHING
    RETURNING id, user_id
  LOOP
    sent := sent + 1;
    PERFORM pg_notify('etms_notifications', json_build_object('userId', r.user_id, 'id', r.id)::text);
  END LOOP;
  RETURN sent;
END $$;

REVOKE ALL ON FUNCTION public.emit_request_reminders(timestamptz) FROM PUBLIC;
DO $$
DECLARE client text;
BEGIN
  FOR client IN SELECT rolname FROM pg_roles WHERE rolname IN ('anon', 'authenticated') LOOP
    EXECUTE format('REVOKE ALL ON FUNCTION public.emit_request_reminders(timestamptz) FROM %I', client);
  END LOOP;
END $$;
