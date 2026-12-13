"""
SPACE CLEANER - rigged first-person EVA gloves (A4), standalone Blender script:

  blender -b --factory-startup --python Tools/AssetFactory/build_hands.py -- [--no-render] [--only R|L]

Builds a RIGHT and a LEFT EVA glove with the orange suit sleeve, a skinned armature and exports one
FBX per hand (mesh + armature, triangulated, no animation, rest pose = relaxed open hand):

  Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandRight.fbx
  Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandLeft.fbx

Preview renders (Cycles, review images, not game screenshots):

  docs/art/renders/Gear_HandRight.jpg     rest pose + magnet grip, 3 views
  docs/art/renders/Gear_HandLeft.jpg      the same for the left hand
  docs/art/renders/Gear_Hand_Poses.jpg    rows (top to bottom): open, magnet grip, cutter grip, fist
  docs/art/renders/Gear_Hand_GripTest.jpg right hand holding Tool_Magnet V0 / Tool_Cutter V0 + first-person camera

Conventions (see Tools/AssetFactory/HANDS.md for the full rig documentation and pose tables):
  * hand space (Blender): wrist = origin, fingers +Y (Unity +Z), thumb side +Z (Unity +Y),
    right palm faces -X, left palm faces +X ("hand-shake" orientation, the pistol-grip orientation).
  * every finger/thumb bone: local Y along the bone, local Z towards the palm/pad side,
    local X = flex axis, POSITIVE X rotation = flex (curl) on BOTH hands. Left hand: negate Y/Z angles.
  * the left hand is generated from the right-hand design by mirroring the vertex positions BEFORE the
    faces are finalised (winding recomputed, normals rebuilt): no negative scale anywhere.
  * materials: per-face `sc_mat` attribute -> atlas UVs (core/uv.py) -> one slot "SC_Atlas".
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

from core import geo, uv  # noqa: E402
from export import fbx as fbx_slots  # noqa: E402  (assign_slots only; this script writes its own FBX)
from materials import library as lib  # noqa: E402
from rendering import preview  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art", "Textures")
OUT = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art", "Models", "Rigged")
RENDERS = os.path.join(ROOT, "docs", "art", "renders")

V = Vector
TAU = 2.0 * math.pi

# =====================================================================================
# Design data (RIGHT hand, metres, hand space). The left hand mirrors x.
# =====================================================================================

PALM_DIR = V((-1.0, 0.0, 0.0))  # right palm normal

# name, MCP joint centre, spread (deg, + = towards the thumb), phalanx lengths,
# radii at MCP / PIP / DIP / tip, rest flex (deg) at MCP / PIP / DIP (relaxed open hand)
FINGERS = [
    ("index", (-0.0015, 0.0885, 0.0318), 5.0, (0.0430, 0.0265, 0.0225), (0.0113, 0.0105, 0.0098, 0.0091), (5.0, 9.0, 6.0)),
    ("middle", (-0.0015, 0.0930, 0.0105), 1.0, (0.0465, 0.0295, 0.0240), (0.0116, 0.0108, 0.0100, 0.0093), (6.0, 10.0, 6.0)),
    ("ring", (-0.0010, 0.0895, -0.0102), -3.0, (0.0440, 0.0280, 0.0230), (0.0111, 0.0103, 0.0096, 0.0089), (7.0, 11.0, 7.0)),
    ("pinky", (0.0000, 0.0815, -0.0292), -8.0, (0.0350, 0.0215, 0.0200), (0.0099, 0.0092, 0.0086, 0.0081), (9.0, 12.0, 8.0)),
]
# thumb: CMC joint, metacarpal direction, pad direction (projected), lengths, radii, rest flex (thumb_01..03)
THUMB = dict(cmc=(-0.0080, 0.0150, 0.0200), dir=(-0.36, 0.74, 0.57), pad=(-0.75, -0.10, -0.65),
             lens=(0.0440, 0.0330, 0.0270), radii=(0.0158, 0.0128, 0.0116, 0.0103), rest=(0.0, 10.0, 12.0))

FINGER_NAMES = ["thumb"] + [f[0] for f in FINGERS]

# Pose tables: bone -> (x = flex, y = twist, z = side swing) in degrees, bone local space, RIGHT hand.
# Left hand: same x, negated y and z. Missing bones = 0. Rest pose = "open".
POSES = {
    "open": {},
    "magnet_grip": {
        "index_01": (9, 0, 2), "index_02": (84, 0, 0), "index_03": (48, 0, 0),
        "middle_01": (79, 0, -1), "middle_02": (24, 0, 0), "middle_03": (60, 0, 0),
        "ring_01": (73, 0, -2), "ring_02": (24, 0, 0), "ring_03": (50, 0, 0),
        "pinky_01": (61, 0, -3), "pinky_02": (8, 0, 0), "pinky_03": (35, 0, 0),
        "thumb_01": (6, 4, 14), "thumb_02": (6, 0, 0), "thumb_03": (34, 0, 0),
    },
    "cutter_grip": {
        "index_01": (18, 0, 2), "index_02": (75, 0, 0), "index_03": (66, 0, 0),
        "middle_01": (81, 0, -1), "middle_02": (26, 0, 0), "middle_03": (62, 0, 0),
        "ring_01": (75, 0, -2), "ring_02": (26, 0, 0), "ring_03": (52, 0, 0),
        "pinky_01": (63, 0, -3), "pinky_02": (10, 0, 0), "pinky_03": (37, 0, 0),
        "thumb_01": (2, 0, 9), "thumb_02": (4, 0, 0), "thumb_03": (22, 0, 0),
    },
    "fist": {
        "index_01": (88, 0, 0), "index_02": (100, 0, 0), "index_03": (62, 0, 0),
        "middle_01": (90, 0, -1), "middle_02": (102, 0, 0), "middle_03": (62, 0, 0),
        "ring_01": (90, 0, -3), "ring_02": (102, 0, 0), "ring_03": (62, 0, 0),
        "pinky_01": (90, 0, -6), "pinky_02": (98, 0, 0), "pinky_03": (60, 0, 0),
        "thumb_01": (10, -28, -4), "thumb_02": (24, 0, 0), "thumb_03": (46, 0, 0),
    },
}

# Pistol-grip placement (shared by Tool_Magnet and Tool_Cutter): the tool origin (grip centre) in
# RIGHT hand space and the extra rotation of the hand around the grip. Filled in from the grip test.
GRIP_POINT_HAND = V((-0.0420, 0.0540, -0.0060))
GRIP_TILT = -14.0  # the tools' grips lean 14 deg (top forward) around X


# =====================================================================================
# Small maths helpers
# =====================================================================================

def rot(v, axis, deg):
    return Matrix.Rotation(math.radians(deg), 3, V(axis).normalized()) @ V(v)


def smooth(e0, e1, x):
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def lerp_table(table, x):
    if x <= table[0][0]:
        return table[0][1]
    for (x0, y0), (x1, y1) in zip(table[:-1], table[1:]):
        if x <= x1:
            t = (x - x0) / (x1 - x0)
            t = t * t * (3 - 2 * t)
            return y0 + (y1 - y0) * t
    return table[-1][1]


def sup(t, ru, rb, rp, n):
    """Superellipse cross-section point (u, w); +w = palm side uses rp, -w = back uses rb."""
    c, s = math.cos(t), math.sin(t)
    e = 2.0 / n
    x = math.copysign(abs(c) ** e, c) * ru
    y = math.copysign(abs(s) ** e, s) * (rp if s > 0 else rb)
    return x, y


def ring(c, u, w, ru, rb, rp, n, sides, t0=0.0):
    pts = []
    for j in range(sides):
        x, y = sup(t0 + TAU * j / sides, ru, rb, rp, n)
        pts.append(c + u * x + w * y)
    return pts


# =====================================================================================
# Skeleton (right-hand coordinates)
# =====================================================================================

def skeleton():
    B = {}
    W = PALM_DIR.copy()
    B["hand"] = dict(head=V((0, 0, 0)), tail=V((0, 0.093, 0)), w=W, parent=None)
    B["forearm"] = dict(head=V((0, 0, 0)), tail=V((0, -0.12, 0)), w=W, parent="hand")
    for name, mcp, spread, lens, radii, rest in FINGERS:
        d = rot((0, 1, 0), (1, 0, 0), spread)
        u = d.cross(W).normalized()
        j = V(mcp)
        parent = "hand"
        for k in range(3):
            d = rot(d, u, rest[k]).normalized()
            w = u.cross(d).normalized()
            tail = j + d * lens[k]
            bn = "%s_%02d" % (name, k + 1)
            B[bn] = dict(head=j.copy(), tail=tail, w=w, u=u.copy(), d=d.copy(), L=lens[k], r0=radii[k], r1=radii[k + 1],
                         parent=parent, finger=name, k=k)
            parent = bn
            j = tail
    d = V(THUMB["dir"]).normalized()
    p = V(THUMB["pad"])
    w = (p - d * p.dot(d)).normalized()
    u = d.cross(w).normalized()
    j = V(THUMB["cmc"])
    parent = "hand"
    for k in range(3):
        d = rot(d, u, THUMB["rest"][k]).normalized()
        w = u.cross(d).normalized()
        tail = j + d * THUMB["lens"][k]
        bn = "thumb_%02d" % (k + 1)
        B[bn] = dict(head=j.copy(), tail=tail, w=w, u=u.copy(), d=d.copy(), L=THUMB["lens"][k], r0=THUMB["radii"][k],
                     r1=THUMB["radii"][k + 1], parent=parent, finger="thumb", k=k)
        parent = bn
        j = tail
    return B


# =====================================================================================
# Mesh construction (bmesh lofts in right-hand space, mirrored for the left hand)
# =====================================================================================

class Builder:
    def __init__(self, side):
        self.side = side            # +1 right, -1 left
        self.sfx = "_R" if side > 0 else "_L"
        self.parts = []             # (object, binding)

    # ---- coordinate helpers for geo.* primitives (mirror-symmetric shapes only)
    def p(self, v):
        return (v[0] * self.side, v[1], v[2])

    def r(self, e):
        return (e[0], e[1] * self.side, e[2] * self.side)

    # ---- loft -> part
    def loft_part(self, rings, mats, base_mat, name, bind, pole0=None, pole1=None, smooth_angle=62.0, cap_mats=None):
        bm = bmesh.new()
        vr = [[bm.verts.new(q) for q in rg] for rg in rings]
        n = len(rings[0])
        keys = []
        for i in range(len(vr) - 1):
            for j in range(n):
                bm.faces.new((vr[i][j], vr[i][(j + 1) % n], vr[i + 1][(j + 1) % n], vr[i + 1][j]))
                keys.append(mats(i + 0.5, j) if callable(mats) else base_mat)
        for pole, rg, idx in ((pole0, vr[0], -0.5), (pole1, vr[-1], len(vr) - 0.5)):
            if pole is None:
                continue
            pv = bm.verts.new(pole)
            for j in range(n):
                bm.faces.new((rg[j], rg[(j + 1) % n], pv))
                keys.append(mats(idx, j) if callable(mats) else base_mat)
        return self._finish(bm, keys, base_mat, name, bind, smooth_angle)

    def _finish(self, bm, keys, base_mat, name, bind, smooth_angle):
        if self.side < 0:
            for v in bm.verts:
                v.co.x = -v.co.x
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-7)
        ob = geo._finish_bm(name, bm, base_mat, "box")  # recalculates outward normals (mirror-safe)
        ob = geo.finalize(ob, 0.0, 1, smooth_angle=smooth_angle, weighted=False)
        attr = ob.data.attributes["sc_mat"]
        if len(keys) == len(attr.data):
            for i, key in enumerate(keys):
                attr.data[i].value = lib.INDEX[key]
        self.parts.append((ob, bind))
        return ob

    def prim(self, ob, bind):
        self.parts.append((ob, bind))
        return ob

    # ---- shapes
    def capsule(self, A, d, u, w, L, rA, rB, mats, base_mat, name, bind, sides=14, cap=4, mid=6,
                shape=(1.06, 0.92, 1.0), bulge=0.0, n=2.0):
        """Rounded tube from joint A along d (ends are hemispheres centred on the joints)."""
        su, sb, sp = shape
        rings, ss = [], []

        def add(s, r):
            rings.append(ring(A + d * s, u, w, r * su, r * sb, r * sp, n, sides))
            ss.append(s)
        for k in range(1, cap + 1):
            a = math.pi / 2 * k / cap
            add(-rA * math.cos(a), rA * math.sin(a))
        for k in range(1, mid):
            t = k / mid
            add(L * t, rA + (rB - rA) * t + bulge * math.sin(math.pi * t))
        for k in range(cap, 0, -1):
            a = math.pi / 2 * k / cap
            add(L + rB * math.cos(a), rB * math.sin(a))

        def s_of(fi):
            if fi < 0:
                return -rA
            if fi > len(ss) - 1:
                return L + rB
            i0 = int(math.floor(fi))
            return ss[i0] + (ss[min(i0 + 1, len(ss) - 1)] - ss[i0]) * (fi - i0)

        def m(fi, j):
            t = TAU * (j + 0.5) / sides
            return mats(s_of(fi), math.sin(t), math.cos(t))
        return self.loft_part(rings, m, base_mat, name, bind, A - d * rA, A + d * (L + rB))

    def shell(self, station, s0, s1, tc, half, thick, inset, mat, name, bind, k=7, steps=8, edge_round=0.3, ends=4.0):
        """Raised pad / armour plate following a lofted surface. station(s) -> (c, u, w, ru, rb, rp, n)."""
        rings = []
        for i in range(steps + 1):
            tau = 0.04 + 0.92 * i / steps
            g = (1.0 - abs(2 * tau - 1) ** ends) ** (1.0 / ends)
            s = s0 + (s1 - s0) * tau
            c, u, w, ru, rb, rp, n = station(s)
            h = half * (0.3 + 0.7 * g)
            th = thick * (0.35 + 0.65 * g)
            outer, inner = [], []
            for q in range(k):
                f = -1.0 + 2.0 * q / (k - 1)
                t = tc + h * f
                e = max(edge_round, (1.0 - abs(f) ** 4)) ** 0.5
                x, y = sup(t, ru, rb, rp, n)
                ln = math.hypot(x, y) or 1e-6
                nx, ny = x / ln, y / ln
                o = th * e
                outer.append(c + u * (x + nx * o) + w * (y + ny * o))
                inner.append(c + u * (x - nx * inset) + w * (y - ny * inset))
            rings.append(outer + list(reversed(inner)))
        p0 = sum(rings[0], V()) / len(rings[0])
        p1 = sum(rings[-1], V()) / len(rings[-1])
        return self.loft_part(rings, None, mat, name, bind, p0, p1, smooth_angle=50.0)


# =====================================================================================
# The glove
# =====================================================================================

def palm_station(y):
    ru = lerp_table([(-0.02, 0.031), (0.0, 0.0325), (0.03, 0.0405), (0.06, 0.0450), (0.09, 0.0458)], y)
    rb = lerp_table([(-0.02, 0.0215), (0.02, 0.0195), (0.06, 0.0170), (0.09, 0.0138)], y)
    rp = lerp_table([(-0.02, 0.0225), (0.02, 0.0215), (0.055, 0.0200), (0.09, 0.0160)], y)
    cz = lerp_table([(-0.02, -0.001), (0.09, 0.0015)], y)
    cx = lerp_table([(-0.02, 0.0), (0.09, -0.0008)], y)
    return V((cx, y, cz)), V((0, 0, 1)), PALM_DIR.copy(), ru, rb, rp, 2.7


def build_glove(side):
    B = skeleton()
    G = Builder(side)

    # ------------------------------------------------------------- palm (rigid: hand)
    y0, y1 = -0.022, 0.090
    rings = []
    ys = [y0 + (y1 - y0) * i / 14 for i in range(15)]
    for y in ys:
        c, u, w, ru, rb, rp, n = palm_station(y)
        rings.append(ring(c, u, w, ru, rb, rp, n, 28))
    # rounded front (under the knuckles)
    c1, u1, w1, ru1, rb1, rp1, n1 = palm_station(y1)
    for k in (1, 2, 3):
        a = math.pi / 2 * k / 4
        f = math.cos(a)
        rings.append(ring(c1 + V((0, 0.012 * math.sin(a), 0)), u1, w1, ru1 * (0.55 + 0.45 * f), rb1 * f, rp1 * f, n1, 28))

    def palm_mat(fi, j):
        t = TAU * (j + 0.5) / 28
        s = math.sin(t)
        return "rubber_grip" if s > 0.42 else "fabric_white"
    G.loft_part(rings, palm_mat, "fabric_white", "palm", "hand", c1 * 0 + V((0, y0 - 0.006, 0)), c1 + V((0, 0.0135, 0)))

    # back-of-hand armour plate, knuckle guard, wrist strap, palm pads
    G.shell(palm_station, 0.014, 0.072, 1.5 * math.pi, 1.02, 0.0042, 0.003, "plastic_white", "back_plate", "hand", k=9, steps=10)
    G.shell(palm_station, 0.074, 0.094, 1.5 * math.pi, 1.18, 0.0050, 0.003, "rubber", "knuckle_guard", "hand", k=11, steps=6,
            ends=6.0)
    G.shell(palm_station, -0.012, 0.010, 1.5 * math.pi, 3.05, 0.0028, 0.002, "rubber_seal", "strap", "hand", k=21, steps=5,
            ends=8.0, edge_round=0.6)
    G.shell(palm_station, 0.020, 0.078, 0.5 * math.pi + 0.18, 0.78, 0.0036, 0.003, "rubber_grip", "palm_pad", "hand", k=9, steps=9)
    G.shell(palm_station, -0.008, 0.026, 0.5 * math.pi - 0.55, 0.42, 0.0034, 0.003, "rubber_grip", "heel_pad", "hand", k=7, steps=6)
    # back-of-hand status module (cyan light, visible from the first-person camera) + orange accent stripe
    G.shell(palm_station, 0.030, 0.060, 1.5 * math.pi + 0.30, 0.30, 0.0074, 0.002, "paint_charcoal", "status_mod", "hand", k=7,
            steps=7, ends=6.0)
    G.shell(palm_station, 0.036, 0.054, 1.5 * math.pi + 0.30, 0.10, 0.0082, 0.001, "emissive_cyan", "status_led", "hand", k=5,
            steps=5, ends=6.0)
    G.shell(palm_station, 0.0175, 0.0235, 1.5 * math.pi - 0.05, 0.92, 0.0050, 0.002, "paint_orange", "accent", "hand", k=11,
            steps=3, ends=8.0)
    # strap buckle + orange tab on the back
    bx = palm_station(-0.001)
    G.prim(geo.box((0.006, 0.016, 0.026), G.p((bx[0].x + bx[4] + 0.0040, -0.001, 0.004)), mat="plastic_dark", bevel=0.0018, seg=2,
                   name="buckle"), "hand")
    G.prim(geo.box((0.004, 0.010, 0.012), G.p((bx[0].x + bx[4] + 0.0062, -0.001, 0.004)), mat="paint_orange", bevel=0.0012, seg=1,
                   name="buckle_tab"), "hand")

    # ------------------------------------------------------------- fingers + thumb (rigid per phalanx)
    for bn, b in B.items():
        if "finger" not in b:
            continue
        A, d, u, w, L, r0, r1 = b["head"], b["d"], b["u"], b["w"], b["L"], b["r0"], b["r1"]
        k = b["k"]
        thumb = b["finger"] == "thumb"
        tip = k == 2

        def mats(s, sw, cw, L=L, tip=tip, k=k, thumb=thumb):
            if tip and s > L * 0.62:
                return "rubber_grip" if (sw > -0.35 or s > L + 0.4 * r1) else "rubber"
            if sw > 0.30:
                return "rubber"
            joint = 0.12 if not (thumb and k == 0) else 0.0
            if s < L * joint or s > L * 0.90:
                return "rubber"
            return "fabric_white"
        shape = (1.07, 0.92, 1.02) if not thumb else (1.0, 0.95, 1.05)
        G.capsule(A, d, u, w, L, r0, r1, mats, "fabric_white", bn, bn, shape=shape, bulge=0.0012 if k < 2 else 0.0008,
                  mid=6 if L > 0.03 else 5)

        def st(s, A=A, d=d, u=u, w=w, L=L, r0=r0, r1=r1, shape=shape):
            r = r0 + (r1 - r0) * min(max(s / L, 0), 1)
            return A + d * s, u, w, r * shape[0], r * shape[1], r * shape[2], 2.0
        # white padded armour segment on the back
        if tip:
            s0, s1 = L * 0.05, L + r1 * 0.55
        elif thumb and k == 0:
            s0, s1 = L * 0.30, L * 0.86
        else:
            s0, s1 = L * 0.22, L * 0.84
        G.shell(st, s0, s1, 1.5 * math.pi, 1.05 if not thumb else 1.15, 0.0026 if k < 2 else 0.0022, 0.0025, "plastic_white",
                bn + "_pad", bn, k=7, steps=7)
        # grippy pad on the palm side
        if k > 0 or thumb:
            G.shell(st, L * (0.12 if k else 0.25), L * (0.9 if not tip else 1.0) + (r1 * 0.3 if tip else 0), 0.5 * math.pi, 0.85,
                    0.0018, 0.002, "rubber_grip", bn + "_grip", bn, k=7, steps=6)

    # ------------------------------------------------------------- gauntlet (blends forearm -> hand)
    rings = []
    gy = [-0.050 + 0.0055 * i for i in range(10)]
    for y in gy:
        flare = smooth(-0.05, -0.03, y)
        ru = 0.0345 + 0.002 * (1 - flare)
        rings.append(ring(V((0, y, 0)), V((0, 0, 1)), PALM_DIR.copy(), ru, 0.0255 + 0.002 * (1 - flare), 0.0262 + 0.002 * (1 - flare),
                          2.3, 28))

    def gauntlet_w(co):
        h = smooth(-0.036, -0.004, co.y)
        return {"hand": h, "forearm": 1.0 - h}
    G.loft_part(rings, None, "fabric_white", "gauntlet", gauntlet_w, V((0, gy[0] - 0.002, 0)), V((0, gy[-1] + 0.004, 0)))
    # stitched seam rings on the gauntlet
    for y in (-0.030, -0.017):
        def st_g(s, y=y):
            return V((0, y + s, 0)), V((0, 0, 1)), PALM_DIR.copy(), 0.0347, 0.0257, 0.0264, 2.3
        G.shell(st_g, -0.0016, 0.0016, 0.0, math.pi * 0.985, 0.0010, 0.001, "rubber_seal", "seam", gauntlet_w, k=29, steps=2, ends=2.0,
                edge_round=1.0)

    # ------------------------------------------------------------- wrist bearing ring (forearm)
    prof = [(0.0335, -0.0400), (0.0420, -0.0395), (0.0468, -0.0435), (0.0482, -0.0500), (0.0482, -0.0640),
            (0.0466, -0.0705), (0.0420, -0.0745), (0.0335, -0.0750), (0.0335, -0.0400)]
    G.prim(geo.lathe(prof, (0, 0, 0), (-90, 0, 0), "plastic_white", 36, "cuff", bevel=0.0012, seg=2,
                     close_start=False, close_end=False), "forearm")
    G.prim(geo.ring(0.0490, 0.0470, 0.0050, (0, -0.0570, 0), (-90, 0, 0), "paint_charcoal", sides=36, name="cuff_band"), "forearm")
    G.prim(geo.torus(0.0372, 0.0034, (0, -0.0392, 0), (-90, 0, 0), "rubber_seal", sides=32, ring_sides=8, name="cuff_seal"), "forearm")
    G.prim(geo.torus(0.0462, 0.0042, (0, -0.0770, 0), (-90, 0, 0), "rubber_seal", sides=36, ring_sides=8, name="sleeve_seal"),
           "forearm")
    # display module on the upper outside of the cuff
    da = 38.0  # degrees from +Z towards the back of the hand (+X)
    dn = V((math.sin(math.radians(da)), 0, math.cos(math.radians(da))))
    for name, size, off, mat, bev in (("disp_frame", (0.030, 0.026, 0.0075), 0.0480, "paint_charcoal", 0.0022),
                                      ("disp_screen", (0.022, 0.017, 0.0016), 0.0518, "screen_cyan", 0.0004),
                                      ("disp_led", (0.022, 0.0028, 0.0014), 0.0516, "emissive_cyan", 0.0)):
        y = -0.0565 if name != "disp_led" else -0.0450
        if name == "disp_led":
            size = (0.020, 0.0026, 0.0016)
        loc = dn * off + V((0, y, 0))
        G.prim(geo.box(size, G.p(loc), G.r((0, da, 0)), mat, bevel=bev, seg=2 if bev else 1, name=name,
                       uv="fit_xy" if mat == "screen_cyan" else "box"), "forearm")
    for k in range(3):  # tiny buttons next to the screen
        loc = dn * 0.0522 + V((0, -0.0565, 0)) + V((0, 0, 0))
        side = V((math.cos(math.radians(da)), 0, -math.sin(math.radians(da))))
        loc = loc + side * (-0.0135) + V((0, -0.006 + 0.006 * k, 0))
        G.prim(geo.cyl(0.0016, 0.0014, G.p(loc), G.r((0, da, 0)), "emissive_amber" if k == 0 else "plastic_dark", sides=8,
                       name="button"), "forearm")

    # ------------------------------------------------------------- orange suit sleeve with folds (forearm)
    rings = []
    sy = [-0.074 - 0.0075 * i for i in range(44)]
    for i, y in enumerate(sy):
        a = (-y - 0.074) / 0.33
        r = 0.0465 + 0.017 * a
        fold = 0.0
        for fy, amp in ((-0.105, 0.0030), (-0.150, 0.0042), (-0.200, 0.0036), (-0.255, 0.0040), (-0.31, 0.0034), (-0.36, 0.003)):
            fold += amp * 1.5 * math.exp(-((y - fy) / 0.008) ** 2)
        pts = []
        for j in range(32):
            t = TAU * j / 32
            wob = 1.0 + 0.012 * math.sin(3 * t + y * 31.0) * min(1.0, a * 4) + 0.007 * math.sin(5 * t - y * 47.0) * min(1.0, a * 3)
            rr = (r + fold * (0.7 + 0.3 * math.sin(2 * t + 1.3 + y * 20))) * wob
            pts.append(V((math.cos(t) * rr * 0.98, y, math.sin(t) * rr)))
        rings.append(pts)
    G.loft_part(rings, None, "fabric_orange", "sleeve", "forearm", V((0, sy[0] + 0.004, 0)), V((0, sy[-1] - 0.01, 0)),
                smooth_angle=70.0)
    return G, B


# =====================================================================================
# Assembly: weights, join, atlas, armature
# =====================================================================================

def bind_parts(G):
    s = G.side
    for ob, bind in G.parts:
        groups = {}
        for v in ob.data.vertices:
            co = V((v.co.x * s, v.co.y, v.co.z))
            ws = {bind: 1.0} if isinstance(bind, str) else bind(co)
            tot = sum(ws.values()) or 1.0
            for b, wt in ws.items():
                wt /= tot
                if wt < 1e-4:
                    continue
                g = groups.get(b)
                if g is None:
                    g = groups[b] = ob.vertex_groups.new(name=b + G.sfx)
                g.add([v.index], wt, "REPLACE")


def build_armature(B, side, name):
    sfx = "_R" if side > 0 else "_L"
    data = bpy.data.armatures.new(name)
    arm = geo.link(bpy.data.objects.new(name, data))
    data.display_type = "STICK"
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")

    def mp(v):
        return V((v[0] * side, v[1], v[2]))
    order = ["hand", "forearm"] + ["thumb_%02d" % (k + 1) for k in range(3)] + \
            ["%s_%02d" % (f[0], k + 1) for f in FINGERS for k in range(3)]
    for bn in order:
        b = B[bn]
        eb = data.edit_bones.new(bn + sfx)
        eb.head = mp(b["head"])
        eb.tail = mp(b["tail"])
        eb.align_roll(mp(b["w"]))
        eb.use_deform = True
        if b["parent"]:
            eb.parent = data.edit_bones[b["parent"] + sfx]
            eb.use_connect = (b["parent"] != "hand") and (b["head"] - B[b["parent"]]["tail"]).length < 1e-6
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def assemble(side):
    G, B = build_glove(side)
    bind_parts(G)
    mesh = geo.join([p[0] for p in G.parts], "Gear_Hand%s_Mesh" % ("Right" if side > 0 else "Left"))
    uv.to_atlas(mesh)
    fbx_slots.assign_slots(mesh)
    arm = build_armature(B, side, "Gear_Hand%s_Rig" % ("Right" if side > 0 else "Left"))
    mesh.parent = arm
    mod = mesh.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    mod.use_vertex_groups = True
    return mesh, arm, B


def set_pose(arm, pose, side):
    sfx = "_R" if side > 0 else "_L"
    for pb in arm.pose.bones:
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = (0, 0, 0)
        pb.location = (0, 0, 0)
    for bn, (x, y, z) in POSES[pose].items() if isinstance(pose, str) else pose.items():
        pb = arm.pose.bones.get(bn + sfx)
        if pb is None:
            continue
        if side < 0:
            y, z = -y, -z
        pb.rotation_euler = (math.radians(x), math.radians(y), math.radians(z))
    bpy.context.view_layer.update()


def export_fbx(arm, mesh, path):
    set_pose(arm, "open", 1 if arm.name.endswith("Right_Rig") else -1)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.scene.objects:
        o.select_set(False)
    arm.select_set(True)
    mesh.select_set(True)
    with bpy.context.temp_override(selected_objects=[arm, mesh], active_object=arm):
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
            axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
            bake_space_transform=False, mesh_smooth_type="OFF", use_mesh_modifiers=False, use_tspace=False,
            use_triangles=True, use_custom_props=False, add_leaf_bones=False, primary_bone_axis="Y",
            secondary_bone_axis="X", use_armature_deform_only=True, armature_nodetype="NULL", bake_anim=False,
            path_mode="STRIP", embed_textures=False)
    return path


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


# =====================================================================================
# Renders
# =====================================================================================

def world_points(ob, mask_y=None):
    """Deformed (evaluated) vertex positions in world space; mask_y keeps rest-pose verts with y > mask_y."""
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = ev.to_mesh()
    mw = ob.matrix_world
    rest = ob.data.vertices
    pts = [mw @ v.co for i, v in enumerate(me.vertices) if mask_y is None or rest[i].co.y > mask_y]
    ev.to_mesh_clear()
    return pts


def framed(visible, pts, views, res, samples=48, pad=1.0):
    """Renders `visible` with the camera framed on the point cloud `pts` (an invisible proxy box)."""
    preview._apply_preview_materials(visible, TEX)
    lo = V((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = V((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c, h = (lo + hi) * 0.5, (hi - lo) * 0.5 * pad
    me = bpy.data.meshes.new("frame_proxy")
    me.from_pydata([c + V((sx * h.x, sy * h.y, sz * h.z)) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)], [], [])
    proxy = geo.link(bpy.data.objects.new("frame_proxy", me))
    proxy.hide_render = True
    bpy.context.view_layer.update()
    frames = preview.render_objects([proxy], None, TEX, views, res, samples)
    bpy.data.objects.remove(proxy, do_unlink=True)
    return frames


HAND_MASK_Y = -0.085  # previews frame the glove + cuff, not the whole sleeve


def render_rows(rows, path, views, res, samples=48):
    """rows: list of callables that set up the scene and return the objects to frame."""
    imgs = []
    for setup in rows:
        objs = setup()
        bpy.context.view_layer.update()
        pts = [p for o in objs for p in world_points(o, HAND_MASK_Y)]
        frames = framed(objs, pts, views, res, samples)
        imgs.append(np.concatenate(frames, axis=1))
    sheet = np.concatenate(list(reversed(imgs)), axis=0)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    preview._save_jpeg(sheet, path)
    print("render ->", path)


def hand_in_tool_matrix(side=1):
    """Armature object matrix that puts the hand in its pistol grip around a tool's grip (tool space)."""
    g = V(GRIP_POINT_HAND)
    g.x *= side
    R = Matrix.Rotation(math.radians(GRIP_TILT), 4, "X")
    return R @ Matrix.Translation(-g)


def aim_forearm(arm, side, direction_tool):
    """Swings forearm_X so the sleeve points along direction_tool (tool space), returns the Euler used."""
    sfx = "_R" if side > 0 else "_L"
    pb = arm.pose.bones["forearm" + sfx]
    bone = arm.data.bones["forearm" + sfx]
    rest_dir = (bone.tail_local - bone.head_local).normalized()
    want = (arm.matrix_world.to_3x3().inverted() @ V(direction_tool)).normalized()
    q_arm = rest_dir.rotation_difference(want)
    B = bone.matrix_local.to_3x3()
    local = (B.inverted() @ q_arm.to_matrix() @ B).to_quaternion()
    pb.rotation_mode = "XYZ"
    pb.rotation_euler = local.to_euler("XYZ")
    bpy.context.view_layer.update()
    return tuple(round(math.degrees(a), 1) for a in pb.rotation_euler)


def render_first_person(objs, res=(960, 540), samples=64):
    """Camera where the player's eye is, relative to the tool (Unity ToolViewModel rest pose, scale 0.72)."""
    preview.setup_render(res, samples)
    preview._apply_preview_materials(objs, TEX)
    for o in list(bpy.context.scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    preview._lights(V((0, 0, 0.05)), 0.25)
    cd = bpy.data.cameras.new("FPCam")
    cd.sensor_fit = "VERTICAL"
    cd.angle_y = math.radians(70.0)
    cd.clip_start = 0.01
    cam = geo.link(bpy.data.objects.new("FPCam", cd))
    # Unity head-space rest pose of the tool: position (0.21, -0.235, 0.36), Euler (3, -6, 0), model scale 0.72
    Ru = Matrix.Rotation(math.radians(-6.0), 3, "Y") @ Matrix.Rotation(math.radians(3.0), 3, "X")
    eye_u = Ru.transposed() @ V((-0.21, 0.235, -0.36)) / 0.72
    fwd_u = Ru.transposed() @ V((0, 0, 1))
    cam.location = (eye_u.x, eye_u.z, eye_u.y)
    cam.rotation_euler = V((fwd_u.x, fwd_u.z, fwd_u.y)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    tmp = os.path.join(bpy.app.tempdir or os.environ.get("TEMP", "."), "sc_fp.png")
    bpy.context.scene.render.filepath = tmp
    bpy.context.scene.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(tmp)
    w, h = im.size
    px = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    os.remove(tmp)
    return px.reshape(h, w, 4)


def build_tool(kind):
    from generators import a1_reference, a4_a5_gear  # noqa: F401  (registers families; harmless)
    fn = a1_reference.magnet if kind == "magnet" else a4_a5_gear.cutter
    ob = fn(0, 0)
    uv.to_atlas(ob)
    fbx_slots.assign_slots(ob)
    ob.name = "Tool_" + kind
    return ob


def show_only(objs):
    keep = set(objs)
    for o in bpy.context.scene.objects:
        if o.type == "MESH":
            o.hide_render = o not in keep


# =====================================================================================
# Main
# =====================================================================================

def rig_dump():
    """Prints the rig in Unity hand-root space (x, y, z) = Blender (x, z, y), right hand; for HANDS.md."""
    B = skeleton()

    def u3(v):
        return "(%.4f, %.4f, %.4f)" % (v[0], v[2], v[1])
    for bn, b in B.items():
        line = "RIG %-10s head=%s tail=%s" % (bn + "_R", u3(b["head"]), u3(b["tail"]))
        if "u" in b:
            fu = b["u"]
            # Blender +theta about u  ==  Unity AngleAxis(+theta, -(M u)), M = (x,y,z)->(x,z,y)
            line += " unity_flex_axis=%s" % u3(-fu)
        print(line)
    g = GRIP_POINT_HAND
    R = Matrix.Rotation(math.radians(GRIP_TILT), 3, "X")
    root = R @ (-g)
    print("RIG grip_point_hand_unity=%s  hand_root_in_tool_unity=%s euler_unity=(%.1f, 0, 0)" % (u3(g), u3(root), -GRIP_TILT))


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {"render": "--no-render" not in argv, "only": None, "griptest": "--no-griptest" not in argv}
    if "--only" in argv:
        opts["only"] = argv[argv.index("--only") + 1].upper()
    return opts


def main():
    opts = parse_args()
    rig_dump()
    report = []
    sides = [s for s in (1, -1) if opts["only"] in (None, "R" if s > 0 else "L")]
    for side in sides:
        label = "Right" if side > 0 else "Left"
        geo.reset_scene()
        mesh, arm, B = assemble(side)
        path = os.path.join(OUT, "Gear_Hand%s.fbx" % label)
        export_fbx(arm, mesh, path)
        tris = tri_count(mesh)
        groups = sorted(g.name for g in mesh.vertex_groups)
        lo, hi = geo.bounds(mesh)
        report.append("%s: %s tris=%d verts=%d bones=%d groups=%d size(Blender xyz)=(%.3f, %.3f, %.3f)" % (
            label, os.path.relpath(path, ROOT), tris, len(mesh.data.vertices), len(arm.data.bones), len(groups),
            hi.x - lo.x, hi.y - lo.y, hi.z - lo.z))
        if not opts["render"]:
            continue
        if "--grip-only" in sys.argv and side > 0:
            grip_test(mesh, arm)
            continue
        views = ((240, 22), (60, 30), (150, -25))
        rows = [lambda: (set_pose(arm, "open", side), [mesh])[1],
                lambda: (set_pose(arm, "magnet_grip", side), [mesh])[1]]
        render_rows(rows, os.path.join(RENDERS, "Gear_Hand%s.jpg" % label), views, (640, 520))
        if side > 0:
            pv = ((250, 18), (110, 18))
            rows = [lambda p=p: (set_pose(arm, p, side), [mesh])[1] for p in ("open", "magnet_grip", "cutter_grip", "fist")]
            render_rows(rows, os.path.join(RENDERS, "Gear_Hand_Poses.jpg"), pv + ((180, 60),), (560, 460))
            if opts["griptest"]:
                grip_test(mesh, arm)
    for line in report:
        print("HANDS", line)


def grip_test(mesh, arm):
    imgs = []
    for kind, pose in (("magnet", "magnet_grip"), ("cutter", "cutter_grip")):
        tool = build_tool(kind)
        arm.matrix_world = hand_in_tool_matrix(1)
        set_pose(arm, pose, 1)
        fe = aim_forearm(arm, 1, (0.30, -1.0, -0.42))
        print("GRIPTEST forearm euler", kind, fe)
        show_only([mesh, tool])
        pts = [p for p in world_points(mesh, -0.03) if p.length < 0.16]
        pts += [p for p in (tool.matrix_world @ v.co for v in tool.data.vertices) if p.length < 0.11]
        frames = framed([mesh, tool], pts, ((300, 12), (60, 12), (130, -30)), (600, 500), 40, pad=1.7)
        fp = render_first_person([mesh, tool], (888, 500))
        imgs.append(np.concatenate(frames + [fp], axis=1))
        geo.delete(tool)
        arm.matrix_world = Matrix.Identity(4)
    sheet = np.concatenate(list(reversed(imgs)), axis=0)
    preview._save_jpeg(sheet, os.path.join(RENDERS, "Gear_Hand_GripTest.jpg"))
    print("render ->", os.path.join(RENDERS, "Gear_Hand_GripTest.jpg"))


if __name__ == "__main__":
    main()
    sys.stdout.flush()
