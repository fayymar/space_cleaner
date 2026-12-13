# Rigged EVA gloves (A4) — rig & pose reference

Generator: `Tools/AssetFactory/build_hands.py` (standalone, does not touch the family registry)

```
blender -b --factory-startup --python Tools/AssetFactory/build_hands.py
    -- --only R|L        build one hand only
    -- --no-render       FBX only
    -- --no-griptest     skip the tool grip test render
    -- --grip-only       right hand + grip test only (fast iteration)
```

Outputs

| file | content |
|---|---|
| `Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandRight.fbx` | `Gear_HandRight_Rig` (armature) + `Gear_HandRight_Mesh` (skinned, 1 material slot `SC_Atlas`) |
| `Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandLeft.fbx` | `Gear_HandLeft_Rig` + `Gear_HandLeft_Mesh` |
| `docs/art/renders/Gear_HandRight.jpg`, `Gear_HandLeft.jpg` | rows: open (rest) / magnet grip; 3 views |
| `docs/art/renders/Gear_Hand_Poses.jpg` | rows top→bottom: open, magnet grip, cutter grip, fist |
| `docs/art/renders/Gear_Hand_GripTest.jpg` | right hand posed on Tool_Magnet V0 (top) and Tool_Cutter V0 (bottom): 3 views + the first-person camera of `ToolViewModel` |

FBX settings: Y up / −Z forward, `bake_space_transform` **off** (unreliable with armatures), unit scale
1 m = 1 Unity unit, triangulated, no leaf bones, deform bones only, no animation, armature object exported
as a null node. Expected Unity import: the project importer (`ArtImportSettings`, Bake Axis Conversion ON)
should give the root identity rotation and scale 1, as with the static models. **Not yet verified in Unity.**
Note: `ArtImportSettings` sets `animationType = None` for everything under `Art/`; for these two files the
rig type should be **Generic** (skin weights / SkinnedMeshRenderer), please special-case `Models/Rigged/`.

## Space & orientation (rest pose = relaxed open hand)

Hand root (`hand_R` / `hand_L` head) = **wrist centre = FBX/prefab origin**.
Unity hand-root space (Blender (x, y, z) → Unity (x, z, y)):

* fingers point **+Z** (forward), thumb side is **+Y** (up),
* right palm faces **−X**, left palm faces **+X** ("hand-shake" orientation = pistol-grip orientation),
* sleeve runs back along **−Z** (about 0.4 m), wrist bearing ring with the cyan display at z ≈ −0.04…−0.075,
* size: wrist → middle fingertip ≈ 0.205 m, palm width ≈ 0.092 m.

The left hand is generated from the right-hand design by mirroring the vertices *before* the faces are
finalised (winding and normals rebuilt) — no negative scale anywhere.

## Bones (17 per hand, suffix `_R` / `_L`)

```
hand_R                      root, head at the wrist (origin), tail at the middle knuckle
├── forearm_R               head at the wrist, points back (−Z): sleeve + wrist ring; rotate it to bend the wrist
├── thumb_01_R → thumb_02_R → thumb_03_R      (metacarpal / proximal / distal)
├── index_01_R → index_02_R → index_03_R      (proximal / middle / distal phalanx)
├── middle_01_R → middle_02_R → middle_03_R
├── ring_01_R → ring_02_R → ring_03_R
└── pinky_01_R → pinky_02_R → pinky_03_R
```

Weights: every phalanx is a rigid padded segment whose ends are spheres centred on the joints (glove
"ball joints"), so curling never stretches or opens gaps; palm, back plate, strap, pads → `hand`;
gauntlet blends `forearm` → `hand` between z = −0.036 and −0.004; wrist ring, display, sleeve → `forearm`.

## Curl axis and sign

**Blender (authoritative):** every finger/thumb bone has local **Y along the bone**, local **Z towards the
palm/pad side**, local **X = flex axis**. **Positive X rotation = flex (curl)** on both hands.
Y = twist, Z = side swing. For the LEFT hand use the same X values and **negate Y and Z**.

**Unity (derived, please verify once in the editor):** Unity's axis conversion is a mirror
(x, y, z) → (x, z, y), which flips rotation signs. Two ways to drive the fingers:

1. *Robust (independent of how Unity orients the imported bone frames):* in the rest pose compute once
   per bone `localAxis = Quaternion.Inverse(bone.parent.rotation) * handRoot.TransformDirection(flexAxisRoot)`
   and cache `restLocalRotation`; then `bone.localRotation = Quaternion.AngleAxis(angle, localAxis) * restLocalRotation`.
   `flexAxisRoot` is in the table below (hand-root space, **positive angle = flex**). For the four fingers it
   is ≈ root **−Y** on the right hand and ≈ root **+Y** on the left hand.
   Derivation: a Blender rotation of +θ about axis *a* equals a Unity `AngleAxis(+θ, −M·a)` with
   M = (x, y, z) → (x, z, y).
2. *Expected local-axis shortcut:* Blender local X should come through as Unity local X with the sign
   flipped, i.e. `localRotation = restLocalRotation * Quaternion.Euler(-angle, 0, 0)` flexes.
   Check with `index_01_R` and −60°: the finger must curl towards the palm.

Verified in Blender by re-importing the exported FBX: 17 bones, single root `hand_X`, armature modifier,
one material slot `SC_Atlas`; +60° about local X on `index_01` moves the right index tip from
(−0.016, 0.169, 0.039) to (−0.079, 0.116, 0.034) (Blender coords), i.e. towards the palm; mirrored on the left.

Right hand, Unity hand-root space (metres). Joint heads; the flex axis is the same for all three bones of
a finger (pure flexion keeps it fixed). **LEFT hand:** positions = (−x, y, z); flex axis = **(ax, −ay, −az)**
of the right-hand axis (ax, ay, az) — e.g. index_L ≈ (0, +0.996, −0.087).

| bone | head (x, y, z) | tail (x, y, z) | Unity flex axis (+angle = curl) |
|---|---|---|---|
| hand_R | (0, 0, 0) | (0, 0, 0.093) | — (wrist root) |
| forearm_R | (0, 0, 0) | (0, 0, −0.120) | — |
| thumb_01_R | (−0.0080, 0.0200, 0.0150) | (−0.0238, 0.0451, 0.0475) | (0.431, −0.601, 0.673) |
| thumb_02_R | (−0.0238, 0.0451, 0.0475) | (−0.0403, 0.0603, 0.0717) | same |
| thumb_03_R | (−0.0403, 0.0603, 0.0717) | (−0.0576, 0.0689, 0.0905) | same |
| index_01_R | (−0.0015, 0.0318, 0.0885) | (−0.0052, 0.0355, 0.1312) | (0, −0.996, 0.087) |
| index_02_R | (−0.0052, 0.0355, 0.1312) | (−0.0117, 0.0378, 0.1568) | same |
| index_03_R | (−0.0117, 0.0378, 0.1568) | (−0.0194, 0.0396, 0.1779) | same |
| middle_01_R | (−0.0015, 0.0105, 0.0930) | (−0.0064, 0.0113, 0.1392) | (0, −1.000, 0.017) |
| middle_02_R | (−0.0064, 0.0113, 0.1392) | (−0.0145, 0.0118, 0.1676) | same |
| middle_03_R | (−0.0145, 0.0118, 0.1676) | (−0.0235, 0.0122, 0.1898) | same |
| ring_01_R | (−0.0010, −0.0102, 0.0895) | (−0.0064, −0.0125, 0.1331) | (0, −0.999, −0.052) |
| ring_02_R | (−0.0064, −0.0125, 0.1331) | (−0.0150, −0.0139, 0.1597) | same |
| ring_03_R | (−0.0150, −0.0139, 0.1597) | (−0.0247, −0.0150, 0.1805) | same |
| pinky_01_R | (0.0000, −0.0292, 0.0815) | (−0.0055, −0.0340, 0.1157) | (0, −0.990, −0.139) |
| pinky_02_R | (−0.0055, −0.0340, 0.1157) | (−0.0132, −0.0368, 0.1356) | same |
| pinky_03_R | (−0.0132, −0.0368, 0.1356) | (−0.0229, −0.0392, 0.1529) | same |

## Poses (degrees, Blender bone-local Euler XYZ = (flex, twist, swing), RIGHT hand; left: negate 2nd and 3rd)

Rest pose = `open` = all zeros (the relaxed curl is built into the rest pose).
Angles are taken straight from `POSES` in `build_hands.py` (fit numerically against the real grip
cross-section, see the grip test render).

For Unity, only the first number (flex) matters for the fingers (twist/swing are small, ≤ 6°, optional).

| bone | open | magnet_grip | cutter_grip | fist |
|---|---|---|---|---|
| thumb_01 | 0, 0, 0 | 6, 4, 14 | 2, 0, 9 | 10, −28, −4 |
| thumb_02 | 0 | 6 | 4 | 24 |
| thumb_03 | 0 | 34 | 22 | 46 |
| index_01 | 0 | 9, 0, 2 | 18, 0, 2 | 88 |
| index_02 | 0 | 84 | 75 | 100 |
| index_03 | 0 | 48 | 66 | 62 |
| middle_01 | 0 | 79, 0, −1 | 81, 0, −1 | 90, 0, −1 |
| middle_02 | 0 | 24 | 26 | 102 |
| middle_03 | 0 | 60 | 62 | 62 |
| ring_01 | 0 | 73, 0, −2 | 75, 0, −2 | 90, 0, −3 |
| ring_02 | 0 | 24 | 26 | 102 |
| ring_03 | 0 | 50 | 52 | 62 |
| pinky_01 | 0 | 61, 0, −3 | 63, 0, −3 | 90, 0, −6 |
| pinky_02 | 0 | 8 | 10 | 98 |
| pinky_03 | 0 | 35 | 37 | 60 |

Thumb_01 uses all three axes (opposition): in Unity apply the flex about the thumb flex axis from the
table; the small twist/swing can be ignored for the grips, for the fist thumb_01 also twists −28° about
its own bone axis (Blender local Y; left hand +28°) — optional, the flex values alone already close the fist.
`magnet_grip`: index hooked on the trigger, middle/ring/pinky wrapped around the grip (fingertips on its
left face), thumb along the upper left side. `cutter_grip`: same wrap, index squeezing the trigger,
thumb straighter. `fist` / grab: all fingers closed, thumb across index + middle.

## Holding a tool (pistol grip, both tools)

Both tools keep the convention origin = grip centre, forward = Unity +Z, grip leaning 12–14° (top forward).

* Grip point (tool origin) in **right** hand-root space, Unity: **(−0.042, −0.006, 0.054)**
  (left hand: (0.042, −0.006, 0.054)), grip axis = hand-root +Y tilted 14° forward.
* Equivalent placement of the hand root **in tool space** (Unity): localPosition **(0.042, 0.019, −0.051)**,
  localEulerAngles **(14, 0, 0)** —
  i.e. make the hand a child of the tool model with that localPosition/localEulerAngles and apply the
  `magnet_grip` or `cutter_grip` pose. Index finger then rests on the trigger, thumb wraps the left side.
* Grip test also swings the sleeve (forearm_R) back/down/right: Blender local Euler (−15.5, −5.0, −35.4)° (sleeve direction in tool space Unity ≈ (0.30, −0.42, −1.0)).
* Palm centre (rest pose) ≈ Unity (−0.002, 0.000, 0.050) right hand, palm surface plane x ≈ −0.019.

## Known limitations

* Rigid phalanx segments: very strong curls (> 110°) show the inner sphere overlap as a crease.
* Thumb_01 is a fat rigid segment (thenar); extreme opposition can push it through the palm pad.
* Wrist bend beyond ~35° (forearm_R) lets the palm edge show through the gauntlet.
* First-person camera of the current `ToolViewModel` (head-space (0.21, −0.235, 0.36), scale 0.72) looks
  down on the tool body, so the gripping hand is mostly hidden under it (see grip test, right column);
  to show the glove like the concept art the view model needs a lower / more rolled rest pose (lead decision).
