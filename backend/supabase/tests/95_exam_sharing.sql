-- A school seeing server-marked Provläge results (migration 20261219000001). Runs after 50_driving_schools.sql
-- (test.ok / test.denied / test.count / test.be / test.sc) and 90_exam_session.sql.
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('ac000000-0000-0000-0000-00000000000a', 'teacher.share@example.test'),
  ('ac000000-0000-0000-0000-00000000000b', 'learner.share@example.test'),
  ('ac000000-0000-0000-0000-00000000000c', 'learner.other@example.test'),
  ('ac000000-0000-0000-0000-00000000000d', 'outsider@example.test');

do $$
declare org uuid; i int;
begin
  set local role postgres;
  insert into public.org (name, created_by) values ('Delningsskolan', 'ac000000-0000-0000-0000-00000000000a') returning id into org;
  insert into test.sc values ('share_org', org::text);
  insert into public.org_member (org_id, user_id, role) values (org, 'ac000000-0000-0000-0000-00000000000a', 'owner');
  insert into public.learner_link (learner_id, org_id, consented_at) values ('ac000000-0000-0000-0000-00000000000b', org, now() - interval '1 day');
  -- the learner: two finished sessions and one still running; the other learner (not linked): one finished
  insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, started_at, deadline, finished_at, score, total, passed) values
    ('ac000000-0000-0000-0000-00000000000b', 'bp.provlage.v1', array['q.fordon.001'], 52, now() - interval '3 hours', now() - interval '2 hours', now() - interval '150 minutes', 48, 65, false),
    ('ac000000-0000-0000-0000-00000000000b', 'bp.provlage.v1', array['q.fordon.001'], 52, now() - interval '2 hours', now() - interval '1 hour',  now() - interval '90 minutes',  55, 65, true),
    ('ac000000-0000-0000-0000-00000000000c', 'bp.provlage.v1', array['q.fordon.001'], 52, now() - interval '2 hours', now() - interval '1 hour',  now() - interval '90 minutes',  60, 65, true);
  insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, started_at, deadline) values
    ('ac000000-0000-0000-0000-00000000000b', 'bp.provlage.v1', array['q.fordon.001'], 52, now(), now() + interval '51 minutes');
end $$;

-- ---------------------------------------------------------------- structural
do $$
declare f text;
begin
  foreach f in array array['public.learner_set_exam_sharing(uuid,boolean)', 'public.org_learner_exams(uuid,uuid)'] loop
    perform test.ok(not has_function_privilege('anon', f, 'execute'), 'anon cannot execute ' || f);
    perform test.ok(has_function_privilege('authenticated', f, 'execute'), 'authenticated can execute ' || f);
    perform test.ok(exists (select 1 from pg_proc p, unnest(p.proconfig) c where p.oid = f::regprocedure and c = 'search_path=""'), f || ' pins an empty search_path');
  end loop;
end $$;

-- ---------------------------------------------------------------- linking alone shares nothing
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid; r jsonb;
begin
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000a');
  r := public.org_learner_exams(org, 'ac000000-0000-0000-0000-00000000000b');
  perform test.ok((r ->> 'shared')::boolean = false and jsonb_array_length(r -> 'results') = 0, 'a linked learner who has not turned sharing on shares no results');
  set local role postgres;
  perform test.ok(not exists (select 1 from public.access_log where action = 'exams_read'), 'and nothing was revealed, so nothing is logged as read');
end $$;

-- ---------------------------------------------------------------- who may turn it on
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid;
begin
  set local role anon;
  perform test.denied(format('select public.learner_set_exam_sharing(%L, true)', org), '42501', 'anon cannot turn sharing on');
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000c');
  perform test.denied(format('select public.learner_set_exam_sharing(%L, true)', org), 'P0002', 'a learner with no link to the school cannot');
  perform test.be('ac000000-0000-0000-0000-00000000000b');
  perform test.denied(format('select public.learner_set_exam_sharing(%L, null)', org), '22023', 'refuses: neither yes nor no');
  perform test.denied($q$update public.learner_link set share_exams_at = now()$q$, '42501', 'the learner cannot write the column directly');
end $$;

-- ---------------------------------------------------------------- sharing on: the school sees finished sessions only, newest first
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid; r jsonb;
begin
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000b');
  perform public.learner_set_exam_sharing(org, true);
  perform test.ok(test.count($q$select 1 from public.access_log where action = 'exam_sharing_on'$q$) = 1, 'turning it on is in the learner''s own log');

  perform test.be('ac000000-0000-0000-0000-00000000000a');
  r := public.org_learner_exams(org, 'ac000000-0000-0000-0000-00000000000b');
  perform test.ok((r ->> 'shared')::boolean and jsonb_array_length(r -> 'results') = 2, 'the school sees the two finished sessions, not the running one');
  perform test.ok((r -> 'results' -> 0 ->> 'score')::int = 55 and (r -> 'results' -> 1 ->> 'score')::int = 48, 'newest first');
  perform test.ok((select array_agg(k order by k collate "C") from jsonb_object_keys(r -> 'results' -> 0) k) = array['finished_at', 'pass_mark', 'passed', 'score', 'total'],
                  'only date, score, total, pass mark and pass/fail: no items, no answers, no session id');

  perform test.be('ac000000-0000-0000-0000-00000000000b');
  perform test.ok(test.count($q$select 1 from public.access_log where action = 'exams_read'$q$) = 1, 'the learner can see that the school read their results');
end $$;

-- ---------------------------------------------------------------- nobody else
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid;
begin
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000d');
  perform test.denied(format('select public.org_learner_exams(%L, %L)', org, 'ac000000-0000-0000-0000-00000000000b'), '42501', 'someone who is not staff sees nothing');
  perform test.be('ac000000-0000-0000-0000-00000000000a');
  perform test.denied(format('select public.org_learner_exams(%L, %L)', org, 'ac000000-0000-0000-0000-00000000000c'), '42501', 'staff see nothing of a learner who is not linked');
end $$;

-- ---------------------------------------------------------------- off again, and revoking ends it
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid; r jsonb;
begin
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000b');
  perform public.learner_set_exam_sharing(org, false);
  perform test.be('ac000000-0000-0000-0000-00000000000a');
  r := public.org_learner_exams(org, 'ac000000-0000-0000-0000-00000000000b');
  perform test.ok(not (r ->> 'shared')::boolean and jsonb_array_length(r -> 'results') = 0, 'turned off: the school sees nothing again');

  perform test.be('ac000000-0000-0000-0000-00000000000b');
  perform public.learner_set_exam_sharing(org, true);
  perform public.learner_revoke(org);
  perform test.denied(format('select public.learner_set_exam_sharing(%L, true)', org), 'P0002', 'a revoked link cannot share');
  perform test.be('ac000000-0000-0000-0000-00000000000a');
  perform test.denied(format('select public.org_learner_exams(%L, %L)', org, 'ac000000-0000-0000-0000-00000000000b'), '42501', 'revoking the link stops the school at once');
end $$;

-- re-linking later (what learner_redeem_invite does: revoked_at = null, consented_at = now()) must not revive the old choice
do $$
begin
  set local role postgres;
  update public.learner_link set revoked_at = null, consented_at = now()
   where learner_id = 'ac000000-0000-0000-0000-00000000000b' and org_id = (select v from test.sc where k = 'share_org')::uuid;
end $$;
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid; r jsonb;
begin
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000a');
  r := public.org_learner_exams(org, 'ac000000-0000-0000-0000-00000000000b');
  perform test.ok(not (r ->> 'shared')::boolean, 're-linking starts with sharing off: an old yes does not carry over');
end $$;

-- ---------------------------------------------------------------- at most 20
do $$
declare org uuid := (select v from test.sc where k = 'share_org')::uuid; r jsonb;
begin
  set local role postgres;
  insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, started_at, deadline, finished_at, score, total, passed)
    select 'ac000000-0000-0000-0000-00000000000b', 'bp.provlage.v1', array['q.fordon.001'], 52,
           now() - make_interval(days => g + 1), now() - make_interval(days => g + 1) + interval '51 minutes',
           now() - make_interval(days => g + 1) + interval '40 minutes', 50, 65, false
    from generate_series(1, 25) g;
  set local role authenticated;
  perform test.be('ac000000-0000-0000-0000-00000000000b');
  perform public.learner_set_exam_sharing(org, true);
  perform test.be('ac000000-0000-0000-0000-00000000000a');
  r := public.org_learner_exams(org, 'ac000000-0000-0000-0000-00000000000b');
  perform test.ok(jsonb_array_length(r -> 'results') = 20, 'the school sees at most the 20 most recent results');
end $$;
