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
| `PolyHaven/Resources/DriveSim/CC0/Houses/tile.jpg` | Roof 09: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/roof_09 |
| `PolyHaven/Resources/DriveSim/CC0/Houses/tile_n.jpg` | Roof 09: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/roof_09 |
| `PolyHaven/Resources/DriveSim/CC0/Houses/brick.jpg` | Red Brick: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/red_brick |
| `PolyHaven/Resources/DriveSim/CC0/Houses/brick_n.jpg` | Red Brick: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/red_brick |
| `PolyHaven/Resources/DriveSim/CC0/Houses/stone.jpg` | Granite Wall: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/granite_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/stone_n.jpg` | Granite Wall: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/granite_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/plaster.jpg` | Painted Plaster Wall: colour, evened out and made neutral so the game can tint it | Poly Haven | CC0-1.0 | https://polyhaven.com/a/painted_plaster_wall |
| `PolyHaven/Resources/DriveSim/CC0/Houses/plaster_n.jpg` | Painted Plaster Wall: normal map | Poly Haven | CC0-1.0 | https://polyhaven.com/a/painted_plaster_wall |
