# Third-party 3D assets

Every model, texture or material under `Assets/ThirdParty/` must be covered by a row below.
The rules are in `docs/design/adr/0015-third-party-3d-models.md`. In short: **CC0-1.0 only**.

`scripts/check-unity-assets.js` reads this table in CI. Keep the format exactly:

- **Path** is relative to `Assets/ThirdParty/`. A path ending in `/` covers everything under that folder.
- **Licence** must be `CC0-1.0`.
- **Source** must be the `https://` page the files were downloaded from.

| Path | Pack | Author | Licence | Source |
|---|---|---|---|---|
| `Quaternius/Resources/DriveSim/CC0/Nature/` | Ultimate Nature Pack (Jun 2019): birches, leaf trees, bushes, flowers, grass | Quaternius | CC0-1.0 | https://opengameart.org/content/low-poly-nature-pack-1 |
| `Quaternius/License-UltimateNaturePack.txt` | Ultimate Nature Pack (Jun 2019): its licence file | Quaternius | CC0-1.0 | https://opengameart.org/content/low-poly-nature-pack-1 |
| `Quaternius/Resources/DriveSim/CC0/Buildings/` | Ultimate Textured Building Pack (Dec 2019): three villas, "Models with Materials" | Quaternius | CC0-1.0 | https://opengameart.org/content/lowpoly-buildings-pack |
| `Mint/Resources/DriveSim/CC0/Vehicles/van-a/` | White Delivery Van (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/white-delivery-van |
| `Mint/Resources/DriveSim/CC0/Vehicles/lorry-a/` | Refrigerated Truck (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/refrigerated-truck |
| `Mint/Resources/DriveSim/CC0/Vehicles/bus-a/` | City Transit Bus (downloaded 2026-12-23) | Mint (made with its text-to-3D tool) | CC0-1.0 | https://mint.gg/free-3d-models/city-transit-bus |

The three vehicles from Mint are changed from the originals: real sizes (the lorry and the bus were lengthened), lighter
versions for a distance, repainted texture (number plate, lamps, doors, windows, a destination sign, no maker's mark, no
bus doors on the left), lamps that can be lit, other colours, see-through windows with a simple interior (made here), and wheels cut loose with new
tyres and dark wheel arches (made here), so that they can roll and steer.
