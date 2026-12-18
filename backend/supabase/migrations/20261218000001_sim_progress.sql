-- Driving-scenario progress sync (ADR-0016 §4). One JSON document per user, written only by the 3D game, holding
-- the graded drives of guided scenarios - the same shape as SimCore's CourseProgress:
--   {"v":1,"results":{"sc.<area>.<name>":{"best":0..100,"passed":bool,"attempts":0..10000}}}
-- Kept apart from learner_state on purpose: the game never reads, merges or rewrites the theory model to save a
-- drive, so a bug on one side cannot damage the other. Same pattern as learner_state (ADR-0010): clients may only
-- SELECT their own row, every write goes through put_sim_progress() with optimistic concurrency, the document is
-- validated strictly so the column cannot be used as free storage.
-- Nothing here is visible to a driving school.

create table public.sim_progress (
  user_id    uuid primary key references auth.users on delete cascade,
  rev        int  not null default 1 check (rev >= 1),
  progress   jsonb not null check (jsonb_typeof(progress) = 'object' and pg_column_size(progress) <= 20000),
  updated_at timestamptz not null default now()
);
alter table public.sim_progress enable row level security;
revoke all on public.sim_progress from anon, authenticated;
grant select on public.sim_progress to authenticated;
create policy sim_progress_own on public.sim_progress for select to authenticated using (user_id = auth.uid());

-- Strict: exactly {v, results}; v = 1; at most 100 scenarios; ids sc.<area>.<name>; each result exactly
-- {best, passed, attempts} with best an integer 0-100, passed a boolean and attempts an integer 0-10000.
create function private.validate_sim_progress(p jsonb) returns void
language plpgsql immutable set search_path = '' as $$
declare k text; v jsonb; n int;
begin
  if p is null or jsonb_typeof(p) <> 'object' then raise exception 'progress must be an object' using errcode = '22023'; end if;
  for k in select jsonb_object_keys(p) loop
    if k not in ('v', 'results') then raise exception 'unknown key %', left(k, 40) using errcode = '22023'; end if;
  end loop;
  if jsonb_typeof(p -> 'v') is distinct from 'number' or (p ->> 'v')::numeric <> 1 then
    raise exception 'unsupported version' using errcode = '22023';
  end if;
  if jsonb_typeof(p -> 'results') is distinct from 'object' then raise exception 'results must be an object' using errcode = '22023'; end if;
  select count(*) into n from jsonb_object_keys(p -> 'results');
  if n > 100 then raise exception 'too many scenarios' using errcode = '22023'; end if;
  for k, v in select * from jsonb_each(p -> 'results') loop
    -- explicit ASCII sets, not character classes: the C-locale lesson in CLAUDE.md
    if k !~ '^sc\.[a-z]{1,20}\.[a-z0-9-]{1,40}$' then raise exception 'bad scenario id' using errcode = '22023'; end if;
    if jsonb_typeof(v) <> 'object' or (select count(*) from jsonb_object_keys(v)) <> 3
       or not (v ? 'best' and v ? 'passed' and v ? 'attempts') then
      raise exception 'bad result for %', k using errcode = '22023';
    end if;
    if jsonb_typeof(v -> 'best') <> 'number' or (v ->> 'best')::numeric not between 0 and 100
       or (v ->> 'best')::numeric <> trunc((v ->> 'best')::numeric) then
      raise exception 'best out of range' using errcode = '22023';
    end if;
    if jsonb_typeof(v -> 'passed') <> 'boolean' then raise exception 'passed must be a boolean' using errcode = '22023'; end if;
    if jsonb_typeof(v -> 'attempts') <> 'number' or (v ->> 'attempts')::numeric not between 0 and 10000
       or (v ->> 'attempts')::numeric <> trunc((v ->> 'attempts')::numeric) then
      raise exception 'attempts out of range' using errcode = '22023';
    end if;
  end loop;
end $$;

-- The only write path. Revision 0 creates the row; otherwise the caller must name the revision they read.
-- Returns the new revision. Raises 40001 on a stale revision, so the client pulls, merges and retries.
create function public.put_sim_progress(p_progress jsonb, p_expected_rev int) returns int
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); new_rev int;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  if p_expected_rev is null or p_expected_rev < 0 then raise exception 'bad revision' using errcode = '22023'; end if;
  perform private.validate_sim_progress(p_progress);
  if p_expected_rev = 0 then
    insert into public.sim_progress (user_id, progress) values (uid, p_progress)
      on conflict on constraint sim_progress_pkey do nothing
      returning rev into new_rev;
  else
    update public.sim_progress set progress = p_progress, rev = rev + 1, updated_at = now()
      where user_id = uid and rev = p_expected_rev
      returning rev into new_rev;
  end if;
  if new_rev is null then raise exception 'revision conflict' using errcode = '40001'; end if;
  return new_rev;
end $$;

revoke all on function private.validate_sim_progress(jsonb), public.put_sim_progress(jsonb, int) from public, anon, authenticated;
grant execute on function public.put_sim_progress(jsonb, int) to authenticated;

-- account_delete() and account_export() learn about the new table (tests/80_account.sql fails otherwise).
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
