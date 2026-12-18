-- Server-scored Provläge (ADR-0013, accepted 2026-12-18 with amendments). The server holds the answer keys and
-- draws the items and computes a session's score and pass/fail itself; the client only renders and submits raw answers.
--
--   exam_start(blueprint)             draws the items itself (the planned number per area x difficulty cell, in an
--                                     order the client cannot choose), rate-limits, opens a session with a deadline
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

create function public.exam_start(p_blueprint text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); v_total int; v_pass int; v_minutes int; v_items text[]; s public.exam_session;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  select b.total, b.pass, b.minutes into v_total, v_pass, v_minutes from public.blueprint_meta b where b.blueprint_id = p_blueprint;
  if not found or v_minutes is null then raise exception 'unknown blueprint' using errcode = '22023'; end if;
  if (select count(*) from public.exam_session es where es.user_id = uid and es.started_at > now() - interval '1 hour') >= 30 then
    raise exception 'too many exams started' using errcode = '53400';
  end if;
  -- The server draws: the planned number of items from every (area, difficulty) cell, among items that have a
  -- key, in an order the client cannot choose. Then the whole draw is shuffled.
  select array_agg(item_id order by gen_random_uuid()) into v_items
  from (
    select m.item_id, row_number() over (partition by m.area, m.difficulty order by gen_random_uuid()) as k, c.draws
    from public.exam_cell c
    join public.item_meta m on m.area = c.area and m.difficulty = c.difficulty
    join private.answer_key a on a.item_id = m.item_id
    where c.blueprint_id = p_blueprint
  ) q
  where q.k <= q.draws;
  -- a cell with too few items would give a short exam: refuse rather than hand out something not shaped like the test
  if coalesce(cardinality(v_items), 0) <> v_total then raise exception 'the bank cannot fill this blueprint' using errcode = '55000'; end if;
  insert into public.exam_session (user_id, blueprint_id, item_ids, pass_mark, deadline)
    values (uid, p_blueprint, v_items, v_pass, now() + make_interval(mins => v_minutes + 1))
    returning * into s;
  return jsonb_build_object('session', s.id, 'items', to_jsonb(s.item_ids), 'started_at', s.started_at, 'deadline', s.deadline,
                            'pass_mark', s.pass_mark);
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

revoke all on function public.exam_start(text), public.exam_answer(uuid, text, text), public.exam_finish(uuid) from public, anon;
grant execute on function public.exam_start(text), public.exam_answer(uuid, text, text), public.exam_finish(uuid) to authenticated;

-- Deliberately NOT here: account_delete()/account_export() coverage of these tables. That is in
-- 20261218000003_account_cover_exam.sql, because those functions also touch the message tables, which are held
-- back from the live project (D3). Keeping it separate lets this migration go live on its own. Until then, deleting
-- an account still removes these rows: exam_session references auth.users on delete cascade.
