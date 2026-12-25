# ADR-0015: Third-party 3D models — CC0 only, and only where code is not better

- **Status:** Accepted
- **Date:** 2026-12-18
- **Deciders:** Kirill
- **Closes:** open question Q11 (asset licensing). Touches Q8 (repo size) without changing it.
- **Extends:** ADR-0014 (lesson mode, the "look").

## Context

Everything in the 3D town is built in code today: the learner's car (`CarBody`), buses, pedestrians,
houses, trees, lamps and the road itself (`TownDressing`, `TrackView`). That was deliberate. Code-built
geometry needs no asset management, merges into a few dozen draw calls, and follows the track JSON exactly.

Kirill wants the town to look closer to a reference image made in Gemini on 2026-12-18: falu-red and pale
yellow wooden houses, birch trees, a corner shop with awnings, a white learner car with an ÖVNINGSKÖR
roof sign. Boxes and cones get only part of the way there, so the question is which pieces should become
real 3D models, and under what licence.

The repo is public, so any model in it is redistributed to anyone who clones it. Most marketplace licences
(the Unity Asset Store EULA included) do not allow that.

## Decision

1. **Licence: CC0 1.0 only.** No CC-BY, no purchased packs, no "free for personal use". CC0 needs no
   attribution, can sit in a public repo, and can ship in a store app. If something is only available
   under another licence, it is not used. Changing this needs a new ADR.

2. **Mixed approach (Kirill, 2026-12-18).**

   | Stays built in code | May become a CC0 model |
   |---|---|
   | The learner's car and all other road users: the blinkers, brake lights and reverse lamp are wired to the controls in `CarBody` | Trees, bushes, hedges |
   | The road, kerbs, markings: drawn from the track JSON, which tiles cannot follow | Villas and small houses at the edge of town (fixed footprints fit there) |
   | Traffic signs: each must be the exact Swedish sign a rule fact names | Fences, benches, bins, post boxes and other props |
   | Multi-storey blocks in the centre: their width, depth and floor count vary per lot | A corner shop or two, if one fits a lot without stretching |

3. **Every model is listed.** `apps/unity/ASSETS.md` names each file or folder under
   `apps/unity/Assets/ThirdParty/`, its pack, its author, its licence and where it was downloaded.
   `scripts/check-unity-assets.js` (part of `npm test`, so CI) fails when:
   - a model file anywhere under `apps/unity/Assets/` is not covered by a ledger row,
   - a file under `ThirdParty/` is not covered, or has no `.meta`,
   - a row's licence is not `CC0-1.0`, or its source is not a URL,
   - a row points at something that no longer exists.

4. **Collision stays honest.** A model that replaces a house or a tree must still register a footprint in
   `TownDressing.Solids`, taken from the model's real size, or the car will drive through it.

5. **Only what is used is committed.** No whole packs, no `.blend` sources, textures at most 1024 px.

## Consequences

- The look can improve without touching the simulation or the rule logic.
- The town gets more draw calls than today's merged meshes. Materials need GPU instancing, and the result
  must be checked on a mid-range Android phone before it ships.
- Nobody can add an unlicensed model by accident; CI stops it.
- Repo size is not a concern yet (the CC0 packs considered are 2–21 MB zipped, and only parts are used).
  Q8's 1 GB threshold for Git LFS or a split stands.
- Importing happens in the Unity editor on Kirill's machine, which is the ChatGPT lane. The brief is
  `docs/agents/briefs/unity-cc0-models.md`.

## Amendment, 2026-12-23: vans, lorries and buses are models too

Kirill asked for all traffic to look at least as good as his own car, with ready-made models. So "all other road users"
moves out of the left column in decision 2 for vans, lorries and buses: they are CC0 models, and `CarBody` lights their
blinkers and brake lamps as it does for cars. Cars stay code-built in the repo, because no CC0 car found so far is good
enough; on a machine that has models in the git-ignored `LocalVehicles` folder, those are drawn instead.

The 1024 px limit in decision 5 is 2048 px for these: one texture covers a whole vehicle, 5 to 10 m long.

## Amendment, 2026-12-23: people are models too

Kirill asked for more, and more realistic, pedestrians. People built from capsules and boxes cannot get there, so
pedestrians also move out of the left column in decision 2. They are CC0 models from Mint, the source of the vans, lorries
and buses. The originals stand still; the skeleton was fitted by us, and `PedestrianFigure` moves the joints in code, so
walking speed, waiting and looking left and right still follow the simulation. Textures keep the 1024 px limit. If a model
is missing, the old shape-built person is drawn instead and a warning is logged.
- **Sounds (2026-12-24)** follow the same rule: CC0 only, under `ThirdParty/`, listed in `ASSETS.md`. A sound made by us
  lies in `Assets/DriveSim/Sounds` and needs no row.
