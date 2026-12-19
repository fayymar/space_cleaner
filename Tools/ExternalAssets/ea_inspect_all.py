"""Blender headless: inspect glTF packs AND the game's own FBX models (reference sizes) in one run.
blender -b --factory-startup --python Tools/ExternalAssets/ea_inspect_all.py -- <out.tsv> <file> [<file> ...]
Writes one TSV line per mesh object: file, object, tris, size x/y/z (Blender axes, metres, world), materials,
textured material count. Used to pick ready-made parts (PACK rule) and to read the size contracts of the models they replace."""
import os
import sys

import bpy

args = sys.argv[sys.argv.index("--") + 1:]
out = open(args[0], "w", encoding="utf-8")
out.write("file\tobject\ttris\tsx\tsy\tsz\tcx\tcy\tcz\tmaterials\ttextured\n")
for path in args[1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    try:
        if path.lower().endswith(".fbx"):
            bpy.ops.import_scene.fbx(filepath=path)
        else:
            bpy.ops.import_scene.gltf(filepath=path)
    except Exception as e:  # noqa: BLE001
        out.write("%s\tERROR %s\t0\t0\t0\t0\t0\t0\t0\t\t0\n" % (path, e))
        continue
    bpy.context.view_layer.update()
    for o in bpy.context.scene.objects:
        if o.type != "MESH":
            continue
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        ws = [o.matrix_world @ v.co for v in o.data.vertices] if len(o.data.vertices) < 400000 else []
        if ws:
            mn = [min(v[i] for v in ws) for i in range(3)]
            mx = [max(v[i] for v in ws) for i in range(3)]
        else:
            mn = mx = [0, 0, 0]
        mats = [s.material for s in o.material_slots if s.material]
        tex = 0
        for m in mats:
            if m.use_nodes and any(n.type == "TEX_IMAGE" and n.image for n in m.node_tree.nodes):
                tex += 1
        out.write("%s\t%s\t%d\t%.3f\t%.3f\t%.3f\t%.3f\t%.3f\t%.3f\t%s\t%d\n" % (
            os.path.basename(os.path.dirname(path)) + "/" + os.path.basename(path), o.name, tris,
            mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2], (mx[0] + mn[0]) / 2, (mx[1] + mn[1]) / 2, (mx[2] + mn[2]) / 2,
            "|".join(m.name for m in mats), tex))
    out.flush()
out.close()
print("EA_INSPECT_DONE")
