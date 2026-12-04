/* Two-way messages between a learner and the staff of a school they are linked to.
 *
 * This is the first place where one person's free text is stored and shown to another, so it is also the
 * first place where the honest answer is "the operator can read this". It is NOT end-to-end encrypted, and
 * nothing in the interface may claim that it is. Server-side moderation and end-to-end encryption are
 * mutually exclusive: a server that cannot read a message cannot filter it. The decision here is to keep
 * the messages readable so they can be filtered and reported — see ADR-0012.
 *
 * Three consequences are enforced below rather than promised:
 *   - the thread lives and dies with the consent. Revoking the link deletes it (learner_revoke, rewritten
 *     at the bottom of this file). The learner's own progress is untouched; it was never the school's.
 *   - only the learner and the staff of that one school can read a thread, and nobody can read it after
 *     revocation, because the rows are gone.
 *   - a report is a row, not a mailbox. A learner can report a message without asking anyone's permission,
 *     and reporting does not require the operator to be watching.
 */

-- ================================================================ the thread
create table public.message (
  id         bigserial primary key,
  org_id     uuid not null references public.org on delete cascade,
  learner_id uuid not null references auth.users on delete cascade,
  author     uuid not null references auth.users on delete set null,
  from_staff boolean not null,                   -- stored, not derived: the author may later leave the school
  body       text not null check (char_length(btrim(body)) between 1 and 2000),
  created_at timestamptz not null default now(),
  read_at    timestamptz                         -- set by the recipient, not the sender
);
create index message_thread_idx on public.message (org_id, learner_id, created_at);
alter table public.message enable row level security;   -- no policy, no grant: deny by default

/* A learner can report a message without an adult's help. Nothing here is visible to the school. */
create table public.message_report (
  id         bigserial primary key,
  message_id bigint not null references public.message on delete cascade,
  reporter   uuid not null references auth.users on delete cascade,
  reason     text not null check (reason in ('harassment', 'inappropriate', 'spam', 'other')),
  note       text check (char_length(btrim(note)) between 1 and 1000),
  created_at timestamptz not null default now(),
  unique (message_id, reporter)
);
alter table public.message_report enable row level security;

/* Words the operator will not carry. Empty by default, and deliberately so: an empty table is honest,
   whereas a shipped word list implies a level of protection a word list cannot give. It stops the lazy
   and the accidental. It does not stop anyone who means harm, and the interface must not suggest it does. */
create table public.banned_word (
  word    text primary key check (char_length(btrim(word)) between 2 and 64),
  added_at timestamptz not null default now()
);
alter table public.banned_word enable row level security;

-- ================================================================ helpers (private: off /rest/v1/rpc/)
/* Rejects what no legitimate message contains: control characters, and the invisible code points used to
   spoof text. Mirrors private.valid_display_name, and is locale-independent for the same reason — the test
   cluster runs in the C locale, where [[:alpha:]] rejects "Åsa". */
create function private.clean_message(p_body text) returns boolean
language plpgsql immutable set search_path = '' as $$
declare b text := btrim(coalesce(p_body, ''));
begin
  if char_length(b) < 1 or char_length(b) > 2000 then return false; end if;
  -- C0/C1 controls, apart from newline and tab, plus zero-width and bidi-override characters
  if b ~ ('[' || E'\u0001-\u0008\u000B\u000C\u000E-\u001F\u007F-\u009F' ||
                 E'­͏᠎​‌‍‎‏‪-‮⁠-⁤⁪-⁯' ||
                 E'﻿￹-￻' || ']') then
    return false;
  end if;
  return true;
end $$;

create function private.has_banned_word(p_body text) returns boolean
language sql stable set search_path = '' as $$
  select exists (
    select 1 from public.banned_word w
     where position(lower(w.word) in lower(coalesce(p_body, ''))) > 0)
$$;

/* Both sides of a thread, in one place, so every function agrees on who the two parties are. */
create function private.in_thread(p_org uuid, p_learner uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select auth.uid() is not null and exists (
    select 1 from public.learner_link l
     where l.org_id = p_org and l.learner_id = p_learner and l.revoked_at is null
       and (l.learner_id = auth.uid() or private.is_staff(p_org)))
$$;

-- ================================================================ the API
/* Returns a status row rather than raising, because a raise rolls back the rate-limit row it just wrote —
   the mistake that silently disabled the invite-code limiter. Reasons are deliberately coarse on the way
   out: "rejected" tells a sender nothing about which word tripped the filter. */
create function public.message_send(p_org uuid, p_learner uuid, p_body text)
returns table (ok boolean, reason text, message_id bigint)
language plpgsql security definer set search_path = '' as $$
declare staff boolean; recent int;
begin
  if not private.in_thread(p_org, p_learner) then
    return query select false, 'no_thread'::text, null::bigint; return;
  end if;
  if not private.clean_message(p_body) then
    return query select false, 'rejected'::text, null::bigint; return;
  end if;
  if private.has_banned_word(p_body) then
    return query select false, 'rejected'::text, null::bigint; return;
  end if;
  select count(*) into recent from public.message m
   where m.author = auth.uid() and m.created_at > now() - interval '1 minute';
  if recent >= 20 then
    return query select false, 'too_many'::text, null::bigint; return;
  end if;
  staff := private.is_staff(p_org);
  return query
    insert into public.message (org_id, learner_id, author, from_staff, body)
    values (p_org, p_learner, auth.uid(), staff, btrim(p_body))
    returning true, null::text, public.message.id;
end $$;

/* The thread. Staff reading it is logged, the same as opening the learner's profile: the learner can see
   every look, and a message thread is a look. */
create function public.message_thread(p_org uuid, p_learner uuid, p_since bigint default 0)
returns table (id bigint, from_staff boolean, body text, created_at timestamptz, read_at timestamptz, mine boolean)
language plpgsql security definer set search_path = '' as $$
begin
  if not private.in_thread(p_org, p_learner) then raise exception 'no thread' using errcode = '42501'; end if;
  if private.is_staff(p_org) then
    insert into public.access_log (org_id, learner_id, actor, action)
      values (p_org, p_learner, auth.uid(), 'messages_read');
  end if;
  return query
    select m.id, m.from_staff, m.body, m.created_at, m.read_at, m.author = auth.uid()
      from public.message m
     where m.org_id = p_org and m.learner_id = p_learner and m.id > p_since
     order by m.id;
end $$;

/* Marks what the caller received, never what they sent. */
create function public.message_mark_read(p_org uuid, p_learner uuid) returns int
language plpgsql security definer set search_path = '' as $$
declare n int; staff boolean;
begin
  if not private.in_thread(p_org, p_learner) then raise exception 'no thread' using errcode = '42501'; end if;
  staff := private.is_staff(p_org);
  update public.message m set read_at = now()
   where m.org_id = p_org and m.learner_id = p_learner and m.read_at is null and m.from_staff <> staff;
  get diagnostics n = row_count;
  return n;
end $$;

/* Unread counts, so neither side has to fetch whole threads to find out whether anything arrived. */
create function public.message_unread()
returns table (org_id uuid, learner_id uuid, unread bigint)
language plpgsql security definer set search_path = '' as $$
begin
  if auth.uid() is null then raise exception 'not signed in' using errcode = '42501'; end if;
  return query
    select m.org_id, m.learner_id, count(*)
      from public.message m
      join public.learner_link l on l.org_id = m.org_id and l.learner_id = m.learner_id and l.revoked_at is null
     where m.read_at is null
       and ((m.learner_id = auth.uid() and m.from_staff) or (private.is_staff(m.org_id) and not m.from_staff))
     group by m.org_id, m.learner_id;
end $$;

/* Reporting needs no permission and tells the school nothing. */
create function public.message_report_create(p_message bigint, p_reason text, p_note text default null)
returns boolean
language plpgsql security definer set search_path = '' as $$
declare m record;
begin
  select org_id, learner_id into m from public.message where id = p_message;
  if m is null or not private.in_thread(m.org_id, m.learner_id) then
    raise exception 'no such message' using errcode = '42501';
  end if;
  insert into public.message_report (message_id, reporter, reason, note)
  values (p_message, auth.uid(), p_reason, nullif(btrim(coalesce(p_note, '')), ''))
  on conflict (message_id, reporter) do nothing;
  return true;
end $$;

-- ================================================================ revocation deletes the thread
/* Rewritten: the learner was told the shared chat disappears when they disconnect, so it has to. Their own
   progress is untouched — it never belonged to the school. The access-log entry stays, so the learner keeps
   a record that the link existed and when it ended. */
create or replace function public.learner_revoke(p_org uuid) returns void
language plpgsql security definer set search_path = '' as $$
begin
  if auth.uid() is null then raise exception 'not signed in' using errcode = '42501'; end if;
  update public.learner_link set revoked_at = now()
    where learner_id = auth.uid() and org_id = p_org and revoked_at is null;
  if found then
    -- the shared thread and anything hanging off it; reports cascade from the messages
    delete from public.message where org_id = p_org and learner_id = auth.uid();
    delete from public.teacher_note where org_id = p_org and learner_id = auth.uid();
    delete from public.assignment where org_id = p_org and learner_id = auth.uid();
    insert into public.access_log (org_id, learner_id, actor, action)
      values (p_org, auth.uid(), auth.uid(), 'consent_revoked');
  end if;
end $$;

-- ================================================================ grants
revoke all on function private.clean_message(text), private.has_banned_word(text),
  private.in_thread(uuid, uuid) from public, anon, authenticated;
revoke all on function
  public.message_send(uuid, uuid, text), public.message_thread(uuid, uuid, bigint),
  public.message_mark_read(uuid, uuid), public.message_unread(),
  public.message_report_create(bigint, text, text)
  from public, anon;
grant execute on function
  public.message_send(uuid, uuid, text), public.message_thread(uuid, uuid, bigint),
  public.message_mark_read(uuid, uuid), public.message_unread(),
  public.message_report_create(bigint, text, text)
  to authenticated;
