-- Server-scored Provläge (ADR-0013, accepted 2026-12-18 with amendments). The server holds the answer keys and
-- computes a session's score and pass/fail itself; the client only proposes the draw and submits raw answers.
--
--   exam_start(blueprint, item_ids)   checks the draw has the blueprint's shape (count per area x difficulty cell,
--                                     no duplicates, known items), rate-limits, opens a session with a deadline
--   exam_answer(session, item, opt)   records or replaces one answer; refuses after the deadline, after finishing,
--                                     for an item not in the session or an option the item does not have
--   exam_finish(session)              scores from private.answer_key, stores the result, returns it with the
--                                     review; idempotent - a second call returns the stored result, no rescoring
--
-- Kirill's decision: Provläge requires sign-in and a network connection; there is no unscored fallback.
-- What this does not fix (ADR-0013): the web bundle still ships every item's key for practice mode, so a learner
-- can read a key before answering. What it closes is fabricating a session's score.

alter table public.blueprint_meta add column minutes int check (minutes is null or minutes between 1 and 240);

-- Answer keys, out of reach of every client: private schema, no grants. Filled by seed/keys.sql.
create table private.answer_key (
  item_id text primary key,
  options text[] not null check (cardinality(options) between 2 and 8),
  correct text not null,
  check (correct = any (options))
);
revoke all on private.answer_key from public, anon, authenticated;

create table public.exam_session (
  id           uuid primary key default gen_random_uuid(),
  user_id      uuid not null references auth.users on delete cascade,
  blueprint_id text not null,
  item_ids     text[] not null check (cardinality(item_ids) between 1 and 200),
  pass_mark    int  not null check (pass_mark >= 0),
  started_at   timestamptz not null default now(),
  deadline     timestamptz not null,
  finished_at  timestamptz,
  score        int,
  total        int,
  passed       boolean,
  check ((finished_at is null) = (score is null) and (score is null) = (total is null) and (total is null) = (passed is null)),
  check (score is null or score between 0 and total),
  check (deadline > started_at)
);
create index exam_session_user_idx on public.exam_session (user_id, started_at desc);
alter table public.exam_session enable row level security;
revoke all on public.exam_session from anon, authenticated;
grant select on public.exam_session to authenticated;
create policy exam_session_own on public.exam_session for select to authenticated using (user_id = auth.uid());

create table public.exam_session_answer (
  session_id  uuid not null references public.exam_session on delete cascade,
  item_id     text not null,
  option      text not null,
  answered_at timestamptz not null default now(),
  primary key (session_id, item_id)
);
alter table public.exam_session_answer enable row level security;
revoke all on public.exam_session_answer from anon, authenticated;

create function public.exam_start(p_blueprint text, p_item_ids text[]) returns uuid
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); v_total int; v_pass int; v_minutes int; sid uuid;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  select b.total, b.pass, b.minutes into v_total, v_pass, v_minutes from public.blueprint_meta b where b.blueprint_id = p_blueprint;
  if not found or v_minutes is null then raise exception 'unknown blueprint' using errcode = '22023'; end if;
  if p_item_ids is null or cardinality(p_item_ids) <> v_total then raise exception 'wrong number of items' using errcode = '22023'; end if;
  if exists (select 1 from unnest(p_item_ids) x where x is null) then raise exception 'null item' using errcode = '22023'; end if;
  if (select count(distinct x) from unnest(p_item_ids) x) <> v_total then raise exception 'duplicate items' using errcode = '22023'; end if;
  if exists (select 1 from unnest(p_item_ids) x
             where not exists (select 1 from public.item_meta m where m.item_id = x)
                or not exists (select 1 from private.answer_key k where k.item_id = x)) then
    raise exception 'unknown item' using errcode = '22023';
  end if;
  -- the draw has the blueprint's shape: exactly the planned number of items in every (area, difficulty) cell
  if exists (
       select 1
       from (select c.area, c.difficulty, c.draws from public.exam_cell c where c.blueprint_id = p_blueprint) c
       full join (select m.area, m.difficulty, count(*) as n
                  from unnest(p_item_ids) x join public.item_meta m on m.item_id = x group by m.area, m.difficulty) d
         on d.area = c.area and d.difficulty = c.difficulty
       where coalesce(c.draws, 0) <> coalesce(d.n, 0)) then
    raise exception 'not the blueprint''s draw' using errcode = '22023';
  end if;
  if (select count(*) from public.exam_session s where s.user_id = uid and s.started_at > now() - interval '1 hour') >= 30 then
    raise exception 'too many exams started' using errcode = '53400';
  end if;
  insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, deadline)
    values (uid, p_blueprint, p_item_ids, v_pass, now() + make_interval(mins => v_minutes + 1))
    returning id into sid;
  return sid;
end $$;

create function public.exam_answer(p_session uuid, p_item text, p_option text) returns void
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); s public.exam_session;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  -- someone else's session reads exactly like no session
  select * into s from public.exam_session es where es.id = p_session and es.user_id = uid for update;
  if not found then raise exception 'no such session' using errcode = 'P0002'; end if;
  if s.finished_at is not null then raise exception 'session already finished' using errcode = '55000'; end if;
  if now() > s.deadline then raise exception 'time is up' using errcode = '55000'; end if;
  if p_item is null or not (p_item = any (s.item_ids)) then raise exception 'item not in this session' using errcode = '22023'; end if;
  if p_option is null or not exists (select 1 from private.answer_key k where k.item_id = p_item and p_option = any (k.options)) then
    raise exception 'unknown option' using errcode = '22023';
  end if;
  insert into public.exam_session_answer (session_id, item_id, option) values (p_session, p_item, p_option)
    on conflict on constraint exam_session_answer_pkey do update set option = excluded.option, answered_at = now();
end $$;

create function public.exam_finish(p_session uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); s public.exam_session; v_score int;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  select * into s from public.exam_session es where es.id = p_session and es.user_id = uid for update;
  if not found then raise exception 'no such session' using errcode = 'P0002'; end if;
  if s.finished_at is null then
    -- an unanswered item counts as wrong, as in the real test
    select count(*) into v_score
      from unnest(s.item_ids) x
      join private.answer_key k on k.item_id = x
      join public.exam_session_answer a on a.session_id = s.id and a.item_id = x and a.option = k.correct;
    update public.exam_session
       set finished_at = now(), score = v_score, total = cardinality(s.item_ids), passed = v_score >= s.pass_mark
     where id = s.id
     returning * into s;
  end if;
  return jsonb_build_object(
    'session', s.id, 'score', s.score, 'total', s.total, 'pass_mark', s.pass_mark, 'passed', s.passed,
    'started_at', s.started_at, 'finished_at', s.finished_at,
    'review', (select coalesce(jsonb_agg(jsonb_build_object('item', u.x, 'chosen', a.option, 'correct', k.correct) order by u.o), '[]'::jsonb)
               from unnest(s.item_ids) with ordinality as u(x, o)
               left join private.answer_key k on k.item_id = u.x
               left join public.exam_session_answer a on a.session_id = s.id and a.item_id = u.x));
end $$;

revoke all on function public.exam_start(text, text[]), public.exam_answer(uuid, text, text), public.exam_finish(uuid) from public, anon;
grant execute on function public.exam_start(text, text[]), public.exam_answer(uuid, text, text), public.exam_finish(uuid) to authenticated;

-- account_delete() and account_export() learn about the new tables (tests/80_account.sql fails otherwise).
create or replace function public.account_delete() returns void
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid();
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  if private.blocking_org(uid) is not null then
    raise exception 'owns a school that other staff or learners are still attached to' using errcode = '55000';
  end if;

  -- learner <-> school: thread, reports, notes, assignments, consent, access history
  delete from public.message        where learner_id = uid or author = uid;
  delete from public.message_report where reporter = uid;
  delete from public.teacher_note   where learner_id = uid or author = uid;
  delete from public.assignment     where learner_id = uid or author = uid;
  delete from public.access_log     where learner_id = uid or actor = uid;
  delete from public.learner_link   where learner_id = uid;
  delete from public.org_invite     where created_by = uid or used_by = uid;
  delete from public.org_member     where user_id = uid;
  -- a school this account owned alone (blocking_org already proved nobody else is attached)
  delete from public.org where created_by = uid
     or id in (select org_id from public.org_member where user_id = uid and role = 'owner');

  -- learning state and history
  delete from public.learner_state  where user_id = uid;
  delete from public.sim_progress   where user_id = uid;
  delete from public.exam_session   where user_id = uid;   -- its answers go with it (on delete cascade)
  delete from public.response       where attempt_id in (select id from public.exam_attempt where user_id = uid);
  delete from public.exam_attempt   where user_id = uid;
  delete from public.exposure       where user_id = uid;
  delete from public.fact_schedule  where user_id = uid;
  delete from public.skill          where user_id = uid;
  delete from public.sim_run        where user_id = uid;
  delete from public.entitlement    where user_id = uid;
  delete from public.content_report where user_id = uid;
  delete from public.review_log     where reviewer = uid;
  delete from public.profile        where user_id = uid;

  insert into public.audit_log (actor, action) values (uid, 'account_deleted');

  -- the account itself. Rows elsewhere left on purpose by ON DELETE SET NULL (e.g. a message's `author`,
  -- so a thread the other party keeps is not itself erased) are untouched by this and remain anonymous.
  delete from auth.users where id = uid;
end $$;

/* Everything stored about the caller, as one JSON document. Every field here is checked against the table
 * it came from in tests/80_account.sql, so the export cannot silently drift from what account_delete()
 * actually removes. */
create or replace function public.account_export() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); result jsonb;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;

  select jsonb_build_object(
    'exported_at', now(),
    'profile', (select to_jsonb(p) - 'user_id' from public.profile p where p.user_id = uid),
    'learner_state', (select jsonb_build_object('rev', rev, 'state', state, 'updated_at', updated_at)
                       from public.learner_state where user_id = uid),
    'sim_progress', (select jsonb_build_object('rev', rev, 'progress', progress, 'updated_at', updated_at)
                      from public.sim_progress where user_id = uid),
    'exam_sessions', (select coalesce(jsonb_agg(jsonb_build_object(
                         'id', es.id, 'blueprint', es.blueprint_id, 'items', to_jsonb(es.item_ids),
                         'started_at', es.started_at, 'deadline', es.deadline, 'finished_at', es.finished_at,
                         'score', es.score, 'total', es.total, 'pass_mark', es.pass_mark, 'passed', es.passed,
                         'answers', (select coalesce(jsonb_object_agg(a.item_id, a.option), '{}'::jsonb)
                                     from public.exam_session_answer a where a.session_id = es.id)
                       ) order by es.started_at), '[]'::jsonb)
                      from public.exam_session es where es.user_id = uid),
    'readiness_summary', private.summary_of(uid),
    'skill', (select coalesce(jsonb_agg(to_jsonb(s) - 'user_id'), '[]'::jsonb)
              from public.skill s where s.user_id = uid),
    'fact_schedule', (select coalesce(jsonb_agg(to_jsonb(f) - 'user_id'), '[]'::jsonb)
                       from public.fact_schedule f where f.user_id = uid),
    'exam_attempts', (select coalesce(jsonb_agg(to_jsonb(a) - 'user_id' order by a.started_at), '[]'::jsonb)
                       from public.exam_attempt a where a.user_id = uid),
    'responses', (select coalesce(jsonb_agg(to_jsonb(r) order by r.attempt_id, r.idx), '[]'::jsonb)
                  from public.response r join public.exam_attempt a on a.id = r.attempt_id where a.user_id = uid),
    'sim_runs', (select coalesce(jsonb_agg(to_jsonb(sr) - 'user_id' order by sr.created_at), '[]'::jsonb)
                 from public.sim_run sr where sr.user_id = uid),
    'entitlements', (select coalesce(jsonb_agg(to_jsonb(e) - 'user_id'), '[]'::jsonb)
                      from public.entitlement e where e.user_id = uid),
    'content_reports', (select coalesce(jsonb_agg(to_jsonb(c) - 'user_id' order by c.created_at), '[]'::jsonb)
                         from public.content_report c where c.user_id = uid),
    'schools_linked', (select coalesce(jsonb_agg(jsonb_build_object(
                          'school', o.name, 'consented_at', l.consented_at, 'revoked_at', l.revoked_at
                        ) order by l.consented_at), '[]'::jsonb)
                       from public.learner_link l join public.org o on o.id = l.org_id where l.learner_id = uid),
    'schools_staffed', (select coalesce(jsonb_agg(jsonb_build_object('school', o.name, 'role', m.role)), '[]'::jsonb)
                         from public.org_member m join public.org o on o.id = m.org_id where m.user_id = uid),
    'messages', (select coalesce(jsonb_agg(jsonb_build_object(
                    'school', o.name, 'from_staff', m.from_staff, 'mine', m.author = uid,
                    'body', m.body, 'created_at', m.created_at
                  ) order by m.created_at), '[]'::jsonb)
                 from public.message m join public.org o on o.id = m.org_id
                 where m.learner_id = uid or m.author = uid),
    'access_log', (select coalesce(jsonb_agg(jsonb_build_object('action', al.action, 'at', al.at) order by al.at), '[]'::jsonb)
                    from public.access_log al where al.learner_id = uid or al.actor = uid)
  ) into result;

  return result;
end $$;

revoke all on function public.account_delete(), public.account_export() from public, anon;
grant execute on function public.account_delete(), public.account_export() to authenticated;
