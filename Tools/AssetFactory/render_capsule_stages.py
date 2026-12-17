"""
Art V1 wave C: review renders + keep-out checks of the capsule development stages (run AFTER generate_all built
Capsule_Exterior, Capsule_HatchDoor and Capsule_Stage2..4):

  blender -b --factory-startup --python Tools/AssetFactory/render_capsule_stages.py -- [--no-render] [--samples N]

Imports the generated FBX files (nothing is regenerated), then
  * checks every stage kit against the keep-out volumes (side-on docking tube on the hatch side, front window,
    back plane) and prints the kit bounds and triangle counts,
  * renders docs/art/renders/Capsule_Stages.jpg: one row per stage (I = bare capsule .. IV), three views each.
Exit code 1 when a kit enters a keep-out volume.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix  # noqa: E402

from rendering import preview  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ART = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art")
TEX = os.path.join(ART, "Textures")
HERO_TEX = os.path.join(TEX, "Hero")
MODELS = os.path.join(ART, "Models", "Vessels")
RENDERS = os.path.join(ROOT, "docs", "art", "renders")

# Keep-out volumes, capsule-local Unity (x0, x1, y0, y1, z0, z1). Docking tube: ship corridor tube + collar + lamps
# when the capsule is docked side-on (PrototypeWorldBuilder.ShipDockLocal / ShipDockRotation, Ship_Exterior TB_*).
KEEP_OUT = {
    "dock_tube": (1.6, 12.0, -2.1, 2.9, -2.95, 2.05),
    "hatch_side": (1.6, 6.0, -3.0, 3.5, -3.3, 3.5),        # nothing of a kit on the hatch side at all
    "front_window": (-1.3, 1.3, -0.5, 1.2, 3.0, 6.0),
    "behind_dock_plane": (-12.0, 12.0, -12.0, 12.0, -12.0, -3.235),
}


def load(name, hero=False):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(MODELS, name + ".fbx"), axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, use_custom_normals=True)
    new = [o for o in bpy.data.objects if o not in before]
    keep = None
    for o in new:
        if o.type == "MESH" and o.name.startswith(name + "_V0_LOD0"):
            keep = o
    for o in new:
        if o is not keep:
            bpy.data.objects.remove(o, do_unlink=True)
    keep.data.transform(keep.matrix_world)
    keep.matrix_world = Matrix.Identity(4)
    if hero:
        keep["sc_hero_tex"] = os.path.join(HERO_TEX, name)
    return keep


def unity_verts(ob):
    n = len(ob.data.vertices)
    co = np.empty(n * 3, np.float32)
    ob.data.vertices.foreach_get("co", co)
    co = co.reshape(n, 3)
    return np.stack([co[:, 0], co[:, 2], co[:, 1]], axis=1)    # Blender (x, y, z) -> Unity (x, z, y)


def check(name, ob):
    v = unity_verts(ob)
    lo, hi = v.min(axis=0), v.max(axis=0)
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    print("KIT %s tris=%d bounds x[%.3f, %.3f] y[%.3f, %.3f] z[%.3f, %.3f]" % (name, tris, lo[0], hi[0], lo[1], hi[1], lo[2], hi[2]))
    bad = 0
    for key, (x0, x1, y0, y1, z0, z1) in KEEP_OUT.items():
        inside = (v[:, 0] > x0) & (v[:, 0] < x1) & (v[:, 1] > y0) & (v[:, 1] < y1) & (v[:, 2] > z0) & (v[:, 2] < z1)
        n = int(inside.sum())
        print("  keep-out %-18s %s" % (key, "ok" if n == 0 else "VIOLATION %d vertices" % n))
        bad += n
    return bad


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    samples = int(argv[argv.index("--samples") + 1]) if "--samples" in argv else 48
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    hero = lambda n: os.path.exists(os.path.join(HERO_TEX, n + "_BaseColor.png"))
    ext = load("Capsule_Exterior", hero=hero("Capsule_Exterior"))
    door = load("Capsule_HatchDoor", hero=hero("Capsule_HatchDoor"))
    door.data.transform(Matrix.Translation((2.33, 0.14, -0.175)))       # hinge point H (Unity (2.33, -0.175, 0.14)), closed
    kits = {s: load("Capsule_Stage%d" % s) for s in (2, 3, 4)}
    bad = sum(check("Capsule_Stage%d" % s, k) for s, k in kits.items())
    if "--no-render" not in argv:
        preview._apply_preview_materials([ext, door] + list(kits.values()), TEX)
        rows = []
        views = ((40, 18), (145, 22), (300, 28))
        for stage in (1, 2, 3, 4):
            objs = [ext, door] + ([kits[stage]] if stage > 1 else [])
            for o in bpy.context.scene.objects:
                if o.type == "MESH":
                    o.hide_render = o not in objs
            # frame every row on the full stage IV extent so the stages compare at the same scale
            frame = [ext, door, kits[4]]
            kits[4].hide_render = stage != 4
            rows.append(preview.render_objects(frame, None, TEX, views, (640, 420), samples))
        sheet = np.concatenate([np.concatenate(r, axis=1) for r in reversed(rows)], axis=0)
        os.makedirs(RENDERS, exist_ok=True)
        path = os.path.join(RENDERS, "Capsule_Stages.jpg")
        preview._save_jpeg(sheet, path)
        print("RENDER", path)
    print("KEEP_OUT", "ok" if bad == 0 else "VIOLATIONS %d" % bad)
    sys.exit(1 if bad else 0)


main()
