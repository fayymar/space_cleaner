"""
Hero bake: unique PBR texture sets for large / key models (runs inside Blender, Cycles).

Mass debris keeps the shared atlas (one material, instancing). Families listed in core/registry.HERO
get their own texture set instead:

  1. unique UVs   - a second UV map "HeroUV": Smart UV Project + concave island packing, uniform texel
                    density, island margin ~6 px at the target resolution.
  2. source shading - every face material (sc_mat) becomes a temporary Blender material:
       * tileable kinds (paint, metal, rubber, fabric, foil ...) are re-painted at SRC_RES px by
         textures/synth.py and box-projected in OBJECT space at their real-world size ("meters"),
         so big parts no longer stretch a 256 px swatch (the main cause of blotchy walls);
       * pattern / decal kinds (screens, stripes, solar cells, emitters, PCB ...) keep their authored
         atlas UVs and sample the atlas.
  3. Cycles bakes into float images on HeroUV: base colour, metal/smoothness + wear class, emission,
     tangent-space normal, curvature/occlusion masks (Bevel node vs. normal, local AO, wide AO) and
     object-space noise fields (seamless across UV islands).
  4. numpy compositing: edge wear on convex edges (paint chips to bare aluminium: metallic, smoother,
     lighter; bare metal gets polished; rubber/fabric get scuffed), grime in cavities, a little AO
     in the albedo, a subtle bottom-heavy dirt gradient. All stylised and low-contrast.
  5. outputs Assets/SpaceCleaner/Art/Textures/Hero/<Family>[_v<i>]_{BaseColor, Normal,
     MetallicSmoothness, Occlusion, Emission}.png (Emission omitted when black).

The mesh keeps HeroUV as its only UV map (FBX UV0); export/fbx.py assigns the slot
SC_Hero_<Family>_V<i> (+ SC_Glass for glass faces).
"""
import math
import os
import time

import bpy
import numpy as np

from materials import library as lib
from textures import build_atlas, synth
from textures.pngio import write_png

SRC_RES = 512           # resolution of the re-painted tileable (box-projected) source swatches
PATTERN_RES = 1024      # resolution of re-painted pattern swatches that keep their authored UVs
MARGIN_PX = 6           # island margin at the target resolution
MASK_MAX = 2048         # curvature/AO masks are baked at most at this size and upsampled
MASK_SAMPLES = 32
MIN_DENSITY = 120.0      # px/m on visible faces; below this a unique bake is blurrier than the tiling atlas
COLOR_SAMPLES = 4

# Material kinds that keep their authored atlas UVs (patterns that must line up with the part).
ATLAS_KINDS = {"solar", "pcb", "radiator", "grille", "stripes", "chevrons", "panel_lines", "screen",
               "screen_amber", "leds", "emissive", "grating", "tread"}
WEAR_CODE = {"none": 0, "paint": 1, "metal": 2, "soft": 3}


def material_code(key):
    """Per-material flags baked into the B channel of the "ms" pass: wear class + 4 if scorched."""
    m = lib.material(key)
    scorched = m.get("soot", 0) > 0 or key.endswith("_scorched")   # not burnt_metal: whole nozzles use it
    return (WEAR_CODE[lib.wear_class(key)] + (4 if scorched else 0)) / 8.0

BARE_METAL = np.array([0.74, 0.75, 0.77], np.float32)   # sRGB, chipped paint -> aluminium
GRIME = np.array([0.36, 0.33, 0.30], np.float32)        # multiplier tint for cavity grime


# ------------------------------------------------------------------ helpers

def _gpu(scene):
    scene.render.engine = "CYCLES"
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = "CUDA"
        prefs.get_devices()
        for d in prefs.devices:
            d.use = d.type == "CUDA"
        scene.cycles.device = "GPU" if any(d.use for d in prefs.devices) else "CPU"
    except Exception:
        scene.cycles.device = "CPU"
    return scene.cycles.device


def _new_image(name, size, data=None, float_buffer=True):
    old = bpy.data.images.get(name)
    if old is not None:
        bpy.data.images.remove(old)
    img = bpy.data.images.new(name, size, size, alpha=True, float_buffer=float_buffer)
    img.colorspace_settings.name = "Non-Color"
    if data is not None:  # data: (n, n, 4) top-down
        img.pixels.foreach_set(np.ascontiguousarray(data[::-1]).astype(np.float32).ravel())
        img.update()
    return img


def _pixels(img):
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    return px.reshape(h, w, 4)[::-1].copy()   # top-down


def _resize(a, size):
    """Bilinear resize of a (h, w[, c]) array to (size, size)."""
    h, w = a.shape[:2]
    if h == size and w == size:
        return a
    ys = (np.arange(size) + 0.5) * h / size - 0.5
    xs = (np.arange(size) + 0.5) * w / size - 0.5
    y0 = np.clip(np.floor(ys).astype(int), 0, h - 1); y1 = np.clip(y0 + 1, 0, h - 1)
    x0 = np.clip(np.floor(xs).astype(int), 0, w - 1); x1 = np.clip(x0 + 1, 0, w - 1)
    fy = np.clip(ys - y0, 0, 1)[:, None]; fx = np.clip(xs - x0, 0, 1)[None, :]
    if a.ndim == 3:
        fy = fy[..., None]; fx = fx[..., None]
    top = a[y0][:, x0] * (1 - fx) + a[y0][:, x1] * fx
    bot = a[y1][:, x0] * (1 - fx) + a[y1][:, x1] * fx
    return (top * (1 - fy) + bot * fy).astype(np.float32)


def _blur(a, sigma):
    return synth.gblur(a, sigma) if sigma > 0 else a


def texture_prefix(family, variant, variants):
    return family if variants <= 1 else "%s_v%d" % (family, variant)


# ------------------------------------------------------------------ UVs

def unwrap(ob, size, margin_px=MARGIN_PX):
    """Adds the unique UV map "HeroUV" (made active). Returns texel density in px per metre."""
    me = ob.data
    hero = me.uv_layers.new(name="HeroUV")
    me.uv_layers.active = hero
    for o in bpy.context.scene.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    margin = margin_px / float(size)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.reveal()
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=margin, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    # Faces nobody can see (enclosed cavities, faces pressed against other parts) still get islands;
    # shrink islands that are mostly hidden so the visible surface gets the texels.
    hidden = _hidden_faces(ob)
    if hidden.any():
        _shrink_islands(me, hidden, 0.15)
    # Smart UV Project packs on its own; a concave re-pack with free rotation is often much tighter
    # (Capsule_Exterior 25 % -> 43 % coverage) but sometimes worse (Wreck_FuelTank 39 % -> 36 %):
    # try it and keep the layout with the higher density on visible faces.
    first = _uv_array(me)
    vis = ~hidden
    cov_a = _uv_coverage(me, first, vis)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.uv.select_all(action="SELECT")
    try:
        bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", margin_method="FRACTION", margin=margin,
                                shape_method="CONCAVE")
    except TypeError:
        bpy.ops.uv.pack_islands(rotate=True, margin=margin)
    bpy.ops.object.mode_set(mode="OBJECT")
    second = _uv_array(me)
    if _uv_coverage(me, second, vis) < cov_a:
        me.uv_layers["HeroUV"].data.foreach_set("uv", first.ravel())
    # texel density on visible faces: sqrt(uv area / surface area) * size
    uvs = _uv_array(me)
    a2 = _uv_coverage(me, uvs, vis)
    areas = np.empty(len(me.polygons), np.float32)
    me.polygons.foreach_get("area", areas)
    a3 = float(areas[vis].sum())
    return size * math.sqrt(a2 / max(a3, 1e-9)), _uv_coverage(me, uvs), float(hidden.mean())


def _hidden_faces(ob, rays=14):
    """Faces whose every hemisphere ray hits the model itself (enclosed / buried faces)."""
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    me = ob.data
    bvh = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())
    rng = np.random.default_rng(7)
    dirs = rng.normal(size=(rays, 3))
    dirs /= np.linalg.norm(dirs, axis=1, keepdims=True)
    out = np.zeros(len(me.polygons), bool)
    for p in me.polygons:
        n = p.normal
        if n.length < 0.5:
            continue
        o = p.center + n * 1e-3
        hit_all = True
        for k in range(rays):
            d = Vector(dirs[k])
            if d.dot(n) < 0:
                d = -d
            d = (d + n * 0.3).normalized()
            if bvh.ray_cast(o, d)[0] is None:
                hit_all = False
                break
        out[p.index] = hit_all
    return out


def _shrink_islands(me, hidden, factor):
    """Scales UV islands whose area is mostly hidden by `factor` about their centre (stays inside
    the old footprint, so the layout remains overlap-free before re-packing)."""
    uvs = _uv_array(me).copy()
    n = len(me.polygons)
    start = np.empty(n, np.int32); total = np.empty(n, np.int32)
    me.polygons.foreach_get("loop_start", start)
    me.polygons.foreach_get("loop_total", total)
    vidx = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", vidx)
    areas = np.empty(n, np.float32)
    me.polygons.foreach_get("area", areas)
    parent = list(range(n))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    # faces sharing a vertex with the same UV are in the same island
    key_face = {}
    for f in range(n):
        for li in range(start[f], start[f] + total[f]):
            key = (int(vidx[li]), round(float(uvs[li, 0]), 5), round(float(uvs[li, 1]), 5))
            g = key_face.get(key)
            if g is None:
                key_face[key] = f
            else:
                a, b = find(f), find(g)
                if a != b:
                    parent[a] = b
    roots = np.array([find(f) for f in range(n)])
    loop_face = np.repeat(np.arange(n), total)
    for r in np.unique(roots):
        faces = roots == r
        if areas[faces & hidden].sum() < 0.8 * areas[faces].sum():
            continue
        loops = faces[loop_face]
        c = uvs[loops].mean(0)
        uvs[loops] = c + (uvs[loops] - c) * factor
    me.uv_layers["HeroUV"].data.foreach_set("uv", uvs.ravel())

def _uv_array(me):
    hero = me.uv_layers["HeroUV"]   # re-fetch: edit-mode round trips invalidate layer references
    me.uv_layers.active = hero
    uvs = np.empty(len(me.loops) * 2, np.float32)
    hero.data.foreach_get("uv", uvs)
    return uvs.reshape(-1, 2)


def _uv_coverage(me, uvs, faces=None):
    """Fraction of the 0..1 square covered by faces (sum of UV triangle areas, fan triangulation)."""
    n = len(me.polygons)
    start = np.empty(n, np.int32)
    total = np.empty(n, np.int32)
    me.polygons.foreach_get("loop_start", start)
    me.polygons.foreach_get("loop_total", total)
    area = 0.0
    for k in range(1, int(total.max()) - 1):
        sel = total > k + 1
        if faces is not None:
            sel &= faces
        a = uvs[start[sel]]
        b = uvs[start[sel] + k]
        c = uvs[start[sel] + k + 1]
        area += float(np.abs((b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (c[:, 0] - a[:, 0]) * (b[:, 1] - a[:, 1])).sum()) * 0.5
    return area


# ------------------------------------------------------------------ source materials

class _Src:
    """Temporary per-sc_mat bake material with named output sockets for every bake pass."""

    def __init__(self, key, atlas_imgs, src_cache, edge_r, ao_small, ao_large, obj_size):
        m = lib.material(key)
        self.key = key
        mat = bpy.data.materials.new("HB_" + key)
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        N, L = nt.nodes, nt.links
        self.mat, self.nt = mat, nt
        out = N.new("ShaderNodeOutputMaterial")
        emit = N.new("ShaderNodeEmission")
        bsdf = N.new("ShaderNodeBsdfPrincipled")
        self.out, self.emit, self.bsdf = out, emit, bsdf
        tc = N.new("ShaderNodeTexCoord")
        geom = N.new("ShaderNodeNewGeometry")
        s = {}

        def comb(r, g, b):
            c = N.new("ShaderNodeCombineColor")
            for i, v in enumerate((r, g, b)):
                if isinstance(v, (int, float)):
                    c.inputs[i].default_value = v
                else:
                    L.new(v, c.inputs[i])
            return c.outputs[0]

        kind = m["kind"]
        if kind in ATLAS_KINDS:
            # Authored UVs: invert core/uv.to_atlas (atlas rect -> swatch 0..1 -> inset image coords)
            # and sample the same swatch re-painted at PATTERN_RES instead of the 256 px atlas tile.
            col_img, mh_img, nrm_img, em_img = src_cache(key, pattern=True)
            uvn = N.new("ShaderNodeUVMap")
            uvn.uv_map = "UVMap"
            u0, v0, u1, v1 = lib.tile_rect(key)
            sub = N.new("ShaderNodeVectorMath")
            sub.operation = "SUBTRACT"
            sub.inputs[1].default_value = (u0, v0, 0.0)
            L.new(uvn.outputs["UV"], sub.inputs[0])
            fit = N.new("ShaderNodeVectorMath")
            fit.operation = "MULTIPLY_ADD"
            k = 1.0 - 2.0 * lib.INSET
            fit.inputs[1].default_value = (k / (u1 - u0), k / (v1 - v0), 0.0)
            fit.inputs[2].default_value = (lib.INSET, lib.INSET, 0.0)
            L.new(sub.outputs["Vector"], fit.inputs[0])

            def swatch(img):
                t = N.new("ShaderNodeTexImage")
                t.image = img
                t.interpolation = "Cubic"
                t.extension = "EXTEND"
                L.new(fit.outputs["Vector"], t.inputs["Vector"])
                return t
            base, mh, nrm, em = swatch(col_img), swatch(mh_img), swatch(nrm_img), swatch(em_img)
            sep = N.new("ShaderNodeSeparateColor")
            L.new(mh.outputs["Color"], sep.inputs["Color"])
            s["albedo"] = base.outputs["Color"]
            s["ms"] = comb(sep.outputs["Red"], sep.outputs["Green"], material_code(key))
            s["emit"] = em.outputs["Color"]
            nm = N.new("ShaderNodeNormalMap")
            nm.space = "TANGENT"
            nm.uv_map = "UVMap"
            L.new(nrm.outputs["Color"], nm.inputs["Color"])
            normal = nm.outputs["Normal"]
        else:
            col_img, mh_img = src_cache(key)
            scale = N.new("ShaderNodeVectorMath")
            scale.operation = "SCALE"
            scale.inputs["Scale"].default_value = 1.0 / max(1e-3, m.get("meters", 0.6))
            L.new(tc.outputs["Object"], scale.inputs[0])

            def tri(img):
                t = N.new("ShaderNodeTexImage")
                t.image = img
                t.interpolation = "Cubic"
                t.extension = "REPEAT"
                t.projection = "BOX"
                t.projection_blend = 0.25
                L.new(scale.outputs["Vector"], t.inputs["Vector"])
                return t
            col, mh = tri(col_img), tri(mh_img)
            sep = N.new("ShaderNodeSeparateColor")
            L.new(mh.outputs["Color"], sep.inputs["Color"])
            s["albedo"] = col.outputs["Color"]
            s["ms"] = comb(sep.outputs["Red"], sep.outputs["Green"], material_code(key))
            s["emit"] = comb(0.0, 0.0, 0.0)
            bump = N.new("ShaderNodeBump")
            strength = build_atlas.NORMAL_STRENGTH.get(kind, 5.0)
            bump.inputs["Strength"].default_value = 1.0
            bump.inputs["Distance"].default_value = strength * m.get("meters", 0.6) / 256.0
            L.new(sep.outputs["Blue"], bump.inputs["Height"])
            normal = bump.outputs["Normal"]
        L.new(normal, bsdf.inputs["Normal"])

        # curvature / occlusion masks (geometry only, same for every material)
        bev = N.new("ShaderNodeBevel")
        bev.samples = 8
        bev.inputs["Radius"].default_value = edge_r
        dot = N.new("ShaderNodeVectorMath")
        dot.operation = "DOT_PRODUCT"
        L.new(bev.outputs["Normal"], dot.inputs[0])
        L.new(geom.outputs["Normal"], dot.inputs[1])
        inv = N.new("ShaderNodeMath")
        inv.operation = "SUBTRACT"
        inv.inputs[0].default_value = 1.0
        L.new(dot.outputs["Value"], inv.inputs[1])
        boost = N.new("ShaderNodeMath")
        boost.operation = "MULTIPLY"
        boost.inputs[1].default_value = 4.0
        L.new(inv.outputs["Value"], boost.inputs[0])

        def ao(dist):
            a = N.new("ShaderNodeAmbientOcclusion")
            a.only_local = True
            a.samples = 16
            a.inputs["Distance"].default_value = dist
            return a.outputs["AO"]
        s["masks"] = comb(boost.outputs["Value"], ao(ao_small), ao(ao_large))

        # object-space noise fields (continuous across UV seams) + height gradient
        def noise(scale_per_m, detail, rough):
            nz = N.new("ShaderNodeTexNoise")
            nz.noise_dimensions = "3D"
            nz.inputs["Scale"].default_value = scale_per_m
            nz.inputs["Detail"].default_value = detail
            nz.inputs["Roughness"].default_value = rough
            L.new(tc.outputs["Object"], nz.inputs["Vector"])
            return nz.outputs["Fac"]
        gen = N.new("ShaderNodeSeparateXYZ")
        L.new(tc.outputs["Generated"], gen.inputs[0])
        s["fields"] = comb(noise(3.5, 6.0, 0.6), noise(28.0, 3.0, 0.55), gen.outputs["Z"])
        s["pos"] = tc.outputs["Generated"]   # bbox-normalised object position (for 3D burn marks)

        self.sockets = s
        tgt = N.new("ShaderNodeTexImage")
        self.target = tgt
        N.active = tgt

    def wire(self, pass_name, image):
        L = self.nt.links
        for l in list(self.out.inputs["Surface"].links):
            L.remove(l)
        for l in list(self.emit.inputs["Color"].links):
            L.remove(l)
        if pass_name == "normal":
            L.new(self.bsdf.outputs["BSDF"], self.out.inputs["Surface"])
        else:
            L.new(self.sockets[pass_name], self.emit.inputs["Color"])
            L.new(self.emit.outputs["Emission"], self.out.inputs["Surface"])
        self.target.image = image
        self.nt.nodes.active = self.target


def _atlas_images(tex_dir):
    out = {}
    for k, f in (("base", "SC_Atlas_BaseColor.png"), ("ms", "SC_Atlas_MetallicSmoothness.png"),
                 ("normal", "SC_Atlas_Normal.png"), ("emit", "SC_Atlas_Emission.png")):
        img = bpy.data.images.load(os.path.join(tex_dir, f), check_existing=True)
        img.colorspace_settings.name = "Non-Color"   # raw values pass straight into the bake
        img.alpha_mode = "CHANNEL_PACKED"
        out[k] = img
    return out


def _source_cache():
    cache = {}

    def rgba(rgb3):
        a = np.ones(rgb3.shape[:2] + (4,), np.float32)
        a[..., :3] = rgb3
        return a

    def get(key, pattern=False):
        if key not in cache:
            n = PATTERN_RES if pattern else SRC_RES
            sw, strength = build_atlas.swatch_maps(key, n)
            mh = np.ones((n, n, 4), np.float32)
            mh[..., 0], mh[..., 1], mh[..., 2] = sw.metal, sw.smooth, sw.height
            imgs = [_new_image("HBsrc_%s_col" % key, n, rgba(sw.albedo)), _new_image("HBsrc_%s_mh" % key, n, mh)]
            if pattern:
                imgs.append(_new_image("HBsrc_%s_nrm" % key, n, rgba(synth.height_to_normal(sw.height, strength))))
                imgs.append(_new_image("HBsrc_%s_emi" % key, n, rgba(sw.emit)))
            cache[key] = tuple(imgs)
        return cache[key]
    return get


# ------------------------------------------------------------------ bake

def _bake(ob, srcs, pass_name, size, samples, scene):
    img = _new_image("HB_%s_%s" % (ob.name, pass_name), size)
    for s in srcs:
        s.wire(pass_name, img)
    scene.cycles.samples = samples
    scene.render.bake.margin = max(4, int(MARGIN_PX * size / 2048.0 + 2))
    scene.render.bake.margin_type = "EXTEND"
    for o in scene.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    if pass_name == "normal":
        bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT", normal_r="POS_X", normal_g="POS_Y",
                            normal_b="POS_Z", use_clear=True, target="IMAGE_TEXTURES")
    else:
        bpy.ops.object.bake(type="EMIT", use_clear=True, target="IMAGE_TEXTURES")
    px = _pixels(img)
    bpy.data.images.remove(img)
    return px


def bake_variant(ob, family, variant, variants, size, out_dir, tex_dir, log=print):
    """Unwraps, bakes and writes the hero texture set of one variant. Leaves HeroUV as the only UV map.
    Returns dict(prefix, files, density, seconds)."""
    t0 = time.time()
    scene = bpy.context.scene
    device = _gpu(scene)
    scene.cycles.use_denoising = False
    me = ob.data
    atlas_uv_name = me.uv_layers.active.name
    density, coverage, hidden_frac = unwrap(ob, size)
    t_uv = time.time() - t0

    lo = np.array([min(v.co[i] for v in me.vertices) for i in range(3)])
    hi = np.array([max(v.co[i] for v in me.vertices) for i in range(3)])
    obj_size = float(np.linalg.norm(hi - lo))
    edge_r = float(np.clip(5.0 / max(density, 1.0), 0.006, 0.04))
    ao_small = edge_r * 3.0
    ao_large = float(np.clip(obj_size * 0.06, 0.08, 0.6))

    burns = extract_burns(me)

    # temporary material slots: one per used sc_mat key
    mats = me.attributes["sc_mat"].data
    used = sorted({d.value for d in mats})
    atlas_imgs = None   # sources are re-painted at higher resolution; the atlas PNGs are not sampled
    cache = _source_cache()
    srcs = [_Src(lib.MATERIALS[i]["key"], atlas_imgs, cache, edge_r, ao_small, ao_large, obj_size) for i in used]
    me.materials.clear()
    for s in srcs:
        me.materials.append(s.mat)
    slot = {i: k for k, i in enumerate(used)}
    for p in me.polygons:
        p.material_index = slot[mats[p.index].value]
    me.uv_layers.active = me.uv_layers["HeroUV"]

    mask_size = min(size, MASK_MAX)
    t1 = time.time()
    t_src = t1 - t0 - t_uv
    albedo = _bake(ob, srcs, "albedo", size, COLOR_SAMPLES, scene)[..., :3]
    ms = _bake(ob, srcs, "ms", size, 1, scene)[..., :3]
    emit = _bake(ob, srcs, "emit", size, COLOR_SAMPLES, scene)[..., :3]
    normal = _bake(ob, srcs, "normal", size, COLOR_SAMPLES, scene)[..., :3]
    fields = _bake(ob, srcs, "fields", size, 1, scene)[..., :3]
    pos = _bake(ob, srcs, "pos", size, 1, scene)[..., :3] * (hi - lo) + lo if burns else None
    masks = _bake(ob, srcs, "masks", mask_size, MASK_SAMPLES, scene)[..., :3]
    t_bake = time.time() - t1

    masks = _resize(_blur(masks, 0.8), size)
    t2 = time.time()
    prefix = texture_prefix(family, variant, variants)
    files = composite(albedo, ms, emit, normal, masks, fields, out_dir, prefix, pos, burns)
    if os.environ.get("SC_HERO_DEBUG"):
        dbg = os.path.join(out_dir, "_debug")
        os.makedirs(dbg, exist_ok=True)
        write_png(os.path.join(dbg, prefix + "_masks.png"), np.clip(masks, 0, 1), level=1)
        write_png(os.path.join(dbg, prefix + "_fields.png"), np.clip(fields, 0, 1), level=1)
    t_comp = time.time() - t2

    # cleanup: drop bake materials and source images, keep HeroUV as the only UV map
    me.materials.clear()
    for s in srcs:
        bpy.data.materials.remove(s.mat)
    for img in list(bpy.data.images):
        if img.name.startswith("HBsrc_"):
            bpy.data.images.remove(img)
    me.uv_layers.remove(me.uv_layers[atlas_uv_name])
    me.uv_layers["HeroUV"].name = "UVMap"
    me.uv_layers.active = me.uv_layers["UVMap"]
    ob["sc_hero_tex"] = os.path.join(out_dir, texture_prefix(family, variant, variants))
    dt = time.time() - t0
    log("   hero %s V%d: %dpx (%s) density %.0f px/m, UV coverage %.0f%% (hidden faces %.0f%%), edge r %.1f mm, uv %.0fs, sources %.0fs, bake %.0fs, composite+png %.0fs, total %.0fs"
        % (family, variant, size, device, density, coverage * 100, hidden_frac * 100, edge_r * 1000, t_uv, t_src, t_bake, t_comp, dt))
    warn = None
    if density < MIN_DENSITY:
        warn = ("hero bake density %.0f px/m < %.0f: blurrier than the tiling atlas - consider removing %s from "
                "registry.HERO or raising its size" % (density, MIN_DENSITY, family))
        log("   WARNING " + warn)
    return {"prefix": texture_prefix(family, variant, variants), "files": files, "size": size, "warning": warn,
            "density_px_per_m": round(density, 1), "uv_coverage": round(coverage, 3), "seconds": round(dt, 1)}


# ------------------------------------------------------------------ compositing

def _lowres_blur(a, sigma_frac, work=512):
    """Gaussian blur with sigma given as a fraction of the texture size, computed at `work` px."""
    size = a.shape[0]
    small = _resize(a, work)
    return _resize(synth.gblur(small, sigma_frac * work), size)


def extract_burns(me):
    """Burn marks are authored per face (core/geo.scorch: sooty ring material + burnt-metal core),
    which reads as blocky patches at hero resolution. Recover each mark as a 3D sphere (centre,
    radius), give its faces back the clean material around it, and paint the burn procedurally in
    3D in composite() (noisy organic edge, soot ring, heat-tinted core). Returns [(centre, radius)]."""
    attr = me.attributes["sc_mat"].data
    n = len(me.polygons)
    mat = np.empty(n, np.int32)
    attr.foreach_get("value", mat)
    cen = np.empty(n * 3, np.float32)
    me.polygons.foreach_get("center", cen)
    cen = cen.reshape(-1, 3)
    ring_keys = {lib.INDEX[k] for k in lib.INDEX if k.endswith("_scorched") and k != "foil_scorched"}
    ring = np.where(np.isin(mat, list(ring_keys)))[0]
    if len(ring) == 0:
        return []
    # single-linkage clustering of ring faces (gap < 0.25 m)
    label = -np.ones(len(ring), np.int32)
    pts = cen[ring]
    k = 0
    for i in range(len(ring)):
        if label[i] >= 0:
            continue
        label[i] = k
        stack = [i]
        while stack:
            j = stack.pop()
            near = np.where((label < 0) & (np.linalg.norm(pts - pts[j], axis=1) < 0.25))[0]
            label[near] = k
            stack.extend(near.tolist())
        k += 1
    burnt = lib.INDEX["burnt_metal"]
    scorched = ring_keys | {burnt, lib.INDEX["foil_scorched"]}
    burns = []
    for c in range(k):
        p = pts[label == c]
        centre = p.mean(0)
        radius = float(np.linalg.norm(p - centre, axis=1).max()) + 0.04
        d = np.linalg.norm(cen - centre, axis=1)
        inside = np.where((d < radius * 1.05) & (np.isin(mat, list(ring_keys)) | ((mat == burnt) & (d < radius * 0.8))))[0]
        # each face gets the material of the nearest clean face it could have burnt from
        # (library.SCORCH: paint_orange -> paint_orange_scorched, paint_white -> paint_white_scorched ...)
        for ring_key in set(mat[inside].tolist()):
            faces = inside[mat[inside] == ring_key]
            if ring_key == burnt:
                cand_keys = [lib.INDEX[s] for s in lib.SCORCH]
            else:
                cand_keys = [lib.INDEX[s] for s, (r, _) in lib.SCORCH.items() if lib.INDEX[r] == ring_key]
            cand = np.where(np.isin(mat, cand_keys) & (d < radius * 3.0))[0]
            if len(cand) == 0:
                cand = np.where(np.isin(mat, [lib.INDEX[s] for s in lib.SCORCH]))[0]
            if len(cand) == 0:
                continue
            dd = np.linalg.norm(cen[faces][:, None, :] - cen[cand][None, :, :], axis=-1)
            mat[faces] = mat[cand[dd.argmin(1)]]
        burns.append((centre.astype(np.float32), radius))
    attr.foreach_set("value", mat)
    return burns


def apply_burns(a, metal, smooth, pos, burns, breakup, fine, wearable):
    soot = np.zeros(a.shape[:2], np.float32)
    core = np.zeros(a.shape[:2], np.float32)
    for centre, radius in burns:
        d = np.linalg.norm(pos - centre, axis=-1) / radius
        d = d + (breakup - 0.5) * 0.7 + (fine - 0.5) * 0.18
        soot = np.maximum(soot, synth.smoothstep(1.0, 0.55, d))
        core = np.maximum(core, synth.smoothstep(0.5, 0.25, d))
    soot *= wearable
    core *= wearable
    black = np.array([0.075, 0.068, 0.062], np.float32)
    a = a * (1 - soot[..., None] * 0.85) + black * soot[..., None] * 0.85
    # heat-tinted bare metal in the core (paint burnt off)
    heat = np.array([0.30, 0.25, 0.24], np.float32) * (0.8 + 0.4 * fine[..., None])
    a = a * (1 - core[..., None]) + heat * core[..., None]
    a = a * (1 - (core * synth.smoothstep(0.4, 0.6, breakup) * 0.4)[..., None]) \
        + np.array([0.22, 0.24, 0.36], np.float32) * (core * synth.smoothstep(0.4, 0.6, breakup) * 0.4)[..., None]
    metal = metal * (1 - core) + 0.75 * core
    smooth = smooth * (1 - soot * 0.75) * (1 - core) + 0.3 * core
    return a, metal, smooth

def composite(albedo, ms, emit, normal, masks, fields, out_dir, prefix, pos=None, burns=()):
    """Stylised wear/grime pass in numpy. Inputs are float (h, w, 3) top-down arrays; albedo and
    emission are sRGB-encoded values, everything else linear data."""
    os.makedirs(out_dir, exist_ok=True)
    metal, smooth, code = ms[..., 0].copy(), ms[..., 1].copy(), ms[..., 2]
    icode = np.rint(code * 8.0).astype(np.int8)
    cls = icode % 4                              # 0 none, 1 paint, 2 metal, 3 soft
    scorch = (icode >= 4).astype(np.float32)
    paint, bare, soft = (cls == 1), (cls == 2), (cls == 3)
    wearable = (cls > 0).astype(np.float32)

    curv, ao_s, ao_l = masks[..., 0], masks[..., 1], masks[..., 2]
    breakup, fine, zgrad = fields[..., 0], fields[..., 1], fields[..., 2]
    concave = synth.smoothstep(0.9, 0.5, ao_s)                 # crevices, inner corners, contact lines
    convex = np.clip(curv, 0, 1) * synth.smoothstep(0.8, 0.97, ao_s)

    # edge wear: convex edges, broken up by object-space noise -> irregular chips, not an outline
    e = convex * 1.1 + (breakup - 0.5) * 0.9 + (fine - 0.5) * 0.45
    chip = synth.smoothstep(0.42, 0.5, e) * wearable
    rim = synth.smoothstep(0.34, 0.42, e) * (1.0 - chip) * wearable   # darker paint edge around chips

    a = albedo.copy()
    a *= (1.0 + (convex * wearable * 0.05)[..., None])   # paint worn thin on every convex edge
    # paint -> bare aluminium (keeps a little of the micro variation of the paint luminance)
    lum = a.mean(-1, keepdims=True)
    metal_col = BARE_METAL * (0.92 + 0.16 * fine[..., None])
    w = (chip * paint)[..., None]
    a = a * (1 - w) + metal_col * w
    a *= (1.0 - (rim * paint * 0.18)[..., None])
    metal = np.where(paint, metal * (1 - chip) + chip, metal)
    smooth = np.where(paint, smooth * (1 - chip) + 0.62 * chip, smooth)
    # bare metal: polished, brighter edges
    wb = (chip * bare)[..., None]
    a = a * (1 + wb * 0.22)
    smooth = np.where(bare, smooth + chip * 0.12, smooth)
    # rubber / fabric: scuffed lighter, rougher
    ws = (chip * soft * 0.5)[..., None]
    a = a * (1 - ws) + (lum * 1.6 + 0.06) * ws
    smooth = np.where(soft, smooth - chip * 0.08, smooth)

    # cavity grime + soft occlusion in the albedo (URP's occlusion map only darkens ambient light)
    g = (concave * (0.55 + 0.45 * breakup) * wearable)[..., None]
    a = a * (1 - g * 0.3) + a * GRIME * g * 0.3
    smooth = smooth - g[..., 0] * 0.15
    occl = np.minimum(ao_l, 0.5 + 0.5 * ao_s)
    a *= (0.88 + 0.12 * occl)[..., None]
    # subtle dirt gradient (bottom of the object and broad patches)
    dirt = (np.clip(1.0 - zgrad, 0, 1) ** 2 * 0.07 + synth.smoothstep(0.6, 0.85, breakup) * 0.035) * wearable
    a *= (1.0 - dirt[..., None])
    smooth -= dirt * 0.4

    if burns:
        a, metal, smooth = apply_burns(a, metal, smooth, pos, burns, breakup, fine, wearable)

    a = np.clip(a, 0, 1)
    msa = np.zeros(a.shape[:2] + (4,), np.float32)
    msa[..., 0] = np.clip(metal, 0, 1)
    msa[..., 3] = np.clip(smooth, 0, 1)
    files = {}

    def save(suffix, data):
        p = os.path.join(out_dir, "%s_%s.png" % (prefix, suffix))
        write_png(p, data, level=6)
        files[suffix] = p
    save("BaseColor", a)
    save("Normal", np.clip(normal, 0, 1))
    save("MetallicSmoothness", msa)
    save("Occlusion", np.clip(0.15 + 0.85 * occl, 0, 1))
    p_emit = os.path.join(out_dir, "%s_Emission.png" % prefix)
    if float(emit.max()) > 2.0 / 255.0:
        save("Emission", np.clip(emit, 0, 1))
    elif os.path.exists(p_emit):
        os.remove(p_emit)
    return files
