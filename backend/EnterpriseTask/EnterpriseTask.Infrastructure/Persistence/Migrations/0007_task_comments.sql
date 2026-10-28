-- P2-01: immutable plain-text comments, visibility and transaction-bound events.
ALTER TABLE public.task_comments ADD COLUMN parent_comment_id uuid;
ALTER TABLE public.task_comments ADD CONSTRAINT uq_comment_task UNIQUE(id,task_id);
ALTER TABLE public.task_comments ADD CONSTRAINT fk_comment_parent_task
 FOREIGN KEY(parent_comment_id,task_id) REFERENCES public.task_comments(id,task_id);
ALTER TABLE public.task_comments ADD CONSTRAINT ck_comment_not_self CHECK(parent_comment_id IS DISTINCT FROM id);
ALTER TABLE public.task_activities ADD COLUMN comment_id uuid REFERENCES public.task_comments(id) ON DELETE CASCADE;
CREATE INDEX idx_comments_task_page ON public.task_comments(task_id,created_at DESC,id DESC);
CREATE INDEX idx_comment_mentions_user ON public.task_comment_mentions(mentioned_user_id,comment_id);

-- Explicit actor functions are shared by API reads and direct authenticated RLS.
-- A mention is deliberately absent from the task-access predicate.
CREATE FUNCTION public.can_access_task_as(p_actor uuid,p_task uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT EXISTS(SELECT 1 FROM public.profiles p WHERE p.id=p_actor AND p.is_active)
 AND EXISTS(SELECT 1 FROM public.tasks t WHERE t.id=p_task AND t.archived_at IS NULL AND (
  EXISTS(SELECT 1 FROM public.user_roles ur JOIN public.roles r ON r.id=ur.role_id WHERE ur.user_id=p_actor AND r.code IN ('admin','director'))
  OR ((t.created_by=p_actor OR t.reporter_id=p_actor
    OR EXISTS(SELECT 1 FROM public.task_assignments a WHERE a.task_id=t.id AND a.user_id=p_actor)
    OR (EXISTS(SELECT 1 FROM public.user_roles ur JOIN public.roles r ON r.id=ur.role_id WHERE ur.user_id=p_actor AND r.code='manager')
      AND t.department_id IN (SELECT department_id FROM public.profiles WHERE id=p_actor UNION SELECT department_id FROM public.user_department_scopes WHERE user_id=p_actor)))
   AND (NOT t.is_confidential OR t.created_by=p_actor OR t.reporter_id=p_actor
     OR EXISTS(SELECT 1 FROM public.task_assignments a WHERE a.task_id=t.id AND a.user_id=p_actor)))));
$$;
CREATE FUNCTION public.can_view_task_internal_as(p_actor uuid,p_task uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT public.can_access_task_as(p_actor,p_task) AND EXISTS(SELECT 1 FROM public.tasks t WHERE t.id=p_task AND (
  t.created_by=p_actor OR t.reporter_id=p_actor
  OR EXISTS(SELECT 1 FROM public.task_assignments a WHERE a.task_id=t.id AND a.user_id=p_actor AND a.assignment_type='assignee')
  OR EXISTS(SELECT 1 FROM public.user_roles ur JOIN public.roles r ON r.id=ur.role_id WHERE ur.user_id=p_actor AND (r.code IN ('admin','director')
    OR (r.code='manager' AND t.department_id IN (SELECT department_id FROM public.profiles WHERE id=p_actor UNION SELECT department_id FROM public.user_department_scopes WHERE user_id=p_actor))))));
$$;
CREATE FUNCTION public.can_read_task_comment_as(p_actor uuid,p_comment uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT EXISTS(SELECT 1 FROM public.task_comments c WHERE c.id=p_comment
 AND public.can_access_task_as(p_actor,c.task_id)
 AND (NOT c.is_internal OR public.can_view_task_internal_as(p_actor,c.task_id)));
$$;

-- Parameterized helpers are server-only: direct callers cannot impersonate another actor.
REVOKE ALL ON FUNCTION public.can_access_task_as(uuid,uuid),
 public.can_view_task_internal_as(uuid,uuid), public.can_read_task_comment_as(uuid,uuid) FROM PUBLIC,authenticated;
CREATE FUNCTION public.can_read_task_comment(p_comment uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT public.can_read_task_comment_as(auth.uid(),p_comment);
$$;
CREATE FUNCTION public.can_view_task_internal(p_task uuid) RETURNS boolean
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT public.can_view_task_internal_as(auth.uid(),p_task);
$$;
REVOKE ALL ON FUNCTION public.can_read_task_comment(uuid),public.can_view_task_internal(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.can_read_task_comment(uuid),public.can_view_task_internal(uuid) TO authenticated;

CREATE FUNCTION public.validate_task_comment() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
DECLARE parent_internal boolean; actor uuid:=auth.uid();
BEGIN
 PERFORM pg_advisory_xact_lock(7312404);
 IF NEW.content IS NULL OR length(btrim(NEW.content))=0 OR length(NEW.content)>10000 THEN
  RAISE EXCEPTION 'Comment must contain 1 to 10000 characters' USING ERRCODE='23514';
 END IF;
 IF actor IS NOT NULL AND (NEW.user_id IS DISTINCT FROM actor OR NOT public.can_access_task_as(actor,NEW.task_id)
    OR (NEW.is_internal AND NOT public.can_view_task_internal_as(actor,NEW.task_id)) OR NOT public.has_permission('comment.create')) THEN
  RAISE EXCEPTION 'Comment access denied' USING ERRCODE='42501';
 END IF;
 IF NEW.parent_comment_id IS NOT NULL THEN
  SELECT c.is_internal INTO parent_internal FROM public.task_comments c WHERE c.id=NEW.parent_comment_id AND c.task_id=NEW.task_id;
  IF NOT FOUND OR parent_internal IS DISTINCT FROM NEW.is_internal THEN
   RAISE EXCEPTION 'Reply must have same task and visibility as its parent' USING ERRCODE='23514';
  END IF;
  IF actor IS NOT NULL AND NOT public.can_read_task_comment_as(actor,NEW.parent_comment_id) THEN
   RAISE EXCEPTION 'Parent comment inaccessible' USING ERRCODE='42501';
  END IF;
 END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER trg_validate_task_comment BEFORE INSERT ON public.task_comments
 FOR EACH ROW EXECUTE FUNCTION public.validate_task_comment();

-- Exactly one authoritative comment event, also for status/transfer-generated notes.
CREATE FUNCTION public.emit_task_comment_event() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
BEGIN
 INSERT INTO public.audit_logs(actor_id,action,entity_name,entity_id,new_value)
 VALUES(NEW.user_id,'task.comment_created','task_comment',NEW.id::text,
  jsonb_build_object('taskId',NEW.task_id,'isInternal',NEW.is_internal,'parentCommentId',NEW.parent_comment_id));
 INSERT INTO public.task_activities(task_id,user_id,action_type,comment_id)
 VALUES(NEW.task_id,NEW.user_id,'comment_created',NEW.id);
 RETURN NEW;
END $$;
CREATE TRIGGER trg_emit_task_comment_event AFTER INSERT ON public.task_comments
 FOR EACH ROW EXECUTE FUNCTION public.emit_task_comment_event();

CREATE FUNCTION public.validate_comment_mention() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
DECLARE c public.task_comments;
BEGIN
 PERFORM pg_advisory_xact_lock(7312404);
 SELECT * INTO c FROM public.task_comments WHERE id=NEW.comment_id;
 IF NOT FOUND OR NOT public.can_access_task_as(NEW.mentioned_user_id,c.task_id)
   OR (c.is_internal AND NOT public.can_view_task_internal_as(NEW.mentioned_user_id,c.task_id)) THEN
  RAISE EXCEPTION 'Mention recipient cannot read comment' USING ERRCODE='23514';
 END IF;
 IF auth.uid() IS NOT NULL AND (c.user_id IS DISTINCT FROM auth.uid() OR NOT public.can_read_task_comment(c.id)
    OR NOT public.has_permission('comment.create')) THEN
  RAISE EXCEPTION 'Mention access denied' USING ERRCODE='42501';
 END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER trg_validate_comment_mention BEFORE INSERT ON public.task_comment_mentions
 FOR EACH ROW EXECUTE FUNCTION public.validate_comment_mention();
CREATE FUNCTION public.emit_comment_mention() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
 SET search_path=pg_catalog,public AS $$
DECLARE c public.task_comments;
BEGIN
 SELECT * INTO c FROM public.task_comments WHERE id=NEW.comment_id;
 IF NEW.mentioned_user_id IS DISTINCT FROM c.user_id THEN
  INSERT INTO public.notifications(user_id,type,title,reference_type,reference_id)
  VALUES(NEW.mentioned_user_id,'task_mention','Bạn được nhắc trong một bình luận','task_comment',c.id::text);
 END IF;
 INSERT INTO public.audit_logs(actor_id,action,entity_name,entity_id,new_value)
 VALUES(c.user_id,'task.comment_mentioned','task_comment',c.id::text,jsonb_build_object('mentionedUserId',NEW.mentioned_user_id));
 RETURN NEW;
END $$;
CREATE TRIGGER trg_emit_comment_mention AFTER INSERT ON public.task_comment_mentions
 FOR EACH ROW EXECUTE FUNCTION public.emit_comment_mention();

DROP POLICY "Users can read comments for accessible tasks" ON public.task_comments;
DROP POLICY "Users can create comments for accessible tasks" ON public.task_comments;
DROP POLICY "Users can update own comments" ON public.task_comments;
CREATE POLICY comments_read ON public.task_comments FOR SELECT TO authenticated
 USING(public.can_read_task_comment(id));
CREATE POLICY comments_create ON public.task_comments FOR INSERT TO authenticated
 WITH CHECK(user_id=auth.uid() AND public.has_permission('comment.create') AND public.can_access_task(task_id)
  AND (NOT is_internal OR public.can_view_task_internal(task_id)));
DROP POLICY "Users can read mentions for accessible task comments" ON public.task_comment_mentions;
CREATE POLICY mentions_read ON public.task_comment_mentions FOR SELECT TO authenticated
 USING(public.can_read_task_comment(comment_id));
-- Immutable P2-01; edit/delete remain out of scope, including through direct Auth APIs.
REVOKE UPDATE,DELETE ON public.task_comments,public.task_comment_mentions FROM authenticated;
CREATE POLICY comment_activity_visibility ON public.task_activities AS RESTRICTIVE FOR SELECT TO authenticated
 USING(comment_id IS NULL OR public.can_read_task_comment(comment_id));
CREATE POLICY mention_notification_visibility ON public.notifications AS RESTRICTIVE FOR SELECT TO authenticated
 USING(reference_type IS DISTINCT FROM 'task_comment' OR EXISTS(SELECT 1 FROM public.task_comments c
  WHERE c.id::text=reference_id AND public.can_read_task_comment(c.id)));
