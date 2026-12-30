"""
V2.4 approved multi-part models (ThirdParty/ApprovedAssets/V24/Models) -> committed art-library families.

Companion of build_v24_models.py for sources that hold several objects and materials (door leaves, wall modules, pipes, junk pieces).
Every texture family gets ONE atlas made of the author's own maps (one tile per source material, constants become flat tiles), so a
piece costs one draw call in the game. Geometry and maps stay the author's; only placement, scale, LODs and packing are ours.

Run:  blender -b --python Tools/V2/build_v24_parts.py -- <Pack> [<Pack> ...]      (SC_ART_OUT=<dir> writes a draft elsewhere)
"""
import json
import math
import os
import re
import struct
import sys
import tempfile

import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "ThirdParty", "ApprovedAssets", "V24", "Models")
ART = os.environ.get("SC_ART_OUT") or os.path.join(ROOT, "Assets", "SpaceCleaner", "Art")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from v24_parts_specs import PACKS  # noqa: E402


# ---------------------------------------------------------------- source

def load_json(path):
    """glTF json and one bpy image per glTF image."""
    raw = open(path, "rb").read()
    base = os.path.dirname(path)
    blob = None
    if path.endswith(".glb"):
        n = struct.unpack_from("<I", raw, 12)[0]
        j = json.loads(raw[20:20 + n])
        blob = raw[20 + n + 8:]
    else:
        j = json.loads(raw)
    images = []
    for i, im in enumerate(j.get("images", [])):
        if "uri" in im:
            p = os.path.join(base, im["uri"])
        else:
            v = j["bufferViews"][im["bufferView"]]
            o = v.get("byteOffset", 0)
            p = os.path.join(tempfile.mkdtemp(), "img%d%s" % (i, ".jpg" if "jpeg" in im.get("mimeType", "") else ".png"))
            open(p, "wb").write(blob[o:o + v["byteLength"]])
        images.append(p)
    return j, images


_cache = {}


def pixels(path, size):
    """Raw 0..1 values, resized to size x size, bottom row first (Blender's order)."""
    if (path, size) not in _cache:
        img = bpy.data.images.load(path)
        img.colorspace_settings.name = "Non-Color"
        img.alpha_mode = "CHANNEL_PACKED"
        if tuple(img.size) != (size, size):
            img.scale(size, size)
        a = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        bpy.data.images.remove(img)
        _cache[(path, size)] = a.reshape(size, size, 4)
    return _cache[(path, size)]


def linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((np.maximum(c, 0) + 0.055) / 1.055) ** 2.4)


def srgb(c):
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1.0 / 2.4) - 0.055)


def tile_maps(j, images, mat, size, spec):
    """base (sRGB), normal, metallic, smoothness, occlusion, emission (sRGB) of one glTF material."""
    p = mat.get("pbrMetallicRoughness", {})
    one = np.ones((size, size, 3), dtype=np.float32)

    def tex(ref):
        return pixels(images[j["textures"][ref["index"]]["source"]], size) if ref else None

    def tinted(ref, factor):
        t, f = tex(ref), np.array(factor[:3], dtype=np.float32)
        if t is None:
            return srgb(one * f)
        return t[..., :3] if np.allclose(f, 1.0) else srgb(linear(t[..., :3]) * f)

    base = tinted(p.get("baseColorTexture"), p.get("baseColorFactor", [1, 1, 1, 1]))
    mr = tex(p.get("metallicRoughnessTexture"))
    metal = one[..., 0] * p.get("metallicFactor", 1.0) * (mr[..., 2] if mr is not None else 1.0)
    rough = one[..., 0] * p.get("roughnessFactor", 1.0) * (mr[..., 1] if mr is not None else 1.0)
    n = tex(mat.get("normalTexture"))
    normal = n[..., :3] if n is not None else one * np.array([0.5, 0.5, 1.0], dtype=np.float32)
    o = tex(mat.get("occlusionTexture"))
    occ = o[..., 0] if o is not None else one[..., 0]
    e = mat.get("emissiveFactor", [0, 0, 0])
    emission = tinted(mat.get("emissiveTexture"), e) if max(e) > 0 else one * 0.0
    if "lamp" in spec and mat.get("emissiveTexture"):  # the source ships with its lamp off
        emission = tinted(mat["emissiveTexture"], spec["lamp"])
    if mat["name"] in spec.get("emit", {}):
        emission = base * spec["emit"][mat["name"]]
    emission = emission * spec.get("emission", 1.0)
    if "tint" in spec:
        base = srgb(linear(base) * np.array(spec["tint"], dtype=np.float32))
    if "glow" in spec:  # sources that paint their lamps into the base colour: saturated blue becomes emission
        r, b = base[..., 0], base[..., 2]
        m = np.clip((b - r - 0.30) / 0.25, 0.0, 1.0)
        m = np.maximum(m, np.clip((b - 0.80) / 0.12, 0.0, 1.0) * np.clip((b - r - 0.08) / 0.10, 0.0, 1.0))
        emission = np.maximum(emission, base * m[..., None] * spec["glow"])
    if "hue" in spec:  # emission hue replaced (keeps the brightness), e.g. a red terminal in the ship's blue
        lum = emission.max(axis=2, keepdims=True)
        emission = lum * np.array(spec["hue"], dtype=np.float32)
    return base, normal, metal, 1.0 - rough, occ, emission


def save(a, name, alpha=False):
    h, w = a.shape[:2]
    out = np.ones((h, w, 4), dtype=np.float32)
    out[..., :a.shape[2]] = np.clip(a, 0.0, 1.0)
    img = bpy.data.images.new(name, w, h, alpha=alpha, float_buffer=False, is_data=True)
    img.alpha_mode = "CHANNEL_PACKED" if alpha else "NONE"
    img.pixels.foreach_set(out.ravel())
    img.file_format = "PNG"
    d = os.path.join(ART, "Textures", "Hero")
    os.makedirs(d, exist_ok=True)
    img.filepath_raw = os.path.join(d, name + ".png")
    img.save()
    bpy.data.images.remove(img)


def build_atlas(name, j, images, mats, spec):
    """Packs the used materials; returns {material name: (u0, v0, scale)} in atlas UV."""
    tile = spec.get("tile", 1024)
    textured = [m for m in mats if any(k in m or k in m.get("pbrMetallicRoughness", {}) for k in
                                       ("baseColorTexture", "metallicRoughnessTexture", "normalTexture", "emissiveTexture"))]
    flat = [m for m in mats if m not in textured]
    cells = len(textured) + (1 if flat else 0)
    cols = 1 if cells == 1 else 2 if cells <= 4 else 4
    rows = 1 if cells == 1 else max(1, 2 ** math.ceil(math.log2(math.ceil(cells / cols))))
    w, h = cols * tile, rows * tile
    maps = [np.zeros((h, w, 3), np.float32), np.ones((h, w, 3), np.float32) * np.array([0.5, 0.5, 1.0], np.float32),
            np.zeros((h, w), np.float32), np.zeros((h, w), np.float32), np.ones((h, w), np.float32), np.zeros((h, w, 3), np.float32)]
    place = {}
    jobs = [(m, (i % cols) * tile, (i // cols) * tile, tile) for i, m in enumerate(textured)]
    if flat:
        i, sub = len(textured), tile // 4
        jobs += [(m, (i % cols) * tile + (k % 4) * sub, (i // cols) * tile + (k // 4) * sub, sub) for k, m in enumerate(flat)]
    for m, x, y, s in jobs:
        for dst, t in zip(maps, tile_maps(j, images, m, s, spec)):
            dst[y:y + s, x:x + s] = t
        pad = 0.5 if s == w == h else 4.0
        place[m["name"]] = ((x + pad) / w, (y + pad) / h, (s - 2 * pad) / w, (s - 2 * pad) / h, m in flat)
    base, normal, metal, smooth, occ, em = maps
    # field pieces: metal without reflections around it reads black, large glowing plates read white
    metal, em = metal * spec.get("metal_scale", 1.0), em * spec.get("emission_scale", 1.0)
    save(base, name + "_BaseColor")
    save(normal, name + "_Normal")
    save(np.dstack([metal, metal, metal, smooth]), name + "_MetallicSmoothness", alpha=True)
    if occ.min() < 0.999:
        save(np.repeat(occ[..., None], 3, axis=2), name + "_Occlusion")
    if em.max() > 0.004:
        save(em, name + "_Emission")
    print("V24_ATLAS", name, w, "x", h, "tiles", len(textured), "flat", len(flat), "emission max", round(float(em.max()), 2), "metal mean", round(float(metal.mean()), 2))
    return place


# ---------------------------------------------------------------- geometry

def uv_array(mesh, layer):
    a = np.empty(len(mesh.loops) * 2, dtype=np.float32)
    mesh.uv_layers[layer].data.foreach_get("uv", a)
    return a.reshape(-1, 2)


def piece(ob, by_name, place, dg):
    """Evaluated world-space copy of an object with its UVs moved into the atlas."""
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    me.transform(ob.matrix_world)
    if ob.matrix_world.determinant() < 0:
        me.flip_normals()
    src = np.zeros((len(me.loops), 2), np.float32)
    layers = [uv_array(me, i) for i in range(len(me.uv_layers))]
    names = [re.sub(r"\.\d+$", "", m.name) if m.name not in by_name else m.name for m in me.materials]
    loop_mat = np.zeros(len(me.loops), np.int32)
    for p in me.polygons:
        loop_mat[p.loop_start:p.loop_start + p.loop_total] = p.material_index
    face = np.zeros(len(me.loops), np.int32)
    for p in me.polygons:
        face[p.loop_start:p.loop_start + p.loop_total] = p.index
    for mi, name in enumerate(names):
        sel = loop_mat == mi
        if not sel.any():
            continue
        m = by_name[name]
        refs = [m.get("pbrMetallicRoughness", {}).get("baseColorTexture"), m.get("emissiveTexture"), m.get("normalTexture"),
                m.get("pbrMetallicRoughness", {}).get("metallicRoughnessTexture")]
        used = [r for r in refs if r]
        x0, y0, sx, sy, flat = place[name]
        if flat or not used or not layers:
            src[sel] = (x0 + sx * 0.5, y0 + sy * 0.5)
            continue
        uv = layers[min(used[0].get("texCoord", 0), len(layers) - 1)][sel].copy()
        for r in used[1:]:
            d = np.abs(layers[min(r.get("texCoord", 0), len(layers) - 1)][sel] - uv).max()
            if d > 0.002:
                print("V24_UVDIFF", ob.name, name, "texCoord", r.get("texCoord", 0), "differs by", round(float(d), 3))
        t = used[0].get("extensions", {}).get("KHR_texture_transform")
        if t:
            s, off = t.get("scale", [1, 1]), t.get("offset", [0, 0])
            uv = np.stack([uv[:, 0] * s[0] + off[0], 1.0 - ((1.0 - uv[:, 1]) * s[1] + off[1])], axis=1)
        # whole-face shift into 0..1 (repeat wrap in the source)
        f = face[sel]
        lo = np.full((len(me.polygons), 2), np.inf, np.float32)
        np.minimum.at(lo, f, uv)
        uv -= np.floor(lo[f] + 1e-4)
        over = float((uv > 1.01).mean())
        if over > 0:
            print("V24_TILED", ob.name, name, "share of corners beyond the tile", round(over, 3), "max", round(float(uv.max()), 2))
        uv = np.clip(uv, 0.0, 1.0)
        src[sel] = uv * (sx, sy) + (x0, y0)
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    for c in list(me.color_attributes):
        me.color_attributes.remove(c)
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", src.ravel())
    me.materials.clear()
    for p in me.polygons:
        p.material_index = 0
    return me


def match(ob, pats):
    return any(re.search(p, ob.name) for p in pats)


def bounds(me):
    a = np.empty(len(me.vertices) * 3, dtype=np.float32)
    me.vertices.foreach_get("co", a)
    a = a.reshape(-1, 3)
    return a.min(axis=0), a.max(axis=0)


def tris(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)


def snapshot(ob, tex, name, radius):
    """Orthographic front view (from -Y) of the unlit base colour, as a normalised grey picture in Resources/V24."""
    s = bpy.context.scene
    s.render.engine = "BLENDER_EEVEE"
    s.render.resolution_x = s.render.resolution_y = 512
    s.view_settings.view_transform = "Standard"
    m = bpy.data.materials.new("snap")
    m.use_nodes = True
    n, l = m.node_tree.nodes, m.node_tree.links
    n.clear()
    t, e, o = n.new("ShaderNodeTexImage"), n.new("ShaderNodeEmission"), n.new("ShaderNodeOutputMaterial")
    t.image = bpy.data.images.load(os.path.join(ART, "Textures", "Hero", tex + "_BaseColor.png"))
    l.new(t.outputs[0], e.inputs[0])
    l.new(e.outputs[0], o.inputs[0])
    ob.data.materials.clear()
    ob.data.materials.append(m)
    cam = bpy.data.objects.new("snap", bpy.data.cameras.new("snap"))
    s.collection.objects.link(cam)
    cam.location, cam.rotation_euler = (0.0, -5.0, 0.0), (math.radians(90.0), 0.0, 0.0)
    cam.data.type, cam.data.ortho_scale = "ORTHO", radius * 2.0
    s.camera = cam
    others = [x for x in bpy.data.objects if x.type == "MESH" and x != ob]
    hidden = [x.hide_render for x in others]
    for x in others:
        x.hide_render = True
    out = os.path.join(os.path.dirname(ART) if not os.environ.get("SC_ART_OUT") else ART, "Resources", "V24")
    os.makedirs(out, exist_ok=True)
    s.render.filepath = os.path.join(out, name + ".png")
    bpy.ops.render.render(write_still=True)
    for x, h in zip(others, hidden):
        x.hide_render = h
    img = bpy.data.images.load(s.render.filepath)
    img.colorspace_settings.name = "Non-Color"
    a = np.empty(512 * 512 * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    g = a.reshape(512, 512, 4)[..., :3].max(axis=2)
    g = np.clip((g - np.percentile(g, 5)) / (np.percentile(g, 99.5) - np.percentile(g, 5)), 0.0, 1.0) * 0.8 + 0.2
    out_px = np.ones((512, 512, 4), np.float32)
    out_px[..., :3] = g[..., None]
    img.pixels.foreach_set(out_px.ravel())
    img.file_format = "PNG"
    img.save()
    ys = [v.co.y for v in ob.data.vertices if math.hypot(v.co.x, v.co.z) < radius * 0.6]
    print("V24_SNAPSHOT", name, "face y (unity z)", round(min(ys), 3), round(max(ys), 3))
    ob.data.materials.clear()
    bpy.data.objects.remove(cam)


def weld(ob, angle):
    """
    Sources split into separate triangles along every UV seam: joins the corners that share a place, so that the LOD pass cannot tear the
    surface open there (black holes in the crate, fayymar's report of 30.12.2026). Edges sharper than the angle stay hard.
    """
    import bmesh
    me = ob.data
    if me.has_custom_normals:
        with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob]):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges)
    print("V24_WELD open edges left", sum(e.is_boundary for e in bm.edges))
    bm.to_mesh(me)
    bm.free()
    harden(me, angle)


def harden(me, angle):
    me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), dtype=bool))
    me.set_sharp_from_angle(angle=math.radians(angle))


def build(name):
    pack = PACKS[name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    path = os.path.join(SRC, *pack["src"].split("/"))
    bpy.ops.import_scene.gltf(filepath=path)
    j, images = load_json(path)
    for i, m in enumerate(j["materials"]):
        m.setdefault("name", "Material_%d" % i)
    by_name = {m["name"]: m for m in j["materials"]}
    assert len(by_name) == len(j["materials"])
    bpy.context.scene.frame_set(pack.get("frame", 1))
    dg = bpy.context.evaluated_depsgraph_get()
    sources = [o for o in bpy.data.objects if o.type == "MESH" and o.data.materials]

    used = []
    for fam in pack["families"].values():
        for v in fam["variants"]:
            for o in sources:
                if match(o, v["objs"]) and not match(o, v.get("skip", [])):
                    used += [m.name if m.name in by_name else re.sub(r"\.\d+$", "", m.name) for m in o.data.materials]
    mats = [m for m in j["materials"] if m["name"] in used]
    place = build_atlas(pack["tex"], j, images, mats, pack)

    k0, yaw = pack.get("scale", 1.0), Matrix.Rotation(math.radians(pack.get("yaw", 0.0)), 4, "Z")
    if "axes" in pack:  # full rotation, XYZ degrees, applied before the yaw
        ax = [math.radians(a) for a in pack["axes"]]
        yaw = yaw @ Matrix.Rotation(ax[2], 4, "Z") @ Matrix.Rotation(ax[1], 4, "Y") @ Matrix.Rotation(ax[0], 4, "X")
    for fam_name, fam in pack["families"].items():
        out = []
        for vi, v in enumerate(fam["variants"]):
            parts = [piece(o, by_name, place, dg) for o in sources if match(o, v["objs"]) and not match(o, v.get("skip", []))]
            assert parts, (fam_name, vi, "no source objects", v["objs"])
            obs = []
            for me in parts:
                ob = bpy.data.objects.new("p", me)
                bpy.context.scene.collection.objects.link(ob)
                obs.append(ob)
            if len(obs) > 1:
                with bpy.context.temp_override(active_object=obs[0], object=obs[0], selected_objects=obs, selected_editable_objects=obs):
                    bpy.ops.object.join()
            ob = obs[0]
            me = ob.data
            if "cut" in v:  # keep only the faces whose centre passes the test (source axes)
                import bmesh
                bm = bmesh.new()
                bm.from_mesh(me)
                bmesh.ops.delete(bm, geom=[f for f in bm.faces if not v["cut"](f.calc_center_median())], context="FACES")
                bm.to_mesh(me)
                bm.free()
            me.transform(yaw)
            lo, hi = bounds(me)
            k = v["fit"] / float(max(hi - lo)) if "fit" in v else k0
            origin = Vector(yaw @ Vector(pack["origin"])) if "origin" in pack and not v.get("center") else Vector([float(x) for x in (lo + hi) * 0.5])
            me.transform(Matrix.Scale(k, 4) @ Matrix.Translation(-origin))
            if "stretch" in v:
                me.transform(Matrix.Diagonal((*v["stretch"], 1.0)))
            if "weld" in pack:
                weld(ob, pack["weld"])
            if "snapshot" in pack:
                snapshot(ob, pack["tex"], *pack["snapshot"])
            lods = fam.get("lods", [1.0, 0.5])
            for li, ratio in enumerate(lods):
                lod = ob
                if li > 0:
                    lod = ob.copy()
                    lod.data = lods_src.copy()
                    bpy.context.scene.collection.objects.link(lod)
                else:
                    lods_src = me.copy()
                if ratio < 0.999:
                    d = lod.modifiers.new("lod", "DECIMATE")
                    d.ratio = ratio
                    with bpy.context.temp_override(object=lod, active_object=lod, selected_objects=[lod]):
                        bpy.ops.object.modifier_apply(modifier="lod")
                    if "weld" in pack:
                        harden(lod.data, pack["weld"])
                lod.name = lod.data.name = "%s_V%d_LOD%d" % (fam_name, vi, li)
                out.append(lod)
                a, b = bounds(lod.data)
                print("V24_PART", lod.name, "tris", tris(lod.data), "unity min", [round(float(a[i]), 3) for i in (0, 2, 1)], "max", [round(float(b[i]), 3) for i in (0, 2, 1)])
        for o in bpy.data.objects:
            o.select_set(o in out)
        bpy.context.view_layer.objects.active = out[0]
        folder = os.path.join(ART, "Models", fam["group"])
        os.makedirs(folder, exist_ok=True)
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(folder, fam_name + ".fbx"), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, mesh_smooth_type="OFF",
            use_mesh_modifiers=True, use_tspace=False, use_triangles=True, use_custom_props=False, add_leaf_bones=False, bake_anim=False,
            path_mode="STRIP", embed_textures=False)
        for o in out:
            bpy.data.objects.remove(o)


for pack_name in sys.argv[sys.argv.index("--") + 1:]:
    _cache.clear()
    build(pack_name)
