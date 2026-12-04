# ADR-0011: Linking a learner to a driving school

- **Status:** Accepted. Backend implemented 2026-12-04 (`backend/supabase/migrations/20261204000002_driving_schools.sql`, 60 assertions in `backend/supabase/tests/50_driving_schools.sql`). No user interface yet, and **not to be used with real learners until the two open questions below are answered**.
- **Date:** 2026-12-03
- **Deciders:** Kirill

## Context
A driving school ("trafikskola") should be able to follow its students' progress in the app and adapt the
teaching to it. That is useful, and it is the first feature where one person's learning data is shown to
somebody else — so the design has to be settled before any code is written, not after.

Two things make this harder than it looks:

1. **The learner state is one opaque JSON document** (ADR-0010). If a school were given read access to that row,
   every field added to the document later would silently become visible to the school as well. Consent would
   then mean "whatever we store about you, forever".
2. **Many learners are 16–17.** A feature that shares a minor's performance with a commercial third party needs
   more care than a toggle.

## Decision

### Consent belongs to the learner, per school, and is revocable
A school can never attach itself to a learner. The school generates a **single-use, time-limited invite code**;
the learner enters it in the app and confirms a screen that lists, in plain words, exactly what the school will
see. Access is stored as a row the learner owns and can delete at any time.

### Share an enumerated projection, never the document
The school reads a **`learner_shared` view built field by field**, not `learner_state`. Adding a field to the
learner document must require a deliberate change here before any school can see it. First version:

| Shared | Not shared |
|---|---|
| Display name (ADR: the name rules exist partly for this) | E-mail address |
| Readiness estimate and per-area mastery | Individual answers, question by question |
| Number of answers, days active, last active date | Timestamps of every session |
| Which rule facts are due for repetition | Anything from the 3D game until it is designed too |

### Tables
```
org            (id, name, org_no, created_at)
org_member     (org_id, user_id, role: owner|teacher)        -- school staff
learner_link   (learner_id, org_id, scope, consented_at, revoked_at, invited_by)
org_invite     (code_hash, org_id, expires_at, used_at, created_by)
```
`learner_link` is the only thing that grants visibility, and only while `revoked_at is null`.

### Enforcement in the database, not in the UI
Staff get **no table grants** on learner data. Reads go through a `security definer` function that checks
`org_member` and a live `learner_link`, exactly as `put_learner()` already does for the learner's own writes.
The invite code is stored **hashed**, is long and random, and is rate-limited per account: an eight-character
code with no rate limit is a few hours of guessing away from someone else's progress.

### Every read is logged and visible to the learner
Each access writes to `audit_log` with the staff user, the learner and the time. The learner can see who looked
and when, and revoke on the spot. Revocation is immediate, but the consent text must say plainly that a school
may already have written down what it saw — anything else would be a promise the system cannot keep.

## As built (2026-12-04)
Names differ slightly from the sketch above; the properties are the ones listed.

| Guarantee | Where it is enforced |
|---|---|
| A school cannot attach a learner | `learner_redeem_invite()` is the only writer of `learner_link`, and it writes `auth.uid()` |
| Staff never see the learner document | they read `learner_summary`, a field-by-field projection the learner's own device publishes |
| Revocation is immediate | every staff read joins a live link via `private.may_see()`; no cache |
| Codes cannot be swept | 10 chars of a 31-symbol alphabet, sha256 at rest, single use, expiring, 10 failed attempts per user per hour |
| Every read of an individual is logged | `access_log`, which the learner can read and nobody can delete |

Three decisions worth keeping:

- **A failed redeem returns a row, it does not raise.** `raise` aborts the statement and rolls back the
  record of the attempt, so a raising version counts nothing and the rate limit never fires. The first
  version had exactly that hole; the test for it is what found it.
- **`org`, `org_member` and `org_invite` have RLS on, no policy and no grant.** Deny by default: a grant
  added by mistake later still exposes nothing. Supabase's advisor reports this as INFO; it is intentional.
- **The summary is derived by the server** (changed 2026-12-04, at Kirill's instruction). The first version
  let the learner publish their own figure, which made "64% ready" a claim rather than a measurement. The
  database now computes it from `learner_state`, which it already validates, using the same 1PL model as the
  client. To make that possible the model's inputs — each item's area, topic and difficulty, the blueprint's
  draw plan and the difficulty priors — are seeded into `item_meta` and friends from
  `backend/supabase/seed/bank.sql`, generated from the bank by `scripts/build-bank-sql.js`. No question text
  and no answer keys: enough for the model, useless for cheating.

  Readiness also stopped being a Monte-Carlo simulation and became an exact Poisson-binomial over the draw
  plan. That was necessary, not cosmetic: a sampled figure would differ between the learner's screen and the
  school's. `tests/core.js` and `backend/supabase/tests/60_summary.sql` check both implementations against
  the same fixture, so they cannot drift apart unnoticed.

  **What this still does not buy.** The answers are scored in the browser, so the client decides what goes
  into `learner_state`. A determined learner can no longer type a number, but could forge a coherent model
  document. Only server-scored answers would settle it, and that needs the answer keys in the database and a
  different answering flow. Until then the teacher interface must say *self-reported practice*, not
  *measured*, and `exam_attempt`/`response` (already in the core schema, still unused) are where that would
  start.

## Consequences
+ The school gets what it actually needs: where a student stands and what to work on next.
+ The learner can see and undo the sharing; the blast radius of a compromised school account is one school's
  linked learners, and it is logged.
+ The projection makes future privacy regressions a deliberate act rather than an accident.
- Noticeably more work than a "share my progress" toggle: invites, roles, a staff interface, an audit view.
- A second user type (staff) means a second authorisation model to keep correct and tested.

## Open questions, to settle before implementation
- **Minors.** If a 16-year-old can consent on their own here, and under which legal basis. This decides whether
  the feature can ship at all in its simple form.
- **Controller roles under GDPR.** The school is probably a separate controller for what it exports; that needs
  a data-processing agreement and a privacy notice that says so. Not a question to answer in code.
- **Staff account security.** MFA for school accounts should likely be required, not offered.
- Whether a teacher may see a student's 3D runs later, which is far more revealing than quiz answers.

## Alternatives considered
- **A read-only share link.** Trivial to build, impossible to revoke once forwarded, and invisible to the learner.
- **Learner exports a PDF/CSV and sends it.** No live view and no ongoing consent problem; a reasonable
  stop-gap, and worth shipping first if the link feature slips.
- **The school gets a full delegated login.** Far too much access, and it destroys the audit trail.
- **Granting schools `select` on `learner_state` with an RLS policy.** Simple, and exactly the mistake this ADR
  exists to avoid: it shares the document, not a decision about what to share.

## Interface, as built

`apps/web/js/school.js` carries both views. It holds no authorisation of its own: every call goes to a
database function that decides whether the caller may do the thing, and a hidden button is a courtesy to
the reader, never a control.

**Learner (a card in Settings).** Enter a code; before anything is shared, a consent panel lists what the
school will see (the chosen name; readiness in total and per area; how much and how recently they have
practised) and what it will not (individual answers, the e-mail address). Connected schools are listed with
"Koppla från", which takes effect on the next call. "Vem har tittat" shows the access log, refetched on every
open — a cached log would tell a learner nobody had looked when someone just had.

**Teacher (a separate screen).** KPI row, roster, and a detail panel with per-area bars, invite-code
generation, a task and a note. Three things it deliberately does not do:

- no area percentage below five answers in that area — it says "för lite data" instead,
- no exam-history chart, because the server holds no exam records and drawing one would invent them,
- the self-reported disclaimer is always on screen, never behind a toggle.

`tests/e2e/school.py` (34 checks) asserts the claims rather than the buttons: that the learner's interface has
no numeric field anywhere, that a wrong code reveals nothing about whether the school exists, that revoking is
immediate, and that no exam history appears. Those e2e suites now run in CI; previously they did not, which is
how a display-name bug once shipped with a green build.
