-- DriveSim core schema (Phase 0.4)  –  see docs/design/03-platform.md and ADR-0003/0009.
-- Principles:
--   * every table has Row Level Security enabled (deny by default);
--   * clients (anon / authenticated) get the minimum grants; anything that decides
--     scores, ratings, entitlements or answer keys is written by service_role only
--     (Edge Functions), never by the client;
--   * answer keys live in their own table that clients can never read;
--   * all user-owned rows reference auth.users ON DELETE CASCADE (GDPR erasure).
-- Requires Supabase's `auth` schema (auth.users, auth.uid(), auth.jwt()).

-- Supabase grants broad default privileges to anon/authenticated on new objects in `public`.
-- Switch that off for everything this migration (and later ones run by the same role) creates;
-- each object below then gets only the grants it needs.
alter default privileges in schema public revoke all on tables    from anon, authenticated;
alter default privileges in schema public revoke all on sequences from anon, authenticated;
alter default privileges in schema public revoke all on functions from anon, authenticated;

-- ---------------------------------------------------------------- profile
create table public.profile (
  user_id      uuid primary key references auth.users on delete cascade,
  display_name text check (char_length(display_name) <= 60),
  locale       text not null default 'sv' check (locale ~ '^[a-z]{2}(-[A-Z]{2})?$'),
  birth_year   smallint check (birth_year between 1900 and 2100),   -- coarse on purpose (ADR-0008)
  created_at   timestamptz not null default now()
);

create function public.handle_new_user() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  insert into public.profile (user_id) values (new.id) on conflict do nothing;
  return new;
end $$;

create trigger on_auth_user_created after insert on auth.users
  for each row execute function public.handle_new_user();

-- ---------------------------------------------------------------- content
create table public.rule_fact (
  id         text primary key check (id ~ '^rf\.[a-z]+\.[a-z0-9-]+\.[a-z0-9-]+$'),
  area       text not null check (area in ('fordon','miljo','trafiksakerhet','trafikregler','personliga')),
  topic      text not null,
  statement  jsonb not null,                 -- {"sv": "...", "en": "..."}
  source     jsonb not null,                 -- {"type","ref","url"}
  confidence text not null check (confidence in ('high','medium')),
  review     text not null default 'pending' check (review in ('pending','approved')),
  valid_from date,
  valid_to   date
);

create table public.item (
  id         uuid primary key default gen_random_uuid(),
  kind       text not null check (kind in ('authored','template','ai')),
  qtype      text not null check (qtype in ('mcq_single','mcq_scene','mcq_sign','calc_param')),
  area       text not null check (area in ('fordon','miljo','trafiksakerhet','trafikregler','personliga')),
  topic      text not null,
  fact_ids   text[] not null check (cardinality(fact_ids) > 0),
  difficulty text not null default 'medium' check (difficulty in ('easy','medium','hard')),
  spec       jsonb not null,                 -- stem, options, media, explanation – NEVER the key
  status     text not null default 'draft' check (status in ('draft','needs_review','live','flagged','retired')),
  version    int  not null default 1,
  published_at timestamptz
);
create index item_status_area_topic_idx on public.item (status, area, topic);

-- answer keys: no policy, no grants for clients -> only service_role can read
create table public.item_key (
  item_id        uuid primary key references public.item on delete cascade,
  correct_option int  not null check (correct_option >= 0),
  explanation    jsonb not null
);

create table public.review_log (
  id       bigserial primary key,
  item_id  uuid references public.item on delete cascade,
  fact_id  text references public.rule_fact on delete cascade,
  reviewer uuid references auth.users on delete set null,
  decision text not null check (decision in ('approve','edit','reject')),
  reason   text,
  at       timestamptz not null default now(),
  check (item_id is not null or fact_id is not null)
);

-- ---------------------------------------------------------------- learning state
create table public.skill (
  user_id    uuid not null references auth.users on delete cascade,
  topic      text not null,
  theta      real not null default 0,
  k          real not null default 0.8 check (k > 0),
  n          int  not null default 0 check (n >= 0),
  updated_at timestamptz not null default now(),
  primary key (user_id, topic)
);

create table public.fact_schedule (        -- spaced repetition
  user_id       uuid not null references auth.users on delete cascade,
  fact_id       text not null references public.rule_fact on delete cascade,
  ease          real not null default 2.5 check (ease >= 1.3),
  interval_days real not null default 0 check (interval_days >= 0),
  due_at        timestamptz,
  lapses        int  not null default 0 check (lapses >= 0),
  primary key (user_id, fact_id)
);
create index fact_schedule_due_idx on public.fact_schedule (user_id, due_at);

create table public.exposure (             -- recency, for exam sampling
  user_id   uuid not null references auth.users on delete cascade,
  item_id   uuid not null references public.item on delete cascade,
  fact_id   text,
  last_seen timestamptz not null default now(),
  times     int not null default 1 check (times >= 1),
  primary key (user_id, item_id)
);

-- ---------------------------------------------------------------- exams
create table public.exam_attempt (
  id            uuid primary key default gen_random_uuid(),
  user_id       uuid not null references auth.users on delete cascade,
  mode          text not null check (mode in ('provlage','svagpunkt','blixt')),
  blueprint_id  text not null,
  seed          bigint not null,
  started_at    timestamptz not null default now(),
  submitted_at  timestamptz,
  score         int check (score >= 0),
  counted       int check (counted >= 0),
  passed        boolean,
  manifest_hash text,
  check (submitted_at is null or submitted_at >= started_at)
);
create index exam_attempt_user_idx on public.exam_attempt (user_id, started_at desc);

create table public.response (
  attempt_id   uuid not null references public.exam_attempt on delete cascade,
  idx          int  not null check (idx >= 0),
  item_id      uuid not null references public.item,
  variant_seed bigint,
  chosen       int,
  correct      boolean,
  ms           int check (ms >= 0),
  primary key (attempt_id, idx)
);

-- ---------------------------------------------------------------- 3D (schema reserved for later)
create table public.sim_run (
  id           uuid primary key default gen_random_uuid(),
  user_id      uuid not null references auth.users on delete cascade,
  track_id     text not null,
  track_version int not null,
  build        text,
  report       jsonb not null,
  replay_path  text,
  score        int check (score between 0 and 100),
  faults       jsonb,
  created_at   timestamptz not null default now()
);
create index sim_run_user_idx on public.sim_run (user_id, created_at desc);

-- ---------------------------------------------------------------- entitlements, reports, audit
create table public.entitlement (
  user_id     uuid not null references auth.users on delete cascade,
  product     text not null,
  source      text not null check (source in ('stripe','apple','google','manual')),
  valid_until timestamptz,
  primary key (user_id, product)
);

create table public.content_report (       -- "this question seems wrong"
  id         bigserial primary key,
  user_id    uuid not null default auth.uid() references auth.users on delete cascade,
  item_id    uuid references public.item on delete set null,
  message    text not null check (char_length(message) between 3 and 1000),
  created_at timestamptz not null default now()
);

create table public.audit_log (            -- append-only; server writes, nobody else reads
  id      bigserial primary key,
  at      timestamptz not null default now(),
  actor   uuid,
  action  text not null,
  details jsonb
);

-- ---------------------------------------------------------------- RLS: enable everywhere
alter table public.profile        enable row level security;
alter table public.rule_fact      enable row level security;
alter table public.item           enable row level security;
alter table public.item_key       enable row level security;
alter table public.review_log     enable row level security;
alter table public.skill          enable row level security;
alter table public.fact_schedule  enable row level security;
alter table public.exposure       enable row level security;
alter table public.exam_attempt   enable row level security;
alter table public.response       enable row level security;
alter table public.sim_run        enable row level security;
alter table public.entitlement    enable row level security;
alter table public.content_report enable row level security;
alter table public.audit_log      enable row level security;

-- ---------------------------------------------------------------- grants (least privilege)
revoke all on all tables    in schema public from anon, authenticated;
revoke all on all sequences in schema public from anon, authenticated;

grant select on public.rule_fact to anon, authenticated;           -- rules are public knowledge
grant select (id, kind, qtype, area, topic, fact_ids, difficulty, spec, version)
      on public.item to authenticated;                              -- never status internals, never keys
grant select, update (display_name, locale, birth_year) on public.profile to authenticated;
grant select on public.skill, public.fact_schedule, public.exposure,
                public.exam_attempt, public.response, public.sim_run,
                public.entitlement to authenticated;
grant select, insert on public.content_report to authenticated;
grant usage on sequence public.content_report_id_seq to authenticated;
grant select, insert on public.review_log to authenticated;         -- gated by policy to reviewers
grant usage on sequence public.review_log_id_seq to authenticated;
-- item_key, audit_log: no client grants at all.

-- ---------------------------------------------------------------- RLS policies
create function public.is_reviewer() returns boolean
language sql stable as $$
  select coalesce(auth.jwt() -> 'app_metadata' ->> 'role', '') = 'reviewer'
$$;

create policy rule_fact_read on public.rule_fact for select to anon, authenticated
  using (review = 'approved');

create policy item_read_live on public.item for select to authenticated
  using (status = 'live');

create policy profile_own_select on public.profile for select to authenticated
  using (user_id = auth.uid());
create policy profile_own_update on public.profile for update to authenticated
  using (user_id = auth.uid()) with check (user_id = auth.uid());

create policy skill_own          on public.skill          for select to authenticated using (user_id = auth.uid());
create policy fact_schedule_own  on public.fact_schedule  for select to authenticated using (user_id = auth.uid());
create policy exposure_own       on public.exposure       for select to authenticated using (user_id = auth.uid());
create policy exam_attempt_own   on public.exam_attempt   for select to authenticated using (user_id = auth.uid());
create policy response_own       on public.response       for select to authenticated
  using (exists (select 1 from public.exam_attempt a where a.id = attempt_id and a.user_id = auth.uid()));
create policy sim_run_own        on public.sim_run        for select to authenticated using (user_id = auth.uid());
create policy entitlement_own    on public.entitlement    for select to authenticated using (user_id = auth.uid());

create policy content_report_select on public.content_report for select to authenticated using (user_id = auth.uid());
create policy content_report_insert on public.content_report for insert to authenticated with check (user_id = auth.uid());

create policy review_log_select on public.review_log for select to authenticated using (public.is_reviewer());
create policy review_log_insert on public.review_log for insert to authenticated
  with check (public.is_reviewer() and reviewer = auth.uid());
-- item_key, audit_log: RLS on, no policies -> invisible to clients even if a grant is added by mistake.

-- ---------------------------------------------------------------- public view (no keys)
-- security_invoker: the caller's RLS applies, so only status = 'live' rows are visible
-- (the view must not reference columns the caller cannot read, hence no WHERE on status).
create view public.item_public with (security_invoker = true) as
  select id, qtype, area, topic, fact_ids, difficulty, spec, version
  from public.item;
revoke all on public.item_public from anon, authenticated;   -- belt and braces
grant select on public.item_public to authenticated;
