"""
V2.4 ready-made models approved by the owner (ThirdParty/ApprovedAssets/V24/Models) -> committed art-library families.

The geometry and the textures stay the author's; this only places the model in the game's convention (Blender +Y = Unity +Z forward),
scales it, adds an LOD1 and repacks the maps the way Unity's URP Lit reads them:
  Assets/SpaceCleaner/Art/Models/<group>/<Family>.fbx              meshes <Family>_V0_LOD0 / _LOD1
  Assets/SpaceCleaner/Art/Textures/Hero/<Family>_BaseColor / _Normal / _MetallicSmoothness / _Occlusion / _Emission.png
Roles are listed in Art/art_roles.txt; ArtLibraryBuilder makes the materials and the library entry.

Run:  blender -b --python Tools/V2/build_v24_models.py -- <Family> [<Family> ...]
"""
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "ThirdParty", "ApprovedAssets", "V24", "Models")
ART = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art")

SPECS = {
    # QUANTUM-01 A. The source barrel points to -Y. Origin = centre of the pistol grip (tool convention), 0.46 m long.
    # The source has no emission map: the portal and the lamps are painted into the base colour, so the glow is masked from it.
    "Tool_QuantumRelay": dict(src="QUANTUM-01-A/sci-fi-energy-blaster-pistol.glb", group="Tools", yaw=180.0,
                              origin=(0.0, 0.735, -0.13), length=0.46, glow=0.45),
}


def pixels(img, size=None):
    if size and tuple(img.size) != (size, size):
        img = img.copy()
        img.scale(size, size)
    w, h = img.size
    a = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(h, w, 4)


def save(a, name, alpha=False):
    h, w = a.shape[:2]
    out = np.ones((h, w, 4), dtype=np.float32)
    out[..., :a.shape[2]] = np.clip(a, 0.0, 1.0)
    img = bpy.data.images.new(name, w, h, alpha=alpha, float_buffer=False, is_data=True)  # raw 8-bit values, no colour conversion
    img.alpha_mode = "CHANNEL_PACKED" if alpha else "NONE"
    img.pixels.foreach_set(out.ravel())
    img.file_format = "PNG"
    img.filepath_raw = os.path.join(ART, "Textures", "Hero", name + ".png")
    img.save()


def linked_image(mat, socket):
    """The image that feeds a Principled input, through normal-map / separate-colour nodes."""
    todo, seen = [l.from_node for l in mat.node_tree.nodes["Principled BSDF"].inputs[socket].links], set()
    while todo:
        n = todo.pop()
        if n.type == "TEX_IMAGE":
            return n.image
        if n.name not in seen:
            seen.add(n.name)
            todo += [l.from_node for i in n.inputs for l in i.links]
    return None


def textures(fam, mat, spec):
    base = pixels(linked_image(mat, "Base Color"))[..., :3]
    save(base, fam + "_BaseColor")
    save(pixels(linked_image(mat, "Normal"))[..., :3], fam + "_Normal")
    orm = pixels(linked_image(mat, "Roughness"))
    save(np.dstack([orm[..., 2], orm[..., 2], orm[..., 2], 1.0 - orm[..., 1]]), fam + "_MetallicSmoothness", alpha=True)
    save(np.repeat(orm[..., :1], 3, axis=2), fam + "_Occlusion")
    if "glow" in spec:
        r, b = base[..., 0], base[..., 2]
        m = np.clip((np.abs(b - r) - 0.30) / 0.25, 0.0, 1.0)
        # the pale centre of the portal is hardly saturated: bright pixels with a blue cast count too
        m = np.maximum(m, np.clip((b - 0.80) / 0.12, 0.0, 1.0) * np.clip((b - r - 0.08) / 0.10, 0.0, 1.0))
        save(base * m[..., None] * spec["glow"], fam + "_Emission")
    elif linked_image(mat, "Emission Color") is not None:
        save(pixels(linked_image(mat, "Emission Color"))[..., :3] * spec.get("emission", 1.0), fam + "_Emission")


def build(fam):
    spec = SPECS[fam]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, *spec["src"].split("/")))
    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.data.materials]
    assert len(meshes) == 1, [o.name for o in meshes]
    ob = meshes[0]
    ob.data.transform(ob.matrix_world)
    ob.parent = None
    ob.matrix_world = Matrix.Identity(4)
    v = [p.co for p in ob.data.vertices]
    lo = Vector([min(p[i] for p in v) for i in range(3)])
    hi = Vector([max(p[i] for p in v) for i in range(3)])
    k = spec["length"] / (hi.y - lo.y)
    origin = Vector(spec["origin"]) if "origin" in spec else (lo + hi) * 0.5
    ob.data.transform(Matrix.Scale(k, 4) @ Matrix.Rotation(np.radians(spec.get("yaw", 0.0)), 4, "Z") @ Matrix.Translation(-origin))
    ob.name = ob.data.name = fam + "_V0_LOD0"
    textures(fam, ob.data.materials[0], spec)

    lod1 = ob.copy()
    lod1.data = ob.data.copy()
    bpy.context.scene.collection.objects.link(lod1)
    d = lod1.modifiers.new("lod", "DECIMATE")
    d.ratio = 0.5
    bpy.context.view_layer.objects.active = lod1
    with bpy.context.temp_override(object=lod1, active_object=lod1, selected_objects=[lod1]):
        bpy.ops.object.modifier_apply(modifier="lod")
    lod1.name = lod1.data.name = fam + "_V0_LOD1"

    for o in bpy.data.objects:
        o.select_set(o in (ob, lod1))
    bpy.context.view_layer.objects.active = ob
    path = os.path.join(ART, "Models", spec["group"], fam + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, mesh_smooth_type="OFF", use_mesh_modifiers=True,
        use_tspace=False, use_triangles=True, use_custom_props=False, add_leaf_bones=False, bake_anim=False, path_mode="STRIP",
        embed_textures=False)
    for o in (ob, lod1):
        c = [p.co for p in o.data.vertices]
        print("V24_MODEL", o.name, "tris", sum(len(p.vertices) - 2 for p in o.data.polygons),
              "unity min", [round(min(p[i] for p in c), 3) for i in (0, 2, 1)], "max", [round(max(p[i] for p in c), 3) for i in (0, 2, 1)])


for name in sys.argv[sys.argv.index("--") + 1:]:
    build(name)
