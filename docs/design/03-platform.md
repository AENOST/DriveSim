# 03 – Platform: Repo, Data, API, Auth, CI/CD

## 1. Repository layout (monorepo, ADR-0001)

```
DriveSim/
├── apps/
│   ├── web/                 # current game + new exam UI (static, deployable to GitHub Pages / Cloudflare Pages)
│   └── unity/               # (later) Unity project; Git LFS
├── packages/
│   ├── core/                # TS: blueprint sampler, rating math, SRS, scene oracle – pure, tested
│   ├── rule-catalog/        # JSON schema + facts + sources (single source of truth)
│   └── contracts/           # JSON Schemas / OpenAPI shared by all clients
├── content/
│   ├── templates/           # question templates (data)
│   ├── items/               # authored + approved AI items (data, reviewed via PR)
│   └── scenes/              # scene specs
├── tools/
│   ├── contentgen/          # offline AI batch + validators + review CLI
│   └── calibrate/           # offline calibration / simulation
├── backend/
│   ├── supabase/migrations/ # SQL, RLS policies
│   └── supabase/functions/  # Edge Functions (TS/Deno)
├── docs/design/             # this spec + ADRs
└── .github/workflows/
```

Migration path from today: existing `js/`, `css/`, `index.html`, `tests/` move into `apps/web/` and `packages/core/` **without behaviour change**, protected by the existing 522-check test.

## 2. Logical architecture

| Layer | Tech | Responsibility |
|---|---|---|
| Clients | Web (HTML/CSS/JS → TS gradually), Unity | UI, rendering, offline cache |
| API | Supabase PostgREST (CRUD under RLS) + Edge Functions (logic) | Exam assembly, scoring, rating update, entitlement check |
| Data | Postgres (Supabase), Storage | Users, content index, attempts, skills, runs |
| Jobs | pg_cron / scheduled Edge Functions / GitHub Actions | Nightly calibration, SRS due-list, content publishing |
| Content pipeline | GitHub repo + CLI + LLM API (offline) | Draft → validate → review → publish bundle |
| Observability | Supabase logs + Sentry + simple metrics tables | Errors, perf, content quality |

**Why Supabase:** Auth + Postgres + RLS + Edge Functions out of the box, open-source/self-hostable (low lock-in), generous free tier – suitable for a one-person project and a strong CV topic (RLS design). Alternatives and trade-offs: ADR-0003.

## 3. Data model (Postgres)

```sql
-- identity (auth.users is managed by Supabase Auth)
create table profile (
  user_id uuid primary key references auth.users on delete cascade,
  display_name text,
  locale text default 'sv',
  birth_year int,                      -- coarse, for age-appropriate consent only (see ADR-0008)
  created_at timestamptz default now()
);

-- content
create table rule_fact (
  id text primary key,                 -- 'rf.rbt.yield_left'
  area text not null, topic text not null,
  statement jsonb not null,            -- {"sv":"…","en":"…"}
  source jsonb not null,               -- {"type":"TrF","ref":"3 kap. 14 §","url":"…","version":"2024-…"}
  valid_from date, valid_to date
);
create table item (
  id uuid primary key default gen_random_uuid(),
  kind text check (kind in ('template','authored','ai')),
  qtype text not null,                 -- mcq_single | mcq_scene | mcq_sign | calc_param
  area text not null, topic text not null,
  fact_ids text[] not null,
  spec jsonb not null,                 -- template or full item JSON (no keys exposed via API, see RLS/views)
  b_prior real default 0, b_est real, n_resp int default 0,
  status text check (status in ('draft','needs_review','live','flagged','retired')),
  version int default 1, published_at timestamptz
);
create table review_log (
  id bigserial primary key, item_id uuid references item,
  reviewer uuid, decision text, reason text, at timestamptz default now()
);

-- learning state
create table skill (
  user_id uuid references auth.users on delete cascade,
  topic text, theta real default 0, k real default 0.8, n int default 0,
  updated_at timestamptz default now(),
  primary key (user_id, topic)
);
create table fact_schedule (            -- spaced repetition
  user_id uuid references auth.users on delete cascade, fact_id text references rule_fact,
  ease real default 2.5, interval_days real default 0, due_at timestamptz, lapses int default 0,
  primary key (user_id, fact_id)
);

-- exams & responses
create table exam_attempt (
  id uuid primary key default gen_random_uuid(),
  user_id uuid references auth.users on delete cascade,
  mode text, blueprint_id text, seed bigint,
  started_at timestamptz, submitted_at timestamptz,
  score int, counted int, passed boolean, manifest_hash text
);
create table response (
  attempt_id uuid references exam_attempt on delete cascade,
  idx int, item_id uuid references item, variant_seed bigint,
  chosen int, correct boolean, ms int, is_pilot boolean default false,
  primary key (attempt_id, idx)
);
create table exposure (                  -- recency for sampling
  user_id uuid, item_id uuid, fact_id text, last_seen timestamptz, times int,
  primary key (user_id, item_id)
);

-- 3D (later, schema reserved)
create table sim_run (
  id uuid primary key default gen_random_uuid(),
  user_id uuid references auth.users on delete cascade,
  track_id text, track_version int, build text,
  report jsonb not null, replay_path text, score int, faults jsonb,
  created_at timestamptz default now()
);

-- entitlements
create table entitlement (
  user_id uuid references auth.users on delete cascade,
  product text, source text, valid_until timestamptz,
  primary key (user_id, product)
);
```

### 3.1 Row-Level Security (principles)

- Every user-owned table: `using (user_id = auth.uid())` for select/insert/update/delete as appropriate.
- `item.spec` containing answer keys is **never** selectable by `anon`/`authenticated`; clients read a **view** `item_public` (no key) or receive rendered variants from Edge Functions. Keys are only handled by `service_role` functions.
- `response.correct` and `exam_attempt.score` are written **only** by the scoring function (clients have no `insert/update` on these columns).
- Reviewer role via custom claim; `review_log` writable only by reviewers.
- RLS has automated tests – part of CI. Implemented as plain SQL assertions (`backend/supabase/tests/`) that run against any Postgres 16, so no Supabase CLI/Docker is needed; pgTAP can be adopted later.

## 4. API surface (v1)

| Method & path | Auth | Description |
|---|---|---|
| `POST /functions/v1/exam/start` `{mode, blueprint?}` | user | Assembles exam server-side, returns manifest + variants (no keys) |
| `POST /functions/v1/exam/submit` `{attempt_id, answers[]}` | user | Verifies timing, scores, updates `skill`/`fact_schedule`, returns review (with keys+explanations) |
| `GET  /functions/v1/practice/next?n=` | user | Adaptive batch (due facts → weak topics → exploration) |
| `POST /functions/v1/practice/answer` | user | Immediate feedback + rating update |
| `GET  /rest/v1/me/summary` | user | Readiness %, topic heatmap, trends |
| `POST /functions/v1/report` | user | Report a wrong/unclear question |
| `GET  /functions/v1/content/manifest` | user | Offline content/track bundles (signed URLs) |
| `POST /functions/v1/runs` | user | (3D) upload `RunReport` |
| `POST /functions/v1/billing/webhook` | provider signature | Update `entitlement` |
| `DELETE /functions/v1/me` | user | Account + data deletion (GDPR Art. 17) |
| `GET  /functions/v1/me/export` | user | Data export (GDPR Art. 20) |

Contracts are defined as OpenAPI + JSON Schema in `packages/contracts` and used to generate TS/C# clients and contract tests.

## 5. Authentication & identity

- Supabase Auth: email + magic link / password, Sign in with Apple and Google (**required on iOS if other social logins are offered**).
- **Guest mode:** local-only progress (works today via `localStorage`); on sign-up, guest progress is migrated with a signed merge request.
- JWT short-lived (≤ 1 h) + refresh; MFA optional (TOTP) for reviewer/admin accounts – **mandatory** for those.
- Sessions on mobile stored in Keychain/Keystore.
- Rate-limit auth + exam endpoints (per IP + per user).

## 6. Monetization & entitlements (ADR-0008)

Free: Learn modes, limited daily practice, 1 Provläge/week (tunable), ads (non-personalised by default).
Premium: unlimited Provläge/practice, full analytics, offline bundles, ad-free, 3D tracks (later).
- Web: Stripe Checkout/Customer Portal (webhooks → `entitlement`). Mobile: StoreKit / Google Play Billing via a thin wrapper (e.g. RevenueCat or own receipt validation) → same `entitlement` table.
- All gating is **server-checked** (never trust client flags).

## 7. CI/CD

| Stage | Tooling | Gates |
|---|---|---|
| Lint & types | ESLint, tsc | zero errors |
| Unit & property tests | Node test runner / Vitest | core logic, scene oracles (existing 522 checks) |
| Content validation | `tools/contentgen validate` | schema, sources, template grid, duplicates |
| DB tests | pgTAP in CI (Supabase CLI, Docker) | RLS & functions |
| E2E | Playwright | exam flow, offline, a11y (axe) |
| Security | `npm audit`/OSV, gitleaks, CodeQL, Dependabot | no high/critical, no secrets |
| Build/deploy web | GitHub Actions → Pages/Cloudflare | preview per PR, prod on tag |
| Backend deploy | `supabase db push` + functions deploy | migrations reviewed, rollback plan |
| Unity (later) | GameCI (build, EditMode tests) | build succeeds for iOS/Android |
| Releases | Conventional commits + changelog | semver tags |

Environments: `local` (Supabase CLI) → `staging` → `prod`; secrets only in GitHub/Supabase secret stores.

## 8. Observability & analytics

- Errors: Sentry (web + Unity). Structured logs from Edge Functions (no PII).
- Product analytics: first-party event table with **opt-in** and pseudonymous IDs; no third-party trackers by default.
- Content health dashboard: per-item difficulty, discrimination, report rate, distractor selection %, time-to-answer → drives `flagged`.

## 9. Scalability notes

- Read-heavy content ⇒ cache content bundles at CDN; exam assembly is O(70) queries/inserts – cheap.
- Postgres indices: `(user_id, topic)`, `(user_id, due_at)`, `item(status, area, topic)`.
- Partition `response` by month if rows > ~50 M.
- Edge Functions stateless; heavy jobs (calibration) run as scheduled batch (GitHub Actions or pg_cron + SQL).
- Clear seams to replace parts later (e.g. move adaptive engine to its own service) because logic lives in `packages/core` with no framework dependency.
