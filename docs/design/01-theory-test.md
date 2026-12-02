# 01 – Theory Test System

> **Revision 2026-12-02 (ADR-0009):** the question bank is a **fixed, hand-written set of ~200 questions bundled in the app**. §4.3–4.5 (AI drafting, blind-solve validators, review UI), §7.1 nightly calibration and *pilot* questions are **deferred**. Provläge = **65 questions, pass at 52, 50 min**, drawn at random with area quotas. Everything else (scene generator + oracle, modes, feedback, spaced repetition, readiness) stands. Template/scene generation remains the cheap way to add variety.

## 1. Reference: what the real test looks like

Source: Trafikverket, *Kunskapsprov B* (see sources at the end). Verified facts used as the **realism target**:

| Parameter | Real test | DriveSim *Provläge* |
|---|---|---|
| Questions | 70, one correct option each | 70, one correct option each |
| Counted points | 65 max (5 are test questions that don't count) | 65 counted + 5 hidden *pilot* items |
| Pass mark | 52 points | 52 points |
| Time | 50 minutes | 50 minutes |
| Areas | Fordonskännedom och manövrering · Miljö · Trafiksäkerhet · Trafikregler · Personliga förutsättningar | Same five areas, same relative weighting (see §4.3) |
| Feedback | Only *which areas* you got wrong, not which questions | Full per-question review **after** the test (our questions are generated, so there is no secrecy to protect) |
| Governing text | TSFS 2012:43 + kursplan (TSFS 2011:20) | Rule catalog traces each item to these |

Unverified / to confirm (see open questions): exact area weighting; whether the real test uses images in questions. Until confirmed, the design **supports** image items but keeps the weighting configurable.

## 2. Design principles

1. **Original content only.** We model *knowledge goals*, not Trafikverket's wording.
2. **Correctness is a hard invariant.** A question is publishable only if its key is machine-checked (templates) or human-approved (AI drafts).
3. **Variation is structural.** Many *facts* × many *surface forms* × many *distractor sets* × many *scenes*.
4. **Server is the examiner.** Exam assembly, timing authority, and scoring happen server-side (anti-cheat, consistent calibration). Clients can run a downloaded signed exam offline and submit later.
5. **Every answer teaches.** Explanations cite the rule.

## 3. Content model

### 3.1 Concept → Item → Variant

```
 RuleFact (atomic, sourced)         e.g. "Vid mörker och dålig sikt ska halvljus användas"
     │ 1..n
     ▼
 Item (a question *intent* about one or more RuleFacts)
     │ 1..n            kind: template | authored | ai_drafted
     ▼
 Variant (a rendered question: stem + options + media + explanation)
```

- **RuleFact** lives in the shared **rule catalog** (ADR-0007): `id`, `statement{sv,en}`, `source{type,ref,url,version}`, `area`, `topic`, `valid_from/to`. Source examples: Trafikförordningen (TrF), Vägmärkesförordningen (VMF), Körkortslagen, Trafikverket/TSFS texts.
- **Item** defines *what is being tested* and its **expected difficulty prior**.
- **Variant** is what a learner sees. Many variants per item.

### 3.2 Taxonomy

`area` (5, official) → `topic` (≈ 40, ours, mapped to learning goals) → `skill tags`.

Example topics: *Vägmärken – förbud*, *Företräde*, *Cirkulationsplats*, *Halka & friktion*, *Stoppsträcka*, *Trötthet*, *Alkohol & droger*, *Miljö – ecodriving*, *Fordon – bromsar & däck*, *Olycka & första hjälpen*.

### 3.3 Question types

| Type | Version | Notes |
|---|---|---|
| `mcq_single` | v1 | Text question, 2–4 options, 1 correct (matches real format) |
| `mcq_scene` | v1 | SVG scene (junction, sign, road layout) generated from a **scene spec** (JSON) by the existing board renderer |
| `mcq_sign` | v1 | Identify/interpret sign; sign drawn from the sign catalog |
| `calc_param` | v1 | Parametric numeric (e.g. stopping distance at *v* km/h on surface *s*) – options derived by formula + plausible error models |
| `mcq_multi`, `order`, `hotspot` | later | Practice-only; not in Provläge (real exam is single-answer) |

### 3.4 Scene spec (image variation)

The current `SCENARIOS` data (arms, cars, signs, lights) becomes a **declarative scene spec**:

```jsonc
{
  "scene_type": "junction",
  "arms": ["S","W","E"],
  "ego": {"from":"S","dir":"left"},
  "actors": [{"id":"a","from":"E","dir":"straight","kind":"car","color":"#e63946"}],
  "signs": {"S":"yield"},
  "weather": "clear"
}
```

A **scene generator** samples arms, signs, priorities, actor kinds/colours/positions and a **rule oracle** (pure function, unit-tested, `tests/validate.js` today) computes the correct answer from the scene. If the oracle and generator disagree the scene is discarded. This gives *effectively unbounded* image variation with **provable** keys.

## 4. Question engine (hybrid)

### 4.1 Pipeline

```
RuleFacts ─┬─► Template engine ──────────────┐
           │                                  ▼
           └─► AI batch drafting ──► Candidate pool ──► Validators ──► Human review ──► Published bank
               (offline, LLM)          (status=draft)     (auto gates)    (approve/edit)   (status=live)
                                                                                              │
                                              Calibration jobs ◄── learner responses ◄────────┘
```

### 4.2 Template engine

A template is data + a small pure function:

```jsonc
{
  "id": "tpl.stopping_distance.v1",
  "area": "trafiksakerhet", "topic": "stoppstracka",
  "params": { "v": [30,50,70,90,110], "surface": ["torr","regn","is"] },
  "stem": { "sv": "Du kör {v} km/h på {surface:acc}. Hur påverkas stoppsträckan jämfört med torr asfalt?",
            "en": "You drive at {v} km/h on {surface}. How is the stopping distance affected compared with dry asphalt?" },
  "solve": "stopping_factor(surface)",          // referenced, unit-tested function
  "distractors": ["factor_error", "reaction_only", "off_by_one_surface"],
  "explain": "rf.friction.001",
  "sources": ["rf.friction.001"]
}
```

Variation axes: parameter sampling · synonym sets / sentence frames · option order · distractor model · scene spec.
Determinism: `variant_id = hash(template_id, params, seed)`; same seed ⇒ same variant (reproducible bug reports).

### 4.3 AI-assisted batch generation (offline)

- **Input:** a RuleFact (+ topic, target difficulty, type). **Output:** a structured JSON draft (stem, options, key, per-option rationale, explanation, source IDs).
- **Prompting rules:** only use supplied RuleFacts as ground truth; never reproduce known exam text; return `confidence` and `needs_image` flags.
- **Run:** scheduled CI job / CLI (`tools/contentgen`), outputs land in `candidates` with `status=draft`. No end-user ever triggers an LLM.
- **Cost control:** budget cap per run; cache by `(fact_id, prompt_version)`.

### 4.4 Automated validators (gates before human review)

| Gate | Check |
|---|---|
| Schema | Valid JSON, both languages present, 2–4 options, exactly one key |
| Source | ≥ 1 `source` that resolves in rule catalog and is *valid today* |
| Self-consistency | An independent model pass solves the question **blind**; must pick the key (disagree ⇒ reject) |
| Ambiguity | Second pass lists any option that is *also* defensible (any ⇒ flag) |
| Uniqueness | Embedding/text similarity vs bank: reject near-duplicates; cap items per fact |
| Distractor quality | No "all/none of the above", similar length, no giveaway words, plausible |
| Language | sv/en parity check (numbers, negations preserved) |
| Safety/IP | Blocklist + similarity check against any user-supplied reference corpus we are allowed to hold (none by default) |
| Template items | Oracle recomputation across the **entire** parameter grid (CI test) |

### 4.5 Human review

Minimal reviewer UI (initially a CLI/markdown diff or a small admin page): approve / edit / reject with reason. Reviewer identity and decision are stored (`review_log`) – a good **audit trail** CV point. Rule: **AI drafts never auto-publish.** Template items need review of the *template* once, not each variant.

### 4.6 Lifecycle

`draft → needs_review → live → flagged → retired`. A learner report ("this seems wrong") or statistical anomaly (below) moves an item to `flagged`; it is excluded from exams until re-reviewed.

## 5. Exam assembly

### 5.1 Blueprint

A **blueprint** is data (versioned) so we can tune it when official info changes:

```jsonc
{ "id": "bp.provlage.v1", "total": 70, "counted": 65, "pilot": 5, "pass": 52, "minutes": 50,
  "areas": { "fordon": {"n": 14}, "miljo": {"n": 8}, "trafiksakerhet": {"n": 18},
             "trafikregler": {"n": 24}, "personliga": {"n": 6} },   // ← PLACEHOLDER weights, see Open Question Q1
  "difficulty_mix": {"easy":0.25,"medium":0.5,"hard":0.25},
  "type_mix": {"mcq_single":0.7,"mcq_scene":0.2,"mcq_sign":0.1} }
```

### 5.2 Algorithm (server-side, Edge Function)

1. Load learner's recent exposure (`exposure` table: last-seen per item/fact).
2. For each area quota, draw items with weights: `w = fit(difficulty, learner_mix) × novelty(fact, item) × (1 − recency_penalty)`.
3. **Fact-level dedupe:** never two items testing the same RuleFact in one exam.
4. Render each item → a **Variant** with a fresh seed; shuffle option order (except where order carries meaning, e.g. "none of these" – which we avoid).
5. Insert 5 **pilot** items (uncalibrated candidates) at random positions; flagged internally, not counted.
6. Persist `exam_attempt` with the exact variants and a hash; return a **signed exam bundle** (JWT-signed manifest) so offline clients can't alter the key set (keys are *not* sent to the client until submit, see 5.3).

### 5.3 Key handling & integrity

- Online mode: client receives stems/options only; sends answers; server scores and returns review.
- Offline mode (premium/mobile): bundle contains keys **encrypted** with a per-attempt key released on submit or after time expiry; timer enforced by monotonic clock + server check on sync. (Threat model T-7.)

### 5.4 Uniqueness guarantee

"Two tests never identical" is achieved by **three** independent mechanisms: (a) large live bank (target ≥ 3 000 items at launch; templates multiply this), (b) structural variants per item, (c) exposure-weighted sampling with per-learner history. Metric: *Jaccard overlap between consecutive exams* tracked in analytics.

## 6. Modes

| Mode | Purpose | Rules |
|---|---|---|
| **Provläge** | Faithful simulation | 70 q · 50 min · pass 52/65 · no feedback until end · can mark/skip/revisit (confirm vs real UI) · pilot items hidden |
| **Svagpunktsträning** | Adaptive practice | Chooses items where `P(correct)` is lowest and/or spaced-repetition due; immediate feedback; session of 10–30 |
| **Blixtprov** | Quick 10-question timed test | Same engine, shorter blueprint, 8 min |
| *(Learn modes)* | Existing junction/sign/quiz games | Unchanged; also feed the skill model |

## 7. Adaptive model

### 7.1 Skill estimate (per learner, per topic)

Logistic (Rasch/1PL-style) with online Elo-like updates – cheap, explainable, robust with sparse data:

```
P(correct) = 1 / (1 + exp(-(θ_topic − b_item)))
θ ← θ + K_u · (outcome − P)          # learner rating, K_u decays with attempts (e.g. 0.8 → 0.15)
b ← b − K_i · (outcome − P)          # item difficulty, updated by *calibration job*, not live
```

- Cold start: θ = 0 per topic, K high. Item prior `b` from template/AI difficulty guess.
- **Calibration job (nightly):** batch re-fit `b` for items with ≥ 30 responses (full 1PL/2PL via logistic regression); flag items with negative discrimination or extreme p-value (probable bad key/ambiguity) → `flagged`.
- **Readiness score:** Monte-Carlo over the Provläge blueprint using current θ → *probability of ≥ 52/65*. This is the headline number in the UI.

### 7.2 Spaced repetition (missed rules)

Per `(learner, fact)` a lightweight SM-2/FSRS-style schedule: `ease`, `interval`, `due_at`. Wrong answer ⇒ due soon; right ⇒ interval grows. Adaptive mode first fills **due facts**, then weakest topics, then a 15 % exploration slice. (Requires backend sync – ADR-0005.)

### 7.3 Difficulty adaptation in *Provläge*

Provläge **does not adapt live** (the real test doesn't). Adaptation affects *which* exam you get next (blueprint `difficulty_mix` shifts toward weak topics, within bounds) and which training is suggested.

## 8. Feedback & analytics for the learner

After submit:
1. Pass/fail + score (x/65) – same as real.
2. **Per-area breakdown** (what Trafikverket gives).
3. **Per-question review:** your answer, correct answer, explanation, rule reference, optional scene replay (reusing the board animation).
4. **"Train these"**: one tap creates an adaptive session from the weakest topics/facts.
5. **Trends:** readiness over time, topic heatmap, time-per-question, "careless vs knowledge" hint (fast+wrong vs slow+wrong).
6. **Report an error** per question (feeds `flagged`).

## 9. Client architecture (web, near term)

- Keep the existing no-build approach for learn modes; introduce an **`exam/` module** and an ES-module/bundled build (Vite) when the exam UI is implemented (ADR-0001). Pure logic (blueprint, oracle, rating math) goes in **shared `packages/core`** (TypeScript, tested in Node), consumed by web, Edge Functions and (by spec/port) Unity.
- Offline: service worker + IndexedDB for downloaded exam bundles and queued responses.
- Accessibility: keyboard flow (1–4, N/P, F to flag), large-text, high-contrast scene palette.

### 9.1 Language

The exam, review and explanations render in the language chosen in Settings (ADR-0006). Variants are language-neutral specs rendered per language; the answer key never depends on wording. A translation parity validator runs in CI.

## 10. Testing strategy

- Unit: rating math, blueprint sampler (property-based: counts, no-dup-facts, area quotas).
- Oracle tests: every scene generator × rule oracle across a grid (extends current 522 checks).
- Template grid tests: all parameter combos produce a unique correct key.
- Golden tests: seeded exam assembly is reproducible.
- Content CI: validators run on every PR touching `content/`.
- E2E: Playwright full Provläge run (timer, submit, review).
- Statistical sanity: simulated learners (known θ) verify calibration converges.

## 11. Sources

- Trafikverket – Kunskapsprov B: https://www.trafikverket.se/korkort/korkortsprov/personbil-och-latt-lastbil/kunskapsprov-b/
- Transportstyrelsen – TSFS 2012:43 (kunskapsprov) and TSFS 2011:20 (kursplan B)
- Trafikförordningen (1998:1276), Vägmärkesförordningen (2007:90), Körkortslagen (1998:488) – via Riksdagen/lagen.nu
