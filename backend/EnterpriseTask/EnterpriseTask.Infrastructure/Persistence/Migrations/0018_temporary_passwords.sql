-- A password chosen by an administrator is only good for replacing it. Forward-only and additive.
-- Existing accounts keep working as before.
ALTER TABLE public.profiles ADD COLUMN IF NOT EXISTS must_change_password boolean NOT NULL DEFAULT false;
