-- Notifications that were missing. Forward-only and additive: two notification types, four functions, four triggers.
--
-- Extension requests: whoever may decide hears about a new one (who gave the task, and the head of its department when
-- that person may assign work and may open the task). The person who asked hears the answer.
-- Inter-department requests: the head of the receiving department hears about a new one; a message reaches the other side.
ALTER TYPE public.notification_type ADD VALUE IF NOT EXISTS 'task_extension_requested';
ALTER TYPE public.notification_type ADD VALUE IF NOT EXISTS 'task_extension_reviewed';

CREATE OR REPLACE FUNCTION public.notify_extension_requested() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r uuid;
BEGIN
  FOR r IN
    SELECT t.created_by FROM public.tasks t WHERE t.id = NEW.task_id
    UNION SELECT t.reporter_id FROM public.tasks t WHERE t.id = NEW.task_id
    UNION SELECT d.manager_id FROM public.tasks t JOIN public.departments d ON d.id = t.department_id
      WHERE t.id = NEW.task_id AND EXISTS (
        SELECT 1 FROM public.user_roles ur JOIN public.role_permissions rp ON rp.role_id = ur.role_id
        JOIN public.permissions p ON p.id = rp.permission_id WHERE ur.user_id = d.manager_id AND p.code = 'task.assign')
  LOOP
    IF r IS NOT NULL AND public.can_access_task_as(r, NEW.task_id) THEN
      PERFORM public.emit_notification(r, 'task_extension_requested', 'Có yêu cầu gia hạn chờ bạn duyệt',
        'task', NEW.task_id::text, 'extension_requested:' || NEW.id::text, coalesce(public.notification_actor(), NEW.requested_by_user_id));
    END IF;
  END LOOP;
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_notify_extension_requested ON public.task_extension_requests;
CREATE TRIGGER trg_notify_extension_requested AFTER INSERT ON public.task_extension_requests
  FOR EACH ROW WHEN (NEW.status = 'pending') EXECUTE FUNCTION public.notify_extension_requested();

CREATE OR REPLACE FUNCTION public.notify_extension_reviewed() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  PERFORM public.emit_notification(NEW.requested_by_user_id, 'task_extension_reviewed',
    CASE NEW.status WHEN 'approved' THEN 'Yêu cầu gia hạn của bạn đã được duyệt' ELSE 'Yêu cầu gia hạn của bạn bị từ chối' END,
    'task', NEW.task_id::text, 'extension_reviewed:' || NEW.id::text, coalesce(public.notification_actor(), NEW.reviewed_by_user_id));
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_notify_extension_reviewed ON public.task_extension_requests;
CREATE TRIGGER trg_notify_extension_reviewed AFTER UPDATE OF status ON public.task_extension_requests
  FOR EACH ROW WHEN (OLD.status = 'pending' AND NEW.status <> 'pending') EXECUTE FUNCTION public.notify_extension_reviewed();

CREATE OR REPLACE FUNCTION public.notify_inter_request_created() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  PERFORM public.emit_notification((SELECT manager_id FROM public.departments WHERE id = NEW.target_department_id),
    'inter_request_updated', 'Phòng của bạn có yêu cầu liên phòng mới', 'inter_department_request', NEW.id::text,
    'inter_request_created:' || NEW.id::text, coalesce(public.notification_actor(), NEW.requester_user_id));
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_notify_inter_request_created ON public.inter_department_requests;
CREATE TRIGGER trg_notify_inter_request_created AFTER INSERT ON public.inter_department_requests
  FOR EACH ROW EXECUTE FUNCTION public.notify_inter_request_created();

CREATE OR REPLACE FUNCTION public.notify_inter_request_message() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r uuid;
BEGIN
  -- Until someone handles the request, the head of the receiving department answers for it.
  FOR r IN
    SELECT q.requester_user_id FROM public.inter_department_requests q WHERE q.id = NEW.request_id
    UNION SELECT coalesce(q.owner_id, d.manager_id) FROM public.inter_department_requests q
      LEFT JOIN public.departments d ON d.id = q.target_department_id WHERE q.id = NEW.request_id
  LOOP
    PERFORM public.emit_notification(r, 'inter_request_updated', 'Có trao đổi mới trên phiếu liên phòng', 'inter_department_request',
      NEW.request_id::text, 'inter_request_message:' || NEW.id::text, coalesce(public.notification_actor(), NEW.author_user_id));
  END LOOP;
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_notify_inter_request_message ON public.inter_request_messages;
CREATE TRIGGER trg_notify_inter_request_message AFTER INSERT ON public.inter_request_messages
  FOR EACH ROW EXECUTE FUNCTION public.notify_inter_request_message();
