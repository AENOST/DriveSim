-- Driving-school links (ADR-0011). The first feature where one person's learning data is shown to someone
-- else, so the rules are in the database, not in the interface.
--
-- The five properties this file has to guarantee, and where each is enforced:
--   1. A school can never attach a learner. Only the learner redeems a code: learner_redeem_invite().
--   2. Staff never see the learner document. They read an enumerated summary the learner's own device
--      publishes: learner_summary, read through org_roster() / org_learner_detail().
--   3. Revocation is immediate. Every read joins a live learner_link (revoked_at is null).
--   4. Invite codes are random, hashed at rest, single-use, expiring and rate limited.
--   5. Every staff read of an individual is logged where the learner can read it: access_log.
--
-- Staff hold NO table grants on learner data. Everything goes through security-definer functions that check
-- org membership and a live link, so there is one place to get authorisation right instead of many policies.
--
-- Known limit, deliberately accepted: the summary is computed on the learner's own device, because the
-- readiness model and the question bank live in the client, not the database. A learner could therefore
-- publish a flattering summary. There is no incentive (the real test is unaffected) and the alternative is
-- reimplementing the IRT model in plpgsql. It is written down here so nobody later mistakes it for a guarantee.

-- pgcrypto (digest, gen_random_bytes) ships in the `extensions` schema on Supabase. Both statements are
-- no-ops there and set a plain cluster up the same way, so the tests exercise the production arrangement.
create schema if not exists extensions;
create extension if not exists pgcrypto with schema extensions;

-- ---------------------------------------------------------------- the summary a learner publishes
create table public.learner_summary (
  user_id    uuid primary key references auth.users on delete cascade,
  summary    jsonb not null,
  updated_at timestamptz not null default now()
);
alter table public.learner_summary enable row level security;
revoke all on public.learner_summary from anon, authenticated;
grant select on public.learner_summary to authenticated;
create policy learner_summary_own on public.learner_summary for select to authenticated using (user_id = auth.uid());

create function private.validate_summary(s jsonb) returns void
language plpgsql immutable set search_path = '' as $$
declare k text; v jsonb; n int;
begin
  if s is null or jsonb_typeof(s) <> 'object' then raise exception 'summary must be an object' using errcode = '22023'; end if;
  for k in select jsonb_object_keys(s) loop
    if k not in ('v', 'readiness', 'areas', 'streak', 'answered', 'last_active', 'exams') then
      raise exception 'unknown key %', left(k, 40) using errcode = '22023';
    end if;
  end loop;
  if jsonb_typeof(s -> 'v') is distinct from 'number' or (s ->> 'v')::numeric <> 1 then
    raise exception 'unsupported summary version' using errcode = '22023';
  end if;
  if s ? 'readiness' and jsonb_typeof(s -> 'readiness') <> 'null'
     and (jsonb_typeof(s -> 'readiness') <> 'number' or (s ->> 'readiness')::numeric not between 0 and 1) then
    raise exception 'bad readiness' using errcode = '22023';
  end if;
  if jsonb_typeof(s -> 'areas') is distinct from 'object' then raise exception 'areas must be an object' using errcode = '22023'; end if;
  select count(*) into n from jsonb_object_keys(s -> 'areas');
  if n > 20 then raise exception 'too many areas' using errcode = '22023'; end if;
  for k, v in select * from jsonb_each(s -> 'areas') loop
    if k !~ '^[a-z]{1,30}$' or jsonb_typeof(v) <> 'number' or (v #>> '{}')::numeric not between 0 and 1 then
      raise exception 'bad area entry' using errcode = '22023';
    end if;
  end loop;
  if jsonb_typeof(s -> 'streak') is distinct from 'number' or (s ->> 'streak')::numeric not between 0 and 3650 then
    raise exception 'bad streak' using errcode = '22023'; end if;
  if jsonb_typeof(s -> 'answered') is distinct from 'number' or (s ->> 'answered')::numeric not between 0 and 10000000 then
    raise exception 'bad answered' using errcode = '22023'; end if;
  if s ? 'last_active' and (jsonb_typeof(s -> 'last_active') <> 'string' or (s ->> 'last_active') !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$') then
    raise exception 'bad last_active' using errcode = '22023'; end if;
  if s ? 'exams' then
    if jsonb_typeof(s -> 'exams') <> 'array' then raise exception 'exams must be an array' using errcode = '22023'; end if;
    if jsonb_array_length(s -> 'exams') > 20 then raise exception 'too many exams' using errcode = '22023'; end if;
    for v in select * from jsonb_array_elements(s -> 'exams') loop
      if jsonb_typeof(v) <> 'object'
         or (v ->> 'd') !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
         or jsonb_typeof(v -> 'score') <> 'number' or (v ->> 'score')::numeric not between 0 and 65
         or jsonb_typeof(v -> 'passed') <> 'boolean' then
        raise exception 'bad exam entry' using errcode = '22023';
      end if;
    end loop;
  end if;
end $$;

create function public.put_learner_summary(p_summary jsonb) returns void
language plpgsql security definer set search_path = '' as $$
begin
  if auth.uid() is null then raise exception 'not signed in' using errcode = '42501'; end if;
  perform private.validate_summary(p_summary);
  insert into public.learner_summary (user_id, summary) values (auth.uid(), p_summary)
    on conflict (user_id) do update set summary = excluded.summary, updated_at = now();
end $$;

-- ---------------------------------------------------------------- schools and staff
create table public.org (
  id         uuid primary key default gen_random_uuid(),
  name       text not null check (char_length(btrim(name)) between 2 and 80),
  created_by uuid not null references auth.users on delete set null,
  created_at timestamptz not null default now()
);

create table public.org_member (
  org_id   uuid not null references public.org on delete cascade,
  user_id  uuid not null references auth.users on delete cascade,
  role     text not null check (role in ('owner', 'teacher')),
  added_at timestamptz not null default now(),
  primary key (org_id, user_id)
);

create table public.org_invite (
  id         bigserial primary key,
  org_id     uuid not null references public.org on delete cascade,
  -- 'learner' invites a student to share their progress; 'staff' invites a colleague into the school
  kind       text not null check (kind in ('learner', 'staff')),
  -- the code itself is never stored: it is shown once to whoever created it, and only its hash is kept
  code_hash  text not null unique,
  created_by uuid not null references auth.users on delete cascade,
  created_at timestamptz not null default now(),
  expires_at timestamptz not null,
  used_at    timestamptz,
  used_by    uuid references auth.users on delete set null
);
create index org_invite_org_idx on public.org_invite (org_id, created_at desc);

-- The learner's consent. Only the learner creates or revokes a row here.
create table public.learner_link (
  learner_id   uuid not null references auth.users on delete cascade,
  org_id       uuid not null references public.org on delete cascade,
  consented_at timestamptz not null default now(),
  revoked_at   timestamptz,
  primary key (learner_id, org_id)
);
create index learner_link_org_idx on public.learner_link (org_id) where revoked_at is null;

create table public.teacher_note (
  id         bigserial primary key,
  org_id     uuid not null references public.org on delete cascade,
  learner_id uuid not null references auth.users on delete cascade,
  author     uuid not null references auth.users on delete set null,
  body       text not null check (char_length(btrim(body)) between 1 and 1000),
  created_at timestamptz not null default now()
);
create index teacher_note_learner_idx on public.teacher_note (learner_id, created_at desc);

create table public.assignment (
  id         bigserial primary key,
  org_id     uuid not null references public.org on delete cascade,
  learner_id uuid not null references auth.users on delete cascade,
  author     uuid not null references auth.users on delete set null,
  kind       text not null check (kind in ('practice_area', 'exam', 'intersection')),
  area       text check (area is null or area ~ '^[a-z]{1,30}$'),
  created_at timestamptz not null default now(),
  done_at    timestamptz
);
create index assignment_learner_idx on public.assignment (learner_id, created_at desc);

-- Who looked at whom, and when. The learner can read their own rows; nobody can delete them.
create table public.access_log (
  id         bigserial primary key,
  org_id     uuid references public.org on delete set null,
  learner_id uuid references auth.users on delete cascade,
  actor      uuid references auth.users on delete set null,
  action     text not null,
  at         timestamptz not null default now()
);
create index access_log_learner_idx on public.access_log (learner_id, at desc);
create index access_log_actor_idx on public.access_log (actor, at desc);

alter table public.org enable row level security;
alter table public.org_member enable row level security;
alter table public.org_invite enable row level security;
alter table public.learner_link enable row level security;
alter table public.teacher_note enable row level security;
alter table public.assignment enable row level security;
alter table public.access_log enable row level security;

-- No direct table access for clients. Everything goes through the functions below, so authorisation lives
-- in one place. Only the rows a learner must be able to see for themselves are readable.
revoke all on public.org, public.org_member, public.org_invite, public.learner_link,
             public.teacher_note, public.assignment, public.access_log from anon, authenticated;
grant select on public.learner_link, public.access_log, public.teacher_note, public.assignment to authenticated;

create policy learner_link_own  on public.learner_link for select to authenticated using (learner_id = auth.uid());
create policy access_log_own    on public.access_log   for select to authenticated using (learner_id = auth.uid());
create policy teacher_note_own  on public.teacher_note for select to authenticated using (learner_id = auth.uid());
create policy assignment_own    on public.assignment   for select to authenticated using (learner_id = auth.uid());

-- ================================================================ authorisation helpers
-- Both are security definer so they can read the membership tables that clients cannot touch.

create function private.is_staff(p_org uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (select 1 from public.org_member m where m.org_id = p_org and m.user_id = auth.uid())
$$;

create function private.is_owner(p_org uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (select 1 from public.org_member m where m.org_id = p_org and m.user_id = auth.uid() and m.role = 'owner')
$$;

/* Staff of p_org AND a live consent from p_learner. Every read of an individual goes through this, so
   revoking consent takes effect on the next call with no cache to invalidate. */
create function private.may_see(p_org uuid, p_learner uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select private.is_staff(p_org) and exists (
    select 1 from public.learner_link l
    where l.org_id = p_org and l.learner_id = p_learner and l.revoked_at is null)
$$;

/* A short code a human can read out loud. Ambiguous characters (0/O, 1/I/L) are left out so a mistyped
   code is a wrong code rather than a different learner's. 10 chars of this alphabet is about 10^15. */
create function private.new_code() returns text
language plpgsql volatile set search_path = '' as $$
declare
  alphabet constant text := '23456789ABCDEFGHJKMNPQRSTUVWXYZ';
  out text := '';
  b bytea := extensions.gen_random_bytes(10);
  i int;
begin
  for i in 0..9 loop
    out := out || substr(alphabet, (get_byte(b, i) % length(alphabet)) + 1, 1);
  end loop;
  return substr(out, 1, 5) || '-' || substr(out, 6, 5);
end $$;

create function private.code_hash(p_code text) returns text
language sql immutable set search_path = '' as $$
  select encode(extensions.digest(upper(btrim(p_code)), 'sha256'), 'hex')
$$;

-- ================================================================ schools
/* Create a school; the caller becomes its owner. Capped so one account cannot fill the table. */
create function public.org_create(p_name text) returns uuid
language plpgsql security definer set search_path = '' as $$
declare new_id uuid;
begin
  if auth.uid() is null then raise exception 'not signed in' using errcode = '42501'; end if;
  if (select count(*) from public.org_member m where m.user_id = auth.uid() and m.role = 'owner') >= 3 then
    raise exception 'too many schools' using errcode = '53400';
  end if;
  insert into public.org (name, created_by) values (btrim(p_name), auth.uid()) returning id into new_id;
  insert into public.org_member (org_id, user_id, role) values (new_id, auth.uid(), 'owner');
  insert into public.access_log (org_id, actor, action) values (new_id, auth.uid(), 'org_create');
  return new_id;
end $$;

/* The schools the caller works at. */
create function public.org_mine()
returns table (org_id uuid, name text, role text, learners bigint)
language sql stable security definer set search_path = '' as $$
  select o.id, o.name, m.role,
         (select count(*) from public.learner_link l where l.org_id = o.id and l.revoked_at is null)
  from public.org_member m join public.org o on o.id = m.org_id
  where m.user_id = auth.uid()
  order by o.name
$$;

/* Make an invite code. Returned ONCE, in full, and never stored: only its hash is kept, so a leaked
   database gives an attacker nothing to redeem. Only an owner may invite a colleague. */
create function public.org_invite_create(p_org uuid, p_kind text default 'learner', p_days int default 14)
returns text
language plpgsql security definer set search_path = '' as $$
declare code text; days int := least(greatest(coalesce(p_days, 14), 1), 30);
begin
  if not private.is_staff(p_org) then raise exception 'not your school' using errcode = '42501'; end if;
  if p_kind not in ('learner', 'staff') then raise exception 'bad invite kind' using errcode = '22023'; end if;
  if p_kind = 'staff' and not private.is_owner(p_org) then raise exception 'only an owner invites staff' using errcode = '42501'; end if;
  if (select count(*) from public.org_invite i
      where i.org_id = p_org and i.created_at > now() - interval '1 day') >= 100 then
    raise exception 'too many invites today' using errcode = '53400';
  end if;
  code := private.new_code();
  insert into public.org_invite (org_id, kind, code_hash, created_by, expires_at)
    values (p_org, p_kind, private.code_hash(code), auth.uid(), now() + make_interval(days => days));
  insert into public.access_log (org_id, actor, action) values (p_org, auth.uid(), 'invite_create_' || p_kind);
  return code;
end $$;

/* Invites a teacher can still hand out. The code itself is gone - only whether it is live. */
create function public.org_invites(p_org uuid)
returns table (id bigint, kind text, created_at timestamptz, expires_at timestamptz, used_at timestamptz)
language sql stable security definer set search_path = '' as $$
  select i.id, i.kind, i.created_at, i.expires_at, i.used_at
  from public.org_invite i
  where i.org_id = p_org and private.is_staff(p_org)
  order by i.created_at desc
  limit 50
$$;

-- ================================================================ the learner's side: consent
/* Redeem a code. This is the ONLY way a link is created, and only the learner can call it: a school can
   never attach someone to itself.

   A failure RETURNS a row rather than raising. That is not cosmetic: `raise` aborts the statement and rolls
   back everything the function did, including the record of the failed attempt - so a raising version counts
   nothing and the rate limit below would never fire. The first version of this function had exactly that
   hole, and the test for it is the one that found it.

   Every bad code gives the same reason, whether it never existed, was already used or has expired: telling
   them apart would let an attacker confirm which guesses were real codes. */
create function public.learner_redeem_invite(p_code text)
returns table (ok boolean, reason text, joined_org uuid, org_name text, invite_kind text)
language plpgsql security definer set search_path = '' as $$
declare inv public.org_invite; uid uuid := auth.uid(); fails int;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;

  select count(*) into fails from public.access_log a
    where a.actor = uid and a.action = 'invite_failed' and a.at > now() - interval '1 hour';
  if fails >= 10 then
    return query select false, 'rate_limited'::text, null::uuid, null::text, null::text;
    return;
  end if;

  select * into inv from public.org_invite i where i.code_hash = private.code_hash(p_code);
  if inv.id is null or inv.used_at is not null or inv.expires_at <= now() then
    insert into public.access_log (actor, action) values (uid, 'invite_failed');
    return query select false, 'bad_code'::text, null::uuid, null::text, null::text;
    return;
  end if;

  update public.org_invite i set used_at = now(), used_by = uid where i.id = inv.id;

  if inv.kind = 'staff' then
    insert into public.org_member (org_id, user_id, role) values (inv.org_id, uid, 'teacher')
      on conflict on constraint org_member_pkey do nothing;
    insert into public.access_log (org_id, actor, action) values (inv.org_id, uid, 'staff_joined');
  else
    insert into public.learner_link (learner_id, org_id) values (uid, inv.org_id)
      on conflict on constraint learner_link_pkey do update set revoked_at = null, consented_at = now();
    insert into public.access_log (org_id, learner_id, actor, action) values (inv.org_id, uid, uid, 'consent_given');
  end if;

  return query select true, null::text, o.id, o.name, inv.kind from public.org o where o.id = inv.org_id;
end $$;

/* Which schools can see the caller's progress, and since when. */
create function public.learner_links()
returns table (org_id uuid, name text, consented_at timestamptz, revoked_at timestamptz)
language sql stable security definer set search_path = '' as $$
  select o.id, o.name, l.consented_at, l.revoked_at
  from public.learner_link l join public.org o on o.id = l.org_id
  where l.learner_id = auth.uid()
  order by l.consented_at desc
$$;

/* Withdraw consent. Immediate: the next read by that school finds no live link. What the school already
   wrote down is beyond the reach of this system, which is why the consent screen has to say so. */
create function public.learner_revoke(p_org uuid) returns void
language plpgsql security definer set search_path = '' as $$
begin
  if auth.uid() is null then raise exception 'not signed in' using errcode = '42501'; end if;
  update public.learner_link set revoked_at = now()
    where learner_id = auth.uid() and org_id = p_org and revoked_at is null;
  if found then
    insert into public.access_log (org_id, learner_id, actor, action) values (p_org, auth.uid(), auth.uid(), 'consent_revoked');
  end if;
end $$;

-- ================================================================ the staff side: an enumerated projection
/* The class list. Nothing here comes from the learner document: only the summary the learner published and
   their chosen display name. No e-mail address, no individual answers. */
create function public.org_roster(p_org uuid)
returns table (learner_id uuid, display_name text, readiness numeric, streak int, answered int,
               last_active text, updated_at timestamptz)
language plpgsql security definer set search_path = '' as $$
begin
  if not private.is_staff(p_org) then raise exception 'not your school' using errcode = '42501'; end if;
  insert into public.access_log (org_id, actor, action) values (p_org, auth.uid(), 'roster_read');
  return query
    select l.learner_id, p.display_name,
           (s.summary ->> 'readiness')::numeric, (s.summary ->> 'streak')::int, (s.summary ->> 'answered')::int,
           s.summary ->> 'last_active', s.updated_at
    from public.learner_link l
    left join public.profile p on p.user_id = l.learner_id
    left join public.learner_summary s on s.user_id = l.learner_id
    where l.org_id = p_org and l.revoked_at is null
    order by p.display_name nulls last;
end $$;

/* One learner in detail. Logged every time, where the learner can read it. The same error for "not your
   school" and "not linked to you", so staff cannot probe which accounts exist. */
create function public.org_learner_detail(p_org uuid, p_learner uuid)
returns table (display_name text, summary jsonb, linked_at timestamptz)
language plpgsql security definer set search_path = '' as $$
begin
  if not private.may_see(p_org, p_learner) then raise exception 'no access to that learner' using errcode = '42501'; end if;
  insert into public.access_log (org_id, learner_id, actor, action) values (p_org, p_learner, auth.uid(), 'detail_read');
  return query
    select p.display_name, s.summary, l.consented_at
    from public.learner_link l
    left join public.profile p on p.user_id = l.learner_id
    left join public.learner_summary s on s.user_id = l.learner_id
    where l.org_id = p_org and l.learner_id = p_learner;
end $$;

create function public.org_note_create(p_org uuid, p_learner uuid, p_body text) returns bigint
language plpgsql security definer set search_path = '' as $$
declare new_id bigint;
begin
  if not private.may_see(p_org, p_learner) then raise exception 'no access to that learner' using errcode = '42501'; end if;
  insert into public.teacher_note (org_id, learner_id, author, body) values (p_org, p_learner, auth.uid(), btrim(p_body))
    returning id into new_id;
  insert into public.access_log (org_id, learner_id, actor, action) values (p_org, p_learner, auth.uid(), 'note_sent');
  return new_id;
end $$;

create function public.org_assignment_create(p_org uuid, p_learner uuid, p_kind text, p_area text default null) returns bigint
language plpgsql security definer set search_path = '' as $$
declare new_id bigint;
begin
  if not private.may_see(p_org, p_learner) then raise exception 'no access to that learner' using errcode = '42501'; end if;
  insert into public.assignment (org_id, learner_id, author, kind, area) values (p_org, p_learner, auth.uid(), p_kind, p_area)
    returning id into new_id;
  insert into public.access_log (org_id, learner_id, actor, action) values (p_org, p_learner, auth.uid(), 'assignment_sent');
  return new_id;
end $$;

-- ================================================================ grants
-- Postgres grants EXECUTE on a new function to PUBLIC, so every one of these has to be revoked before it is
-- granted. They all check auth.uid() and would refuse an anonymous caller anyway, but there is no reason to
-- leave a dozen extra /rest/v1/rpc/ endpoints reachable without signing in.
revoke all on function private.is_staff(uuid), private.is_owner(uuid), private.may_see(uuid, uuid),
                      private.new_code(), private.code_hash(text), private.validate_summary(jsonb) from public;
revoke all on function
  public.put_learner_summary(jsonb),
  public.org_create(text), public.org_mine(), public.org_invite_create(uuid, text, int), public.org_invites(uuid),
  public.learner_redeem_invite(text), public.learner_links(), public.learner_revoke(uuid),
  public.org_roster(uuid), public.org_learner_detail(uuid, uuid),
  public.org_note_create(uuid, uuid, text), public.org_assignment_create(uuid, uuid, text, text)
  from public, anon;
grant execute on function
  public.put_learner_summary(jsonb),
  public.org_create(text), public.org_mine(), public.org_invite_create(uuid, text, int), public.org_invites(uuid),
  public.learner_redeem_invite(text), public.learner_links(), public.learner_revoke(uuid),
  public.org_roster(uuid), public.org_learner_detail(uuid, uuid),
  public.org_note_create(uuid, uuid, text), public.org_assignment_create(uuid, uuid, text, text)
  to authenticated;
