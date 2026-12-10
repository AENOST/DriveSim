# Brief: details for the driving-lesson town (drivesim.details/1)

For the Visual lane (Kirill's friend + Gemini). Written by Kirill + Claude, 2026-12-10.

## What this is

The Unity driving lesson draws a small Swedish town around the roads by itself: pavements, houses, trees, street
lamps (`apps/unity/Assets/DriveSim/Runtime/TownDressing.cs`). This brief lets you add **details** on top: benches,
bus shelters, planters, shop signs, hedges, fences and more. You describe them in one JSON file per track; the game
draws them; CI checks them.

Details are **decoration only**. They cannot change the roads, the traffic rules, the instructor or the score, and
the checks are built so that they cannot.

## The only files you edit

| File | What |
|---|---|
| `packages/sim-contracts/details/<track>.json` | The source. `<track>` is the track id without `track.`, e.g. `town.block.001.json` |
| `apps/unity/Assets/StreamingAssets/details/<track>.json` | A byte-for-byte copy of the source (CI fails if they differ). For a new file, Unity makes a `.meta` next to it on first open; commit that too |

Nothing else. If a detail you want needs a new prop type or a code change, open an issue or tell Kirill instead.

Work on a branch, open a PR, let CI judge. Run `npm test` locally first: the details checks are in
`tests/sim-contracts.js` and print exactly which prop is wrong and why.

## The format

Shape: `packages/sim-contracts/schema/details.schema.json`. Working example:
`packages/sim-contracts/details/town.block.001.json`.

```json
{
  "schema": "drivesim.details/1",
  "track": "track.town.block.001",
  "author": "Visual lane (Gemini)",
  "props": [
    { "type": "bench", "pos": [-60, 5.6], "facing_deg": -90, "note": "facing the road" },
    { "type": "shop_sign", "pos": [126, 5.8], "facing_deg": -90, "text": "Konditori", "color": "#8f241c" },
    { "type": "hedge", "pos": [20, 8], "to": [40, 8] }
  ]
}
```

Coordinates are metres in the track's own system: **x east, y north**. `facing_deg` is the way the front faces:
0 = east, 90 = north, -90 = south, 180 = west. Roads, junctions and signs are in
`packages/sim-contracts/tracks/<track>.json` under `map.lanes` and `map.signs`.

Prop types: `bench`, `picnic_table`, `bin`, `bollard`, `planter`, `flowerbed`, `bike_rack`, `bus_shelter`, `kiosk`,
`fountain`, `flagpole`, `mailbox`, `tree`, `hedge` and `fence` (these two need `to`), `shop_sign` (needs `text`).

Optional on any prop: `facing_deg`, `scale` (0.5–2), `color` (`#rrggbb`), `note` (for people, not drawn).

## The placement rules CI enforces

1. **Off the road.** Every part of a prop keeps at least 3.8 m plus its own radius from a lane centreline. The
   pavement runs 3.5–6.5 m from the centreline, so small props (bin, bollard, mailbox) can stand on its outer half.
2. **Signs stay visible.** Nothing within 2.5 m (plus its radius) of a traffic sign.
3. **Not on the start.** Nothing within 6 m of where the learner's car starts.
4. **Shop-sign text is plain.** 1–24 letters, digits, spaces and `& ' . , ! -`. Nothing that reads like a traffic
   sign or a speed: no STOP, km/h, väjningsplikt, parkering, huvudled, bare numbers.
5. **Known fields only.** Unknown fields are rejected, so nothing can smuggle in data the simulation might read.
6. **At most 800 props** per track. It has to run on a phone.

## Style

The look Kirill chose: one style between low-poly, realistic and cartoon. Clean shapes, real proportions, warm
Scandinavian colours. The houses use falu red, ochre, white, pale yellow, grey-blue, brick and sage; the UI uses the
web app's palette. Shop names should feel like a Swedish small town (Konditori, Blomsterhandel, Cykelverkstad,
Antikvariat) and must be made up. No real brands, no real people.

## What is not yours here

Roads, lanes, zones, rules, signs, NPCs, the instructor and scoring are the Kirill + Claude lane
(`docs/agents/COLLABORATION.md`). A traffic sign is never a detail: it needs a sourced rule fact and lives in the
track file. If a place in the town would make more sense with a different road layout, say so in the PR and we
will change the track.
