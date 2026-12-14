"""
Inventory icons of the research components (M12), rendered headless from the same generators as the FBX files:

  blender -b --factory-startup --python Tools/AssetFactory/render_icons.py -- [--size 256] [--only satellite_cpu,...]

Outputs:
  Assets/SpaceCleaner/Resources/Icons/Components/<id>.png   RGBA, transparent background (real alpha), 3/4 view
  docs/art/renders/Components_ContactSheet.jpg              all components side by side (review image)

Camera: orthographic, azimuth 35 / elevation 25 (the factory's preview angle), fitted so the object's projected
silhouette bounds fill FILL (80 %) of the frame; identical for every icon. Lights: warm sun key, cool rim area
light from behind, soft fill; the same setup for every icon. Deterministic (same seeds as generate_all.py).
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

from core import geo, registry, uv  # noqa: E402
from export import fbx  # noqa: E402
from rendering import preview  # noqa: E402

import generators  # noqa: E402,F401  (registers all families)

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art", "Textures")
OUT = os.path.join(ROOT, "Assets", "SpaceCleaner", "Resources", "Icons", "Components")
SHEET = os.path.join(ROOT, "docs", "art", "renders", "Components_ContactSheet.jpg")

ICONS = [  # (icon id, family)
    ("satellite_cpu", "Component_SatelliteCpu"),
    ("magnetic_coil", "Component_MagneticCoil"),
    ("energy_core", "Component_EnergyCore"),
    ("gyroscope", "Component_Gyroscope"),
    ("filter_module", "Component_FilterModule"),
    ("data_block", "Component_DataBlock"),
    ("hydraulic_drive", "Component_HydraulicDrive"),
    ("rare_alloy", "Component_RareAlloy"),
    ("quantum_module", "Component_QuantumModule"),
    ("container", "Component_Container"),
]
AZIMUTH, ELEVATION = 35.0, 25.0
FILL = 0.80
SAMPLES = 128
SHEET_TILE = 384
SHEET_BG = (0.055, 0.065, 0.085)


def hash_name(s):  # same as generate_all.hash_name (seed of variant 0)
    h = 2166136261
    for ch in s.encode():
        h = ((h ^ ch) * 16777619) & 0xFFFFFFFF
    return h


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {"size": 256, "only": None, "sheet": True}
    i = 0
    while i < len(argv):
        if argv[i] == "--size":
            opts["size"] = int(argv[i + 1]); i += 1
        elif argv[i] == "--only":
            opts["only"] = argv[i + 1].split(","); i += 1
        elif argv[i] == "--no-sheet":
            opts["sheet"] = False
        i += 1
    return opts


def build(fam_name):
    geo.reset_scene()
    fam = registry.FAMILIES[fam_name]
    seed = hash_name(fam_name) & 0x7FFFFFFF
    ob = fam["build"](0, seed)
    if fam["pivot"]:
        geo.center_and_fit(ob, fam["max_dim"], fam["pivot"])
    uv.to_atlas(ob)
    fbx.assign_slots(ob)
    preview._apply_preview_materials([ob], TEX)
    return ob


def setup_scene(ob, size):
    sc = bpy.context.scene
    preview.setup_render((size, size), SAMPLES)
    sc.render.film_transparent = True
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.06, 0.08, 1)
    sc.world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.image_settings.color_depth = "8"
    for o in list(sc.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    verts = [ob.matrix_world @ v.co for v in ob.data.vertices]
    lo = Vector([min(v[i] for v in verts) for i in range(3)])
    hi = Vector([max(v[i] for v in verts) for i in range(3)])
    center = (lo + hi) * 0.5
    radius = max((hi - lo).length * 0.5, 0.05)
    # camera: orthographic 3/4 view, fitted to the projected silhouette
    a, e = math.radians(AZIMUTH), math.radians(ELEVATION)
    d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
    cam_data = bpy.data.cameras.new("IconCam")
    cam_data.type = "ORTHO"
    cam = geo.link(bpy.data.objects.new("IconCam", cam_data))
    sc.camera = cam
    cam.location = center + d * radius * 4.0
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()
    inv = cam.matrix_world.inverted()
    pc = [inv @ v for v in verts]
    xs, ys = [p.x for p in pc], [p.y for p in pc]
    w, h = max(xs) - min(xs), max(ys) - min(ys)
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    m = cam.matrix_world.to_3x3()
    cam.location = cam.location + m @ Vector((cx, cy, 0))
    cam_data.ortho_scale = max(w, h) / FILL
    cam_data.clip_start = radius * 0.05
    cam_data.clip_end = radius * 10
    # lights: warm key (sun, upper front-left), cool rim from behind, soft fill from the right
    def add(name, kind, loc, energy, color, size=1.0):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = color
        if kind == "AREA":
            ld.size = size
        lo_ = geo.link(bpy.data.objects.new(name, ld))
        lo_.location = loc
        lo_.rotation_euler = (center - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        return lo_

    add("Key", "SUN", center + Vector((-3, -4, 5)), 3.6, (1.0, 0.95, 0.88))
    add("Rim", "AREA", center + Vector((-radius * 1.2, radius * 2.6, radius * 1.6)), 520 * radius * radius, (0.6, 0.85, 1.0), radius * 1.4)
    add("Fill", "AREA", center + Vector((radius * 2.6, -radius * 1.4, radius * 0.4)), 90 * radius * radius, (0.85, 0.9, 1.0), radius * 2.5)
    return sc


def render(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def load_rgba(path):
    im = bpy.data.images.load(path)
    w, h = im.size
    px = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    return px.reshape(h, w, 4)


def check_alpha(path):
    a = load_rgba(path)[..., 3]
    h, w = a.shape
    corners = [a[0, 0], a[0, -1], a[-1, 0], a[-1, -1]]
    ys, xs = np.nonzero(a > 0.05)
    fill = max((xs.max() - xs.min() + 1) / w, (ys.max() - ys.min() + 1) / h) if len(xs) else 0.0
    opaque = float((a > 0.99).mean())
    clear = float((a < 0.01).mean())
    ok = max(corners) < 0.01 and clear > 0.1 and opaque > 0.05
    return ok, dict(corners_alpha=round(float(max(corners)), 4), transparent=round(clear, 3), opaque=round(opaque, 3),
                    silhouette_fill=round(float(fill), 3))


def save_jpeg(arr, path):
    h, w = arr.shape[:2]
    out = bpy.data.images.new("sheet", w, h, alpha=False)
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=2)
    out.pixels.foreach_set(rgba.ravel())
    out.filepath_raw = path
    out.file_format = "JPEG"
    out.save()
    bpy.data.images.remove(out)


def main():
    opts = parse_args()
    os.makedirs(OUT, exist_ok=True)
    tiles = []
    tmp = os.path.join(bpy.app.tempdir or os.environ.get("TEMP", "."), "sc_icon_sheet.png")
    failed = []
    for icon_id, fam_name in ICONS:
        if opts["only"] and icon_id not in opts["only"]:
            continue
        ob = build(fam_name)
        setup_scene(ob, opts["size"])
        path = os.path.join(OUT, icon_id + ".png")
        render(path)
        ok, info = check_alpha(path)
        print("ICON %-16s %s %s" % (icon_id, "ok" if ok else "ALPHA-FAIL", info))
        if not ok:
            failed.append(icon_id)
        if opts["sheet"]:
            setup_scene(ob, SHEET_TILE)
            render(tmp)
            px = load_rgba(tmp)
            bg = np.array(SHEET_BG, np.float32)
            tiles.append(px[..., :3] * px[..., 3:4] + bg * (1 - px[..., 3:4]))
            os.remove(tmp)
    if opts["sheet"] and tiles:
        cols = 5
        while len(tiles) % cols:
            tiles.append(np.ones_like(tiles[0]) * np.array(SHEET_BG, np.float32))
        rows = [np.concatenate(tiles[r * cols:(r + 1) * cols], axis=1) for r in range(len(tiles) // cols)]
        sheet = np.concatenate(list(reversed(rows)), axis=0)  # Blender images are bottom-up
        os.makedirs(os.path.dirname(SHEET), exist_ok=True)
        save_jpeg(sheet, SHEET)
        print("SHEET", SHEET)
    print("ICONS DONE, alpha failures: %s" % (", ".join(failed) or "none"))
    return 1 if failed else 0


if __name__ == "__main__":
    code = main()
    sys.stdout.flush()
    if code:
        sys.exit(code)
