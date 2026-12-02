# ADR-0002: Hybrid question engine with offline AI and human review

- **Status:** Superseded in part by [ADR-0009](0009-fixed-curated-question-bank.md) – AI pipeline deferred
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
Goal: practically unlimited, varied, *correct* questions that feel like the real test without copying it. A pure hand-written bank doesn't scale; pure live-LLM generation can't guarantee correctness, cost or latency.

## Decision
Combine: (1) **parametric templates + scene generator with a rule oracle** (provably correct keys), (2) **offline AI batch drafting** from curated `RuleFact`s, (3) **automated validators** (schema, source, blind-solve, ambiguity, duplicates), (4) **human review** before publish. No LLM in the exam path. Original content only; we model learning goals, not Trafikverket wording.

## Consequences
+ Correctness is enforceable; cost predictable; works offline; exam is reproducible (seeded).
+ Strong portfolio story (LLM + validation + human-in-the-loop).
- Review capacity is the bottleneck (Q12); templates mitigate.
- More moving parts than a static bank.

## Alternatives considered
Static hand-authored bank only (not enough variety); live LLM generation (unverifiable keys, cost, latency, injection surface); scraping/copying exam-like questions (legal and ethical problems).
