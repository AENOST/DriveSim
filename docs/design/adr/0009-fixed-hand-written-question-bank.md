# ADR-0009: A fixed, hand-written, source-checked question bank (no AI generation in v1)

- **Status:** Accepted (written retroactively on 2026-12-03; the decision itself was taken when the bank was started and has been followed since)
- **Date:** 2026-12-03
- **Deciders:** Kirill

## Context
ADR-0002 planned a hybrid engine with offline AI drafting and human review. The first useful product needs trustworthy questions sooner than that pipeline can be built and reviewed, and a wrong traffic rule is worse than a missing question.

## Decision
- The v1 bank is **fixed and hand-written**: every question is authored from an atomic, sourced `RuleFact` (ADR-0007) and cites it through `fact_ids`; only **high-confidence** facts may be used.
- **No AI-generated questions** ship in v1. Text in the bank comes from facts that were read in their source (law text or authority pages), not from memory.
- Every item starts as `review: pending`; nothing counts as human-reviewed until a person approves it (review documents are generated into `docs/review/`).
- No hidden pilot questions in exams in v1; scoring is simple and transparent.
- The bank's size is a stated limitation, not hidden: `assemble()` warns while the bank holds fewer than three exam lengths (195 items) because two exams then overlap heavily.

## Consequences
+ Every answer can be traced to a source; wrong or outdated rules can be found by fact id.
+ Small, auditable surface for the CV story ("content you can verify").
- Growth is slow (each fact needs a source check); reaching hundreds of items takes repeated source rounds.
- No scene/image questions until the scene engine exists.

## Alternatives considered
AI drafting with human review first (ADR-0002, deferred until review capacity exists); copying questions from third-party sites (licence and accuracy risk).
