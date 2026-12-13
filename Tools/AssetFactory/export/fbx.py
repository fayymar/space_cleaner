"""LOD generation, material slots and FBX export (Unity: enable Bake Axis Conversion, done by the importer script)."""
import math
import os

import bpy

from core import geo, uv
from materials import library as lib

ATLAS_SLOT = "SC_Atlas"
GLASS_SLOT = "SC_Glass"
GLASS_KEYS = {"glass_clear"}


def _slot_material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    return m


def hero_slot_name(family, variant):
    return "SC_Hero_%s_V%d" % (family, variant)


def assign_slots(ob, main_slot=ATLAS_SLOT):
    """Slot 0 = shared atlas material (or the hero material), slot 1 = transparent glass (only if the
    model has glass faces)."""
    me = ob.data
    me.materials.clear()
    me.materials.append(_slot_material(main_slot))
    mats = me.attributes["sc_mat"].data
    glass = {lib.INDEX[k] for k in GLASS_KEYS if k in lib.INDEX}
    has_glass = any(mats[p.index].value in glass for p in me.polygons)
    if has_glass:
        me.materials.append(_slot_material(GLASS_SLOT))
    for p in me.polygons:
        p.material_index = 1 if (has_glass and mats[p.index].value in glass) else 0
    return has_glass


def make_lod(ob, ratio, name):
    lod = geo.duplicate(ob, name)
    if ratio < 0.999:
        d = lod.modifiers.new("Dec", "DECIMATE")
        d.decimate_type = "COLLAPSE"
        d.ratio = ratio
        d.use_collapse_triangulate = True
        w = lod.modifiers.new("WN", "WEIGHTED_NORMAL")
        w.keep_sharp = True
        geo.apply_modifiers(lod)
    return lod


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def finish_model(ob, name, lods=(1.0, 0.45, 0.18), hero=None):
    """Atlas UVs, slots, LOD chain. Returns [lod0, lod1, ...] named name_LOD0..n.

    hero: None (shared atlas) or a callable(ob) -> slot name that bakes a unique texture set
    (textures/hero_bake.py) and leaves the unique UV map as the only UV map. LODs are decimated
    from that LOD0, so they share the UVs and the material."""
    uv.to_atlas(ob)
    slot = hero(ob) if hero else ATLAS_SLOT
    assign_slots(ob, slot)
    ob.name = name + "_LOD0"
    ob.data.name = ob.name
    chain = [ob]
    for i, r in enumerate(lods[1:], 1):
        chain.append(make_lod(ob, r, "%s_LOD%d" % (name, i)))
    return chain


def export(objects, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objects:
        o.select_set(True)
    with bpy.context.temp_override(selected_objects=objects, active_object=objects[0]):
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
            axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
            bake_space_transform=True, mesh_smooth_type="OFF", use_mesh_modifiers=True, use_tspace=False,
            use_triangles=True, use_custom_props=False, add_leaf_bones=False, bake_anim=False,
            path_mode="STRIP", embed_textures=False)
    return path
