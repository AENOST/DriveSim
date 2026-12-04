# ADR-0010: Learner-state sync as a validated JSON document

- **Status:** Accepted (implemented; review welcome)
- **Date:** 2026-12-03
- **Deciders:** Kirill

## Context
Svagpunktsträning and Blixtprov keep a learner model (skill θ per topic, spaced-repetition state per rule fact, seen questions) in `localStorage`. It must follow the user across devices and survive a cleared browser. The platform schema (ADR-0003) already has relational `skill` and `fact_schedule` tables that clients may only read, because the later server-scored engine owns them. Question ids in the bank (`q.fordon.001`) are not the UUIDs that `exposure` expects, and `fact_schedule` has a foreign key to `rule_fact`, which is not seeded yet.

## Decision
- A separate table **`learner_state`**: one JSON document per user, `rev` for optimistic concurrency. Clients can `select` their own row and nothing else; there are no write grants.
- All writes go through **`put_learner(state, expected_rev)`**, a `SECURITY DEFINER` function that only ever uses `auth.uid()`, validates the whole document (known keys, types, ranges, ≤ 5 000 seen items, ≤ 3 000 facts, ≤ 200 topics, ≤ 200 kB) and raises `40001` on a stale revision. `delete_learner()` removes the caller's row.
- The client (**`apps/web/js/sync.js`**) uses plain `fetch` against GoTrue and PostgREST: **no third-party script** is loaded, so there is no SDK supply-chain risk and the strict CSP stays tight. Sign-in is passwordless by e-mail. **Default (works on the free plan with Supabase's built-in mail): a sign-in link** that returns to the app with the session in the URL fragment (`link()`), which is removed from the address bar at once. A link is only accepted without a question if this browser asked for that exact e-mail within the last hour; otherwise the user must confirm (otherwise someone could mail you a link for *their* account and your progress would sync into it). Every returned token is checked against `GET /auth/v1/user` first. **Optional (needs custom SMTP, because Supabase locks the templates without it): a 6-digit code** via `{{ .Token }}` in the templates (`verify()`).
- Sync is **pull → merge → push**, never replace. `DSCore.learner.merge` is pure and tested: per topic the side with more answers wins (θ is not additively mergeable), per fact the later review wins, seen items are unioned, `answered` takes the maximum. Merging is commutative and idempotent, so guest→account migration is just the first sync and a failed sync can never lose local progress.
- The relational `skill` / `fact_schedule` tables stay untouched; a server-side projection can be added when server-scored practice exists.

## Consequences
+ Offline-first: the app works signed out and offline; syncing is an enhancement.
+ A forged client can only change **its own practice data** (bounded by validation); it cannot touch exam results, entitlements or other users (tested in `backend/supabase/tests/20_learner_sync.sql`).
+ Two devices converge without a server-side merge function; conflicts are retried (bounded).
- When two devices diverge in the same topic, the side with fewer answers loses that topic's evidence. Accepted for a practice tool.
- JSON validation in plpgsql is verbose; the schema is versioned so it can evolve. **v3** (2026-12-04) added
  `days` for the streak and the daily goal. The server accepts v2 as well, so a tab that has not reloaded keeps
  syncing: it writes a document without `days`, and because the client merges local with server before pushing,
  and day counts merge by the larger value per day, the history comes back on the next write. Every new field
  needs a migration to `validate_learner_state` before any client can send it - the validator rejects unknown keys.
- Tokens live in `localStorage` (XSS would expose them). Mitigated by the CSP, no third-party scripts, no `innerHTML` of untrusted content, and short-lived access tokens.
- **Not done yet:** per-user rate limiting of `put_learner` (Supabase's platform limits apply), and **full account deletion** (needs an Edge Function with the admin API; today the user can delete the synced data and sign out).

## Setup (once per Supabase project)
1. Create an EU-region project. `supabase db push` (or paste the migrations) applies both migrations.
2. Auth → Providers → Email: enable, keep "confirm email" as you like.
3. Auth → URL configuration: **Site URL** = the address the app is served from (e.g. `https://aenost.github.io/DriveSim/`). The link returns there.
   Optional, only with custom SMTP: Auth → Email templates → **Magic link** *and* **Confirm sign up** → put `{{ .Token }}` in both to mail a code instead of a link.
4. Put the project URL and the **publishable (anon)** key in `apps/web/js/config.js` (both are public by design). Never the `service_role` key.
5. Auth → URL configuration and CSP: if you use a custom domain, add it to `connect-src` in `apps/web/index.html`.

## Alternatives considered
Writing `skill`/`fact_schedule` rows directly (needs seeded facts and uuid items, couples practice to the server engine); Supabase JS SDK from a CDN (extra third-party code in the page); last-writer-wins on the whole document (loses the other device's progress); magic-link redirects were first rejected as more moving parts than a code, then adopted as the default once it turned out the code needs custom SMTP.
