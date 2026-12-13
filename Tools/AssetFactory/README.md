# Space Cleaner Asset Factory

Reproducible, code-only production of the game's 3D art (Blender 5.3 headless + numpy). The owner never
has to open Blender: every model, UV, texture, LOD, preview render and check comes from these scripts.
Unity does **not** need Blender — the generated FBX/PNG files are committed.

## Run

```powershell
# all families (≈5 min on the reference PC, GPU previews)
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b --factory-startup --python Tools\AssetFactory\generate_all.py
# only some families, no renders, rebuild the atlas textures too
... --python Tools\AssetFactory\generate_all.py -- --only Debris_Bolt,Wreck_ --no-render --textures
# list families
... --python Tools\AssetFactory\generate_all.py -- --list
```

Then in Unity: **Space Cleaner → Art → Rebuild Art Library** (or batch:
`Unity -batchmode -nographics -quit -projectPath . -executeMethod SpaceCleaner.EditorTools.Art.ArtLibraryBuilder.BuildFromCommandLine`).

## Layout

| Folder | Contents |
|---|---|
| `generate_all.py` | entry point: atlas → families → LODs → FBX → validation → previews → manifest |
| `core/geo.py` | parts (box, cyl, lathe, sweep, prism, outline/curved plates), bevel + weighted normals, damage (dent, warp, scorch, wear, boolean ruptures) |
| `core/uv.py` | per-part swatch projection, then mapping into the atlas rectangle of each face's material |
| `core/registry.py` | `@family(...)` registration (role, variants, LODs, budgets, preview views) |
| `materials/library.py` | the shared PBR material table (palette, metal/smoothness, wear, scorch transitions) |
| `textures/` | numpy painters for tileable swatches, atlas builder, PNG writer |
| `generators/` | asset families: `a1_reference.py` (A1 references), `a2_debris.py` (debris library, rocket stage, decor) … |
| `export/fbx.py` | material slots (SC_Atlas / SC_Glass), LOD chain by collapse decimation, FBX export |
| `rendering/preview.py` | Cycles contact sheets (variant × view) → `docs/art/renders/` |
| `validation/checks.py` | triangles vs budget, UVs inside 0..1, NaN, degenerate faces, material attribute, size |
| `render_hatch.py` | capsule side hatch: tunnel ray test, door swing collision sweep, socket list, `Capsule_Hatch_Open/Inside.jpg` (run after generating) |

## Hero bakes (unique texture sets)

Large / key models listed in `core/registry.py` → `HERO` (family → texture size) do **not** use the atlas.
`textures/hero_bake.py` gives them a unique UV map (Smart UV Project, ~6 px margins), re-paints their
materials at 512–1024 px (tileable ones box-projected at real-world scale, patterns on their authored
UVs), bakes with Cycles (GPU) and composites edge wear / cavity grime / AO / a dirt gradient in numpy.

* FBX: UV0 = the unique UV, slot 0 = `SC_Hero_<Family>_V<i>` (+ `SC_Glass` if the model has glass). LODs
  are decimated from the baked LOD0 and share UVs and material.
* Textures: `Assets/SpaceCleaner/Art/Textures/Hero/<Family>[_v<i>]_{BaseColor, Normal,
  MetallicSmoothness, Occlusion, Emission}.png` (`_v<i>` only for multi-variant families; Emission only
  when not black). BaseColor/Emission are sRGB; Normal (OpenGL +Y), MetallicSmoothness (R metal,
  A smoothness) and Occlusion are linear.
* Detail maps (URP Lit *Detail Inputs*): `Textures/Detail/SC_Detail_*.png`, 1024², seamless.
* `--no-hero` exports hero families with the atlas (fast geometry iteration); `--hero-max 1024` caps
  the bake size for quick look-dev. `SC_HERO_DEBUG=1` also writes the curvature/AO masks to `Hero/_debug`
  (not for commit).

## Conventions

* Blender Z up / +Y forward. FBX export + Unity *Bake Axis Conversion* → Unity (x, z, y), identity rotation, scale 1
  (verified with an import probe).
* One atlas for (almost) everything: `SC_Atlas_*` 2048², 8×8 swatches of 256 px. Each face stores its material
  key in the `sc_mat` face attribute; UVs are mapped into that swatch at the end, so damage passes can still
  change materials. In Unity all models share **one** URP Lit material → instancing / SRP batching.
* Meshes are named `<Family>_V<variant>_LOD<k>`; `art_roles.txt` maps families to game roles
  (`debris:<type>`, `wreck_body:<type>`, `tool:magnet`, `decor:*` …).
* Deterministic: seeds come from the family name and variant index. Same scripts → same files.
* Game conventions kept: debris types keep their prototype max size; wreck bodies keep unit radius and half
  heights (0.85 / 1.5 / 1.8) with attachment points at height 0; wreck parts are long along Unity +Z.
