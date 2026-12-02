# 05 – Roadmap & Milestones

Assumption: one developer, > 10 h/week (~ 500 h/year). Estimates are rough and meant to be re-planned after each milestone. Each milestone ends in something **demonstrable** (good for CV/portfolio) and **shippable**.

## Phase 0 – Foundations (2–3 weeks)

| # | Deliverable | Done when |
|---|---|---|
| 0.1 | Monorepo restructure (`apps/web`, `packages/core`), no behaviour change | 522 checks still green, Pages deploy works |
| 0.2 | CI: lint, tests, gitleaks, Dependabot, CodeQL | Required checks on `main` |
| 0.3 | Rule catalog schema + first ~100 `RuleFact`s with sources | Validator passes, each fact has a source |
| 0.4 | Supabase project (staging), migrations for core tables + RLS + pgTAP | RLS tests green in CI |
| 0.5 | Threat model v1 + privacy notes reviewed | Docs merged |

## Phase 1 – Theory test MVP (6–8 weeks)

| # | Deliverable |
|---|---|
| 1.1 | Scene generator + rule oracle for junction/sign scenes (extend current engine; property tests) |
| 1.2 | Template engine + ~25 templates → first ~600 variants-capable items |
| 1.3 | Exam assembler (blueprint v1, fact-level dedupe) as Edge Function + local fallback |
| 1.4 | **Provläge** UI: 70 q, timer, flag/skip, submit, per-area + per-question review |
| 1.5 | Auth (email/Apple/Google), guest→account migration, progress sync |
| 1.6 | Report-an-error flow + `flagged` handling |
| 1.7 | Privacy policy, consent UI, export/delete endpoints |
| 1.8 | **Settings → Language** picker + i18n framework (resource files, fallback, RTL-ready layout); sv + en complete |

**Release 0.2 "Provläge beta"** – web, invite-only.

## Phase 2 – Adaptive & content scale (6–8 weeks)

| # | Deliverable |
|---|---|
| 2.1 | Skill model (θ per topic) + readiness score |
| 2.2 | **Svagpunktsträning** + spaced repetition |
| 2.3 | Content validators for the fixed bank (schema, sources, duplicates, sv/en parity) – *no AI pipeline* |
| 2.4 | Write & source-check the bank: first 100, then **200 questions** (area quotas covered) |
| 2.5 | Simple content-health stats (report-an-error counts, % correct per question) |
| 2.6 | **Blixtprov** |
| 2.7 | Offline (service worker + signed bundles) |

**Release 0.3 "Adaptive"** – public web beta.

## Phase 3 – Monetisation & hardening (4–6 weeks)

| # | Deliverable |
|---|---|
| 3.1 | Entitlements, Stripe web checkout, paywall rules |
| 3.2 | Ads (consent-gated) – decide web vs mobile only (Q5) |
| 3.3 | Security pass: ZAP baseline, abuse-case tests, incident runbook |
| 3.4 | Accessibility audit (axe + manual); add **Arabic (RTL)** and **Ukrainian** with native review |
| 3.5 | Analytics (opt-in), Sentry, uptime checks |

**Release 1.0 – web launch.**

## Phase 4 – 3D vertical slice (8–12 weeks, can start part-time earlier)

| # | Deliverable |
|---|---|
| 4.1 | Unity skeleton + CI builds (iOS/Android) |
| 4.2 | Vehicle controller + road network loader + HUD |
| 4.3 | Track player + **one** roundabout track with rules + scoring + `RunReport` upload |
| 4.4 | Backend: `sim_run`, `/runs`, cross-link to quiz facts |
| 4.5 | Device performance profiling, quality tiers |
| 4.6 | Internal TestFlight / Play internal testing |

## Phase 5 – 3D expansion & mobile launch

More tracks per family (junctions, motorway, night/rain/ice, VRU, emergency vehicles), replay/ghost feedback, billing via stores, store submission (privacy labels, age rating), wrap theory test into mobile shell (Unity UI or embedded web view – ADR needed at that point).

## Dependency graph (critical path)

```
Rule catalog ─► Templates/Scenes ─► Exam assembler ─► Provläge UI ─► Adaptive ─► Monetisation ─► Launch
      │                                                                   │
      └──────────────► Track predicates ─► Unity slice ───────────────────┘
```

## Milestone → CV talking points

| Milestone | Story |
|---|---|
| Phase 0 | Secure SDLC: CI gates, secret scanning, RLS-tested DB, threat model |
| Phase 1 | Designing a trustworthy assessment system (provable answer keys) |
| Phase 2 | Adaptive learning (IRT/Elo, SRS), LLM-assisted content with human-in-the-loop validation |
| Phase 3 | Privacy-by-design for minors, payments, GDPR rights |
| Phase 4 | Unity mobile, deterministic simulation, cross-platform contracts |

## Definition of done (every feature)

Tests · docs/ADR updated · threat-model delta considered · a11y checked · privacy impact noted · CI green · demo-able.
