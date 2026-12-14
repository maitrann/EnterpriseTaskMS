-- P2-04 persistent notifications. Forward-only and additive.
--
-- Design: one writer, public.emit_notification(), called only by AFTER triggers on the business
-- tables, so a notification commits or rolls back together with the change that caused it.
-- The actor (request.jwt.claim.sub, set per transaction by the API audit interceptor) is never
-- notified of their own action. Duplicates inside one transaction (e.g. assignment replace)
-- are absorbed by a per-recipient dedupe key. Notification text is generic: it never copies a
-- task title or comment body; readers resolve the reference through normal access checks.
-- Clients can no longer insert notifications directly (the 0001 policy allowed any user to
-- write a notification for anyone).

-- 1. Columns and indexes ---------------------------------------------------------------------
ALTER TABLE public.notifications
  ADD COLUMN IF NOT EXISTS actor_id uuid REFERENCES public.profiles(id) ON DELETE SET NULL,
  ADD COLUMN IF NOT EXISTS dedupe_key text;

CREATE UNIQUE INDEX IF NOT EXISTS uq_notifications_user_dedupe
  ON public.notifications(user_id, dedupe_key) WHERE dedupe_key IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_notifications_user_created
  ON public.notifications(user_id, created_at DESC, id DESC);
CREATE INDEX IF NOT EXISTS idx_notifications_user_unread
  ON public.notifications(user_id) WHERE is_read = FALSE;

-- 2. Client privileges -----------------------------------------------------------------------
DROP POLICY IF EXISTS "Authenticated can insert notifications" ON public.notifications;
REVOKE INSERT, DELETE ON public.notifications FROM authenticated;
-- Own rows may only change their read state.
REVOKE UPDATE ON public.notifications FROM authenticated;
GRANT UPDATE (is_read, read_at) ON public.notifications TO authenticated;

-- 3. Single writer ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.notification_actor() RETURNS uuid
LANGUAGE sql STABLE AS $$ SELECT public.audit_try_uuid(public.audit_setting('request.jwt.claim.sub')) $$;

CREATE OR REPLACE FUNCTION public.emit_notification(
  p_user uuid, p_type public.notification_type, p_title text,
  p_reference_type text, p_reference_id text, p_dedupe text, p_actor uuid DEFAULT NULL)
RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE actor uuid := coalesce(p_actor, public.notification_actor()); new_id uuid;
BEGIN
  IF p_user IS NULL OR p_user IS NOT DISTINCT FROM actor THEN RETURN; END IF;
  IF NOT EXISTS (SELECT 1 FROM public.profiles WHERE id = p_user AND is_active) THEN RETURN; END IF;
  INSERT INTO public.notifications(user_id, type, title, reference_type, reference_id, actor_id, dedupe_key)
  VALUES (p_user, p_type, p_title, p_reference_type, p_reference_id, actor,
          p_dedupe || ':' || txid_current()::text)
  ON CONFLICT (user_id, dedupe_key) WHERE dedupe_key IS NOT NULL DO NOTHING
  RETURNING id INTO new_id;
  IF new_id IS NOT NULL THEN
    -- Delivered after commit only; payload carries ids, never content (used by realtime, P2-04 commit 2).
    PERFORM pg_notify('etms_notifications', json_build_object('userId', p_user, 'id', new_id)::text);
  END IF;
END $$;
REVOKE ALL ON FUNCTION public.emit_notification(uuid, public.notification_type, text, text, text, text, uuid) FROM PUBLIC, authenticated;

-- 4. Producers -------------------------------------------------------------------------------
-- 4a. Task assigned (assignee / co-assignee; watchers are not notified).
CREATE OR REPLACE FUNCTION public.notify_task_assignment() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  IF NEW.assignment_type IN ('assignee', 'co_assignee')
     AND EXISTS (SELECT 1 FROM public.tasks t WHERE t.id = NEW.task_id AND t.archived_at IS NULL) THEN
    PERFORM public.emit_notification(NEW.user_id, 'task_assigned', 'Bạn được giao một công việc',
      'task', NEW.task_id::text, 'task_assigned:' || NEW.task_id::text,
      coalesce(public.notification_actor(), NEW.assigned_by));
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_notify_task_assignment ON public.task_assignments;
CREATE TRIGGER trg_notify_task_assignment AFTER INSERT ON public.task_assignments
  FOR EACH ROW EXECUTE FUNCTION public.notify_task_assignment();

-- Recipients of task events: creator plus assignee / co-assignees.
CREATE OR REPLACE FUNCTION public.task_notification_recipients(p_task uuid) RETURNS SETOF uuid
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, public AS $$
  SELECT t.created_by FROM public.tasks t WHERE t.id = p_task AND t.created_by IS NOT NULL
  UNION
  SELECT a.user_id FROM public.task_assignments a WHERE a.task_id = p_task AND a.assignment_type IN ('assignee', 'co_assignee')
$$;
REVOKE ALL ON FUNCTION public.task_notification_recipients(uuid) FROM PUBLIC, authenticated;

-- 4b. Task status changed.
CREATE OR REPLACE FUNCTION public.notify_task_status() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r uuid;
BEGIN
  IF NEW.archived_at IS NULL AND NEW.status_id IS DISTINCT FROM OLD.status_id THEN
    FOR r IN SELECT * FROM public.task_notification_recipients(NEW.id) LOOP
      PERFORM public.emit_notification(r, 'task_status_changed', 'Trạng thái công việc đã thay đổi',
        'task', NEW.id::text, 'task_status:' || NEW.id::text || ':' || coalesce(NEW.status_id::text, ''));
    END LOOP;
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_notify_task_status ON public.tasks;
CREATE TRIGGER trg_notify_task_status AFTER UPDATE OF status_id ON public.tasks
  FOR EACH ROW EXECUTE FUNCTION public.notify_task_status();

-- 4c. New comment: only recipients who can read that comment (internal notes stay internal).
CREATE OR REPLACE FUNCTION public.notify_task_comment() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r uuid;
BEGIN
  FOR r IN SELECT * FROM public.task_notification_recipients(NEW.task_id) LOOP
    IF public.can_read_task_comment_as(r, NEW.id) THEN
      PERFORM public.emit_notification(r, 'task_comment', 'Có bình luận mới trong công việc của bạn',
        'task_comment', NEW.id::text, 'task_comment:' || NEW.id::text, coalesce(public.notification_actor(), NEW.user_id));
    END IF;
  END LOOP;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_notify_task_comment ON public.task_comments;
CREATE TRIGGER trg_notify_task_comment AFTER INSERT ON public.task_comments
  FOR EACH ROW EXECUTE FUNCTION public.notify_task_comment();

-- 4d. Mention (0007 producer) now goes through the single writer. Same text and rule:
-- a self-mention is not notified; the comment author is the actor.
CREATE OR REPLACE FUNCTION public.emit_comment_mention() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
DECLARE c public.task_comments;
BEGIN
 SELECT * INTO c FROM public.task_comments WHERE id=NEW.comment_id;
 IF NEW.mentioned_user_id IS DISTINCT FROM c.user_id THEN
  PERFORM public.emit_notification(NEW.mentioned_user_id,'task_mention','Bạn được nhắc trong một bình luận',
   'task_comment',c.id::text,'task_mention:'||c.id::text,c.user_id);
 END IF;
 INSERT INTO public.audit_logs(actor_id,action,entity_name,entity_id,new_value)
 VALUES(c.user_id,'task.comment_mentioned','task_comment',c.id::text,jsonb_build_object('mentionedUserId',NEW.mentioned_user_id));
 RETURN NEW;
END $$;

-- 4e. Inter-department request: status or owner changed -> requester and owner.
CREATE OR REPLACE FUNCTION public.notify_inter_request() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r uuid;
BEGIN
  IF NEW.status IS DISTINCT FROM OLD.status OR NEW.owner_id IS DISTINCT FROM OLD.owner_id THEN
    FOR r IN SELECT DISTINCT u FROM unnest(ARRAY[NEW.requester_user_id, NEW.owner_id]) u WHERE u IS NOT NULL LOOP
      PERFORM public.emit_notification(r, 'inter_request_updated', 'Phiếu liên phòng đã được cập nhật',
        'inter_department_request', NEW.id::text,
        'inter_request:' || NEW.id::text || ':' || NEW.status::text || ':' || coalesce(NEW.owner_id::text, ''));
    END LOOP;
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_notify_inter_request ON public.inter_department_requests;
CREATE TRIGGER trg_notify_inter_request AFTER UPDATE OF status, owner_id ON public.inter_department_requests
  FOR EACH ROW EXECUTE FUNCTION public.notify_inter_request();
