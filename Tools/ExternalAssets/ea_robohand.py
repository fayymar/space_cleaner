"""Owner-approved first-person hands: "Sci-Fi Robo Hand" (erebus3d, Sketchfab, CC BY 4.0) -> two skinned hands for EvaHandRig.

blender -b --factory-startup --python Tools/ExternalAssets/ea_robohand.py -- --src <RH01/scene.gltf>
        [--out Assets/SpaceCleaner/Art/External/Hands] [--tris 26000] [--tex 2048] [--render <dir>]

Only technical adaptation of the ready-made model (no new art):
  * the pack is ONE left forearm + hand (4 vertex-limit chunks, 455k tris, no skeleton, no animation);
  * tiny loose parts (< 2.5 mm after scaling) are dropped, the mesh is decimated to a first-person budget;
  * it is scaled and re-framed to the EvaHandRig contract (Tools/AssetFactory/HANDS.md): hand root = wrist centre,
    Unity fingers +Z, thumb +Y, right palm -X, wrist -> middle fingertip ~0.215 m;
  * a 17-bone armature with the SAME names/hierarchy as the old gloves (hand, forearm, thumb/index/middle/ring/pinky _01.._03)
    is fitted to the model's own fingers (finger centre lines measured from the geometry), plus the locator wrist_screen_L
    on the LEFT forearm armour for the wrist computer;
  * skinning: every vertex belongs to exactly one bone (nearest finger segment / palm / forearm) and every small rigid
    piece (bbox < 35 mm) follows the majority bone of its vertices, so plates and joints move as hard parts;
  * the right hand is the vertex-mirrored left hand (same as the old gloves);
  * per-finger flex axes in Unity right-hand-root space are written to Hands.rig.json for EvaHandRig (they replace the
    old glove's measured axes only while this rig is used);
  * the pack's PBR maps are repacked for URP Lit; the "Orbitex" style variant lightens the grey shells and turns the
    graphite fabric/teal accents into the house palette (BaseMap), the untouched colours stay as BaseMap_Original.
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
    d = {"src": None, "out": "Assets/SpaceCleaner/Art/External/Hands", "tris": "26000", "tex": "2048", "render": None}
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


def kmeans1d(x, k, iters=40):
    c = np.quantile(x, np.linspace(0.1, 0.9, k))
    for _ in range(iters):
        lab = np.argmin(np.abs(x[:, None] - c[None, :]), axis=1)
        c = np.array([x[lab == i].mean() if np.any(lab == i) else c[i] for i in range(k)])
    return np.sort(c)


def slice_centre(Q, y, half=0.002):
    S = Q[np.abs(Q[:, 1] - y) < half]
    if len(S) < 3:
        return None
    return Vector(((S[:, 0].max() + S[:, 0].min()) / 2, y, (S[:, 2].max() + S[:, 2].min()) / 2))


CELL = 0.0015
LONG = ["pinky", "ring", "middle", "index"]   # low Z .. high Z (thumb side) in the LEFT glove frame


def raster_runs(V):
    """Palm-plane projection (Z across the palm, Y along the fingers) on a 1.5 mm grid, dilated by one cell.
    Returns (z0, y0, occupancy[ny, nz])."""
    z0, y0 = V[:, 2].min() - CELL, V[:, 1].min() - CELL
    iz = ((V[:, 2] - z0) / CELL).astype(int)
    iy = ((V[:, 1] - y0) / CELL).astype(int)
    occ = np.zeros((iy.max() + 3, iz.max() + 3), bool)
    occ[iy, iz] = True
    d = occ.copy()
    d[1:] |= occ[:-1]
    d[:-1] |= occ[1:]
    d[:, 1:] |= occ[:, :-1]
    d[:, :-1] |= occ[:, 1:]
    return z0, y0, d


def runs_of(row):
    r, start = [], None
    for i, v in enumerate(row):
        if v and start is None:
            start = i
        elif not v and start is not None:
            r.append((start, i - 1))
            start = None
    if start is not None:
        r.append((start, len(row) - 1))
    return r


def track_fingers(V):
    """Follows the four long fingers from the tips down the palm projection. Per finger: centre z per row (above its
    web), web y, tip y, and the half-width of its run. Only rows with y > 0.35 * HAND_LEN are considered."""
    sub = V[V[:, 1] > 0.35 * HAND_LEN]
    z0, _, occ = raster_runs(sub)
    y0 = sub[:, 1].min() - CELL
    ny = occ.shape[0]

    def runs(r):
        return [x for x in runs_of(occ[r]) if x[1] - x[0] >= 2]

    def near(rs, c):
        """The run containing c, or the closest one within 4 cells."""
        best, bd = None, 4.5
        for x in rs:
            d = 0 if x[0] <= c <= x[1] else min(abs(x[0] - c), abs(x[1] - c))
            if d < bd:
                best, bd = x, d
        return best

    # the highest row with four separate runs fixes the finger order
    start_row = next((r for r in range(ny - 1, -1, -1) if len(runs(r)) == 4), None)
    if start_row is None:
        raise SystemExit("RH: four fingers not found in the palm projection")
    rs4 = runs(start_row)
    tracks = {n: dict(rows={}, web=None, cur=(rs4[i][0] + rs4[i][1]) / 2) for i, n in enumerate(LONG)}
    # upward to each tip
    for n in LONG:
        c = tracks[n]["cur"]
        for r in range(start_row, ny):
            x = near(runs(r), c)
            if x is None:
                break
            c = (x[0] + x[1]) / 2
            tracks[n]["rows"][r] = (c, (x[1] - x[0]) / 2)
    # downward to each web: two fingers in one run, or a run wider than a finger = the palm
    for r in range(start_row - 1, -1, -1):
        rs = runs(r)
        hit = {}
        for n in LONG:
            t = tracks[n]
            if t["web"] is not None:
                continue
            x = near(rs, t["cur"])
            if x is None:
                t["web"] = y0 + r * CELL
                continue
            hit.setdefault(x, []).append(n)
        for x, ns in hit.items():
            if len(ns) > 1 or (x[1] - x[0]) * CELL > 0.030:
                for n in ns:
                    tracks[n]["web"] = y0 + r * CELL
            else:
                t = tracks[ns[0]]
                t["cur"] = (x[0] + x[1]) / 2
                t["rows"][r] = (t["cur"], (x[1] - x[0]) / 2)
    for n in LONG:
        if tracks[n]["web"] is None:
            tracks[n]["web"] = y0
    out = {}
    for n in LONG:
        t = tracks[n]
        rows = sorted(t["rows"])
        out[n] = dict(z=np.array([z0 + t["rows"][r][0] * CELL for r in rows]), y=np.array([y0 + r * CELL for r in rows]),
                      hw=np.array([t["rows"][r][1] * CELL for r in rows]), web=t["web"], tip=y0 + rows[-1] * CELL)
    return out


def finger_z(tr, y):
    """Centre z of a tracked finger at height y (clamped to its tracked range = straight below the web)."""
    return float(np.interp(y, tr["y"], tr["z"]))


def fit_bones(ob):
    """Bone heads/tails of the LEFT hand (glove frame) from the dense (not yet decimated) geometry."""
    V = verts_np(ob)
    B = {}
    T = track_fingers(V)
    info = {}
    for n in LONG:
        tr = T[n]
        web, tip_y = tr["web"], tr["tip"]
        mcp_y = web - 0.014
        L = tip_y - mcp_y
        ys = [mcp_y, mcp_y + 0.48 * L, mcp_y + 0.76 * L, tip_y]
        pts = []
        for y in ys:
            z = finger_z(tr, y)
            S = V[(np.abs(V[:, 1] - y) < 0.002) & (np.abs(V[:, 2] - z) < 0.006)]
            x = (S[:, 0].max() + S[:, 0].min()) / 2 if len(S) > 2 else 0.0
            pts.append(Vector((x, y, z)))
        info[n] = dict(web=round(float(web), 4), mcp=round(float(mcp_y), 4), tip=round(float(tip_y), 4),
                       z_tip=round(float(tr["z"][-1]), 4), rows=len(tr["y"]))
        for j in range(3):
            B["%s_0%d" % (n, j + 1)] = dict(head=pts[j], tail=pts[j + 1], parent="hand" if j == 0 else "%s_0%d" % (n, j))
    B["_tracks"] = T
    cz = [finger_z(T[n], T[n]["web"]) for n in LONG]
    # thumb: vertices on the thumb side of the index, below the finger tips; principal axis base -> tip
    T = V[(V[:, 2] > cz[3] + 0.016) & (V[:, 1] > 0.08 * HAND_LEN) & (V[:, 1] < 0.80 * HAND_LEN)]
    c0 = T.mean(0)
    u, s, vt = np.linalg.svd(T - c0, full_matrices=False)
    ax = vt[0] if vt[0][1] > 0 else -vt[0]
    t = (T - c0) @ ax
    lo, hi = np.quantile(t, 0.02), t.max()
    base = Vector(c0 + ax * lo)
    tipv = Vector(c0 + ax * hi)
    tp = [base.lerp(tipv, f) for f in (0.12, 0.45, 0.74, 1.0)]
    for j in range(3):
        B["thumb_0%d" % (j + 1)] = dict(head=tp[j], tail=tp[j + 1], parent="hand" if j == 0 else "thumb_0%d" % j)
    B["hand"] = dict(head=Vector((0, 0, 0)), tail=B["middle_01"]["head"].copy(), parent=None)
    B["forearm"] = dict(head=Vector((0, 0, 0)), tail=Vector((0, -0.12, 0)), parent="hand")
    info["thumb"] = dict(base=[round(x, 4) for x in base], tip=[round(x, 4) for x in tipv])
    print("RH_FIT", json.dumps(info))
    return B


def seg_dist(P_, a, b):
    a, b = np.array(a), np.array(b)
    d = b - a
    t = np.clip(((P_ - a) @ d) / max(1e-9, d @ d), 0, 1)
    return np.linalg.norm(P_ - (a + t[:, None] * d), axis=1)


def skin(ob, B):
    V = verts_np(ob)
    order = ["hand", "forearm"] + ["%s_0%d" % (f, j) for f in FINGERS for j in (1, 2, 3)]
    T = B["_tracks"]
    lab = np.zeros(len(V), int)   # hand
    # long fingers: inside the finger's own band of the palm projection, above its knuckle
    for f in LONG:
        tr = T[f]
        mcp = B[f + "_01"]["head"].y
        zc = np.interp(V[:, 1], tr["y"], tr["z"])
        hw = np.where(V[:, 1] > tr["web"], np.interp(V[:, 1], tr["y"], tr["hw"]) + 0.002, 0.010)
        on = (V[:, 1] > mcp - 0.002) & (np.abs(V[:, 2] - zc) < np.maximum(hw, 0.008))
        j = np.where(V[:, 1] < B[f + "_02"]["head"].y, 0, np.where(V[:, 1] < B[f + "_03"]["head"].y, 1, 2))
        lab[on] = order.index(f + "_01") + j[on]
    # thumb: near its chain and on the thumb side of the index finger
    cz_index = float(np.interp(T["index"]["web"], T["index"]["y"], T["index"]["z"]))
    D = np.stack([seg_dist(V, B["thumb_0%d" % j]["head"], B["thumb_0%d" % j]["tail"]) for j in (1, 2, 3)], 1)
    th = (D.min(1) < 0.016) & (V[:, 2] > cz_index + 0.006)
    lab[th] = order.index("thumb_01") + D.argmin(1)[th]
    lab[V[:, 1] < -0.004] = 1   # forearm: behind the wrist
    # rigid pieces follow their majority bone
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for c in components(bm):
        p = V[c]
        if np.linalg.norm(p.max(0) - p.min(0)) < 0.035:
            lab[c] = np.bincount(lab[c]).argmax()
    bm.free()
    ob.vertex_groups.clear()
    groups = [ob.vertex_groups.new(name=n) for n in order]
    for i, g in enumerate(groups):
        idx = np.nonzero(lab == i)[0].tolist()
        if idx:
            g.add(idx, 1.0, "REPLACE")
    counts = {n: int((lab == i).sum()) for i, n in enumerate(order)}
    print("RH_SKIN", json.dumps(counts))
    return order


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
    for f in FINGERS:
        d = U(B[f + "_01"]["tail"]) - U(B[f + "_01"]["head"]) if f == "thumb" else U(B[f + "_03"]["tail"]) - U(B[f + "_01"]["head"])
        d = d / np.linalg.norm(d)
        p = palm - d * (palm @ d)
        p /= np.linalg.norm(p)
        a = np.cross(d, p)
        axes.append([round(float(x), 4) for x in a / np.linalg.norm(a)])
    td = U(B["thumb_02"]["head"]) - U(B["thumb_01"]["head"])
    td = td / np.linalg.norm(td)
    return axes, [round(float(x), 4) for x in td]


def materials(src, out, size):
    info = P.gltf_materials(src)
    name, m = next(iter(info.items()))
    base_img, base = P.load_pixels(m["base"])
    base = P.resize_px(base, size)
    P.save_px(base, os.path.join(out, "RoboHand_BaseMap_Original.png"), srgb=True)
    # Orbitex variant: values are sRGB-encoded bytes (loaded as Non-Color = raw)
    rgb = base[..., :3]
    mx, mn = rgb.max(-1), rgb.min(-1)
    lum = rgb @ np.array([0.299, 0.587, 0.114])
    sat = np.where(mx > 1e-4, (mx - mn) / np.maximum(mx, 1e-4), 0)
    teal = (sat > 0.25) & (rgb[..., 2] > rgb[..., 0]) & (rgb[..., 1] > rgb[..., 0])
    grey = (~teal) & (lum > 0.32)
    dark = (~teal) & (lum <= 0.32)
    out_rgb = rgb.copy()
    # light-grey / white shells (keeps the pack's wear and detail through the luminance ratio)
    g = np.clip(0.42 + 0.5 * lum, 0, 0.8)
    out_rgb[grey] = (np.stack([g, g, g * 1.01], -1) * (rgb / np.maximum(lum[..., None], 1e-3)) ** 0.15)[grey]
    # graphite fabric / technical parts
    d = np.clip(0.10 + 0.9 * lum, 0, 0.3)
    out_rgb[dark] = np.stack([d, d * 1.02, d * 1.06], -1)[dark]
    # teal: bright strips -> Orbitex functional cyan-blue light; the rest of the teal panels -> graphite technical parts
    strips0 = teal & (sat > 0.45) & (lum > 0.38)
    panels = teal & ~strips0
    out_rgb[strips0] = np.stack([0.18 + 0.2 * lum, 0.62 + 0.3 * lum, 0.95 + 0.05 * lum], -1)[strips0]
    gp = np.clip(0.16 + 0.35 * lum, 0, 0.36)
    out_rgb[panels] = np.stack([gp, gp * 1.03, gp * 1.08], -1)[panels]
    styled = base.copy()
    styled[..., :3] = np.clip(out_rgb, 0, 1)
    P.save_px(styled, os.path.join(out, "RoboHand_BaseMap.png"), srgb=True)
    # emission: the cyan strips glow faintly (functional lighting)
    em = np.zeros_like(base)
    strips = teal & (sat > 0.45) & (lum > 0.38)   # only the bright light strips, not every teal-tinted panel
    em[..., :3] = np.where(strips[..., None], styled[..., :3] * 0.35, 0)
    em[..., 3] = 1
    P.save_px(em, os.path.join(out, "RoboHand_Emission.png"), srgb=True)
    bpy.data.images.remove(base_img)
    P.copy_as_png(m["normal"], os.path.join(out, "RoboHand_Normal.png"), size, False)
    # glTF metallicRoughness: G = roughness, B = metallic (R unused here -> no occlusion map from it)
    img, px = P.load_pixels(m["arm"])
    px = P.resize_px(px, size)
    ms = np.zeros_like(px)
    # in-game check (c1): the pack's maps read as chrome under the hand fill light -> painted/anodised metal instead
    ms[..., 0] = ms[..., 1] = ms[..., 2] = px[..., 2] * 0.45
    ms[..., 3] = (1.0 - px[..., 1]) * 0.6
    P.save_px(ms, os.path.join(out, "RoboHand_MetalSmooth.png"))
    r_mean = float(px[..., 0].mean())
    bpy.data.images.remove(img)
    print("RH_MAT", name, "R-channel mean %.3f" % r_mean, "teal px %.3f grey %.3f dark %.3f" % (teal.mean(), grey.mean(), dark.mean()))
    return dict(name="RoboHand", base="RoboHand_BaseMap.png", base_original="RoboHand_BaseMap_Original.png",
                normal="RoboHand_Normal.png", metal_smooth="RoboHand_MetalSmooth.png", emission="RoboHand_Emission.png")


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
    os.makedirs(out, exist_ok=True)
    ob = import_joined(a["src"])
    t_src = P.tri_count(ob)
    k = frame(ob)
    B = fit_bones(ob)
    decimate(ob, int(a["tris"]))
    order = skin(ob, B)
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
    export([arm_l, left], os.path.join(out, "RoboHandLeft.fbx"))
    export([arm_r, right], os.path.join(out, "RoboHandRight.fbx"))
    mat = materials(a["src"], out, int(a["tex"]))
    axes, twist = unity_axes(B)
    rec = dict(source_id="RH01", source_title="Sci-Fi Robo Hand", author="erebus3d",
               url="https://sketchfab.com/3d-models/sci-fi-robo-hand-fa86d3d3c2c9458ab47ae2238cf6dac2",
               license="CC BY 4.0", fbx_right="RoboHandRight.fbx", fbx_left="RoboHandLeft.fbx",
               source_triangles=t_src, triangles=P.tri_count(left), scale_k=round(k, 5), hand_len=HAND_LEN,
               flex_axes_right=axes, flex_axes_right_flat=[c for a_ in axes for c in a_], thumb_twist_axis_right=twist, material=mat,
               bones=order)
    with open(os.path.join(out, "Hands.rig.json"), "w", encoding="utf-8") as f:
        json.dump(rec, f, indent=1)
    print("RH_DONE tris/hand=%d axes=%s twist=%s" % (rec["triangles"], axes, twist))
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
