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
Shipped in a local build (wave A2 overlay): S01, S02 (SebastianSosnowski),
S37 (Blender3D), S65 (andreas9343), S69 (Netiks), S72 (Michael Makivic) — all CC BY 4.0
(https://creativecommons.org/licenses/by/4.0/). Changes: individual parts extracted, decimated to a triangle budget, scaled and
re-pivoted, textures downsized and repacked for URP Lit. S64 (Sci-fi Battery, jorgenix) is on disk but excluded from the overlay
since 2026-12-19 (three materials without texture maps); it is not shipped. For the same reason (materials with colour
factors only) S30 (nut), S31 and S59 (gears) were excluded on 2026-12-19 (full pass C): those families use the Asset Factory models.

## Sketchfab (CC BY 4.0) — wave B (2026-12-19, branch `claude/full-pass-b`)

Same archives (owner's token, 2026-12-18). Shipped in a local build (wave B overlay; every line is also in
`Assets/SpaceCleaner/Resources/Credits.txt` and on the in-game Credits screen):
S04 (DOM), S05 (MechanicalOnion), S06 (blaice), S07 (kunyong_Chen), S08 (Jungle Jim), S10 (Vaportrash), S12 (FPSunreal),
S14 (Seesha), S15 (ForevereQ), S16 (skald98), S17 (EdwinCGStudio),
S24 (3dsofsan), S25 (Doverlock), S26 (Sheneigan), S33 (Darren McNerney 3D), S63 (iZnoGouD) — all CC BY 4.0
(https://creativecommons.org/licenses/by/4.0/). Changes: parts extracted or excluded, decimated, rotated, scaled and re-pivoted
to the game's models; capsule and mother ship stage kits are placements of these unmodified parts; textures downsized and
repacked for URP Lit. S35 (Sci-fi lab) is on disk but NOT used: its terms are conditional (third-party UI images on screens).

## Sketchfab (CC BY 4.0) — first-person hands (2026-12-19, in every build since 2027-01-02)

"Sci-Fi Robo Hand" by erebus3d (https://sketchfab.com/erebus3d),
https://sketchfab.com/3d-models/sci-fi-robo-hand-fa86d3d3c2c9458ab47ae2238cf6dac2, CC BY 4.0
(http://creativecommons.org/licenses/by/4.0/). Owner-approved model, downloaded with the owner's token through the official
Sketchfab Download API. Changes (Tools/ExternalAssets/ea_robohand.py): forearm shortened, parts under 2.5 mm removed, decimated
from 455k to 40k triangles, rescaled and re-framed, a skeleton and skin weights added, the right hand made as a mirror of the
left, the base map recoloured to the suit's white and dark, maps repacked for URP Lit. Files: `Art/Models/Rigged/RoboHand*.fbx`,
`Art/Textures/Hero/Gear_RoboHand_*.png`.

## Kenney sound packs (CC0 1.0) — recorded sound effects (2026-12-19)

"Sci-Fi Sounds" and "Interface Sounds" by Kenney (www.kenney.nl), CC0 1.0 (http://creativecommons.org/publicdomain/zero/1.0/),
downloaded from OpenGameArt (https://opengameart.org/content/sci-fi-sounds, https://opengameart.org/content/interface-sounds;
kenney.nl answered HTTP 403 to the download, not bypassed). 40 clips in `Assets/SpaceCleaner/Resources/Sfx/` with the original
License.txt files. Attribution is not required; credited voluntarily. Full pass C adds two more clips of the same pack
(spaceEngineSmall_000 = drone hum, spaceEngine_001 = station hum).

"Metal footsteps on concrete" by Thimras, CC0 1.0, https://opengameart.org/content/metal-footsteps-on-concrete — 12 of the
25 recordings unchanged in `Assets/SpaceCleaner/Resources/Sfx/Footstep/` (licence note alongside), credited voluntarily.

"Suction tube with fade in and pop" by Hazelr1ver, CC0 1.0, https://freesound.org/people/Hazelr1ver/sounds/855977/ — trimmed,
mono, in `Assets/SpaceCleaner/Resources/Sfx/Deposit/` (licence note alongside), credited voluntarily.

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
