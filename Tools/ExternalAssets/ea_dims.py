"""Blender headless: overall size (metres, Unity axes x/y/z) and triangles of the CURRENT models, for the GAP hand-off to ChatGPT.
blender -b --factory-startup --python Tools/ExternalAssets/ea_dims.py -- <root> <out.json> <path> [<path> ...]"""
import json
import os
import sys

import bpy
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
root, out, paths = a[0], a[1], a[2:]
res = {}
for rel in paths:
    p = os.path.join(root, rel.replace("/", os.sep))
    if not os.path.exists(p):
        res[rel] = None
        continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    try:
        if p.lower().endswith(".fbx"):
            bpy.ops.import_scene.fbx(filepath=p)
        else:
            bpy.ops.wm.obj_import(filepath=p)
    except Exception as e:  # noqa: BLE001
        res[rel] = {"error": str(e)[:80]}
        continue
    ms = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    lod0 = [o for o in ms if "LOD0" in o.name] or ms
    pts = [o.matrix_world @ Vector(c) for o in lod0 for c in o.bound_box]
    if not pts:
        res[rel] = None
        continue
    mn = Vector((min(v.x for v in pts), min(v.y for v in pts), min(v.z for v in pts)))
    mx = Vector((max(v.x for v in pts), max(v.y for v in pts), max(v.z for v in pts)))
    d = mx - mn
    res[rel] = {"size_unity_xyz": [round(d.x, 3), round(d.z, 3), round(d.y, 3)],
                "triangles": sum(len(pl.vertices) - 2 for o in lod0 for pl in o.data.polygons)}
with open(out, "w", encoding="utf-8") as f:
    json.dump(res, f, indent=1)
print("EA_DIMS", len(res))
