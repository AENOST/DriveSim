# @drivesim/core

Pure, dependency-free JavaScript for everything the teoriprov needs that is **not** UI or storage. It deals in ids and numbers only (no text), so it is language-independent, and takes time and randomness as inputs, so it is fully testable. The same code is meant to run in the browser, in Supabase Edge Functions and, later, behind the Unity client.

| Module | What it does |
|---|---|
| `blueprint.js` | Provläge (65 q · pass 52 · 50 min) and Blixtprov (10 q · 8 min) as data; `scale`, `apportion`, `check`. The per-area split is a **placeholder** (design Q1). |
| `exam.js` | `assemble({items, blueprint, seed, exposure})` – area quotas, **never two questions on one rule fact**, difficulty mix, exposure-weighted novelty, shuffled question and option order. Shortfalls are redistributed **and reported** in `warnings`. Never contains the answer key. `overlap()` is the Jaccard metric from design §5.4. |
| `scoring.js` | `score()` (pass at ≥ 52/65, unanswered = wrong, per-area breakdown) and `secondsLeft()`. Run where the key lives. |
| `rating.js` | Elo/1PL skill model: `P = σ(θ − b)`, learning rate decaying 0.8 → 0.15, θ clamped to ±6. |
| `srs.js` | Simplified SM-2 per fact: miss ⇒ back within the session, success ⇒ 1 → 3 → ×ease days. |
| `practice.js` | Svagpunktsträning picker: due facts first, then lowest P(correct), then a 15 % exploration slice. |
| `learner.js` | The learner model as plain JSON (θ per topic, attempts, SRS state per fact, seen items): `record()` updates θ and SRS together, `nextSession()`, `weakTopics()`, `dueCount()`, `readinessOf()` (withheld below 20 answers), `sanitize()` for corrupt storage. Immutable. |
| `readiness.js` | Monte-Carlo probability of ≥ 52/65 from current θ per topic. |
| `rng.js` | Seeded mulberry32 + shuffle. **Not cryptographic.** |

```js
const core = require('./packages/core/src');
const exam = core.assemble({ items, blueprint: core.PROVLAGE, seed: attemptId });
```

## Known limits (be honest about them in the CV and the UI)
- With the current 314-item bank an exam uses about 21% of the bank, so two exams overlap only moderately (`warnings` flags overlap while the bank holds fewer than 3× the exam length, i.e. 195 items). More variety needs a bigger bank (ADR-0009) and later the scene generator.
- Item difficulty `b` is a hand-set prior (−1/0/+1); it is not calibrated from data yet.
- Readiness is only as good as θ and `b`. `standardError` is Monte-Carlo error, **not** model uncertainty – do not present the number as a guarantee.
- A weak spot needs 3 answers in a topic and a readiness estimate needs 20 answers in total; both thresholds are judgement calls, not tuned on data.
- The SM-2 variant is simplified (no FSRS, no per-learner fitting).

## Tests
`node tests/core.js` (1 246 assertions). The suite is mutation-checked: 10 deliberate bugs (off-by-one pass mark, disabled fact dedupe, inverted rating update, …) are each caught.
