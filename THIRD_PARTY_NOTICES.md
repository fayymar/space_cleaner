# THIRD_PARTY_NOTICES

Third-party content used or evaluated by SPACE CLEANER (working title). Source of truth for each entry:
`docs/art/EXTERNAL_ASSET_CATALOG.csv` / `.json` (reproducible downloader and Blender preparation in `Tools/ExternalAssets/`).
The downloaded payload itself is **not** committed (see `.gitignore`); only prepared files that are actually shipped will be.

## Status of this file (Selected External Assets, wave A, 2026-12-17)

The downloaded payload is a local, git-ignored folder (`Assets/SpaceCleaner/Art/External/`). Since the Selected External Assets
branch the game can use part of it at run time through the optional `ExternalArtOverlay` (a clean checkout without the payload
runs on the Asset Factory art unchanged). In a local build the following Poly Haven (CC0) parts replace debris families:
Modular Industrial Pipes 01 (pipe, flange fitting and valve families), Metal Toolbox (crew storage box), Flathead Screwdriver and
Screwdrivers 02 (crew screwdriver). Nothing has been accepted by the owner and no build has been published.

## In-game Credits screen (2026-12-18)

Title screen and pause menu → «Титры / Credits». Data: `Assets/SpaceCleaner/Resources/Credits.txt` (id|title|author|licence|url).
The screen lists the font and every model source the build's external-art overlay actually uses, with author, licence, link,
the list of changes and a no-endorsement line. `BuildScript` refuses to build when an overlay source has no credits line, and
moves the evaluation-only pilot set (NASA and other evaluated models) out of `Resources` for the duration of the build, so it
never ships.

## Sketchfab (CC BY 4.0) — wave A2

Downloaded with the owner's API token on 2026-12-18; per-archive attributions in `docs/art/THIRD_PARTY_CREDITS_SKETCHFAB.md`.
Shipped in a local build (wave A2 overlay): S01, S02 (SebastianSosnowski), S30 (Davide Specchi), S31 (Cécile Amstad),
S37 (Blender3D), S59 (fatih3105), S64 (jorgenix), S65 (andreas9343), S69 (Netiks), S72 (Michael Makivic) — all CC BY 4.0
(https://creativecommons.org/licenses/by/4.0/). Changes: individual parts extracted, decimated to a triangle budget, scaled and
re-pivoted, textures downsized and repacked for URP Lit.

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
| Flathead Screwdriver | Dylan Detwiller |
| Screwdrivers 02 | BKS |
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
