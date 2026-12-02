# ADR-0007: Single source of truth: versioned rule catalog

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
Rules are needed by quiz items, scene oracles, explanations, backend scoring and the Unity rule engine. Duplicating them guarantees drift and wrong keys.

## Decision
Maintain `packages/rule-catalog`: atomic `RuleFact`s (`id`, bilingual statement, area/topic, **source** with law/section/version, validity dates) plus, where checkable in simulation, **machine-readable predicates** (e.g. `must_yield`, `max_speed`, `min_following_time`). Every item, explanation, track objective and fault references fact IDs. Catalog changes are versioned and trigger re-validation of dependent content.

## Consequences
+ Traceable keys, one place to update when rules change, glue between theory and 3D.
- Up-front curation effort; predicate vocabulary must be kept small and stable.

## Alternatives considered
Embedding rules in each item/track (drift), relying on LLM knowledge at runtime (unverifiable).
