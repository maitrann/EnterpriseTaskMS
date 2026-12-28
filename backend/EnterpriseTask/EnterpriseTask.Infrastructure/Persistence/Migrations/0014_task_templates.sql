-- P3-06 task templates and recurring work. Forward-only and additive: two tables, read and written only through the API.

-- One template, with at most one schedule. "content" is the task to create, in the shape the API checks.
CREATE TABLE IF NOT EXISTS public.task_templates (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  department_id bigint NOT NULL REFERENCES public.departments(id) ON DELETE CASCADE,
  name varchar(100) NOT NULL CHECK (length(trim(name)) > 0),
  content jsonb NOT NULL CHECK (jsonb_typeof(content) = 'object'),
  repeat_kind varchar(10) CHECK (repeat_kind IN ('weekly', 'monthly')),
  -- Weekly: 1 = Monday to 7 = Sunday. Monthly: the day, or the last day of a shorter month.
  repeat_day int,
  -- Nothing is created for days before the schedule was set.
  repeat_since date,
  -- Whoever saved the template last. Scheduled tasks are created with this person's rights.
  saved_by uuid REFERENCES public.profiles(id) ON DELETE SET NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT chk_task_template_repeat CHECK (
    (repeat_kind IS NULL AND repeat_day IS NULL AND repeat_since IS NULL)
    OR (repeat_kind IS NOT NULL AND repeat_day IS NOT NULL AND repeat_since IS NOT NULL
        AND repeat_day BETWEEN 1 AND CASE repeat_kind WHEN 'weekly' THEN 7 ELSE 31 END))
);
CREATE INDEX IF NOT EXISTS idx_task_templates_department ON public.task_templates(department_id);

-- One row per scheduled day. The primary key is what stops a restart or a second instance from creating the task twice.
CREATE TABLE IF NOT EXISTS public.task_template_runs (
  template_id uuid NOT NULL REFERENCES public.task_templates(id) ON DELETE CASCADE,
  run_date date NOT NULL,
  task_id uuid REFERENCES public.tasks(id) ON DELETE SET NULL,
  failed boolean NOT NULL DEFAULT false,
  created_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (template_id, run_date)
);

ALTER TABLE public.task_templates ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.task_template_runs ENABLE ROW LEVEL SECURITY;
DO $$
DECLARE client text;
BEGIN
  FOR client IN SELECT rolname FROM pg_roles WHERE rolname IN ('anon', 'authenticated') LOOP
    EXECUTE format('REVOKE ALL ON public.task_templates, public.task_template_runs FROM %I', client);
  END LOOP;
END $$;
