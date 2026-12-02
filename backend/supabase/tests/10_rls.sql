-- RLS / privilege tests. Plain SQL (no pgTAP needed): any failed assertion aborts with an error.
\set VERBOSITY terse
create schema test;
grant usage on schema test to anon, authenticated, service_role;

create function test.ok(cond boolean, msg text) returns void language plpgsql as $$
begin
  if cond is not true then raise exception 'FAIL: %', msg; end if;
  raise notice 'ok - %', msg;
end $$;

-- run a statement as the current role and require it to fail with the given SQLSTATE
create function test.denied(stmt text, expected_state text, msg text) returns void language plpgsql as $$
begin
  begin
    execute stmt;
  exception when others then
    if sqlstate = expected_state then raise notice 'ok - %', msg; return; end if;
    raise exception 'FAIL: % (expected %, got % %)', msg, expected_state, sqlstate, sqlerrm;
  end;
  raise exception 'FAIL: % (statement succeeded)', msg;
end $$;

create function test.count(stmt text) returns bigint language plpgsql as $$
declare n bigint;
begin execute 'select count(*) from (' || stmt || ') q' into n; return n; end $$;

grant execute on all functions in schema test to anon, authenticated, service_role;

-- ---------------------------------------------------------------- fixtures (as superuser)
insert into auth.users (id, email) values
  ('11111111-1111-1111-1111-111111111111', 'u1@example.test'),
  ('22222222-2222-2222-2222-222222222222', 'u2@example.test');

insert into public.rule_fact (id, area, topic, statement, source, confidence, review) values
  ('rf.trafikregler.cirkulationsplats.vajningsplikt','trafikregler','cirkulationsplats','{"sv":"a","en":"a"}','{"type":"TrF","ref":"3 kap. 22 §","url":"https://x"}','high','approved'),
  ('rf.trafikregler.cirkulationsplats.motsols','trafikregler','cirkulationsplats','{"sv":"b","en":"b"}','{"type":"TrF","ref":"3 kap. 13 §","url":"https://x"}','high','pending');

insert into public.item (id, kind, qtype, area, topic, fact_ids, spec, status) values
  ('aaaaaaaa-0000-0000-0000-000000000001','authored','mcq_single','trafikregler','cirkulationsplats','{rf.trafikregler.cirkulationsplats.vajningsplikt}','{"stem":{"sv":"?","en":"?"},"options":[]}','live'),
  ('aaaaaaaa-0000-0000-0000-000000000002','authored','mcq_single','trafikregler','cirkulationsplats','{rf.trafikregler.cirkulationsplats.vajningsplikt}','{"stem":{"sv":"draft","en":"draft"},"options":[]}','draft');
insert into public.item_key (item_id, correct_option, explanation) values
  ('aaaaaaaa-0000-0000-0000-000000000001', 1, '{"sv":"x","en":"x"}'),
  ('aaaaaaaa-0000-0000-0000-000000000002', 0, '{"sv":"x","en":"x"}');

insert into public.skill (user_id, topic) values
  ('11111111-1111-1111-1111-111111111111','cirkulationsplats'),
  ('22222222-2222-2222-2222-222222222222','cirkulationsplats');
insert into public.exam_attempt (id, user_id, mode, blueprint_id, seed) values
  ('bbbbbbbb-0000-0000-0000-000000000001','11111111-1111-1111-1111-111111111111','provlage','bp.provlage.v1',1),
  ('bbbbbbbb-0000-0000-0000-000000000002','22222222-2222-2222-2222-222222222222','provlage','bp.provlage.v1',2);
insert into public.response (attempt_id, idx, item_id, chosen, correct) values
  ('bbbbbbbb-0000-0000-0000-000000000001',0,'aaaaaaaa-0000-0000-0000-000000000001',1,true),
  ('bbbbbbbb-0000-0000-0000-000000000002',0,'aaaaaaaa-0000-0000-0000-000000000001',0,false);
insert into public.entitlement (user_id, product, source) values ('11111111-1111-1111-1111-111111111111','premium','manual');
insert into public.fact_schedule (user_id, fact_id) values ('11111111-1111-1111-1111-111111111111','rf.trafikregler.cirkulationsplats.vajningsplikt');
insert into public.audit_log (action) values ('fixture');

-- ---------------------------------------------------------------- structural checks
do $$
declare t text;
begin
  perform test.ok((select count(*) from pg_class c join pg_namespace n on n.oid = c.relnamespace
                   where n.nspname = 'public' and c.relkind = 'r' and not c.relrowsecurity) = 0,
                  'every table in public has RLS enabled');
  perform test.ok((select count(*) from public.profile) = 2, 'signup trigger created a profile per user');
  perform test.ok(not exists (select 1 from information_schema.role_table_grants
                              where table_schema = 'public' and table_name in ('item_key','audit_log')
                                and grantee in ('anon','authenticated')),
                  'clients have no grants on item_key / audit_log');
  perform test.ok(not exists (select 1 from information_schema.role_table_grants
                              where table_schema = 'public' and grantee = 'anon' and privilege_type <> 'SELECT'),
                  'anon has at most SELECT anywhere');
end $$;

-- ---------------------------------------------------------------- anon
do $$
begin
  set local role anon;
  perform test.ok(test.count('select 1 from public.rule_fact') = 1, 'anon sees only approved rule facts');
  perform test.denied('select 1 from public.item', '42501', 'anon cannot read items');
  perform test.denied('select 1 from public.profile', '42501', 'anon cannot read profiles');
  perform test.denied('select 1 from public.skill', '42501', 'anon cannot read skills');
end $$;

-- ---------------------------------------------------------------- authenticated user 1
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"11111111-1111-1111-1111-111111111111","role":"authenticated"}', true);
  set local role authenticated;

  -- profile
  perform test.ok(test.count('select 1 from public.profile') = 1, 'user sees only their own profile');
  update public.profile set display_name = 'Kirill' where user_id = auth.uid();
  perform test.ok((select display_name from public.profile) = 'Kirill', 'user can update own display_name');
  update public.profile set display_name = 'hacked' where user_id = '22222222-2222-2222-2222-222222222222';
  perform test.denied($q$update public.profile set user_id = '22222222-2222-2222-2222-222222222222'$q$, '42501', 'user cannot change profile.user_id (column grant)');
  perform test.denied($q$update public.profile set locale = 'not a locale'$q$, '23514', 'invalid locale rejected by constraint');

  -- content
  perform test.ok(test.count('select 1 from public.item') = 1, 'user sees only live items');
  perform test.ok(test.count('select 1 from public.item_public') = 1, 'item_public shows only live items');
  perform test.denied('select 1 from public.item_key', '42501', 'user cannot read answer keys');
  perform test.denied('select status from public.item', '42501', 'user cannot read item.status (column grant)');
  perform test.denied($q$insert into public.item (kind,qtype,area,topic,fact_ids,spec) values ('authored','mcq_single','fordon','dack','{x}','{}')$q$, '42501', 'user cannot insert items');
  perform test.denied($q$update public.rule_fact set review = 'approved'$q$, '42501', 'user cannot edit rule facts');
  perform test.ok(test.count('select 1 from public.rule_fact') = 1, 'user sees only approved rule facts');

  -- learning state: read-only for the client
  perform test.ok(test.count('select 1 from public.skill') = 1, 'user sees only own skill rows');
  perform test.denied($q$update public.skill set theta = 99$q$, '42501', 'user cannot write own rating');
  perform test.denied($q$insert into public.skill (user_id, topic) values (auth.uid(), 'x')$q$, '42501', 'user cannot insert skill rows');
  perform test.denied('delete from public.skill', '42501', 'user cannot delete skill rows');
  perform test.ok(test.count('select 1 from public.fact_schedule') = 1, 'user sees own spaced-repetition schedule');
  perform test.denied($q$update public.fact_schedule set interval_days = 999$q$, '42501', 'user cannot write own schedule');

  -- exams: read-only, only own
  perform test.ok(test.count('select 1 from public.exam_attempt') = 1, 'user sees only own exam attempts');
  perform test.ok(test.count('select 1 from public.response') = 1, 'user sees only own responses');
  perform test.denied($q$update public.exam_attempt set score = 65, passed = true$q$, '42501', 'user cannot forge exam score');
  perform test.denied($q$insert into public.exam_attempt (user_id,mode,blueprint_id,seed) values (auth.uid(),'provlage','bp',1)$q$, '42501', 'user cannot create exam attempts directly');
  perform test.denied($q$update public.response set correct = true$q$, '42501', 'user cannot forge responses');

  -- entitlements / audit / 3D
  perform test.ok(test.count('select 1 from public.entitlement') = 1, 'user sees own entitlement');
  perform test.denied($q$insert into public.entitlement (user_id,product,source) values (auth.uid(),'premium2','manual')$q$, '42501', 'user cannot grant themselves premium');
  perform test.denied($q$update public.entitlement set valid_until = 'infinity'$q$, '42501', 'user cannot extend entitlement');
  perform test.denied('select 1 from public.audit_log', '42501', 'user cannot read audit log');
  perform test.denied($q$insert into public.sim_run (user_id,track_id,track_version,report) values (auth.uid(),'t',1,'{}')$q$, '42501', 'user cannot insert sim runs directly');

  -- reports
  insert into public.content_report (item_id, message) values ('aaaaaaaa-0000-0000-0000-000000000001', 'looks wrong');
  perform test.ok((select user_id from public.content_report) = auth.uid(), 'report defaults to the caller as author');
  perform test.denied($q$insert into public.content_report (user_id, message) values ('22222222-2222-2222-2222-222222222222','spoof')$q$, '42501', 'user cannot file a report as someone else (RLS)');
  perform test.denied($q$insert into public.content_report (message) values ('x')$q$, '23514', 'too-short report rejected');

  -- review log: reviewers only
  perform test.ok(test.count('select 1 from public.review_log') = 0, 'non-reviewer sees no review log');
  perform test.denied($q$insert into public.review_log (item_id, reviewer, decision) values ('aaaaaaaa-0000-0000-0000-000000000001', auth.uid(), 'approve')$q$, '42501', 'non-reviewer cannot write review log');
end $$;

-- ---------------------------------------------------------------- user 2 cannot see user 1's data
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"22222222-2222-2222-2222-222222222222","role":"authenticated"}', true);
  set local role authenticated;
  perform test.ok((select display_name from public.profile) is distinct from 'hacked', 'update of another user''s profile had no effect');
  perform test.ok(test.count('select 1 from public.entitlement') = 0, 'user 2 sees no entitlement of user 1');
  perform test.ok(test.count('select 1 from public.content_report') = 0, 'user 2 sees no reports of user 1');
  perform test.ok((select count(*) from public.response where attempt_id = 'bbbbbbbb-0000-0000-0000-000000000001') = 0, 'user 2 cannot read user 1 responses');
end $$;

-- ---------------------------------------------------------------- reviewer
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"11111111-1111-1111-1111-111111111111","role":"authenticated","app_metadata":{"role":"reviewer"}}', true);
  set local role authenticated;
  insert into public.review_log (item_id, reviewer, decision, reason)
    values ('aaaaaaaa-0000-0000-0000-000000000001', auth.uid(), 'approve', 'checked against source');
  perform test.ok(test.count('select 1 from public.review_log') = 1, 'reviewer can write and read the review log');
  perform test.denied($q$insert into public.review_log (item_id, reviewer, decision) values ('aaaaaaaa-0000-0000-0000-000000000001','22222222-2222-2222-2222-222222222222','approve')$q$, '42501', 'reviewer cannot log a decision as someone else');
  perform test.denied('select 1 from public.item_key', '42501', 'reviewer still cannot read answer keys from the client');
end $$;

-- ---------------------------------------------------------------- service_role (Edge Functions)
do $$
begin
  set local role service_role;
  perform test.ok(test.count('select 1 from public.item_key') = 2, 'service_role can read answer keys');
  perform test.ok(test.count('select 1 from public.item') = 2, 'service_role sees all items incl. drafts');
  update public.exam_attempt set score = 60, counted = 65, passed = true where id = 'bbbbbbbb-0000-0000-0000-000000000001';
  update public.skill set theta = 0.5 where user_id = '11111111-1111-1111-1111-111111111111';
  insert into public.audit_log (action) values ('exam.submit');
  perform test.ok(true, 'service_role can score exams, update ratings and write the audit log');
end $$;

-- ---------------------------------------------------------------- constraints (as superuser)
do $$
begin
  perform test.denied($q$insert into public.item (kind,qtype,area,topic,fact_ids,spec) values ('authored','mcq_single','fordon','dack','{}','{}')$q$, '23514', 'item needs at least one rule fact');
  perform test.denied($q$insert into public.item (kind,qtype,area,topic,fact_ids,spec,difficulty) values ('authored','mcq_single','fordon','dack','{x}','{}','insane')$q$, '23514', 'invalid difficulty rejected');
  perform test.denied($q$insert into public.rule_fact (id,area,topic,statement,source,confidence) values ('bad id','fordon','dack','{}','{}','high')$q$, '23514', 'rule_fact id format enforced');
end $$;

-- ---------------------------------------------------------------- GDPR erasure
do $$
declare u uuid := '22222222-2222-2222-2222-222222222222';
begin
  delete from auth.users where id = u;
  perform test.ok((select count(*) from public.profile where user_id = u) = 0
              and (select count(*) from public.skill where user_id = u) = 0
              and (select count(*) from public.exam_attempt where user_id = u) = 0
              and (select count(*) from public.response r join public.exam_attempt a on a.id = r.attempt_id where a.user_id = u) = 0,
              'deleting a user cascades to profile, skills, attempts and responses');
  perform test.ok((select count(*) from public.profile where user_id = '11111111-1111-1111-1111-111111111111') = 1, 'other users are untouched by the erasure');
end $$;

\echo All RLS tests passed.
