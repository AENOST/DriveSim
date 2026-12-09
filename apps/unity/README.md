# DriveSim 3D (Unity) – foundation

Status: **skeleton**. `SimCore` is written and unit-tested; the Unity side has never been opened in the
editor, so treat `Assets/` as a starting point rather than working code.

## What is where

| Path | What it is | Tested |
|---|---|---|
| `Packages/com.drivesim.simcore/Runtime` | The whole simulation: JSON, seeded RNG, geometry, track loader, vehicle model, rule predicates, scoring, replay. **No `UnityEngine` reference** | ✅ 53 assertions in CI |
| `SimCore.Tests` | Plain `dotnet` console runner compiling the same sources (no NuGet packages, so it builds offline) | ✅ |
| `Assets/DriveSim/Runtime/TrackRunner.cs` | Presentation only: feeds input to SimCore at a fixed step and draws the result | ❌ never run |
| `Assets/StreamingAssets/tracks` | Copies of `packages/sim-contracts/tracks` | – |

Keeping the rules out of `UnityEngine` is the point: it can be tested in CI without a Unity licence, and the
same code can later run server-side to re-score an uploaded replay.

## Run the tests (no Unity needed)

```sh
dotnet build apps/unity/SimCore.Tests -p:UseAppHost=false
dotnet apps/unity/SimCore.Tests/bin/Debug/net8.0/SimCore.Tests.dll
```

## Open it in Unity

1. Install **Unity 6.6** (or whatever `ProjectSettings/ProjectVersion.txt` says) via Unity Hub, with the
   iOS and Android build modules. The skeleton originally pinned 2022.3 LTS, which reached end of life in
   May 2025; Unity 6 Update releases carry the same support level and QA as an LTS and are what Unity
   recommends for a new production.
2. Add this folder (`apps/unity`) as a project.
3. Expect the first open to take a while and to produce warnings: there is no scene yet. The package
   versions in `Packages/manifest.json` are the 2022.3-era ones — let Unity's upgrade prompt resolve them
   and commit the manifest it rewrites.
4. When Unity asks which input backend to use, answer **Both**. `TrackRunner.cs` still reads the legacy
   `Input` class, so "Input System Package (New)" on its own throws at Play.
5. Make a scene: an empty GameObject with `TrackRunner`, a cube for `EgoView`, a cube prefab for `NpcPrefab`, a camera above.
6. Press Play and steer with the arrow keys.

## Known gaps

- No scene, no art, no URP settings, no input-system bindings (the runner still uses the legacy `Input` class).
- `StreamingAssets` is read with `File.ReadAllText`, which **does not work on Android** – it needs `UnityWebRequest`.
- The track copies under `Assets/StreamingAssets/tracks` are duplicates; a build step should copy them instead.
- Determinism holds within one runtime. `Math.Sin/Cos/Tan/Atan2` are not guaranteed bit-identical across
  platforms, so a replay recorded on a phone may not re-score identically on a server. Fixed-point or a bundled
  trig table is the fix if server-side re-scoring is ever needed for anti-cheat.
- Scoring constants are a first guess, not calibrated against real learner data.

## Lessons (ADR-0014)
A lesson is its own file in `packages/sim-contracts/lessons` (copied into `Assets/StreamingAssets/lessons`;
`npm test` fails if the copies drift). It names a track and lists the instructor's steps. `TrackRunner` plays
the one in its `LessonFile` field — clear the field for a free drive. Everything that decides the outcome is
in `Lesson.cs` in SimCore and covered by `SimCore.Tests`; Unity only prints the lines, and raises
`InstructorSaid` for a voice player to hook into.
