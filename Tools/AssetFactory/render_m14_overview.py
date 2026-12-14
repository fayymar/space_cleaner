"""
M14.3 debris overview sheet: variant 0 of every family in generators/m14_debris.py side by side, labelled,
in one Cycles render -> docs/art/renders/M14_Debris_Overview.jpg (review image, not an in-game screenshot).

  blender -b --factory-startup --python Tools/AssetFactory/render_m14_overview.py [-- --samples 48]

Builds the meshes in memory with the same seeds and size normalisation as generate_all.py; it writes no
FBX and does not touch the manifest. Run generate_all.py first if the atlas textures are missing.
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

from core import geo, registry, uv  # noqa: E402
from export import fbx  # noqa: E402
from rendering import preview  # noqa: E402
import generators  # noqa: E402,F401

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art", "Textures")
OUT = os.path.join(ROOT, "docs", "art", "renders", "M14_Debris_Overview.jpg")
COLS = 8
STEP = 1.55
ROW_STEP = 2.25
ELEV = 38.0


def hash_name(s):  # same as generate_all.hash_name
    h = 2166136261
    for ch in s.encode():
        h = ((h ^ ch) * 16777619) & 0xFFFFFFFF
    return h


def label(text, loc):
    cu = bpy.data.curves.new("lbl_" + text, "FONT")
    cu.body = text
    cu.size = 0.15
    cu.align_x = "CENTER"
    ob = geo.link(bpy.data.objects.new("lbl_" + text, cu))
    ob.location = loc
    ob.rotation_euler = (math.radians(90 - ELEV), 0, 0)
    m = bpy.data.materials.new("LabelMat")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.7, 0.75, 0.8, 1)
    b.inputs["Emission Color"].default_value = (0.75, 0.8, 0.85, 1)
    b.inputs["Emission Strength"].default_value = 1.2
    cu.materials.append(m)
    return ob


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    samples = int(argv[argv.index("--samples") + 1]) if "--samples" in argv else 48
    names = [n for n, f in registry.FAMILIES.items() if f["build"].__module__.endswith("m14_debris")]
    geo.reset_scene()
    meshes = []
    rows = int(math.ceil(len(names) / COLS))
    for i, name in enumerate(names):
        fam = registry.FAMILIES[name]
        seed = hash_name(name) & 0x7FFFFFFF  # variant 0, seed offset 0
        ob = fam["build"](0, seed)
        geo.center_and_fit(ob, fam["max_dim"], "center")
        uv.to_atlas(ob)
        fbx.assign_slots(ob)
        r, c = divmod(i, COLS)
        x = (c - (COLS - 1) / 2) * STEP
        y = ((rows - 1) / 2 - r) * ROW_STEP
        geo.transform(ob, rot=(0, 0, -25))
        ob.location = (x, y, 0)
        ob.name = name
        meshes.append(ob)
        label(name.replace("Debris_", ""), (x, y - 0.95, -0.5))
    w = COLS * STEP
    h = rows * ROW_STEP
    res = (2400, int(2400 * (h * math.sin(math.radians(ELEV)) + 1.4) / (w + 0.4)) // 2 * 2)
    preview.setup_render(res, samples)
    preview._apply_preview_materials(meshes, TEX)
    preview._lights((0, 0, 0), max(w, h) * 0.5)
    cam_data = bpy.data.cameras.new("OverviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = w + 0.4
    cam = geo.link(bpy.data.objects.new("OverviewCam", cam_data))
    e = math.radians(ELEV)
    d = Vector((0, -math.cos(e), math.sin(e)))
    cam.location = d * 30.0 + Vector((0, -0.25, 0))
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    cam_data.clip_end = 100
    bpy.context.scene.camera = cam
    sc = bpy.context.scene
    tmp = os.path.join(bpy.app.tempdir or os.environ.get("TEMP", "."), "sc_m14_overview.png")
    sc.render.filepath = tmp
    sc.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    import numpy as np
    im = bpy.data.images.load(tmp)
    px = np.empty(im.size[0] * im.size[1] * 4, np.float32)
    im.pixels.foreach_get(px)
    arr = px.reshape(im.size[1], im.size[0], 4)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    preview._save_jpeg(arr, OUT)
    os.remove(tmp)
    print("OVERVIEW %d families -> %s" % (len(names), OUT))


main()
