-- Learner document v4 adds `levels`: the roadmap's (packages/core/src/roadmap.js) record of what has
-- actually been played — per level id, the best score ever reached (0–100), whether it has ever been
-- passed, and how many times it has been attempted. The roadmap's level-unlock logic is a pure function
-- of this map; nothing about "unlocked" is stored anywhere, only what was actually answered. Without this
-- migration a v4 client could not sync at all (the validator rejects unknown keys).
--
-- v2 and v3 are still accepted, same reasoning as 20261204000001_learner_days.sql: a tab that has not
-- reloaded yet keeps working, and the client merges local with server before pushing, so its own level
-- history comes back on the next write from an up-to-date tab.
--
-- Level ids are `rm.<area>.lNN` (a regular level) or `rm.<area>.exam` (that area's chapter test) — see
-- roadmap.js's levelId()/examId(). `<area>` is one of the five official areas, same charset as `topic_re`
-- below, so the regex is deliberately looser than an exact area list: a future area needs no migration.

create or replace function public.validate_learner_state(s jsonb) returns void
language plpgsql immutable set search_path = public as $$
declare
  k text; v jsonb; n int;
  fact_re constant text := '^rf\.[a-z]+\.[a-z0-9-]+\.[a-z0-9-]+$';
  topic_re constant text := '^[a-z0-9-]{1,40}$';
  day_re constant text := '^[0-9]{4}-[0-9]{2}-[0-9]{2}$';
  level_re constant text := '^rm\.[a-z]+\.(l[0-9]{2}|exam)$';
begin
  if s is null or jsonb_typeof(s) <> 'object' then raise exception 'learner state must be an object' using errcode = '22023'; end if;
  for k in select jsonb_object_keys(s) loop
    if k not in ('v', 'thetas', 'attempts', 'srs', 'last', 'seen', 'answered', 'days', 'levels') then
      raise exception 'unknown key %', left(k, 40) using errcode = '22023';
    end if;
  end loop;
  if jsonb_typeof(s -> 'v') is distinct from 'number' or (s ->> 'v')::numeric not in (2, 3, 4) then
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

  -- days is optional (absent in v2 documents)
  if s ? 'days' then
    if jsonb_typeof(s -> 'days') <> 'object' then raise exception 'days must be an object' using errcode = '22023'; end if;
    select count(*) into n from jsonb_object_keys(s -> 'days');
    if n > 400 then raise exception 'too many days' using errcode = '22023'; end if;
    for k, v in select * from jsonb_each(s -> 'days') loop
      if k !~ day_re or jsonb_typeof(v) <> 'number' or (v #>> '{}')::numeric not between 1 and 100000
         or (v #>> '{}')::numeric <> trunc((v #>> '{}')::numeric) then
        raise exception 'bad days entry' using errcode = '22023';
      end if;
    end loop;
  end if;

  -- levels is optional too (absent in v2/v3 documents)
  if s ? 'levels' then
    if jsonb_typeof(s -> 'levels') <> 'object' then raise exception 'levels must be an object' using errcode = '22023'; end if;
    select count(*) into n from jsonb_object_keys(s -> 'levels');
    if n > 500 then raise exception 'too many levels' using errcode = '22023'; end if;
    for k, v in select * from jsonb_each(s -> 'levels') loop
      if k !~ level_re or jsonb_typeof(v) <> 'object'
         or jsonb_typeof(v -> 'best') is distinct from 'number' or (v ->> 'best')::numeric not between 0 and 100
         or jsonb_typeof(v -> 'passed') is distinct from 'boolean'
         or jsonb_typeof(v -> 'attempts') is distinct from 'number' or (v ->> 'attempts')::numeric not between 0 and 100000
         or (v ->> 'attempts')::numeric <> trunc((v ->> 'attempts')::numeric) then
        raise exception 'bad levels entry' using errcode = '22023';
      end if;
    end loop;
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
