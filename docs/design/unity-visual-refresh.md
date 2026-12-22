# DriveSim 3D visual refresh

## Direction

The game uses the same midnight navy, slate cards, bright blue actions and cool white text
as the website, while the actual traffic world stays a clearly readable **daytime Swedish
low-poly town**. The bright blue learner car is reserved for the player; traffic colours are
subdued. Yellow remains a warning/indicator colour, and red and green retain their meanings.

- Cars: bevelled body profiles, changed paint/glass/trim, more precise lamps; existing lamp
  objects, indicator logic, rear-axle origins, lengths and widths kept.
- Bus and people: pane divisions, doors and wheel hubs, faceted clothes/head meshes and
  jacket detailing. Existing bus front reference and walking joint hierarchy remain unchanged.
- Cockpit: navy/slate trim, vents, a shared 24-segment steering-wheel ring and cyan needle.
  No camera, steering ratio or speed scale change. (Rebuilt in much more detail 2026-12-22, see apps/unity/README.md.)
- Town: Nordic facades, selected flat roofs, framed windows, varied rotated two-tier tree
  crowns, readable street furniture, open bus shelters, fountain and Swedish flags.
- Surfaces: shared 256 px mipmapped asphalt, pavement and island textures, planar road UVs
  and a matte grass texture. The ground *render mesh only* is lowered 4.5 cm to avoid
  coplanar asphalt flicker; the original ground collider and track geometry are unchanged.
- Signals: bevelled black housings, three circular lenses and small visors. Existing signal
  states and lamp centres are unchanged. Swedish speed-limit sign C31 now has its actual
  yellow field rather than white, both on the roadside and in the HUD; see
  [Transportstyrelsen's C31 illustration](https://www.transportstyrelsen.se/sv/vagtrafik/trafikregler-och-vagmarken/vagmarken/forbudsmarken/hastighetsbegransning/).
- HUD: matching panel, button, pedal, minimap and dial design. Scoring, lesson unlocking,
  coach feedback and saved settings are untouched.

No imported art packages, external images, post-processing, pipeline switch, weather or
night mode. The shared meshes avoid Unity's full-resolution spheres and the steering rim
replaces twenty separate cube renderers. Town batching remains per colour per 250 m tile;
no extra layout RNG calls, obstacle changes, or extra geometry at marked crossing areas
were introduced. Individual decorative parts, frames and meshes do add some triangles;
device profiling is required before calling this an Android/iOS performance improvement.

## Validate in Unity 6.7

1. Save your open scene. Open `apps/unity` in the version listed in ProjectVersion.txt.
2. Run **DriveSim → Validate visual assets** (procedural mesh dimensions, triangle budget,
   triangle/normals, shared textures and caching). It is an editor-side check, not a Play
   test.
3. Run **DriveSim → Build sandbox scene** (Hela stan), then Play; repeat with
   **Build sandbox scene (Storgatan)** and **(first block)**. Rebuilding is important so
   the existing generated prefab/materials pick up the new default blue car and wheel paint.
4. Drive a junction, a roundabout, zebra crossing and country road. Test all three exterior
   camera views and cockpit, left/right indicators, brake/reverse lights, traffic signals,
   speed sign and limit warnings, touch controls, lesson menus, pause, map and summary.
5. Check Console and Stats; compare before/after frame time and memory on the same route
   and intended mobile devices. No Unity Editor or device was available for this change in
   the authoring environment, so visual screenshots, editor compilation and FPS aren't
   verified here. CI's pure C# tests cover SimCore, not UnityEngine presentation.

The repo's existing simulation, track/lesson data, Unity pipeline, project settings and web
app are intentionally unchanged.
