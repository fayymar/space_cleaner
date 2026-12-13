# Rigged EVA gloves (A4, rebuilt) — rig & pose reference

Generator: `Tools/AssetFactory/build_hands.py` (standalone; does not touch the family registry, `generate_all.py`,
`textures/hero_bake.py` or `art_manifest.json` — it only imports helpers from them)

```
blender -b --factory-startup --python Tools/AssetFactory/build_hands.py
    -- --no-render       FBX + textures only
    -- --no-bake         keep the existing Gear_Hand_* textures (geometry / rig / pose iteration; UVs are deterministic)
    -- --only R|L        export one hand only
    -- --fast            fewer render samples
    -- --tex-size N      bake size (default 2048)
    -- --clay DIR        shape iteration: clay renders of the high-res SDF glove, nothing written
```

Runtime ≈ 8 min (surface nets 35 s, UV/weights 60 s, GPU bake 70 s, renders ≈ 5 min).

## Outputs

| file | content |
|---|---|
| `Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandRight.fbx` | `Gear_HandRight_Rig` (armature) + `Gear_HandRight_Mesh` (skinned, **1 material slot `SC_Hero_Gear_Hand`**) |
| `Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandLeft.fbx` | `Gear_HandLeft_Rig` + `Gear_HandLeft_Mesh` (vertex-mirrored copy, same UVs) |
| `Assets/SpaceCleaner/Art/Textures/Hero/Gear_Hand_{BaseColor,Normal,MetallicSmoothness,Occlusion,Emission}.png` | one unique 2048² PBR set shared by both hands (BaseColor/Emission sRGB; Normal OpenGL +Y, MetallicSmoothness R=metal A=smoothness, Occlusion: linear) |
| `docs/art/renders/Gear_HandRight.jpg`, `Gear_HandLeft.jpg` | rows: Open / Relaxed / MagnetGrip; 3 views |
| `docs/art/renders/Gear_Hand_Poses.jpg` | 9 rows (Open, MagnetGrip, CutterGrip, Fist, Relaxed, Reach, Hold, Point, Handle) × 3 views |
| `docs/art/renders/Gear_Hand_GripTest.jpg` | right hand on Tool_Magnet V0 (top) / Tool_Cutter V0 (bottom): 3 views + the `ToolViewModel` camera |
| `docs/art/renders/Gear_Hand_FirstPerson.jpg` | head camera, vertical FOV 70°, 16:9: (a) Relaxed idle low right, (b) Reach toward an object, (c) MagnetGrip on the tool |

Triangles per hand: **29 400** (glove 19 936, bearing ring + display + buckle + sleeve + strap 9 464), 14 761 vertices.
Texel density (2048²): glove ≈ **4 250 px/m**, sleeve near the cuff ≈ 2 200 px/m (far sleeve ≈ 1 400 px/m), overall
≈ 3 240 px/m, UV coverage 64 %, 109 islands.

FBX settings (unchanged): Y up / −Z forward, `bake_space_transform` off, unit scale 1 m = 1 Unity unit,
triangulated, no leaf bones, deform bones only, no animation, armature exported as a null node. Unity import as before:
**rig type Generic** for `Models/Rigged/` (the importer sets `animationType = None` for the rest of `Art/`).

**Material (lead action):** the mesh now uses its own hero texture set. `EvaHandRig.Create()` currently overrides the
renderer with `art.Atlas`; the URP Lit material for `SC_Hero_Gear_Hand` (the five `Gear_Hand_*` maps, Normal map
import type *Normal map*, MetallicSmoothness/Occlusion/Normal **not** sRGB, emission enabled) has to be created and
assigned there / in `ArtLibrary` (not done here — `EvaHandRig.cs` was edited for data only).

## How the glove is built

* **Shape** = one signed distance field (numpy): flattened round-cone metacarpals blended into a palm, thenar /
  hypothenar / distal palm pads, a cupped palm, an elliptic gauntlet tube; fingers and thumb are tapered round cones with
  elliptic sections (wider than thick) blended into the palm with smooth-min (natural web between the fingers);
  raised pads / plates come from smooth region masks (soft finger ownership, so masks are continuous); palm-side joint
  creases, knuckle wrinkles and gauntlet compression folds are displacement.
* **Mesh**: narrow-band surface nets at 0.5 mm + Newton projection onto the zero set (≈ 400 k quads, normal-map
  source) → collapse-decimated game mesh. Hard parts (glove-side race, machined bearing with cyan light line, bayonet
  collar with 3 lugs, suit-side ring with orange stripe, seals, wrist display) use `core/geo`; the orange sleeve is a
  lofted tube with compression folds (high-res copy with fine folds and the patch relief for the bake).
* **UVs**: pattern-piece charts (palm front, back panel, each finger front/back, thumb front/back) cut along the real
  glove seams and unwrapped angle-based; lathe rings cut into strips; small parts smart-projected; sleeve/strap analytic.
  Islands are scaled to world size (sleeve × 0.62 near / × 0.40 far, hidden faces inside the ring × 0.15) and packed.
* **Textures**: Cycles bakes the high-res normals and position / object normal / material id / AO (22 mm + 4.5 mm) /
  curvature onto UV0; numpy paints the set: plain-weave + 5 mm ripstop off-white fabric, dark rubber pads with grain
  and grip dots, light-grey padded plates, charcoal knuckle guard, webbing wrist strap with an orange stripe, double
  stitching along every pattern seam and around the back plate, palm / fingertip grime, scuffed rubber tips, machined
  aluminium with polished worn edges, charcoal collar knurl + chipped edges, orange sleeve nylon with seam, patch
  (original orbit emblem), strap + buckle, the cyan display UI (Emission).

## Space & orientation (rest pose = relaxed open hand, unchanged contract)

Hand root (`hand_R` / `hand_L` head) = **wrist centre = FBX/prefab origin**. Unity hand-root space (Blender (x, y, z) →
Unity (x, z, y)): fingers point **+Z**, thumb side **+Y**, right palm faces **−X** (left palm +X), sleeve runs back along
**−Z** to z ≈ −0.405 m; bearing ring z ≈ −0.037…−0.082 with the display on its top-outer side.
Measured size (re-imported FBX): wrist → middle fingertip **0.203 m**; palm width **0.093–0.095 m** (ulnar edge →
radial edge below the thumb web); thumb CMC low on the palm side, thumb rotated ≈ 57° toward the palm.

## Bones (17 per hand, suffix `_R` / `_L`, names and hierarchy unchanged)

```
hand_R                      root, head at the wrist (origin), tail at the middle knuckle
├── forearm_R               head at the wrist, points back (−Z): gauntlet end, ring, sleeve
├── thumb_01_R → thumb_02_R → thumb_03_R      (metacarpal / proximal / distal)
├── index_01_R → index_02_R → index_03_R      (proximal / middle / distal phalanx)
├── middle_01_R …, ring_01_R …, pinky_01_R …
```

Bone frames (Blender, authoritative): local **Y along the bone, local Z to the pad/palm side, local X = flex axis,
+X rotation = curl** on both hands (left: same X values, negate Y/Z angles). Verified by re-importing both FBX files:
17 bones, single root, armature modifier, one slot `SC_Hero_Gear_Hand`, ≤ 4 influences, weights sum to 1, +60° on
`index_01` moves the index tip 0.076 m toward the palm on **both** hands.

**Weights**: per finger, rigid phalanges with smooth joint blends (MCP ±8 mm, placed further out on the palm side where
the root crease is; PIP ±4.6 mm; DIP ±4 mm; thumb CMC blends over the thenar 2…26 mm), soft finger ownership near the
webs, wrist blend hand → forearm over z = −0.003…−0.033, 6 Laplacian smoothing passes, max 4 influences, normalised.
Hard parts and sleeve: forearm 1.0.

Right hand, Unity hand-root space (metres). **LEFT hand:** positions = (−x, y, z); flex axis = **(ax, −ay, −az)**.

| bone | head (x, y, z) | tail (x, y, z) | Unity flex axis (+angle = curl) |
|---|---|---|---|
| hand_R | (0, 0, 0) | (0, 0, 0.0990) | — |
| forearm_R | (0, 0, 0) | (0, 0, −0.1200) | — |
| thumb_01_R | (−0.0085, 0.0235, 0.0170) | (−0.0246, 0.0468, 0.0520) | (0.645, −0.464, 0.607) |
| thumb_02_R | (−0.0246, 0.0468, 0.0520) | (−0.0392, 0.0602, 0.0777) | same |
| thumb_03_R | (−0.0392, 0.0602, 0.0777) | (−0.0496, 0.0653, 0.0926) | same |
| index_01_R | (0.0010, 0.0325, 0.0950) | (−0.0021, 0.0371, 0.1391) | (0, −0.995, 0.105) |
| index_02_R | (−0.0021, 0.0371, 0.1391) | (−0.0079, 0.0400, 0.1664) | same |
| index_03_R | (−0.0079, 0.0400, 0.1664) | (−0.0125, 0.0416, 0.1813) | same |
| middle_01_R | (0.0020, 0.0110, 0.0990) | (−0.0022, 0.0123, 0.1468) | (0, −1.000, 0.026) |
| middle_02_R | (−0.0022, 0.0123, 0.1468) | (−0.0097, 0.0130, 0.1769) | same |
| middle_03_R | (−0.0097, 0.0130, 0.1769) | (−0.0152, 0.0135, 0.1929) | same |
| ring_01_R | (0.0005, −0.0105, 0.0955) | (−0.0043, −0.0133, 0.1407) | (0, −0.998, −0.061) |
| ring_02_R | (−0.0043, −0.0133, 0.1407) | (−0.0124, −0.0150, 0.1690) | same |
| ring_03_R | (−0.0124, −0.0150, 0.1690) | (−0.0185, −0.0159, 0.1841) | same |
| pinky_01_R | (−0.0030, −0.0305, 0.0865) | (−0.0079, −0.0360, 0.1212) | (0, −0.988, −0.156) |
| pinky_02_R | (−0.0079, −0.0360, 0.1212) | (−0.0153, −0.0393, 0.1422) | same |
| pinky_03_R | (−0.0153, −0.0393, 0.1422) | (−0.0217, −0.0414, 0.1553) | same |

**Thumb opposition twist** (thumb_01 only): axis = the thumb_01 bone direction, Unity hand-root space right hand
**(0.358, −0.518, −0.777)** (left: (x, −y, −z)); +angle = Blender +rotation about the bone's local Y. Applied as
`localRotation = AngleAxis(flex, flexAxis) * AngleAxis(twist, twistAxis) * rest` (twist first, then flex), both axes
converted once into the parent space at `Create()`. Derivation as before: Blender +θ about *a* = Unity
`AngleAxis(+θ, −M·a)`, M = (x, y, z) → (x, z, y).

## Poses (flex degrees per joint, RIGHT hand; identical numbers drive the left hand)

Rest pose = `Open` = zeros (a light relaxed curl is built into the rest pose).
`MagnetGrip`/`CutterGrip` are fitted numerically against the real tool meshes (index closes onto the trigger blade,
middle/ring/pinky and thumb onto the grip body, contact = 0.6 mm penetration), `Hold` against an 80 mm sphere in
front of the fingers, `Handle` against a 35 mm rail across the distal palm (thumb set by hand over the rail);
`Fist`, `Relaxed`, `Reach`, `Point` are authored.

| finger (joint 1, 2, 3) | Open | MagnetGrip | CutterGrip | Fist | Relaxed | Reach | Hold | Point | Handle |
|---|---|---|---|---|---|---|---|---|---|
| thumb | 0, 0, 0 | 30, 10, 4 | 26, 8, 4 | 28, 34, 34 | 24, 12, 16 | 36, 6, 8 | 30, 4, 4 | 26, 30, 26 | 34, 24, 22 |
| index | 0, 0, 0 | 24, 54, 38 | 31, 52, 85 | 86, 100, 58 | 12, 20, 12 | −6, 2, 2 | 32, 22, 45 | 2, 4, 2 | 63, 55, 39 |
| middle | 0, 0, 0 | 68, 47, 34 | 69, 48, 34 | 88, 102, 58 | 16, 26, 15 | −4, 3, 2 | 12, 40, 28 | 84, 100, 56 | 74, 51, 47 |
| ring | 0, 0, 0 | 66, 46, 33 | 66, 46, 33 | 88, 102, 58 | 20, 30, 17 | −2, 4, 3 | 4, 38, 27 | 86, 100, 56 | 72, 50, 36 |
| pinky | 0, 0, 0 | 57, 40, 28 | 57, 40, 28 | 88, 98, 56 | 24, 34, 19 | 0, 5, 3 | 14, 9, 30 | 86, 96, 54 | 58, 41, 29 |
| **thumb_01 twist** | 0 | 10 | 6 | 26 | 14 | 30 | 34 | 24 | 22 |

EvaHandRig.Apply() adds the trigger squeeze on the index (×0.6 / 1 / 0.5) and extraCurl on top, as before.

## Holding a tool (pistol grip, both tools)

Hand root placement **in tool space** (Unity): localPosition **(0.0455, 0.0020, −0.0500)**, localEulerAngles **(8, 0, 0)**
(was (0.042, 0.019, −0.051) / (14, 0, 0)): palm pad pressed ≈ 1.5 mm into the grip, knuckles just in front of the
front strap, index on the trigger, middle finger below the trigger inside the guard, ring/pinky on the lower grip.
The sleeve is swung with `AimSleeve` as before (grip test uses tool-space direction (0.30, −0.42, −1.0)).

## First-person reference placements (head space, Unity, glove scale 0.7 like `ToolViewModel`)

| use | localPosition | localEulerAngles | pose |
|---|---|---|---|
| tool in hand (current `ToolViewModel` rest) | tool (0.20, −0.235, 0.52) | (−4, −10, −10) | MagnetGrip / CutterGrip |
| bare hand, relaxed low idle | **(0.15, −0.165, 0.29)** | **(−4, −18, 55)** | Relaxed |
| bare hand, reach toward an object ahead | (0.10, −0.085, 0.40) | (−24, −12, 35) | Reach → Hold / Fist |

Sleeve aimed at a shoulder point (0.19, −0.32, −0.06) head space. Proposal only (lead decision), see
`Gear_Hand_FirstPerson.jpg`.

## Known limitations

* Linear-blend skinning: at > 100° PIP flex the palm-side padding compresses into a crease (reads as fabric bunching)
  and the knuckle wrinkles stretch slightly; no corrective shapes.
* Fingers can only flex (no side swing in the Unity API), so spread / adduction is baked into the rest pose; in the
  pistol grip the trigger-guard bottom bar slightly intersects the ring finger (visible only from below).
* Wrist bends beyond ≈ 35° (forearm bone) let the gauntlet fold through the bearing ring.
* The rigid display/ring follow `forearm`; the wrist strap on the glove follows the hand/forearm blend.
* Pose `Handle` thumb and `Hold` thumb are approximate (no object in the scene to verify against in game).
* Not yet verified in Unity (import, material, `EvaHandRig` behaviour) — Unity was not opened.

---

# Gloves v2 (variant 2, "stylish industrial sci-fi work glove")

Generator: `Tools/AssetFactory/build_gloves_v2.py` (imports helpers from `build_hands.py`; overwrites the same FBX /
texture files, adds new renders, keeps the old `Gear_Hand*.jpg`).

```
blender -b --factory-startup --python Tools/AssetFactory/build_gloves_v2.py
    -- --no-render         FBX + textures only
    -- --no-bake           keep the existing Gear_Hand_* textures (UVs are deterministic)
    -- --renders a,b       subset: leftright,palms,back,fingers,cuff,computer,poses,fp
    -- --fast              fewer render samples
    -- --clay DIR          clay renders of the high-res glove + armour shells, nothing written
```

Runtime ≈ 5.5 min (GTX 1660 SUPER, CUDA): build/UV 2.4 min, bake + paint 72 s, renders ≈ 2 min.

## Outputs

| file | content |
|---|---|
| `Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandRight.fbx` / `Gear_HandLeft.fbx` | same objects / slot / FBX settings as A12 |
| `Assets/SpaceCleaner/Art/Textures/Hero/Gear_Hand_{BaseColor,Normal,MetallicSmoothness,Occlusion,Emission}.png` | 2048², same encodings as above |
| `docs/art/renders/Gloves_v2_LeftRight.jpg`, `_Palms`, `_Back`, `_Fingers_Closeup`, `_Cuff_Closeup`, `_WristComputer` | review renders |
| `docs/art/renders/Gloves_v2_Poses.jpg` | rows Relaxed, MagnetGrip, CutterGrip, Fist, Reach, Point; columns: right back ¾, right palm ¾, left back ¾ |
| `docs/art/renders/Gloves_v2_FirstPerson.jpg` | head camera, vertical FOV 70°, 16:9, both hands relaxed |

Triangles: **right 29 581, left 29 847** (glove body ≈ 11.8 k, armour shells ≈ 8.6 k, cuff + sleeve ≈ 9.0 k,
right status panel 188, left wrist computer 454). Verts 14 838 / 14 982. Texel density (2048²): glove ≈ 3 560 px/m,
plate tops ≈ 3 600 px/m (outer discs ×1.35, hidden undersides ×0.22), sleeve near the cuff ≈ 1 750 px/m; UV coverage 52 %,
238 islands. Both cuff variants have their own islands in the one atlas (the right hand simply doesn't use the computer
islands and vice versa).

## Build

* **Glove body**: the A12 SDF (same palm / finger volumes, cupped palm, webs) with new regions: graphite technical fabric
  (fine plain weave), raised black rubber pads on the palm side (diamond-quilted main pad, grip dots on finger pads),
  rubber fingertip caps, ribbed dark wrist elastic; orange contrast stitching inside every pad border and along the
  palm/side pattern seams (no stitching across the armoured back).
* **Armour**: 21 closed shells from the same field (offset shell 0.3 mm above the fabric, 1.65 mm thick, intersected
  with a rounded region in phalanx coordinates, 0.8 mm edge rounding): one plate per phalanx (15, incl. thumb), one
  padded dome per knuckle (4), back-of-hand plate with a recessed cyan light strip (orange frame) and a chevron logo
  plate near the wrist. Plates: white-grey composite, smoothness ≈ 0.56, thin orange edge trim, scuffed edges, micro
  scratches. **Every shell is weighted 1.0 to one bone** (phalanx plates → their phalanx, knuckles / back plate / logo → `hand`).
  Plates stop ≈ 4 mm before each joint, so they sit on the rigid part of the fabric weights.
* **Cuff** (forearm, rigid): dark seal, chunky white composite ring, steel ring, orange band, steel ring, second white
  ring with two latches, suit seal. **Left only**: wrist computer (housing 46 × 36 mm, bezel, flat screen quad 34 × 22 mm,
  2 buttons). **Right only**: small status panel with a 3-segment cyan LED strip and an orange button (same spot).
* **Sleeve**: white-grey suit fabric with three dark segment bands (raised 1.1 mm, stitched edges), y = −0.084 … −0.395.
* **Bake**: exploded (plates +0.5 m X, computer +0.5 m Z during the bake), then moved back. Emission is black except the
  back-plate light strip, the screen frame / corner marks and the right status LEDs. The baked screen is dark glass
  (smoothness 0.92) with only a thin cyan frame — the live content comes from Unity.

## Rig: unchanged + one locator bone on the LEFT hand

17 bones, names, hierarchy, head/tail, frames, pose table: **unchanged** (no bone was moved). The left FBX has an 18th
bone **`wrist_screen_L`**, child of `forearm_L`, no vertex group (deform flag set only so the deform-only FBX export
keeps it; it has zero weights). Bone frame: local Y = screen up (towards the fingers), local Z = screen normal (out of
the glass). Verified on re-import: present, parent `forearm_L`, Z axis = normal.

LEFT hand, Unity hand-root space (metres):

| | value |
|---|---|
| head (screen centre, on the glass) | **(−0.0446, 0.0374, −0.0600)** |
| tail | (−0.0446, 0.0374, −0.0400) |
| screen normal (out of the glass) | **(−0.766, 0.643, 0.000)** |
| screen up (towards the fingers) | **(0, 0, 1)** |
| screen size | 0.034 (along up) × 0.022 (across) m |

The screen sits 40° from the back of the hand towards the thumb side, on the cuff (forearm bone, does not bend with the
wrist). Recommended in Unity: find `wrist_screen_L`, place the UI at its position and build the rotation from the vectors
above (`Quaternion.LookRotation(-normal, up)` for a canvas facing out), rather than relying on the imported bone's
local axes (FBX axis conversion may change bone-local orientation — not verified in Unity).

## First-person reference (head space, Unity, view scale 0.7), pose Relaxed

| hand | localPosition | localEulerAngles | sleeve aimed at shoulder |
|---|---|---|---|
| right | **(0.140, −0.152, 0.270)** | **(−10, −18, 85)** | (0.19, −0.32, −0.06) |
| left | **(−0.146, −0.160, 0.280)** | **(−6, 22, −78)** | (−0.19, −0.32, −0.06) |

Backs of the hands face the camera, palms down and slightly towards each other, the left wrist computer is visible at
the bottom left. Proposal only (lead decision); see `Gloves_v2_FirstPerson.jpg`.

## Known limitations (v2)

* Thenar / thumb-web area on the palm still shows the crumpled crease of the A12 SDF (visible in `Gloves_v2_Palms.jpg`).
* Knuckle bumps are separate rigid domes on `hand`: in a full fist the fabric slides away underneath them (gap, no
  penetration); finger plates are ~12–16 mm tiles and can read slightly "tile-like" from far away.
* Plate rims have few polygons (≈ 400 tris per plate); silhouettes are slightly faceted in extreme close-ups.
* Linear-blend skinning limits as before (palm crease bunching > 100° PIP); no corrective shapes.
* Light strip / screen frame / LEDs are baked emission only (no animation); not verified in Unity (import, URP material,
  `EvaHandRig`, locator orientation) — Unity was not opened.
