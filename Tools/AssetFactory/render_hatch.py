"""
Capsule side hatch: geometric checks + review renders (run inside Blender AFTER generate_all built the families):

  blender -b --factory-startup --python Tools/AssetFactory/render_hatch.py -- [--no-render] [--samples N]

Imports the generated FBX files (nothing is regenerated) and
  * ray-tests that the doorway is a clear through-tunnel in Capsule_Exterior + Capsule_Interior,
  * sweeps Capsule_HatchDoor about its hinge (Unity rotation about +Y by -0 .. -180 deg) against the
    exterior and reports the first contact angle (= the mechanical limit of the swing),
  * prints the closed door's bounds and the indicator sockets (generators/a3_vessels.HATCH_SOCKETS),
  * renders docs/art/renders/Capsule_Hatch_Open.jpg (door at -100 deg) and Capsule_Hatch_Inside.jpg.
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

from core import geo  # noqa: E402
from rendering import preview  # noqa: E402
from generators import a3_vessels as A  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ART = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art")
TEX = os.path.join(ART, "Textures")
HERO_TEX = os.path.join(TEX, "Hero")
MODELS = os.path.join(ART, "Models", "Vessels")
RENDERS = os.path.join(ROOT, "docs", "art", "renders")


def B(x, y, z):
    """Unity capsule-local -> Blender."""
    return Vector((x, z, y))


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


def world_bvh(ob, mat=None):
    m = mat or Matrix.Identity(4)
    me = ob.data
    return BVHTree.FromPolygons([m @ v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])


def door_matrix(unity_deg):
    """Door placed at the hinge, rotated about Unity +Y by unity_deg (negative = opening). Unity +Y rotation by
    theta = Blender Z rotation by -theta (Unity (x, y, z) -> Blender (x, z, y) is a reflection)."""
    return Matrix.Translation(B(*A.HINGE)) @ Matrix.Rotation(math.radians(-unity_deg), 4, "Z")


def inside_opening(z, y, shrink):
    o = A._hatch_zy(-shrink, bottom=A.H_Y0 + shrink)
    return A.C._poly_inside((z, y), o)


def tunnel_test(objs):
    hits, rays = 0, 0
    bvhs = [world_bvh(o) for o in objs]
    z = A.H_Z0 + 0.005
    while z < A.H_Z1:
        y = A.H_Y0 + 0.004
        while y < A.H_Y1:
            if inside_opening(z, y, 0.004):
                rays += 1
                o = B(1.5, y, z)
                for bv in bvhs:
                    if bv.ray_cast(o, Vector((1, 0, 0)), 1.2)[0] is not None:
                        hits += 1
                        break
            y += 0.025
        z += 0.025
    # vertices strictly inside the clear volume
    inside = 0
    for ob in objs:
        for v in ob.data.vertices:
            x, y, zz = v.co.x, v.co.z, v.co.y
            if 1.5 < x < 2.12 and inside_opening(zz, y, 0.002):
                inside += 1
    return rays, hits, inside


def sweep(ext, door):
    be = world_bvh(ext)
    first = None
    for k in range(0, 181):
        ang = -float(k)
        bd = world_bvh(door, door_matrix(ang))
        if be.overlap(bd):
            first = ang
            break
    return first


def bounds_unity(ob, mat):
    pts = [mat @ v.co for v in ob.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.z for p in pts), min(p.y for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.z for p in pts), max(p.y for p in pts)))
    return lo, hi


def shot(objs, path, cam_u, target_u, lens, res, samples, inside=False, extra=(), cabin=False):
    for o in bpy.context.scene.objects:
        if o.type == "MESH":
            o.hide_render = o not in objs
    preview.setup_render(res, samples)
    preview._apply_preview_materials(objs, TEX)
    for o in list(bpy.context.scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    preview._lights(B(0, 0, 0), 3.6)

    def light(name, kind, loc, energy, color, size=0.5):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = color
        if kind == "AREA":
            ld.size = size
        if kind == "POINT":
            ld.shadow_soft_size = size
        ob = geo.link(bpy.data.objects.new(name, ld))
        ob.location = loc
        return ob
    if inside:
        bpy.context.scene.world.node_tree.nodes["Background"].inputs[1].default_value = 0.4
    if inside or cabin:
        for z in (-1.6, 0.2, 1.8):
            light("Cabin", "POINT", B(0, 1.15, z), 55, (1.0, 0.86, 0.68), 0.4)
        if inside:
            light("DoorFill", "POINT", B(0.9, 0.4, -0.2), 18, (0.8, 0.9, 1.0), 0.3)
    for name, kind, loc, e, col in extra:
        light(name, kind, loc, e, col)
    cam_data = bpy.data.cameras.new("HatchCam")
    cam_data.lens = lens
    cam_data.clip_start = 0.02
    cam_data.clip_end = 100
    cam = geo.link(bpy.data.objects.new("HatchCam", cam_data))
    cam.location = B(*cam_u)
    cam.rotation_euler = (B(*target_u) - cam.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    sc = bpy.context.scene
    sc.render.filepath = path.replace(".jpg", "_tmp.png")
    sc.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(sc.render.filepath)
    import numpy as np
    w, h = im.size
    px = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    os.remove(sc.render.filepath)
    preview._save_jpeg(px.reshape(h, w, 4), path)
    print("rendered", path)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    render = "--no-render" not in argv
    samples = int(argv[argv.index("--samples") + 1]) if "--samples" in argv else 96
    only = argv[argv.index("--shots") + 1].split(",") if "--shots" in argv else ["open", "inside"]
    scratch = argv[argv.index("--scratch") + 1] if "--scratch" in argv else RENDERS   # extra review shots
    bpy.ops.wm.read_factory_settings(use_empty=True)
    ext = load("Capsule_Exterior", hero=os.path.exists(os.path.join(HERO_TEX, "Capsule_Exterior_BaseColor.png")))
    inn = load("Capsule_Interior")
    door = load("Capsule_HatchDoor", hero=os.path.exists(os.path.join(HERO_TEX, "Capsule_HatchDoor_BaseColor.png")))
    con = load("Capsule_Console")
    seat = load("Capsule_Seat")

    rays, hits, inside = tunnel_test([ext, inn])
    print("TUNNEL rays=%d blocked=%d vertices_inside_clear_volume=%d" % (rays, hits, inside))
    lo, hi = bounds_unity(door, door_matrix(0.0))
    print("DOOR closed bounds Unity min (%.3f, %.3f, %.3f) max (%.3f, %.3f, %.3f)" % (lo.x, lo.y, lo.z, hi.x, hi.y, hi.z))
    lo, hi = bounds_unity(door, Matrix.Identity(4))
    print("DOOR local bounds min (%.3f, %.3f, %.3f) max (%.3f, %.3f, %.3f)" % (lo.x, lo.y, lo.z, hi.x, hi.y, hi.z))
    print("DOOR closed vs interior overlap:", bool(world_bvh(inn).overlap(world_bvh(door, door_matrix(0.0)))))
    first = sweep(ext, door)
    print("SWEEP first contact with Capsule_Exterior at Unity angle:", first)
    for a in (-105.0, -100.0):
        dl, dh = bounds_unity(door, door_matrix(a))
        print("DOOR at %.0f: bounds Unity min (%.3f, %.3f, %.3f) max (%.3f, %.3f, %.3f)" % (a, dl.x, dl.y, dl.z, dh.x, dh.y, dh.z))
    for k, (c, n, s) in A.HATCH_SOCKETS.items():
        print("SOCKET %-12s centre %s normal %s size %s" % (k, c, n, s))
    if not render:
        return
    os.makedirs(RENDERS, exist_ok=True)
    door.matrix_world = door_matrix(-100.0)
    if "open" in only:
        shot([ext, door, inn, con, seat], os.path.join(RENDERS, "Capsule_Hatch_Open.jpg"), (6.3, 1.9, -4.2), (2.35, -0.15, -0.25), 32,
             (1600, 1100), samples, cabin=True)
    if "detail" in only:
        shot([ext, door, inn, con, seat], os.path.join(scratch, "Capsule_Hatch_Detail.jpg"), (4.6, 0.45, 1.9), (1.9, -0.2, -0.55), 30,
             (1600, 1100), samples)
    if "inside" in only:
        door.matrix_world = door_matrix(0.0)
        shot([ext, inn, door, con, seat], os.path.join(RENDERS, "Capsule_Hatch_Inside.jpg"), (-1.15, 0.45, 1.35), (1.5, -0.12, -0.55), 20,
             (1600, 1100), samples, inside=True)
    if "inside_open" in only:
        door.matrix_world = door_matrix(-100.0)
        shot([ext, inn, door, con, seat], os.path.join(scratch, "Capsule_Hatch_InsideOpen.jpg"), (-1.15, 0.45, 1.35), (1.5, -0.12, -0.55), 20,
             (1600, 1100), samples, inside=True)


if __name__ == "__main__":
    main()
    sys.stdout.flush()
