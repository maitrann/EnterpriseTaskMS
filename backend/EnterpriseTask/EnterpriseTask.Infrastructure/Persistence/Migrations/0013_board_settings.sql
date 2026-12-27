-- P3-05 board settings. Forward-only and additive: two tables, read and written only through the API.

-- Filters a person saved for the task page. "filters" holds address parameters the API has checked.
CREATE TABLE IF NOT EXISTS public.saved_task_views (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id uuid NOT NULL REFERENCES public.profiles(id) ON DELETE CASCADE,
  name varchar(60) NOT NULL CHECK (length(trim(name)) > 0),
  -- The name in lower case, made by the API: lower() depends on the database locale and may skip accented letters.
  name_key varchar(60) NOT NULL,
  filters jsonb NOT NULL CHECK (jsonb_typeof(filters) = 'object'),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_saved_task_views_user_name ON public.saved_task_views(user_id, name_key);

-- How many tasks a department wants in one column at a time. A warning, never a block.
-- Only columns with work under way: assigned (2), in progress (3), waiting for confirmation (4).
CREATE TABLE IF NOT EXISTS public.task_column_limits (
  department_id bigint NOT NULL REFERENCES public.departments(id) ON DELETE CASCADE,
  status_id bigint NOT NULL REFERENCES public.task_statuses(id) ON DELETE CASCADE CHECK (status_id IN (2, 3, 4)),
  max_tasks int NOT NULL CHECK (max_tasks BETWEEN 1 AND 500),
  updated_by uuid REFERENCES public.profiles(id) ON DELETE SET NULL,
  updated_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (department_id, status_id)
);

ALTER TABLE public.saved_task_views ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.task_column_limits ENABLE ROW LEVEL SECURITY;
DO $$
DECLARE client text;
BEGIN
  FOR client IN SELECT rolname FROM pg_roles WHERE rolname IN ('anon', 'authenticated') LOOP
    EXECUTE format('REVOKE ALL ON public.saved_task_views, public.task_column_limits FROM %I', client);
  END LOOP;
END $$;
