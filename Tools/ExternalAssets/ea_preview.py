"""Blender headless contact sheet of the parts of a glTF pack (Workbench, textured, left->right in name order).
blender -b --factory-startup --python Tools/ExternalAssets/ea_preview.py -- <gltf> <out.png> [width height]
For selection only (PACK rule: look at the real parts); the acceptance shots are always Unity frames."""
import math
import sys

import bpy
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
path, out = a[0], a[1]
W, H = (int(a[2]), int(a[3])) if len(a) >= 4 else (1800, 600)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=path)
parts = sorted([o for o in bpy.context.scene.objects if o.type == "MESH"], key=lambda o: o.name)
x = 0.0
biggest = max(max(o.dimensions) for o in parts)
gap = biggest * 0.25
for o in parts:
    o.parent = None
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bb = [Vector(c) for c in o.bound_box]
    c = sum(bb, Vector()) / 8
    o.location = Vector((x - c.x + o.dimensions.x / 2, -c.y, -c.z))
    x += o.dimensions.x + gap
total = x - gap
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
bpy.context.scene.collection.objects.link(cam)
cam.data.type = "ORTHO"
cam.data.ortho_scale = max(total, biggest * 1.2 * (W / H))
cam.location = (total / 2, -10 * biggest, 0.0)
cam.rotation_euler = (math.radians(90), 0, 0)
bpy.context.scene.camera = cam
s = bpy.context.scene
s.render.engine = "BLENDER_WORKBENCH"
s.display.shading.light = "STUDIO"
s.display.shading.color_type = "TEXTURE"
s.render.resolution_x, s.render.resolution_y = W, H
s.render.filepath = out
bpy.context.scene.world = bpy.data.worlds.new("w")
bpy.context.scene.world.color = (0.18, 0.18, 0.2)
s.render.image_settings.file_format = "PNG"
bpy.ops.render.render(write_still=True)
print("EA_PREVIEW", out, [o.name for o in parts])
