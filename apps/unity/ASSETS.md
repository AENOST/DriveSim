# Third-party assets: 3D models and sounds

Every model, texture, material or sound under `Assets/ThirdParty/` must be covered by a row below.
The rules are in `docs/design/adr/0015-third-party-3d-models.md`. In short: **CC0-1.0 only**.

`scripts/check-unity-assets.js` reads this table in CI. Keep the format exactly:

- **Path** is relative to `Assets/ThirdParty/`. A path ending in `/` covers everything under that folder.
- **Licence** must be `CC0-1.0`.
- **Source** must be the `https://` page the files were downloaded from.

| Path | Pack | Author | Licence | Source |
|---|---|---|---|---|
| `Quaternius/Resources/DriveSim/CC0/Nature/` | Ultimate Nature Pack (Jun 2019): birches, leaf trees, bushes, flowers, grass | Quaternius | CC0-1.0 | https://opengameart.org/content/low-poly-nature-pack-1 |
| `Quaternius/License-UltimateNaturePack.txt` | Ultimate Nature Pack (Jun 2019): its licence file | Quaternius | CC0-1.0 | https://opengameart.org/content/low-poly-nature-pack-1 |
| `PolyHaven/Resources/DriveSim/CC0/Houses/tile.jpg` | Roof 09: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/roof_09 |
| `PolyHaven/Resources/DriveSim/CC0/Houses/tile_n.jpg` | Roof 09: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/roof_09 |
| `PolyHaven/Resources/DriveSim/CC0/Houses/tile_r.jpg` | Roof 09: roughness map, evened out to half grey | Poly Haven | CC0-1.0 | https://polyhaven.com/a/roof_09 |
| `PolyHaven/Resources/DriveSim/CC0/Houses/brick.jpg` | Red Brick: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/red_brick |
| `PolyHaven/Resources/DriveSim/CC0/Houses/brick_n.jpg` | Red Brick: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/red_brick |
| `PolyHaven/Resources/DriveSim/CC0/Houses/brick_r.jpg` | Red Brick: roughness map, evened out to half grey | Poly Haven | CC0-1.0 | https://polyhaven.com/a/red_brick |
| `PolyHaven/Resources/DriveSim/CC0/Houses/stone.jpg` | Granite Wall: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/granite_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/stone_n.jpg` | Granite Wall: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/granite_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/stone_r.jpg` | Granite Wall: roughness map, evened out to half grey | Poly Haven | CC0-1.0 | https://polyhaven.com/a/granite_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/plaster.jpg` | Painted Plaster Wall: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/painted_plaster_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/plaster_n.jpg` | Painted Plaster Wall: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/painted_plaster_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/plaster_r.jpg` | Painted Plaster Wall: roughness map, evened out to half grey | Poly Haven | CC0-1.0 | https://polyhaven.com/a/painted_plaster_wall |
| `PolyHaven/Resources/DriveSim/CC0/Ground/asphalt.jpg` | Asphalt 04: colour, evened out and made neutral so the game can tint it (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/asphalt_04 |
| `PolyHaven/Resources/DriveSim/CC0/Ground/asphalt_relief.png` | Asphalt 04: normal, occlusion and roughness maps in one picture (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/asphalt_04 |
| `PolyHaven/Resources/DriveSim/CC0/Ground/paving.jpg` | Concrete Pavement 02: colour, evened out and made neutral so the game can tint it (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/concrete_pavement_02 |
| `PolyHaven/Resources/DriveSim/CC0/Ground/paving_relief.png` | Concrete Pavement 02: normal, occlusion and roughness maps in one picture (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/concrete_pavement_02 |
| `PolyHaven/Resources/DriveSim/CC0/Ground/setts.jpg` | Square Cobblestone: colour, evened out and made neutral so the game can tint it (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/square_cobblestone |
| `PolyHaven/Resources/DriveSim/CC0/Ground/setts_relief.png` | Square Cobblestone: normal, occlusion and roughness maps in one picture (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/square_cobblestone |
| `PolyHaven/Resources/DriveSim/CC0/Ground/grass.jpg` | Grass Ground: colour, evened out and made the game's green (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/grass_ground |
| `PolyHaven/Resources/DriveSim/CC0/Ground/grass_relief.png` | Grass Ground: normal, occlusion and roughness maps in one picture (downloaded 2027-01-02) | Poly Haven | CC0-1.0 | https://polyhaven.com/a/grass_ground |
| `Mint/Resources/DriveSim/CC0/Vehicles/van-a/` | White Delivery Van (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/white-delivery-van |
| `Mint/Resources/DriveSim/CC0/Vehicles/lorry-a/` | Refrigerated Truck (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/refrigerated-truck |
| `Mint/Resources/DriveSim/CC0/Vehicles/bus-a/` | City Transit Bus (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/city-transit-bus |
| `Mint/Resources/DriveSim/CC0/People/child-a/` | Realistic boy (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-boy |
| `Mint/Resources/DriveSim/CC0/People/instructor/` | Realistic middle aged woman (body, hands removed) with the head of Young woman, https://mint.gg/free-3d-models/young-woman-head (both downloaded 2026-12-24); joined, moved to one skeleton and one texture | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-middle-aged-woman |
| `Mint/Resources/DriveSim/CC0/People/learner/` | Man in raincoat (body, hands removed) with the head of Young man, https://mint.gg/free-3d-models/young-man-head (both downloaded 2026-12-24); joined, moved to one skeleton and one texture, skin made less pale | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/man-in-raincoat |
| `Mint/Resources/DriveSim/CC0/People/man-a/` | Man in casual clothes (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/man-in-casual-clothes |
| `Mint/Resources/DriveSim/CC0/People/man-b/` | Realistic bearded man (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-bearded-man |
| `Mint/Resources/DriveSim/CC0/People/man-c/` | Realistic old man (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-old-man |
| `Mint/Resources/DriveSim/CC0/People/man-d/` | Realistic young arab man (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-young-arab-man |
| `Mint/Resources/DriveSim/CC0/People/man-e/` | Middle aged man (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/middle-aged-man |
| `Mint/Resources/DriveSim/CC0/People/man-f/` | Man in denim jacket (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/man-in-denim-jacket |
| `Mint/Resources/DriveSim/CC0/People/man-g/` | Man in winter jacket (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/man-in-winter-jacket |
| `Mint/Resources/DriveSim/CC0/People/man-h/` | Man in raincoat (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/man-in-raincoat |
| `Mint/Resources/DriveSim/CC0/People/man-i/` | Realistic man (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-man |
| `Mint/Resources/DriveSim/CC0/People/woman-a/` | Realistic middle aged woman (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-middle-aged-woman |
| `Mint/Resources/DriveSim/CC0/People/woman-b/` | Realistic young black woman (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-young-black-woman |
| `Mint/Resources/DriveSim/CC0/People/woman-c/` | Woman in casual clothes (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/woman-in-casual-clothes |
| `Mint/Resources/DriveSim/CC0/People/woman-e/` | Woman wearing glasses (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/woman-wearing-glasses |
| `Mint/Resources/DriveSim/CC0/People/woman-f/` | Realistic woman (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/realistic-woman |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_750.wav` | Ford Edge Sport with a sports exhaust, idling (Freesound sound 186554, from the FSD50K collection; downloaded 2026-12-24) | mainswor | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/start.wav` | Chevrolet Lacetti 1.4, starting, from inside (Freesound sound 362943, from the FSD50K collection; downloaded 2026-12-24) | AlexanderChe | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_1340_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_1340_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_2050_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_2050_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_2700_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_2700_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_3450_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_3450_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_4150_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_in_4150_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_880.wav` | Ford Edge Sport with a sports exhaust, idling (Freesound sound 186554, from the FSD50K collection; downloaded 2026-12-24) | mainswor | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_1200_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_1200_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_1850_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_1850_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_2600_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_2600_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_3500_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_3500_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_4600_on.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/engine_out_4600_off.wav` | Aston Martin V8, revved, at the exhaust (Freesound sound 113180, from the FSD50K collection; downloaded 2026-12-24) | victormalloy | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/road_in.wav` | Chevrolet Lacetti 1.4, driving, from inside (Freesound sound 362938, from the FSD50K collection; downloaded 2026-12-24) | AlexanderChe | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/rain.wav` | Rain against window (Freesound sound 243774, from the FSD50K collection; downloaded 2026-12-24) | bastipictures | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/squeal.wav` | Car park skidding corner (Freesound sound 178889, from the FSD50K collection; downloaded 2026-12-24) | martian | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/crash_out.wav` | Car crash, from outside (Freesound sound 346299, from the FSD50K collection; downloaded 2026-12-24) | PauliusI | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/crash_in.wav` | Car crash, from inside (Freesound sound 346300, from the FSD50K collection; downloaded 2026-12-24) | PauliusI | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/thud.wav` | Car crash, from inside (Freesound sound 346300, from the FSD50K collection; downloaded 2026-12-24) | PauliusI | CC0-1.0 | https://huggingface.co/datasets/Fhrozen/FSD50k |
| `Recordings/Resources/DriveSim/CC0/Sounds/tick.wav` | Click & car blinker (downloaded 2026-12-24) | miastodzwiekow | CC0-1.0 | https://opengameart.org/content/click-car-blinker |
| `Recordings/Resources/DriveSim/CC0/Sounds/tock.wav` | Click & car blinker (downloaded 2026-12-24) | miastodzwiekow | CC0-1.0 | https://opengameart.org/content/click-car-blinker |
| `Recordings/Resources/DriveSim/CC0/Sounds/stalk.wav` | 10 Clicks and Switches (downloaded 2026-12-24) | StarNinjas | CC0-1.0 | https://opengameart.org/content/10-clicks-and-switches |
| `Recordings/Resources/DriveSim/CC0/Sounds/switch.wav` | 10 Clicks and Switches (downloaded 2026-12-24) | StarNinjas | CC0-1.0 | https://opengameart.org/content/10-clicks-and-switches |
| `Recordings/Resources/DriveSim/CC0/Sounds/menu.wav` | 10 Clicks and Switches (downloaded 2026-12-24) | StarNinjas | CC0-1.0 | https://opengameart.org/content/10-clicks-and-switches |
| `Recordings/Resources/DriveSim/CC0/Sounds/gear.wav` | Some sounds (downloaded 2026-12-24) | Ziph | CC0-1.0 | https://opengameart.org/content/some-sounds-0 |

The three vehicles from Mint are changed from the originals: real sizes (the lorry and the bus were lengthened), lighter
versions for a distance, repainted texture (number plate, lamps, doors, windows, a destination sign, no maker's mark, no
bus doors on the left), lamps that can be lit, other colours, see-through windows with a simple interior (made here), and wheels cut loose with new
tyres and dark wheel arches (made here), so that they can roll and steer.

The people from Mint are changed from the originals: real heights, about 5,200 triangles close by with two lighter
versions for a distance, a skeleton (the originals are still figures), and for ten of them a second set of clothes
colours. They are drawings of nobody in particular: made by a tool from words, not scanned from real people.

The instructor and the learner in the car are seen from an arm's length, so each is a body and a more detailed head from two
CC0 models joined together: 33,118 and 37,437 triangles, one texture, no lighter versions, hands from our own code.

The sounds are changed from the originals: cut out, made to loop, evened in loudness and tone, and the engine recordings held
at one engine speed each (a speed nobody recorded is made from the nearest one, and the ones inside are the recording from
outside, dulled the way a closed cabin does it). FSD50K as a collection is CC BY 4.0, but every clip in it keeps the licence its maker gave it on
Freesound; only clips whose licence there is CC0 were taken, and each one's Freesound number is in the table
(`https://freesound.org/s/<number>/`). The road seen from outside, wet road, wind and brake pads are not recordings: they are
made here (`Assets/DriveSim/Sounds`).
