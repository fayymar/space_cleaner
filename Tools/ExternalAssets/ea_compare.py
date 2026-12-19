"""Blender headless orientation/size check: the game's current model (grey, left) next to the new family's V0 LOD0
(orange, right), both in their own model space (same floor), seen from the front (-Y), the side (+X) and the top.
blender -b --factory-startup --python Tools/ExternalAssets/ea_compare.py -- <items.json> <out_dir> [Family,...]
Selection aid only: acceptance shots are Unity frames."""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
spec = json.load(open(a[0], encoding="utf-8-sig"))
out_dir = a[1]
only = set(a[2].split(",")) if len(a) > 2 else None
root = os.getcwd()
os.makedirs(out_dir, exist_ok=True)


def load(path, want):
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.context.scene.objects if o not in before]
    keep = None
    for o in new:
        if o.type == "MESH" and o.name.startswith(want) and (keep is None or o.name < keep.name):
            keep = o
    for o in new:
        if o is not keep:
            bpy.data.objects.remove(o, do_unlink=True)
    return keep


def box(o):
    ws = [o.matrix_world @ v.co for v in o.data.vertices]
    return Vector([min(v[i] for v in ws) for i in range(3)]), Vector([max(v[i] for v in ws) for i in range(3)])


for f in spec["families"]:
    fam = f["family"]
    if only and fam not in only:
        continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    ref = load(os.path.join(root, f["ref_fbx"]), fam + "_V0_LOD0")
    new = load(os.path.join(root, spec["out"], fam, fam + ".fbx"), fam + "_V0_LOD0")
    if ref is None or new is None:
        print("EA_COMPARE_MISSING", fam)
        continue
    for o in (ref, new):
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    rmn, rmx = box(ref)
    nmn, nmx = box(new)
    gap = max((rmx - rmn).length, (nmx - nmn).length) * 0.15
    new.location.x += (rmx.x - nmn.x) + gap
    ref.color = (0.55, 0.57, 0.6, 1)
    new.color = (0.95, 0.55, 0.2, 1)
    bpy.context.view_layer.update()
    mn = Vector([min(rmn[i], nmn[i] + (new.location[i])) for i in range(3)])
    mx = Vector([max(rmx[i], nmx[i] + (new.location[i])) for i in range(3)])
    c = (mn + mx) / 2
    size = (mx - mn)
    s = bpy.context.scene
    s.render.engine = "BLENDER_WORKBENCH"
    s.display.shading.light = "STUDIO"
    s.display.shading.color_type = "OBJECT"
    s.render.resolution_x, s.render.resolution_y = 1500, 500
    s.world = bpy.data.worlds.new("w")
    s.world.color = (0.12, 0.12, 0.14)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    s.collection.objects.link(cam)
    s.camera = cam
    cam.data.type = "ORTHO"
    d = size.length * 4
    views = {"front": ((c.x, c.y - d, c.z), (math.radians(90), 0, 0), max(size.x, size.z * 3) * 1.1),
             "side": ((c.x + d, c.y, c.z), (math.radians(90), 0, math.radians(90)), max(size.y, size.z * 3) * 1.1),
             "top": ((c.x, c.y, c.z + d), (0, 0, 0), max(size.x, size.y * 3) * 1.1)}
    for name, (loc, rot, scale) in views.items():
        cam.location = loc
        cam.rotation_euler = rot
        cam.data.ortho_scale = scale
        cam.data.clip_end = d * 3
        s.render.filepath = os.path.join(out_dir, "%s_%s.png" % (fam, name))
        bpy.ops.render.render(write_still=True)
    print("EA_COMPARE %s ref %.2fx%.2fx%.2f new %.2fx%.2fx%.2f" % ((fam,) + tuple(rmx - rmn) + tuple(nmx - nmn)))
