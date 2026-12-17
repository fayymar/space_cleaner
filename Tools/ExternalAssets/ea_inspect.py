"""Blender headless: list the real parts of downloaded glTF packs (objects, tris, size, materials).
blender -b --factory-startup --python Tools/ExternalAssets/ea_inspect.py -- <gltf> [<gltf> ...]
Used for the PACK rule: "show the actual list of parts" before any part is chosen."""
import sys
import bpy

for path in sys.argv[sys.argv.index("--") + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    print("EA_PACK", path)
    for o in bpy.context.scene.objects:
        if o.type != "MESH":
            continue
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        d = o.dimensions
        print("EA_PART %-42s tris=%6d size=%.3f x %.3f x %.3f mats=%s" % (o.name, tris, d.x, d.y, d.z, [s.material.name for s in o.material_slots if s.material]))
