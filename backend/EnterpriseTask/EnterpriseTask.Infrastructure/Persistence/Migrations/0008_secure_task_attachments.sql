-- Secure task attachments: additive metadata, durable compensation and single event writer.
ALTER TABLE public.attachments
 ADD COLUMN object_key text,
 ADD COLUMN content_sha256 text,
 ADD COLUMN status text NOT NULL DEFAULT 'legacy',
 ADD COLUMN deleted_at timestamptz,
 ADD COLUMN cleanup_actor_id uuid REFERENCES public.profiles(id),
 ADD COLUMN storage_bucket text;
ALTER TABLE public.attachments ADD CONSTRAINT ck_attachment_status
 CHECK(status IN ('legacy','pending','available','deleting','deleted'));
ALTER TABLE public.attachments ADD CONSTRAINT ck_attachment_stored_metadata
 CHECK(status='legacy' OR (task_id IS NOT NULL AND object_key IS NOT NULL AND content_sha256 IS NOT NULL AND object_key ~ '^tasks/[0-9a-f]{32}/[0-9a-f]{32}/[0-9a-f]{32}$'
  AND content_sha256 ~ '^[0-9a-f]{64}$' AND file_size > 0 AND storage_bucket IS NOT NULL));
CREATE UNIQUE INDEX idx_attachment_object_key ON public.attachments(object_key) WHERE object_key IS NOT NULL;
CREATE INDEX idx_attachment_task_page ON public.attachments(task_id,created_at DESC,id DESC) WHERE deleted_at IS NULL;
CREATE INDEX idx_attachment_cleanup ON public.attachments(status,created_at,id) WHERE status IN ('pending','deleting');

INSERT INTO public.permissions(code,name,module) VALUES
 ('file.upload','Táº£i tá»‡p Ä‘Ã­nh kÃ¨m','Task'),('file.delete','XÃ³a tá»‡p Ä‘Ã­nh kÃ¨m','Task') ON CONFLICT(code) DO NOTHING;
INSERT INTO public.role_permissions(role_id,permission_id)
 SELECT DISTINCT rp.role_id,p.id FROM public.role_permissions rp JOIN public.permissions existing ON existing.id=rp.permission_id
 CROSS JOIN public.permissions p WHERE existing.code='task.update' AND p.code IN ('file.upload','file.delete') ON CONFLICT DO NOTHING;

CREATE FUNCTION public.can_read_attachment(p_id uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT EXISTS(SELECT 1 FROM public.attachments a WHERE a.id=p_id AND a.status IN ('available','legacy') AND a.deleted_at IS NULL
 AND ((a.task_id IS NOT NULL AND public.can_access_task_as(auth.uid(),a.task_id))
  OR (a.inter_request_id IS NOT NULL AND public.can_access_inter_request(a.inter_request_id))));
$$;
REVOKE ALL ON FUNCTION public.can_read_attachment(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.can_read_attachment(uuid) TO authenticated;
DROP POLICY "Users can read accessible attachments" ON public.attachments;
DROP POLICY "Users can insert accessible attachments" ON public.attachments;
CREATE POLICY attachments_read ON public.attachments FOR SELECT TO authenticated USING(public.can_read_attachment(id));
-- Storage and metadata mutations are backend-only: direct writes cannot bypass validation/cleanup.
REVOKE ALL ON public.attachments FROM authenticated;
GRANT SELECT(id,task_id,inter_request_id,file_name,file_size,content_type,uploaded_by,created_at,status,deleted_at)
 ON public.attachments TO authenticated;

CREATE FUNCTION public.emit_task_attachment_event() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
DECLARE event_type text; actor uuid;
BEGIN
 IF NEW.task_id IS NULL THEN RETURN NEW; END IF;
 IF NEW.status='available' AND OLD.status='pending' THEN event_type:='attachment_added';actor:=NEW.uploaded_by;
 ELSIF NEW.status='deleted' AND OLD.status='deleting' AND OLD.deleted_at IS NULL THEN event_type:='attachment_deleted';actor:=NEW.cleanup_actor_id;
 ELSE RETURN NEW; END IF;
 INSERT INTO public.audit_logs(actor_id,action,entity_name,entity_id,new_value)
 VALUES(actor,'task.'||event_type,'attachment',NEW.id::text,jsonb_build_object('taskId',NEW.task_id,'size',NEW.file_size,'contentType',NEW.content_type));
 INSERT INTO public.task_activities(task_id,user_id,action_type) VALUES(NEW.task_id,actor,event_type);
 RETURN NEW;
END $$;
CREATE TRIGGER trg_attachment_event AFTER UPDATE ON public.attachments FOR EACH ROW EXECUTE FUNCTION public.emit_task_attachment_event();

-- Even broad pre-existing Storage policies must not let browser Auth/anon bypass the API.
-- The default bucket is always reserved; configured alternatives become reserved before Put.
CREATE FUNCTION public.is_managed_attachment_bucket(p_bucket text) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT p_bucket='task-attachments' OR EXISTS(SELECT 1 FROM public.attachments WHERE storage_bucket=p_bucket);
$$;
REVOKE ALL ON FUNCTION public.is_managed_attachment_bucket(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.is_managed_attachment_bucket(text) TO authenticated;
DO $$ BEGIN
 IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname='anon') THEN
  GRANT EXECUTE ON FUNCTION public.is_managed_attachment_bucket(text) TO anon;
 END IF;
 IF to_regclass('storage.objects') IS NOT NULL THEN
  CREATE POLICY task_attachments_backend_only ON storage.objects AS RESTRICTIVE FOR ALL TO public
   USING(NOT public.is_managed_attachment_bucket(bucket_id))
   WITH CHECK(NOT public.is_managed_attachment_bucket(bucket_id));
 END IF;
END $$;
