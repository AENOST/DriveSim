-- A linked school may see a learner's server-marked Provläge results (ADR-0013 follow-up, ADR-0011 consent rules).
--
-- This is a new kind of data, so it gets its own consent: linking to a school does NOT share exam results. The
-- learner turns sharing on per school (learner_set_exam_sharing), can turn it off again at any time, and it ends
-- by itself when the link is revoked or renewed: sharing counts only if it was turned on at or after the current
-- consent (share_exams_at >= consented_at), so re-linking later never revives an old choice.
--
-- What a school sees: date, score, total, pass mark and pass/fail of finished sessions. Never the items, the
-- answers or unfinished sessions. Each read that reveals results is logged in access_log ('exams_read'), which the
-- learner can see. These results were computed on the server; what the teacher view says about the practice
-- figures ("self-reported") does not change.

alter table public.learner_link add column share_exams_at timestamptz;

/* Turn sharing of server-marked Provläge results with one school on or off. Only the learner, only for a live link. */
create function public.learner_set_exam_sharing(p_org uuid, p_share boolean) returns void
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid();
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  if p_share is null then raise exception 'say yes or no' using errcode = '22023'; end if;
  update public.learner_link set share_exams_at = case when p_share then now() else null end
    where learner_id = uid and org_id = p_org and revoked_at is null;
  if not found then raise exception 'no live link to that school' using errcode = 'P0002'; end if;
  insert into public.access_log (org_id, learner_id, actor, action)
    values (p_org, uid, uid, case when p_share then 'exam_sharing_on' else 'exam_sharing_off' end);
end $$;

/* What a school sees: whether the learner shares exam results with it, and if so the finished sessions, newest first. */
create function public.org_learner_exams(p_org uuid, p_learner uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_shared boolean;
begin
  if not private.may_see(p_org, p_learner) then raise exception 'no access to that learner' using errcode = '42501'; end if;
  select l.share_exams_at is not null and l.share_exams_at >= l.consented_at into v_shared
    from public.learner_link l where l.org_id = p_org and l.learner_id = p_learner and l.revoked_at is null;
  if not coalesce(v_shared, false) then
    return jsonb_build_object('shared', false, 'results', '[]'::jsonb);
  end if;
  insert into public.access_log (org_id, learner_id, actor, action) values (p_org, p_learner, auth.uid(), 'exams_read');
  return jsonb_build_object('shared', true, 'results',
    (select coalesce(jsonb_agg(jsonb_build_object('finished_at', x.finished_at, 'score', x.score, 'total', x.total,
                                                  'pass_mark', x.pass_mark, 'passed', x.passed) order by x.finished_at desc), '[]'::jsonb)
     from (select es.finished_at, es.score, es.total, es.pass_mark, es.passed
             from public.exam_session es
            where es.user_id = p_learner and es.finished_at is not null
            order by es.finished_at desc limit 20) x));
end $$;

revoke all on function public.learner_set_exam_sharing(uuid, boolean), public.org_learner_exams(uuid, uuid) from public, anon;
grant execute on function public.learner_set_exam_sharing(uuid, boolean), public.org_learner_exams(uuid, uuid) to authenticated;
