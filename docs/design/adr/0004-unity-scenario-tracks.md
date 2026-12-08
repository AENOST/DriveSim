# ADR-0004: Unity with data-driven scenario tracks

- **Status:** Accepted; foundation started 2026-12-03 (see `packages/sim-contracts` and `apps/unity`)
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

## Implementation notes (2026-12-03)
The rules, vehicle model and scoring live in `apps/unity/Packages/com.drivesim.simcore`, which has **no `UnityEngine` reference**. That keeps them testable in CI without a Unity licence (`apps/unity/SimCore.Tests`, a dependency-free console runner) and leaves the door open to re-scoring an uploaded replay server-side. The seeded RNG is bit-identical to `packages/core/src/rng.js`, checked against a shared fixture, and the vehicle model is checked against the stopping distances in the rule catalog. Determinism is only guaranteed within one runtime: `Math.Sin`/`Cos`/`Tan`/`Atan2` are not bit-identical across platforms, so server-side re-scoring would need fixed-point or a bundled trig table.

## Editor version (2026-12-08)
The skeleton was written against **Unity 2022.3 LTS**, which reached end of life on 7 May 2025 (last build
2022.3.62f3) and no longer receives security or platform updates — a problem for a project that has to pass
App Store and Play Store review in 2027. Nothing had been built in the editor yet, so the cost of moving was
two files. Kirill installed **Unity 6.6**. Unity 6 Update releases get the same QA and support level as an
LTS until the next release supersedes them, and Unity recommends them for new productions; 6.6 is the last
of the Unity 6 family before 6.7 LTS, so the eventual move to that LTS is the planned next hop. The pinned
package versions in `Packages/manifest.json` (URP 14.0.11, Input System 1.7.0) are 2022.3-era and are left
for Unity's own upgrade pass to resolve on first open.

## Alternatives considered
Godot (lighter but smaller mobile ecosystem/asset market), Unreal (heavy for mobile), WebGL/Three.js (store distribution and performance limits), one hard-coded scene per moment (doesn't scale).
