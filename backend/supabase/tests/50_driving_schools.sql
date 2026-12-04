-- Driving-school links (ADR-0011). This is the first place one person's data is shown to another, so the
-- tests are written as attacks: everything below runs as `authenticated` through the real API surface.
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('a0000000-0000-0000-0000-000000000001', 'anna.teacher@example.test'),
  ('a0000000-0000-0000-0000-000000000002', 'bo.teacher@example.test'),
  ('b0000000-0000-0000-0000-000000000001', 'elev1@example.test'),
  ('b0000000-0000-0000-0000-000000000002', 'elev2@example.test'),
  ('c0000000-0000-0000-0000-000000000001', 'rival@example.test'),
  ('d0000000-0000-0000-0000-000000000001', 'elev3@example.test');

create function test.be(p uuid) returns void language plpgsql as $$
begin
  perform set_config('request.jwt.claims', json_build_object('sub', p, 'role', 'authenticated')::text, true);
end $$;

-- scratch pad so ids survive between the do-blocks below; the test roles need to reach it
create table test.sc (k text primary key, v text);
grant all on test.sc to anon, authenticated, service_role;
grant execute on function test.be(uuid) to anon, authenticated, service_role;

-- ---------------------------------------------------------------- a school, an invite, a consent
do $$
declare code text; org uuid; r record;
begin
  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  org := public.org_create('Trafikskolan Centrum');
  insert into test.sc values ('org', org::text);
  perform test.ok((select count(*) from public.org_mine()) = 1, 'the creator is staff at their new school');
  perform test.ok((select role from public.org_mine()) = 'owner', 'and is its owner');

  code := public.org_invite_create(org, 'learner');
  insert into test.sc values ('code', code);
  perform test.ok(code ~ '^[2-9A-HJ-NP-Z]{5}-[2-9A-HJ-NP-Z]{5}$', 'the code avoids characters that are read wrong');
  perform test.ok((select count(*) from public.org_invites(org)) = 1, 'the teacher can see the invite exists');
end $$;

-- inspected as the owner of the schema, because no client role may read this table at all
do $$
declare code text := (select v from test.sc where k = 'code');
begin
  set local role postgres;
  perform test.ok((select count(*) from public.org_invite i where i.code_hash = code) = 0,
                  'the code itself is nowhere in the table');
  perform test.ok((select count(*) from public.org_invite i where i.code_hash = private.code_hash(code)) = 1,
                  'only its hash is stored, so a copy of the database cannot be redeemed');
  perform test.ok((select count(*) from public.org_invite i where i.code_hash ~ '^[0-9a-f]{64}$') = 1,
                  'and the hash is a sha256 digest');
end $$;

do $$
declare org uuid := (select v::uuid from test.sc where k = 'org'); code text := (select v from test.sc where k = 'code');
begin
  perform test.be('b0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.ok((select r.ok from public.learner_redeem_invite(code) r), 'the code is accepted');
  perform test.ok((select count(*) from public.learner_links() where org_id = org and revoked_at is null) = 1,
                  'the learner now sees the school on their own list');
  perform test.ok(test.count($q$select 1 from public.access_log where action = 'consent_given'$q$) = 1,
                  'and the consent is in their access log');
  perform public.put_learner_summary('{"v":1,"readiness":0.64,"areas":{"trafikregler":0.72,"trafiksakerhet":0.51},"streak":3,"answered":412,"last_active":"2026-12-04","exams":[{"d":"2026-11-20","score":38,"passed":false}]}'::jsonb);
end $$;

-- ---------------------------------------------------------------- what the school may and may not see
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org'); r record;
begin
  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  select * into r from public.org_roster(org) limit 1;
  perform test.ok(r.learner_id = 'b0000000-0000-0000-0000-000000000001', 'the learner is on the class list');
  perform test.ok(r.readiness = 0.64 and r.streak = 3 and r.answered = 412, 'with the figures they published');

  select * into r from public.org_learner_detail(org, 'b0000000-0000-0000-0000-000000000001');
  perform test.ok(r.summary ->> 'readiness' = '0.64', 'and the detail view shows the summary');
  perform test.ok(not (r.summary ? 'srs') and not (r.summary ? 'seen') and not (r.summary ? 'thetas'),
                  'the summary carries no part of the learner document');
  perform test.ok(to_jsonb(r) ? 'display_name' and not (to_jsonb(r) ? 'email'),
                  'and no e-mail address: the school gets the name the learner chose, nothing more');

  perform public.org_note_create(org, 'b0000000-0000-0000-0000-000000000001', 'Fokusera på väjningsplikt.');
  perform public.org_assignment_create(org, 'b0000000-0000-0000-0000-000000000001', 'practice_area', 'trafiksakerhet');
end $$;

-- the learner can see exactly who looked, and read what was sent to them
do $$
begin
  perform test.be('b0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.ok(test.count($q$select 1 from public.access_log where action = 'detail_read'$q$) = 1,
                  'the learner can see that a teacher opened their profile');
  perform test.ok(test.count($q$select 1 from public.teacher_note$q$) = 1, 'and read the note sent to them');
  perform test.ok(test.count($q$select 1 from public.assignment$q$) = 1, 'and the assignment');
  perform test.denied($q$delete from public.access_log$q$, '42501', 'but nobody can erase the access log');
  perform test.denied($q$insert into public.teacher_note (org_id, learner_id, author, body)
                         values ((select v::uuid from test.sc where k = 'org'), auth.uid(), auth.uid(), 'x')$q$,
                      '42501', 'and a learner cannot forge a note from the school');
end $$;

-- ---------------------------------------------------------------- a school cannot help itself to a learner
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org');
begin
  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.denied(format($q$insert into public.learner_link (learner_id, org_id) values (%L, %L)$q$,
                             'b0000000-0000-0000-0000-000000000002', org),
                      '42501', 'staff cannot link a learner to their school directly');
  -- org, org_member and org_invite carry no grant at all; the rest are readable but row-filtered to the
  -- caller's own rows, so a teacher querying them directly learns nothing about a learner.
  perform test.denied($q$select * from public.org$q$, '42501', 'and cannot read the school table');
  perform test.denied($q$select * from public.org_member$q$, '42501', 'nor the membership table');
  perform test.denied($q$select * from public.org_invite$q$, '42501', 'nor the invite table');
  perform test.ok(test.count($q$select 1 from public.learner_link$q$) = 0, 'the link table shows them nothing');
  perform test.ok(test.count($q$select 1 from public.learner_summary$q$) = 0, 'nor does the summary table');
  perform test.ok(test.count($q$select 1 from public.teacher_note$q$) = 0, 'nor the notes they wrote themselves');
  perform test.ok(test.count($q$select 1 from public.access_log$q$) = 0, 'nor the access log');
  perform test.denied(format($q$select * from public.org_learner_detail(%L, %L)$q$, org, 'b0000000-0000-0000-0000-000000000002'),
                      '42501', 'and a learner who never consented is out of reach');
  perform test.denied(format($q$insert into public.org_member (org_id, user_id, role) values (%L, %L, 'owner')$q$,
                             org, 'c0000000-0000-0000-0000-000000000001'),
                      '42501', 'staff cannot add members by hand');
end $$;

-- ---------------------------------------------------------------- one school cannot read another's
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org'); other uuid;
begin
  perform test.be('a0000000-0000-0000-0000-000000000002'); set local role authenticated;
  other := public.org_create('Rivalskolan');
  perform test.denied(format($q$select * from public.org_roster(%L)$q$, org), '42501', 'another school cannot read this class list');
  perform test.denied(format($q$select * from public.org_learner_detail(%L, %L)$q$, org, 'b0000000-0000-0000-0000-000000000001'),
                      '42501', 'nor a learner in it');
  perform test.denied(format($q$select public.org_invite_create(%L)$q$, org), '42501', 'nor make invites for it');
  perform test.denied(format($q$select public.org_note_create(%L, %L, 'hej')$q$, org, 'b0000000-0000-0000-0000-000000000001'),
                      '42501', 'nor send its learners notes');
  perform test.ok((select count(*) from public.org_roster(other)) = 0, 'their own school starts empty');
end $$;

do $$
declare org uuid := (select v::uuid from test.sc where k = 'org');
begin
  perform test.be('c0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.denied(format($q$select * from public.org_roster(%L)$q$, org), '42501', 'a signed-in stranger cannot read a class list');
  perform test.ok((select count(*) from public.org_mine()) = 0, 'and belongs to no school');
  perform test.ok(test.count($q$select 1 from public.access_log$q$) = 0, 'and sees nobody else''s access log');
  perform test.ok(test.count($q$select 1 from public.teacher_note$q$) = 0, 'nor anybody else''s notes');
end $$;

-- ---------------------------------------------------------------- codes
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org'); used text := (select v from test.sc where k = 'code');
        fresh text; i int;
begin
  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  fresh := public.org_invite_create(org, 'learner', 14);
  insert into test.sc values ('fresh', fresh);

  perform test.be('b0000000-0000-0000-0000-000000000002'); set local role authenticated;
  perform test.ok((select r.reason from public.learner_redeem_invite(used) r) = 'bad_code', 'a code cannot be used twice');
  perform test.ok((select r.reason from public.learner_redeem_invite('AAAAA-AAAAA') r) = 'bad_code',
                  'a guessed code gives the very same answer, so real codes cannot be told apart');
  perform test.ok(test.count($q$select 1 from public.access_log where action = 'invite_failed'$q$) = 0,
                  'failed attempts are not shown to the person making them');
  for i in 1..8 loop perform public.learner_redeem_invite('ZZZZZ-ZZZZ' || i); end loop;
  perform test.ok((select r.reason from public.learner_redeem_invite(fresh) r) = 'rate_limited',
                  'after ten wrong guesses in an hour the attempts are cut off');
  perform test.ok((select count(*) from public.learner_links()) = 0,
                  'and the valid code that was blocked did not quietly link anything');
end $$;

-- an expired code is refused even though it was never used
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org'); old text;
begin
  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  old := public.org_invite_create(org, 'learner', 1);
  set local role postgres;
  update public.org_invite set expires_at = now() - interval '1 minute' where code_hash = private.code_hash(old);
  -- a learner who has not just burned through ten guesses, so this tests expiry and not the rate limit
  perform test.be('d0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.ok((select r.reason from public.learner_redeem_invite(old) r) = 'bad_code', 'an expired code is refused');
end $$;

-- only an owner may invite a colleague
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org'); staff_code text;
begin
  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  staff_code := public.org_invite_create(org, 'staff');
  perform test.be('a0000000-0000-0000-0000-000000000002'); set local role authenticated;
  perform test.ok((select r.ok from public.learner_redeem_invite(staff_code) r), 'a staff code is accepted');
  perform test.ok((select count(*) from public.org_mine() where org_id = org) = 1, 'a colleague can join with a staff code');
  perform test.ok((select role from public.org_mine() where org_id = org) = 'teacher', 'as a teacher, not an owner');
  perform test.denied(format($q$select public.org_invite_create(%L, 'staff')$q$, org), '42501',
                      'and a teacher cannot invite further staff');
  perform test.ok((select count(*) from public.org_roster(org)) = 1, 'but can see the class list');
end $$;

-- ---------------------------------------------------------------- revocation is immediate
do $$
declare org uuid := (select v::uuid from test.sc where k = 'org');
begin
  perform test.be('b0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform public.learner_revoke(org);
  perform test.ok((select revoked_at is not null from public.learner_links() where org_id = org), 'the learner can withdraw consent');

  perform test.be('a0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.ok((select count(*) from public.org_roster(org)) = 0, 'and drops off the class list at once');
  perform test.denied(format($q$select * from public.org_learner_detail(%L, %L)$q$, org, 'b0000000-0000-0000-0000-000000000001'),
                      '42501', 'with no further reads of their data');
  perform test.denied(format($q$select public.org_note_create(%L, %L, 'hej')$q$, org, 'b0000000-0000-0000-0000-000000000001'),
                      '42501', 'and nothing more can be sent to them');
end $$;

-- ---------------------------------------------------------------- the published summary
do $$
declare bad text[] := array[
          '{"v":1,"areas":{},"streak":0,"answered":0,"readiness":2}',          -- out of range
          '{"v":1,"areas":{},"streak":0,"answered":0,"email":"x@y.z"}',        -- unknown key
          '{"v":1,"areas":{"TRAFIK":0.5},"streak":0,"answered":0}',            -- bad area key
          '{"v":1,"areas":{"a":5},"streak":0,"answered":0}',                   -- area out of range
          '{"v":2,"areas":{},"streak":0,"answered":0}',                        -- unknown version
          '{"v":1,"areas":{},"streak":0,"answered":0,"last_active":"igår"}',   -- bad date
          '{"v":1,"areas":{},"streak":0,"answered":0,"exams":[{"d":"2026-11-20","score":99,"passed":true}]}'];
        b text;
begin
  perform test.be('b0000000-0000-0000-0000-000000000002'); set local role authenticated;
  foreach b in array bad loop
    perform test.denied(format($q$select public.put_learner_summary(%L::jsonb)$q$, b), '22023', 'summary refused: ' || left(b, 44));
  end loop;
  perform public.put_learner_summary('{"v":1,"areas":{},"streak":0,"answered":0}'::jsonb);
  perform test.ok(test.count($q$select 1 from public.learner_summary$q$) = 1, 'a learner sees only their own summary');
end $$;

-- ---------------------------------------------------------------- misc limits
do $$
begin
  perform test.be('c0000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform public.org_create('S1'); perform public.org_create('S2'); perform public.org_create('S3');
  perform test.denied($q$select public.org_create('S4')$q$, '53400', 'one account cannot create unlimited schools');
  perform test.denied($q$select public.org_create('x')$q$, '53400', 'and a too-short name is not a way around it');
  -- Postgres grants EXECUTE to PUBLIC by default, so every one of these must have been revoked explicitly
  perform test.ok(not has_function_privilege('anon', 'public.org_roster(uuid)', 'execute'), 'anon cannot read a class list');
  perform test.ok(not has_function_privilege('anon', 'public.learner_redeem_invite(text)', 'execute'), 'anon cannot redeem a code');
  perform test.ok(not has_function_privilege('anon', 'public.org_create(text)', 'execute'), 'anon cannot create a school');
  perform test.ok(not has_function_privilege('anon', 'public.org_learner_detail(uuid, uuid)', 'execute'), 'anon cannot open a learner');
  perform test.ok(not has_function_privilege('anon', 'public.put_learner_summary(jsonb)', 'execute'), 'anon cannot publish a summary');
  perform test.ok(not has_function_privilege('authenticated', 'private.may_see(uuid, uuid)', 'execute'),
                  'the authorisation helper is not callable from the API');
  perform test.ok(not has_function_privilege('authenticated', 'private.code_hash(text)', 'execute'),
                  'and neither is the code hasher');
end $$;

/* Every function we own pins its search_path. Not just the security-definer ones: the first version of this
   check only looked at those, and missed private.valid_display_name(), which runs inside a CHECK constraint
   as the caller. Supabase's own advisor found it. */
do $$
declare bad text;
begin
  set local role postgres;
  select string_agg(n.nspname || '.' || p.proname, ', ') into bad
  from pg_proc p join pg_namespace n on n.oid = p.pronamespace
  where n.nspname in ('public', 'private') and p.prokind = 'f'
    and not exists (select 1 from unnest(coalesce(p.proconfig, '{}')) c where c like 'search\_path=%');
  perform test.ok(bad is null, 'every function we own pins search_path (offenders: ' || coalesce(bad, 'none') || ')');
end $$;

/* RLS on with no policy and no grant is deliberate on org, org_member and org_invite: deny by default, so a
   grant added by mistake later still exposes nothing. Supabase's advisor reports it as INFO; this records
   that it is the intent, and fails if someone "fixes" it by opening the tables up. */
do $$
begin
  set local role postgres;
  perform test.ok((select bool_and(c.relrowsecurity) from pg_class c join pg_namespace n on n.oid = c.relnamespace
                   where n.nspname = 'public' and c.relname in ('org', 'org_member', 'org_invite')),
                  'the school tables have row level security on');
  perform test.ok((select count(*) from pg_policies where schemaname = 'public'
                   and tablename in ('org', 'org_member', 'org_invite')) = 0,
                  'and no policy, so nothing is readable even if a grant slips in');
  perform test.ok(not has_table_privilege('authenticated', 'public.org', 'select')
              and not has_table_privilege('authenticated', 'public.org_member', 'select')
              and not has_table_privilege('authenticated', 'public.org_invite', 'select'),
                  'and no grant either');
end $$;

\echo 'All driving-school tests passed.'
