-- Account deletion and data export (WORKPLAN S3). Written as the "Done when" in the workplan asks: the
-- no-leftover-row check loops over every table with a foreign key to auth.users(id), discovered from the
-- catalog rather than hand-listed, so a table added later fails this test until account_delete() is taught
-- about it.
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('e1000000-0000-0000-0000-000000000001', 'learner.solo@example.test'),
  ('e1000000-0000-0000-0000-000000000002', 'teacher.alone@example.test'),
  ('e1000000-0000-0000-0000-000000000003', 'teacher.busy@example.test'),
  ('e1000000-0000-0000-0000-000000000004', 'learner.linked@example.test');

-- ---------------------------------------------------------------- fixtures: a solo learner with real data
do $$
declare learner uuid := 'e1000000-0000-0000-0000-000000000001'; attempt uuid;
begin
  set local role authenticated;
  perform test.be(learner);
  perform public.put_learner('{"v":3,"thetas":{"dack":1.2},"attempts":{"dack":3},"srs":{},"last":{},"seen":[],"answered":3,"days":{}}'::jsonb, 0);
  insert into public.content_report (user_id, message) values (learner, 'this question seems wrong');

  set local role postgres;
  update public.profile set display_name = 'Solo Learner' where user_id = learner;
  insert into public.skill (user_id, topic, theta, n) values (learner, 'dack', 1.2, 3);
  insert into public.fact_schedule (user_id, fact_id, ease, interval_days)
    select learner, id, 2.1, 3 from public.rule_fact limit 1;
  insert into public.exposure (user_id, item_id, fact_id) select learner, id, fact_ids[1] from public.item limit 1;
  insert into public.exam_attempt (id, user_id, mode, blueprint_id, seed, submitted_at, score, counted, passed)
    values (gen_random_uuid(), learner, 'provlage', 'bp1', 42, now(), 55, 60, true) returning id into attempt;
  insert into public.response (attempt_id, idx, item_id, chosen, correct)
    select attempt, 0, id, 0, true from public.item limit 1;
  insert into public.sim_run (user_id, track_id, track_version, report) values (learner, 'track1', 1, '{}'::jsonb);
  insert into public.entitlement (user_id, product, source) values (learner, 'pro', 'manual');
end $$;

-- the export, taken before deletion, is checked against the tables it claims to summarise
do $$
declare learner uuid := 'e1000000-0000-0000-0000-000000000001'; exp jsonb;
begin
  set local role authenticated; perform test.be(learner);
  exp := public.account_export();
  perform test.ok(exp -> 'profile' ->> 'display_name' = 'Solo Learner', 'export carries the display name');
  perform test.ok((exp -> 'learner_state' -> 'state' ->> 'answered')::int = 3, 'export carries learner_state');
  perform test.ok(jsonb_array_length(exp -> 'skill') = 1, 'export carries skill rows');
  perform test.ok(jsonb_array_length(exp -> 'exam_attempts') = 1, 'export carries exam attempts');
  perform test.ok(jsonb_array_length(exp -> 'responses') = 1, 'export carries responses');
  perform test.ok(jsonb_array_length(exp -> 'sim_runs') = 1, 'export carries sim runs');
  perform test.ok(jsonb_array_length(exp -> 'entitlements') = 1, 'export carries entitlements');
  perform test.ok(jsonb_array_length(exp -> 'content_reports') = 1, 'export carries content reports');
end $$;

do $$
begin
  set local role anon;
  perform test.denied('select public.account_export()', '42501', 'anon has no execute grant on account_export');
end $$;

-- ---------------------------------------------------------------- deletion: the generic no-leftover check
create function test.owned_rows(p_uid uuid) returns bigint language plpgsql as $$
declare
  rec record; n bigint; total bigint := 0;
begin
  for rec in
    select distinct tc.table_schema, tc.table_name, kcu.column_name
    from information_schema.table_constraints tc
    join information_schema.key_column_usage kcu
      on kcu.constraint_name = tc.constraint_name and kcu.constraint_schema = tc.constraint_schema
    join information_schema.constraint_column_usage ccu
      on ccu.constraint_name = tc.constraint_name and ccu.constraint_schema = tc.constraint_schema
    where tc.constraint_type = 'FOREIGN KEY' and tc.table_schema = 'public'
      and ccu.table_schema = 'auth' and ccu.table_name = 'users'
  loop
    execute format('select count(*) from %I.%I where %I = $1', rec.table_schema, rec.table_name, rec.column_name)
      into n using p_uid;
    total := total + n;
  end loop;
  return total;
end $$;

do $$
declare learner uuid := 'e1000000-0000-0000-0000-000000000001';
begin
  set local role authenticated; perform test.be(learner);
  perform public.account_delete();

  set local role postgres;
  perform test.ok(not exists (select 1 from auth.users where id = learner), 'the auth.users row is gone');
  perform test.ok(test.owned_rows(learner) = 0,
    'no row anywhere references the deleted account (every FK to auth.users, discovered from the catalog)');
end $$;

-- ---------------------------------------------------------------- a sole owner's school goes with them
do $$
declare teacher uuid := 'e1000000-0000-0000-0000-000000000002'; org_id uuid;
begin
  set local role authenticated; perform test.be(teacher);
  org_id := public.org_create('Solo School');
  perform public.account_delete();
  set local role postgres;
  perform test.ok(not exists (select 1 from public.org where id = org_id), 'a school with nobody else attached is deleted with its sole owner');
  perform test.ok(not exists (select 1 from auth.users where id = teacher), 'the owner''s account is gone too');
end $$;

-- ---------------------------------------------------------------- a busy owner is refused, not silently obeyed
do $$
declare teacher uuid := 'e1000000-0000-0000-0000-000000000003'; learner uuid := 'e1000000-0000-0000-0000-000000000004';
        code text; org_id uuid; r record;
begin
  set local role authenticated; perform test.be(teacher);
  org_id := public.org_create('Busy School');
  code := public.org_invite_create(org_id, 'learner');

  perform test.be(learner);
  select * into r from public.learner_redeem_invite(code);
  perform test.ok(r.ok, 'the learner redeemed the invite');
  perform public.message_send(org_id, learner, 'Hej, jag har en fråga om väjningsplikt.');

  perform test.be(teacher);
  perform public.message_send(org_id, learner, 'Visst, vad undrar du?');
  perform public.org_note_create(org_id, learner, 'Repetera väjningsplikt.');
  perform public.org_assignment_create(org_id, learner, 'practice_area', 'vajning');

  perform test.denied('select public.account_delete()', '55000',
    'a school owner with a learner still attached cannot delete their account out from under them');

  set local role postgres;
  perform test.ok(exists (select 1 from public.org where id = org_id), 'the school is untouched by the refused delete');
  perform test.ok(exists (select 1 from auth.users where id = teacher), 'the teacher''s account is untouched');
end $$;

-- the learner disconnects by deleting their own account; the thread and the school-side rows about them
-- go the same way an explicit learner_revoke would send them
do $$
declare teacher uuid := 'e1000000-0000-0000-0000-000000000003'; learner uuid := 'e1000000-0000-0000-0000-000000000004';
begin
  set local role authenticated; perform test.be(learner);
  perform public.account_delete();

  set local role postgres;
  perform test.ok(test.owned_rows(learner) = 0, 'no row anywhere references the deleted learner');
  perform test.ok(exists (select 1 from auth.users where id = teacher), 'the teacher''s own account is untouched');
end $$;

-- now that nobody else is attached, the previously-busy owner can delete their own account too
do $$
declare teacher uuid := 'e1000000-0000-0000-0000-000000000003';
begin
  set local role authenticated; perform test.be(teacher);
  perform public.account_delete();
  set local role postgres;
  perform test.ok(not exists (select 1 from auth.users where id = teacher),
    'once no learner or staff is left attached, the former blocking owner can delete their own account');
end $$;

-- ---------------------------------------------------------------- hygiene
do $$
begin
  perform test.ok(
    (select count(*) from pg_proc p join pg_namespace n on n.oid = p.pronamespace
      where n.nspname in ('public', 'private') and p.proname in ('account_delete', 'account_export', 'blocking_org')
        and p.proconfig is null) = 0,
    'every account function pins search_path');
end $$;

\echo 'All account tests passed.'
