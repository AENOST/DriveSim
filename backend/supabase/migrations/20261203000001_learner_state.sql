-- Learner-state sync (roadmap 1.5)  –  see docs/design/adr/0010-learner-state-sync.md.
-- One JSON document per user holds what the practice modes know about them (skill θ per topic, spaced-repetition
-- state per rule fact, seen questions). The client NEVER writes the table: it calls put_learner(), a SECURITY DEFINER
-- function that only ever touches the caller's own row, validates the whole document and uses optimistic concurrency
-- (expected revision) so two devices cannot silently overwrite each other.
-- This is deliberately separate from the relational skill / fact_schedule tables, which stay server-written for the
-- later server-scored engine.

create table public.learner_state (
  user_id    uuid primary key references auth.users on delete cascade,
  rev        int  not null default 1 check (rev >= 1),
  state      jsonb not null check (jsonb_typeof(state) = 'object' and pg_column_size(state) <= 200000),
  updated_at timestamptz not null default now()
);
alter table public.learner_state enable row level security;
revoke all on public.learner_state from anon, authenticated;
grant select on public.learner_state to authenticated;
create policy learner_state_own on public.learner_state for select to authenticated using (user_id = auth.uid());

-- ---------------------------------------------------------------- validation
-- Strict on purpose: unknown keys, wrong types, out-of-range numbers and oversized documents are rejected, so the
-- column cannot be used as free storage and a forged client cannot store absurd values.
create function public.validate_learner_state(s jsonb) returns void
language plpgsql immutable set search_path = public as $$
declare
  k text; v jsonb; n int;
  fact_re constant text := '^rf\.[a-z]+\.[a-z0-9-]+\.[a-z0-9-]+$';
  topic_re constant text := '^[a-z0-9-]{1,40}$';
begin
  if s is null or jsonb_typeof(s) <> 'object' then raise exception 'learner state must be an object' using errcode = '22023'; end if;
  for k in select jsonb_object_keys(s) loop
    if k not in ('v', 'thetas', 'attempts', 'srs', 'last', 'seen', 'answered') then
      raise exception 'unknown key %', left(k, 40) using errcode = '22023';
    end if;
  end loop;
  if jsonb_typeof(s -> 'v') is distinct from 'number' or (s ->> 'v')::numeric <> 2 then
    raise exception 'unsupported version' using errcode = '22023';
  end if;

  foreach k in array array['thetas', 'attempts', 'srs', 'last'] loop
    if jsonb_typeof(s -> k) is distinct from 'object' then raise exception '% must be an object', k using errcode = '22023'; end if;
  end loop;
  if jsonb_typeof(s -> 'seen') is distinct from 'array' then raise exception 'seen must be an array' using errcode = '22023'; end if;
  if jsonb_typeof(s -> 'answered') is distinct from 'number' or (s ->> 'answered')::numeric not between 0 and 10000000
     or (s ->> 'answered')::numeric <> trunc((s ->> 'answered')::numeric) then
    raise exception 'answered out of range' using errcode = '22023';
  end if;

  select count(*) into n from jsonb_object_keys(s -> 'thetas');
  if n > 200 then raise exception 'too many topics' using errcode = '22023'; end if;
  for k, v in select * from jsonb_each(s -> 'thetas') loop
    if k !~ topic_re or jsonb_typeof(v) <> 'number' or (v #>> '{}')::numeric not between -6 and 6 then
      raise exception 'bad theta entry' using errcode = '22023';
    end if;
  end loop;
  select count(*) into n from jsonb_object_keys(s -> 'attempts');
  if n > 200 then raise exception 'too many topics' using errcode = '22023'; end if;
  for k, v in select * from jsonb_each(s -> 'attempts') loop
    if k !~ topic_re or jsonb_typeof(v) <> 'number' or (v #>> '{}')::numeric not between 0 and 1000000
       or (v #>> '{}')::numeric <> trunc((v #>> '{}')::numeric) then
      raise exception 'bad attempts entry' using errcode = '22023';
    end if;
  end loop;

  select count(*) into n from jsonb_object_keys(s -> 'srs');
  if n > 3000 then raise exception 'too many facts' using errcode = '22023'; end if;
  for k, v in select * from jsonb_each(s -> 'srs') loop
    if k !~ fact_re or jsonb_typeof(v) <> 'object'
       or jsonb_typeof(v -> 'ease') is distinct from 'number'     or (v ->> 'ease')::numeric not between 1.3 and 3.0
       or jsonb_typeof(v -> 'interval') is distinct from 'number' or (v ->> 'interval')::numeric not between 0 and 3650
       or jsonb_typeof(v -> 'reps') is distinct from 'number'     or (v ->> 'reps')::numeric not between 0 and 10000
       or jsonb_typeof(v -> 'due') is distinct from 'number'      or (v ->> 'due')::numeric not between 0 and 4000000000000 then
      raise exception 'bad srs entry' using errcode = '22023';
    end if;
  end loop;
  select count(*) into n from jsonb_object_keys(s -> 'last');
  if n > 3000 then raise exception 'too many facts' using errcode = '22023'; end if;
  for k, v in select * from jsonb_each(s -> 'last') loop
    if k !~ fact_re or jsonb_typeof(v) <> 'number' or (v #>> '{}')::numeric not between 0 and 4000000000000 then
      raise exception 'bad last entry' using errcode = '22023';
    end if;
  end loop;

  if jsonb_array_length(s -> 'seen') > 5000 then raise exception 'too many seen items' using errcode = '22023'; end if;
  for v in select * from jsonb_array_elements(s -> 'seen') loop
    if jsonb_typeof(v) <> 'string' or (v #>> '{}') !~ '^q\.[a-z]+\.[0-9]{3,}$' then
      raise exception 'bad seen entry' using errcode = '22023';
    end if;
  end loop;
end $$;

-- ---------------------------------------------------------------- write path
-- p_expected_rev = 0 means "I have never synced" (create); otherwise the revision the client merged against.
-- A stale revision raises 40001 (serialization_failure); the client then re-reads, re-merges and retries.
create function public.put_learner(p_state jsonb, p_expected_rev int) returns int
language plpgsql security definer set search_path = public as $$
declare
  uid uuid := auth.uid();
  new_rev int;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  if p_expected_rev is null or p_expected_rev < 0 then raise exception 'bad revision' using errcode = '22023'; end if;
  perform public.validate_learner_state(p_state);

  if p_expected_rev = 0 then
    insert into public.learner_state (user_id, state) values (uid, p_state)
      on conflict (user_id) do nothing
      returning rev into new_rev;
  else
    update public.learner_state set state = p_state, rev = rev + 1, updated_at = now()
      where user_id = uid and rev = p_expected_rev
      returning rev into new_rev;
  end if;
  if new_rev is null then raise exception 'revision conflict' using errcode = '40001'; end if;
  return new_rev;
end $$;

-- "delete my synced data" (GDPR Art. 17 for this table; full account deletion needs the admin API, see ADR-0010)
create function public.delete_learner() returns void
language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is null then raise exception 'not signed in' using errcode = '42501'; end if;
  delete from public.learner_state where user_id = auth.uid();
end $$;

revoke all on function public.validate_learner_state(jsonb), public.put_learner(jsonb, int), public.delete_learner() from public, anon, authenticated;
grant execute on function public.put_learner(jsonb, int), public.delete_learner() to authenticated;
