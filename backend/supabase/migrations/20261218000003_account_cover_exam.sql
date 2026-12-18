-- account_delete() and account_export() learn about the exam tables of 20261218000002 (ADR-0013).
-- Separate from that migration on purpose: these functions also touch the message tables, which are held back from
-- the live project until D3, so this file goes live with that chain while 20261218000002 can go live on its own.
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
