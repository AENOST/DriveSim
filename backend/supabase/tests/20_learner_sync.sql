-- Learner-state sync tests (migration 20261203000001). Runs after 10_rls.sql (re-uses its test.* helpers).
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('33333333-3333-3333-3333-333333333333', 'u3@example.test'),
  ('44444444-4444-4444-4444-444444444444', 'u4@example.test');

create function test.good_state() returns jsonb language sql as $$
  select '{"v":2,"thetas":{"dack":0.5,"alkohol":-1.2},"attempts":{"dack":4,"alkohol":3},
           "srs":{"rf.fordon.dack.monsterdjup":{"ease":2.5,"interval":1,"reps":1,"due":1790000000000}},
           "last":{"rf.fordon.dack.monsterdjup":1789000000000},
           "seen":["q.fordon.001","q.miljo.002"],"answered":7}'::jsonb
$$;
grant execute on function test.good_state() to authenticated, anon, service_role;

-- ---------------------------------------------------------------- structural
do $$
begin
  perform test.ok((select relrowsecurity from pg_class where oid = 'public.learner_state'::regclass), 'learner_state has RLS enabled');
  perform test.ok(not exists (select 1 from information_schema.role_table_grants where table_name = 'learner_state' and grantee in ('anon','authenticated') and privilege_type <> 'SELECT'),
                  'clients have SELECT only on learner_state');
  perform test.ok(not has_function_privilege('anon', 'public.put_learner(jsonb,int)', 'execute'), 'anon cannot execute put_learner');
  perform test.ok(not has_function_privilege('anon', 'public.delete_learner()', 'execute'), 'anon cannot execute delete_learner');
  perform test.ok(has_function_privilege('authenticated', 'public.put_learner(jsonb,int)', 'execute'), 'authenticated can execute put_learner');
  perform test.ok(not has_function_privilege('authenticated', 'public.validate_learner_state(jsonb)', 'execute'), 'validator is not callable by clients directly');
end $$;

-- ---------------------------------------------------------------- anon
do $$
begin
  set local role anon;
  perform test.denied($q$select public.put_learner(test.good_state(), 0)$q$, '42501', 'anon cannot write learner state');
  perform test.denied('select 1 from public.learner_state', '42501', 'anon cannot read learner state');
end $$;

-- ---------------------------------------------------------------- user 3: create, update, conflict
do $$
declare r int;
begin
  perform set_config('request.jwt.claims', '{"sub":"33333333-3333-3333-3333-333333333333","role":"authenticated"}', true);
  set local role authenticated;

  perform test.ok(test.count('select 1 from public.learner_state') = 0, 'no state before the first sync');
  r := public.put_learner(test.good_state(), 0);
  perform test.ok(r = 1, 'first put creates revision 1');
  perform test.ok((select state -> 'answered' from public.learner_state) = '7', 'user reads back their own state');

  perform test.denied($q$select public.put_learner(test.good_state(), 0)$q$, '40001', 'creating twice is a conflict');
  r := public.put_learner(jsonb_set(test.good_state(), '{answered}', '8'), 1);
  perform test.ok(r = 2, 'update with the right revision bumps to 2');
  perform test.denied($q$select public.put_learner(test.good_state(), 1)$q$, '40001', 'stale revision is rejected (another device wrote first)');
  perform test.ok((select state ->> 'answered' from public.learner_state) = '8', 'a rejected write changed nothing');

  -- direct table writes are not possible
  perform test.denied($q$update public.learner_state set state = '{}'$q$, '42501', 'client cannot update the table directly');
  perform test.denied($q$insert into public.learner_state (user_id, state) values (auth.uid(), '{}')$q$, '42501', 'client cannot insert into the table directly');
  perform test.denied('delete from public.learner_state', '42501', 'client cannot delete from the table directly');
end $$;

-- ---------------------------------------------------------------- validation
do $$
declare g jsonb := test.good_state();
begin
  perform set_config('request.jwt.claims', '{"sub":"44444444-4444-4444-4444-444444444444","role":"authenticated"}', true);
  set local role authenticated;
  perform test.denied($q$select public.put_learner('[]'::jsonb, 0)$q$, '22023', 'array rejected');
  perform test.denied($q$select public.put_learner('"x"'::jsonb, 0)$q$, '22023', 'string rejected');
  perform test.denied($q$select public.put_learner(null, 0)$q$, '22023', 'null rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', g || '{"extra":1}'), '22023', 'unknown key rejected (no free storage)');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{v}', '1')), '22023', 'wrong version rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', g - 'srs'), '22023', 'missing section rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{thetas,dack}', '99')), '22023', 'theta out of range rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{thetas,dack}', '"high"')), '22023', 'non-numeric theta rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{thetas}', '{"Bad Topic":1}')), '22023', 'bad topic key rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{attempts,dack}', '-1')), '22023', 'negative attempts rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{attempts,dack}', '1.5')), '22023', 'fractional attempts rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{srs}', '{"not a fact":{"ease":2.5,"interval":1,"reps":1,"due":1}}')), '22023', 'bad fact id rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{srs,rf.fordon.dack.monsterdjup,ease}', '9')), '22023', 'ease out of range rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{srs,rf.fordon.dack.monsterdjup,interval}', '99999')), '22023', 'interval out of range rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{srs,rf.fordon.dack.monsterdjup}', '"x"')), '22023', 'non-object srs entry rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{last}', '{"rf.fordon.dack.monsterdjup":-5}')), '22023', 'negative timestamp rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{seen}', '["not a question id"]')), '22023', 'bad seen id rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{seen}', '"q.fordon.001"')), '22023', 'seen must be an array');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{answered}', '-1')), '22023', 'negative answered rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, -1)', g), '22023', 'negative revision rejected');
  perform test.denied(format('select public.put_learner(%L::jsonb, 0)', jsonb_set(g, '{seen}', (select jsonb_agg('q.fordon.' || lpad(i::text, 4, '0')) from generate_series(1, 5001) i))), '22023', 'more than 5000 seen items rejected');
  perform test.ok(test.count('select 1 from public.learner_state') = 0, 'no invalid document was stored');
  perform public.put_learner(g, 0);
  perform test.ok(test.count('select 1 from public.learner_state') = 1, 'a valid document is accepted');
end $$;

-- ---------------------------------------------------------------- isolation between users
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"44444444-4444-4444-4444-444444444444","role":"authenticated"}', true);
  set local role authenticated;
  perform test.ok(test.count('select 1 from public.learner_state') = 1, 'user 4 sees exactly one row (their own)');
  perform test.ok((select count(*) from public.learner_state where user_id = '33333333-3333-3333-3333-333333333333') = 0, 'user 4 cannot read user 3''s state');
  -- user 4 passing user 3's revision number cannot touch user 3's row: the function only ever uses auth.uid()
  perform public.put_learner(jsonb_set(test.good_state(), '{answered}', '99'), 1);
  perform set_config('request.jwt.claims', '{"sub":"33333333-3333-3333-3333-333333333333","role":"authenticated"}', true);
  perform test.ok((select state ->> 'answered' from public.learner_state) = '8', 'user 3''s state is untouched by user 4''s write');
end $$;

-- ---------------------------------------------------------------- delete my synced data
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"33333333-3333-3333-3333-333333333333","role":"authenticated"}', true);
  set local role authenticated;
  perform public.delete_learner();
  perform test.ok(test.count('select 1 from public.learner_state') = 0, 'delete_learner removes the caller''s state');
  perform set_config('request.jwt.claims', '{"sub":"44444444-4444-4444-4444-444444444444","role":"authenticated"}', true);
  perform test.ok(test.count('select 1 from public.learner_state') = 1, 'and leaves other users alone');
end $$;

-- ---------------------------------------------------------------- GDPR erasure cascades
do $$
begin
  delete from auth.users where id = '44444444-4444-4444-4444-444444444444';
  perform test.ok((select count(*) from public.learner_state where user_id = '44444444-4444-4444-4444-444444444444') = 0, 'deleting the account erases the synced state');
end $$;

\echo All learner-sync tests passed.
