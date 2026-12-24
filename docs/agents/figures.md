# Figures: what the Visual lane may change, and what must stay

Kirill, 13 Dec: Gemini should be able to change the figures in both games directly, so the look can move
faster. This page is the contract. It covers the **junction and sign games in the web app** and the
**3D town in Unity**.

The split is the same in both places:
- **Visual (Gemini)** decides what a figure looks like.
- **Core / the Unity code** decides where it stands, which way it faces, how it moves, and what is right.

---

## 1. Web: `apps/web/js/figures.js` (Visual owns the whole file)

`board.js` (Core) lays out the junction, places each figure, rotates it, animates the correct order and
handles clicks. It calls these functions in `figures.js` to draw:

| Function | Draws | Around (0,0), inside |
|---|---|---|
| `car(g, color)` | a car seen from above, **nose up (−y)** | x −11…11, y −20…20 |
| `ped(g, color)` | a pedestrian seen from above | x −7…7, y −14…11 |
| `sign(g, kind)` | small sign at a junction arm: `yield`, `stop`, `main` | ±17 |
| `light(g, state)` | traffic light: `red` or `green` | x −7…7, y −16…16 |
| `badge(g, n)` | the order number after answering | ±11 |
| `bigSign(g, id)` | the big sign in the Vägmärken game, post included | ±52, post down to y 60 |
| `PALETTE` | colours that carry meaning (below) | — |

**New road users (asked for 15 Dec 2026, not drawn yet).** `board.js` already calls these when a junction
needs them. Until they exist, no junction may use them; `tests/e2e/figures.py` reports them as WAIT. The
full brief, with what each must show and why, is `docs/agents/briefs/web-new-road-users.md`.

| Function | Draws | Around (0,0), inside | Must carry |
|---|---|---|---|
| `bike(g, color, opts)` | a cyclist seen from above, **front up (−y)** | x −6…6, y −14…14 | `data-figure="bike"`; `.fig-front` on front parts; `.fig-actor` filled with `color` |
| `bus(g, color, opts)` | a city bus from above, **front up** | x −13…13, y −36…36 | `data-figure="bus"`; `.fig-front`; `.fig-actor` = `color`; `opts.blink` `'left'`/`'right'` lights that side's indicators with class `fig-blink-on`, and none is lit otherwise |
| `emergency(g, color, opts)` | an ambulance from above, **front up** | x −12…12, y −26…26 | `data-figure="emergency"`; `.fig-front`; `.fig-actor` = `color`; at least two `.fig-bluelight`, clearly blue |
| `police(g, pose)` | a police officer from above, **facing down (+y)**, towards the driver coming from the bottom | ±12 | `data-figure="police"` and `data-figure-kind` = pose; `.fig-front` on the face side; `.fig-police-arm` on the signalling arm. Pose `'beckon'` = waving that driver forward. No other pose without a sourced rule from Core |

For all four: no SMIL (`<animate>`), no `<image>`. Flashing blue lights may only be animated from
`style.css`, and only inside `@media (prefers-reduced-motion: no-preference)`.

**Change freely:** shapes, details, strokes, shading, proportions within the box, every colour that
isn't in `PALETTE`, and the `PALETTE` values themselves as long as the rules below still hold. You can
add `<defs>` gradients inside a figure. You can also restyle from `style.css` using the `fig-*` classes
(CSS overrides SVG fill attributes).

**Keep:**
1. Every function and its arguments. `board.js` calls them by name.
2. Draw around (0,0), inside the box. Too big a car overlaps the next lane, and on a junction diagram
   that reads as a different traffic situation.
3. **A car points up at rotation 0.** `board.js` turns it to face its road. A flipped car drives
   backwards through the explanation.
4. **Road signs must stay the real Swedish sign.** Shape and colour *are* the meaning: a triangle with
   a red border is väjningsplikt, a yellow diamond is huvudled. A "modernised" sign teaches the wrong
   sign. Style the post and the outline as you like; keep the sign itself as in vägmärkesförordningen.
5. **`PALETTE.actor`:**
   - `YOU` stays blue. The alt text says "you are the blue car" in both languages.
   - The car colours `YOU`, `A`, `B`, `C` stay clearly different from each other.
   - The answer buttons read the same `PALETTE`, so dots and cars always match. Don't hardcode actor
     colours anywhere else.
6. **Traffic lights:** red on top, green at the bottom, and the unlit lamp clearly darker than the lit
   one.
7. Keep `data-figure` and `data-figure-kind` on the groups, and the `fig-car-body`, `fig-car-lamp` and
   `fig-ped-body` classes on those parts. The tests find figures by them.
8. No `<image>` with a remote URL, no external fonts (CSP). Everything ships from the repo.

**Not yours, even though it's visual:** the road, grass, lane markings and zebra in `board.js`. They are
part of the junction's geometry. Ask in an issue if you want them restyled, and they can move over too.

**Checked by** `tests/e2e/figures.py` (in CI). It renders every junction and every sign and checks:
- each figure fits its box, and cars point up
- every figure is painted its actor colour, and buttons match figures
- "you" is blue
- colours differ within every junction, and the four car colours differ from each other
- both lights work
- every sign has a drawing

It does not judge taste.

---

## 2. Unity: the 3D town (`apps/unity/Assets/DriveSim/Runtime/`)

Four files build the figures from primitives at runtime. In each, the colour block is marked
`// ---- LOOK … // ---- END LOOK`. Inside those markers everything is yours. Outside them, you may also
change the **shape-building code** of the same file, keeping the rules in the table.

| File | Builds | You may also change | Must stay |
|---|---|---|---|
| `CarBody.cs` | every car: the learner's and traffic | the `---- building` section: body profile, glass, lamps, plates | **Origin = rear axle.** `Length`, `Width` and `CentreZ` come from the spawner/simulation: don't hardcode a different size, or cars visually overlap where the simulation says there's a gap. The lamp objects (`brakeOn`, `brakeOff`, `blinkL`, `blinkR`, `reverseLamp`) must still exist; `Update()` switches them on and off (indicator and brake lights teach). |
| `Assets/ThirdParty/Mint/…/Vehicles/{van,lorry,bus}-a/` | the van, lorry and bus of the traffic (`CarBody.BuildLarge`) | the textures; `look.json` names the surfaces and the paint `variants` | Origin where a car's is, front 3.6 m ahead. `length` comes from the simulation. The bus has doors on the right (kerb side) only. Keep the part names `near`, `mid`, `far` and `lamp …`, and the plate places in `signals.json`. |
| `PedestrianFigure.cs`, `Assets/ThirdParty/Mint/…/People/` | people | the textures (`<name>.jpg`, `<name>_2.jpg`), and the `Part(...)` calls of the simple stand-in | The joint names in the models drive the walk (`PeopleMotion.cs`). The stride stays tied to height and speed (feet don't skate). The look-left-and-right before crossing stays: it's the habit the app teaches. Keep the three levels of detail. |
| `TownDressing.cs` | pavements, kerbs, trees, lamps, props | tree and lamp shapes | Nothing on the road: positions come from the track, not from you. Trunks, lamp posts and houses are solid (`Solids` feeds the simulation): a shape you make much wider or narrower than its footprint will look wrong when a car stops against it - say so in your PR. **Every distinct colour is one draw call**, so keep the palettes about the size they are. It has to run on a phone. |
| `SwedishHouse.cs` | the houses: eight Swedish building types, near and far version | colours in LOOK, window and roof details | The near and far version must use the random numbers in the same order, or a house changes when you drive up to it. The footprint stays W by D: it is solid. |
| `SwedishTree.cs` | trees and garden plants, near and far version | tints in LOOK, shapes | The trunk is solid and stands where the layout says. More cards cost see-through pixels, which is what a phone is slow at. |
| `SwedishStreet.cs` | bikes, benches, lamps, flags, manhole covers | colours in LOOK, shapes | Solid: keep each thing inside the length in `HalfLength` and 0.6 m deep (`TownDressing.Street.cs`), and below a driver's eyes (1.1 m) unless it is a thin post. |
| `TownDressing.Houses.cs` | where houses, fences and hedges stand; the house materials | gloss and bump numbers in LOOK | `JunctionClear`, `CornerSetback` and the 1 m limit on fences and hedges keep the view open at junctions. Do not lower or raise them for looks. |
| `DriverCockpit.cs`, `DriverCockpit.Cabin.cs` | the driver's view: dashboard, steering wheel, doors, roof, seats, bonnet | the colours at the top of `DriverCockpit.cs`, the shapes in `DriverCockpit.Cabin.cs` | The eye point is `DriverCockpit.EyeInCar`: nothing may sit between it and the road ahead that a real car would not put there. Roof, glass and bonnet follow measurements of the car model. Everything is in the cabin frame (`CabinZ`). The wheel turns from `wheelSpin`; keep it. Keep the dial's 0-140 km/h scale matching the on-screen speedometer. |
| `SceneLook.cs` | sun, sky, ambient light, haze, grass | everything in the LOOK block | Daylight stays daylight (lessons are `"time": "day"` in the track); the haze must not hide anything within about 150 m, where traffic and signs are. |
| `TrackView.cs` | the road surface, roundabout islands, edge lines, painted markings | the LOOK block only: `RoadColour`, `IslandColour`, `EdgeColour`, `Marking`, `RoadMaterial()`, `IslandMaterial()` (e.g. a subtle procedural asphalt texture) | Everything else in the file is Core. Markings stay white and readable; never change where a line, zebra or stop line is, its width, or dashed vs solid - those carry the rules. Sign colours (`SignRed`, `SignYellow`, …) are the real Swedish sign colours and are not in the LOOK block. |
| `Minimap.cs`, `TownMap.cs` | the minimap: land, town streets, country road, the planned route, the car arrow, the finish dot | the colours in the LOOK blocks, `MetresPerPixel` in `TownMap.cs` | The route is the instructor's plan (`RouteOutline`) and must stay clearly the strongest colour on it; the streets come from the track. Do not add anything that is not in the track or the plan. `MetresPerPixel` below 2 makes the texture large - it has to fit in a phone's memory. |
| `DriverCockpit.Gauges.cs`, `DriverCockpit.Screen.cs`, `DashMap.shader` | the car's dials, warning lamps and map screen | colours, line widths, the shapes of the figures and lamps | Every needle and lamp shows a real or calculated value (see `apps/unity/README.md`, "The car's own dials"). A warning lamp may only light in the start-up test. The numbers on the scales must stay where the needles point. |
| `DriverCockpit.People.cs`, `HandShape.cs` | the learner's arms and hands, the instructor in the passenger seat | the LOOK blocks: colours of sleeves, jeans and skin, which body the instructor has | The hands must leave the dials and the map screen free when the wheel is straight. `HandShape.Bar` is the thickness of the wheel's grips: change both together. Where the hands hold is `WheelHands.cs`. The seat belt is fitted to the body `instructor`: another body needs new points in `Across`. |

**Check before a PR:** open the project in Unity and press Play in `TrackSandbox`. **CI does not
compile these files**; the C# job only builds the simulation core. A typo here passes CI and breaks the
editor ("All compiler errors have to be fixed before you can enter playmode!"). Say in the PR that you
ran it in the editor.

---

## 3. One rule for both

Figures make the scene readable; they never add information the scene doesn't have. Don't add a number,
a speed, a "correct" tick or a badge to a figure unless the game supplies the value. That's the same
never-invent-data rule as everywhere else (`GEMINI.md` §7).
