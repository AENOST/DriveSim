# ADR-0016: A passed chapter test unlocks a guided driving scenario

- **Status:** Accepted 2026-12-18. Kirill took the recommendation on all three decisions in §6 (recorded there).
- **Date:** 2026-12-18
- **Deciders:** Kirill
- **Issue:** #108
- **Builds on:** ADR-0010 (learner-state sync), ADR-0014 (lesson mode), ADR-0015 (the look). The roadmap rules
  in `packages/core/src/roadmap.js` are reused, not changed.

## 1. Context

Kirill's core idea for DriveSim is that theory and driving belong together: what you just learned in theory,
you then drive. The roadmap already ends each of the five areas with a chapter test (`rm.<area>.exam`). The 3D
game already has a course of five lessons (`StreamingAssets/course/course.json`). Today the two do not know
about each other:

- The web app keeps theory progress in the learner document (`learner.levels`, synced per ADR-0010).
- Unity keeps its course progress on the device (`GameSettings.Course`, a `CourseProgress`) and has no sign-in.
- The Home screen shows the simulator as "under development" and has no way to start it.

The five course lessons do **not** match the five theory areas. An honest inventory of what the simulation can
judge today:

| Area | Facts in the catalog | Judged by SimCore today |
|---|---|---|
| `trafikregler` | 146 | **Yes.** All six rule kinds (`must_yield`, `must_yield_pedestrian`, `must_stop`, `must_stop_at_signal`, `max_speed`, `keep_right`) cite facts from this area, and every course lesson uses them |
| `trafiksakerhet` | 68 | **No.** The facts are about adapting speed (crossings, children, stopped buses), following distance and stopping distance. No rule kind measures any of that |
| `miljo` | 35 | **No.** The facts are about eco-driving (smooth acceleration, engine braking, no idling). SimCore has no such measure |
| `fordon` | 65 | **No, and mostly not drivable.** Tyres, inspection and loading are things you check, not things you do while driving |
| `personliga` | 32 | **No.** Fatigue, phone use, alcohol and drugs |

So one area can have a real scenario now. Pairing the other four with existing lessons by order would teach
roundabouts under the heading "Miljö". That would be invented content, which `CLAUDE.md` §4 rules out.

## 2. Decision: the unlock rule

> **The scenario for area A is available when the learner's record holds a passed chapter test for A:**
> `learner.levels['rm.' + A + '.exam'].passed === true`.

- **Reuses the existing pass rule.** `passed` is written by the roadmap with `PASS_PERCENT = 80`. No new
  threshold, no XP and no unlock flag is stored anywhere. The status is derived every time, as the roadmap does.
- **Never locks again.** `passed` merges with OR (ADR-0010, `levels`), so replaying a chapter test and failing
  it cannot take a scenario away, on any device.
- **Does not block theory.** A scenario is optional practice. The next theory chapter opens exactly as today,
  whether or not the scenario was driven.
- **Checked where the scenario starts, not only where the button is drawn.** Unity reads the same record and
  refuses to start a locked scenario, so an old or edited Home screen cannot open one.
- **Same integrity as everything else.** The learner document is written by the client, so a determined learner
  can forge a pass and unlock a scenario. That only affects their own practice and is consistent with the
  "self-reported practice" wording (ADR-0011, WORKPLAN S4). S4 would make this server-derived later.

A scenario has three states: `locked`, `available`, `completed`. "Completed" means a graded drive of that
scenario was recorded as passed (§4). It is never inferred from theory.

## 3. Decision: one scenario per area, and only where it can be judged

A new contract file, `packages/sim-contracts/scenarios/scenarios.json`, maps each area to one scenario:

```json
{ "schema": "drivesim.scenarios/1",
  "scenarios": [
    { "id": "sc.trafikregler.korsningar", "area": "trafikregler", "status": "ready",
      "track": "track.town.block.001.json", "min_decisions": 3, "max_decisions": 5,
      "title": { "sv": "Korsningar och skyltar", "en": "Junctions and signs" },
      "goal":  { "sv": "...", "en": "..." },
      "facts": ["rf.trafikregler.foretrade.hogerregel", "..."] },
    { "id": "sc.miljo.sparsam-korning", "area": "miljo", "status": "planned", "facts": ["..."] }
  ] }
```

- `status: "ready"` only when every cited fact is enforced by a rule kind SimCore has. `"planned"` is shown as
  "kommer snart" and can never be started. A CI test checks both: a ready scenario's track exists and its rules
  cite the scenario's facts, and every fact is in the catalog.
- Scenarios are **separate from the course**. The course (`c1`–`c5`) stays exactly as it is and stays playable
  without any theory. A scenario may reuse a course track.

Proposed per area:

| Area | Scenario | State at launch | What it needs first |
|---|---|---|---|
| `trafikregler` | **Korsningar och skyltar** on `track.town.block.001`: högerregeln, B1, stopplikt, a roundabout, a signal, an unmarked crossing, C31. 8 cited facts, all enforced today | **ready** | Nothing new in SimCore |
| `trafiksakerhet` | **Anpassa farten**: a street with a school, a stopped bus and a crossing, plus a car ahead to follow | planned | A new track (a school and a crossing with children, a car ahead), **and one new rule kind, `adapt_speed`** (§3a). `min_following_time` already exists |
| `miljo` | **Sparsam körning**: a short drive scored on smooth acceleration, engine braking before a stop and no idling | planned | A third tally beside route and rules, citing `sparsam-korning.*` |
| `fordon` | No drive. See decision K2 | – | – |
| `personliga` | No drive. See decision K2 | – | – |

### 3a. Correction (2026-12-18): adapted speed needs its own rule kind

An earlier edit of this record said `trafiksakerhet` could reuse `max_speed` with a teaching limit. That was
wrong. A `max_speed` rule **is** a legal limit everywhere else in the game: `Track.SpeedLimitAt` shows the
lowest one as a speed-limit sign on the speedometer, and the instructor says "För fort. Här gäller 30 km/h."
A teaching limit drawn that way would teach a 16-year-old that the law says 30 there. K3 forbids exactly that.

So `trafiksakerhet` needs a new rule kind, **`adapt_speed`**:

- **Shape:** `{ id, type: "adapt_speed", zone, kmh, fact, severity, note }`, where `note` is required and says
  that `kmh` is a teaching choice. Both loaders refuse it without a note.
- **Judged** like `max_speed` (over `kmh` for half a second), but it is **never returned by `SpeedLimitAt`**.
  The speedometer goes on showing only the real sign.
- **Worded** as adapting, not as a limit: "Sänk farten – det finns barn här." / "Slow down – there are children
  here." The fact it cites (`anpassa-hastighet.*`) is shown as the reason, as for every other fault.
- **Voice:** those lines are new phrases. Their clips are generated on Kirill's machine with
  `scripts/generate-voice.js` (Azure key), and the voice gate fails until they exist. So the rule kind lands
  first, text only, behind the existing "no clip, no sound" behaviour. This needs checking in the editor.
- **Tests:** JS and C# loaders refuse a missing note; `SpeedLimitAt` ignores the rule; a driver at the street's
  legal limit through the zone gets the fault; a driver who slows does not.

**Thresholds are design choices, and are labelled as such.** "Adapt your speed" and "drive smoothly" have no
number in the law. Whatever limit the scenario uses (for example 30 km/h past the stopped bus, or a maximum
acceleration) is a teaching choice, written in the scenario file with a note saying so, and the UI never
presents it as a legal limit. This is the same rule ADR-0014 applies to the lesson pass threshold.

## 4. Decision: where scenario progress lives

- **On the device:** a `CourseProgress` keyed by scenario id. It is the type Unity already uses for the course:
  `{best, passed, attempts}`, merged by max, OR and max, commutative and idempotent.
- **Synced:** a new table `sim_progress`, one JSON document per user with a `rev`, written only through
  `put_sim_progress(doc, expected_rev)`. It follows the ADR-0010 pattern: `SECURITY DEFINER`, pinned
  `search_path`, validated (known keys, scenario id pattern, 0 ≤ best ≤ 100, attempts ≤ 10 000, size cap),
  `revoke all … from public, anon`, RLS on with select-own only, and SQL tests in the C locale.
- **Why not a new key in the learner document:** Unity would have to read, merge and re-write the whole
  theory model (θ, SRS, seen items) to save one drive. A bug there could damage theory progress, so theory
  and driving stay in separate documents, and each client writes only its own.
- The Home screen reads both documents to draw a scenario as locked, available or completed.

## 5. Decision: shared logic, tested on both sides

- `packages/core/src/scenarios.js`: `status(scenario, levels, simProgress)` → `locked | available | completed`,
  pure, with unit tests.
- `Scenarios.cs` in SimCore: the same function in C#, no `UnityEngine`, run in the existing dotnet test runner.
- Both run against the same fixture file in `packages/sim-contracts/fixtures/`, including: a new learner, a
  failed then passed chapter test, all five passed, a replay that fails after a pass, a forged unknown scenario
  id, and a planned scenario with a "passed" record (it must still not start).

## 6. Three decisions (answered by Kirill, 2026-12-18)

**Answers:** K1 = **C now, A next**. K2 = **nothing for now**: `fordon` and `personliga` show that the area
has no driving exercise. K3 = **yes**: teaching thresholds are allowed, written in the scenario file with a
note, and never shown as a legal limit. The options as they were put to him:

**K1. How does the 3D game learn what the learner has passed in theory?**
Unity has no sign-in today, so this is the biggest open question. It ties into Q10 and the 15 Dec plan of one
store app.

| Option | How | For | Against |
|---|---|---|---|
| **A. One app: the web app inside Unity** (recommended) | The store app is Unity, and the theory part is the existing web app in a web view. The two talk through a message bridge in the same process. The web view is already signed in, so Unity gets the learner document without a second login | Matches "one app, one menu". No new sign-in flow, no tokens in URLs | Needs a WebView plugin for Unity. That is a third-party dependency, which needs a licence check and is Unity editor work (ChatGPT's lane). The website keeps working as today |
| B. Two apps, Unity signs in itself | Unity uses the same passwordless sign-in through a deep link back into the app | Apps stay independent | A second sign-in flow in C#, deep-link handling on iOS and Android, and the e-mail code needs custom SMTP (ADR-0010). Most new security surface |
| C. Not now | Build §2–§5. Home shows real locked or available states but says "finns i appen" instead of a start button. Unity shows the scenario list using a progress record it gets later | Everything can be built and tested now | No real launch until A or B exists |

Recommendation: **C now, A next.** Everything in §2–§5 is needed in every option, and none of it depends on
the choice. A is decided when the store-app shell is.

**K2. Fordon and personliga: what instead of a drive?**
1. **Nothing (recommended for now).** The chapter shows "Ingen körövning för det här området" and no button.
   Honest, and no invented content.
2. A short interactive check that is not a drive, for example walking round the car to check tyres and lights
   for `fordon`. That is a new mini-game, not a scenario.
3. For `personliga`, a phone that lights up during a drive, where touching it costs points
   (`mobil.ej-halla`). Possible, but it must not turn into a game about impairment. Alcohol and drugs stay out.

**K3. May trafiksakerhet and miljö use teaching thresholds?**
Yes or no to §3's rule that a scenario can judge "adapted speed" or "smooth driving" against a limit the team
chooses, clearly labelled as a teaching choice. If no, those two scenarios stay planned until a sourced number
exists.

## 6a. Amendment (2026-12-24): drives inside a chapter

Kirill wants to try a subject in the game after the levels that teach it, "for example driving in fog or under the influence",
and not only after a whole chapter. This changes the following. Everything else stands.

- **§2 and §3, one per area, opened by the chapter test:** an area can have several scenarios. A scenario names the roadmap level it comes
  after (`"after": "rm.trafikregler.l07"`); without it, the chapter test opens it as before. The state is still derived.
- **A drive never comes before its theory.** `tests/scenarios.js` checks that every bank question on a fact the scenario
  cites has been asked by that level. Level contents move when the bank grows, and the test then says so.
- **K2, alcohol stays out:** reversed at Kirill's request. The drive is planned with no points and nothing to win: the same stretch sober and then with
  delayed controls and blurred sight. The delay and the blur will be teaching choices, labelled as such, because
  no source gives a number for them. `fordon` still has no drive.
- **K1, how a drive starts:** Kirill chose to wait until the web app and the game are one app. The map shows the drives and
  says that they can't be started yet.

- **§3, what a drive can judge:** a scenario can carry conditions of its own besides its track's rules. `sight` (SimCore `Sight.cs`)
  faults a speed at which the car could not stop within `visibility_m`. It replaces §3a's `adapt_speed` where the reason to
  slow down is what the driver sees: there is no invented km/h, only the distance, which is a teaching choice with a note. The stopping
  distances are Trafikverket's published figures. It is never shown as a limit. The other cars keep to the same speed.
- A scenario also states its `weather` and `time`, where on the track it starts (`start`), and that the way must include
  a stretch of fast road (`fast_road`).

- **The alcohol drive** (`impaired`, SimCore `ImpairedDrive.cs`): the same stretch twice, the second time with everything the learner does
  reaching the car late. The instructor calls for a stop without warning, and the end screen compares the learner's own stopping distances
  and quotes the law. It has no points, no pass and no record, so it can never read as `completed`. The end screen says that the delay and
  the blur are our choice and stand for no particular alcohol level.

- **The drive in the dark** (`dark_crossings`, SimCore `Sight.cs`): judged once per zebra crossing, as the car comes within 20 m of it, the distance at
  which the catalog says someone without a reflector is first seen. The car must be able to stop in what is left. Using
  it at every crossing, lit or not, is the teaching choice.

New scenarios: **fog, darkness and alcohol are `ready`** (judged and tested in SimCore; nothing in Unity loads scenarios yet). Slippery road is `planned`. Slippery road needs grip that changes with the road: rain is only a look today.

## 7. Order of work, once K1–K3 are answered

1. `scenarios.json` and its CI test; `scenarios.js` and `Scenarios.cs` against shared fixtures.
2. `sim_progress` migration, function and SQL tests.
3. Home: real scenario state per chapter from both documents, hooks as `data-` attributes, styling open for the
   Visual lane.
4. Unity: a scenario picker beside the course, which refuses a locked scenario and records a graded drive.
   It needs Kirill to open the editor, because nothing in CI compiles Unity files.
5. The `trafikregler` scenario goes live.
6. Then, one by one: the `adapt_speed` rule kind and the `trafiksakerhet` track (§3a), then the eco tally and `miljo`.
   Every new fact must be enforced before its scenario is marked ready.

## 8. Consequences

- The first visible step is honest: one real scenario, four marked as coming or not applicable.
- Theory progress and driving progress can never corrupt each other.
- A forged learner document can unlock a scenario. Accepted as practice data, until S4.
- `trafiksakerhet` and `miljo` need real SimCore work (new rule kinds and a new tally), not just new tracks.
- Option A depends on a third-party Unity plugin. ADR-0015's licence discipline applies to it too.
