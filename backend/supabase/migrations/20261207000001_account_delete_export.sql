-- Account deletion and data export (WORKPLAN S3). Required before real users, and Apple requires in-app
-- account deletion for any app that has accounts, which gates the store submission too.
--
-- Why this cannot just be "delete the auth.users row and let ON DELETE CASCADE handle it": the client has
-- no way to delete an auth.users row at all. Only the Supabase admin API can do that, and the admin API
-- needs the service_role key, which never reaches the browser (see docs/design/adr/0010, the note on
-- delete_learner()). So account_delete() does the admin API's job itself, as a SECURITY DEFINER function an
-- authenticated caller may invoke on their own account only (auth.uid(), never a parameter): it removes
-- every row this account owns, across every table that references auth.users, and only then deletes the
-- auth.users row — which a function owned by the migration role may do directly in SQL, unlike the client.
--
-- A bug found while writing this: public.org.created_by is declared
--   "not null references auth.users on delete set null"
-- which is self-contradicting — SET NULL on a NOT NULL column raises not_null_violation the moment anyone
-- who created a school has their auth.users row removed. Nothing exercised that path before now. Fixed
-- below by dropping the NOT NULL, which is what "on delete set null" already implied.
alter table public.org alter column created_by drop not null;

-- A sole owner's account cannot simply vanish out from under a school that still has staff or learners
-- attached to it — their links, notes and access history would go with it, silently, for people who never
-- asked to be deleted. account_delete() refuses in that case; the caller must hand off ownership or let the
-- other members/learners disconnect first. A school with nobody else attached is deleted along with the
-- account that made it, since nothing else in the system depends on it.
create function private.blocking_org(p_uid uuid) returns uuid
language sql stable security definer set search_path = '' as $$
  select o.id
  from public.org o
  where o.id in (select org_id from public.org_member where user_id = p_uid and role = 'owner')
    and not exists (select 1 from public.org_member other
                     where other.org_id = o.id and other.user_id <> p_uid and other.role = 'owner')
    and (
      exists (select 1 from public.org_member m where m.org_id = o.id and m.user_id <> p_uid)
      or exists (select 1 from public.learner_link l where l.org_id = o.id and l.revoked_at is null)
    )
  limit 1
$$;

/* Deletes every row this account owns and then the account itself. Idempotent is not the goal here — it
 * either does the whole thing or raises and changes nothing, because it runs in one transaction. */
create function public.account_delete() returns void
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
create function public.account_export() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); result jsonb;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;

  select jsonb_build_object(
    'exported_at', now(),
    'profile', (select to_jsonb(p) - 'user_id' from public.profile p where p.user_id = uid),
    'learner_state', (select jsonb_build_object('rev', rev, 'state', state, 'updated_at', updated_at)
                       from public.learner_state where user_id = uid),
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

revoke all on function private.blocking_org(uuid) from public, anon, authenticated;
revoke all on function public.account_delete(), public.account_export() from public, anon;
grant execute on function public.account_delete(), public.account_export() to authenticated;
