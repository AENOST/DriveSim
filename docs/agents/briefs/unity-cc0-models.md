# Brief: CC0 models for the 3D town (Unity editor work)

**For:** ChatGPT (Unity editor + Visual lane), run by Kirill on his machine.
**Decided by:** Kirill, 2026-12-18. Rules: `docs/design/adr/0015-third-party-3d-models.md`.
**Written by:** Claude, who could not download the packs or open Unity. The picks below are based on each
pack's published description, not on opening the files. **Check each one in the editor before you commit it.**

## Goal

Make the town look closer to the reference image (falu-red and pale yellow wooden houses, white window
frames, birch trees, hedges, a corner shop with striped awnings, low-poly but clean), using CC0 models
for the things in the right-hand column of ADR-0015 §2. Everything in the left-hand column stays built in
code: cars, buses, road, kerbs, markings, signs, and the multi-storey centre blocks.

## Packs to try, in order

| For | Pack | Author | Where | Why |
|---|---|---|---|---|
| Birch and other trees, bushes | Stylized Nature MegaKit | Quaternius | https://quaternius.com/packs/stylizednaturemegakit.html | CC0, FBX and glTF, 40 trees including birch, textured |
| Alternative trees | Textured LowPoly Trees | Quaternius | https://quaternius.itch.io/textured-lowpoly-trees | CC0, 45 trees, birch textures |
| Villas, fences, driveways | City Kit (Suburban) | Kenney | https://kenney.nl/assets/city-kit-suburban | CC0, 35+ models, built to fit together |
| Corner shop, small town buildings | LowPoly Buildings | Quaternius | https://opengameart.org/content/lowpoly-buildings-pack | CC0, includes stores; use only if one fits a lot without stretching |
| Street props | City Kit (Roads) | Kenney | https://kenney.nl/assets/city-kit-roads | CC0; use **props only**, not the road tiles |

Confirm the CC0 licence on the download page itself before using any of them. If a page says anything other
than CC0 / Creative Commons Zero, do not use that pack.

**Honest caveat:** none of these is Swedish. Kenney's houses are American-suburban in shape. Retint walls
falu-red (`TownDressing.FaluRed`) or pale yellow and roofs dark grey or tile red. If the result still looks
less Swedish than today's code-built houses, keep the code-built ones. The goal is the look, not "models".

## How to add them

1. Put files under `apps/unity/Assets/ThirdParty/<Pack>/`, for example `ThirdParty/QuaterniusNature/`.
   Only the models you actually use: no whole packs, no `.blend`, textures at most 1024 px. Prefer FBX;
   Unity reads it without an extra package.
2. Open the project, let Unity create the `.meta` files, commit them all.
3. Add one row per folder (or per file) to `apps/unity/ASSETS.md`: path, pack, author, `CC0-1.0`, the
   https page you downloaded from.
4. Run `npm test`. `scripts/check-unity-assets.js` fails if anything is unlisted, has no `.meta`, or is not CC0.

## How to use them in the town

`TownDressing.cs` is Visual-lane code (`docs/agents/figures.md`). Where a model replaces a code-built piece:

- **Keep the obstacle.** `Tree()` registers `Obstacle.Circle(..., 0.25f * scale)` for the trunk, and
  `House()` registers `Obstacle.Box(...)` for the footprint. A model must register the same kind of
  footprint, sized from the model's real bounds, or the car will drive through it.
- **Keep the placement.** Where a thing stands is decided by the existing code (lots, setbacks, `Free()`).
  Swap what is drawn, not where.
- **Villas only at the edge.** The centre's 3–6 floor blocks get their width, depth and floors per lot;
  a fixed model cannot fill them. Use models for the villa lots at the edge of town.
- **Draw calls.** Today each colour is one merged mesh. Models add draw calls: turn on GPU instancing on
  their materials and mark placed instances static where they never move.
- **Seeded.** Pick model variants from the same `rng` the code already uses, so a track always gets the
  same town.

## Done when

- Trees and edge-of-town villas use CC0 models, everything else as before.
- `npm test` is green, including the asset gate.
- The project opens and plays in the editor version in `ProjectSettings/ProjectVersion.txt` with no new
  Console errors, and the car still stops at trees and houses.
- The PR has a before/after screenshot in `docs/screenshots/` and says how it ran on a phone, or says
  plainly that it has not been tried on one yet.
