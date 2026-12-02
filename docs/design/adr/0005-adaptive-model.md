# ADR-0005: Elo/IRT-style skill model plus spaced repetition

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
Need per-topic weakness detection, difficulty-adapted practice and a credible "readiness" number, with sparse early data and explainable behaviour.

## Decision
Per learner and topic keep a rating θ; item difficulty b. `P = σ(θ − b)`; θ updated online with decaying K; **b re-estimated offline** by nightly calibration (1PL/2PL fit) which also flags anomalous items. Add per-fact **spaced repetition** (SM-2/FSRS-like) for missed rules. Readiness = Monte-Carlo probability of ≥ 52/65 on the Provläge blueprint. Provläge itself is non-adaptive.

## Consequences
+ Cheap, explainable, works from few answers; calibration doubles as content QA.
- Needs enough responses to calibrate (priors + pilot items bridge the gap); SRS requires backend/sync.
- 1PL ignores guessing/discrimination initially (2PL/3PL later).

## Alternatives considered
Full CAT/3PL from day one (data-hungry), simple percent-correct per topic (no difficulty awareness), pure SRS (no readiness estimate).
