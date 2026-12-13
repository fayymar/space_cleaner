"""
Preview renders (Cycles, GPU if available). These are Blender renders of the exported models with the
same atlas textures - review images for the art pass, NOT in-game screenshots.
"""
import math
import os

import bpy
import numpy as np
from mathutils import Vector

from core import geo

_atlas = {}


def setup_render(res=(960, 540), samples=40):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = "CUDA"
        prefs.get_devices()
        for d in prefs.devices:
            d.use = d.type == "CUDA"
        sc.cycles.device = "GPU" if any(d.use for d in prefs.devices) else "CPU"
    except Exception:
        sc.cycles.device = "CPU"
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "AgX"
    sc.view_settings.look = "AgX - Medium High Contrast"
    world = bpy.data.worlds.new("PreviewWorld")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.012, 0.016, 0.03, 1)
    bg.inputs[1].default_value = 1.0


def atlas_material(tex_dir):
    # No caching across families: reset_scene() frees all datablocks, a cached reference would dangle.
    m = bpy.data.materials.get("SC_Atlas_Preview") or bpy.data.materials.new("SC_Atlas_Preview")
    m.use_nodes = True
    nt = m.node_tree
    nodes, links = nt.nodes, nt.links
    bsdf = nodes["Principled BSDF"]

    def img(name, colorspace):
        n = nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(os.path.join(tex_dir, name), check_existing=True)
        n.image.colorspace_settings.name = colorspace
        n.interpolation = "Cubic"
        return n

    base = img("SC_Atlas_BaseColor.png", "sRGB")
    ms = img("SC_Atlas_MetallicSmoothness.png", "Non-Color")
    nrm = img("SC_Atlas_Normal.png", "Non-Color")
    emi = img("SC_Atlas_Emission.png", "sRGB")
    links.new(base.outputs["Color"], bsdf.inputs["Base Color"])
    sep = nodes.new("ShaderNodeSeparateColor")
    links.new(ms.outputs["Color"], sep.inputs["Color"])
    links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
    inv = nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    links.new(ms.outputs["Alpha"], inv.inputs[1])
    links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])
    nm = nodes.new("ShaderNodeNormalMap")
    links.new(nrm.outputs["Color"], nm.inputs["Color"])
    links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    links.new(emi.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 6.0

    g = bpy.data.materials.get("SC_Glass_Preview") or bpy.data.materials.new("SC_Glass_Preview")
    g.use_nodes = True
    gb = g.node_tree.nodes["Principled BSDF"]
    gb.inputs["Base Color"].default_value = (0.55, 0.75, 0.85, 1)
    gb.inputs["Roughness"].default_value = 0.03
    gb.inputs["Transmission Weight"].default_value = 0.9
    gb.inputs["Alpha"].default_value = 0.35
    return m, g


def hero_material(prefix):
    """Preview of a hero texture set (<prefix>_BaseColor.png ...), wired like the URP Lit material."""
    name = "SC_HeroPreview_" + os.path.basename(prefix)
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    bsdf = nodes["Principled BSDF"]

    def img(suffix, colorspace):
        path = "%s_%s.png" % (prefix, suffix)
        if not os.path.exists(path):
            return None
        n = nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(path, check_existing=True)
        n.image.colorspace_settings.name = colorspace
        n.image.alpha_mode = "CHANNEL_PACKED"
        n.interpolation = "Cubic"
        return n

    base = img("BaseColor", "sRGB")
    links.new(base.outputs["Color"], bsdf.inputs["Base Color"])
    ms = img("MetallicSmoothness", "Non-Color")
    sep = nodes.new("ShaderNodeSeparateColor")
    links.new(ms.outputs["Color"], sep.inputs["Color"])
    links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
    inv = nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    links.new(ms.outputs["Alpha"], inv.inputs[1])
    links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])
    nrm = img("Normal", "Non-Color")
    nm = nodes.new("ShaderNodeNormalMap")
    links.new(nrm.outputs["Color"], nm.inputs["Color"])
    links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    emi = img("Emission", "sRGB")
    if emi is not None:
        links.new(emi.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 6.0
    return m


def _apply_preview_materials(objs, tex_dir):
    atlas, glass = atlas_material(tex_dir)
    for o in objs:
        me = o.data
        hero = o.get("sc_hero_tex")
        for i, slot in enumerate(me.materials):
            if slot and slot.name.startswith("SC_Glass"):
                me.materials[i] = glass
            elif hero and slot and slot.name.startswith("SC_Hero"):  # SC_Hero_* or an applied SC_HeroPreview_*
                me.materials[i] = hero_material(hero)
            else:
                me.materials[i] = atlas
    # NOTE: preview materials replace the export slot materials only after the FBX was written.


def _lights(center, radius):
    def add(name, kind, loc, energy, color, size=1.0, rot=None):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = color
        if kind == "AREA":
            ld.size = size
        ob = bpy.data.objects.new(name, ld)
        ob.location = loc
        geo.link(ob)
        if rot:
            ob.rotation_euler = rot
        else:
            d = Vector(center) - Vector(loc)
            ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        return ob

    c = Vector(center)
    add("Sun", "SUN", c + Vector((4, -3, 5)), 4.2, (1.0, 0.93, 0.84))
    add("Rim", "AREA", c + Vector((-radius * 2.2, radius * 2.0, radius * 1.2)), 400 * radius * radius, (0.55, 0.8, 1.0), radius * 1.5)
    add("Fill", "AREA", c + Vector((-radius * 2.5, -radius * 2.0, radius * 0.4)), 120 * radius * radius, (0.75, 0.82, 1.0), radius * 2)


def render_sheet(variants, path, tex_dir, views=((35, 22),), res=(640, 480), samples=40):
    """Contact sheet: one row per variant, one column per view."""
    rows = []
    for i, ob in enumerate(variants):
        for o in bpy.context.scene.objects:
            if o.type == "MESH":
                o.hide_render = o is not ob
        rows.append(render_objects([ob], None, tex_dir, views, res, samples))
    sheet = np.concatenate([np.concatenate(r, axis=1) for r in reversed(rows)], axis=0)  # images are bottom-up
    _save_jpeg(sheet, path)
    return path


def render_objects(objs, path, tex_dir, views=((35, 22),), res=(960, 540), samples=40, lens=50.0):
    """Renders objs from several (azimuth, elevation) views; saves them side by side (path) or returns the frames."""
    setup_render(res, samples)
    _apply_preview_materials(objs, tex_dir)
    bpy.context.view_layer.update()
    for o in list(bpy.context.scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for corner in o.bound_box:
            w = o.matrix_world @ Vector(corner)
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
    center = (lo + hi) * 0.5
    radius = max((hi - lo).length * 0.5, 0.05)
    _lights(center, radius)
    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = lens
    cam = geo.link(bpy.data.objects.new("PreviewCam", cam_data))
    bpy.context.scene.camera = cam
    aspect = res[0] / res[1]
    cam_data.sensor_fit = "AUTO"  # sensor width applies to the larger image side
    fov_big = 2 * math.atan(36.0 / (2 * lens))
    fov_small = 2 * math.atan(math.tan(fov_big / 2) / max(aspect, 1 / aspect))
    dist = radius / math.sin(fov_small * 0.5) * 0.92
    cam_data.clip_end = dist * 10
    cam_data.clip_start = dist * 0.01
    frames = []
    tmp = os.path.join(bpy.app.tempdir or os.environ.get("TEMP", "."), "sc_preview")
    for i, (az, el) in enumerate(views):
        a, e = math.radians(az), math.radians(el)
        d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
        cam.location = center + d * dist
        cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
        bpy.context.scene.render.filepath = "%s__v%d.png" % (tmp, i)
        bpy.context.scene.render.image_settings.file_format = "PNG"
        bpy.ops.render.render(write_still=True)
        frames.append(bpy.context.scene.render.filepath)
    arrays = []
    for f in frames:
        im = bpy.data.images.load(f)
        w, h = im.size
        px = np.empty(w * h * 4, np.float32)
        im.pixels.foreach_get(px)
        arrays.append(px.reshape(h, w, 4))
        bpy.data.images.remove(im)
        os.remove(f)
    if path is None:
        return arrays
    _save_jpeg(np.concatenate(arrays, axis=1), path)
    return path


def _save_jpeg(sheet, path):
    h, w = sheet.shape[:2]
    out = bpy.data.images.new("sheet", w, h, alpha=False)
    out.pixels.foreach_set(sheet.ravel())
    out.filepath_raw = path
    out.file_format = "JPEG"
    bpy.context.scene.render.image_settings.quality = 88
    out.save()
    bpy.data.images.remove(out)


def lineup(objs, gap=0.35):
    """Places objects in a row along X (preview only; the exported meshes are not moved)."""
    x = 0.0
    for o in objs:
        lo, hi = geo.bounds(o)
        w = hi.x - lo.x
        o.location = (x - lo.x, 0, -((lo.z + hi.z) * 0.5))
        x += w + gap * max(w, 0.5)
    return objs
