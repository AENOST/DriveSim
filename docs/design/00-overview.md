# DriveSim – Architecture & Design Specification

> Status: **Draft v0.1 – for review. No implementation has started.**
> Scope: (1) Realistic theory-test simulator, (2) foundation for a future 3D driving simulator, (3) a scalable shared architecture.
> Language: English (portfolio-friendly). A Swedish summary can be added on request.

## 1. Vision

DriveSim becomes a complete Swedish driving-education platform:

| Pillar | What it is | Status |
|---|---|---|
| **Learn** | Interactive junction/sign trainer (exists today, web) | v1 shipped |
| **Test** | A realistic *teoriprov* simulator with a practically unlimited, validated question supply and adaptive training | **Designed here** |
| **Drive** | A 3D driving simulator for decision-making and risk training (Unity, iOS/Android) | **Foundation designed here** |

One account, one skill model, one content pipeline – shared by web and mobile.

## 2. Goals and non-goals

**Goals**
- G1. A mock test that *feels* like Trafikverket's kunskapsprov (format, timing, pressure, scoring) using only **original** content.
- G2. Tests are *similar to* the real one and varied: random draw from a bank, shuffled options, generated scenes (not identical each time; see ADR-0009).
- G3. Every question has a **verifiable correct answer traceable to a source** (law, regulation, handbook).
- G4. Adaptive training: the app knows each learner's weak areas and acts on it.
- G5. A 3D game can be added later **without rewriting** the rules, content, accounts or analytics.
- G6. Secure and privacy-respecting by design (learners are often 16–18).
- G7. Maintainable by one developer: boring technology, strong automation, clear docs.

**Non-goals (for now)**
- Copying or scraping real Trafikverket questions (see ADR-0002).
- Live (online) AI generation during an exam.
- Replacing a driving school / official exams. DriveSim is a study aid.
- Multiplayer, social features, user-generated content.
- Markets outside Sweden (content model stays language/jurisdiction-agnostic, but only SE is in scope).

## 3. Key decisions (summary)

| # | Decision | ADR |
|---|---|---|
| 1 | **Fixed curated bank of ~200 hand-written questions bundled in the app** + generated junction/sign scenes. AI generation deferred | [0009](adr/0009-fixed-curated-question-bank.md) (supersedes part of [0002](adr/0002-hybrid-question-engine.md)) |
| 2 | Managed backend: Supabase (Postgres, Auth, Storage, Edge Functions, RLS) | [0003](adr/0003-supabase-backend.md) |
| 3 | 3D engine: Unity (C#), scenario-track architecture | [0004](adr/0004-unity-scenario-tracks.md) |
| 4 | Skill model: Elo/IRT-style rating per topic + spaced repetition | [0005](adr/0005-adaptive-model.md) |
| 5 | Language-agnostic content model (`sv`, `en` now; more later) | [0006](adr/0006-i18n-content-model.md) |
| 6 | Single source of truth for traffic rules: versioned **rule catalog** consumed by web, backend and Unity | [0007](adr/0007-rule-catalog.md) |
| 7 | Monorepo, web stays framework-light until the exam UI demands more | [0001](adr/0001-monorepo-and-web-stack.md) |
| 8 | Freemium (premium and/or ads) → GDPR, consent and payments designed in from day one | [0008](adr/0008-privacy-and-monetization.md) |

## 4. System context

```
                    ┌───────────────────────────┐
                    │  Content pipeline (offline)│
                    │  templates → AI draft →    │
                    │  validators → human review │
                    └──────────────┬────────────┘
                                   │ publishes signed content bundles
                                   ▼
┌─────────────┐   HTTPS/JWT   ┌──────────────────────────────┐   ┌──────────────┐
│ Web app     │◄─────────────►│ Supabase                     │◄─►│ Analytics /  │
│ (HTML/JS)   │               │  Auth · Postgres+RLS · Edge  │   │ calibration  │
└─────────────┘               │  Functions · Storage · Cron  │   │ jobs         │
┌─────────────┐   HTTPS/JWT   │                              │   └──────────────┘
│ Unity app   │◄─────────────►│                              │
│ iOS/Android │               └──────────────────────────────┘
└─────────────┘
      ▲   shares: rule catalog, skill model, scoring spec, account
```

**Principle:** clients are thin about *authority* (the server decides what counts: exam scoring, rating updates, premium entitlements) and rich about *experience* (rendering, animation, offline play).

## 5. Document map

- [01 – Theory test system](01-theory-test.md)
- [02 – 3D game foundation](02-3d-foundation.md)
- [03 – Platform: data, API, auth, CI/CD](03-platform.md)
- [04 – Security & privacy (threat model)](04-security-threat-model.md)
- [05 – Roadmap & milestones](05-roadmap.md)
- [06 – Open questions & assumptions](06-open-questions.md)
- [ADRs](adr/)

## 6. Quality attributes

| Attribute | Target |
|---|---|
| Correctness | 0 known wrong answer keys in published content; every key has ≥1 source reference |
| Realism | Provläge matches official parameters (70 q, 50 min, pass 52/65, 5 uncounted) |
| Variety | Bank ≥ 200 questions; two consecutive mock tests share ≲ 35 % of questions on average |
| Offline | Web and mobile can run a downloaded exam without network; sync later |
| Performance | Exam start < 1.5 s on mid-range phone; question render < 100 ms |
| Security | OWASP ASVS L1 for API; RLS on every table; no secrets in clients |
| Accessibility | WCAG 2.1 AA for web; text-scaling + colour-blind-safe scenario graphics |
| Maintainability | CI green on every PR; content and code versioned; ADR for each major decision |
