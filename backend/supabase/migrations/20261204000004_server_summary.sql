-- The figure a driving school sees must be derived by the server, not written by the learner.
--
-- learner_summary and put_learner_summary() are removed. A learner could call that function with any number
-- they liked, which made "64% ready" a claim rather than a measurement. The database now works the readiness
-- out itself from learner_state, which it already validates, using the same model as the client.
--
-- What this does and does not buy:
--   It does  - a learner can no longer type a figure; producing a flattering one now means forging a coherent
--              model document (thetas and attempts per topic), not editing one number.
--   It does not - make the figure trustworthy against a determined learner. The client still decides what goes
--              into learner_state, because the answers are scored in the browser. Only server-scored answers
--              would settle that, which needs the answer keys in the database and a different answering flow.
--              Until then the teacher interface must say "self-reported practice", not "measured".
--
-- The maths is identical to packages/core/src/readiness.js and deliberately exact rather than sampled, so the
-- learner's screen and the school's screen cannot show different numbers. tests/core.js and
-- backend/supabase/tests/60_summary.sql check both against the same fixture.

drop function if exists public.put_learner_summary(jsonb);
drop function if exists private.validate_summary(jsonb);
drop table if exists public.learner_summary;

-- ---------------------------------------------------------------- what the model needs, and nothing else
-- Seeded from backend/supabase/seed/bank.sql, generated from the bank. No question text, no answer keys.
create table public.item_meta (
  item_id    text primary key,
  area       text not null,
  topic      text not null,
  difficulty int  not null check (difficulty between 1 and 3)
);
create index item_meta_area_idx on public.item_meta (area, difficulty);
create index item_meta_topic_idx on public.item_meta (topic);

create table public.exam_cell (
  blueprint_id text not null,
  area         text not null,
  difficulty   int  not null,
  draws        int  not null check (draws >= 0),
  primary key (blueprint_id, area, difficulty)
);

create table public.difficulty_prior (difficulty int primary key, b double precision not null);
create table public.blueprint_meta (blueprint_id text primary key, total int not null, pass int not null);

alter table public.item_meta enable row level security;
alter table public.exam_cell enable row level security;
alter table public.difficulty_prior enable row level security;
alter table public.blueprint_meta enable row level security;
revoke all on public.item_meta, public.exam_cell, public.difficulty_prior, public.blueprint_meta
  from anon, authenticated;

-- ---------------------------------------------------------------- the model, in SQL
/* Mean P(correct) per area over the whole bank, and how many answers the learner has in that area.
   P(correct) = sigmoid(theta_topic - b_difficulty), the same 1PL as packages/core/src/rating.js. */
create function private.area_stats(p_state jsonb)
returns table (area text, p double precision, attempts bigint)
language sql stable set search_path = '' as $$
  with per_item as (
    select m.area,
           1.0 / (1.0 + exp(-(coalesce((p_state -> 'thetas' ->> m.topic)::double precision, 0) - d.b))) as p
    from public.item_meta m join public.difficulty_prior d on d.difficulty = m.difficulty
  ),
  per_topic as (
    select distinct on (m.topic) m.topic, m.area from public.item_meta m order by m.topic, m.area
  )
  select i.area, avg(i.p),
         coalesce((select sum(coalesce((p_state -> 'attempts' ->> t.topic)::bigint, 0))
                   from per_topic t where t.area = i.area), 0)
  from per_item i group by i.area
$$;

/* Exact probability of passing Provläge. The exam draws a fixed number of items from each
   (area, difficulty) cell, so the score is a Poisson-binomial; this walks its distribution directly.
   Mirrors readiness() in packages/core/src/readiness.js. */
create function private.pass_probability(p_state jsonb, p_blueprint text default 'bp.provlage.v1')
returns double precision
language plpgsql stable set search_path = '' as $$
declare
  dist double precision[] := array[1.0];
  nxt  double precision[];
  cell record;
  total int; pass int;
  i int; s int;
  acc double precision := 0;
begin
  select b.total, b.pass into total, pass from public.blueprint_meta b where b.blueprint_id = p_blueprint;
  if total is null then return null; end if;

  for cell in
    select c.draws,
           coalesce((select avg(1.0 / (1.0 + exp(-(coalesce((p_state -> 'thetas' ->> m.topic)::double precision, 0) - d.b))))
                     from public.item_meta m join public.difficulty_prior d on d.difficulty = m.difficulty
                     where m.area = c.area and m.difficulty = c.difficulty), 0.5) as p
    from public.exam_cell c where c.blueprint_id = p_blueprint
    order by c.area, c.difficulty
  loop
    for i in 1..cell.draws loop
      nxt := array_fill(0.0, array[array_length(dist, 1) + 1]);
      for s in 1..array_length(dist, 1) loop
        nxt[s]     := nxt[s]     + dist[s] * (1 - cell.p);
        nxt[s + 1] := nxt[s + 1] + dist[s] * cell.p;
      end loop;
      dist := nxt;
    end loop;
  end loop;

  -- dist[k] is the chance of scoring k-1, because SQL arrays start at 1
  for s in 1..array_length(dist, 1) loop
    if s - 1 >= pass then acc := acc + dist[s]; end if;
  end loop;
  return acc;
end $$;

/* The streak, from the day map the learner document carries. Counts back from the most recent day with
   activity, and reports 0 once that day is older than yesterday. "Today" here is UTC while the client uses
   the learner's own clock, so around midnight the two can differ by a day - in the forgiving direction. */
create function private.streak_of(p_state jsonb)
returns table (streak int, last_active text)
language plpgsql stable set search_path = '' as $$
declare days jsonb := coalesce(p_state -> 'days', '{}'::jsonb); last date; cur date; n int := 0;
begin
  select max(k::date) into last from jsonb_object_keys(days) k where k ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$';
  if last is null then return query select 0, null::text; return; end if;
  if last < current_date - 1 then return query select 0, to_char(last, 'YYYY-MM-DD'); return; end if;
  cur := last;
  while days ? to_char(cur, 'YYYY-MM-DD') and n < 3650 loop n := n + 1; cur := cur - 1; end loop;
  return query select n, to_char(last, 'YYYY-MM-DD');
end $$;

/* Everything a school is allowed to see about one learner, built here rather than received. */
create function private.summary_of(p_user uuid) returns jsonb
language plpgsql stable set search_path = '' as $$
declare st jsonb; areas jsonb; att jsonb; sk record;
begin
  select l.state into st from public.learner_state l where l.user_id = p_user;
  if st is null then return null; end if;
  select jsonb_object_agg(a.area, round(a.p::numeric, 4)),
         jsonb_object_agg(a.area, a.attempts)
    into areas, att
    from private.area_stats(st) a;
  select * into sk from private.streak_of(st);
  return jsonb_build_object(
    'v', 2,
    'readiness', round(private.pass_probability(st)::numeric, 4),
    'areas', coalesce(areas, '{}'::jsonb),
    'area_attempts', coalesce(att, '{}'::jsonb),
    'streak', sk.streak,
    'last_active', sk.last_active,
    'answered', coalesce((st ->> 'answered')::bigint, 0),
    'derived', true);
end $$;

-- ---------------------------------------------------------------- the staff views, now server-derived
-- Dropped rather than replaced: the result columns change (answered is a bigint now, and the detail view
-- gained updated_at), and Postgres will not redefine OUT parameters in place.
drop function public.org_roster(uuid);
drop function public.org_learner_detail(uuid, uuid);

create function public.org_roster(p_org uuid)
returns table (learner_id uuid, display_name text, readiness numeric, streak int, answered bigint,
               last_active text, updated_at timestamptz)
language plpgsql security definer set search_path = '' as $$
begin
  if not private.is_staff(p_org) then raise exception 'not your school' using errcode = '42501'; end if;
  insert into public.access_log (org_id, actor, action) values (p_org, auth.uid(), 'roster_read');
  return query
    select l.learner_id, p.display_name,
           (private.summary_of(l.learner_id) ->> 'readiness')::numeric,
           (private.summary_of(l.learner_id) ->> 'streak')::int,
           (private.summary_of(l.learner_id) ->> 'answered')::bigint,
           private.summary_of(l.learner_id) ->> 'last_active',
           s.updated_at
    from public.learner_link l
    left join public.profile p on p.user_id = l.learner_id
    left join public.learner_state s on s.user_id = l.learner_id
    where l.org_id = p_org and l.revoked_at is null
    order by p.display_name nulls last;
end $$;

create function public.org_learner_detail(p_org uuid, p_learner uuid)
returns table (display_name text, summary jsonb, linked_at timestamptz, updated_at timestamptz)
language plpgsql security definer set search_path = '' as $$
begin
  if not private.may_see(p_org, p_learner) then raise exception 'no access to that learner' using errcode = '42501'; end if;
  insert into public.access_log (org_id, learner_id, actor, action) values (p_org, p_learner, auth.uid(), 'detail_read');
  return query
    select p.display_name, private.summary_of(l.learner_id), l.consented_at, s.updated_at
    from public.learner_link l
    left join public.profile p on p.user_id = l.learner_id
    left join public.learner_state s on s.user_id = l.learner_id
    where l.org_id = p_org and l.learner_id = p_learner;
end $$;

/* So a learner can see exactly what their school sees, in the same words. */
create function public.my_summary() returns jsonb
language sql stable security definer set search_path = '' as $$
  select private.summary_of(auth.uid())
$$;

revoke all on function private.area_stats(jsonb), private.pass_probability(jsonb, text),
                      private.streak_of(jsonb), private.summary_of(uuid) from public;
revoke all on function public.my_summary() from public, anon;
-- the two dropped functions lost their grants with them
revoke all on function public.org_roster(uuid), public.org_learner_detail(uuid, uuid) from public, anon;
grant execute on function public.my_summary(), public.org_roster(uuid), public.org_learner_detail(uuid, uuid)
  to authenticated;
