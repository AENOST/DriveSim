-- Server-scored Provläge (migration 20261218000002, ADR-0013). Runs after 10_rls.sql and 50_driving_schools.sql
-- (re-uses test.ok / test.denied / test.count / test.be / test.sc) and after seed/bank.sql + seed/keys.sql.
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('ab000000-0000-0000-0000-000000000001', 'exam.taker@example.test'),
  ('ab000000-0000-0000-0000-000000000002', 'exam.other@example.test');

-- A draw with the blueprint's shape: the first `draws` items of every (area, difficulty) cell, by id.
create function test.draw() returns text[] language sql security definer set search_path = '' as $$
  select array_agg(item_id order by item_id) from (
    select m.item_id, row_number() over (partition by m.area, m.difficulty order by m.item_id) as k, c.draws
    from public.item_meta m join public.exam_cell c on c.area = m.area and c.difficulty = m.difficulty and c.blueprint_id = 'bp.provlage.v1'
  ) q where k <= draws
$$;
-- The key of one item and a wrong option for it. Test-only: reaches private.answer_key as the test owner.
create function test.key_of(p text) returns text language sql security definer set search_path = '' as $$
  select correct from private.answer_key where item_id = p $$;
create function test.wrong_of(p text) returns text language sql security definer set search_path = '' as $$
  select o from private.answer_key k, unnest(k.options) o where k.item_id = p and o <> k.correct order by o limit 1 $$;
grant execute on function test.draw(), test.key_of(text), test.wrong_of(text) to authenticated, anon, service_role;

-- ---------------------------------------------------------------- structural
do $$
begin
  set local role postgres;
  perform test.ok((select count(*) from private.answer_key) = (select count(*) from public.item_meta), 'every item in item_meta has a key');
  perform test.ok(cardinality(test.draw()) = (select total from public.blueprint_meta where blueprint_id = 'bp.provlage.v1'), 'the test draw has the blueprint''s size');
  perform test.ok((select minutes from public.blueprint_meta where blueprint_id = 'bp.provlage.v1') = 50, 'Provläge has 50 minutes');
  perform test.ok((select relrowsecurity from pg_class where oid = 'public.exam_session'::regclass), 'exam_session has RLS');
  perform test.ok((select relrowsecurity from pg_class where oid = 'public.exam_session_answer'::regclass), 'exam_session_answer has RLS');
  perform test.ok(not exists (select 1 from information_schema.role_table_grants where table_name = 'exam_session' and grantee in ('anon','authenticated') and privilege_type <> 'SELECT'),
                  'clients have SELECT only on exam_session');
  perform test.ok(not exists (select 1 from information_schema.role_table_grants where table_name = 'exam_session_answer' and grantee in ('anon','authenticated')),
                  'clients have no grant at all on exam_session_answer');
end $$;
do $$
declare r text;
begin
  foreach r in array array['anon', 'authenticated'] loop
    perform test.ok(not has_table_privilege(r, 'private.answer_key', 'select'), r || ' cannot read the answer keys');
    perform test.ok(not has_function_privilege(r, 'public.exam_start(text)', 'execute') = (r = 'anon'), r || (case when r = 'anon' then ' cannot' else ' can' end) || ' execute exam_start');
  end loop;
  foreach r in array array['public.exam_start(text)', 'public.exam_answer(uuid,text,text,int)', 'public.exam_finish(uuid)'] loop
    perform test.ok(not has_function_privilege('anon', r, 'execute'), 'anon cannot execute ' || r);
    perform test.ok(exists (select 1 from pg_proc p, unnest(p.proconfig) c where p.oid = r::regprocedure and c = 'search_path=""'), r || ' pins an empty search_path');
  end loop;
end $$;

-- ---------------------------------------------------------------- anon
do $$
begin
  set local role anon;
  perform test.denied($q$select public.exam_start('bp.provlage.v1')$q$, '42501', 'anon cannot start an exam');
  perform test.denied('select 1 from public.exam_session', '42501', 'anon cannot read exam sessions');
end $$;

-- ---------------------------------------------------------------- the server draws, with the blueprint's shape
do $$
declare r1 jsonb; r2 jsonb; i1 text[]; i2 text[]; bad int;
begin
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000002');
  perform test.denied($q$select public.exam_start('bp.nope')$q$, '22023', 'refuses: an unknown blueprint');
  perform test.denied($q$select public.exam_start(null)$q$, '22023', 'refuses: no blueprint');
  r1 := public.exam_start('bp.provlage.v1'); r2 := public.exam_start('bp.provlage.v1');
  insert into test.sc values ('draw1', r1 ->> 'items'), ('draw2', r2 ->> 'items');
  perform test.ok((r1 ->> 'session') is not null and (r1 ->> 'pass_mark')::int = 52 and (r1 ->> 'deadline') is not null, 'exam_start returns the session, its pass mark and deadline');
  set local role postgres;
  select array(select jsonb_array_elements_text(v::jsonb)) into i1 from test.sc where k = 'draw1';
  select array(select jsonb_array_elements_text(v::jsonb)) into i2 from test.sc where k = 'draw2';
  perform test.ok(cardinality(i1) = 65 and (select count(distinct x) from unnest(i1) x) = 65, 'the draw has 65 distinct items');
  select count(*) into bad from (
    select c.area, c.difficulty, c.draws, (select count(*) from unnest(i1) x join public.item_meta m on m.item_id = x
                                           where m.area = c.area and m.difficulty = c.difficulty) as n
    from public.exam_cell c where c.blueprint_id = 'bp.provlage.v1') q where q.n <> q.draws;
  perform test.ok(bad = 0, 'every (area, difficulty) cell holds exactly its planned number of items');
  perform test.ok(not exists (select 1 from unnest(i1) x where not exists (select 1 from private.answer_key k where k.item_id = x)), 'every drawn item has a key');
  perform test.ok(i1 <> i2, 'two draws differ (the client does not choose the items)');
  -- the sessions stored the same items they returned
  perform test.ok((select item_ids from public.exam_session where id = (r1 ->> 'session')::uuid) = i1, 'the session holds exactly the items it returned');
  delete from public.exam_session where user_id = 'ab000000-0000-0000-0000-000000000002';
end $$;

-- A test helper: start a session and return its items (as the client would receive them).
create function test.start() returns jsonb language sql as $$ select public.exam_start('bp.provlage.v1') $$;
grant execute on function test.start() to authenticated;

-- ---------------------------------------------------------------- a late answer never replaces a newer one
do $$
declare d text[]; sid uuid; r jsonb;
begin
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000002');
  r := test.start(); sid := (r ->> 'session')::uuid;
  d := array(select jsonb_array_elements_text(r -> 'items'));
  perform public.exam_answer(sid, d[1], test.key_of(d[1]), 7);
  perform public.exam_answer(sid, d[1], test.wrong_of(d[1]), 3);     -- arrives late: ignored
  perform public.exam_answer(sid, d[2], test.wrong_of(d[2]), 3);
  perform public.exam_answer(sid, d[2], test.key_of(d[2]), 7);       -- newer: counts
  perform public.exam_answer(sid, d[3], test.wrong_of(d[3]), 7);
  perform public.exam_answer(sid, d[3], test.key_of(d[3]));          -- a page from before the change: as before
  perform public.exam_answer(sid, d[3], test.wrong_of(d[3]), 6);     -- ... and it does not reset the order
  perform public.exam_answer(p_session => sid, p_item => d[4], p_option => test.key_of(d[4]));
  perform test.denied(format('select public.exam_answer(%L, %L, %L, -1)', sid, d[5], test.key_of(d[5])), '22023', 'refuses: a negative revision');
  perform test.ok((public.exam_finish(sid) ->> 'score')::int = 4, 'a late answer is ignored, a newer one and one without a number count');
  set local role postgres;
  delete from public.exam_session where user_id = 'ab000000-0000-0000-0000-000000000002';
end $$;

-- ---------------------------------------------------------------- one exam, answered 52 right: a pass
do $$
declare d text[]; sid uuid; res jsonb; res2 jsonb; i int;
begin
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000001');
  res := test.start(); sid := (res ->> 'session')::uuid;
  d := array(select jsonb_array_elements_text(res -> 'items'));
  insert into test.sc values ('pass_session', sid::text);
  perform test.ok(test.count('select 1 from public.exam_session') = 1, 'the learner sees their own session');
  perform test.ok((select deadline - started_at from public.exam_session where id = sid) = interval '51 minutes', 'deadline: 50 minutes and 1 of grace');
  perform test.ok((select finished_at is null and score is null from public.exam_session where id = sid), 'a new session has no score');
  perform test.denied('select 1 from public.exam_session_answer', '42501', 'answers are not readable by the client');
  perform test.denied($q$update public.exam_session set score = 65$q$, '42501', 'a client cannot write its own score');
  perform test.denied($q$insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, deadline) values (auth.uid(), 'x', array['a'], 0, now() + interval '1 hour')$q$, '42501', 'nor insert a session');

  -- first answer wrong, then changed to right: the last answer counts
  perform public.exam_answer(sid, d[1], test.wrong_of(d[1]));
  perform public.exam_answer(sid, d[1], test.key_of(d[1]));
  for i in 2..52 loop perform public.exam_answer(sid, d[i], test.key_of(d[i])); end loop;
  for i in 53..60 loop perform public.exam_answer(sid, d[i], test.wrong_of(d[i])); end loop;   -- 61..65 left blank

  perform test.denied(format('select public.exam_answer(%L, %L, %L)', sid, 'q.fordon.999', 'a'), '22023', 'refuses: an item not in the session');
  perform test.denied(format('select public.exam_answer(%L, %L, %L)', sid, d[2], 'z'), '22023', 'refuses: an option the item does not have');
  perform test.denied(format('select public.exam_answer(%L, %L, null)', sid, d[2]), '22023', 'refuses: no option');
  perform test.denied(format('select public.exam_answer(%L, %L, %L)', gen_random_uuid(), d[2], 'a'), 'P0002', 'refuses: an unknown session');

  res := public.exam_finish(sid);
  perform test.ok((res ->> 'score')::int = 52 and (res ->> 'total')::int = 65 and (res ->> 'passed')::boolean, 'scored on the server: 52 of 65 is a pass');
  perform test.ok((res ->> 'pass_mark')::int = 52, 'the pass mark is the blueprint''s');
  perform test.ok(jsonb_array_length(res -> 'review') = 65, 'the review covers every item');
  perform test.ok((res -> 'review' -> 0 ->> 'item') = d[1] and (res -> 'review' -> 0 ->> 'chosen') = test.key_of(d[1]), 'the review keeps the exam''s order and the last answer');
  perform test.ok((res -> 'review' -> 64 ->> 'chosen') is null and (res -> 'review' -> 64 ->> 'correct') is not null, 'a blank item shows no answer and its key');
  perform test.ok((select score = 52 and passed and finished_at is not null from public.exam_session where id = sid), 'the result is stored on the session');

  res2 := public.exam_finish(sid);
  perform test.ok(res2 ->> 'score' = res ->> 'score' and res2 ->> 'finished_at' = res ->> 'finished_at', 'finishing twice returns the stored result, no rescoring');
  perform test.denied(format('select public.exam_answer(%L, %L, %L)', sid, d[61], test.key_of(d[61])), '55000', 'refuses: an answer after finishing');
  perform test.ok((public.exam_finish(sid) ->> 'score')::int = 52, 'and the score did not move');
end $$;

-- ---------------------------------------------------------------- 51 right is a fail; the deadline holds
do $$
declare d text[]; sid uuid; res jsonb; i int;
begin
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000001');
  res := test.start(); sid := (res ->> 'session')::uuid;
  d := array(select jsonb_array_elements_text(res -> 'items'));
  for i in 1..51 loop perform public.exam_answer(sid, d[i], test.key_of(d[i])); end loop;
  insert into test.sc values ('late_session', sid::text);
  set local role postgres;
  update public.exam_session set started_at = now() - interval '52 minutes', deadline = now() - interval '1 minute' where id = sid;
  set local role authenticated;
  perform test.denied(format('select public.exam_answer(%L, %L, %L)', sid, d[52], test.key_of(d[52])), '55000', 'refuses: an answer after the deadline');
  res := public.exam_finish(sid);
  perform test.ok((res ->> 'score')::int = 51 and not (res ->> 'passed')::boolean, '51 of 65 is a fail, and a late finish still scores what was answered in time');
end $$;

-- ---------------------------------------------------------------- isolation
do $$
declare sid uuid := (select v from test.sc where k = 'pass_session')::uuid;
begin
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000002');
  perform test.ok(test.count('select 1 from public.exam_session') = 0, 'another learner sees none of these sessions');
  perform test.denied(format('select public.exam_finish(%L)', sid), 'P0002', 'another learner cannot finish (or read the review of) someone else''s session');
  perform test.denied(format('select public.exam_answer(%L, %L, %L)', sid, 'q.fordon.001', 'a'), 'P0002', 'nor answer in it');
end $$;

-- ---------------------------------------------------------------- rate limit: 30 starts per rolling hour
do $$
declare n int;
begin
  set local role postgres;
  insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, deadline)
    select 'ab000000-0000-0000-0000-000000000002', 'bp.provlage.v1', test.draw(), 52, now() + interval '51 minutes' from generate_series(1, 29);
  update public.exam_session set started_at = now() - interval '2 hours', deadline = now() - interval '1 hour'
    where user_id = 'ab000000-0000-0000-0000-000000000002' and id = (select id from public.exam_session where user_id = 'ab000000-0000-0000-0000-000000000002' limit 1);
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000002');
  perform public.exam_start('bp.provlage.v1');   -- 28 in the last hour + this one = 29
  perform public.exam_start('bp.provlage.v1');   -- 30
  perform test.denied($q$select public.exam_start('bp.provlage.v1')$q$, '53400', 'the 31st start within an hour is refused');
  set local role postgres;
  select count(*) into n from public.exam_session where user_id = 'ab000000-0000-0000-0000-000000000002';
  perform test.ok(n = 31, 'the refused start wrote nothing (29 seeded + 2)');
end $$;

-- ---------------------------------------------------------------- export and delete
do $$
declare exp jsonb;
begin
  set local role authenticated;
  perform test.be('ab000000-0000-0000-0000-000000000001');
  exp := public.account_export();
  perform test.ok(jsonb_array_length(exp -> 'exam_sessions') = 2, 'account_export carries both exam sessions');
  perform test.ok((select count(*) from jsonb_array_elements(exp -> 'exam_sessions') e, jsonb_object_keys(e -> 'answers')
                   where e ->> 'id' = (select v from test.sc where k = 'pass_session')) = 60, 'with the answers given (60 of 65 in the passed one)');
  perform public.account_delete();
  set local role postgres;
  perform test.ok(not exists (select 1 from public.exam_session where user_id = 'ab000000-0000-0000-0000-000000000001'), 'account_delete removes the sessions');
  perform test.ok(not exists (select 1 from public.exam_session_answer a where a.session_id = (select v from test.sc where k = 'pass_session')::uuid), 'and their answers');
  perform test.ok(exists (select 1 from public.exam_session where user_id = 'ab000000-0000-0000-0000-000000000002'), 'and leaves other learners alone');
end $$;
