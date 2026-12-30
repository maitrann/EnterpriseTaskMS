-- Corrections people make themselves: edited and deleted comments, withdrawn inter-department requests.
-- Forward-only and additive: four columns, one status, two functions replaced.

-- A deleted comment keeps its row, so replies stay readable, but loses its text.
ALTER TABLE public.task_comments ADD COLUMN IF NOT EXISTS edited_at timestamptz;
ALTER TABLE public.task_comments ADD COLUMN IF NOT EXISTS deleted_at timestamptz;
ALTER TABLE public.task_comments ADD COLUMN IF NOT EXISTS deleted_by uuid REFERENCES public.profiles(id) ON DELETE SET NULL;
CREATE INDEX IF NOT EXISTS idx_comments_parent ON public.task_comments(parent_comment_id) WHERE parent_comment_id IS NOT NULL;

-- Withdrawn by the requester. "rejected" stays the answer of the receiving department.
ALTER TYPE public.inter_request_status ADD VALUE IF NOT EXISTS 'cancelled';

-- As in 0015, but withdrawn requests are left alone too.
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
      WHERE q.status::text NOT IN ('done', 'closed', 'rejected', 'cancelled')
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

-- As in 0010, plus: the head of the receiving department hears about a withdrawal while nobody handles the request.
CREATE OR REPLACE FUNCTION public.notify_inter_request() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r uuid; withdrawn boolean := NEW.status::text = 'cancelled';
BEGIN
  IF NEW.status IS DISTINCT FROM OLD.status OR NEW.owner_id IS DISTINCT FROM OLD.owner_id THEN
    FOR r IN SELECT DISTINCT u FROM unnest(ARRAY[NEW.requester_user_id, coalesce(NEW.owner_id,
        CASE WHEN withdrawn THEN (SELECT manager_id FROM public.departments WHERE id = NEW.target_department_id) END)]) u WHERE u IS NOT NULL LOOP
      PERFORM public.emit_notification(r, 'inter_request_updated',
        CASE WHEN withdrawn THEN 'Bên gửi đã rút phiếu liên phòng' ELSE 'Phiếu liên phòng đã được cập nhật' END,
        'inter_department_request', NEW.id::text,
        'inter_request:' || NEW.id::text || ':' || NEW.status::text || ':' || coalesce(NEW.owner_id::text, ''));
    END LOOP;
  END IF;
  RETURN NEW;
END $$;
