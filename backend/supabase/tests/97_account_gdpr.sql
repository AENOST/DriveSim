-- GDPR export completeness (migration 20261219000002). Runs after 50_driving_schools.sql and 95_exam_sharing.sql.
-- The "no chat tables" case cannot be tested here (this suite has them); it is checked against a database built
-- from exactly the live migrations, see the PR and docs/agents/WORKPLAN.md.
\set VERBOSITY terse

insert into auth.users (id, email) values
  ('ad000000-0000-0000-0000-00000000000a', 'gdpr.teacher@example.test'),
  ('ad000000-0000-0000-0000-00000000000b', 'gdpr.learner@example.test');

do $$
declare org uuid;
begin
  set local role postgres;
  insert into public.org (name, created_by) values ('GDPR-skolan', 'ad000000-0000-0000-0000-00000000000a') returning id into org;
  insert into test.sc values ('gdpr_org', org::text);
  insert into public.org_member (org_id, user_id, role) values (org, 'ad000000-0000-0000-0000-00000000000a', 'owner');
  insert into public.learner_link (learner_id, org_id, consented_at, share_exams_at)
    values ('ad000000-0000-0000-0000-00000000000b', org, now() - interval '2 days', now() - interval '1 day');
  insert into public.teacher_note (org_id, learner_id, author, body) values (org, 'ad000000-0000-0000-0000-00000000000b', 'ad000000-0000-0000-0000-00000000000a', 'Öva väjningsplikt.');
  insert into public.assignment (org_id, learner_id, author, kind, area) values (org, 'ad000000-0000-0000-0000-00000000000b', 'ad000000-0000-0000-0000-00000000000a', 'practice_area', 'trafikregler');
end $$;

do $$
declare exp jsonb;
begin
  set local role authenticated;
  perform test.be('ad000000-0000-0000-0000-00000000000b');
  exp := public.account_export();
  perform test.ok(jsonb_array_length(exp -> 'notes_from_schools') = 1 and exp -> 'notes_from_schools' -> 0 ->> 'body' = 'Öva väjningsplikt.'
                  and exp -> 'notes_from_schools' -> 0 ->> 'school' = 'GDPR-skolan', 'export carries what a school wrote about the learner');
  perform test.ok(jsonb_array_length(exp -> 'assignments') = 1 and exp -> 'assignments' -> 0 ->> 'area' = 'trafikregler', 'export carries assignments from schools');
  perform test.ok((exp -> 'schools_linked' -> 0 ->> 'exam_results_shared_since') is not null, 'export carries the exam-sharing choice');
  perform test.ok(exp ? 'messages' and jsonb_typeof(exp -> 'messages') = 'array', 'messages is always an array (empty when there is no chat)');
  perform test.ok(exp ? 'sim_progress', 'sim_progress is always present (null when there is none)');

  -- the teacher's own export does not carry notes about learners (those are the learner's), only their school role
  perform test.be('ad000000-0000-0000-0000-00000000000a');
  exp := public.account_export();
  perform test.ok(jsonb_array_length(exp -> 'notes_from_schools') = 0 and jsonb_array_length(exp -> 'schools_staffed') = 1, 'a teacher''s export has their school, not notes about learners');
end $$;

do $$
begin
  set local role authenticated;
  perform test.be('ad000000-0000-0000-0000-00000000000b');
  perform public.account_delete();
  set local role postgres;
  perform test.ok(not exists (select 1 from public.teacher_note where learner_id = 'ad000000-0000-0000-0000-00000000000b')
                  and not exists (select 1 from public.assignment where learner_id = 'ad000000-0000-0000-0000-00000000000b')
                  and not exists (select 1 from public.learner_link where learner_id = 'ad000000-0000-0000-0000-00000000000b')
                  and not exists (select 1 from auth.users where id = 'ad000000-0000-0000-0000-00000000000b'), 'deleting the account removes the notes, assignments, link and the account');
  perform test.ok(exists (select 1 from public.org where id = (select v from test.sc where k = 'gdpr_org')::uuid), 'and leaves the school, which belongs to the teacher');
end $$;

do $$
begin
  perform test.ok(exists (select 1 from pg_proc p, unnest(p.proconfig) c where p.oid = 'public.account_delete()'::regprocedure and c = 'search_path=""')
              and exists (select 1 from pg_proc p, unnest(p.proconfig) c where p.oid = 'public.account_export()'::regprocedure and c = 'search_path=""'),
                  'both account functions still pin an empty search_path');
  perform test.ok(not has_function_privilege('anon', 'public.account_delete()', 'execute') and not has_function_privilege('anon', 'public.account_export()', 'execute'),
                  'anon still cannot call either');
  perform test.ok(not exists (select 1 from pg_proc where oid in ('public.account_delete()'::regprocedure, 'public.account_export()'::regprocedure)
                                and prosrc ~* '\mexecute\M'), 'no dynamic SQL: the chat guards are static');
end $$;
