-- Learner document v3 adds `days`: {"YYYY-MM-DD": answers that day}, which drives the streak and the daily
-- goal. The validator rejects unknown keys, so without this a v3 client could not sync at all.
--
-- v2 is still accepted: a tab that has not reloaded yet keeps working. Such a tab writes a document with no
-- `days`, but the client merges local with server before pushing, so its own day history comes back on the
-- next write from an up-to-date tab. Max-per-day merging makes that safe to repeat.
--
-- The 400-day cap is deliberately looser than the client's 90 (packages/core/src/learner.js MAX_DAYS): the
-- client clamps so a sync can never fail on data it produced itself, and the server's job here is only to
-- keep the document bounded.

create or replace function public.validate_learner_state(s jsonb) returns void
language plpgsql immutable set search_path = public as $$
declare
  k text; v jsonb; n int;
  fact_re constant text := '^rf\.[a-z]+\.[a-z0-9-]+\.[a-z0-9-]+$';
  topic_re constant text := '^[a-z0-9-]{1,40}$';
  day_re constant text := '^[0-9]{4}-[0-9]{2}-[0-9]{2}$';
begin
  if s is null or jsonb_typeof(s) <> 'object' then raise exception 'learner state must be an object' using errcode = '22023'; end if;
  for k in select jsonb_object_keys(s) loop
    if k not in ('v', 'thetas', 'attempts', 'srs', 'last', 'seen', 'answered', 'days') then
      raise exception 'unknown key %', left(k, 40) using errcode = '22023';
    end if;
  end loop;
  if jsonb_typeof(s -> 'v') is distinct from 'number' or (s ->> 'v')::numeric not in (2, 3) then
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
