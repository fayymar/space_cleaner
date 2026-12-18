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
    return max(best.dimensions), best.name, P.tri_count(best)


def import_parts(src, parts):
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=src)
    added = [o for o in bpy.context.scene.objects if o not in before]
    meshes = [o for o in added if o.type == "MESH"]
    for o in list(added):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    # "=Name" matches that object only; plain "Name" also takes Blender's duplicates "Name.001", "Name.002"...
    sel = [o for o in meshes if (not parts) or any(
        (o.name == p[1:]) if p.startswith("=") else (o.name == p or o.name.rsplit(".", 1)[0] == p) for p in parts)]
    for o in meshes:
        if o not in sel:
            bpy.data.objects.remove(o, do_unlink=True)
    if not sel:
        raise RuntimeError("no parts %s in %s" % (parts, src))
    for o in sel:
        for m in list(o.modifiers):
            if m.type == "ARMATURE":
                o.modifiers.remove(m)
        mw = o.matrix_world.copy()  # keep the world transform (parent empties carry scale/offset in some glTF packs)
        o.parent = None
        o.matrix_world = mw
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


def convert_materials(fam, cache_root, out_dir, used, mats_json_by_src, size):
    recs = {}
    for (src, name) in sorted(used):
        info = mats_json_by_src[src].get(name) or mats_json_by_src[src].get(name.split(".")[0])
        rec = dict(name=name, src=os.path.basename(src), base=None, normal=None, metal_smooth=None, occlusion=None,
                   blend=False, color=[1, 1, 1, 1], double_sided=False, metallic=0.0, smoothness=0.5)
        if info:
            rec["blend"], rec["color"], rec["double_sided"] = info["blend"], info["color"], info["double_sided"]
            tag = "%s_%s" % (fam, name)
            if info["base"]:
                rec["base"] = tag + "_BaseMap.png"
                P.copy_as_png(info["base"], os.path.join(out_dir, rec["base"]), size, True)
            if info["normal"]:
                rec["normal"] = tag + "_Normal.png"
                P.copy_as_png(info["normal"], os.path.join(out_dir, rec["normal"]), size, False)
            if info["arm"]:
                rec["metal_smooth"] = tag + "_MetalSmooth.png"
                rec["occlusion"] = tag + "_Occlusion.png"
                P.pack_arm(info["arm"], os.path.join(out_dir, rec["metal_smooth"]), os.path.join(out_dir, rec["occlusion"]), size)
        recs[(src, name)] = rec
    return recs


def process_family(f, root, cache_root, out_root):
    fam = f["family"]
    ref_len, ref_name, ref_tris = ref_longest(f["ref_fbx"], fam, root)
    P.reset()
    out_dir = os.path.join(out_root, fam)
    os.makedirs(out_dir, exist_ok=True)
    mats_json_by_src = {}
    variants = []
    for vi, v in enumerate(f["variants"]):
        src = os.path.join(cache_root, v["src"].replace("/", os.sep))
        if src not in mats_json_by_src:
            mats_json_by_src[src] = P.gltf_materials(src)
        parts = import_parts(src, v.get("parts"))
        ob = join(parts, "%s_V%d_LOD0" % (fam, vi))
        ob["src_path"] = src
        variants.append(ob)
    k = ref_len / max(variants[0].dimensions)
    k *= f.get("size_factor", 1.0)
    ratio = f.get("max_variant_ratio", 1.6)
    for ob in variants:
        apply_scale(ob, k)
        cur = max(ob.dimensions)
        if cur > ratio * ref_len:  # a much longer sibling part must not dwarf the model it replaces
            apply_scale(ob, ratio * ref_len / cur)
        centre_pivot(ob)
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
                used.add((src, n))
            objs.append(cp)
            meta_objs.append(dict(name=cp.name, variant=vi, lod=li, triangles=t, materials=names, part=f["variants"][vi].get("parts")))
    recs = convert_materials(fam, cache_root, out_dir, used, mats_json_by_src, f.get("tex_size", 512))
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
    meta = dict(id=f["id"], family=fam, role=f["role"], source_id=f["source_id"], source_title=f.get("source_title", ""),
                fbx=fam + ".fbx", ref_model=ref_name, ref_longest_m=round(ref_len, 4), ref_triangles=ref_tris, scale_k=round(k, 5),
                v0_size_unity_xyz=[round(dims0.x, 4), round(dims0.z, 4), round(dims0.y, 4)], tex_size=f.get("tex_size", 512),
                objects=meta_objs, materials=mats_out)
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
