-- A late exam answer must not replace a newer one (docs/review/app-faults-3.md, finding 1).
--
-- The app sends one answer at a time, but a request from a page that has closed can still arrive after a newer one.
-- The app now numbers the learner's choices within a session and sends the number along; an older number is ignored.
-- It is accepted silently, because the app has nothing to correct: the newer answer is already here.
--
-- p_rev may be left out: pages opened before this change send no number and work as before (the last to arrive counts).

alter table public.exam_session_answer add column rev int not null default 0 check (rev >= 0);

drop function public.exam_answer(uuid, text, text);
create function public.exam_answer(p_session uuid, p_item text, p_option text, p_rev int default null) returns void
language plpgsql security definer set search_path = '' as $$
declare uid uuid := auth.uid(); s public.exam_session;
begin
  if uid is null then raise exception 'not signed in' using errcode = '42501'; end if;
  -- someone else's session reads exactly like no session
  select * into s from public.exam_session es where es.id = p_session and es.user_id = uid for update;
  if not found then raise exception 'no such session' using errcode = 'P0002'; end if;
  if s.finished_at is not null then raise exception 'session already finished' using errcode = '55000'; end if;
  if now() > s.deadline then raise exception 'time is up' using errcode = '55000'; end if;
  if p_item is null or not (p_item = any (s.item_ids)) then raise exception 'item not in this session' using errcode = '22023'; end if;
  if p_option is null or not exists (select 1 from private.answer_key k where k.item_id = p_item and p_option = any (k.options)) then
    raise exception 'unknown option' using errcode = '22023';
  end if;
  if p_rev < 0 then raise exception 'bad revision' using errcode = '22023'; end if;
  insert into public.exam_session_answer as a (session_id, item_id, option, rev) values (p_session, p_item, p_option, coalesce(p_rev, 0))
    on conflict on constraint exam_session_answer_pkey do update
      set option = excluded.option, answered_at = now(), rev = greatest(a.rev, excluded.rev)
      where p_rev is null or excluded.rev >= a.rev;
end $$;

revoke all on function public.exam_answer(uuid, text, text, int) from public, anon;
grant execute on function public.exam_answer(uuid, text, text, int) to authenticated;
