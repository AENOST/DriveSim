# ADR-0004: Unity with data-driven scenario tracks

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
3D game must support many moments (junctions, roundabouts, weather, VRU...) on iOS and Android and be buildable incrementally by one developer.

## Decision
Use **Unity (C#, URP)**. Architecture = shared systems (vehicle sim, traffic AI, rule evaluation, scoring) + **Tracks as versioned data** (JSON/ScriptableObject) with scripted events, objectives and scoring profiles. Deterministic fixed-step simulation with seeded RNG and recorded input for replay/audit. Tracks downloadable via Addressables.

## Consequences
+ Mature mobile pipeline; new moments are content, not code; replays enable feedback and anti-cheat.
+ Rule faults reference the shared rule catalog → links 3D back to theory training.
- Unity learning curve and app size; per-track art cost; determinism requires discipline (no variable-dt physics).

## Alternatives considered
Godot (lighter but smaller mobile ecosystem/asset market), Unreal (heavy for mobile), WebGL/Three.js (store distribution and performance limits), one hard-coded scene per moment (doesn't scale).
