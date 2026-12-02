# 02 – 3D Driving Simulator: Foundation

> Not implemented now. This document fixes the **architecture and contracts** so the 3D game can be built later without redesigning the platform.

## 1. Product intent

A *driving simulator*, not an arcade racer: the learner is graded on **observation, risk assessment, rule compliance and smoothness**, not speed. It complements driving lessons: practise decisions that are hard or dangerous to rehearse (ice, fog, emergency vehicles, hidden cyclists) with instant, rule-referenced feedback.

Target: iOS + Android (phones/tablets first), Unity, offline-capable, shared account with the web app.

## 2. Moments catalogue (scenario families)

| Family | Examples | Key skills graded |
|---|---|---|
| Junctions | Right-hand rule, yield/stop, signalised, left turn on main | Priority, gap judgement, mirrors/shoulder check |
| Roundabouts | Single/multi-lane, exit signalling | Yield, lane choice, signalling |
| Motorway | On-ramp merge, lane change, exit | Speed matching, gaps, following distance |
| Urban | Crossings, buses, parked cars, trams | Hazard scan, VRU awareness |
| Rural | Curves, wildlife, overtaking, narrow roads | Speed vs sight distance |
| Parking | Parallel/perpendicular | Manoeuvring (later) |
| Conditions | Night, rain, fog, **ice/halka**, sun glare | Adaptation of speed/distance |
| Special | Emergency vehicles, road works, breakdown | Rule exceptions, yielding |
| Vulnerable users | Pedestrians, cyclists, e-scooters, children | Anticipation, speed reduction |
| Eco | Anticipation, gear/engine braking, steady speed | Eco score |
| Risk training | Hidden hazards, distraction, fatigue events | Risk perception |

## 3. Architecture: scenario tracks

A **Track** is a self-contained, data-driven scenario (ADR-0004). The game is a *track player* + shared systems.

```
Unity project
├── Core            – bootstrapping, DI (VContainer), config, logging
├── Simulation      – deterministic fixed-step vehicle + traffic sim
│   ├── VehiclePhysics   (arcade-realistic; tuned, not research-grade)
│   ├── TrafficAI        (rule-following agents + scripted "events")
│   └── RoadNetwork      (lanes, priorities, signs, signals as data)
├── Rules           – rule engine: evaluates observations vs rule catalog
├── Scoring         – criteria → score + feedback items (same shape as web)
├── Tracks          – ScriptableObject/JSON track definitions + loaders
├── Presentation    – cameras, HUD, audio, weather/time-of-day, UI
├── Backend         – auth, sync, content download, telemetry (REST client)
└── Platform        – haptics/input, store billing, ads, permissions
```

### 3.1 Track definition (data)

```jsonc
{
  "id": "track.roundabout.yield.001",
  "version": 3,
  "family": "roundabout",
  "learning_goals": ["rf.rbt.yield_left", "rf.rbt.signal_exit"],
  "map": "maps/suburb_a.roadnet",          // road network asset
  "conditions": {"time":"dusk","weather":"rain","friction":0.6},
  "ego": {"spawn":"nodeA","route":["nodeA","rbt1","exit3"]},
  "script": [                               // deterministic event timeline
    {"t":0,"spawn":"npc_car_1","route":"..."},
    {"on":"ego_enters_zone:rbt_entry","spawn":"cyclist_1"}
  ],
  "objectives": [{"id":"yield","type":"must_yield","to":"rbt_circulating"}],
  "scoring": {"profile":"standard","weights":{"rules":0.5,"risk":0.3,"smooth":0.1,"eco":0.1}},
  "pass": {"min_score": 75, "no_critical_faults": true}
}
```

Tracks are **content** (versioned, validated, downloadable) – not code. A new moment = new JSON + assets, not a new build (apart from new asset bundles).

### 3.2 Rule evaluation (shared with web)

- The **rule catalog** (ADR-0007) exports a compact JSON of `RuleFact`s with machine-readable **predicates** for those rules that can be checked in simulation (e.g. `must_yield`, `max_speed(zone)`, `min_following_time(2s)`, `signal_required(maneuver)`).
- Unity's `Rules` module implements a fixed predicate vocabulary. Each fault references a `RuleFact.id` → feedback text, source and **"train this in the quiz"** deep link back into the theory side. This is the integration that makes the two products one learning loop.

### 3.3 Scoring

Four axes, each 0–100, weighted per track:

| Axis | Examples |
|---|---|
| **Rules** | Priority violations, speeding, wrong lane, missed signal |
| **Risk** | Time-to-collision margins, near-misses, hazard-scan (head-look proxy via camera/shoulder-check input), speed vs visibility |
| **Smoothness** | Jerk, harsh braking, steering reversal rate |
| **Eco** | Fuel model proxy: acceleration profile, engine braking, idle |

Faults have severity `minor | major | critical` (critical = auto-fail like the real driving test). Output is a `RunReport` (JSON) uploaded to backend.

### 3.4 Determinism & replay

Fixed-timestep sim + seeded RNG + recorded input stream ⇒ **replay & server-side audit** (anti-cheat for leaderboards later, bug reproduction now). Replays power the feedback "ghost view": *what you did vs. what you should have done*.

## 4. Content & asset pipeline

- **Road networks:** authored in-editor from modular road kits; exported as `.roadnet` (nodes, lanes, priorities, signs, signals) – the same *data* can drive the **2D SVG board** in the web app (top-down projection) so one junction definition can power both quiz scene and 3D scene (stretch goal).
- **Assets:** license-clean only (CC0/CC-BY/purchased with commercial licence; track in `ASSETS.md`). Prefer low-poly stylised-realistic to keep install size and GPU cost down.
- **Delivery:** Addressables asset bundles; base app ≈ < 150 MB, tracks downloaded on demand (CDN via Supabase Storage / object storage).
- **Authoring workflow:** Track JSON validated in CI by a headless Unity/EditMode test + schema check.

## 5. Backend contract (shared with web)

| Endpoint (Edge Function / PostgREST) | Purpose |
|---|---|
| `GET /tracks/manifest?since=` | List available tracks + versions + signed URLs |
| `POST /runs` | Upload `RunReport` (+ optional compressed replay) |
| `GET /me/skills` | Skill model incl. 3D axes (same θ framework; topics extended with `sim.*`) |
| `POST /telemetry/batch` | Opt-in, privacy-minimised analytics |

3D runs update the same `skill`/`due_facts` tables: *failing a roundabout yield in 3D lowers `θ_rbt` and schedules the matching quiz facts* – and vice versa.

## 6. Performance & platform constraints

- Target 30 fps stable on 3-year-old mid-range phones; 60 fps on modern; thermal-aware quality tiers.
- URP, baked lighting where possible, GPU instancing, LODs, occlusion culling; traffic budget ≤ ~25 active agents.
- Input: tilt/virtual wheel + pedals/auto, or touch wheel; accessibility: auto-brake assist toggle, colour-blind HUD.
- Store compliance: privacy labels, ATT (if ads), age-rating, data-safety form (see ADR-0008).

## 7. Risks

| Risk | Mitigation |
|---|---|
| Scope explosion (3D is huge for one dev) | Vertical slice first: **one** roundabout track end-to-end incl. scoring + backend upload |
| Asset licensing / look consistency | Single art-style kit, `ASSETS.md`, CI check |
| Vehicle feel "arcade" | Tune against a small set of real-world reference metrics (stopping distance by speed/friction) taken from the same rule catalog |
| Rule/engine drift between web and Unity | Shared catalog + contract tests (same JSON fixtures run on both) |
| Mobile performance | Early profiling milestone on real devices |

## 8. Foundation deliverables *now* (no gameplay)

1. `packages/rule-catalog` (JSON schema + first ~100 facts).
2. Track JSON Schema + 1 sample track definition (not playable).
3. `RunReport` schema + DB tables + `POST /runs` stub.
4. Unity repo skeleton (folders, assembly definitions, CI build) – optional, after theory MVP.
5. Contract-test fixtures: scene → expected outcome, consumable by JS and C#.
