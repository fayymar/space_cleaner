"""Selected External Assets, wave A: split ready-made packs into per-part debris families for Unity.

blender -b --factory-startup --python Tools/ExternalAssets/ea_family.py -- --items Tools/ExternalAssets/wave_a_items.json [--only Debris_MechPipe,...]

Only technical adaptation of existing geometry (no new art): pick parts, join, triangulate, scale the family so that
its first variant matches the size of the model it replaces (game contract: same footprint), centre the pivot, make LOD0..LODn
by Blender's Decimate (UVs/materials kept), repack the pack's own PBR maps for URP Lit, export ONE FBX per family with objects
named <Family>_V<i>_LOD<l> (the names ArtLibraryBuilder already understands) and a <Family>.fam.json side file.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ea_prepare as P  # noqa: E402  (helpers only; its main() is guarded)


def cli():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    d = {"items": None, "only": None, "root": None}
    for i, v in enumerate(a):
        if v in ("--items", "--only", "--root") and i + 1 < len(a):
            d[v[2:]] = a[i + 1]
    return d


def ref_longest(fbx_rel, family, root):
    """Longest edge (metres) of <family>_V0_LOD0 in the CURRENT game's FBX: the size contract to keep."""
    P.reset()
    bpy.ops.import_scene.fbx(filepath=os.path.join(root, fbx_rel.replace("/", os.sep)))
    best = None
    for o in bpy.context.scene.objects:
        if o.type == "MESH" and "LOD0" in o.name and (best is None or o.name < best.name):
            if o.name.startswith(family) or best is None:
                best = o
    if best is None:
        raise RuntimeError("no LOD0 mesh in " + fbx_rel)
    global REF_BOX
    REF_BOX = world_box(best)
    return max(best.dimensions), best.name, P.tri_count(best)


REF_BOX = None
MAT_SRC = {}  # Blender material name -> the glTF it came from (kits mix several packs in one mesh)


def hull_bvh(fbx_path):
    """BVH of the LOD0 mesh(es) of a vessel hull FBX (Blender axes), for snapping kit pieces onto it."""
    from mathutils.bvhtree import BVHTree
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    new = [o for o in bpy.context.scene.objects if o not in before]
    meshes = [o for o in new if o.type == "MESH" and ("LOD0" in o.name or "LOD" not in o.name)]
    verts, polys = [], []
    for o in meshes:
        base = len(verts)
        verts.extend([o.matrix_world @ v.co for v in o.data.vertices])
        polys.extend([tuple(base + i for i in p.vertices) for p in o.data.polygons])
    for o in new:
        bpy.data.objects.remove(o, do_unlink=True)
    print("EA_SNAP_HULL %s: %d meshes, %d tris" % (os.path.basename(fbx_path), len(meshes), len(polys)))
    return BVHTree.FromPolygons(verts, polys) if polys else None


def snap_onto(part, bvh, direction, gap=0.02, max_dist=60.0):
    """Moves a placed piece along `direction` until it touches the hull (the nearest hit of rays cast from its vertices).
    Returns the distance moved, or None when nothing is hit (the piece stays where it was)."""
    d = Vector(direction).normalized()
    vs = part.data.vertices
    step = max(1, len(vs) // 3000)
    best = None
    for i in range(0, len(vs), step):
        hit = bvh.ray_cast(part.matrix_world @ vs[i].co + d * 1e-4, d, max_dist)
        if hit[0] is not None and (best is None or hit[3] < best):
            best = hit[3]
    if best is None:
        return None
    move = max(0.0, best - gap)
    part.data.transform(Matrix.Translation(d * move))
    part.data.update()
    return move


def build_pieces(pieces, cache_root, mats_json_by_src, name, snap_hull=None):
    """A kit variant: several ready-made parts, each scaled to `size` (longest edge, m), rotated by `rot` and placed at
    `pos` (Blender axes, in the space of the vessel the kit is mounted on), joined into one mesh. A piece with `snap`
    (a direction) is then moved along it until it touches the vessel's hull (`snap_hull` = that hull's FBX), so no
    module floats free of the hull. Only placement of existing geometry; nothing is modelled."""
    objs = []
    templates = {}
    sources = {}
    bvh = hull_bvh(snap_hull) if snap_hull and any(pc.get("snap") for pc in pieces) else None
    for i, pc in enumerate(pieces):
        src = os.path.join(cache_root, pc["src"].replace("/", os.sep))
        if src not in mats_json_by_src:
            mats_json_by_src[src] = P.gltf_materials(src)
        key = (src, tuple(pc.get("parts") or []))
        if key not in templates:   # tiled kits reuse one part hundreds of times: import it once
            # full pass D: every source pack is imported ONCE and parts are copied from it. Importing the same pack
            # again for another part made Blender rename its materials (Material.009 -> Material.021), the glTF
            # material lookup then failed and the part came out flat white without its textures.
            if src not in sources:
                sources[src] = import_parts(src, None)
            picked = [o for o in sources[src] if part_selected(o, pc.get("parts"))]
            if not picked:
                raise RuntimeError("no parts %s in %s" % (pc.get("parts"), src))
            copies = []
            for o in picked:
                cp = o.copy()
                cp.data = o.data.copy()
                bpy.context.scene.collection.objects.link(cp)
                copies.append(cp)
            templates[key] = join(copies, "%s_tpl%d" % (name, len(templates)))
        tpl = templates[key]
        part = tpl.copy()
        part.data = tpl.data.copy()
        part.name = part.data.name = "%s_piece%d" % (name, i)
        bpy.context.scene.collection.objects.link(part)
        rotate(part, pc.get("rot"))
        if pc.get("box"):
            # modular panels: fitted to an exact rectangle (wall / floor tiling); a stretch of a flat ready-made panel
            mn, mx = world_box(part)
            d = mx - mn
            bx = pc["box"]
            part.data.transform(Matrix.Diagonal(Vector((bx[0] / max(d.x, 1e-6), bx[1] / max(d.y, 1e-6), bx[2] / max(d.z, 1e-6), 1.0))))
            part.data.update()
        else:
            apply_scale(part, pc["size"] / max(part.dimensions))
        mn, mx = world_box(part)
        part.data.transform(Matrix.Translation(Vector(pc["pos"]) - (mn + mx) / 2.0))
        part.data.update()
        if pc.get("snap") and bvh is not None:
            moved = snap_onto(part, bvh, pc["snap"])
            mn, mx = world_box(part)
            print("EA_SNAP %s piece%d %s: moved %s -> centre %s" % (name, i, pc["src"].split("/")[1],
                  "%.2f m" % moved if moved is not None else "NOTHING HIT (left in place)", tuple(round(c, 2) for c in (mn + mx) / 2)))
        if pc.get("clip") is not None:
            # full pass D: an end cap trimmed to the outline of the hull section it closes (convex hull of that piece)
            clip_to_hull_of(part, objs[pc["clip"]])
        for box in pc.get("cut") or []:
            # full pass D: an opening (hatch, window) cut through a ready-made shell: boolean difference with a box
            cut_box(part, box, open_shell=bool(pc.get("open_shell", False)))
        objs.append(part)
        if pc.get("mirror_x"):  # the same part again on the other side (X mirrored)
            cp = part.copy()
            cp.data = part.data.copy()
            bpy.context.scene.collection.objects.link(cp)
            cp.data.transform(Matrix.Scale(-1, 4, Vector((1, 0, 0))))
            cp.data.flip_normals()
            cp.data.update()
            objs.append(cp)
    for tpl in templates.values():
        bpy.data.objects.remove(tpl, do_unlink=True)
    for src_objs in sources.values():
        for o in src_objs:
            bpy.data.objects.remove(o, do_unlink=True)
    ob = join(objs, name)
    ob["src_path"] = os.path.join(cache_root, pieces[0]["src"].replace("/", os.sep))
    return ob


def _box_object(name, mn, mx):
    import bmesh
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector(((mn[0] + mx[0]) / 2 + v.co.x * (mx[0] - mn[0]), (mn[1] + mx[1]) / 2 + v.co.y * (mx[1] - mn[1]),
                       (mn[2] + mx[2]) / 2 + v.co.z * (mx[2] - mn[2])))
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def _apply_boolean(part, tool, operation):
    mod = part.modifiers.new("bool", "BOOLEAN")
    mod.operation = operation
    mod.solver = "EXACT"
    mod.object = tool
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = part
    part.select_set(True)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(tool, do_unlink=True)


def cut_box(part, box, open_shell=True):
    """Boolean difference with an axis-aligned box [x0, y0, z0, x1, y1, z1] (Blender axes, vessel space). The ready-made
    shells are open surfaces (no volume), so the solver also leaves 'caps' on the box's own faces; those are removed:
    an opening is a hole, not a box-shaped wall (full pass D: a cap closed the capsule hatch)."""
    import bmesh
    t0 = len(part.data.polygons)
    _apply_boolean(part, _box_object("cut", box[:3], box[3:]), "DIFFERENCE")
    eps = 1e-3
    bm = bmesh.new()
    bm.from_mesh(part.data)
    caps = []
    for f in (bm.faces if open_shell else []):  # a solid panel keeps the reveal faces of its opening
        for axis in range(3):
            for plane in (box[axis], box[axis + 3]):
                if all(abs(v.co[axis] - plane) < eps for v in f.verts) and all(
                        box[a] - eps <= v.co[a] <= box[a + 3] + eps for v in f.verts for a in range(3) if a != axis):
                    caps.append(f)
                    break
            else:
                continue
            break
    bmesh.ops.delete(bm, geom=caps, context="FACES")
    bm.to_mesh(part.data)
    bm.free()
    part.data.update()
    print("EA_CUT %s box %s: %d -> %d faces (%d cap faces removed)" % (part.name, box, t0, len(part.data.polygons), len(caps)))


def clip_to_hull_of(part, other):
    """Boolean intersection with the convex hull of another (already placed) piece."""
    import bmesh
    bm = bmesh.new()
    for v in other.data.vertices:
        bm.verts.new(other.matrix_world @ v.co)
    bmesh.ops.convex_hull(bm, input=bm.verts)
    me = bpy.data.meshes.new("clip")
    bm.to_mesh(me)
    bm.free()
    tool = bpy.data.objects.new("clip", me)
    bpy.context.scene.collection.objects.link(tool)
    t0 = len(part.data.polygons)
    _apply_boolean(part, tool, "INTERSECT")
    print("EA_CLIP %s to the hull of %s: %d -> %d faces" % (part.name, other.name, t0, len(part.data.polygons)))


def world_box(ob):
    """(min, max) world-space corners of a mesh object (Blender axes)."""
    ws = [ob.matrix_world @ v.co for v in ob.data.vertices]
    mn = Vector([min(v[i] for v in ws) for i in range(3)])
    mx = Vector([max(v[i] for v in ws) for i in range(3)])
    return mn, mx


def rotate(ob, deg):
    """Rotate the mesh data in place (degrees about X, Y, Z, Blender axes) so a pack part faces the game's way."""
    if not deg or not any(deg):
        return
    r = Matrix.Rotation(math.radians(deg[0]), 4, "X") @ Matrix.Identity(4)
    r = Matrix.Rotation(math.radians(deg[1]), 4, "Y") @ r
    r = Matrix.Rotation(math.radians(deg[2]), 4, "Z") @ r
    ob.data.transform(r)
    ob.data.update()


def anchor(ob, mode):
    """Place the model like the one it replaces: 'centre' = pivot at bbox centre (props), 'ref_center' = same bbox
    centre as the reference model (whole-vessel parts that sit in the vessel's own space), 'ref_bottom' = same centre
    in X/Y and the same lowest Z (things standing on a floor)."""
    mn, mx = world_box(ob)
    c = (mn + mx) / 2.0
    if mode in ("ref_center", "ref_bottom", "ref_min_y") and REF_BOX is not None:
        rmn, rmx = REF_BOX
        rc = (rmn + rmx) / 2.0
        target = Vector((rc.x, rc.y, rc.z if mode != "ref_bottom" else rmn.z + (mx.z - mn.z) / 2.0))
        if mode == "ref_min_y":  # same docking face: the hull starts where the old one did (the capsule docks at -Y)
            target.y = rmn.y + (mx.y - mn.y) / 2.0
    else:
        target = Vector((0, 0, 0))
    ob.data.transform(Matrix.Translation(target - c))
    ob.location = (0, 0, 0)
    ob.data.update()


def fit_scale(ob, ref_len, mode):
    """Uniform scale factor: 'longest' = longest edge equals the reference's (default), 'box' = the largest uniform
    scale that keeps every axis inside the reference box, 'enclose' = the smallest that covers the reference box."""
    if mode in ("box", "enclose") and REF_BOX is not None:
        rd = REF_BOX[1] - REF_BOX[0]
        mn, mx = world_box(ob)
        d = mx - mn
        ks = [rd[i] / d[i] for i in range(3) if d[i] > 1e-6]
        return min(ks) if mode == "box" else max(ks)
    return ref_len / max(ob.dimensions)


def part_selected(o, parts):
    """The same rules as import_parts: '=Name' exact, 'Name' with Blender duplicates, '!' excludes."""
    def hit(p):
        return (o.name == p[1:]) if p.startswith("=") else (o.name == p or o.name.rsplit(".", 1)[0] == p)
    parts = parts or []
    inc = [p for p in parts if not p.startswith("!")]
    exc = [p[1:] for p in parts if p.startswith("!")]
    return ((not inc) or any(hit(p) for p in inc)) and not any(hit(p) for p in exc)


def import_parts(src, parts):
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=src)
    added = [o for o in bpy.context.scene.objects if o not in before]
    meshes = [o for o in added if o.type == "MESH"]
    bpy.context.view_layer.update()
    # full pass D: the world matrices (parent empties carry scale/offset in some glTF packs) are read while the
    # empties still exist; removing them first lost their scale for every mesh after the first one
    world = {o.name: o.matrix_world.copy() for o in meshes}
    for o in list(added):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    # "=Name" matches that object only; plain "Name" also takes Blender's duplicates "Name.001", "Name.002"...
    # "!Name" / "!=Name" excludes; a list of only exclusions means "everything else".
    def hit(o, p):
        return (o.name == p[1:]) if p.startswith("=") else (o.name == p or o.name.rsplit(".", 1)[0] == p)
    parts = parts or []
    inc = [p for p in parts if not p.startswith("!")]
    exc = [p[1:] for p in parts if p.startswith("!")]
    sel = [o for o in meshes if ((not inc) or any(hit(o, p) for p in inc)) and not any(hit(o, p) for p in exc)]
    for o in meshes:
        if o not in sel:
            bpy.data.objects.remove(o, do_unlink=True)
    if not sel:
        raise RuntimeError("no parts %s in %s" % (parts, src))
    # then apply one object at a time: the glTF importer leaves all imported objects selected and transform_apply
    # works on the whole selection
    for o in sel:
        for s in o.material_slots:
            if s.material:
                MAT_SRC[s.material.name] = src
        for m in list(o.modifiers):
            if m.type == "ARMATURE":
                o.modifiers.remove(m)
    for o in sel:
        o.parent = None
        o.matrix_world = world[o.name]
    bpy.context.view_layer.update()
    for o in sel:
        bpy.ops.object.select_all(action="DESELECT")
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return sel


def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    tm = ob.modifiers.new("tri", "TRIANGULATE")
    bpy.ops.object.modifier_apply(modifier=tm.name)
    ob.name = name
    ob.data.name = name
    return ob


def apply_scale(ob, k):
    ob.scale = (k, k, k)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)


def centre_pivot(ob):
    bb = [Vector(c) for c in ob.bound_box]
    c = sum(bb, Vector()) / 8.0
    ob.data.transform(Matrix.Translation(-c))
    ob.location = (0, 0, 0)


def lod_copy(ob, name, cap):
    """Decimated copy with at most `cap` triangles (None if it would not be smaller)."""
    t0 = P.tri_count(ob)
    cp = ob.copy()
    cp.data = ob.data.copy()
    cp.name = name
    cp.data.name = name
    bpy.context.scene.collection.objects.link(cp)
    if t0 > cap:
        dm = cp.modifiers.new("dec", "DECIMATE")
        dm.ratio = max(0.001, cap / t0)
        dm.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = cp
        bpy.ops.object.modifier_apply(modifier=dm.name)
    return cp


def restyle_base(path, style):
    """Full pass C, owner requirement 3 (one visual language): recolour a copied base map in place.
    'orbitex_light' = active Orbitex equipment: dark neutral surfaces -> light grey panels (detail kept through luminance),
    saturated light lines kept (blue functional lighting). 'derelict' = abandoned: darker, warmer, desaturated grime."""
    import numpy as np
    img, px = P.load_pixels(path)
    rgb = px[..., :3]
    lum = rgb @ np.array([0.299, 0.587, 0.114])
    mx, mn = rgb.max(-1), rgb.min(-1)
    sat = np.where(mx > 1e-4, (mx - mn) / np.maximum(mx, 1e-4), 0)
    out = rgb.copy()
    if style == "orbitex_light":
        neutral = sat < 0.3
        g = np.clip(0.62 + 0.9 * lum, 0, 0.86)
        out[neutral] = np.stack([g, g, g * 1.015], -1)[neutral]
    elif style == "derelict":
        grey = lum[..., None]
        out = (rgb * 0.45 + grey * 0.55) * np.array([0.62, 0.56, 0.48])
    px[..., :3] = np.clip(out, 0, 1)
    P.save_px(px, path, srgb=True)
    bpy.data.images.remove(img)


def convert_materials(fam, cache_root, out_dir, used, mats_json_by_src, size, style=None):
    recs = {}
    for (src, name) in sorted(used):
        info = mats_json_by_src[src].get(name) or mats_json_by_src[src].get(name.split(".")[0])
        rec = dict(name=name, src=os.path.basename(src), base=None, normal=None, metal_smooth=None, occlusion=None,
                   blend=False, color=[1, 1, 1, 1], double_sided=False, metallic=0.0, smoothness=0.5)
        if info:
            rec["blend"], rec["color"], rec["double_sided"] = info["blend"], info["color"], info["double_sided"]
            if rec["blend"] and GLASS_MODE.get(fam) == "opaque":
                # full pass D: a hull's near-clear glass would show the void between hull and cabin lining (and the
                # lining's back faces); on hulls the glazing becomes dark tinted, opaque, glossy panels
                c = rec["color"]
                rec["blend"] = False
                rec["color"] = [c[0] * 0.18 + 0.02, c[1] * 0.18 + 0.03, c[2] * 0.18 + 0.05, 1.0]
                rec["smoothness"] = 0.9
            tag = "%s_%s" % (fam, name)
            if info["base"]:
                rec["base"] = tag + "_BaseMap.png"
                P.copy_as_png(info["base"], os.path.join(out_dir, rec["base"]), size, True)
                if style:
                    restyle_base(os.path.join(out_dir, rec["base"]), style)
            if info["normal"]:
                rec["normal"] = tag + "_Normal.png"
                P.copy_as_png(info["normal"], os.path.join(out_dir, rec["normal"]), size, False)
            if info["arm"]:
                rec["metal_smooth"] = tag + "_MetalSmooth.png"
                rec["occlusion"] = tag + "_Occlusion.png"
                P.pack_arm(info["arm"], os.path.join(out_dir, rec["metal_smooth"]), os.path.join(out_dir, rec["occlusion"]), size)
        recs[(src, name)] = rec
    return recs


GLASS_MODE = {}


def process_family(f, root, cache_root, out_root):
    fam = f["family"]
    GLASS_MODE[fam] = f.get("glass")
    ref_len, ref_name, ref_tris = ref_longest(f["ref_fbx"], fam, root)
    P.reset()
    out_dir = os.path.join(out_root, fam)
    os.makedirs(out_dir, exist_ok=True)
    mats_json_by_src = {}
    variants = []
    for vi, v in enumerate(f["variants"]):
        if "pieces" in v:
            hull = f.get("snap_hull")
            variants.append(build_pieces(v["pieces"], cache_root, mats_json_by_src, "%s_V%d_LOD0" % (fam, vi),
                                         os.path.join(root, hull.replace("/", os.sep)) if hull else None))
            continue
        src = os.path.join(cache_root, v["src"].replace("/", os.sep))
        if src not in mats_json_by_src:
            mats_json_by_src[src] = P.gltf_materials(src)
        parts = import_parts(src, v.get("parts"))
        ob = join(parts, "%s_V%d_LOD0" % (fam, vi))
        ob["src_path"] = src
        rotate(ob, v.get("rot", f.get("rot")))
        variants.append(ob)
    fit = f.get("fit", "longest")
    if fit == "kit":  # pieces are already placed in the vessel's space: no fit, no re-anchoring
        f = dict(f, size_factor=1.0, max_variant_ratio=1e9, anchor="none")
    k = 1.0 if fit == "kit" else fit_scale(variants[0], ref_len, fit)
    k *= f.get("size_factor", 1.0)
    ratio = f.get("max_variant_ratio", 1.6)
    for vi, ob in enumerate(variants):
        if fit != "kit":
            apply_scale(ob, k if vi == 0 or fit == "longest" else fit_scale(ob, ref_len, fit) * f.get("size_factor", 1.0))
            cur = max(ob.dimensions)
            if cur > ratio * ref_len:  # a much longer sibling part must not dwarf the model it replaces
                apply_scale(ob, ratio * ref_len / cur)
            anchor(ob, f.get("anchor", "centre"))
        bpy.context.view_layer.objects.active = ob
        ob.select_set(True)
        bpy.ops.object.material_slot_remove_unused()
        print("EA_VARIANT %s dims %.3f %.3f %.3f" % (ob.name, ob.dimensions.x, ob.dimensions.y, ob.dimensions.z))

    caps = f.get("lod_tris", [1500, 600, 220])
    objs, meta_objs, used = [], [], set()
    for vi, ob in enumerate(variants):
        src = ob["src_path"]
        base_tris = P.tri_count(ob)
        chain, last = [], None
        for li, cap in enumerate(caps):
            name = "%s_V%d_LOD%d" % (fam, vi, li)
            cp = ob if li == 0 else lod_copy(ob, name, min(cap, base_tris))
            if li == 0 and base_tris > cap:
                dm = ob.modifiers.new("dec", "DECIMATE")
                dm.ratio = max(0.001, cap / base_tris)
                dm.use_collapse_triangulate = True
                bpy.context.view_layer.objects.active = ob
                bpy.ops.object.modifier_apply(modifier=dm.name)
            t = P.tri_count(cp)
            if last is not None and t >= last * 0.9:  # no real reduction: no LOD
                if cp is not ob:
                    bpy.data.objects.remove(cp, do_unlink=True)
                continue
            last = t
            names = [s.material.name for s in cp.material_slots if s.material]
            for n in names:
                used.add((MAT_SRC.get(n, src), n))
            objs.append(cp)
            meta_objs.append(dict(name=cp.name, variant=vi, lod=li, triangles=t, materials=names, part=f["variants"][vi].get("parts")))
    recs = convert_materials(fam, cache_root, out_dir, used, mats_json_by_src, f.get("tex_size", 512), f.get("style"))
    # side-file material list in a stable order; objects reference by name
    mats_out = [recs[k2] for k2 in sorted(recs)]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    fbx = os.path.join(out_dir, fam + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=fbx, use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, mesh_smooth_type="OFF",
        use_mesh_modifiers=True, use_tspace=False, use_triangles=True, use_custom_props=False, add_leaf_bones=False,
        bake_anim=False, path_mode="STRIP", embed_textures=False)
    dims0 = variants[0].dimensions
    meta = dict(id=f["id"], family=fam, label=f.get("label", fam), hide_from_inside=bool(f.get("hide_from_inside", False)),
                extra=bool(f.get("extra", False)), role=f["role"], source_id=f["source_id"], source_title=f.get("source_title", ""),
                fbx=fam + ".fbx", ref_model=ref_name, ref_longest_m=round(ref_len, 4), ref_triangles=ref_tris, scale_k=round(k, 5),
                v0_size_unity_xyz=[round(dims0.x, 4), round(dims0.z, 4), round(dims0.y, 4)], tex_size=f.get("tex_size", 512),
                objects=meta_objs, materials=mats_out,
                # full pass D: vessel geometry the game must follow (capsule hatch / docking face of this hull)
                dock_face_x=float(f.get("dock_face_x", 0.0)), hull_side_x=float(f.get("hull_side_x", 0.0)),
                collider=bool(f.get("collider", False)))
    with open(os.path.join(out_dir, fam + ".fam.json"), "w", encoding="utf-8") as fh:
        json.dump(meta, fh, indent=1)
    print("EA_FAMILY %s ref=%.3fm(%d tris) scale=%.4f variants=%d objects=%d mats=%d lod0tris=%s" % (
        fam, ref_len, ref_tris, k, len(variants), len(objs), len(mats_out), [m["triangles"] for m in meta_objs if m["lod"] == 0]))


def main():
    a = cli()
    spec = json.load(open(a["items"], "r", encoding="utf-8-sig"))
    root = a["root"] or os.getcwd()
    out_root = os.path.join(root, spec["out"].replace("/", os.sep))
    only = set(a["only"].split(",")) if a["only"] else None
    for f in spec["families"]:
        if only and f["family"] not in only:
            continue
        process_family(f, root, P.CACHE, out_root)


if __name__ == "__main__":
    main()
