# ADR-0012 — Messages between a learner and their driving school

Status: Accepted, backend implemented. Interface pending.
Supersedes nothing. Narrows ADR-0011.

## Context

ADR-0011 deliberately let the school see an enumerated projection and nothing else: no free text from the
learner ever left their device. The owner's judgement is that a one-way channel is not enough for people to
feel comfortable using the app, and that a conversation is what makes the link worth having. That is a
product decision, and it is accepted here. It costs something, and this record states the cost plainly rather
than leaving it to be discovered later.

The learners are typically 16 or 17 — a Swedish learner may begin theory and supervised driving at 16. The
other party is an adult instructor. The messages are stored on infrastructure the project operates.

## Decisions

**1. Not end-to-end encrypted, and the interface must never claim it is.**

End-to-end encryption and server-side moderation are mutually exclusive. A server that cannot read a message
cannot filter it, cannot act on a report, and cannot hand anything over if it is ever obliged to. The owner
asked for both; only one is possible. Moderation and reporting were chosen, so the messages stay readable by
the operator.

Three further reasons it would not have worked here even on its own terms: sign-in is a passwordless magic
link, so there is no secret to derive a key from; a school has several staff, so the key would have to be
distributed to a changing group; and a browser-held key is lost on every new device, which for an app meant
to work across phone and laptop means losing the thread constantly.

What is actually in place: TLS in transit, encryption at rest at the disk level, row-level security so only
the two parties can read a thread, and `search_path` pinned on every function. What is not in place is any
protection against the operator. The privacy text has to say so. Claiming E2EE and not having it would be
worse than claiming nothing.

**2. A disclaimer does not move the responsibility.**

The owner's intention was that the operator "does not bear responsibility for conversations in the app". A
terms clause cannot achieve that. Under the GDPR the operator is the controller for the message content it
stores, and a contract term does not transfer that. For the safeguarding of minors, a disclaimer has no
effect at all. What the app can honestly say is what it does: that messages are stored, who can read them,
how long they are kept, and how to report one. This is not legal advice and the wording needs a lawyer before
real learners use it.

**3. The automatic filter is a speed bump, not a guard.**

`banned_word` ships empty on purpose. A word list stops the lazy and the accidental; it does not stop anyone
who means harm — `70_messages.sql` asserts that spacing a banned word out walks straight past it, so that
nobody later mistakes the mechanism for protection. The checks that do carry weight are structural: length,
control characters, the invisible and bidi-override code points used to spoof text, and a per-author rate
limit. The sender is never told which word tripped the filter, because that only teaches evasion.

**4. The thread lives and dies with the consent.**

Revoking the link deletes the messages, the notes and the assignments. Not hidden — deleted. The learner is
told the shared chat disappears, so it has to. Their own progress is untouched: it never belonged to the
school. The access-log entry survives, so the learner keeps a record that the link existed and when it ended.

`learner_revoke` was rewritten for this and `70_messages.sql` asserts the rows are gone rather than merely
unreachable.

**5. Reporting needs no permission and tells the school nothing.**

A learner can file a report alone, and no client role can read `message_report` — including staff at the
learner's own school. This is also what the app stores will require of a user-generated-content feature:
Apple's review guidelines ask for a filter, a way to report, and a way to stop contact. The first two are
above; the third is revocation, which is stronger than a block because it ends the data sharing too.

## As built

| Object | What it does |
|---|---|
| `public.message` | The thread. RLS on, no policy, no grant — reachable only through the functions below. |
| `public.message_report` | A learner's report. Unreadable by every client role. |
| `public.banned_word` | Empty. The operator fills it. |
| `private.clean_message` | Length, control characters, invisible and bidi code points. Locale-independent. |
| `private.in_thread` | The single definition of who the two parties are. |
| `public.message_send` | Returns a status row; never raises, so a refusal cannot roll back the rows that count it. |
| `public.message_thread` | Both sides, and `mine`. A staff read is logged like opening a profile. |
| `public.message_mark_read` | Marks what the caller received, never what they sent. |
| `public.message_unread` | Counts, so neither side fetches a thread to find out whether anything arrived. |
| `public.message_report_create` | One report per person per message. |

## Open, and the owner's to decide

- Retention. Right now a thread lasts until revocation, which could be years. A cap needs choosing.
- Whether a 16-year-old consents alone, or whether a guardian is involved. Still open from ADR-0011, and a
  conversation raises the stakes.
- Who at the operator reads reports, and what happens next. A report nobody reads is worse than no report
  button, because it implies someone is watching.
- The privacy notice and the school DPA, with the storage and retention facts above written into them.
