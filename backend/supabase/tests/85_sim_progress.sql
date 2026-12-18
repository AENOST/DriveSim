-- Driving-scenario progress (migration 20261218000001, ADR-0016 §4). Runs after 10_rls.sql and 50_driving_schools.sql
-- (re-uses test.ok / test.denied / test.count / test.be).
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('f1000000-0000-0000-0000-000000000001', 'driver.one@example.test'),
  ('f1000000-0000-0000-0000-000000000002', 'driver.two@example.test');

create function test.good_progress() returns jsonb language sql as $$
  select '{"v":1,"results":{"sc.trafikregler.korsningar":{"best":82,"passed":true,"attempts":3}}}'::jsonb
$$;
grant execute on function test.good_progress() to authenticated, anon, service_role;

-- ---------------------------------------------------------------- structural
do $$
begin
  perform test.ok((select relrowsecurity from pg_class where oid = 'public.sim_progress'::regclass), 'sim_progress has RLS enabled');
  perform test.ok(not exists (select 1 from information_schema.role_table_grants where table_name = 'sim_progress' and grantee in ('anon','authenticated') and privilege_type <> 'SELECT'),
                  'clients have SELECT only on sim_progress');
  perform test.ok(not has_function_privilege('anon', 'public.put_sim_progress(jsonb,int)', 'execute'), 'anon cannot execute put_sim_progress');
  perform test.ok(has_function_privilege('authenticated', 'public.put_sim_progress(jsonb,int)', 'execute'), 'authenticated can execute put_sim_progress');
  perform test.ok(not has_function_privilege('authenticated', 'private.validate_sim_progress(jsonb)', 'execute'), 'the validator is not callable by clients');
  perform test.ok(not has_function_privilege('anon', 'private.validate_sim_progress(jsonb)', 'execute'), 'nor by anon');
  perform test.ok(exists (select 1 from pg_proc p, unnest(p.proconfig) c where p.oid = 'public.put_sim_progress(jsonb,int)'::regprocedure and c = 'search_path=""'),
                  'put_sim_progress pins an empty search_path');
  perform test.ok(exists (select 1 from pg_proc p, unnest(p.proconfig) c where p.oid = 'private.validate_sim_progress(jsonb)'::regprocedure and c = 'search_path=""'),
                  'validate_sim_progress pins an empty search_path');
end $$;

-- ---------------------------------------------------------------- anon
do $$
begin
  set local role anon;
  perform test.denied($q$select public.put_sim_progress(test.good_progress(), 0)$q$, '42501', 'anon cannot write sim progress');
  perform test.denied('select 1 from public.sim_progress', '42501', 'anon cannot read sim progress');
end $$;

-- ---------------------------------------------------------------- driver one: create, update, conflict, validation
do $$
declare r int;
begin
  set local role authenticated;
  perform test.be('f1000000-0000-0000-0000-000000000001');

  perform test.ok(test.count('select 1 from public.sim_progress') = 0, 'no progress before the first drive');
  r := public.put_sim_progress(test.good_progress(), 0);
  perform test.ok(r = 1, 'first put creates revision 1');
  perform test.ok((select progress #>> '{results,sc.trafikregler.korsningar,best}' from public.sim_progress) = '82', 'reads back own progress');
  perform test.denied($q$select public.put_sim_progress(test.good_progress(), 0)$q$, '40001', 'creating twice is a conflict');
  r := public.put_sim_progress(jsonb_set(test.good_progress(), '{results,sc.trafikregler.korsningar,attempts}', '4'), 1);
  perform test.ok(r = 2, 'update with the right revision bumps to 2');
  perform test.denied($q$select public.put_sim_progress(test.good_progress(), 1)$q$, '40001', 'a stale revision is refused');
  perform test.denied($q$select public.put_sim_progress(test.good_progress(), -1)$q$, '22023', 'a negative revision is refused');
  perform test.ok(public.put_sim_progress('{"v":1,"results":{}}'::jsonb, 2) = 3, 'an empty results object is valid');

  -- the validator, one refusal per rule
  perform test.denied($q$select public.put_sim_progress('[]'::jsonb, 3)$q$, '22023', 'refuses: not an object');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{},"extra":1}'::jsonb, 3)$q$, '22023', 'refuses: an unknown key');
  perform test.denied($q$select public.put_sim_progress('{"v":2,"results":{}}'::jsonb, 3)$q$, '22023', 'refuses: version 2');
  perform test.denied($q$select public.put_sim_progress('{"v":"1","results":{}}'::jsonb, 3)$q$, '22023', 'refuses: version as a string');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":[]}'::jsonb, 3)$q$, '22023', 'refuses: results as an array');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"c1.rondell":{"best":1,"passed":true,"attempts":1}}}'::jsonb, 3)$q$, '22023', 'refuses: a course id, not a scenario id');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.Trafikregler.x":{"best":1,"passed":true,"attempts":1}}}'::jsonb, 3)$q$, '22023', 'refuses: upper case in the id');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.å":{"best":1,"passed":true,"attempts":1}}}'::jsonb, 3)$q$, '22023', 'refuses: non-ASCII in the id');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":101,"passed":true,"attempts":1}}}'::jsonb, 3)$q$, '22023', 'refuses: best over 100');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":50.5,"passed":true,"attempts":1}}}'::jsonb, 3)$q$, '22023', 'refuses: best not an integer');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":50,"passed":"true","attempts":1}}}'::jsonb, 3)$q$, '22023', 'refuses: passed as a string');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":50,"passed":true,"attempts":-1}}}'::jsonb, 3)$q$, '22023', 'refuses: negative attempts');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":50,"passed":true,"attempts":10001}}}'::jsonb, 3)$q$, '22023', 'refuses: attempts over 10000');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":50,"passed":true}}}'::jsonb, 3)$q$, '22023', 'refuses: a missing field');
  perform test.denied($q$select public.put_sim_progress('{"v":1,"results":{"sc.trafikregler.x":{"best":50,"passed":true,"attempts":1,"note":"x"}}}'::jsonb, 3)$q$, '22023', 'refuses: an extra field');
  perform test.denied($q$select public.put_sim_progress(jsonb_build_object('v', 1, 'results',
      (select jsonb_object_agg('sc.trafikregler.s' || g, '{"best":1,"passed":false,"attempts":1}'::jsonb) from generate_series(1, 101) g)), 3)$q$,
    '22023', 'refuses: more than 100 scenarios');
  perform test.ok((select rev from public.sim_progress) = 3, 'no refused write changed the row');
end $$;

-- ---------------------------------------------------------------- isolation: driver two sees and changes nothing of driver one
do $$
begin
  set local role authenticated;
  perform test.be('f1000000-0000-0000-0000-000000000002');
  perform test.ok(test.count('select 1 from public.sim_progress') = 0, 'driver two cannot see driver one''s progress');
  perform test.ok(public.put_sim_progress(test.good_progress(), 0) = 1, 'driver two gets their own row');
  perform test.denied($q$update public.sim_progress set rev = 99$q$, '42501', 'no direct UPDATE');
  perform test.denied($q$delete from public.sim_progress$q$, '42501', 'no direct DELETE');
  perform test.denied($q$insert into public.sim_progress (user_id, progress) values ('f1000000-0000-0000-0000-000000000001', '{}')$q$, '42501', 'no direct INSERT');
end $$;

-- ---------------------------------------------------------------- export and delete cover it
do $$
declare exp jsonb;
begin
  set local role authenticated;
  perform test.be('f1000000-0000-0000-0000-000000000002');
  exp := public.account_export();
  perform test.ok((exp #>> '{sim_progress,progress,results,sc.trafikregler.korsningar,best}') = '82', 'account_export carries sim_progress');
  perform public.account_delete();
  set local role postgres;
  perform test.ok(not exists (select 1 from public.sim_progress where user_id = 'f1000000-0000-0000-0000-000000000002'), 'account_delete removes sim_progress');
  perform test.ok(exists (select 1 from public.sim_progress where user_id = 'f1000000-0000-0000-0000-000000000001'), 'and leaves other drivers alone');
end $$;
