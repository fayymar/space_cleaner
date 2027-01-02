"""Owner-approved first-person hands: "Sci-Fi Robo Hand" (erebus3d, Sketchfab, CC BY 4.0) -> two skinned hands for EvaHandRig.

blender -b --factory-startup --python Tools/ExternalAssets/ea_robohand.py -- --src <RH01/scene.gltf>
        [--out Assets/SpaceCleaner/Art] [--tris 40000] [--tex 2048] [--render <dir>]

Only technical adaptation of the ready-made model (no new art):
  * the pack is ONE left forearm + hand (4 vertex-limit chunks, 455k tris, no skeleton, no animation);
  * tiny loose parts (< 2.5 mm after scaling) are dropped, the mesh is decimated to a first-person budget;
  * it is scaled and re-framed to the EvaHandRig contract (Tools/AssetFactory/HANDS.md): hand root = wrist centre,
    Unity fingers +Z, thumb +Y, right palm -X, wrist -> middle fingertip ~0.215 m;
  * a 17-bone armature with the SAME names/hierarchy as the old gloves (hand, forearm, thumb/index/middle/ring/pinky _01.._03)
    is fitted to the model's own joints (measured on it, JOINTS), plus the locator wrist_screen_L
    on the LEFT forearm armour for the wrist computer;
  * the four chunks are welded first (the decimation tore them along every UV seam otherwise);
  * skinning: smooth around each joint; armour follows its own finger only, palm plates stay with the palm;
  * the right hand is the vertex-mirrored left hand (same as the old gloves);
  * per-finger flex axes in Unity right-hand-root space are printed (RH_DONE); EvaHandRig.cs holds them (RoboFlexAxisRight);
  * the pack's PBR maps are repacked for URP Lit; the base map gets the suit's white and dark.
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ea_prepare as P  # noqa: E402

FINGERS = ["thumb", "index", "middle", "ring", "pinky"]
HAND_LEN = 0.215        # wrist centre -> middle fingertip (old glove 0.203 m; the robotic hand is a little bulkier)
FOREARM_KEEP = 0.30     # metres of forearm kept behind the wrist (old sleeve ran to 0.405 m)


def cli():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    d = {"src": None, "out": "Assets/SpaceCleaner/Art", "tris": "40000", "tex": "2048", "render": None}
    for i, v in enumerate(a):
        if v.startswith("--") and v[2:] in d and i + 1 < len(a):
            d[v[2:]] = a[i + 1]
    return d


def verts_np(ob):
    co = np.empty(len(ob.data.vertices) * 3)
    ob.data.vertices.foreach_get("co", co)
    return co.reshape(-1, 3)


def components(bm):
    """Connected vertex components -> list of index arrays."""
    bm.verts.ensure_lookup_table()
    seen = np.zeros(len(bm.verts), bool)
    out = []
    for v in bm.verts:
        if seen[v.index]:
            continue
        st, comp = [v], []
        seen[v.index] = True
        while st:
            x = st.pop()
            comp.append(x.index)
            for e in x.link_edges:
                w = e.other_vert(x)
                if not seen[w.index]:
                    seen[w.index] = True
                    st.append(w)
        out.append(np.array(comp))
    return out


def import_joined(src):
    P.reset()
    bpy.ops.import_scene.gltf(filepath=src)
    objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for o in objs:
        mw = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = mw
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    for o in list(bpy.context.scene.objects):
        if o != ob:
            bpy.data.objects.remove(o, do_unlink=True)
    ob.name = ob.data.name = "RoboHand"
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def frame(ob):
    """Pack frame (measured): fingers +Y, palm -Z, thumb +X, a LEFT hand. -> wrist at origin, scaled, glove frame
    (Blender: fingers +Y, LEFT palm +X, thumb +Z), forearm cut FOREARM_KEEP behind the wrist."""
    V = verts_np(ob)
    tip_y = V[:, 1].max()
    # wrist: narrowest section between the bracer and the palm (pack y 0.06..0.12)
    best = None
    for y0 in np.arange(0.086, 0.114, 0.004):   # the bracer ends at pack y ~0.09, the palm plate starts at ~0.10
        S = V[(V[:, 1] >= y0) & (V[:, 1] < y0 + 0.004)]
        if len(S) < 50:
            continue
        w = (S[:, 0].max() - S[:, 0].min()) * (S[:, 2].max() - S[:, 2].min())
        if best is None or w < best[0]:
            best = (w, y0 + 0.002, S)
    _, wy, S = best
    wc = Vector(((S[:, 0].max() + S[:, 0].min()) / 2, wy, (S[:, 2].max() + S[:, 2].min()) / 2))
    k = HAND_LEN / (tip_y - wy)
    m = Matrix.Rotation(math.radians(-90), 4, "Y") @ Matrix.Scale(k, 4) @ Matrix.Translation(-wc)
    ob.data.transform(m)
    ob.data.update()
    # the pack's forearm runs a few degrees off: bring its far end onto the axis of the wrist (the projector and the sleeve sit on it)
    V = verts_np(ob)
    end = V[V[:, 1] < -0.25]
    V[:, [0, 2]] += np.maximum(0, -V[:, 1:2]) / 0.27 * -((end.max(0) + end.min(0)) / 2)[[0, 2]]
    ob.data.vertices.foreach_set("co", V.ravel())
    ob.data.update()
    # cut the forearm
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    kill = [v for v in bm.verts if v.co.y < -FOREARM_KEEP]
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    # drop tiny loose parts (bolts, cables smaller than 2.5 mm): invisible at first-person distance
    bm.verts.ensure_lookup_table()
    co = np.array([v.co[:] for v in bm.verts])
    small = []
    for c in components(bm):
        p = co[c]
        if np.linalg.norm(p.max(0) - p.min(0)) < 0.0025:
            small.extend(c.tolist())
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.verts[i] for i in small], context="VERTS")
    bm.to_mesh(ob.data)
    bm.free()
    print("RH_FRAME wrist_pack_y=%.3f scale=%.4f removed_small_verts=%d" % (wy, k, len(small)))
    return k


def decimate(ob, cap):
    t0 = P.tri_count(ob)
    tm = ob.modifiers.new("tri", "TRIANGULATE")
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=tm.name)
    t0 = P.tri_count(ob)
    if t0 > cap:
        dm = ob.modifiers.new("dec", "DECIMATE")
        dm.ratio = cap / t0
        dm.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=dm.name)
    print("RH_DECIMATE %d -> %d tris" % (t0, P.tri_count(ob)))


# Joint centres of the model, measured on it (LEFT glove frame, metres): knuckle, middle joint, last joint, fingertip.
# The model shows them: round knuckle caps on the back, a hatch over every middle joint, a cap on every last one.
# Across the palm (z) and along the fingers (y); the depth (x) is taken from the geometry.
JOINTS = {
    "index": [(0.0294, 0.0947), (0.0279, 0.1590), (0.0253, 0.1880), (0.0250, 0.2073)],
    "middle": [(-0.0017, 0.0947), (-0.0051, 0.1620), (-0.0088, 0.1930), (-0.0094, 0.2148)],
    "ring": [(-0.0320, 0.0880), (-0.0395, 0.1505), (-0.0452, 0.1810), (-0.0469, 0.2013)],
    "pinky": [(-0.0568, 0.0793), (-0.0673, 0.1280), (-0.0735, 0.1530), (-0.0746, 0.1683)],
}
THUMB = [(0.0200, 0.0250, 0.0560), (0.0290, 0.0670, 0.0640), (0.0410, 0.0960, 0.0735), (0.0530, 0.1186, 0.0800)]
LONG = ["index", "middle", "ring", "pinky"]


def fit_bones(ob):
    """Bone heads/tails of the LEFT hand (glove frame)."""
    V = verts_np(ob)
    B = {}
    for n in LONG:
        x = {}
        for j in (1, 2, 3):
            z, y = JOINTS[n][j]
            yy = min(y, JOINTS[n][3][1] - 0.006)
            S = V[(np.abs(V[:, 1] - yy) < 0.002) & (np.abs(V[:, 2] - z) < 0.008)]
            x[j] = float(S[:, 0].max() + S[:, 0].min()) / 2
        (_, y1), (_, y2) = JOINTS[n][1], JOINTS[n][2]
        x[0] = x[1] + (x[1] - x[2]) * (y1 - JOINTS[n][0][1]) / (y2 - y1) * 0.5   # the finger runs on, flatter, into the palm
        pts = [Vector((x[j], JOINTS[n][j][1], JOINTS[n][j][0])) for j in range(4)]
        for j in range(3):
            B["%s_0%d" % (n, j + 1)] = dict(head=pts[j], tail=pts[j + 1], parent="hand" if j == 0 else "%s_0%d" % (n, j))
    for j in range(3):
        B["thumb_0%d" % (j + 1)] = dict(head=Vector(THUMB[j]), tail=Vector(THUMB[j + 1]), parent="hand" if j == 0 else "thumb_0%d" % j)
    B["hand"] = dict(head=Vector((0, 0, 0)), tail=B["middle_01"]["head"].copy(), parent=None)
    B["forearm"] = dict(head=Vector((0, 0, 0)), tail=Vector((0, -0.12, 0)), parent="hand")
    print("RH_FIT", json.dumps({n: [round(c, 4) for c in b["head"]] for n, b in B.items()}))
    return B


def smooth(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


def seg_dist(P_, a, b):
    a, b = np.array(a), np.array(b)
    d = b - a
    t = np.clip(((P_ - a) @ d) / max(1e-9, d @ d), 0, 1)
    return np.linalg.norm(P_ - (a + t[:, None] * d), axis=1)


def chain_weights(V, bones, widths):
    """Share of (palm, joint 1, joint 2, joint 3) for every vertex if it belonged to this finger: smooth around each joint."""
    d = [np.array(b["tail"] - b["head"]) for b in bones]
    d = [v / np.linalg.norm(v) for v in d]
    w = []
    for j, b in enumerate(bones):
        n = d[j] if j == 0 else d[j - 1] + d[j]
        n = n / np.linalg.norm(n)
        w.append(smooth((V - np.array(b["head"])) @ n / widths[j] + 0.5))
    return np.stack([1 - w[0], w[0] * (1 - w[1]), w[0] * w[1] * (1 - w[2]), w[0] * w[1] * w[2]], 1)


def skin(ob, B):
    """Smooth weights. A finger's armour is one connected part and follows that finger only; the fabric glove under it is
    shared by neighbouring fingers near the webs; the plates and discs of the palm stay with the palm."""
    V = verts_np(ob)
    order = ["hand", "forearm"] + ["%s_0%d" % (f, j) for f in FINGERS for j in (1, 2, 3)]
    chain = {f: [B["%s_0%d" % (f, j)] for j in (1, 2, 3)] for f in FINGERS}
    share = {f: chain_weights(V, chain[f], (0.030, 0.016, 0.012) if f == "thumb" else (0.018, 0.013, 0.009)) for f in FINGERS}
    dist = np.stack([np.min([seg_dist(V, b["head"], b["tail"]) for b in chain[f]], axis=0) for f in FINGERS], 1)
    near = np.exp(-(dist - dist.min(1, keepdims=True)) / 0.0015)
    near /= near.sum(1, keepdims=True)
    own = np.zeros_like(near)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    armour = []
    for c in components(bm):
        p = V[c]
        lo, hi = p.min(0), p.max(0)
        if hi[1] > 0.15 and lo[1] > 0.07 or (lo[1] > 0.01 and hi[2] > 0.085):   # one finger's (or the thumb's) armour
            f = int(np.bincount(dist[c].argmin(1)).argmax())
            own[c, f] = 1
            armour.append(FINGERS[f])
        elif hi[1] > 0.19:                                                      # the fabric glove
            own[c] = near[c]
    bm.free()
    if sorted(armour) != sorted(FINGERS):
        raise SystemExit("RH: finger armour not recognised: %s" % armour)
    W = np.zeros((len(V), len(order)))
    for i, f in enumerate(FINGERS):
        W[:, 0] += own[:, i] * share[f][:, 0]
        for j in range(3):
            W[:, 2 + i * 3 + j] += own[:, i] * share[f][:, j + 1]
    W[:, 0] += 1 - W.sum(1)
    fore = smooth((0.006 - V[:, 1]) / 0.040)   # the wrist
    W[:, 1] = W[:, 0] * fore
    W[:, 0] *= 1 - fore
    W[W < 0.01] = 0
    top = np.sort(W, 1)[:, -4][:, None]
    W[W < top] = 0
    W /= W.sum(1, keepdims=True)
    ob.vertex_groups.clear()
    for i, n in enumerate(order):
        g = ob.vertex_groups.new(name=n)
        for v in np.nonzero(W[:, i])[0]:
            g.add([int(v)], float(W[v, i]), "REPLACE")
    print("RH_SKIN", json.dumps({n: round(float(W[:, i].sum())) for i, n in enumerate(order)}))


def screen_point(ob):
    """wrist_screen_L: on the LEFT forearm armour, ~55 mm behind the wrist, along the old screen normal
    (left hand-root Unity (-0.766, 0.643, 0) = Blender (-0.766, 0, 0.643))."""
    n = Vector((-0.766, 0.0, 0.643)).normalized()
    origin = Vector((0.0, -0.055, 0.0))
    bvh_hit = None
    o = origin + n * 0.2
    deps = bpy.context.evaluated_depsgraph_get()
    hit, loc, nrm, _, _, _ = bpy.context.scene.ray_cast(deps, o, -n)
    if hit:
        bvh_hit = loc
    p = (bvh_hit if bvh_hit is not None else origin + n * 0.045) + n * 0.002
    print("RH_SCREEN", tuple(round(x, 4) for x in p), "hit" if bvh_hit is not None else "fallback")
    return p, n


def build_armature(B, sfx, mirror, screen=None):
    data = bpy.data.armatures.new("RoboHand" + sfx + "_Rig")
    arm = bpy.data.objects.new(data.name, data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")

    def mp(v):
        return Vector((-v.x if mirror else v.x, v.y, v.z))
    for n in ["hand", "forearm"] + ["%s_0%d" % (f, j) for f in FINGERS for j in (1, 2, 3)]:
        b = B[n]
        eb = data.edit_bones.new(n + sfx)
        eb.head, eb.tail = mp(b["head"]), mp(b["tail"])
        eb.use_deform = True
        if b["parent"]:
            eb.parent = data.edit_bones[b["parent"] + sfx]
    if screen is not None:
        p, nrm = screen
        eb = data.edit_bones.new("wrist_screen" + sfx)
        eb.head = mp(p)
        eb.tail = mp(p + nrm * 0.02)
        eb.use_deform = True
        eb.parent = data.edit_bones["forearm" + sfx]
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def unity_axes(B):
    """Flex axes for EvaHandRig in RIGHT hand-root Unity space: axis = cross(d, palm) with d the finger direction
    (Unity AngleAxis(+a, axis) * d -> palm). Right = mirror X of the left glove frame; Blender (x,y,z) -> Unity (x,z,y)."""
    def U(v):   # left Blender glove frame -> right Unity hand-root frame
        return np.array([-v.x, v.z, v.y])
    palm = np.array([-1.0, 0.0, 0.0])
    axes = []
    for f in LONG:
        d = U(B[f + "_03"]["tail"]) - U(B[f + "_01"]["head"])
        d = d / np.linalg.norm(d)
        p = palm - d * (palm @ d)
        a = np.cross(d, p)
        axes.append(a / np.linalg.norm(a))
    # the thumb lies as on the suit glove, so it takes that glove's axis (HANDS.md: it closes over the palm), square to this thumb
    td = U(B["thumb_03"]["head"]) - U(B["thumb_01"]["head"])
    td = td / np.linalg.norm(td)
    ta = np.array([0.645, -0.464, 0.607])
    ta = ta - td * (ta @ td)
    axes.insert(0, ta / np.linalg.norm(ta))
    return [[round(float(x), 4) for x in a] for a in axes], [round(float(-x), 4) for x in td]   # twist axis: HANDS.md, minus the bone


def materials(src, out, size):
    info = P.gltf_materials(src)
    name, m = next(iter(info.items()))
    base_img, base = P.load_pixels(m["base"])
    base = P.resize_px(base, size)
    # owner's choice, 02.01.2027 ("1. Sci-Fi Robo Hand, in our colours"): the coloured plates of the pack become the white of the
    # suit, everything else the dark of its joints
    rgb = base[..., :3]
    lin = np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)
    k = np.clip((lin.max(-1) - lin.min(-1) - 0.10) / 0.12, 0, 1)[..., None]
    col = (1 - k) * np.array([0.045, 0.050, 0.058]) + k * np.array([0.68, 0.67, 0.63])
    styled = base.copy()
    styled[..., :3] = np.where(col <= 0.0031308, col * 12.92, 1.055 * col ** (1 / 2.4) - 0.055)
    P.save_px(styled, os.path.join(out, "Textures/Hero/Gear_RoboHand_BaseColor.png"), srgb=True)
    bpy.data.images.remove(base_img)
    P.copy_as_png(m["normal"], os.path.join(out, "Textures/Hero/Gear_RoboHand_Normal.png"), size, False)
    # glTF metallicRoughness: G = roughness, B = metallic (R unused here -> no occlusion map from it)
    img, px = P.load_pixels(m["arm"])
    px = P.resize_px(px, size)
    ms = np.zeros_like(px)
    # painted armour: hardly metallic, a little duller than the pack (it read as chrome under the hand fill light)
    ms[..., 0] = ms[..., 1] = ms[..., 2] = 0.1
    ms[..., 3] = (1.0 - px[..., 1]) * 0.8
    P.save_px(ms, os.path.join(out, "Textures/Hero/Gear_RoboHand_MetallicSmoothness.png"))
    r_mean = float(px[..., 0].mean())
    bpy.data.images.remove(img)
    print("RH_MAT", name, "R-channel mean %.3f" % r_mean, "white %.3f" % k.mean())


def export(objs, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
        axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False, mesh_smooth_type="OFF", use_mesh_modifiers=False, use_tspace=False,
        use_triangles=True, use_custom_props=False, add_leaf_bones=False, primary_bone_axis="Y",
        secondary_bone_axis="X", use_armature_deform_only=True, armature_nodetype="NULL", bake_anim=False,
        path_mode="STRIP", embed_textures=False)


def main():
    a = cli()
    out = os.path.abspath(a["out"])
    for d in ("Models/Rigged", "Textures/Hero"):
        os.makedirs(os.path.join(out, d), exist_ok=True)
    ob = import_joined(a["src"])
    frame(ob)
    B = fit_bones(ob)
    decimate(ob, int(a["tris"]))
    skin(ob, B)
    screen = screen_point(ob)
    # left hand = the pack itself
    for poly in ob.data.polygons:
        poly.material_index = 0
    while len(ob.data.materials) > 1:
        ob.data.materials.pop()
    ob.data.materials[0].name = "RoboHand"
    left = ob
    left.name = left.data.name = "RoboHandLeft_Mesh"
    for g in left.vertex_groups:
        g.name = g.name + "_L"
    arm_l = build_armature(B, "_L", False, screen)
    # right hand: vertex-mirrored copy
    right = left.copy()
    right.data = left.data.copy()
    bpy.context.scene.collection.objects.link(right)
    right.name = right.data.name = "RoboHandRight_Mesh"
    right.data.transform(Matrix.Scale(-1, 4, Vector((1, 0, 0))))
    right.data.flip_normals()
    for g in right.vertex_groups:
        g.name = g.name[:-2] + "_R"
    arm_r = build_armature(B, "_R", True, None)
    for mesh, arm in ((left, arm_l), (right, arm_r)):
        mesh.parent = arm
        md = mesh.modifiers.new("arm", "ARMATURE")
        md.object = arm
    export([arm_l, left], os.path.join(out, "Models/Rigged/RoboHandLeft.fbx"))
    export([arm_r, right], os.path.join(out, "Models/Rigged/RoboHandRight.fbx"))
    materials(a["src"], out, int(a["tex"]))
    axes, twist = unity_axes(B)
    print("RH_DONE tris/hand=%d axes=%s twist=%s" % (P.tri_count(left), axes, twist))
    if a["render"]:
        right.hide_render = True   # the mirrored right hand occupies the mirrored space: keep only the posed left
        render_check(left, arm_l, B, a["render"])


# --------------------------------------------------------------------------------------------- check renders
POSES = {  # subset of EvaHandRig.Poses (degrees per finger joint, thumb..pinky)
    "Open": [[0, 0, 0]] * 5,
    "Relaxed": [[24, 12, 16], [12, 20, 12], [16, 26, 15], [20, 30, 17], [24, 34, 19]],
    "MagnetGrip": [[30, 10, 4], [24, 54, 38], [68, 47, 34], [66, 46, 33], [57, 40, 28]],
    "Fist": [[28, 34, 34], [86, 100, 58], [88, 102, 58], [88, 102, 58], [88, 98, 56]],
    "Point": [[26, 30, 26], [2, 4, 2], [84, 100, 56], [86, 100, 56], [86, 96, 54]],
}


def render_check(mesh, arm, B, out_dir):
    """LEFT hand posed with the same rule as EvaHandRig (rotation about the flex axis in hand space)."""
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 520, 520
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.57, 0.6, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 1.4
    cd = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    cd.type = "ORTHO"
    cd.ortho_scale = 0.34
    axes, _ = unity_axes(B)
    # Unity right-root axis -> left Blender glove frame: right->left (x,-y,-z) in Unity, then Unity (x,y,z) -> Blender (x,z,y)
    ax_bl = [Vector((a_[0], -a_[2], -a_[1])) for a_ in axes]
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    for pname, pose in POSES.items():
        for fi, f in enumerate(FINGERS):
            for j in range(3):
                pb = arm.pose.bones["%s_0%d_L" % (f, j + 1)]
                pb.rotation_mode = "QUATERNION"
                # rotation about a hand-space axis, expressed in the bone's local rest space
                rest = pb.bone.matrix_local.to_3x3()
                ax_local = (rest.inverted() @ ax_bl[fi]).normalized()
                from mathutils import Quaternion
                # Unity (left-handed) -> Blender is a reflection: the polar-mapped axis keeps, the angle flips
                pb.rotation_quaternion = Quaternion(ax_local, -math.radians(pose[fi][j]))
        bpy.context.view_layer.update()
        tgt = Vector((0.0, 0.10, 0.0))
        for vn, eye, up in (("palm", Vector((1, 0, 0)), Vector((0, 1, 0))), ("profile", Vector((0, 0, 1)), Vector((1, 0, 0))),
                            ("back", Vector((-1, 0, 0)), Vector((0, 1, 0)))):
            z = eye.normalized()
            x = up.cross(z).normalized()
            y = z.cross(x)
            m = Matrix((x, y, z)).transposed().to_4x4()
            m.translation = tgt + z * 1.0
            cam.matrix_world = m
            sc.render.filepath = os.path.join(out_dir, "robohand_%s_%s.png" % (pname, vn))
            bpy.ops.render.render(write_still=True)
    bpy.ops.object.mode_set(mode="OBJECT")


if __name__ == "__main__":
    main()
