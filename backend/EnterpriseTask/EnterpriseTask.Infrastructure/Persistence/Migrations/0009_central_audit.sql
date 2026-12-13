-- P2-03 central audit and timeline. Forward-only and additive.
--
-- Design: every writer (existing triggers from 0001/0006/0007/0008, explicit inserts in
-- commands, and the new triggers below) keeps inserting into public.audit_logs. A single
-- BEFORE INSERT trigger normalises each row: actor fallback, correlation id, client IP and
-- user agent (transaction-local settings set by the API), task/department scope columns,
-- a 365-day retention date and redaction of sensitive values. Because every insert runs in
-- the transaction of the business change, a rolled-back mutation leaves no audit row.

-- 1. Columns -----------------------------------------------------------------------------
ALTER TABLE public.audit_logs
  ADD COLUMN IF NOT EXISTS correlation_id uuid,
  ADD COLUMN IF NOT EXISTS task_id uuid,
  ADD COLUMN IF NOT EXISTS department_id bigint,
  ADD COLUMN IF NOT EXISTS related_department_id bigint,
  ADD COLUMN IF NOT EXISTS source text NOT NULL DEFAULT 'app',
  ADD COLUMN IF NOT EXISTS retain_until timestamptz;

CREATE INDEX IF NOT EXISTS idx_audit_logs_task_created ON public.audit_logs(task_id, created_at DESC) WHERE task_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_audit_logs_department_created ON public.audit_logs(department_id, created_at DESC) WHERE department_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_audit_logs_related_department ON public.audit_logs(related_department_id) WHERE related_department_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_audit_logs_correlation ON public.audit_logs(correlation_id) WHERE correlation_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_audit_logs_action_created ON public.audit_logs(action, created_at DESC);

-- 2. Redaction -----------------------------------------------------------------------------
-- Keys that are never stored, at any depth.
CREATE OR REPLACE FUNCTION public.audit_is_secret_key(p_key text) RETURNS boolean
LANGUAGE sql IMMUTABLE AS $$
  SELECT lower(p_key) ~ '(password|passwd|secret|token|hash|signature|storage_key|object_key|objectkey|storagekey|signed_url|signedurl|api_key|apikey|bytes|content_base64)'
$$;

-- Free text is replaced by its length so the change is visible but the content is not copied.
CREATE OR REPLACE FUNCTION public.audit_is_text_key(p_key text) RETURNS boolean
LANGUAGE sql IMMUTABLE AS $$
  SELECT lower(p_key) IN ('description','body','content','message','latest_message','note','reason','comment')
$$;

CREATE OR REPLACE FUNCTION public.audit_redact(p_value jsonb) RETURNS jsonb
LANGUAGE plpgsql IMMUTABLE AS $$
DECLARE result jsonb := '{}'::jsonb; k text; v jsonb;
BEGIN
  IF p_value IS NULL THEN RETURN NULL; END IF;
  IF jsonb_typeof(p_value) = 'array' THEN
    RETURN (SELECT coalesce(jsonb_agg(public.audit_redact(e)), '[]'::jsonb) FROM jsonb_array_elements(p_value) e);
  END IF;
  IF jsonb_typeof(p_value) <> 'object' THEN
    IF jsonb_typeof(p_value) = 'string' AND length(p_value #>> '{}') > 500 THEN
      RETURN to_jsonb(left(p_value #>> '{}', 500) || '…');
    END IF;
    RETURN p_value;
  END IF;
  FOR k, v IN SELECT * FROM jsonb_each(p_value) LOOP
    IF public.audit_is_secret_key(k) THEN
      CONTINUE;
    ELSIF public.audit_is_text_key(k) THEN
      result := result || jsonb_build_object(k || 'Length', CASE WHEN v IS NULL OR jsonb_typeof(v) = 'null' THEN 0 ELSE length(v #>> '{}') END);
    ELSE
      result := result || jsonb_build_object(k, public.audit_redact(v));
    END IF;
  END LOOP;
  RETURN result;
END $$;

-- Full-row snapshots (to_jsonb(NEW)) from older triggers are reduced to an allow-list.
CREATE OR REPLACE FUNCTION public.audit_allow_list(p_entity text, p_value jsonb) RETURNS jsonb
LANGUAGE plpgsql IMMUTABLE AS $$
DECLARE allowed text[];
BEGIN
  IF p_value IS NULL OR jsonb_typeof(p_value) <> 'object' THEN RETURN p_value; END IF;
  allowed := CASE p_entity
    WHEN 'task' THEN ARRAY['id','code','title','project_id','parent_task_id','task_type','department_id','status_id','priority_id',
      'urgency_level','security_level','is_confidential','reporter_id','created_by','start_date','due_date','progress',
      'estimated_hours','actual_hours','description','archived','archived_at',
      'status','priority','departmentId','projectId','dueDate','startDate','estimatedHours','securityLevel','isConfidential',
      'title','progress','autoSync','suggested','descriptionLength','userId','assignmentType','fromUserId','toUserId',
      'requestId','requestedDueDate','approved','reviewStatus','taskId']
    WHEN 'subtask' THEN ARRAY['id','task_id','title','status','done','progress','due_date','assignee_id','sort_order','completed_at']
    ELSE NULL END;
  IF allowed IS NULL THEN RETURN p_value; END IF;
  RETURN (SELECT coalesce(jsonb_object_agg(key, value), '{}'::jsonb) FROM jsonb_each(p_value) WHERE key = ANY(allowed));
END $$;

-- 3. Normalising trigger -------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.audit_setting(p_name text) RETURNS text
LANGUAGE sql STABLE AS $$ SELECT nullif(current_setting(p_name, true), '') $$;

CREATE OR REPLACE FUNCTION public.audit_try_uuid(p_text text) RETURNS uuid
LANGUAGE plpgsql IMMUTABLE AS $$
BEGIN
  RETURN p_text::uuid;
EXCEPTION WHEN others THEN
  RETURN NULL;
END $$;

CREATE OR REPLACE FUNCTION public.audit_try_bigint(p_text text) RETURNS bigint
LANGUAGE plpgsql IMMUTABLE AS $$
BEGIN
  RETURN p_text::bigint;
EXCEPTION WHEN others THEN
  RETURN NULL;
END $$;

CREATE OR REPLACE FUNCTION public.normalize_audit_log() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE ip text;
BEGIN
  NEW.actor_id := coalesce(NEW.actor_id, public.audit_try_uuid(public.audit_setting('request.jwt.claim.sub')));
  NEW.correlation_id := coalesce(NEW.correlation_id, public.audit_try_uuid(public.audit_setting('app.correlation_id')));
  IF NEW.ip_address IS NULL THEN
    ip := public.audit_setting('app.client_ip');
    IF ip IS NOT NULL THEN
      BEGIN NEW.ip_address := ip::inet; EXCEPTION WHEN others THEN NEW.ip_address := NULL; END;
    END IF;
  END IF;
  NEW.user_agent := left(coalesce(NEW.user_agent, public.audit_setting('app.user_agent')), 300);
  NEW.source := coalesce(public.audit_setting('app.audit_source'), NEW.source, 'app');

  -- Scope columns used by the timeline and by department-scoped readers.
  IF NEW.task_id IS NULL THEN
    NEW.task_id := CASE
      WHEN NEW.entity_name = 'task' THEN public.audit_try_uuid(NEW.entity_id)
      ELSE public.audit_try_uuid(coalesce(NEW.new_value ->> 'taskId', NEW.new_value ->> 'task_id',
                                          NEW.old_value ->> 'taskId', NEW.old_value ->> 'task_id'))
    END;
  END IF;
  IF NEW.department_id IS NULL THEN
    IF NEW.entity_name = 'department' THEN
      NEW.department_id := public.audit_try_bigint(NEW.entity_id);
    ELSIF NEW.task_id IS NOT NULL THEN
      SELECT t.department_id INTO NEW.department_id FROM public.tasks t WHERE t.id = NEW.task_id;
    END IF;
    NEW.department_id := coalesce(NEW.department_id,
      public.audit_try_bigint(coalesce(NEW.new_value ->> 'departmentId', NEW.old_value ->> 'departmentId')));
  END IF;
  NEW.related_department_id := coalesce(NEW.related_department_id,
    public.audit_try_bigint(coalesce(NEW.new_value ->> 'targetDepartmentId', NEW.old_value ->> 'targetDepartmentId')));

  NEW.old_value := public.audit_redact(public.audit_allow_list(NEW.entity_name, NEW.old_value));
  NEW.new_value := public.audit_redact(public.audit_allow_list(NEW.entity_name, NEW.new_value));
  -- now() is the transaction start, so several events of one transaction would share a timestamp
  -- and the timeline order would be arbitrary. clock_timestamp() keeps the real order.
  NEW.created_at := clock_timestamp();
  NEW.retain_until := coalesce(NEW.retain_until, NEW.created_at + interval '365 days');
  RETURN NEW;
END $$;

DROP TRIGGER IF EXISTS trg_audit_logs_normalize ON public.audit_logs;
CREATE TRIGGER trg_audit_logs_normalize BEFORE INSERT ON public.audit_logs
  FOR EACH ROW EXECUTE FUNCTION public.normalize_audit_log();

-- 4. Append-only ------------------------------------------------------------------------------
-- The only permitted change is the profiles(id) ON DELETE SET NULL cascade on actor_id.
CREATE OR REPLACE FUNCTION public.protect_audit_log() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE'
     AND NEW.actor_id IS NULL AND OLD.actor_id IS NOT NULL
     AND (to_jsonb(NEW) - 'actor_id') = (to_jsonb(OLD) - 'actor_id') THEN
    RETURN NEW;
  END IF;
  RAISE EXCEPTION 'audit_logs is append-only' USING ERRCODE = '42501';
END $$;

DROP TRIGGER IF EXISTS trg_audit_logs_append_only ON public.audit_logs;
CREATE TRIGGER trg_audit_logs_append_only BEFORE UPDATE OR DELETE ON public.audit_logs
  FOR EACH ROW EXECUTE FUNCTION public.protect_audit_log();

-- 5. Generic writer for application code and new triggers -------------------------------------
CREATE OR REPLACE FUNCTION public.write_audit(
  p_action text, p_entity_name text, p_entity_id text,
  p_old jsonb DEFAULT NULL, p_new jsonb DEFAULT NULL,
  p_task_id uuid DEFAULT NULL, p_department_id bigint DEFAULT NULL) RETURNS uuid
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE new_id uuid;
BEGIN
  INSERT INTO public.audit_logs(action, entity_name, entity_id, old_value, new_value, task_id, department_id)
  VALUES (p_action, p_entity_name, p_entity_id, p_old, p_new, p_task_id, p_department_id)
  RETURNING id INTO new_id;
  RETURN new_id;
END $$;

-- 6. Task field coverage ------------------------------------------------------------------------
-- Same events as before (created/status/due date/priority) plus general fields. Create no longer
-- stores the whole row: the allow-list in normalize_audit_log applies.
CREATE OR REPLACE FUNCTION public.audit_task_changes()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
DECLARE before_fields jsonb := '{}'::jsonb; after_fields jsonb := '{}'::jsonb;
BEGIN
  IF TG_OP = 'INSERT' THEN
    INSERT INTO public.audit_logs (actor_id, action, entity_name, entity_id, new_value)
    VALUES (auth.uid(), 'task.created', 'task', NEW.id::text, to_jsonb(NEW));
    RETURN NEW;
  END IF;

  IF TG_OP = 'UPDATE' THEN
    IF OLD.status_id IS DISTINCT FROM NEW.status_id THEN
      INSERT INTO public.audit_logs (actor_id, action, entity_name, entity_id, old_value, new_value)
      VALUES (auth.uid(), 'task.status_changed', 'task', NEW.id::text, jsonb_build_object('status_id', OLD.status_id), jsonb_build_object('status_id', NEW.status_id));
    END IF;

    IF OLD.due_date IS DISTINCT FROM NEW.due_date THEN
      INSERT INTO public.audit_logs (actor_id, action, entity_name, entity_id, old_value, new_value)
      VALUES (auth.uid(), 'task.due_date_changed', 'task', NEW.id::text, jsonb_build_object('due_date', OLD.due_date), jsonb_build_object('due_date', NEW.due_date));
    END IF;

    IF OLD.priority_id IS DISTINCT FROM NEW.priority_id THEN
      INSERT INTO public.audit_logs (actor_id, action, entity_name, entity_id, old_value, new_value)
      VALUES (auth.uid(), 'task.priority_changed', 'task', NEW.id::text, jsonb_build_object('priority_id', OLD.priority_id), jsonb_build_object('priority_id', NEW.priority_id));
    END IF;

    IF OLD.title IS DISTINCT FROM NEW.title THEN
      before_fields := before_fields || jsonb_build_object('title', OLD.title);
      after_fields := after_fields || jsonb_build_object('title', NEW.title);
    END IF;
    IF OLD.description IS DISTINCT FROM NEW.description THEN
      before_fields := before_fields || jsonb_build_object('description', OLD.description);
      after_fields := after_fields || jsonb_build_object('description', NEW.description);
    END IF;
    IF OLD.department_id IS DISTINCT FROM NEW.department_id THEN
      before_fields := before_fields || jsonb_build_object('department_id', OLD.department_id);
      after_fields := after_fields || jsonb_build_object('department_id', NEW.department_id);
    END IF;
    IF OLD.project_id IS DISTINCT FROM NEW.project_id THEN
      before_fields := before_fields || jsonb_build_object('project_id', OLD.project_id);
      after_fields := after_fields || jsonb_build_object('project_id', NEW.project_id);
    END IF;
    IF OLD.security_level IS DISTINCT FROM NEW.security_level OR OLD.is_confidential IS DISTINCT FROM NEW.is_confidential THEN
      before_fields := before_fields || jsonb_build_object('security_level', OLD.security_level, 'is_confidential', OLD.is_confidential);
      after_fields := after_fields || jsonb_build_object('security_level', NEW.security_level, 'is_confidential', NEW.is_confidential);
    END IF;
    IF OLD.estimated_hours IS DISTINCT FROM NEW.estimated_hours THEN
      before_fields := before_fields || jsonb_build_object('estimated_hours', OLD.estimated_hours);
      after_fields := after_fields || jsonb_build_object('estimated_hours', NEW.estimated_hours);
    END IF;
    IF OLD.start_date IS DISTINCT FROM NEW.start_date THEN
      before_fields := before_fields || jsonb_build_object('start_date', OLD.start_date);
      after_fields := after_fields || jsonb_build_object('start_date', NEW.start_date);
    END IF;
    IF after_fields <> '{}'::jsonb THEN
      INSERT INTO public.audit_logs (actor_id, action, entity_name, entity_id, old_value, new_value)
      VALUES (auth.uid(), 'task.updated', 'task', NEW.id::text, before_fields, after_fields);
    END IF;

    RETURN NEW;
  END IF;

  RETURN NEW;
END;
$$;

-- 7. Assignment coverage (assignee, co-assignee, watcher, transfer) --------------------------------
CREATE OR REPLACE FUNCTION public.audit_task_assignment() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE row_data public.task_assignments;
BEGIN
  row_data := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
  IF NOT EXISTS (SELECT 1 FROM public.tasks WHERE id = row_data.task_id) THEN RETURN NULL; END IF;
  INSERT INTO public.audit_logs(action, entity_name, entity_id, old_value, new_value, task_id)
  VALUES (CASE WHEN TG_OP = 'DELETE' THEN 'task.assignment_removed' ELSE 'task.assignment_added' END,
          'task', row_data.task_id::text,
          CASE WHEN TG_OP = 'DELETE' THEN jsonb_build_object('userId', OLD.user_id, 'assignmentType', OLD.assignment_type) END,
          CASE WHEN TG_OP = 'INSERT' THEN jsonb_build_object('userId', NEW.user_id, 'assignmentType', NEW.assignment_type) END,
          row_data.task_id);
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_task_assignments_audit ON public.task_assignments;
CREATE TRIGGER trg_task_assignments_audit AFTER INSERT OR DELETE ON public.task_assignments
  FOR EACH ROW EXECUTE FUNCTION public.audit_task_assignment();

-- 7b. Extension requests (request + review) ---------------------------------------------------------
CREATE OR REPLACE FUNCTION public.audit_task_extension() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  IF TG_OP = 'INSERT' THEN
    INSERT INTO public.audit_logs(actor_id, action, entity_name, entity_id, new_value, task_id)
    VALUES (coalesce(auth.uid(), NEW.requested_by_user_id), 'task.extension_requested', 'task_extension_request', NEW.id::text,
            jsonb_build_object('taskId', NEW.task_id, 'requestedDueDate', NEW.requested_due_date, 'reason', NEW.reason), NEW.task_id);
  ELSIF OLD.status IS DISTINCT FROM NEW.status THEN
    INSERT INTO public.audit_logs(actor_id, action, entity_name, entity_id, old_value, new_value, task_id)
    VALUES (coalesce(auth.uid(), NEW.reviewed_by_user_id), 'task.extension_reviewed', 'task_extension_request', NEW.id::text,
            jsonb_build_object('taskId', NEW.task_id, 'reviewStatus', OLD.status),
            jsonb_build_object('taskId', NEW.task_id, 'reviewStatus', NEW.status, 'note', NEW.review_note), NEW.task_id);
  END IF;
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_task_extension_audit ON public.task_extension_requests;
CREATE TRIGGER trg_task_extension_audit AFTER INSERT OR UPDATE ON public.task_extension_requests
  FOR EACH ROW EXECUTE FUNCTION public.audit_task_extension();

-- 7c. User lock/unlock, role and department-scope grants (critical RBAC changes) ---------------------
CREATE OR REPLACE FUNCTION public.audit_profile_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  IF OLD.is_active IS DISTINCT FROM NEW.is_active THEN
    INSERT INTO public.audit_logs(action, entity_name, entity_id, old_value, new_value, department_id)
    VALUES (CASE WHEN NEW.is_active THEN 'user.unlocked' ELSE 'user.locked' END, 'user', NEW.id::text,
            jsonb_build_object('isActive', OLD.is_active), jsonb_build_object('isActive', NEW.is_active), NEW.department_id);
  END IF;
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_profiles_active_audit ON public.profiles;
CREATE TRIGGER trg_profiles_active_audit AFTER UPDATE OF is_active ON public.profiles
  FOR EACH ROW EXECUTE FUNCTION public.audit_profile_active();

CREATE OR REPLACE FUNCTION public.audit_user_role() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE r public.user_roles; role_code text;
BEGIN
  r := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
  SELECT code INTO role_code FROM public.roles WHERE id = r.role_id;
  INSERT INTO public.audit_logs(action, entity_name, entity_id, new_value, department_id)
  VALUES (CASE WHEN TG_OP = 'DELETE' THEN 'user.role_removed' ELSE 'user.role_assigned' END, 'user', r.user_id::text,
          jsonb_build_object('roleId', r.role_id, 'roleCode', role_code),
          (SELECT p.department_id FROM public.profiles p WHERE p.id = r.user_id));
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_user_roles_audit ON public.user_roles;
CREATE TRIGGER trg_user_roles_audit AFTER INSERT OR DELETE ON public.user_roles
  FOR EACH ROW EXECUTE FUNCTION public.audit_user_role();

CREATE OR REPLACE FUNCTION public.audit_user_department_scope() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE s public.user_department_scopes;
BEGIN
  s := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
  INSERT INTO public.audit_logs(action, entity_name, entity_id, new_value, department_id, related_department_id)
  VALUES (CASE WHEN TG_OP = 'DELETE' THEN 'user.scope_removed' ELSE 'user.scope_assigned' END, 'user', s.user_id::text,
          jsonb_build_object('scopeDepartmentId', s.department_id),
          (SELECT p.department_id FROM public.profiles p WHERE p.id = s.user_id), s.department_id);
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_user_department_scopes_audit ON public.user_department_scopes;
CREATE TRIGGER trg_user_department_scopes_audit AFTER INSERT OR DELETE ON public.user_department_scopes
  FOR EACH ROW EXECUTE FUNCTION public.audit_user_department_scope();

-- 7d. Inter-department requests and their messages ------------------------------------------------
CREATE OR REPLACE FUNCTION public.audit_inter_request() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
DECLARE before_fields jsonb := '{}'::jsonb; after_fields jsonb := '{}'::jsonb; act text;
BEGIN
  IF TG_OP = 'INSERT' THEN
    INSERT INTO public.audit_logs(actor_id, action, entity_name, entity_id, new_value, department_id, related_department_id)
    VALUES (coalesce(auth.uid(), NEW.requester_user_id), 'inter_request.created', 'inter_request', NEW.id::text,
            jsonb_build_object('code', NEW.code, 'type', NEW.type, 'title', NEW.title, 'priority', NEW.priority,
                               'status', NEW.status, 'dueDate', NEW.due_date, 'description', NEW.description),
            NEW.requester_department_id, NEW.target_department_id);
    RETURN NULL;
  END IF;
  IF OLD.status IS DISTINCT FROM NEW.status THEN
    before_fields := before_fields || jsonb_build_object('status', OLD.status);
    after_fields := after_fields || jsonb_build_object('status', NEW.status);
  END IF;
  IF OLD.owner_id IS DISTINCT FROM NEW.owner_id THEN
    before_fields := before_fields || jsonb_build_object('ownerId', OLD.owner_id);
    after_fields := after_fields || jsonb_build_object('ownerId', NEW.owner_id);
  END IF;
  IF OLD.title IS DISTINCT FROM NEW.title OR OLD.priority IS DISTINCT FROM NEW.priority OR OLD.due_date IS DISTINCT FROM NEW.due_date
     OR OLD.target_department_id IS DISTINCT FROM NEW.target_department_id THEN
    before_fields := before_fields || jsonb_build_object('title', OLD.title, 'priority', OLD.priority, 'dueDate', OLD.due_date, 'targetDepartmentId', OLD.target_department_id);
    after_fields := after_fields || jsonb_build_object('title', NEW.title, 'priority', NEW.priority, 'dueDate', NEW.due_date, 'targetDepartmentId', NEW.target_department_id);
  END IF;
  IF after_fields = '{}'::jsonb THEN RETURN NULL; END IF;  -- e.g. only latest_message/updated_at changed
  act := CASE
    WHEN OLD.owner_id IS DISTINCT FROM NEW.owner_id THEN 'inter_request.owner_assigned'
    WHEN NEW.status = 'closed' AND OLD.status IS DISTINCT FROM NEW.status THEN 'inter_request.closed'
    WHEN OLD.status IS DISTINCT FROM NEW.status THEN 'inter_request.status_changed'
    ELSE 'inter_request.updated' END;
  INSERT INTO public.audit_logs(action, entity_name, entity_id, old_value, new_value, department_id, related_department_id)
  VALUES (act, 'inter_request', NEW.id::text, before_fields, after_fields, NEW.requester_department_id, NEW.target_department_id);
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_inter_requests_audit ON public.inter_department_requests;
CREATE TRIGGER trg_inter_requests_audit AFTER INSERT OR UPDATE ON public.inter_department_requests
  FOR EACH ROW EXECUTE FUNCTION public.audit_inter_request();

CREATE OR REPLACE FUNCTION public.audit_inter_request_message() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, public AS $$
BEGIN
  INSERT INTO public.audit_logs(actor_id, action, entity_name, entity_id, new_value, department_id, related_department_id)
  SELECT coalesce(auth.uid(), NEW.author_user_id), 'inter_request.message_added', 'inter_request', NEW.request_id::text,
         jsonb_build_object('messageId', NEW.id, 'authorRole', NEW.author_role, 'body', NEW.body),
         r.requester_department_id, r.target_department_id
  FROM public.inter_department_requests r WHERE r.id = NEW.request_id;
  RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_inter_request_messages_audit ON public.inter_request_messages;
CREATE TRIGGER trg_inter_request_messages_audit AFTER INSERT ON public.inter_request_messages
  FOR EACH ROW EXECUTE FUNCTION public.audit_inter_request_message();

-- 8. Read access ----------------------------------------------------------------------------------
-- Departments an actor may read audit rows for: admin = all (handled by callers), manager = own
-- profile department plus explicit department scopes. Mirrors the task list manager scope.
CREATE OR REPLACE FUNCTION public.audit_manager_departments(p_actor uuid) RETURNS SETOF bigint
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, public AS $$
  SELECT p.department_id FROM public.profiles p
  WHERE p.id = p_actor AND p.department_id IS NOT NULL
    AND EXISTS (SELECT 1 FROM public.user_roles ur JOIN public.roles r ON r.id = ur.role_id
                WHERE ur.user_id = p_actor AND r.code = 'manager')
  UNION
  SELECT s.department_id FROM public.user_department_scopes s
  WHERE s.user_id = p_actor
    AND EXISTS (SELECT 1 FROM public.user_roles ur JOIN public.roles r ON r.id = ur.role_id
                WHERE ur.user_id = p_actor AND r.code = 'manager')
$$;

CREATE OR REPLACE FUNCTION public.can_read_audit_row_as(p_actor uuid, p_department bigint, p_related bigint) RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, public AS $$
  SELECT EXISTS (SELECT 1 FROM public.user_roles ur JOIN public.roles r ON r.id = ur.role_id
                 WHERE ur.user_id = p_actor AND r.code = 'admin')
      OR (p_department IS NOT NULL AND p_department IN (SELECT public.audit_manager_departments(p_actor)))
      OR (p_related IS NOT NULL AND p_related IN (SELECT public.audit_manager_departments(p_actor)))
$$;

DROP POLICY IF EXISTS "Admins and managers can read audit logs" ON public.audit_logs;
DROP POLICY IF EXISTS audit_logs_scoped_read ON public.audit_logs;
CREATE POLICY audit_logs_scoped_read ON public.audit_logs FOR SELECT TO authenticated
  USING (public.can_read_audit_row_as(auth.uid(), department_id, related_department_id));

-- 9. Backfill scope columns and retention on existing rows (metadata only). ---------------------
ALTER TABLE public.audit_logs DISABLE TRIGGER trg_audit_logs_append_only;
UPDATE public.audit_logs a SET
  task_id = coalesce(a.task_id, CASE WHEN a.entity_name = 'task' THEN public.audit_try_uuid(a.entity_id)
                                     ELSE public.audit_try_uuid(coalesce(a.new_value ->> 'taskId', a.new_value ->> 'task_id',
                                                                         a.old_value ->> 'taskId', a.old_value ->> 'task_id')) END),
  retain_until = coalesce(a.retain_until, a.created_at + interval '365 days'),
  source = 'backfill'
WHERE a.task_id IS NULL OR a.retain_until IS NULL;
UPDATE public.audit_logs a SET department_id = coalesce(
    CASE WHEN a.entity_name = 'department' THEN public.audit_try_bigint(a.entity_id) END,
    (SELECT t.department_id FROM public.tasks t WHERE t.id = a.task_id))
WHERE a.department_id IS NULL;
ALTER TABLE public.audit_logs ENABLE TRIGGER trg_audit_logs_append_only;
