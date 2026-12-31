-- Files on inter-department requests, stored and cleaned up like those of tasks (0008).
-- Forward-only: one constraint widened, one function added, one replaced. No row is changed.
ALTER TABLE public.attachments DROP CONSTRAINT IF EXISTS ck_attachment_stored_metadata;
ALTER TABLE public.attachments ADD CONSTRAINT ck_attachment_stored_metadata
 CHECK(status='legacy' OR (object_key IS NOT NULL AND content_sha256 IS NOT NULL AND content_sha256 ~ '^[0-9a-f]{64}$' AND file_size > 0 AND storage_bucket IS NOT NULL
  AND object_key ~ (CASE WHEN task_id IS NOT NULL THEN '^tasks' ELSE '^requests' END || '/[0-9a-f]{32}/[0-9a-f]{32}/[0-9a-f]{32}$')));
CREATE INDEX IF NOT EXISTS idx_attachment_request_page ON public.attachments(inter_request_id,created_at DESC,id DESC) WHERE inter_request_id IS NOT NULL AND deleted_at IS NULL;

-- The access rule of the API, for a given person: administrators and directors, sender, handler, and both departments.
CREATE OR REPLACE FUNCTION public.can_access_inter_request_as(p_actor uuid, p_request uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT EXISTS(SELECT 1 FROM public.inter_department_requests r JOIN public.profiles p ON p.id=p_actor AND p.is_active
  WHERE r.id=p_request AND (r.requester_user_id=p.id OR r.owner_id=p.id OR p.department_id IN (r.requester_department_id,r.target_department_id)
   OR EXISTS(SELECT 1 FROM public.user_department_scopes s WHERE s.user_id=p.id AND s.department_id IN (r.requester_department_id,r.target_department_id))
   OR EXISTS(SELECT 1 FROM public.user_roles ur JOIN public.roles ro ON ro.id=ur.role_id WHERE ur.user_id=p.id AND ro.code IN ('admin','director'))));
$$;
REVOKE ALL ON FUNCTION public.can_access_inter_request_as(uuid,uuid) FROM PUBLIC;

-- As in 0008, plus: files of requests go to the audit log, and the other side hears about a new one.
CREATE OR REPLACE FUNCTION public.emit_task_attachment_event() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
DECLARE event_type text; actor uuid; request public.inter_department_requests; other uuid;
BEGIN
 IF NEW.status='available' AND OLD.status='pending' THEN event_type:='attachment_added';actor:=NEW.uploaded_by;
 ELSIF NEW.status='deleted' AND OLD.status='deleting' AND OLD.deleted_at IS NULL THEN event_type:='attachment_deleted';actor:=NEW.cleanup_actor_id;
 ELSE RETURN NEW; END IF;
 IF NEW.task_id IS NOT NULL THEN
  INSERT INTO public.audit_logs(actor_id,action,entity_name,entity_id,new_value)
  VALUES(actor,'task.'||event_type,'attachment',NEW.id::text,jsonb_build_object('taskId',NEW.task_id,'size',NEW.file_size,'contentType',NEW.content_type));
  INSERT INTO public.task_activities(task_id,user_id,action_type) VALUES(NEW.task_id,actor,event_type);
  RETURN NEW;
 END IF;
 SELECT * INTO request FROM public.inter_department_requests WHERE id=NEW.inter_request_id;
 INSERT INTO public.audit_logs(actor_id,action,entity_name,entity_id,new_value,department_id,related_department_id)
 VALUES(actor,'inter_request.'||event_type,'inter_request',request.id::text,jsonb_build_object('attachmentId',NEW.id,'size',NEW.file_size,'contentType',NEW.content_type),
  request.requester_department_id,request.target_department_id);
 -- Files sent together with a new request are part of it: its own notification is enough.
 IF event_type='attachment_added' AND request.created_at < now()-interval '2 minutes' THEN
  FOR other IN SELECT request.requester_user_id UNION SELECT coalesce(request.owner_id,(SELECT manager_id FROM public.departments WHERE id=request.target_department_id)) LOOP
   PERFORM public.emit_notification(other,'inter_request_updated','Có tệp mới trên phiếu liên phòng','inter_department_request',request.id::text,'inter_request_file:'||NEW.id::text,actor);
  END LOOP;
 END IF;
 RETURN NEW;
END $$;
