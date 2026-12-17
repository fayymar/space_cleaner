# THIRD_PARTY_NOTICES

Third-party content used or evaluated by SPACE CLEANER (working title). Source of truth for each entry:
`docs/art/EXTERNAL_ASSET_CATALOG.csv` / `.json` (reproducible downloader and Blender preparation in `Tools/ExternalAssets/`).
The downloaded payload itself is **not** committed (see `.gitignore`); only prepared files that are actually shipped will be.

## Status of this file (External Assets First, wave A pilot, 2026-12-17)

Nothing from the list below is shipped in the game yet. The pilot assets live only in a local, git-ignored folder and in the
pilot capture scenario. This file will list what ships once the owner accepts it.

## Poly Haven (CC0 1.0 Universal) — https://polyhaven.com/license

CC0: no attribution required; credited here voluntarily. Assets evaluated in the pilot (all by the authors named by the
Poly Haven API at download time):

| Asset | Authors (Poly Haven API) |
|---|---|
| Portable Generator | James Ray Cock |
| Metal Toolbox | Mateusz Sadek |
| Utility Box 02 | James Ray Cock |
| Korean Fire Extinguisher 01 | UM JOORIN |
| Power Box 01 | Rico Cilliers (modelling, texturing), Yann Kervran (rigging) |
| Modular Industrial Pipes 01 | Jorge Camacho |
| Pliers | PierreB3D |
| Rusty Metal 02, Metal Plate 02, Blue Metal Plate | Rob Tuytel |
| Worn Corrugated Iron | Jenelle van Heerden (processing), Dimitrios Savva (photography) |
| Painted Metal Shutter | Dario Barresi (baking), Rico Cilliers (processing), Charlotte Baglioni (photography) |

Modifications: joined and triangulated in Blender, scaled/pivoted, decimated to a triangle budget, PBR maps repacked for URP Lit
(Metallic R / Smoothness A, separate AO), textures downsampled to 1024 px.

## NASA 3D Resources — https://github.com/nasa/NASA-3D-Resources

Not CC0. NASA media usage guidelines (https://www.nasa.gov/nasa-brand-center/images-and-media/) allow factual use without
implying endorsement; the NASA insignia, logotype and identifiers are not in the public domain. Downloaded for local evaluation
only (CubeSat 1RU Generic, AcrimSAT (A), Agena Target Vehicle). **Not integrated**; Agena rejected (US flag in its texture).
No NASA endorsement is stated or implied.

## Pending manual download (owner list in docs/art/EXTERNAL_ASSET_INTEGRATION_REPORT.md)

Sketchfab models S1–S8 are CC Attribution (per the public Sketchfab API); when integrated, author, title, source URL, exact
licence version and the changes made will be listed here and in the in-game credits. Kenney packs (CC0) and Quaternius packs (CC0)
pending manual download.
