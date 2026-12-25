# ADR-0014: Driving-lesson mode — an instructor in a small town

- **Status:** Proposed
- **Date:** 2026-12-09
- **Deciders:** Kirill
- **Extends:** ADR-0004 (Unity, data-driven tracks). Does not replace it.

## Context
ADR-0004 planned short, scripted scenario tracks: one roundabout, one junction, scored in isolation. Kirill
wants the 3D part to feel like an actual driving lesson on the phone: you drive around a small town, a
virtual instructor tells you where to go, and you are judged both on following directions and on obeying
traffic rules while you do it. A lesson is passed or failed on points, like a real one.

## Decision
Add a **lesson mode** on top of the existing simulation. Decisions as Kirill stated them (2026-12-09):

1. **Platform.** The web app becomes a store app later. Until then the game is built and run in Unity
   on its own; it does not run in the browser (ADR-0004 rejected WebGL and that stands).
2. **What is judged.** Both: following the instructor's route, *and* the traffic rules along the way.
   They are scored separately, because a missed turn and a missed give-way are very different errors.
3. **Instructor.** A synthetic voice gives instructions and calls out mistakes. Rule faults cost points;
   a lesson passes when the score stays above a threshold.
4. **Voice and text.** Both on by default, each switchable in settings (no sound on a bus; text for a
   deaf learner).
5. **World size.** A small town. Built to grow: it starts as a few blocks and gains areas over time.
6. **Two kinds of lesson.** A free *general lesson* that mixes everything, and an *area lesson* unlocked
   after the matching theory area (e.g. roundabouts after studying roundabouts).
7. **Controls.** Tilt, an on-screen wheel and buttons — chosen in settings.
8. **Who builds it.** Kirill and Claude, starting now.

## Architecture
Everything that decides an outcome stays in SimCore (no `UnityEngine`), so it is testable in CI and can be
re-scored later:

- **Road network.** Lanes joined into a graph at junctions, so a route can be planned. Today a track is
  one fixed ego path; the town needs connections.
- **Route planner.** Picks the next manoeuvre from the graph ("second exit", "turn right at the next
  junction"), seeded so a lesson can be replayed.
- **Instructor.** Turns the route into instructions with a lead distance ("in 100 metres, turn right"),
  and turns rule faults into call-outs. Emits *events*; Unity only speaks or prints them.
- **Lesson score.** Two separate tallies — route and rules — and a pass threshold.

Unity owns only presentation: the town's look, the voice, the HUD, the controls.

## Rules that do not bend
- **Every sign, priority and speed limit in the town is content, not decoration.** It must match a sourced
  fact in `packages/rule-catalog`. An instructor that tells a 16-year-old the wrong rule is worse than no
  instructor. A road whose rule has no source is not drawn until it has one.
- **The pass threshold is a design choice, not a measurement of driving ability.** The UI says
  "godkänd övningslektion", never anything that reads as a driving-test verdict.
- **Results shown to a driving school are self-reported**, exactly as practice results are today (scoring
  still runs on the device). Same consent rules as ADR-0011.

## Consequences
+ The thing that sets the app apart from quiz apps; reuses the vehicle model, rules, scoring and replay.
+ Area lessons tie the 3D part back to theory, as ADR-0004 intended.
- Much more content than a set of scenarios, and all of it must be fact-checked.
- A town on a phone is an art and performance budget one person can easily overrun. Grow it in small,
  finished pieces rather than building a large empty one.
- Touch steering is hard to make feel good; expect iteration.

## First slice
One area lesson in the roundabout that already exists: the instructor gives directions, both tallies run, the
lesson passes or fails. It proves the loop before any town is built.

**Built 2026-12-09.** `Lesson.cs` in SimCore (loader, `LessonRun`, Swedish and English wording), lessons as
their own files under `packages/sim-contracts/lessons` validated on both the JS and C# side, and
`TrackRunner` printing the instructor and both tallies. The roundabout map has one exit, so the lesson has two
real instructions rather than the three or four hoped for — padding it with directions the map cannot back
would teach nothing. The town is what brings more.

Two things the tests turned up rather than confirmed:
- A car at 55 km/h cannot hold the 12 m ring (it needs ~19 m/s² of lateral grip; it has ~8), so it understeers
  off the route and the route tally pays as well as the rule tally. That is correct, and it is now tested.
- Route and rules are proven separate by a driver who speeds and ignores the give-way but slows enough to take
  the ring: rule points lost, route points untouched.

**Voice and network, 2026-12-09.** The voice is pre-generated clips (Kirill's choice), so the instructor speaks
from a closed set of 241 lines per language - distances rounded to 10 m and capped at 200, exits 1-6, spoken
limits 20-120 km/h - listed in `packages/sim-contracts/voice/phrases.json`, which CI keeps in step with the code.
Tracks can carry a road network (roads, junctions, legal moves), and `RoutePlanner` plans a seeded lesson on it,
working out each step's wrong-way zones from the other moves at that junction. A three-exit roundabout is the
first map with a real choice. In a lesson the instructor, not the track's end zone, decides when the drive ends.

**The first block, 2026-12-09.** `track.town.block.001`: a main street through an unsigned junction (högerregeln,
with a car arriving from the right on the side street), the roundabout, and a second junction, every branch
ending at its own finish. Spoken distances are now measured to the junction (`at_zone`), not to the zone past it
that proves the turn - in a roundabout those were up to 25 m apart. The test suite drives 40 planned lessons
through the block with a driver that knows only the rules the track lists; all 40 pass and they end at all seven
finishes. The högerregel rule is placed where the paths actually cross, so a right turn away from the other car
does not trip it - tested both ways. Voice clips are generated by `scripts/generate-voice.js` with Azure AI
Speech (free tier covers the whole script), as MP3 because Azure's Ogg output is Opus, which Unity cannot decode.

**Signs, 2026-12-09.** Signs are track data with a cited fact, like rules: B1 väjningsplikt (yellow field, red
border, point down) and stopplikt (red octagon, white rim, STOP drawn as strokes because the project has no text
module), each with its line on the road - shark teeth for give way, a solid bar for stop. A new `must_stop` rule
faults leaving the stop zone without the wheels having stopped. The block gains junction B as a B1 junction with
the other car arriving from the *left* - where högerregeln would not make you wait, so the lesson teaches the
difference - and a fourth junction, C, with stopplikt. 60 planned lessons through it all pass, across nine
finishes; the B1 and stop rules are tested directly in both directions.

**Voice clips, 2026-12-09.** Kirill generated all 484 clips (sv-SE-SofieNeural, en-GB-SoniaNeural) and committed
them; the test gate checks every clip against the phrase manifest. The key that was used was later exposed in a
pasted log and has been regenerated. Lesson learnt: keys never go into a log that leaves the machine.

**Touch controls, 2026-12-09.** Kirill's choices: two pedals bottom right; steering as buttons by default, with an
on-screen wheel and phone tilt selectable; blinker stalks now, scored later. The maths (wheel angle summed across
frames so a thumb can pass 180°, tilt with a dead zone that steering starts from rather than jumps past, blinker
self-cancel on the steering input returning after a turn) is in SimCore's `Controls.cs` and tested headless;
`TouchControls.cs` only reads fingers and draws placeholder IMGUI boxes. The chosen scheme is saved per device.
Blinkers are **not** scored: that needs a sourced fact first, like every other rule. Not run on a phone yet, and
the tilt axes come from Unity's documented device axes, not a measurement.

**Speed-limit signs, 2026-12-09.** C31 is now a sign type, backed by a new catalog fact (VMF 2 kap. 8 §, read
from the primary text). A c31 sign names the max_speed rule it puts in force and must cite the same fact, so the
number drawn on the sign is the number enforced - both loaders refuse anything else. The stretch after junction
B is 40, back to 50 after C. Speeding is faulted half a second into the zone, so the instructor names a new limit
on the approach (within 30 m of a sign the car faces), not after the fault is already coming, and never repeats
an unchanged limit. Instructor lines now fade after four seconds (the verdict stays), because the old text was
distracting while driving. New clips: `limit-<kmh>` - rerun `scripts/generate-voice.js`.

**Stop here, 2026-12-09.** Planned lessons now end with "stanna vid vägkanten": the last step is done only by a
full stop (≤ 0.05 m/s, the same standstill as stopplikt) inside the finish zone. Driving through and out the other
side is a missed step, and the instructor says "Du stannade inte där jag sa." Hand-written lessons may still end
with plain finish; stop_here is only allowed as the last step. 60/60 planned town lessons pass with a driver that
stops; a driver that rolls through misses. New clips: `ins-stop_here-*` and `missed-no_stop`.

**Pause menu and settings, 2026-12-09.** Kirill's choices: a pause button in the corner that stops the car and
opens the menu; language, voice on/off, voice volume, text on/off and steering; restart and abort. Settings live on
the device (`GameSettings`, PlayerPrefs, every value checked on read) - account sync waits until the game sits in
the app. Pausing freezes the simulation, the instructor's on-screen clock and the audio. An aborted lesson is
neither passed nor failed and builds no report; the screen says so. Turning both voice and text off is allowed and
the menu says the learner will then get no directions. The temporary steering button is gone; steering is in the
menu. Placeholder IMGUI look; not yet tried on a phone.

**Timing fixes from Kirill's first drive, 2026-12-09.** The 40 was announced inside junction B, before its sign,
and sounded as if it applied there: a limit is now said as the car passes the sign. A new direction waited behind
whatever was being spoken: lines now carry a priority (direction/verdict over fault/missed/limit over "Bra."), and a
newer line of equal or higher priority cuts the current one off.

**Look, first pass, 2026-12-09.** Kirill wants one style between low-poly, realistic and cartoon (three switchable
styles would weigh the app down). `TownDressing` dresses any track from where its roads are: pavements with kerbs,
cut wherever they would lie on another road (so corners open at junctions without the track naming them), houses
in rows facing the streets in Swedish facade colours with gable roofs, windows and doors, a second row in some
blocks, trees and street lamps along the pavements, trees in the roundabout island. Seeded from the track id, so a
track always gets the same town; one merged mesh per colour, so it stays a few dozen draw calls on a phone.
`CarBody` replaces the two boxes with a real side profile, dark glass, headlights, tail lights that brighten when
braking and four blinker lamps driven by the learner's indicator. Placement was checked in a top-down render of the
same rules; the 3D result has not been seen by me. Menus and touch controls keep the placeholder look for now.

**Game UI and separated instructor lines, 2026-12-10.** Everything drawn over the lesson uses one look, `GameUI`:
the web app's dark palette as Kirill's friend left it in style.css (dark cards, yellow for the chosen option and
pressed controls, green/red for good/bad), rounded panels made in code. Pedals look like pedals - a narrow, tall
accelerator and a wider brake, ribbed - and with the steering buttons they are half see-through. Directions and
remarks have their own places (`LessonText.Channel`): the direction being followed at the bottom, between the
controls; "Bra.", faults and new limits in a smaller card near the top, edged green, red or blue
(`LessonText.Tone`), so a remark never covers a direction. Layout checked in a mock render at 2400x1080; not seen
in Unity by me.

**Details from the Visual lane, and a more detailed car, 2026-12-10.** Kirill asked whether his friend's Gemini
could add detail. `drivesim.details/1` is a decoration-only file per track (benches, bus shelters, shop signs,
hedges, fences and twelve other prop types) that the Visual lane authors and `TownDressing` draws. CI enforces
that nothing reaches the sim: props stay off the road, clear of traffic signs and the start, unknown fields are
rejected, and shop-sign text cannot read like a traffic sign or a speed. Unity reads the file leniently, so a bad
detail can never stop a lesson loading. Brief: `docs/agents/briefs/unity-details.md`. The car gained bumpers,
grille, wheel arches, door seams and handles, mirrors, B-pillars, an aerial, alloy rims and made-up Swedish plates;
other road users get common car colours picked from their id.

**Pedestrian crossings, 2026-12-10.** First of the four content items Kirill picked (crossings, traffic lights,
priority road and one-way, a larger town). Backed by the existing high-confidence fact
`rf.trafikregler.overgangsstalle.obevakat` (TrF 3 kap. 61 §). Tracks gain `crossings` (the zebra, drawn) and
`pedestrians` (people on a timetable: walk A to B, wait, walk back - a pure function of time like the NPC cars, so
runs stay deterministic and a driver can look ahead). Rule `must_yield_pedestrian`: entering the crossing (front
bumper) while anyone is on it or within the kerb edges is a **critical** fault - the real driving test fails it too.
Judged once per entry, so a pedestrian who steps out in front of a car already on the crossing is not the
driver's fault. Pedestrians can be hit (critical collision, measured against the car's body, not its rear axle).
Town block: one crossing between junction A and the roundabout, one on the 40 stretch; no NPC car drives either,
because NPC cars cannot yet stop for people. Details may not stand where people walk to a crossing. New clip:
`fault-must_yield_pedestrian`.

**Lesson flow, 2026-12-10.** Kirill: hitting someone must fail the lesson at once; crossings should be busier;
every run should open with a start menu. Hitting a pedestrian is now its own fault (`hit_pedestrian`) and ends
the lesson on the spot, not passed, with the instructor saying why. Each crossing has two or three people who
cross in groups, leaving gaps a careful driver can use (a schedule with no gaps made the test driver wait 80 s),
plus people strolling on the pavements away from the crossings. Before every run a start menu offers "Starta
körlektionen" or "Gå till huvudmenyn"; the instructor stays quiet until the lesson starts. The main menu is the
game's own for now (new lesson, settings) and says plainly that inside the app it will lead back to the app.
After the verdict: drive again, or main menu.

**Traffic lights, 2026-12-10.** New sourced fact `rf.trafikregler.trafiksignal.rott-gult` (VMF 3 kap. 5–6 §§,
primary text): red and red+yellow mean do not pass the stop line; yellow means the same unless the car was too
close to stop safely when it turned. Tracks gain `signals`: a three-light head with a stop line and a fixed cycle
in the legal order (red, red+yellow, green, yellow), a pure function of time; phases are range-checked (yellow
3-6 s) because a too-short yellow is a trap, not a lesson. Rule `must_stop_at_signal` judges the front bumper
crossing the stop line: red is critical; yellow is major, but only if, when it turned, the car was farther from the
line than 0.7 s of reaction plus braking at 3.5 m/s² - an onset the sim did not see gets the benefit of the doubt.
Town block: a signal-controlled crossing 27 m after the start, where people cross on the cars' red. Placed on a
street without NPC cars, because NPC cars cannot stop for lights yet; a signalled junction waits for that.

**Careful NPC drivers, and more car detail, 2026-12-10.** NPC cars may now be `"drive": "careful"`: they pull away
from standstill, keep a 2 s gap to the car ahead (another NPC or the learner), stop at red and red+yellow, stop on
yellow unless too close (the learner's own yardstick), and wait while anyone is on a crossing. They carry state,
so unlike fixed NPCs they are not a function of time - a test that jumps the clock must drive through the wait
instead. Fixed NPCs are unchanged, so every older track and test behaves as before. Town block: a car ahead of
the learner at the start that stops at the light and turns off at junction A, and one on the 40 stretch that
waits for people at the crossing. Cars now come in three shapes (saloon, hatchback, estate) picked from the id,
with fog lamps, side repeaters that blink with the indicator, roof rails on estates, a lip spoiler on hatchbacks
and five-spoke rims. Still no oncoming traffic: a road is one lane centreline, so two-way roads need a lane model
change first.

**Driving feel, 2026-12-10.** Kirill found the turns flat. Visual only, so the sim's path, scoring and replays are
untouched: the body leans out of corners from the real lateral acceleration (speed x yaw rate) through a spring and
damper, dips under braking and squats pulling away; the wheels roll with speed (the five-spoke rims make that
visible); the chase camera is no longer bolted to the car - it trails the car's heading by about a third of a
second so a turn swings across the picture, eases its position, and widens its view a little with speed. The
vehicle model itself (kinematic bicycle, rate-limited steering, grip-capped yaw) is unchanged.

**Two-way streets and oncoming traffic, 2026-12-10.** Kirill chose a new, larger town built two-way from the
start over rewriting the first block, and wanted the wrong side of the road to cost points only with a source.
Tracks gain `carriageways`: the road surface as drawn (centreline, width 5-12 m, centre line dashed, solid or
none). Lanes stay where cars drive - here 1.75 m either side of the middle - and a track with carriageways draws
them instead of its lanes, so the older tracks look exactly as before. New rule `keep_right` cites the existing
`rf.trafikregler.korfalt.hoger` (TrF 3 kap. 7 §): the middle of the car more than 0.5 m left of the centre line,
in its own direction, for a full second; not judged where two carriageways overlap (the turn itself), or across a
road rather than along it; back on the right side re-arms it. Major, not critical. Left turns across oncoming
traffic are `must_yield` rules citing `rf.trafikregler.svangning.forvissa` (TrF 3 kap. 24 §). New track
`track.town.storgatan.001`: Storgatan east-west with a signalled crossroads (four heads on one cycle, never green
together, all-red between), a T-junction to a 30 school street with its own zebra, a crossroads under the
right-hand rule, a zebra, a careful car ahead and a steady stream of careful oncoming cars, careful cross traffic
at the lights, and fixed cars from the right at the last crossroads timed so no two NPCs meet. Two careful-NPC
bugs surfaced and are fixed for every track: an NPC obeyed a stop line 3.5 m away in the other direction's lane
(a line now has to lie across the NPC's own lane), and an NPC that committed to a yellow braked in the junction
when it turned red (it now drives on). Known weak spots: `min_following_time` would count an oncoming car ahead
as "the car in front", so the new town does not use it yet; NPCs never turn; the right-hand-rule cars are fixed
and could in principle meet a careful car the learner has slowed down.

**NPCs that turn, 2026-12-10.** A turning NPC is a careful NPC on a lane that bends: the lane is drawn through the
corner as a polyline (straight, a 5.5-6.5 m arc, straight). Careful NPCs now slow for bends ahead (2.5 m/s²
sideways, braking gently on the way in), show their indicator from 35 m before a turn of more than 45° until the
last of it (`NpcState.Turn`, drawn on their own lamps), and may carry `yield`: points on their way where they wait
4 m short while anyone heading for it - another lane's traffic, or the learner - would arrive within `gap_s`;
past the waiting place they are committed and go. "The car in front" is now found by geometry, not by lane id, so
a car that will turn and a car that will not still queue behind each other, and a car standing across the path
mid-turn is stopped for. `must_yield` rules count a turning car as `to_lane` traffic until it turns off (its lane
starts as `to_lane` and still goes through the conflict point). Storgatan: the car ahead now turns right at the
lights; of the oncoming cars, every third turns right into the school street and every fourth turns left at
Parkvägen across the learner's lane, giving way to the learner and to eastbound cars. The left-turn yield zones
for the learner now begin at y = -1 m (the rear axle as the car swings out), because judged at the oncoming lane
itself the oncoming car had usually gone by. Weak spots: a learner drifting more than 0.75 m left while going
straight through a junction would enter that zone and be judged as turning; turning NPCs never yield to
pedestrians except at a zebra; left turners meeting each other are not handled.

**A bigger town, 40 km/h, varied routes, 2026-12-11.** Kirill: the limit should be 40 "as it usually is", routes
felt the same every time, and the map should be bigger. The legal default in a built-up area is 50 (TrF 3 kap.
17 §); many Swedish towns sign 40, so Storgatan now signs it (C31, the catalogue's sign fact) and its rules cite
the sign, with 30 on the school street. The town is now a grid generated by `scripts/tracks/storgatan.py`: three
east-west and three north-south two-way streets, eight junctions - lights at J1, B1 give-way on the side streets
everywhere else - and a finish zone on every road long enough, so a planned walk of three to five decisions can end
almost anywhere; in tests 60 seeds give dozens of different lessons. Rules gain optional `heading_deg`: a
`must_yield` or `must_stop_at_signal` rule is judged only while the car points its approach's way, which lets four
approaches share one junction's ground (and removes the earlier weak spot where drifting left while going straight
was judged as a left turn). NPCs now all drive careful routes through the grid and give way at B1 approaches and
left turns; "same traffic as lane X" is decided by direction at the point, not lane id. The test driver builds
its path from the network for any planned lesson. Weak spots: still nothing about reversing in the rules (the
catalogue has no fact for it); give-way judging is by time-to-conflict at zone entry, which can be lenient to a
learner who creeps in slowly; no huvudled signs (B4) - priority is shown only by the side streets' B1 signs.

**Give way both ways, wider streets, 2026-12-11.** Kirill, first drive: waiting at a B1 line, the car with right of
way stood waiting for him. Cause: an NPC's `yield` to "ego" fired for any learner pointing at the point from close
by - including one waiting, pointed across, at their own give-way line. It now fires only when the learner moves
with one of the streams the NPC gives way to at that point (within 60°). A test parks the learner at all twelve B1
lines in turn: before the fix a car stood 113 s; now none stands more than 6 s. And turning, he had to swing into
the other lane: streets are now 9 m (4.5 m lanes), and keep_right is not judged within 8 m of another street, where
a turn settles into its lane.

**A town with more going on, 2026-12-11.** Kirill asked for more roundabouts, more streets, more buildings, speed
bumps, more traffic and more life. Storgatan now has 18 junctions: two roundabouts on Storgatan (R1, R2, ring
carriageways with `ring: {center, radius}`, give way to the ring citing TrF 3 kap. 22 §), Västergatan and
Östergatan at the edges, and two 30 km/h residential streets (Lindvägen, Björkvägen) with speed bumps. Bumps are
map features, not rules: the catalogue has no fact about them, so nothing is scored - they slow careful NPCs to
20 km/h and kick the car's body in the view, harder the faster you take them. A bus (`length_m: 10`) runs along
Storgatan and stands at its two stops (`stops: [{at, wait_s}]`); long vehicles are measured to their rear for
following gaps and to their body line for contact. 21 NPC routes (73 cars), more zebras and pavement walkers,
and a starter details file (bus shelters, a square with a fountain, shops, a school). Houses rise towards the
middle of town. Two NPC deadlocks found by probing and fixed for every track: a car giving way counted the cars
queued behind it as traffic it had to wait for; and arrival times now assume a slow car accelerates to its own
speed instead of a fixed fraction of it. Weak spots: the bus has no rule of its own (3 kap. 45 § - giving a bus
way when it signals out - is in the catalogue but not judged yet); NPCs do not overtake a standing bus; buildings
are still procedural boxes.

**The instructor's own brake, 2026-12-23.** Kirill: like a Swedish driving-school car, the instructor has a second
brake pedal. Hitting a pedestrian used to be judged after it happened; now it is prevented. Before every step the
simulation checks that the car can still either stop clear of everyone or drive on past them, and the instructor
takes over if the learner's next input would end that. Usually it brakes a little earlier: when 70 % braking, 0.3 s
later, would no longer stop short of where they walk, and driving on would hit them or pass within a second of them,
in front or behind. It holds the
car until the crossing is empty. Saving someone is a critical fault, `instructor_brake`: the lesson goes on but cannot be passed. For speed it brakes to the
limit after a second at more than 10 km/h (or 20 %) over it - where the limit is
30 or lower, half a second at more than 5 km/h - unless the learner is already braking; below that the
ordinary speeding fault stands alone. The thresholds are design choices. Off by default in SimCore, on in the game.
Weak spots: no brake for red lights or solid objects (other cars: see below); people keep their timetable, so one can still walk
into a car that is standing on a crossing (not counted as a hit).

**The instructor braked for nothing, 2026-12-24.** Kirill: at 40 with nobody on the crossing the teacher stopped the car for
people on the pavement. The look ahead took a short full-lock tap on a key as held for seconds. Now only someone walking over
the road counts early, the wheel is averaged over about 0.4 s, and at the last moment the instructor may also straighten the
wheel. After a sign with a lower limit the speed at which the instructor brakes comes down by 5.4 km/h per second instead of
at once, and the game shows why the instructor brakes: a pedestrian, or the limit.

**The instructor brakes for other vehicles, 2026-12-24.** Kirill: come up on a car very fast and the teacher hits the brakes so
that you do not run into it, but if the speed is too high you crash anyway. So this one is no guarantee, unlike the brake for
people. The instructor brakes fully when a crash is less than 1.6 s away and firm braking a moment later would not stop short.
In the simulation that saves the car up to about 80 km/h towards a standing vehicle on a dry road, less on a slippery one;
above that it only makes the crash softer. Others are forecast along their own way at their own speed, or slowing if they are.
An oncoming car counts only if holding the wheel straight would not miss it, and at walking pace nothing counts that more lock
would clear. **Points:** a major fault, `instructor_brake_car`, once per situation, and only when the brake is forecast to be
enough: otherwise the crash is the fault. No fault for driving too close on top of it. Code: SimCore `InstructorCarBrake.cs`;
the numbers are design choices. Weak spots: no brake while reversing, for red lights or for solid objects.

**The instructor takes the wheel, 2026-12-23.** Kirill: drive out of your lane or off the road and the teacher says so, or takes the
wheel and brings you back; and you lose points when the teacher has to step in. The car's body 0.2 m over a line is told
("Håll dig i ditt körfält."), free of charge. Not corrected in about 1.5 s - at once for a wrenched wheel or something in the way - the
instructor steers back to the learner's own lane, slows down if needed, and hands the wheel back over 0.6 s. Junctions,
the left indicator with nothing coming, passing a standing vehicle, pulling over with the right indicator, walking pace and reverse are left alone.
Heading straight for a roundabout's island is caught before the island, at the last moment braking and steering can still avoid it. Before steering, the way back is tried in the same vehicle model against cars, people and solid things; when none is clear the instructor
brakes instead. **Points:** taking the wheel is a major fault, `instructor_steer`, and braking for speed is one too, `instructor_brake_speed`; saving a
person stays critical. One mistake costs once: no `keep_right` or `max_speed` fault on top of the instructor's, or the other way round.
On in the game, switched off in the settings ("Rätthjälp"). Code: SimCore `InstructorSteering.cs`; the numbers are design choices.

**Nobody leaves the map, 2026-12-24.** Kirill: it should be impossible to go outside the map, and doing so should stop the lesson;
"it's not supposed to be a free to play GTA simulator". The roads are the practice area. The help with the wheel comes first, as
above. When the middle of the car is still more than 6 m outside every road, or has been driven more than 25 m beside them, the
instructor brakes to a stop and the lesson ends, not passed, with no points of its own. Where a road ends at the edge of the map the car is
stopped about 3 m before the end, with the same result; backing up against such an end is only held. Whatever happens, the drive is
over at 14 m from the road. No setting switches this off. It looks at the road surface, never at the route: a wrong turn is not leaving.
Code: SimCore `PracticeArea.cs`; the distances are design choices. Tracks without `carriageways` (not in the course) are not covered.

**Blinkers count, 2026-12-25.** Kirill: you have to use the blinkers when turning, in and out of roundabouts and at every junction.
A left or right turn at a junction needs the indicator on that side before it begins (`rf.trafikregler.signalering.blinkers`, TrF 3 kap.
65 §), and leaving a roundabout needs it to the right (`rf.trafikregler.cirkulationsplats.tecken-ut`). Driving *into* a roundabout is
not judged, whatever is shown: Transportstyrelsen says no signal is required there. **Points:** a minor fault each time,
`signal_turn` or `signal_exit`, judged by the way the car really takes and not by the route; none when the instructor had the wheel.
The two-lap lessons (slippery road, alcohol) leave it out. The blinker now switches itself off only after the car has turned about
20 degrees that way: one tap on a steering button used to cancel it before the turn. Code: SimCore `Signalling.cs`; the
distances are design choices. Weak spots: a signal in the last 15 m is enough, so "in good time" is not judged; nor is a signal left on,
pulling out round a standing vehicle, or a U-turn.

Not built yet: a first-person camera (Kirill, 2026-12-09: wanted as a choice later, not now), and a device build.
