-- Hardening after the first deployment to a real Supabase project (security advisor findings).
-- 1) handle_new_user() is a trigger function; it must not be callable through the REST API (/rpc) by anyone.
--    Postgres grants EXECUTE to PUBLIC by default, which `alter default privileges ... from anon, authenticated`
--    does not remove, so revoke it explicitly. The trigger keeps working (no EXECUTE check at fire time).
revoke all on function public.handle_new_user() from public, anon, authenticated;

-- 2) is_reviewer() runs inside RLS policies: pin its search_path (everything it uses is schema-qualified).
alter function public.is_reviewer() set search_path = '';
