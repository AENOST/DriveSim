# ADR-0009: Fixed, curated question bank bundled in the app

- **Status:** Accepted (Kirill, 2026-12-02)
- **Supersedes (in part):** ADR-0002 – the AI batch-drafting and calibration pipeline is **dropped** for now
- **Deciders:** Kirill

## Context
The hybrid engine (templates + AI drafts + validators + review) is powerful but heavy for one developer and adds cost, an LLM dependency and review workload. Kirill prefers a simple, fully hand-controlled solution.

## Decision
- Ship a **fixed bank of ~100–200 hand-written, source-checked questions** bundled with the app (JSON in `content/`). Target: 200.
- A mock test (Provläge) draws **65 questions** from the bank, area quotas respected, never two questions on the same RuleFact; the draw is random each time.
- Variation without AI: option order is shuffled, wording variants can be added per question, and **junction/sign scenes are generated** by the existing scene engine with its rule oracle (provably correct, no extra writing).
- Every question still has a `source` reference (rule catalog, ADR-0007) and passes the same automated schema/consistency checks (`tests/validate.js`, extended).
- **Dropped for now:** AI drafting, blind-solve validators, nightly IRT calibration, pilot (hidden) questions, review UI. Difficulty is a hand-set label (easy/medium/hard).
- **Kept:** rating per topic (simple percent-correct + Elo-style update with fixed item difficulty), spaced repetition, per-area feedback, Svagpunktsträning, Blixtprov.
- Content ships with app releases (and may later be fetched as a signed bundle). The backend is still used for accounts, sync and premium, not for content.

## Consequences
+ Simple, offline by default, no LLM cost, no review pipeline, easy to audit for correctness.
+ Fits a solo developer; the bank can grow by hand over time.
- **Repetition:** two 65-question tests drawn from N questions share about 65·65/N questions on average: ~42 (65 %) at N=100, ~21 (32 %) at N=200, ~14 (21 %) at N=300. So tests are *similar in spirit but not identical*; this is accepted (Kirill: "likt, inte identiskt").
- Memorising answers is possible with a small bank; scene-generated and wording-varied questions reduce this.
- Content growth is manual work.

## Alternatives considered
AI-assisted generation (ADR-0002) – kept as a possible future upgrade, the data model stays compatible (`kind: authored | template | ai`).
