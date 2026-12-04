-- Two-way messages (ADR-0012). Written as attacks, like 50_driving_schools.sql: everything runs as
-- `authenticated` through the real API, and the interesting assertions are the ones about who CANNOT read.
\set VERBOSITY terse

-- fresh cast, so this file does not depend on what 50_ left behind
insert into auth.users (id, email) values
  ('a1000000-0000-0000-0000-000000000001', 'lara.teacher@example.test'),
  ('a1000000-0000-0000-0000-000000000002', 'kollega@example.test'),
  ('a1000000-0000-0000-0000-000000000003', 'annan.skola@example.test'),
  ('b1000000-0000-0000-0000-000000000001', 'msg.elev1@example.test'),
  ('b1000000-0000-0000-0000-000000000002', 'msg.elev2@example.test');

create table test.mc (k text primary key, v text);
grant all on test.mc to anon, authenticated, service_role;

-- ---------------------------------------------------------------- a school, a learner, a thread
do $$
declare org uuid; org2 uuid; code text; r record;
begin
  perform test.be('a1000000-0000-0000-0000-000000000001'); set local role authenticated;
  org := public.org_create('Lundatrafikskolan');
  insert into test.mc values ('org', org::text);
  code := public.org_invite_create(org, 'learner');
  insert into test.mc values ('code', code);

  -- a rival school, to prove its staff cannot reach into this thread
  perform test.be('a1000000-0000-0000-0000-000000000003');
  org2 := public.org_create('Rivalen');
  insert into test.mc values ('org2', org2::text);
end $$;

-- before consent there is no thread at all
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org'); r record;
begin
  perform test.be('a1000000-0000-0000-0000-000000000001'); set local role authenticated;
  select * into r from public.message_send(org, 'b1000000-0000-0000-0000-000000000001', 'Hej!');
  perform test.ok(not r.ok and r.reason = 'no_thread', 'a teacher cannot message a learner who has not consented');
  reset role;   -- no client role may read this table; inspected as the schema owner, as in 50_driving_schools.sql
  perform test.ok((select count(*) from public.message) = 0, 'and nothing was written');
end $$;

do $$
declare r record;
begin
  perform test.be('b1000000-0000-0000-0000-000000000001'); set local role authenticated;
  select * into r from public.learner_redeem_invite((select v from test.mc where k = 'code'));
  perform test.ok(r.ok, 'the learner consents');
end $$;

-- ---------------------------------------------------------------- both directions, and read state
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; r record; n int;
begin
  perform test.be('a1000000-0000-0000-0000-000000000001'); set local role authenticated;
  select * into r from public.message_send(org, learner, 'Fokusera på väjningsplikt före nästa lektion.');
  perform test.ok(r.ok and r.message_id is not null, 'the teacher can now write');
  reset role;
  perform test.ok((select from_staff from public.message where id = r.message_id), 'and the message is marked as from staff');

  perform test.be(learner); set local role authenticated;
  select * into r from public.message_send(org, learner, 'Okej! Jag har svårt med cirkulationsplatser.');
  perform test.ok(r.ok, 'the learner can reply');
  reset role;
  perform test.ok(not (select from_staff from public.message where id = r.message_id), 'and that one is not from staff');
  perform test.be(learner); set local role authenticated;

  perform test.ok((select count(*) from public.message_thread(org, learner)) = 2, 'both see the same two messages');
  perform test.ok((select count(*) from public.message_thread(org, learner) where mine) = 1, 'and each knows which are theirs');

  -- marking read touches what you received, never what you sent
  n := public.message_mark_read(org, learner);
  perform test.ok(n = 1, 'the learner marks only the teacher''s message read');
  perform test.ok((select read_at is null from public.message_thread(org, learner) where not from_staff),
    'their own message stays unread until the teacher reads it');

  perform test.ok((select count(*) from public.message_unread()) = 0,
    'the learner now has nothing unread');
end $$;

do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
begin
  perform test.be('a1000000-0000-0000-0000-000000000001'); set local role authenticated;
  perform test.ok((select unread from public.message_unread() where org_id = org) = 1, 'the teacher sees one unread');
  perform public.message_mark_read(org, 'b1000000-0000-0000-0000-000000000001');
  perform test.ok((select count(*) from public.message_unread()) = 0, 'and after reading, nobody has unread messages');
end $$;

-- ---------------------------------------------------------------- who cannot read it
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        org2 uuid := (select v::uuid from test.mc where k = 'org2');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; ok boolean;
begin
  -- another learner at no school
  perform test.be('b1000000-0000-0000-0000-000000000002'); set local role authenticated;
  begin perform public.message_thread(org, learner); ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'another learner cannot read the thread');

  -- staff at a different school
  perform test.be('a1000000-0000-0000-0000-000000000003');
  begin perform public.message_thread(org, learner); ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'staff at another school cannot read it');
  begin perform public.message_thread(org2, learner); ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'nor by naming their own school and someone else''s learner');

  -- the table itself is unreachable whatever the role
  set local role authenticated;
  begin perform count(*) from public.message; ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'no client role can read the message table directly');
  set local role anon;
  begin perform count(*) from public.message; ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'and anon certainly cannot');
end $$;

do $$
declare ok boolean;
begin
  set local role anon;
  begin perform public.message_send((select v::uuid from test.mc where k = 'org'),
    'b1000000-0000-0000-0000-000000000001', 'hej'); ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'anon cannot call message_send at all');
end $$;

-- ---------------------------------------------------------------- what the filter does, and what it does not
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; r record; before bigint;
begin
  perform test.be(learner); set local role authenticated;
  select * into r from public.message_send(org, learner, '   ');
  perform test.ok(not r.ok and r.reason = 'rejected', 'an empty message is refused');
  select * into r from public.message_send(org, learner, repeat('a', 2001));
  perform test.ok(not r.ok, 'and one over the length cap');
  select * into r from public.message_send(org, learner, 'hej' || E'​' || 'san');
  perform test.ok(not r.ok and r.reason = 'rejected', 'invisible characters are refused, as in display names');
  select * into r from public.message_send(org, learner, E'rad ett\nrad två');
  perform test.ok(r.ok, 'but a newline is fine — people write in paragraphs');
  select * into r from public.message_send(org, learner, 'Åsa säger hej på övningskörningen');
  perform test.ok(r.ok, 'and Swedish letters pass in the C locale');
end $$;

do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; r record;
begin
  reset role;
  perform test.ok((select count(*) from public.banned_word) = 0,
    'the word list ships empty: an empty list is honest, a shipped one implies protection it cannot give');
  insert into public.banned_word (word) values ('fulord');

  perform test.be(learner); set local role authenticated;
  select * into r from public.message_send(org, learner, 'du är ett FULORD');
  perform test.ok(not r.ok and r.reason = 'rejected', 'a banned word is refused whatever the casing');
  perform test.ok(r.reason = 'rejected',
    'and the sender is not told which word tripped it — that would just teach them to evade it');
  select * into r from public.message_send(org, learner, 'f u l o r d');
  perform test.ok(r.ok, 'spacing walks straight past it, which is why the filter is a speed bump, not a guard');
  reset role;
  delete from public.banned_word where word = 'fulord';
end $$;

-- ---------------------------------------------------------------- rate limit
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; r record; i int; blocked int := 0;
begin
  perform test.be(learner); set local role authenticated;
  for i in 1..25 loop
    select * into r from public.message_send(org, learner, 'spam ' || i);
    if not r.ok and r.reason = 'too_many' then blocked := blocked + 1; end if;
  end loop;
  perform test.ok(blocked > 0, 'a flood is cut off');
  reset role;
  perform test.ok((select count(*) from public.message where author = learner
                    and created_at > now() - interval '1 minute') <= 20,
    'and the refusals did not roll back the rows that count them — the invite-limiter bug, not repeated');
end $$;

-- ---------------------------------------------------------------- reporting
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; mid bigint; ok boolean;
begin
  reset role;
  select id into mid from public.message where org_id = org and from_staff order by id limit 1;

  perform test.be(learner); set local role authenticated;
  perform test.ok(public.message_report_create(mid, 'harassment', 'Jag vill inte ha sådana meddelanden.'),
    'a learner can report a message on their own');
  perform test.ok(public.message_report_create(mid, 'harassment'), 'reporting twice is not an error');
  reset role;
  perform test.ok((select count(*) from public.message_report where message_id = mid) = 1, 'and files one report');
  perform test.be(learner); set local role authenticated;

  begin perform public.message_report_create(mid, 'because-i-said-so'); ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'the reason has to be one of the known ones');

  -- the school learns nothing about it
  set local role authenticated;
  begin perform count(*) from public.message_report; ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'no client role can read the reports — not even the reporter''s own school');
end $$;

-- ---------------------------------------------------------------- revocation deletes the thread
do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001'; ok boolean; had int;
begin
  perform test.be(learner); set local role authenticated;
  select count(*) into had from public.message_thread(org, learner);
  perform test.ok(had > 0, 'there is a thread to lose');

  perform public.learner_revoke(org);
  begin perform public.message_thread(org, learner); ok := false;
  exception when others then ok := true; end;
  perform test.ok(ok, 'after disconnecting, the thread cannot be opened');
end $$;

do $$
declare org uuid := (select v::uuid from test.mc where k = 'org');
        learner uuid := 'b1000000-0000-0000-0000-000000000001';
begin
  reset role;
  perform test.ok((select count(*) from public.message where org_id = org and learner_id = learner) = 0,
    'the messages are gone, not hidden — the learner was promised the shared chat disappears');
  perform test.ok((select count(*) from public.message_report) = 0, 'and the reports on them went with them');
  perform test.ok((select count(*) from public.access_log
                    where org_id = org and learner_id = learner and action = 'consent_revoked') = 1,
    'but the learner keeps the record that the link existed and when it ended');
end $$;

do $$
declare learner uuid := 'b1000000-0000-0000-0000-000000000001';
begin
  perform test.be(learner); set local role authenticated;
  perform test.ok((select count(*) from public.learner_links()) >= 1,
    'the link is still listed as revoked, so the learner can see their own history');
end $$;

-- ---------------------------------------------------------------- the operator can read it, and says so
do $$
begin
  perform test.ok(
    (select count(*) from pg_proc p join pg_namespace n on n.oid = p.pronamespace
      where n.nspname in ('public', 'private') and p.proname like '%message%'
        and p.proconfig is null) = 0,
    'every message function pins search_path');
end $$;

\echo 'All message tests passed.'
