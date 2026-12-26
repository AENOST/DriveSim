# ADR-0013 — Server-scored exam answers

Status: **Accepted 2026-12-18** (Kirill), with the amendments in "Amendments at acceptance" at the end, which take
precedence over the text above them where the two differ.
Supersedes nothing. Narrows nothing directly, but changes what `apps/web/js/exam.js` is allowed to do.

## Context

`packages/core/src/exam.js`'s `assemble()` already excludes the answer key from its output by design — that
part was built right from the start. `packages/core/src/scoring.js`'s `score()` is already a pure function
that takes `keys` as an external argument, with a comment anticipating this exact change: "Scoring is done
where the key lives (server / Edge Function; offline: after the key is released)." Neither of those was ever
finished. Today `apps/web/js/exam.js` reads `keys[id] = byId.get(id).correct` straight out of
`window.DSBank` — the generated bundle — and `score()` runs in the browser with those keys. `grep` on
`apps/web/js/generated/exam-bundle.js` shows the literal values: `"correct":"b"`, `"correct":"c"`, one per
item, present for all 314 items, shipped to every client.

Two different things are wrong with that, and they call for different fixes:

1. **A learner can read the answer key.** Open devtools, find the item, read `correct`. This lets someone
   get a question right without knowing the rule.
2. **A learner can fabricate the score itself.** `score()` is a plain JS function running in a page the
   learner's own browser controls. Nothing stops a determined person from calling it with `answers` they
   never gave and `keys` of their own choosing, and getting back any pass/fail they like — not "the right
   answer", but an arbitrary reported result, with no correspondence to anything they actually answered.

This ADR is about closing (2). It cannot fully close (1), and says so rather than implying otherwise —
see "What this does not fix," below.

The readiness figure shown to driving schools is already labelled "self-reported practice" rather than
"measured" (CLAUDE.md §4), which is an honest description of the *practice*/weak-point side of the app. The
Provläge exam result is different: it's presented as the thing that stands in for a real test. If its score
can be fabricated client-side, the "self-reported" label undersells the problem — this isn't an optimistic
self-estimate, it's a number with no server-side origin at all.

## Decision

**The server becomes the sole source of truth for an exam session's score and pass/fail.** The client keeps
doing what it is good at — assembling a blueprint-correct draw, rendering items, collecting answers — but
the number that gets written down and shown to anyone other than the learner comes from a server function
that holds its own copy of the keys and computes the result itself, independent of whatever the client
claims.

### Shape

1. **`private.item_key` (new table): `item_id text primary key, correct text not null`.** Lives in the
   `private` schema like other RPC-unreachable helpers (CLAUDE.md §4's security posture). Populated from the
   question bank's `correct` field by a new emission mode in `scripts/build-bank-sql.js` (or a sibling
   script) — the same source of truth the generated web bundle currently draws from, but routed to a table
   `revoke all ... from public, anon` reaches only through functions, never through `/rest/v1/`.

2. **`exam_session` table.** `id, learner_id references auth.users, blueprint_id, item_ids text[],
   option_order jsonb, started_at, finished_at, state ('in_progress'|'finished'), score int, pass boolean`.

3. **`exam_start(p_blueprint, p_item_ids, p_seed)`.** The client still runs `assemble()` locally, exactly as
   today — item ids and their order are not secret; they're on screen regardless. What changes is that the
   client now *submits* the drawn `item_ids` to this RPC instead of silently trusting its own draw. The
   function validates the submission against `item_meta` and `exam_cell`/`blueprint_meta` (already in the
   DB, per the existing readiness design) before accepting: right count per (area, difficulty) cell, no
   duplicate ids, ids that actually exist. Only once that passes does it write the `exam_session` row and
   return the session id. This is the part that matters for integrity, not reproducing the draw server-side:
   a client that proposes a non-blueprint-shaped set of items (all easy, all one area) gets refused before a
   session even exists, so the score, once computed, means what the blueprint says it should mean.

4. **`exam_answer(p_session, p_item, p_option)`.** Appends one answer, scoped to `p_session`'s owner via
   `auth.uid()`. Returns an acknowledgement only — never correctness. No mid-exam feedback, same as a real
   test and same as the app's own current UX.

5. **`exam_finish(p_session)`.** Looks up every submitted answer for the session, joins against
   `private.item_key`, computes score and pass/fail with the existing blueprint pass threshold
   (`PROVLÄGE: 65 questions, pass at 52`, per CLAUDE.md §7), writes `score`, `pass`, `finished_at`, and
   `state = 'finished'` onto the session row, and returns that result to the caller. This is the only place
   a number reaches the client claiming to be "the score" — and it is read back from what was just written,
   not computed by trusting anything the client sent except the raw per-item answers.

`apps/web/js/exam.js` stops calling `Core.score()` for Provläge sessions. `packages/core/src/scoring.js`'s
`score()` doesn't go away — it still runs client-side for *practice*/weak-point mode, where instant
right/wrong feedback per question is the whole point and the result was never going to a school. Only the
Provläge path moves.

### The offline/PWA trade-off — decided explicitly, as WORKPLAN asked

**Provläge (the scored exam) requires network connectivity for each of the three RPCs above. Practice and
weak-point training keep working fully offline**, using the existing bundle and client-side `score()`,
exactly as today.

This is a real cost: the app's longer-term ambition includes a store listing (Kirill's "framtiden ... Google
Play och Apple Store"), and an offline-capable exam mode would have been a nicer story for that. But a
server-verified score and an offline score are mutually exclusive in the same way E2EE and moderation were
in ADR-0012 — the server cannot vouch for a number it never saw computed, and a device with no network has
nothing to ask. Practice mode doesn't need the guarantee, because nothing downstream treats it as measured;
Provläge does, because the whole point of S4 is that something downstream (the school, eventually) can trust
it. Decide one way or the other, not both: this ADR decides offline stays with practice.

### What this does not fix

Splitting content from keys at the bundle level — so that `exam-bundle.js` never contains `correct` for
*any* item, practice included — is a larger change to how content is distributed (a public content bundle
plus a server-only key store, fetched instead of shipped) and is explicitly **out of scope here**. Until that
lands, a sufficiently motivated learner can still read `correct` out of the practice bundle in devtools for
any item, including ones that later get drawn into their own Provläge session, and go into the exam already
knowing the answer to that item. This ADR does not claim to stop that, and nothing in its wording should be
read as implying otherwise. What it does stop is a learner fabricating a session's score outright, irrespective of what they actually answered — that is the gap CLAUDE.md flags as the integrity problem, and it is
the one this record closes. Full key/content separation is worth its own future ADR if it's ever wanted, with
its own honest accounting of the cost (every item becomes a network fetch, including in practice mode, which
reopens the offline question this one just closed for practice).

## Consequences

- New migration: `private.item_key`, `exam_session`, three new functions, each with `search_path` pinned and
  an explicit `revoke all ... from public, anon` per new function (Scar: Postgres grants EXECUTE to PUBLIC by
  default).
- `scripts/build-bank-sql.js` (or a new sibling script) gets a second emission mode that writes
  `private.item_key` from the bank's `correct` field — this is new surface area for the "don't invent data,
  don't leak keys" rule to be checked against in review.
- `apps/web/js/exam.js` changes its Provläge path to call the three RPCs instead of `Core.score()`; the
  practice/weak-point path is untouched.
- New SQL test suite (`backend/supabase/tests/9x_exam_session.sql`, numbering TBD) needs to assert: a
  non-blueprint-shaped `item_ids` submission is refused by `exam_start`; `exam_answer` is scoped to the
  caller; `exam_finish` is idempotent (finishing twice doesn't rescored); and the obvious one — that
  `private.item_key` is unreachable from `anon`/`public` at all, the same generic "every table reachable only
  through a function" sweep the account-deletion suite already does.
- New Playwright suite (or an extension of `tests/e2e/exam.py`) needs a fake-Supabase mock that *refuses*
  what the real `exam_answer`/`exam_finish` would refuse — Scar: "a permissive mock is worse than no mock."
- Expect this to take more than one session: the migration, the SQL tests, the client rewrite, and the e2e
  coverage are each their own unit of review, and COLLABORATION.md rule 2 (one PR per piece of work, say
  what's still weak) applies to each.

## Open question for Kirill

None of D1–D5 block this directly, but one new question does: should a Provläge session started while
offline simply refuse to start (clear error, "you need a connection for a real exam attempt"), or should the
UI offer to fall back to an unscored practice run of the same blueprint shape? Either is honest; it's a
product call, not an integrity one, and it's cheaper to decide now than to retrofit once S1's chat UI is
already drawing on the same "what happens offline" pattern.

## Amendments at acceptance (2026-12-18)

**The open question, answered by Kirill: Provläge requires sign-in and a network connection.** Signed out or
offline, Provläge does not start; the screen says why and how to fix it (sign in / get online). There is no
unscored fallback for Provläge. Practice, weak-point training, Blixtprov and the roadmap are untouched and keep
working signed out and offline.

Changes to the shape above, found while building it:

1. **The key table is `private.answer_key (item_id text primary key, options text[], correct text)`**, not
   `private.item_key`. The core schema already has an unused `public.item_key` keyed by the uuid `item` table;
   the bank's ids are text (`q.fordon.001`), the same as `item_meta`. `options` lets `exam_answer` refuse an
   option id the item does not have. It is filled from a separate generated seed, `seed/keys.sql`, so that
   `seed/bank.sql` keeps its stated promise of carrying no keys.
2. **Answers live in their own table, `exam_session_answer (session_id, item_id, option)`**, one row per item,
   replaceable until the session is finished (a real test lets you change an answer). Clients cannot read it;
   the review after `exam_finish` is returned by that function.
   Since `20261226000001_exam_answer_order` the app numbers the choices of a session, and an answer with a lower
   number than the stored one is ignored, so a request that arrives late cannot replace a newer answer.
3. **A deadline.** `exam_session.deadline = started_at + blueprint minutes + 1 minute of grace`;
   `exam_answer` refuses after it. `blueprint_meta` gains `minutes`.
4. **A rate limit.** At most 30 sessions started per user per rolling hour, so the table cannot be flooded.
   Refused before anything is written (`53400`).
5. **`exam_finish` returns the review**: per item the chosen and the correct option, now that the session is
   over. It is idempotent: a second call returns the stored result and does not rescore.
6. **The server draws the items, not the client.** The original shape (§3) let the client run `assemble()` and
   submit the ids for a shape check. That leaves the choice of items within each (area, difficulty) cell to the
   client, so a learner could hand-pick items whose keys they already know. `exam_start(p_blueprint)` instead
   draws the planned number from every cell itself (ordered by `gen_random_uuid()`), shuffles the whole draw,
   and returns the ids with the session; the client only renders them from its bundle. Same cost, one hole fewer.
7. **Account deletion and export cover the new tables**, in a separate migration
   (`20261218000003_account_cover_exam`), because those functions also touch the message tables held back from
   the live project until D3. `20261218000002_exam_session` needs only tables that are live, so it can go live
   on its own; until the account migration follows, deleting an account still removes exam rows by cascade.
   **The Provläge client must not be deployed before `exam_session` and `seed/keys.sql` are live**, or Provläge
   stops working on the website. The WORKPLAN table "Live database vs main" tracks it.

**Not in this step:** showing server-verified Provläge results to a linked school, and changing the teacher
view's "self-reported" wording for them. That needs the consent rules of ADR-0011 applied to a new kind of
data, and is its own PR. Until it exists, nothing a school sees changes, and the wording stays as it is.

