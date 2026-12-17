"""External Assets First: Blender headless preparation of downloaded models/materials for Unity URP Lit.

blender -b --factory-startup --python Tools/ExternalAssets/ea_prepare.py -- --items Tools/ExternalAssets/pilot_items.json

For each item: import glTF/GLB, join, normalise scale/pivot/orientation (1 unit = 1 m, Unity Y up), triangulate,
decimate to the tri budget, export FBX, repack textures for URP Lit:
  *_BaseMap.png      sRGB colour
  *_Normal.png       OpenGL (Y+) normal, as Unity expects
  *_MetalSmooth.png  R = metallic, A = 1 - roughness (URP "Metallic R / Smoothness A")
  *_Occlusion.png    grey AO (linear)
and a `<slug>.ea.json` side file that the Unity-side builder (ExternalAssetBuilder) reads. Nothing downloaded is executed.
"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

CACHE = os.path.join(os.environ["LOCALAPPDATA"], "SpaceCleaner", "ExternalAssets", "raw")


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    d = {"items": None, "out": None, "only": None}
    for i, v in enumerate(a):
        if v in ("--items", "--out", "--only") and i + 1 < len(a):
            d[v[2:]] = a[i + 1]
    return d


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def load_pixels(path):
    img = bpy.data.images.load(path, check_existing=False)
    img.colorspace_settings.name = "Non-Color"
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    return img, px.reshape(h, w, 4)


def resize_px(px, size):
    h, w = px.shape[:2]
    if max(w, h) <= size:
        return px
    f = int(math.ceil(max(w, h) / size))
    hh, ww = (h // f) * f, (w // f) * f
    return px[:hh, :ww].reshape(hh // f, f, ww // f, f, 4).mean(axis=(1, 3))


def save_px(px, path, srgb=False):
    h, w = px.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(np.clip(px, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def copy_as_png(src, dst, size, srgb):
    img, px = load_pixels(src)
    px = resize_px(px, size)
    if srgb:  # re-tag as sRGB so the raw bytes are preserved unchanged
        pass
    save_px(px, dst, srgb=srgb)
    bpy.data.images.remove(img)


def pack_arm(arm_path, dst_ms, dst_ao, size):
    """glTF/PolyHaven ARM: R=AO, G=roughness, B=metallic -> MetalSmooth (R metal, A smooth) + Occlusion."""
    img, px = load_pixels(arm_path)
    px = resize_px(px, size)
    ao, rough, metal = px[..., 0], px[..., 1], px[..., 2]
    ms = np.zeros_like(px)
    ms[..., 0] = metal
    ms[..., 1] = metal
    ms[..., 2] = metal
    ms[..., 3] = 1.0 - rough
    oc = np.stack([ao, ao, ao, np.ones_like(ao)], axis=-1)
    save_px(ms, dst_ms)
    save_px(oc, dst_ao)
    bpy.data.images.remove(img)


def gltf_materials(gltf_path):
    with open(gltf_path, "r", encoding="utf-8") as f:
        g = json.load(f)
    base = os.path.dirname(gltf_path)

    def uri(tex):
        if tex is None:
            return None
        return os.path.join(base, g["images"][g["textures"][tex["index"]]["source"]]["uri"].replace("/", os.sep))

    out = {}
    for m in g.get("materials", []):
        pbr = m.get("pbrMetallicRoughness", {})
        out[m["name"]] = dict(
            base=uri(pbr.get("baseColorTexture")), normal=uri(m.get("normalTexture")),
            arm=uri(pbr.get("metallicRoughnessTexture")), blend=m.get("alphaMode") == "BLEND",
            color=pbr.get("baseColorFactor", [1, 1, 1, 1]), double_sided=bool(m.get("doubleSided")),
            metallic=pbr.get("metallicFactor", 1.0), roughness=pbr.get("roughnessFactor", 1.0))
    return out


def blender_basecolor(mat):
    """For GLB (NASA): first Image Texture feeding Base Color, saved to a temp png path later."""
    if not mat.use_nodes:
        return None
    for n in mat.node_tree.nodes:
        if n.type == "BSDF_PRINCIPLED":
            s = n.inputs["Base Color"]
            if s.is_linked and s.links[0].from_node.type == "TEX_IMAGE":
                return s.links[0].from_node.image
    return None


def process_model(it, out_root):
    reset()
    slug = it["slug"]
    src = os.path.join(CACHE, it["src"].replace("/", os.sep))
    if src.lower().endswith(".gltf"):
        mats_json = gltf_materials(src)
    else:
        mats_json = {}
    bpy.ops.import_scene.gltf(filepath=src)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    # drop everything that is not a plain static mesh (armature, empties, cameras)
    for o in list(bpy.context.scene.objects):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    for o in meshes:
        for m in list(o.modifiers):
            if m.type == "ARMATURE":
                o.modifiers.remove(m)
        o.parent = None
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    for o in meshes:  # apply world transform, hide glass / transmission parts only by marking, not deleting
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(meshes) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = slug
    # triangulate
    tm = ob.modifiers.new("tri", "TRIANGULATE")
    bpy.ops.object.modifier_apply(modifier=tm.name)
    # scale to target (longest dimension, metres) if requested, else keep native metres
    dims = ob.dimensions
    if it.get("longest_m"):
        k = it["longest_m"] / max(dims)
        ob.scale = (k, k, k)
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    # decimate to the triangle budget
    tris0 = tri_count(ob)
    budget = it.get("tri_budget", 8000)
    if tris0 > budget:
        dm = ob.modifiers.new("dec", "DECIMATE")
        dm.ratio = budget / tris0
        dm.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=dm.name)
    tris = tri_count(ob)
    bpy.ops.object.material_slot_remove_unused()  # FBX drops unused slots; keep the side file in the same order
    # pivot: bottom-centre for props, centre for debris
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
    mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
    c = (mn + mx) / 2
    pivot = Vector((c.x, c.y, mn.z if it.get("pivot", "bottom") == "bottom" else c.z))
    ob.data.transform(__import__("mathutils").Matrix.Translation(-pivot))
    ob.location = (0, 0, 0)
    dims = ob.dimensions.copy()

    # textures
    odir = os.path.join(out_root, slug)
    os.makedirs(odir, exist_ok=True)
    tex_size = it.get("tex_size", 1024)
    mats_out = []
    srcdir = os.path.dirname(src)
    for slot in ob.material_slots:
        m = slot.material
        name = m.name
        info = mats_json.get(name) or mats_json.get(name.split(".")[0])
        rec = dict(name=name, base=None, normal=None, metal_smooth=None, occlusion=None, blend=False,
                   color=[1, 1, 1, 1], double_sided=False, metallic=0.0, smoothness=0.5)
        if info:
            rec["blend"], rec["color"], rec["double_sided"] = info["blend"], info["color"], info["double_sided"]
            if info["base"]:
                rec["base"] = "%s_%s_BaseMap.png" % (slug, name)
                copy_as_png(info["base"], os.path.join(odir, rec["base"]), tex_size, True)
            if info["normal"]:
                rec["normal"] = "%s_%s_Normal.png" % (slug, name)
                copy_as_png(info["normal"], os.path.join(odir, rec["normal"]), tex_size, False)
            if info["arm"]:
                rec["metal_smooth"] = "%s_%s_MetalSmooth.png" % (slug, name)
                rec["occlusion"] = "%s_%s_Occlusion.png" % (slug, name)
                pack_arm(info["arm"], os.path.join(odir, rec["metal_smooth"]), os.path.join(odir, rec["occlusion"]), tex_size)
        else:
            img = blender_basecolor(m)
            if img is not None:
                rec["base"] = "%s_%s_BaseMap.png" % (slug, name)
                img.colorspace_settings.name = "Non-Color"
                w, h = img.size
                px = np.empty(w * h * 4, dtype=np.float32)
                img.pixels.foreach_get(px)
                save_px(resize_px(px.reshape(h, w, 4), tex_size), os.path.join(odir, rec["base"]), srgb=True)
            bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None) if m.use_nodes else None
            if bsdf is not None:
                if img is None and not bsdf.inputs["Base Color"].is_linked:
                    rec["color"] = [float(v) for v in bsdf.inputs["Base Color"].default_value]
                rec["metallic"] = float(bsdf.inputs["Metallic"].default_value)
                rec["smoothness"] = 1.0 - float(bsdf.inputs["Roughness"].default_value)
        mats_out.append(rec)

    # FBX
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    fbx = os.path.join(odir, slug + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=fbx, use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, mesh_smooth_type="OFF",
        use_mesh_modifiers=True, use_tspace=False, use_triangles=True, use_custom_props=False, add_leaf_bones=False,
        bake_anim=False, path_mode="STRIP", embed_textures=False)
    meta = dict(id=it["id"], slug=slug, fbx=slug + ".fbx", triangles=tris, triangles_source=tris0,
                size_xyz_blender=[round(dims.x, 4), round(dims.y, 4), round(dims.z, 4)],
                size_unity_xyz=[round(dims.x, 4), round(dims.z, 4), round(dims.y, 4)],
                pivot=it.get("pivot", "bottom"), materials=mats_out)
    with open(os.path.join(odir, slug + ".ea.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=1)
    print("EA_MODEL %s tris %d (from %d) size_unity %s mats %d" % (slug, tris, tris0, meta["size_unity_xyz"], len(mats_out)))
    return meta


def process_material(it, out_root):
    reset()
    slug = it["slug"]
    src = os.path.join(CACHE, "polyhaven", slug)
    odir = os.path.join(out_root, "Materials", slug)
    os.makedirs(odir, exist_ok=True)
    size = it.get("tex_size", 1024)
    f = lambda k: os.path.join(src, "%s_%s_2k.jpg" % (slug, k))
    rec = dict(id=it["id"], slug=slug, kind="material", name=slug,
               base=slug + "_BaseMap.png", normal=slug + "_Normal.png",
               metal_smooth=slug + "_MetalSmooth.png", occlusion=slug + "_Occlusion.png", tiling=it.get("tiling", 1.0))
    copy_as_png(f("diff"), os.path.join(odir, rec["base"]), size, True)
    copy_as_png(f("nor_gl"), os.path.join(odir, rec["normal"]), size, False)
    pack_arm(f("arm"), os.path.join(odir, rec["metal_smooth"]), os.path.join(odir, rec["occlusion"]), size)
    with open(os.path.join(odir, slug + ".ea.json"), "w", encoding="utf-8") as fh:
        json.dump(rec, fh, indent=1)
    print("EA_MATERIAL %s %dpx" % (slug, size))
    return rec


def main():
    a = args()
    with open(a["items"], "r", encoding="utf-8") as f:
        spec = json.load(f)
    out_root = a["out"] or os.path.abspath(spec["out"])
    only = set(a["only"].split(",")) if a["only"] else None
    for it in spec["items"]:
        if only and it["slug"] not in only:
            continue
        if it["kind"] == "model":
            process_model(it, out_root)
        else:
            process_material(it, out_root)


if __name__ == "__main__":
    main()


