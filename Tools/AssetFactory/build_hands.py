"""
SPACE CLEANER - rigged first-person EVA gloves (A4, rebuilt), standalone Blender script:

  blender -b --factory-startup --python Tools/AssetFactory/build_hands.py -- [options]

    --no-render      FBX (+ textures) only
    --no-bake        keep the existing Gear_Hand_* textures (geometry / rig iteration)
    --only R|L       build one hand only (the texture bake always uses the right hand)
    --clay DIR       shape iteration: clay renders of the high-res glove into DIR, nothing written
    --tex-size N     bake size (default 2048)

Outputs (see Tools/AssetFactory/HANDS.md for the rig contract and pose tables):

  Assets/SpaceCleaner/Art/Models/Rigged/Gear_HandRight.fbx / Gear_HandLeft.fbx
  Assets/SpaceCleaner/Art/Textures/Hero/Gear_Hand_{BaseColor,Normal,MetallicSmoothness,Occlusion,Emission}.png
  docs/art/renders/Gear_HandRight.jpg, Gear_HandLeft.jpg, Gear_Hand_Poses.jpg, Gear_Hand_GripTest.jpg,
  Gear_Hand_FirstPerson.jpg

Modelling approach (headless, deterministic):
  * the glove (palm, fingers, thumb, gauntlet, pads, plates, folds) is ONE signed distance field in numpy:
    tapered round-cone phalanges and metacarpals, thenar / hypothenar / distal palm pads, a cupped palm,
    all blended with polynomial smooth-min; pads and guard plates are raised by smooth region masks;
    seams, fabric creases and knuckle wrinkles are displacement.
  * the SDF is polygonised with narrow-band surface nets at 0.5 mm, vertices are Newton-projected onto
    the exact zero set (high-res mesh, normal-map source), then collapse-decimated to the game mesh.
  * hard parts (wrist bearing ring with bayonet lugs, display, buckle) are modelled with core/geo; the
    orange sleeve is a lofted tube with compression folds (high-res for the bake, low-res for the game).
  * unique UVs: pattern-piece charts (palm / back panel, finger fronts / backs, thumb, gauntlet halves,
    sleeve) unwrapped angle-based along the real glove seams, hard parts smart-projected, packed 2048 px.
  * textures: Cycles bakes high->low normals + position / material id / AO / curvature; numpy paints
    the PBR set (fabric weave, rubber grain, stitching along the seams, grime, worn metal edges).
  * weights: per-bone rigid regions with smooth joint blends (padded-fabric bend), Laplacian smoothed
    over the mesh, max 4 influences, normalised.
  * hand space (Blender): wrist = origin, fingers +Y (Unity +Z), thumb side +Z (Unity +Y),
    right palm faces -X; every finger bone: local Y along the bone, local Z to the palm/pad side,
    local X = flex axis, +X rotation = curl on both hands. The left hand mirrors vertex data (no negative scale).
"""
import math
import os
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

from core import geo  # noqa: E402
from materials import library as lib  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art", "Textures")
HERO_DIR = os.path.join(TEX, "Hero")
OUT = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art", "Models", "Rigged")
RENDERS = os.path.join(ROOT, "docs", "art", "renders")
SLOT = "SC_Hero_Gear_Hand"
TEX_PREFIX = os.path.join(HERO_DIR, "Gear_Hand")

V = Vector
TAU = 2.0 * math.pi


def log(*a):
    print("HANDS", *a)
    sys.stdout.flush()


# =====================================================================================
# Design data (RIGHT hand, metres, Blender hand space). The left hand mirrors x.
# =====================================================================================

PALM_DIR = np.array([-1.0, 0.0, 0.0])  # right palm normal

# name, MCP joint centre, spread (deg, + = towards the thumb), lengths (MCP->PIP, PIP->DIP, DIP->tip end),
# radii at MCP / PIP / DIP / tip, rest flex (deg) at MCP / PIP / DIP (relaxed open hand)
FINGERS = [
    ("index", (0.0010, 0.0950, 0.0325), 6.0, (0.0445, 0.0280, 0.0245), (0.0110, 0.0101, 0.0094, 0.0088), (4.0, 8.0, 5.0)),
    ("middle", (0.0020, 0.0990, 0.0110), 1.5, (0.0480, 0.0310, 0.0260), (0.0113, 0.0104, 0.0096, 0.0090), (5.0, 9.0, 5.0)),
    ("ring", (0.0005, 0.0955, -0.0105), -3.5, (0.0455, 0.0295, 0.0250), (0.0107, 0.0099, 0.0092, 0.0086), (6.0, 10.0, 6.0)),
    ("pinky", (-0.0030, 0.0865, -0.0305), -9.0, (0.0355, 0.0225, 0.0225), (0.0096, 0.0089, 0.0083, 0.0078), (8.0, 11.0, 7.0)),
]
# thumb: CMC joint, metacarpal direction, pad direction (orthogonalised), lengths, radii, rest flex
THUMB = dict(cmc=(-0.0085, 0.0170, 0.0235), dir=(-0.36, 0.78, 0.52), pad=(-0.55, -0.05, -0.83),
             lens=(0.0450, 0.0325, 0.0290), radii=(0.0160, 0.0126, 0.0113, 0.0102), rest=(0.0, 8.0, 10.0))

FINGER_NAMES = ["thumb"] + [f[0] for f in FINGERS]


def _n(v):
    v = np.asarray(v, float)
    return v / np.linalg.norm(v)


def _rot(axis, deg):
    """3x3 rotation matrix (right-handed) about axis."""
    a = _n(axis)
    t = math.radians(deg)
    c, s = math.cos(t), math.sin(t)
    x, y, z = a
    return np.array([[c + x * x * (1 - c), x * y * (1 - c) - z * s, x * z * (1 - c) + y * s],
                     [y * x * (1 - c) + z * s, c + y * y * (1 - c), y * z * (1 - c) - x * s],
                     [z * x * (1 - c) - y * s, z * y * (1 - c) + x * s, c + z * z * (1 - c)]])


def skeleton():
    """Bone dict (right hand): head, tail, d (along), u (flex axis = local X), w (pad side = local Z),
    radii r0/r1 at head/tail, finger name and joint index."""
    B = {}
    W = PALM_DIR.copy()
    B["hand"] = dict(head=np.zeros(3), tail=np.array([0, 0.099, 0.0]), w=W, parent=None)
    B["forearm"] = dict(head=np.zeros(3), tail=np.array([0, -0.12, 0.0]), w=W, parent="hand")
    for name, mcp, spread, lens, radii, rest in FINGERS:
        d = _rot((1, 0, 0), spread) @ np.array([0, 1.0, 0])
        u = _n(np.cross(d, W))
        j = np.array(mcp, float)
        parent = "hand"
        for k in range(3):
            d = _n(_rot(u, rest[k]) @ d)
            w = _n(np.cross(u, d))
            L = lens[k] - (radii[3] if k == 2 else 0.0)   # distal bone ends at the tip sphere centre
            tail = j + d * L
            bn = "%s_%02d" % (name, k + 1)
            B[bn] = dict(head=j.copy(), tail=tail, w=w, u=u.copy(), d=d.copy(), L=L, r0=radii[k], r1=radii[k + 1],
                         parent=parent, finger=name, k=k)
            parent = bn
            j = tail
    d = _n(THUMB["dir"])
    p = np.array(THUMB["pad"], float)
    w = _n(p - d * p.dot(d))
    u = _n(np.cross(d, w))
    j = np.array(THUMB["cmc"], float)
    parent = "hand"
    for k in range(3):
        d = _n(_rot(u, THUMB["rest"][k]) @ d)
        w = _n(np.cross(u, d))
        L = THUMB["lens"][k] - (THUMB["radii"][3] if k == 2 else 0.0)
        tail = j + d * L
        bn = "thumb_%02d" % (k + 1)
        B[bn] = dict(head=j.copy(), tail=tail, w=w, u=u.copy(), d=d.copy(), L=L, r0=THUMB["radii"][k],
                     r1=THUMB["radii"][k + 1], parent=parent, finger="thumb", k=k)
        parent = bn
        j = tail
    return B


def chains(B):
    """finger -> list of (bone name, head, tail, r0, r1, u, w)"""
    out = {}
    for f in FINGER_NAMES:
        out[f] = [(bn, B[bn]["head"], B[bn]["tail"], B[bn]["r0"], B[bn]["r1"], B[bn]["u"], B[bn]["w"])
                  for bn in ("%s_01" % f, "%s_02" % f, "%s_03" % f)]
    return out


# =====================================================================================
# SDF toolkit (numpy, P = (N, 3) float arrays)
# =====================================================================================

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b * (1.0 - h) + a * h - k * h * (1.0 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def sd_round_cone(P, a, b, r1, r2):
    """iq's round cone: spheres r1 at a and r2 at b joined by their tangent cone."""
    a = np.asarray(a, float)
    b = np.asarray(b, float)
    ba = b - a
    l2 = ba.dot(ba)
    rr = r1 - r2
    a2 = l2 - rr * rr
    il2 = 1.0 / l2
    pa = P - a
    y = pa @ ba
    z = y - l2
    q = pa * l2 - y[:, None] * ba
    x2 = np.einsum("ij,ij->i", q, q)
    y2 = y * y * l2
    z2 = z * z * l2
    k = np.sign(rr) * rr * rr * x2
    d_mid = (np.sqrt(np.maximum(x2 * a2 * il2, 0)) + y * rr) * il2 - r1
    d_b = np.sqrt(x2 + z2) * il2 - r2
    d_a = np.sqrt(x2 + y2) * il2 - r1
    return np.where(np.sign(z) * a2 * z2 > k, d_b, np.where(np.sign(y) * a2 * y2 < k, d_a, d_mid))


def sd_ellipsoid(P, c, r, R=None):
    """Approximate ellipsoid distance (iq bound). R: 3x3 world->local rotation rows (local axes)."""
    q = P - np.asarray(c, float)
    if R is not None:
        q = q @ np.asarray(R, float).T
    r = np.asarray(r, float)
    k0 = np.linalg.norm(q / r, axis=1)
    k1 = np.linalg.norm(q / (r * r), axis=1)
    return k0 * (k0 - 1.0) / np.maximum(k1, 1e-9)


def frame_from(d, up):
    """Rows: local x (side), y (= d), z (up projected)."""
    d = _n(d)
    up = np.asarray(up, float)
    z = _n(up - d * up.dot(d))
    x = np.cross(d, z)
    return np.array([x, d, z])


def rrect2(a, b, hx, hy, r):
    """2D rounded rectangle SDF (centre 0)."""
    qx = np.abs(a) - hx + r
    qy = np.abs(b) - hy + r
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r


def band(x, lo, hi, soft):
    return smoothstep(lo - soft, lo + soft, x) * (1.0 - smoothstep(hi - soft, hi + soft, x))


def hash3(P, seed=0):
    """Cheap smooth 3D value noise (deterministic), ~unit frequency of P."""
    p = P + seed * 17.13
    i = np.floor(p)
    f = p - i
    f = f * f * (3 - 2 * f)

    def h(ix, iy, iz):
        n = np.sin(ix * 127.1 + iy * 311.7 + iz * 74.7) * 43758.5453
        return n - np.floor(n)
    ix, iy, iz = i[:, 0], i[:, 1], i[:, 2]
    fx, fy, fz = f[:, 0], f[:, 1], f[:, 2]
    c = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (fx if dx else 1 - fx) * (fy if dy else 1 - fy) * (fz if dz else 1 - fz)
                c = c + w * h(ix + dx, iy + dy, iz + dz)
    return c


# =====================================================================================
# The glove as a signed distance field
# =====================================================================================

class Glove:
    """SDF + region masks of the right glove in rest pose. All lengths in metres."""

    def __init__(self, B):
        self.B = B
        self.ch = chains(B)
        # metacarpal capsules: wrist base -> MCP joint
        self.meta = []
        for (name, mcp, spread, lens, radii, rest), zb in zip(FINGERS, (0.0190, 0.0060, -0.0058, -0.0172)):
            m = np.array(mcp, float)
            base = np.array([0.0015, 0.008, zb])
            self.meta.append((base, m - np.array([0, 0.004, 0]), radii[0] * 1.40, radii[0] * 1.24))
        tb = B["thumb_01"]
        self.thumb_frame = frame_from(tb["d"], -tb["w"])     # x side, y along, z = back of thumb

    # ---------------------------------------------------------------- finger coordinates
    def finger_coords(self, P):
        """For each point: nearest finger index (0 thumb .. 4 pinky), arc length s from the first joint,
        signed side c (cos of angle to the pad direction: +1 pad, -1 back), lateral l (cos to flex axis),
        surface distance proxy dist (distance to the axis minus the local radius)."""
        n = len(P)
        AS, AC, AL, AD = [], [], [], []
        for fi, f in enumerate(FINGER_NAMES):
            s0 = 0.0
            fb = np.full(n, 1e9)
            fs = np.zeros(n)
            fc = np.zeros(n)
            fl = np.zeros(n)
            fk = np.zeros(n, np.int8)
            for k, (bn, a, b, r0, r1, u, w) in enumerate(self.ch[f]):
                ab = b - a
                L = np.linalg.norm(ab)
                d = ab / L
                t = (P - a) @ d
                tc = np.clip(t, -0.03 if k == 0 else 0.0, L if k < 2 else L + 0.03)
                q = P - (a + tc[:, None] * d)
                rad = np.linalg.norm(q, axis=1)
                r = r0 + (r1 - r0) * np.clip(t / L, 0, 1)
                dist = rad - r
                upd = dist < fb
                qn = q / np.maximum(rad, 1e-9)[:, None]
                fb = np.where(upd, dist, fb)
                fs = np.where(upd, s0 + t, fs)
                fc = np.where(upd, qn @ w, fc)
                fl = np.where(upd, qn @ u, fl)
                fk = np.where(upd, k, fk)
                s0 += L
            AS.append(fs)
            AC.append(fc)
            AL.append(fl)
            AD.append(fb)
        S, C, Lt, D = np.array(AS), np.array(AC), np.array(AL), np.array(AD)
        # soft ownership (continuous masks across finger / thumb boundaries)
        best = D.min(0)
        W = np.exp(-(D - best) / 0.0016)
        W /= W.sum(0)
        return W, S, C, Lt, D

    def joint_s(self, fi):
        f = FINGER_NAMES[fi]
        out, s = [0.0], 0.0
        for bn, a, b, *_ in self.ch[f]:
            s += np.linalg.norm(b - a)
            out.append(s)
        return out  # [MCP, PIP, DIP, tip-centre]

    # ---------------------------------------------------------------- base volumes
    def palm(self, P):
        d = None
        for base, m, rb, rm in self.meta:
            # flattened metacarpal: compress x (thickness) by evaluating in a scaled space
            Q = P.copy()
            Q[:, 0] = (Q[:, 0] - 0.0005) / 0.80
            di = sd_round_cone(Q, base, m, rb, rm) * 0.80
            d = di if d is None else smin(d, di, 0.013)
        # thenar eminence (along the thumb metacarpal, palm side), hypothenar, distal palm pad
        tb = self.B["thumb_01"]
        R = frame_from(tb["d"], -PALM_DIR)
        d = smin(d, sd_ellipsoid(P, tb["head"] + tb["d"] * 0.013 + np.array([-0.0035, -0.002, -0.006]), (0.0150, 0.0245, 0.0125), R), 0.012)
        d = smin(d, sd_ellipsoid(P, (-0.0085, 0.042, -0.0315), (0.0118, 0.036, 0.0145)), 0.012)
        d = smin(d, sd_ellipsoid(P, (-0.0100, 0.0835, 0.002), (0.0085, 0.0115, 0.040)), 0.008)
        # cupped palm: soft hollow in the middle of the palm side
        d = smax(d, -sd_ellipsoid(P, (-0.0300, 0.056, 0.003), (0.0145, 0.026, 0.022)), 0.010)
        # flatter back of the hand
        d = smax(d, P[:, 0] - 0.0175 - 0.004 * smoothstep(0.02, 0.09, P[:, 1]), 0.010)
        return d

    def wrist(self, P):
        y = P[:, 1]
        # glove gauntlet: elliptic tube, flaring into the bearing ring at y = -0.040
        flare = smoothstep(-0.020, -0.046, y)
        rz = 0.0330 + 0.0040 * flare + 0.0010 * smoothstep(0.0, -0.02, y)
        rx = 0.0245 + 0.0090 * flare
        cx = 0.0010 - 0.0005 * flare
        e = np.sqrt(((P[:, 0] - cx) / rx) ** 2 + (P[:, 2] / rz) ** 2)
        d = (e - 1.0) * np.minimum(rx, rz)
        d = smax(d, -0.071 - y, 0.003)
        d = smax(d, y - 0.045, 0.01)
        return d

    def fingers(self, P):
        out = []
        for fi, f in enumerate(FINGER_NAMES):
            segs = self.ch[f]
            d = None
            # hidden base inside the palm / thenar so every finger roots smoothly
            bn, a, b, r0, r1, u, w = segs[0]
            dirv = _n(b - a)
            if f == "thumb":
                d = sd_round_cone(P, a - dirv * 0.008, a, r0 * 0.9, r0)
            else:
                d = sd_round_cone(P, a - dirv * 0.012, a, r0 * 1.05, r0)
            for k, (bn, a, b, r0, r1, u, w) in enumerate(segs):
                # elliptic section: wider than thick (glove fingers are not tubes)
                sx, sz = (1.07, 0.93) if f != "thumb" else (1.04, 0.95)
                Mloc = np.array([u / sx, _n(b - a), w / sz])
                Ml = Mloc.T @ np.array([u, _n(b - a), w])   # world -> scaled world
                Q = (P - a) @ Ml.T + a
                dk = sd_round_cone(Q, a, b, r0, r1) * min(sx, sz)
                d = smin(d, dk, 0.0025)
            out.append(d)
        return out

    # ---------------------------------------------------------------- region masks (0..1)
    def regions(self, P, sharp=1.0, fc=None):
        """Material / pad regions in rest pose. Returns dict name -> mask. sharp scales edge softness.
        Every mask is continuous (soft finger ownership), so it can drive displacement safely."""
        if fc is None:
            fc = self.finger_coords(P)
        W, S, C, Lt, D = fc
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        e = 0.0007 * sharp  # edge half-width (metres)
        ea = e * 40         # edge half-width for cosines
        R = {}
        n = len(P)
        fpad = np.zeros(n)
        ftip = np.zeros(n)
        fplate = np.zeros(n)
        for fi in range(5):
            s, c, lt = S[fi], C[fi], Lt[fi]
            j = self.joint_s(fi)
            sP, sD, sT = j[1], j[2], j[3]
            if fi == 0:
                pad = band(s, sP + 0.004, sD - 0.0035, e) + band(s, sD + 0.0035, sT + 0.02, e)
                pad *= smoothstep(0.05 - ea, 0.05 + ea, c)
                tip = smoothstep(sD + 0.003 - e, sD + 0.003 + e, s)
                plate = band(s, sP + 0.003, sD - 0.004, e) * smoothstep(-0.30 + ea, -0.30 - ea, c) * \
                    smoothstep(0.66 + ea, 0.66 - ea, np.abs(lt))
            else:
                pad = band(s, 0.0125, sP - 0.0042, e) + band(s, sP + 0.0042, sD - 0.0038, e) + band(s, sD + 0.0038, sT + 0.02, e)
                pad *= smoothstep(0.12 - ea, 0.12 + ea, c)
                tip = smoothstep(sD + 0.0045 - e, sD + 0.0045 + e, s)
                plate = band(s, 0.0105, sP - 0.0060, e) * smoothstep(-0.38 + ea, -0.38 - ea, c) * \
                    smoothstep(0.72 + ea, 0.72 - ea, np.abs(lt))
            fpad += W[fi] * pad.clip(0, 1)
            ftip += W[fi] * tip.clip(0, 1)
            fplate += W[fi] * plate.clip(0, 1)
        R["finger_pad"] = fpad * (1 - ftip)
        R["tip"] = ftip
        R["finger_plate"] = fplate
        ext = np.zeros(n)   # 1 on the free part of a finger / thumb
        for fi in range(5):
            root = 0.024 if fi == 0 else 0.0
            ext += W[fi] * smoothstep(root - 0.003, root + 0.004, S[fi])
        palm_area = 1.0 - ext
        not_thumb = 1.0 - W[0]
        # ---- palm side (x < 0): main pad + distal pad, split by the flexion crease
        palmside = smoothstep(-0.004 + e, -0.010 - e, x)
        main = rrect2(z + 0.008, y - 0.038, 0.035, 0.024, 0.012)
        main = smax(main, (z - y * 0.25) - 0.012, 0.004)   # leave the thenar to its own pad
        distal = rrect2(z + 0.003, y - 0.0845 + 0.10 * (z * z), 0.040, 0.0075, 0.006)
        thenar_c = self.B["thumb_01"]["head"] + self.B["thumb_01"]["d"] * 0.018
        tq = (P - thenar_c) @ self.thumb_frame.T
        thenar = rrect2(tq[:, 0] + 0.002, tq[:, 1], 0.0115, 0.020, 0.009)
        R["palm_pad"] = smoothstep(e, -e, main) * palmside * palm_area
        R["palm_distal"] = smoothstep(e, -e, distal) * palmside * palm_area
        R["thenar_pad"] = smoothstep(e, -e, thenar) * smoothstep(0.004, -0.004, tq[:, 2]) * W[0] * \
            smoothstep(0.034, 0.028, S[0]) * smoothstep(-ea - 0.2, ea - 0.2, C[0])
        # ---- back of the hand (x > 0): padded plate + knuckle guard row
        backside = smoothstep(0.004 - e, 0.010 + e, x)
        kn_y = np.interp(z, [-0.045, -0.031, -0.0105, 0.011, 0.0325, 0.05], [0.082, 0.0865, 0.0955, 0.099, 0.095, 0.090])
        guard = rrect2(z - 0.0005, y - (kn_y - 0.002), 0.0405, 0.0088, 0.0065)
        near_root = np.zeros(n)
        for fi in range(1, 5):
            near_root += W[fi] * smoothstep(0.013, 0.006, S[fi])
        R["knuckle_guard"] = smoothstep(e, -e, guard) * backside * near_root
        gro = 0.0
        for zg in (0.0215, 0.0, -0.0205):
            gro = gro + np.exp(-((z - zg) / 0.0011) ** 2)
        R["guard_groove"] = np.clip(gro, 0, 1) * R["knuckle_guard"]
        plate = rrect2(z + 0.001, y - 0.049, 0.0325, 0.0245, 0.012)
        R["back_plate"] = smoothstep(e, -e, plate) * backside * not_thumb * palm_area
        # ---- wrist strap (charcoal webbing) and gauntlet
        R["strap"] = band(y, -0.0145, -0.0035, e) * smoothstep(0.02, 0.0, y)
        R["gauntlet"] = smoothstep(-0.002, -0.006, y)
        R["palm_area"] = palm_area
        return R

    # ---------------------------------------------------------------- the field
    def sdf(self, P, detail=True):
        d = smin(self.palm(P), self.wrist(P), 0.020)
        fl = self.fingers(P)
        for fi, df in enumerate(fl):
            d = smin(d, df, 0.012 if fi == 0 else 0.0062)
        if not detail:
            return d
        fc = self.finger_coords(P)
        W, S, C, Lt, D = fc
        R = self.regions(P, 1.6, fc)
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        # raised pads / plates (surface pushed out along its normal)
        h = (0.0011 * R["finger_pad"] + 0.0009 * R["tip"] + 0.0017 * R["finger_plate"] + 0.0016 * R["palm_pad"]
             + 0.0014 * R["palm_distal"] + 0.0016 * R["thenar_pad"] + 0.0024 * R["knuckle_guard"] + 0.0017 * R["back_plate"]
             + 0.0011 * R["strap"])
        h -= 0.0010 * R["guard_groove"]
        # fabric creases at the palm-side joint lines, soft wrinkles over the back of the PIP / DIP
        crease = np.zeros(len(P))
        wrink = np.zeros(len(P))
        for fi in range(5):
            s, c, lt = S[fi], C[fi], Lt[fi]
            j = self.joint_s(fi)
            for k, sj in enumerate(j[1:3]):
                g = np.exp(-((s - sj) / 0.0019) ** 2)
                crease += W[fi] * g * smoothstep(0.2, 0.6, c)
                ph = (s - sj + 0.0010 * np.sin(5 * lt)) / 0.0048
                wv = np.cos(ph * TAU) * np.exp(-((s - sj) / 0.0045) ** 2)
                wrink += W[fi] * wv * smoothstep(-0.2, -0.6, c) * smoothstep(0.75, 0.35, np.abs(lt)) * (1.0 if k == 0 else 0.6)
            if fi > 0:
                crease += W[fi] * np.exp(-((s - 0.0085) / 0.0022) ** 2) * smoothstep(0.2, 0.6, c)
        wrink *= (1 - R["finger_plate"]) * (1 - R["tip"])
        h -= 0.0007 * crease
        h += 0.00016 * wrink
        # gauntlet: circumferential compression folds + wavy secondary creases
        phi = np.arctan2(z, x)
        g = R["gauntlet"] * smoothstep(-0.050, -0.040, y)
        folds = 0.0
        for k, (yk, amp) in enumerate(((-0.0075, 1.0), (-0.0195, 1.15), (-0.0295, 0.95), (-0.0375, 0.8))):
            yy = yk + 0.0022 * np.sin(2 * phi + k * 1.7) + 0.0012 * np.sin(5 * phi + k)
            folds = folds + amp * np.exp(-((y - yy) / 0.0026) ** 2) * (0.75 + 0.25 * np.sin(3 * phi + 2 * k))
        h += 0.0011 * folds * g * (1 - R["strap"])
        # back of hand: two soft diagonal fabric creases between the plate and the wrist
        dc = np.exp(-(((y - 0.020) - 0.25 * (z - 0.0)) / 0.0022) ** 2) * smoothstep(0.004, 0.012, x) * (1 - R["back_plate"])
        h -= 0.0004 * dc * smoothstep(0.035, 0.0, np.abs(z))
        return d - h


# =====================================================================================
# Polygonisation: narrow-band surface nets + Newton projection
# =====================================================================================

def eval_chunked(fn, P, chunk=400000):
    out = np.empty(len(P))
    for i in range(0, len(P), chunk):
        out[i:i + chunk] = fn(P[i:i + chunk])
    return out


def surface_nets(fn, lo, hi, h, coarse=4):
    t0 = time.time()
    lo = np.asarray(lo, float)
    hi = np.asarray(hi, float)
    hc = h * coarse
    nc = np.ceil((hi - lo) / hc).astype(int) + 1
    axes_c = [lo[i] + np.arange(nc[i]) * hc for i in range(3)]
    G = np.stack(np.meshgrid(*axes_c, indexing="ij"), -1).reshape(-1, 3)
    Fc = eval_chunked(fn, G).reshape(nc)
    nf = (nc - 1) * coarse + 1
    idx = [np.minimum(np.rint(np.arange(nf[i]) / coarse).astype(int), nc[i] - 1) for i in range(3)]
    Fup = Fc[idx[0]][:, idx[1]][:, :, idx[2]].astype(np.float32)
    bandm = np.abs(Fup) < hc * 1.6
    I = np.nonzero(bandm)
    pts = np.stack([lo[a] + I[a] * h for a in range(3)], -1)
    F = Fup
    F[I] = eval_chunked(fn, pts).astype(np.float32)
    del pts
    inside = F < 0
    nx, ny, nz = F.shape
    quads = []

    def cell_id(i, j, k):
        return (i * (ny - 1) + j) * (nz - 1) + k
    # x edges
    e = inside[:-1, :, :] != inside[1:, :, :]
    e[:, 0, :] = False
    e[:, :, 0] = False
    i, j, k = np.nonzero(e)
    flip = inside[i, j, k]
    q = np.stack([cell_id(i, j - 1, k - 1), cell_id(i, j, k - 1), cell_id(i, j, k), cell_id(i, j - 1, k)], -1)
    q[~flip] = q[~flip][:, ::-1]
    quads.append(q)
    # y edges: plane (z, x)
    e = inside[:, :-1, :] != inside[:, 1:, :]
    e[0, :, :] = False
    e[:, :, 0] = False
    i, j, k = np.nonzero(e)
    flip = inside[i, j, k]
    q = np.stack([cell_id(i - 1, j, k - 1), cell_id(i - 1, j, k), cell_id(i, j, k), cell_id(i, j, k - 1)], -1)
    q[~flip] = q[~flip][:, ::-1]
    quads.append(q)
    # z edges: plane (x, y)
    e = inside[:, :, :-1] != inside[:, :, 1:]
    e[0, :, :] = False
    e[:, 0, :] = False
    i, j, k = np.nonzero(e)
    flip = inside[i, j, k]
    q = np.stack([cell_id(i - 1, j - 1, k), cell_id(i, j - 1, k), cell_id(i, j, k), cell_id(i - 1, j, k)], -1)
    q[~flip] = q[~flip][:, ::-1]
    quads.append(q)
    Q = np.concatenate(quads)
    cells, inv = np.unique(Q.ravel(), return_inverse=True)
    Q = inv.reshape(-1, 4)
    ci = cells // ((ny - 1) * (nz - 1))
    cj = (cells // (nz - 1)) % (ny - 1)
    ck = cells % (nz - 1)
    Vt = np.stack([lo[0] + (ci + 0.5) * h, lo[1] + (cj + 0.5) * h, lo[2] + (ck + 0.5) * h], -1)
    log("surface nets: grid %s, band %d pts, %d verts, %d quads, %.1fs" % (tuple(F.shape), len(I[0]), len(Vt), len(Q), time.time() - t0))
    return Vt, Q


def project(fn, Vt, h, iters=4):
    eps = h * 0.25
    for it in range(iters):
        f = eval_chunked(fn, Vt)
        g = np.stack([(eval_chunked(fn, Vt + np.array(o) * eps) - f) / eps
                      for o in ((1, 0, 0), (0, 1, 0), (0, 0, 1))], -1)
        g2 = np.maximum((g * g).sum(1), 1e-6)
        step = (f / g2)[:, None] * g
        ln = np.linalg.norm(step, axis=1)
        step *= np.minimum(1.0, 1.5 * h / np.maximum(ln, 1e-12))[:, None]
        Vt = Vt - step
    log("projection residual: mean %.2e max %.2e" % (np.abs(f).mean(), np.abs(f).max()))
    return Vt


def mesh_from_arrays(name, Vt, F):
    """F: (n, k) int array (all polygons with k corners) or list of arrays."""
    me = bpy.data.meshes.new(name)
    Fs = F if isinstance(F, list) else [F]
    nv = len(Vt)
    me.vertices.add(nv)
    me.vertices.foreach_set("co", np.asarray(Vt, np.float32).ravel())
    loops = np.concatenate([f.ravel() for f in Fs]).astype(np.int32)
    starts = []
    s = 0
    for f in Fs:
        k = f.shape[1]
        starts.append(s + np.arange(len(f)) * k)
        s += len(f) * k
    starts = np.concatenate(starts).astype(np.int32)
    me.loops.add(len(loops))
    me.loops.foreach_set("vertex_index", loops)
    me.polygons.add(len(starts))
    me.polygons.foreach_set("loop_start", starts)
    me.update(calc_edges=True)
    me.validate(clean_customdata=False)
    ob = geo.link(bpy.data.objects.new(name, me))
    return ob


def glove_hi(G, h=0.0005):
    lo = (-0.074, -0.078, -0.060)
    hi = (0.040, 0.222, 0.122)
    Vt, Q = surface_nets(G.sdf, lo, hi, h)
    Vt = project(G.sdf, Vt, h)
    ob = mesh_from_arrays("glove_hi", Vt, Q)
    ob.data.shade_smooth()
    return ob


def set_face_mat(ob, key):
    me = ob.data
    a = me.attributes.get("sc_mat") or me.attributes.new("sc_mat", "INT", "FACE")
    a.data.foreach_set("value", np.full(len(me.polygons), lib.INDEX[key], np.int32))


def decimate(ob, target_tris):
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    m = ob.modifiers.new("Dec", "DECIMATE")
    m.decimate_type = "COLLAPSE"
    m.ratio = min(1.0, target_tris / max(tris, 1))
    m.use_collapse_triangulate = True
    geo.apply_modifiers(ob)
    triangulate(ob)
    return ob


def triangulate(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()


# =====================================================================================
# Hard parts: wrist bearing ring with bayonet coupling + display (forearm), sleeve and strap
# =====================================================================================

DISPLAY_PHI = 58.0        # display: degrees from +X (back of the hand) towards +Z (thumb side)
SLEEVE_SEAM_PHI = -115.0  # sleeve seam line on the underside
LUG_PHI = (118.0, 238.0, 358.0)
PATCH = dict(phi=62.0, y=-0.228, half_arc=0.024, half_y=0.019)


def _phi_rot(phi):
    """Euler (deg) that turns a box's local X to the radial direction at angle phi around +Y."""
    return (0.0, -phi, 0.0)


def _radial(phi, r, y):
    a = math.radians(phi)
    return (r * math.cos(a), y, r * math.sin(a))


def build_hardware():
    """Returns [(object, sc_mat keys)] of the rigid wrist assembly (all weighted to forearm)."""
    P = []

    def lathe(prof, mat, name, sides=44, bevel=0.0):
        return geo.lathe(prof, (0, 0, 0), (-90, 0, 0), mat, sides, name, bevel=bevel, seg=2,
                         close_start=False, close_end=False)
    # rubber seal where the glove gauntlet enters the ring
    P.append(geo.torus(0.0381, 0.0030, (0, -0.0372, 0), (-90, 0, 0), "rubber_seal", sides=48, ring_sides=8, name="seal_glove"))
    # glove-side race (white anodised)
    P.append(lathe([(0.0366, -0.0378), (0.0418, -0.0376), (0.0446, -0.0390), (0.0456, -0.0418), (0.0458, -0.0468),
                    (0.0366, -0.0468), (0.0366, -0.0378)], "plastic_white", "race_glove"))
    # bearing (bare machined aluminium) with a cyan light line
    P.append(lathe([(0.0452, -0.0466), (0.0474, -0.0469), (0.0482, -0.0482), (0.0482, -0.0590), (0.0474, -0.0603),
                    (0.0452, -0.0606), (0.0452, -0.0466)], "steel", "bearing"))
    P.append(lathe([(0.0480, -0.0530), (0.0486, -0.0531), (0.0486, -0.0543), (0.0480, -0.0544), (0.0480, -0.0530)],
                   "emissive_cyan", "light_line", sides=48))
    # bayonet locking collar (charcoal anodised) + three lugs
    P.append(lathe([(0.0470, -0.0604), (0.0494, -0.0608), (0.0505, -0.0624), (0.0506, -0.0716), (0.0496, -0.0733),
                    (0.0470, -0.0738), (0.0470, -0.0604)], "paint_charcoal", "collar"))
    for k, ph in enumerate(LUG_PHI):
        P.append(geo.box((0.0060, 0.0085, 0.0130), _radial(ph, 0.0518, -0.0672), _phi_rot(ph), "paint_charcoal",
                         bevel=0.0016, seg=2, name="lug%d" % k))
        P.append(geo.box((0.0016, 0.0030, 0.0070), _radial(ph, 0.0550, -0.0672), _phi_rot(ph), "steel",
                         bevel=0.0005, seg=1, name="lug_pin%d" % k))
    # suit-side ring (white) with orange stripe, sleeve seal
    P.append(lathe([(0.0462, -0.0736), (0.0488, -0.0740), (0.0496, -0.0752), (0.0496, -0.0790), (0.0484, -0.0806),
                    (0.0462, -0.0808), (0.0462, -0.0736)], "plastic_white", "race_suit"))
    P.append(lathe([(0.0494, -0.0762), (0.0499, -0.0763), (0.0499, -0.0779), (0.0494, -0.0780), (0.0494, -0.0762)],
                   "paint_orange", "stripe", sides=48))
    P.append(geo.torus(0.0478, 0.0026, (0, -0.0818, 0), (-90, 0, 0), "rubber_seal", sides=48, ring_sides=8, name="seal_suit"))
    # wrist display on the bearing (top-outer side, visible in first person)
    ph = DISPLAY_PHI
    P.append(geo.box((0.0080, 0.0230, 0.0300), _radial(ph, 0.0494, -0.0528), _phi_rot(ph), "paint_charcoal",
                     bevel=0.0020, seg=2, name="disp_housing"))
    P.append(geo.box((0.0012, 0.0172, 0.0236), _radial(ph, 0.0536, -0.0528), _phi_rot(ph), "screen_cyan",
                     bevel=0.0003, seg=1, name="disp_screen"))
    for k, dy in enumerate((-0.0072, 0.0072)):
        P.append(geo.cyl(0.0017, 0.0026, _radial(ph - 20.5, 0.0528, -0.0528 + dy), (0, 90 - ph + 20.5, 0),
                         "paint_orange" if k == 0 else "steel", sides=10, name="disp_btn%d" % k))
    for o in P:
        if o.name.split(".")[0] in ("seal_glove", "race_glove", "bearing", "light_line", "collar", "race_suit", "stripe", "seal_suit"):
            o["lathe"] = True
    return P


def sleeve_radius(y, phi, fine):
    """Orange suit sleeve radius at (y, phi): taper + compression folds near the cuff + broad diagonal folds.
    fine=True adds the small folds and the patch relief (high-res bake source only)."""
    y = np.asarray(y, float)
    phi = np.asarray(phi, float)
    a = np.clip((-y - 0.080) / 0.32, 0, 1)
    r = 0.0472 + 0.0150 * a ** 0.85
    f = np.zeros(np.broadcast(y, phi).shape)
    for k, yk in enumerate((-0.0935, -0.1160, -0.1420, -0.1690, -0.1960)):
        yy = yk + 0.0042 * np.sin(2 * phi + k * 1.3) + 0.0020 * np.sin(3 * phi + k)
        amp = 0.0034 - 0.00045 * k
        f += amp * np.exp(-((y - yy) / 0.0068) ** 2) * (0.65 + 0.35 * np.sin(2 * phi + 1.1 * k))
    diag = smoothstep(-0.17, -0.22, y) * smoothstep(-0.405, -0.36, y)
    f += 0.0021 * diag * np.sin(TAU * (y / 0.072) + 2 * phi + 0.6) * (0.7 + 0.3 * np.sin(phi + 0.4))
    if fine:
        env = smoothstep(-0.084, -0.10, y)
        f += 0.00065 * env * np.sin(TAU * (y / 0.0125) + 3 * phi + 1.7 * np.sin(2 * phi)) * (0.6 + 0.4 * np.sin(5 * phi - y * 40))
        f += 0.00035 * env * np.sin(TAU * (y / 0.0061) - 4 * phi)
        arc = (phi - math.radians(PATCH["phi"])) * r
        pd = rrect2(arc, y - PATCH["y"], PATCH["half_arc"], PATCH["half_y"], 0.004)
        f += 0.0007 * smoothstep(0.0004, -0.0004, pd)
    return r + f


def sleeve_mesh(name, nphi, ny, fine, y0=-0.0795, y1=-0.405):
    t = np.linspace(0, 1, ny)
    ys = y0 + (y1 - y0) * t ** 1.25
    ph = np.radians(SLEEVE_SEAM_PHI) + TAU * np.arange(nphi) / nphi
    Y, PH = np.meshgrid(ys, ph, indexing="ij")
    R = sleeve_radius(Y, PH, fine)
    verts = np.stack([np.cos(PH) * R * 0.985, Y, np.sin(PH) * R], -1).reshape(-1, 3)
    i, j = np.meshgrid(np.arange(ny - 1), np.arange(nphi), indexing="ij")
    i, j = i.ravel(), j.ravel()
    j1 = (j + 1) % nphi
    quads = np.stack([i * nphi + j, i * nphi + j1, (i + 1) * nphi + j1, (i + 1) * nphi + j], -1)
    # cap at the far end
    c = len(verts)
    verts = np.vstack([verts, [[0, y1 - 0.004, 0]]])
    last = (ny - 1) * nphi
    tris = np.stack([last + np.arange(nphi), np.full(nphi, c), last + (np.arange(nphi) + 1) % nphi], -1)
    ob = mesh_from_arrays(name, verts, [quads, tris])
    ob.data.shade_smooth()
    # analytic UVs: u = arc length (metres), v = y; the cap is its own planar island
    rm = float(R.mean())
    u0 = (j / nphi) * TAU * rm
    u1 = ((j + 1) / nphi) * TAU * rm
    v0 = ys[i]
    v1 = ys[i + 1]
    quv = np.stack([np.stack([u0, v0], -1), np.stack([u1, v0], -1), np.stack([u1, v1], -1), np.stack([u0, v1], -1)], 1)
    cap = verts[tris.ravel()][:, [0, 2]].reshape(-1, 3, 2) * 0.6 + np.array([0.6, 0.0])
    uvs = np.concatenate([quv.reshape(-1, 2), cap.reshape(-1, 2)])
    lay = ob.data.uv_layers.new(name="UVMap")
    lay.data.foreach_set("uv", uvs.astype(np.float32).ravel())
    set_face_mat(ob, "fabric_orange")
    return ob


def strap_mesh(name, nphi, y0=-0.1235, y1=-0.1425, th=0.0023):
    """Webbing strap around the sleeve (follows the big folds), open edges tucked into the sleeve."""
    prof = [(y0, -0.0006), (y0 - 0.0006, th * 0.75), (y0 - 0.0018, th), (y1 + 0.0018, th), (y1 + 0.0006, th * 0.75), (y1, -0.0006)]
    ph = np.radians(SLEEVE_SEAM_PHI) + TAU * np.arange(nphi) / nphi
    rows = []
    for y, o in prof:
        r = sleeve_radius(np.full(nphi, -0.133), ph, False) - 0.0003 + o
        rows.append(np.stack([np.cos(ph) * r * 0.985, np.full(nphi, y), np.sin(ph) * r], -1))
    verts = np.concatenate(rows)
    ny = len(prof)
    i, j = np.meshgrid(np.arange(ny - 1), np.arange(nphi), indexing="ij")
    i, j = i.ravel(), j.ravel()
    j1 = (j + 1) % nphi
    quads = np.stack([i * nphi + j, i * nphi + j1, (i + 1) * nphi + j1, (i + 1) * nphi + j], -1)
    ob = mesh_from_arrays(name, verts, quads)
    ob.data.shade_smooth()
    rm = 0.050
    vs = np.cumsum([0] + [math.hypot(prof[k + 1][0] - prof[k][0], prof[k + 1][1] - prof[k][1]) for k in range(ny - 1)])
    u0 = (j / nphi) * TAU * rm
    u1 = ((j + 1) / nphi) * TAU * rm
    quv = np.stack([np.stack([u0, vs[i]], -1), np.stack([u1, vs[i]], -1), np.stack([u1, vs[i + 1]], -1),
                    np.stack([u0, vs[i + 1]], -1)], 1)
    lay = ob.data.uv_layers.new(name="UVMap")
    lay.data.foreach_set("uv", quv.reshape(-1).astype(np.float32))
    set_face_mat(ob, "rubber")
    return ob


def strap_hardware():
    P = []
    ph = 22.0
    r = float(sleeve_radius(-0.133, math.radians(ph), False)) + 0.0023
    P.append(geo.box((0.0042, 0.0250, 0.0230), _radial(ph, r + 0.0016, -0.1330), _phi_rot(ph), "steel", bevel=0.0012, seg=2,
                     name="buckle"))
    P.append(geo.box((0.0016, 0.0120, 0.0150), _radial(ph, r + 0.0040, -0.1330), _phi_rot(ph), "paint_charcoal", bevel=0.0005,
                     seg=1, name="buckle_bar"))
    P.append(geo.box((0.0030, 0.0200, 0.0160), _radial(ph - 13.0, r + 0.0008, -0.1290), _phi_rot(ph - 13.0), "paint_orange",
                     bevel=0.0010, seg=2, name="pull_tab"))
    return P


# =====================================================================================
# UVs: pattern-piece charts for the glove, smart projection for the hard parts
# =====================================================================================

def face_arrays(me):
    n = len(me.polygons)
    cen = np.empty(n * 3)
    me.polygons.foreach_get("center", cen)
    return cen.reshape(-1, 3)


def glove_labels(G, ob):
    """Chart label per face: 0 palm/gauntlet front, 1 back, 2..9 finger fronts/backs, 10/11 thumb."""
    me = ob.data
    cen = face_arrays(me)
    W, S, C, Lt, D = G.finger_coords(cen)
    own = W.argmax(0)
    lab = np.where(cen[:, 0] < 0.0005, 0, 1)
    for fi in range(5):
        root = 0.022 if fi == 0 else 0.0045
        sel = (own == fi) & (S[fi] > root)
        base = 10 if fi == 0 else 2 * fi
        lab = np.where(sel, np.where(C[fi] > 0.0, base, base + 1), lab)
    # clean-up: majority filter over face neighbours, then merge tiny components
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    nb = [[f2.index for e in f.edges for f2 in e.link_faces if f2.index != f.index] for f in bm.faces]
    for it in range(3):
        new = lab.copy()
        for i, ns in enumerate(nb):
            vals = lab[ns]
            if len(vals) and (vals != lab[i]).sum() >= 2:
                cnt = np.bincount(vals)
                new[i] = cnt.argmax()
        lab = new
    for it in range(4):
        seen = np.zeros(len(lab), bool)
        changed = False
        for i in range(len(lab)):
            if seen[i]:
                continue
            comp, stack = [i], [i]
            seen[i] = True
            while stack:
                k = stack.pop()
                for m in nb[k]:
                    if not seen[m] and lab[m] == lab[i]:
                        seen[m] = True
                        stack.append(m)
                        comp.append(m)
            if len(comp) < 60:
                border = [lab[m] for k in comp for m in nb[k] if lab[m] != lab[i]]
                if border:
                    lab[comp] = np.bincount(border).argmax()
                    changed = True
        if not changed:
            break
    # seams
    for e in bm.edges:
        lf = e.link_faces
        e.seam = bool(len(lf) == 2 and lab[lf[0].index] != lab[lf[1].index])
    bm.to_mesh(me)
    bm.free()
    a = me.attributes.get("chart") or me.attributes.new("chart", "INT", "FACE")
    a.data.foreach_set("value", lab.astype(np.int32))
    return lab


def unwrap_seams(ob):
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    for o in bpy.context.scene.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.reveal()
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.unwrap(method="ANGLE_BASED", fill_holes=True, correct_aspect=True, margin=0.0)
    bpy.ops.object.mode_set(mode="OBJECT")


def lathe_seams(ob):
    """Revolved part (axis +Y): cut one meridian and the innermost circumferential loops -> strip islands."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    rs = [math.hypot(v.co.x, v.co.z) for v in bm.verts]
    rmin = min(rs)
    angs = [math.atan2(v.co.z, v.co.x) for v in bm.verts]
    a0 = min(angs, key=lambda a: abs(a - math.radians(-100.0)))
    for e in bm.edges:
        i, j = e.verts[0].index, e.verts[1].index
        mer = abs(angs[i] - a0) < 1e-4 and abs(angs[j] - a0) < 1e-4
        inner = rs[i] < rmin + 2e-4 and rs[j] < rmin + 2e-4 and abs(e.verts[0].co.y - e.verts[1].co.y) < 1e-6
        e.seam = bool(mer or inner)
    bm.to_mesh(ob.data)
    bm.free()


def smart_uv(ob):
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    for o in bpy.context.scene.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=0.0, area_weight=0.0, correct_aspect=True,
                             scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")


def uv_islands(me):
    """Island id per face (faces sharing a vertex with the same UV)."""
    n = len(me.polygons)
    start = np.empty(n, np.int32)
    total = np.empty(n, np.int32)
    me.polygons.foreach_get("loop_start", start)
    me.polygons.foreach_get("loop_total", total)
    vidx = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", vidx)
    uvs = np.empty(len(me.loops) * 2, np.float32)
    me.uv_layers.active.data.foreach_get("uv", uvs)
    uvs = uvs.reshape(-1, 2)
    parent = np.arange(n)

    def find(i):
        r = i
        while parent[r] != r:
            r = parent[r]
        while parent[i] != r:
            parent[i], i = r, parent[i]
        return r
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
    return np.unique(roots, return_inverse=True)[1], start, total, uvs


def scale_islands_to_metres(ob, factor_of_face=None):
    """Scales every UV island so 1 UV unit = 1 m (times a per-face factor), keeps island centres."""
    me = ob.data
    isl, start, total, uvs = uv_islands(me)
    areas = np.empty(len(me.polygons))
    me.polygons.foreach_get("area", areas)
    loop_face = np.repeat(np.arange(len(me.polygons)), total)
    # uv area per face (fan)
    ua = np.zeros(len(me.polygons))
    for k in range(1, int(total.max()) - 1):
        sel = total > k + 1
        a, b, c = uvs[start[sel]], uvs[start[sel] + k], uvs[start[sel] + k + 1]
        ua[sel] += 0.5 * np.abs((b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (c[:, 0] - a[:, 0]) * (b[:, 1] - a[:, 1]))
    fac = np.ones(len(me.polygons)) if factor_of_face is None else factor_of_face
    out = uvs.copy()
    for i in range(isl.max() + 1):
        fs = isl == i
        s = math.sqrt(areas[fs].sum() / max(ua[fs].sum(), 1e-12)) * float(fac[fs].mean())
        ls = fs[loop_face]
        c = uvs[ls].mean(0)
        out[ls] = (uvs[ls] - c) * s
    me.uv_layers.active.data.foreach_set("uv", out.ravel())
    return isl


def pack(ob, size):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    margin = 7.0 / size
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=margin,
                            shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


def uv_stats(ob, size, sel=None):
    me = ob.data
    isl, start, total, uvs = uv_islands(me)
    areas = np.empty(len(me.polygons))
    me.polygons.foreach_get("area", areas)
    ua = np.zeros(len(me.polygons))
    for k in range(1, int(total.max()) - 1):
        s = total > k + 1
        a, b, c = uvs[start[s]], uvs[start[s] + k], uvs[start[s] + k + 1]
        ua[s] += 0.5 * np.abs((b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (c[:, 0] - a[:, 0]) * (b[:, 1] - a[:, 1]))
    if sel is None:
        sel = np.ones(len(areas), bool)
    dens = size * math.sqrt(ua[sel].sum() / max(areas[sel].sum(), 1e-12))
    return dens, float(ua.sum()), int(isl.max() + 1)


# =====================================================================================
# Skin weights
# =====================================================================================

BONES = ["hand", "forearm"] + ["%s_%02d" % (f, k + 1) for f in FINGER_NAMES for k in range(3)]


def glove_weights(G, Vt):
    """Per-vertex weights (n, len(BONES)) for the glove body: rigid phalanges with smooth joint blends,
    soft finger ownership, wrist blend to the forearm."""
    n = len(Vt)
    Wt = np.zeros((n, len(BONES)))
    W, S, C, Lt, D = G.finger_coords(Vt)
    hand = np.zeros(n)
    for fi, f in enumerate(FINGER_NAMES):
        j = G.joint_s(fi)
        s, c = S[fi], C[fi]
        if f == "thumb":
            t0 = smoothstep(0.002, 0.026, s + 0.006 * np.clip(-c, 0, 1))   # thenar follows the metacarpal softly
            b1, b2 = 0.0050, 0.0042
        else:
            c0 = 0.0010 + 0.0050 * np.clip(c, 0, 1)   # palm-side root crease lies further out
            t0 = smoothstep(c0 - 0.0080, c0 + 0.0080, s)
            b1, b2 = 0.0046, 0.0040
        t1 = smoothstep(j[1] - b1, j[1] + b1, s)
        t2 = smoothstep(j[2] - b2, j[2] + b2, s)
        hand += W[fi] * (1 - t0)
        Wt[:, BONES.index("%s_01" % f)] += W[fi] * (t0 - t1)
        Wt[:, BONES.index("%s_02" % f)] += W[fi] * (t1 - t2)
        Wt[:, BONES.index("%s_03" % f)] += W[fi] * t2
    Wt[:, 0] = hand
    fw = smoothstep(-0.003, -0.033, Vt[:, 1])
    Wt *= (1 - fw)[:, None]
    Wt[:, 1] += fw
    return np.clip(Wt, 0, None)


def smooth_weights(me, Wt, iters=5, lam=0.5):
    ne = len(me.edges)
    ev = np.empty(ne * 2, np.int32)
    me.edges.foreach_get("vertices", ev)
    ev = ev.reshape(-1, 2)
    nv = len(me.vertices)
    deg = np.bincount(ev.ravel(), minlength=nv).astype(float)
    for it in range(iters):
        acc = np.zeros_like(Wt)
        np.add.at(acc, ev[:, 0], Wt[ev[:, 1]])
        np.add.at(acc, ev[:, 1], Wt[ev[:, 0]])
        avg = acc / np.maximum(deg, 1)[:, None]
        Wt = Wt * (1 - lam) + avg * lam
    return Wt


def limit_normalize(Wt, k=4, eps=0.01):
    idx = np.argsort(-Wt, axis=1)
    keep = np.zeros_like(Wt, bool)
    np.put_along_axis(keep, idx[:, :k], True, axis=1)
    Wt = np.where(keep & (Wt > eps), Wt, 0.0)
    Wt /= np.maximum(Wt.sum(1, keepdims=True), 1e-9)
    return Wt


def write_groups(ob, Wt, sfx):
    groups = [ob.vertex_groups.new(name=b + sfx) for b in BONES]
    for bi, g in enumerate(groups):
        col = Wt[:, bi]
        nz = np.nonzero(col > 0)[0]
        if len(nz) == 0:
            continue
        # group identical weights to reduce API calls
        vals = np.round(col[nz], 4)
        order = np.argsort(vals)
        nz, vals = nz[order], vals[order]
        cuts = np.nonzero(np.diff(vals))[0] + 1
        for a, b in zip(np.r_[0, cuts], np.r_[cuts, len(vals)]):
            g.add(nz[a:b].tolist(), float(vals[a]), "REPLACE")


# =====================================================================================
# Armature, assembly, export
# =====================================================================================

def build_armature(B, side, name):
    sfx = "_R" if side > 0 else "_L"
    data = bpy.data.armatures.new(name)
    arm = geo.link(bpy.data.objects.new(name, data))
    data.display_type = "STICK"
    for o in bpy.context.scene.objects:
        o.select_set(False)
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")

    def mp(v):
        return V((float(v[0]) * side, float(v[1]), float(v[2])))
    for bn in BONES:
        b = B[bn]
        eb = data.edit_bones.new(bn + sfx)
        eb.head = mp(b["head"])
        eb.tail = mp(b["tail"])
        eb.align_roll(mp(b["w"]))
        eb.use_deform = True
        if b["parent"]:
            eb.parent = data.edit_bones[b["parent"] + sfx]
            eb.use_connect = bool(b["parent"] != "hand" and np.linalg.norm(b["head"] - B[b["parent"]]["tail"]) < 1e-6)
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def build_right(G, B, opts):
    """Builds the right hand game mesh (UVs, weights) + the high-res bake source. Returns (mesh, hi, info)."""
    t0 = time.time()
    hi_glove = glove_hi(G, 0.0005)
    set_face_mat(hi_glove, "fabric_white")
    hw = build_hardware() + strap_hardware()
    sleeve_lo = sleeve_mesh("sleeve", 36, 52, False)
    sleeve_hi = sleeve_mesh("sleeve_hi", 192, 470, True)
    strap = strap_mesh("strap", 40)
    strap_hi = strap_mesh("strap_hi", 160)

    # game glove = decimated copy of the high-res surface
    other = sum(len(p.vertices) - 2 for o in hw + [sleeve_lo, strap] for p in o.data.polygons)
    budget = opts.get("budget", 29400)
    glove = geo.duplicate(hi_glove, "glove")
    decimate(glove, budget - other)
    log("tris: glove %d, hard parts + sleeve + strap %d" % (sum(len(p.vertices) - 2 for p in glove.data.polygons), other))
    # charts + angle based unwrap of the glove
    lab = glove_labels(G, glove)
    unwrap_seams(glove)
    # hidden faces inside the bearing ring get little texture space
    cen = face_arrays(glove.data)
    fac = np.where(cen[:, 1] < -0.044, 0.15, 1.0)
    scale_islands_to_metres(glove, fac)
    for o in hw:
        if o.get("lathe"):
            lathe_seams(o)
            unwrap_seams(o)
        else:
            smart_uv(o)
        scale_islands_to_metres(o)
    for o in (sleeve_lo, strap):
        cenS = face_arrays(o.data)
        # the sleeve is further from the camera and mostly off-screen behind the elbow
        f = np.where(cenS[:, 1] > -0.20, 0.62, 0.40)
        if o is sleeve_lo:
            f[-36:] = 0.05   # end cap
        scale_islands_to_metres(o, f)
    # bake sources: copies of the hard parts join the high-res mesh
    hi_parts = [hi_glove, sleeve_hi, strap_hi] + [geo.duplicate(o, o.name + "_hi") for o in hw]
    hi = geo.join(hi_parts, "Gear_Hand_Hi")
    mesh = geo.join([glove, sleeve_lo, strap] + hw, "Gear_HandRight_Mesh")
    # FBX: everything smooth except the hard-part creases (custom normals of the geo parts survive the join)
    pack(mesh, opts["tex"])
    me = mesh.data
    mats = np.empty(len(me.polygons), np.int32)
    me.attributes["sc_mat"].data.foreach_get("value", mats)
    glove_faces = mats == lib.INDEX["fabric_white"]
    sleeve_faces = mats == lib.INDEX["fabric_orange"]
    d_all = uv_stats(mesh, opts["tex"])
    d_glove = uv_stats(mesh, opts["tex"], glove_faces & (face_arrays(me)[:, 1] > -0.03))
    d_sleeve = uv_stats(mesh, opts["tex"], sleeve_faces & (face_arrays(me)[:, 1] > -0.20))
    info = dict(density_glove=d_glove[0], density_sleeve_near=d_sleeve[0], density_all=d_all[0],
                uv_coverage=d_all[1], islands=d_all[2])
    log("uv: glove %.0f px/m, sleeve (near) %.0f px/m, overall %.0f px/m, coverage %.0f%%, %d islands" % (
        d_glove[0], d_sleeve[0], d_all[0], d_all[1] * 100, d_all[2]))
    # weights
    Vt = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", Vt)
    Vt = Vt.reshape(-1, 3)
    vg = np.zeros(len(Vt), bool)
    loop_v = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", loop_v)
    start = np.empty(len(me.polygons), np.int32)
    total = np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("loop_start", start)
    me.polygons.foreach_get("loop_total", total)
    lf = np.repeat(np.arange(len(me.polygons)), total)
    vg[loop_v[glove_faces[lf]]] = True
    Wt = np.zeros((len(Vt), len(BONES)))
    Wt[vg] = glove_weights(G, Vt[vg])
    Wt[~vg, BONES.index("forearm")] = 1.0
    Ws = smooth_weights(me, Wt, 6, 0.5)
    Wt[vg] = Ws[vg]
    Wt = limit_normalize(Wt)
    mesh["weights"] = 0
    info["Wt"] = Wt
    info["time"] = time.time() - t0
    return mesh, hi, info


def finish_hand(mesh, B, side, Wt):
    """Vertex groups, armature, single hero slot."""
    sfx = "_R" if side > 0 else "_L"
    label = "Right" if side > 0 else "Left"
    write_groups(mesh, Wt, sfx)
    me = mesh.data
    me.materials.clear()
    m = bpy.data.materials.get(SLOT) or bpy.data.materials.new(SLOT)
    me.materials.append(m)
    me.polygons.foreach_set("material_index", np.zeros(len(me.polygons), np.int32))
    arm = build_armature(B, side, "Gear_Hand%s_Rig" % label)
    mesh.parent = arm
    mod = mesh.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    mod.use_vertex_groups = True
    mesh["sc_hero_tex"] = TEX_PREFIX
    return arm


def mirror_mesh(src, name):
    """Left hand: mirror the vertex data across X (UVs unchanged, winding flipped back)."""
    ob = geo.duplicate(src, name)
    for g in list(ob.vertex_groups):
        ob.vertex_groups.remove(g)
    ob.modifiers.clear()
    ob.parent = None
    me = ob.data
    me.transform(Matrix.Scale(-1.0, 4, (1, 0, 0)))
    me.flip_normals()
    me.update()
    return ob


def export_fbx(arm, mesh, path):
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


def verify_fbx(hands):
    """Re-imports the exported FBX files and checks bones, weights, the material slot and the curl sign."""
    for side, (m0, a0) in hands.items():
        label = "Right" if side > 0 else "Left"
        sfx = "_R" if side > 0 else "_L"
        path = os.path.join(OUT, "Gear_Hand%s.fbx" % label)
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=path)
        new = [o for o in bpy.data.objects if o not in before]
        arm = next(o for o in new if o.type == "ARMATURE")
        mesh = next(o for o in new if o.type == "MESH")
        bones = sorted(b.name for b in arm.data.bones)
        roots = [b.name for b in arm.data.bones if b.parent is None]
        slots = [s.material.name.split(".")[0] if s.material else None for s in mesh.material_slots]
        me = mesh.data
        counts = np.array([len([g for g in v.groups if g.weight > 1e-4]) for v in me.vertices])
        sums = np.array([sum(g.weight for g in v.groups) for v in me.vertices])
        mod = any(md.type == "ARMATURE" and md.object == arm for md in mesh.modifiers)
        # curl test: +60 deg about local X on index_01 must move the index tip towards the palm
        gi = mesh.vertex_groups["index_03" + sfx].index
        tipv = max((v for v in me.vertices if any(g.group == gi and g.weight > 0.9 for g in v.groups)),
                   key=lambda v: (mesh.matrix_world @ v.co).length)
        dg = bpy.context.evaluated_depsgraph_get()

        def tip_pos():
            bpy.context.view_layer.update()
            ev = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
            tm = ev.to_mesh()
            p = mesh.matrix_world @ tm.vertices[tipv.index].co
            ev.to_mesh_clear()
            return p
        pb = arm.pose.bones["index_01" + sfx]
        pb.rotation_mode = "XYZ"
        p0 = tip_pos()
        pb.rotation_euler = (math.radians(60), 0, 0)
        p1 = tip_pos()
        pb.rotation_euler = (0, 0, 0)
        # palm normal in world space of the import: hand-local -X (right) / +X (left) through the armature matrix
        hb = arm.data.bones["hand" + sfx]
        palm = (arm.matrix_world.to_3x3() @ V((-side, 0, 0))).normalized()
        toward = (p1 - p0).dot(palm)
        log("VERIFY %s: bones=%d roots=%s slots=%s max_influences=%d weight_sum=[%.3f, %.3f] armature_mod=%s "
            "curl+60 tip moves %.4f m towards the palm (%s)" % (
                label, len(bones), roots, slots, counts.max(), sums.min(), sums.max(), mod, toward,
                "OK" if toward > 0.01 else "WRONG"))
        for o in new:
            bpy.data.objects.remove(o, do_unlink=True)


# =====================================================================================
# Poses: flex per joint (deg, + = curl about the finger's flex axis) + thumb_01 twist (deg about its own axis)
# =====================================================================================

POSE_ORDER = ["Open", "MagnetGrip", "CutterGrip", "Fist", "Relaxed", "Reach", "Hold", "Point", "Handle"]
# finger -> (MCP, PIP, DIP) flex; "twist" = thumb_01 twist. Grips / Hold / Handle are refined by solve_grasp().
POSES = {
    "Open": {},
    "Relaxed": {"thumb": (24, 12, 16), "index": (12, 20, 12), "middle": (16, 26, 15), "ring": (20, 30, 17),
                "pinky": (24, 34, 19), "twist": 14},
    "Reach": {"thumb": (36, 6, 8), "index": (-6, 2, 2), "middle": (-4, 3, 2), "ring": (-2, 4, 3), "pinky": (0, 5, 3),
              "twist": 30},
    "Fist": {"thumb": (28, 34, 34), "index": (86, 100, 58), "middle": (88, 102, 58), "ring": (88, 102, 58),
             "pinky": (88, 98, 56), "twist": 26},
    "Point": {"thumb": (26, 30, 26), "index": (2, 4, 2), "middle": (84, 100, 56), "ring": (86, 100, 56),
              "pinky": (86, 96, 54), "twist": 24},
}
JOINT_LIMITS = {"thumb": ((-10, 60), (-5, 70), (-5, 80)), "default": ((-10, 95), (0, 110), (0, 85))}


def pose_angles(name):
    p = POSES.get(name, {})
    ang = np.zeros((5, 3))
    for fi, f in enumerate(FINGER_NAMES):
        if f in p:
            ang[fi] = p[f]
    return ang, float(p.get("twist", 0.0))


def bone_mats(B, ang, twist):
    """Posed 4x4 matrices (rest -> posed, right-hand Blender hand space) for every bone."""
    M = {"hand": np.eye(4), "forearm": np.eye(4)}
    for fi, f in enumerate(FINGER_NAMES):
        acc = np.eye(4)
        for k in range(3):
            bn = "%s_%02d" % (f, k + 1)
            b = B[bn]
            D = _rot(b["u"], ang[fi, k])
            if f == "thumb" and k == 0 and twist:
                D = D @ _rot(B["thumb_01"]["d"], twist)
            A = np.eye(4)
            A[:3, :3] = D
            A[:3, 3] = b["head"] - D @ b["head"]
            acc = acc @ A
            M[bn] = acc.copy()
    return M


def lbs(Vt, Wt, M):
    out = np.zeros_like(Vt)
    for bi, bn in enumerate(BONES):
        w = Wt[:, bi]
        nz = w > 0
        if not nz.any():
            continue
        m = M[bn]
        out[nz] += w[nz, None] * (Vt[nz] @ m[:3, :3].T + m[:3, 3])
    return out


def set_pose(arm, name_or_angles, side, B, twist=None):
    """Poses a Blender armature. Uses quaternions so the thumb twist matches EvaHandRig.Apply()."""
    if isinstance(name_or_angles, str):
        ang, tw = pose_angles(name_or_angles)
    else:
        ang, tw = name_or_angles, (twist or 0.0)
    sfx = "_R" if side > 0 else "_L"
    Mir = np.diag([side, 1.0, 1.0])
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
    for fi, f in enumerate(FINGER_NAMES):
        for k in range(3):
            bn = "%s_%02d" % (f, k + 1)
            b = B[bn]
            D = _rot(b["u"], ang[fi, k])
            if f == "thumb" and k == 0 and tw:
                D = D @ _rot(b["d"], tw)
            D = Mir @ D @ Mir
            pb = arm.pose.bones[bn + sfx]
            Bm = np.array(arm.data.bones[bn + sfx].matrix_local.to_3x3())
            q = Matrix((Bm.T @ D @ Bm).tolist()).to_quaternion()
            pb.rotation_quaternion = q
    bpy.context.view_layer.update()


# ---------------------------------------------------------------- grasp solver

def finger_points(Wt, Vt, fi, every=2):
    cols = [BONES.index("%s_%02d" % (FINGER_NAMES[fi], k + 1)) for k in range(3)]
    s = Wt[:, cols].sum(1)
    sel = np.nonzero(s > 0.35)[0][::every]
    seg = Wt[sel][:, cols].argmax(1)
    return sel, seg


DEBUG_SOLVE = False


def solve_grasp(B, Vt, Wt, sdf_obj, start_ang, twist, fingers=(0, 1, 2, 3, 4), rates=None, tol=0.0006, step=1.5,
                limits=None):
    """Closes each finger until its segments touch the object (sdf_obj(P_hand) < -tol). Joints proximal to a
    touching segment stop; the others keep curling. Returns the angle table."""
    ang = start_ang.copy()
    for fi in fingers:
        f = FINGER_NAMES[fi]
        sel, seg = finger_points(Wt, Vt, fi)
        lim = (limits or {}).get(f) or JOINT_LIMITS["thumb" if fi == 0 else "default"]
        r = np.array((rates or {}).get(f, (1.0, 0.7, 0.5) if fi else (0.5, 1.0, 1.0)))
        active = np.array([True, True, True])
        M = bone_mats(B, ang, twist)
        p0 = lbs(Vt[sel], Wt[sel], M)
        d_acc = sdf_obj(p0)
        for it in range(400):
            if not active.any():
                break
            trial = ang.copy()
            trial[fi] = np.clip(ang[fi] + step * r * active, [l[0] for l in lim], [l[1] for l in lim])
            if np.allclose(trial[fi], ang[fi]):
                break
            M = bone_mats(B, trial, twist)
            p = lbs(Vt[sel], Wt[sel], M)
            d = sdf_obj(p)
            worse = (d < -tol) & (d < d_acc - 2e-5)   # penetrating AND getting deeper
            hit = [k for k in range(3) if worse[seg == k].any()]
            if hit and DEBUG_SOLVE:
                log("solve %s it %d trial %s hit %s min %s" % (f, it, np.round(trial[fi], 1), hit, [round(float(d[seg == k].min()), 4) if (seg == k).any() else None for k in range(3)]))
            if hit:
                new = active & (np.arange(3) > max(hit))
                if (new == active).all():
                    new[np.argmax(active)] = False   # guarantee progress: freeze the most proximal active joint
                active = new
                continue
            ang = trial
            d_acc = d
    return ang


def sdf_sphere(c, r):
    c = np.asarray(c, float)
    return lambda P: np.linalg.norm(P - c, axis=1) - r


def sdf_capsule(a, b, r):
    a = np.asarray(a, float)
    b = np.asarray(b, float)
    return lambda P: sd_round_cone(P, a, b, r, r)


def sdf_bvh(ob, to_obj, keep=None):
    """Signed distance to a mesh object; to_obj (4x4) maps hand space -> object space.
    keep(face_centre) limits the obstacle to part of the mesh (e.g. the grip area of a tool)."""
    from mathutils.bvhtree import BVHTree
    bvh = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())
    R = to_obj[:3, :3]
    t = to_obj[:3, 3]

    def f(P):
        Q = P @ R.T + t
        out = np.empty(len(Q))
        for i, q in enumerate(Q):
            hit, nrm, idx, dist = bvh.find_nearest(V(q), 0.05)
            if hit is None or (keep is not None and not keep(hit)):
                out[i] = 0.05
            else:
                out[i] = dist if (V(q) - hit).dot(nrm) >= 0 else -dist
        return out
    return f


# ---------------------------------------------------------------- tools, placement, pose fitting

GRIP = dict(pos=np.array([0.050, -0.050, 0.002]), tilt=-8.0)   # hand root in tool space (Blender), hand tilt (deg about X)


def build_tool(kind):
    from core import uv
    from export import fbx as fbx_slots
    from generators import a1_reference, a4_a5_gear  # noqa: F401
    fn = a1_reference.magnet if kind == "magnet" else a4_a5_gear.cutter
    ob = fn(0, 0)
    uv.to_atlas(ob)
    fbx_slots.assign_slots(ob)
    ob.name = "Tool_" + kind
    return ob


def hand_in_tool(pos=None, tilt=None):
    """4x4: right hand space -> tool space (Blender) = T(pos) Rx(tilt)."""
    m = np.eye(4)
    m[:3, :3] = _rot((1, 0, 0), GRIP["tilt"] if tilt is None else tilt)
    m[:3, 3] = GRIP["pos"] if pos is None else pos
    return m


def GRIP_AREA(c):
    """Tool faces the fingers may touch: grip, trigger, guard (not the jaws / barrel far ahead)."""
    return c.y < 0.105 and c.z < 0.075 and c.y > -0.06


def GRIP_BODY(c):
    """The pistol grip itself (tilted ~14 deg, front strap at y = 0.03 + z tan 14)."""
    return abs(c.x) < 0.03 and c.z < 0.052 and -0.06 < c.y < 0.036 + 0.25 * c.z


def TRIGGER(c):
    return abs(c.x) < 0.009 and 0.012 < c.y < 0.075 and 0.0 < c.z < 0.058


def fit_grip_x(tool, Vt, Wt):
    """Moves the grip point along hand X so the palm pad presses ~1.5 mm into the grip."""
    hand = Wt[:, BONES.index("hand")] > 0.9
    sel = hand & (Vt[:, 0] < -0.010) & (Vt[:, 1] > 0.02) & (Vt[:, 1] < 0.09)
    pts = Vt[sel][::3]
    lo, hi = 0.020, 0.080
    for it in range(18):
        mid = 0.5 * (lo + hi)
        g = GRIP["pos"].copy()
        g[0] = mid
        d = sdf_bvh(tool, hand_in_tool(g), GRIP_AREA)(pts).min()
        if d < -0.0015:
            lo = mid     # too deep: move the hand further right (+x)
        else:
            hi = mid
    g = GRIP["pos"].copy()
    g[0] = 0.5 * (lo + hi)
    GRIP["pos"] = g
    return g


def solve_poses(B, Vt, Wt, tools):
    """Fits MagnetGrip / CutterGrip on the real tool meshes and Hold / Handle on analytic shapes."""
    t0 = time.time()
    out = {}
    magnet = tools["magnet"]
    g = fit_grip_x(magnet, Vt, Wt)
    log("hand root in tool space (Blender) =", np.round(g, 4))
    for name, kind, start, tw, rates in (
            ("MagnetGrip", "magnet", {"thumb": (30, 10, 4)}, 10.0, {"index": (0.45, 1.0, 0.7)}),
            ("CutterGrip", "cutter", {"thumb": (26, 8, 4)}, 6.0, {"index": (0.6, 1.0, 0.9)})):
        grip = sdf_bvh(tools[kind], hand_in_tool(), GRIP_BODY)
        trig = sdf_bvh(tools[kind], hand_in_tool(), TRIGGER)
        ang = np.zeros((5, 3))
        for fn, v in start.items():
            ang[FINGER_NAMES.index(fn)] = v
        ang = solve_grasp(B, Vt, Wt, trig, ang, tw, fingers=(1,), rates=rates)
        ang = solve_grasp(B, Vt, Wt, grip, ang, tw, fingers=(2, 3, 4, 0), rates=rates)
        out[name] = (ang, tw)
    # Hold: ~8 cm object in front of the fingers, thumb opposed
    f = sdf_sphere((-0.052, 0.108, -0.002), 0.040)
    ang = np.zeros((5, 3))
    ang[0] = (30, 4, 4)
    out["Hold"] = (solve_grasp(B, Vt, Wt, f, ang, 34.0, fingers=(1, 2, 3, 4, 0), rates={"thumb": (0.7, 1.0, 0.8)}), 34.0)
    # Handle: 35 mm rail across the distal palm, slightly diagonal
    a = np.array([-0.037, 0.060, -0.070])
    b = np.array([-0.037, 0.088, 0.075])
    f = sdf_capsule(a, b, 0.0175)
    ang = np.zeros((5, 3))
    ang[0] = (34, 24, 22)   # thumb wraps over the rail (set by hand: it starts inside the rail volume)
    out["Handle"] = (solve_grasp(B, Vt, Wt, f, ang, 22.0, fingers=(1, 2, 3, 4)), 22.0)
    for name, (ang, tw) in out.items():
        POSES[name] = {FINGER_NAMES[fi]: tuple(float(round(x)) for x in ang[fi]) for fi in range(5)}
        POSES[name]["twist"] = tw
    log("pose fitting %.1fs" % (time.time() - t0))


def pose_table_lines():
    lines = []
    for name in POSE_ORDER:
        ang, tw = pose_angles(name)
        row = " | ".join("%s %s" % (f, tuple(int(round(x)) for x in ang[fi])) for fi, f in enumerate(FINGER_NAMES))
        lines.append("POSE %-10s %s | twist %d" % (name, row, int(round(tw))))
    return lines


def csharp_tables(B):
    ax = []
    for f in FINGER_NAMES:
        u = B["%s_01" % f]["u"]
        a = -np.array([u[0], u[2], u[1]])
        ax.append("            new Vector3(%.3ff, %.3ff, %.3ff)," % tuple(a))
    rows = []
    for name in POSE_ORDER:
        ang, tw = pose_angles(name)
        cells = ", ".join("new[] { %s }" % ", ".join("%gf" % round(x) for x in ang[fi]) for fi in range(5))
        rows.append("            new[] { %s }, // %s" % (cells, name))
    tw = ", ".join("%gf" % round(pose_angles(n)[1]) for n in POSE_ORDER)
    d = B["thumb_01"]["d"]
    t = -np.array([d[0], d[2], d[1]])
    return "\n".join(ax), "\n".join(rows), tw, "new Vector3(%.3ff, %.3ff, %.3ff)" % tuple(t)


# ---------------------------------------------------------------- render helpers

def have_textures():
    return os.path.exists(TEX_PREFIX + "_BaseColor.png")


def apply_materials(objs):
    from rendering import preview
    if have_textures():
        preview._apply_preview_materials(objs, TEX)
    else:
        mat = bpy.data.materials.get("Clay") or bpy.data.materials.new("Clay")
        mat.use_nodes = True
        b = mat.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (0.62, 0.6, 0.57, 1)
        for o in objs:
            if o.get("sc_hero_tex"):
                for i in range(len(o.data.materials)):
                    o.data.materials[i] = mat
            else:
                preview._apply_preview_materials([o], TEX)


def setup_scene(res, samples, center, radius, world=(0.012, 0.016, 0.03)):
    from rendering import preview
    preview.setup_render(res, samples)
    bpy.context.scene.world.node_tree.nodes["Background"].inputs[0].default_value = (*world, 1)
    for o in list(bpy.context.scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    preview._lights(V(center), radius)


def posed_points(mesh, ymin=None):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = mesh.evaluated_get(dg)
    me = ev.to_mesh()
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    ev.to_mesh_clear()
    co = co.reshape(-1, 3)
    rest = np.empty(len(mesh.data.vertices) * 3)
    mesh.data.vertices.foreach_get("co", rest)
    rest = rest.reshape(-1, 3)
    if ymin is not None:
        co = co[rest[:, 1] > ymin]
    mw = np.array(mesh.matrix_world)
    return co @ mw[:3, :3].T + mw[:3, 3]


def orbit_frames(pts, views, res, samples, lens=55.0, pad=1.08):
    lo, hi = pts.min(0), pts.max(0)
    c = V(((lo + hi) * 0.5).tolist())
    rad = float(np.linalg.norm(hi - lo)) * 0.5
    setup_scene(res, samples, c, max(rad, 0.08))
    cd = bpy.data.cameras.new("Cam")
    cd.lens = lens
    cd.clip_start = 0.005
    cam = geo.link(bpy.data.objects.new("Cam", cd))
    bpy.context.scene.camera = cam
    aspect = res[0] / res[1]
    fov = 2 * math.atan(18.0 / lens)
    fov_v = 2 * math.atan(math.tan(fov / 2) / max(aspect, 1.0)) if aspect >= 1 else fov
    frames = []
    for az, el in views:
        a, e = math.radians(az), math.radians(el)
        dv = np.array([math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)])
        # distance: fit the projected point cloud
        fwd = -dv
        right = np.cross(fwd, [0, 0, 1.0])
        right /= np.linalg.norm(right)
        up = np.cross(right, fwd)
        q = pts - np.array(c)
        ex = np.abs(q @ right).max()
        ey = np.abs(q @ up).max()
        dist = max(ex / math.tan(fov / 2), ey / math.tan(fov_v / 2)) * pad + float((q @ dv).max())
        cam.location = c + V(dv.tolist()) * dist
        cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
        frames.append(render_still(res))
    return frames


def save_sheet(rows, path):
    from rendering import preview
    sheet = np.concatenate([np.concatenate(r, axis=1) for r in reversed(rows)], axis=0)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    preview._save_jpeg(sheet, path)
    log("render ->", path)


def label_strip(img, text_rows):
    return img


def show_only(objs):
    keep = set(objs)
    for o in bpy.context.scene.objects:
        if o.type == "MESH":
            o.hide_render = o not in keep


# ---------------------------------------------------------------- first person (Unity head space)

def unity_euler(e):
    """Unity Quaternion.Euler(x, y, z) as a 3x3 matrix (Unity coordinates): Z, then X, then Y."""
    x, y, z = [math.radians(a) for a in e]

    def rx(a):
        return np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])

    def ry(a):
        return np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0], [-math.sin(a), 0, math.cos(a)]])

    def rz(a):
        return np.array([[math.cos(a), -math.sin(a), 0], [math.sin(a), math.cos(a), 0], [0, 0, 1]])
    return ry(y) @ rx(x) @ rz(z)


def unity_trs(pos, euler, scale=1.0):
    m = np.eye(4)
    m[:3, :3] = unity_euler(euler) * scale
    m[:3, 3] = pos
    return m


SWAP = np.array([[1, 0, 0, 0], [0, 0, 1, 0], [0, 1, 0, 0], [0, 0, 0, 1.0]])


def to_blender(mu):
    """Unity 4x4 (head space) -> Blender 4x4 (y/z swapped on both sides)."""
    return SWAP @ mu @ SWAP


TOOL_REST = dict(pos=(0.20, -0.235, 0.52), euler=(-4.0, -10.0, -10.0), scale=0.7)   # ToolViewModel
# A11 bare-hand rest placements derived here (hand root in head space, Unity; scale 0.7 like the view model)
FP_IDLE = dict(pos=(0.15, -0.165, 0.29), euler=(-4.0, -18.0, 55.0), scale=0.7)
FP_REACH = dict(pos=(0.10, -0.085, 0.40), euler=(-24.0, -12.0, 35.0), scale=0.7)
SHOULDER_U = (0.19, -0.32, -0.06)   # right shoulder in head space (Unity), sleeve aim for the bare-hand panels


def grip_unity():
    """Hand root placement in tool space for EvaHandRig (Unity localPosition / localEulerAngles)."""
    h2t = hand_in_tool()
    pos_b = h2t[:3, 3]
    pos_u = (pos_b[0], pos_b[2], pos_b[1])
    return pos_u, (-GRIP["tilt"], 0.0, 0.0)


def fp_camera(res):
    cd = bpy.data.cameras.new("FPCam")
    cd.sensor_fit = "VERTICAL"
    cd.angle_y = math.radians(70.0)
    cd.clip_start = 0.01
    cam = geo.link(bpy.data.objects.new("FPCam", cd))
    cam.location = (0, 0, 0)
    cam.rotation_euler = V((0, 1, 0)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    return cam


def fp_lights():
    def add(name, kind, loc, rot, energy, color, size=1.0):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = color
        if kind == "AREA":
            ld.size = size
        ob = geo.link(bpy.data.objects.new(name, ld))
        ob.location = loc
        ob.rotation_euler = (V(rot) - V(loc)).to_track_quat("-Z", "Y").to_euler()
    add("Sun", "SUN", (-3, -1, 4), (0, 0.4, 0), 4.5, (1.0, 0.94, 0.86))
    add("Earth", "AREA", (0.6, 0.4, -0.9), (0.15, 0.4, -0.2), 60.0, (0.45, 0.62, 1.0), 1.2)
    add("Rim", "AREA", (0.8, 1.2, 0.4), (0.15, 0.3, -0.2), 25.0, (0.6, 0.85, 1.0), 0.6)


def render_fp(objs, res=(960, 540), samples=64):
    from rendering import preview
    preview.setup_render(res, samples)
    bpy.context.scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.010, 0.014, 0.030, 1)
    for o in list(bpy.context.scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    fp_lights()
    fp_camera(res)
    show_only(objs)
    return render_still(res)


def place_hand_fp(arm, side, place):
    arm.matrix_world = Matrix(to_blender(unity_trs(place["pos"], place["euler"], place["scale"])).tolist())
    bpy.context.view_layer.update()


def place_tool_fp(tool, arm):
    mt = to_blender(unity_trs(TOOL_REST["pos"], TOOL_REST["euler"], TOOL_REST["scale"]))
    tool.matrix_world = Matrix(mt.tolist())
    pos_u, eul_u = grip_unity()
    mh = to_blender(unity_trs(pos_u, eul_u, 1.0))
    arm.matrix_world = Matrix((mt @ mh).tolist())
    bpy.context.view_layer.update()


def aim_forearm(arm, side, direction_world):
    """Swings forearm_X so the sleeve points along a world direction."""
    sfx = "_R" if side > 0 else "_L"
    pb = arm.pose.bones["forearm" + sfx]
    bone = arm.data.bones["forearm" + sfx]
    rest_dir = (bone.tail_local - bone.head_local).normalized()
    want = (arm.matrix_world.to_3x3().inverted() @ V(direction_world)).normalized()
    q_arm = rest_dir.rotation_difference(want)
    Bm = bone.matrix_local.to_3x3()
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = (Bm.inverted() @ q_arm.to_matrix() @ Bm).to_quaternion()
    bpy.context.view_layer.update()


def aim_shoulder(arm):
    s = V((SHOULDER_U[0], SHOULDER_U[2], SHOULDER_U[1]))
    aim_forearm(arm, 1, s - arm.matrix_world.translation)


def reset_forearm(arm, side):
    pb = arm.pose.bones["forearm" + ("_R" if side > 0 else "_L")]
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = (1, 0, 0, 0)


def render_all(hands, B, G, o, tools):
    s = 24 if o.get("fast") else 48
    for side, (mesh, arm) in hands.items():
        apply_materials([mesh])
    # per-hand sheets: open + relaxed + magnet grip, 3 views
    for side, (mesh, arm) in hands.items():
        label = "Right" if side > 0 else "Left"
        show_only([mesh])
        rows = []
        for pose in ("Open", "Relaxed", "MagnetGrip"):
            set_pose(arm, pose, side, B)
            pts = posed_points(mesh, -0.09)
            vs = ((240 if side > 0 else 120, 20), (70 if side > 0 else 290, 28), (160 if side > 0 else 200, -25))
            rows.append(orbit_frames(pts, vs, (640, 520), s))
        save_sheet(rows, os.path.join(RENDERS, "Gear_Hand%s.jpg" % label))
    if 1 not in hands:
        return
    mesh, arm = hands[1]
    rows = []
    show_only([mesh])
    for pose in POSE_ORDER:
        set_pose(arm, pose, 1, B)
        pts = posed_points(mesh, -0.06)
        rows.append(orbit_frames(pts, ((250, 15), (75, 25), (180, 65)), (480, 400), max(16, s // 2)))
    save_sheet(rows, os.path.join(RENDERS, "Gear_Hand_Poses.jpg"))
    # grip test: 3 orbit views + the game's first-person camera
    rows = []
    for kind, pose in (("magnet", "MagnetGrip"), ("cutter", "CutterGrip")):
        tool = tools[kind]
        tool.matrix_world = Matrix.Identity(4)
        arm.matrix_world = Matrix(hand_in_tool().tolist())
        set_pose(arm, pose, 1, B)
        aim_forearm(arm, 1, (0.30, -1.0, -0.42))
        apply_materials([tool])
        show_only([mesh, tool])
        bpy.context.view_layer.update()
        pts = posed_points(mesh, -0.05)
        tv = np.array([tool.matrix_world @ v.co for v in tool.data.vertices])
        pts = np.vstack([pts, tv[np.linalg.norm(tv, axis=1) < 0.11]])
        frames = orbit_frames(pts, ((300, 12), (60, 12), (130, -30)), (600, 500), s, pad=1.02)
        place_tool_fp(tool, arm)
        aim_forearm(arm, 1, tool.matrix_world.to_3x3() @ V((0.30, -1.0, -0.42)))
        frames.append(render_fp([mesh, tool], (888, 500), 64)[:, :, :])
        rows.append(frames)
        tool.matrix_world = Matrix.Identity(4)
        arm.matrix_world = Matrix.Identity(4)
        reset_forearm(arm, 1)
    save_sheet(rows, os.path.join(RENDERS, "Gear_Hand_GripTest.jpg"))
    render_fp_sheet(mesh, arm, B, tools)


def render_fp_sheet(mesh, arm, B, tools, path=None):
    path = path or os.path.join(RENDERS, "Gear_Hand_FirstPerson.jpg")
    # first person: (a) relaxed idle low right, (b) reach towards an object ahead, (c) magnet grip
    panels = []
    show_only([mesh])
    set_pose(arm, "Relaxed", 1, B)
    place_hand_fp(arm, 1, FP_IDLE)
    aim_shoulder(arm)
    panels.append(render_fp([mesh], (960, 540), 64))
    reset_forearm(arm, 1)
    target = geo.box((0.16, 0.10, 0.12), (0.02, 0.95, -0.02), (18, 25, 8), "paint_white", bevel=0.01, seg=2, name="target")
    from rendering import preview
    preview._apply_preview_materials([target], TEX)
    set_pose(arm, "Reach", 1, B)
    place_hand_fp(arm, 1, FP_REACH)
    aim_shoulder(arm)
    panels.append(render_fp([mesh, target], (960, 540), 64))
    reset_forearm(arm, 1)
    geo.delete(target)
    tool = tools["magnet"]
    apply_materials([tool])
    set_pose(arm, "MagnetGrip", 1, B)
    place_tool_fp(tool, arm)
    aim_forearm(arm, 1, tool.matrix_world.to_3x3() @ V((0.30, -1.0, -0.42)))
    panels.append(render_fp([mesh, tool], (960, 540), 64))
    reset_forearm(arm, 1)
    tool.matrix_world = Matrix.Identity(4)
    arm.matrix_world = Matrix.Identity(4)
    from rendering import preview
    preview._save_jpeg(np.concatenate(list(reversed(panels)), axis=0), path)
    log("render ->", path)


# =====================================================================================
# Texture bake (unique UV0): Cycles passes high -> low, numpy painting
# =====================================================================================

def _srgb(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)], np.float32)


PAL = dict(
    fabric=_srgb("#E4E1D8"), fabric_shade=_srgb("#CFCBC0"), thread_light=_srgb("#B9B5AA"), thread_dark=_srgb("#7B7E86"),
    rubber=_srgb("#2C2E34"), rubber_worn=_srgb("#4A4C52"), plate=_srgb("#DEDEDA"), guard=_srgb("#3A3D44"),
    webbing=_srgb("#2B2D32"), orange=_srgb("#E2732B"), sleeve=_srgb("#DC6A27"), alu=_srgb("#B7BBC1"),
    charcoal=_srgb("#33363C"), seal=_srgb("#1C1D21"), cyan=_srgb("#38DDEB"), screen=_srgb("#0B2730"),
    grime=_srgb("#6F6A60"), patch=_srgb("#E9E6DF"),
)


def _bake_material(lo_box):
    """One material for the high-res bake source: every data pass is an emission socket."""
    mat = bpy.data.materials.new("HB_hands")
    try:
        mat.use_nodes = True
    except Exception:
        pass
    nt = mat.node_tree
    nt.nodes.clear()
    N, L = nt.nodes, nt.links
    out = N.new("ShaderNodeOutputMaterial")
    emit = N.new("ShaderNodeEmission")
    bsdf = N.new("ShaderNodeBsdfPrincipled")
    tc = N.new("ShaderNodeTexCoord")
    geom = N.new("ShaderNodeNewGeometry")
    lo, size = lo_box
    S = {}
    pos = N.new("ShaderNodeVectorMath")
    pos.operation = "MULTIPLY_ADD"
    pos.inputs[1].default_value = tuple(1.0 / s for s in size)
    pos.inputs[2].default_value = tuple(-l / s for l, s in zip(lo, size))
    L.new(tc.outputs["Object"], pos.inputs[0])
    S["pos"] = pos.outputs["Vector"]
    nrm = N.new("ShaderNodeVectorMath")
    nrm.operation = "MULTIPLY_ADD"
    nrm.inputs[1].default_value = (0.5, 0.5, 0.5)
    nrm.inputs[2].default_value = (0.5, 0.5, 0.5)
    L.new(tc.outputs["Normal"], nrm.inputs[0])
    S["nrm"] = nrm.outputs["Vector"]
    at = N.new("ShaderNodeAttribute")
    at.attribute_name = "hb_mat"
    div = N.new("ShaderNodeMath")
    div.operation = "DIVIDE"
    div.inputs[1].default_value = 255.0
    L.new(at.outputs["Fac"], div.inputs[0])
    S["mat"] = div.outputs["Value"]

    def ao(dist):
        a = N.new("ShaderNodeAmbientOcclusion")
        a.only_local = True
        a.samples = 16
        a.inputs["Distance"].default_value = dist
        return a.outputs["AO"]
    bev = N.new("ShaderNodeBevel")
    bev.samples = 8
    bev.inputs["Radius"].default_value = 0.0012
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
    boost.inputs[1].default_value = 6.0
    L.new(inv.outputs["Value"], boost.inputs[0])
    comb = N.new("ShaderNodeCombineColor")
    L.new(ao(0.022), comb.inputs[0])
    L.new(ao(0.0045), comb.inputs[1])
    L.new(boost.outputs["Value"], comb.inputs[2])
    S["masks"] = comb.outputs["Color"]
    one = N.new("ShaderNodeRGB")
    one.outputs[0].default_value = (1, 1, 1, 1)
    S["one"] = one.outputs[0]

    def wire(name):
        for l in list(out.inputs["Surface"].links):
            L.remove(l)
        for l in list(emit.inputs["Color"].links):
            L.remove(l)
        if name == "normal":
            L.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        else:
            L.new(S[name], emit.inputs["Color"])
            L.new(emit.outputs["Emission"], out.inputs["Surface"])
    return mat, wire


def _bake_pass(lo, hi, wire, name, size, samples, margin, to_lo=True):
    from textures import hero_bake as hb
    img = hb._new_image("HB_%s" % name, size)
    tgt_mat = lo.data.materials[0]
    tnode = tgt_mat.node_tree.nodes["target"]
    tnode.image = img
    tgt_mat.node_tree.nodes.active = tnode
    wire(name)
    sc = bpy.context.scene
    sc.cycles.samples = samples
    sc.render.bake.margin = margin
    sc.render.bake.margin_type = "EXTEND"
    sc.render.bake.use_selected_to_active = True
    sc.render.bake.cage_extrusion = 0.0035
    sc.render.bake.max_ray_distance = 0.009
    for ob in sc.objects:
        ob.select_set(False)
    hi.select_set(True)
    lo.select_set(True)
    bpy.context.view_layer.objects.active = lo
    if name == "normal":
        bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT", normal_r="POS_X", normal_g="POS_Y",
                            normal_b="POS_Z", use_clear=True, target="IMAGE_TEXTURES")
    else:
        bpy.ops.object.bake(type="EMIT", use_clear=True, target="IMAGE_TEXTURES")
    px = hb._pixels(img)
    bpy.data.images.remove(img)
    return px


def _vnoise(P, freq, seed=0):
    return hash3(P * freq, seed)


def _fbm(P, freq, octaves=3, seed=0):
    s, a, tot = 0.0, 1.0, 0.0
    for k in range(octaves):
        s = s + a * _vnoise(P, freq * (2.0 ** k), seed + k)
        tot += a
        a *= 0.5
    return s / tot


def _weave(P, N, lam, ripstop=None):
    """Triplanar plain weave height (0..1) with an optional ripstop grid (period in metres)."""
    w = np.abs(N) ** 6
    w /= np.maximum(w.sum(1, keepdims=True), 1e-6)
    h = np.zeros(len(P))
    for ax, (i, j) in enumerate(((1, 2), (0, 2), (0, 1))):
        ta = P[:, i] / lam
        tb = P[:, j] / lam
        fa, fb = ta - np.floor(ta), tb - np.floor(tb)
        over = (np.floor(ta) + np.floor(tb)) % 2
        ha = np.sin(np.pi * fb) ** 0.7 * (0.72 + 0.28 * np.cos(TAU * ta + np.pi * over))
        hb_ = np.sin(np.pi * fa) ** 0.7 * (0.72 + 0.28 * np.cos(TAU * tb + np.pi * (1 - over)))
        hh = 0.5 * (ha + hb_)
        if ripstop:
            ga = np.abs(P[:, i] / ripstop - np.round(P[:, i] / ripstop)) * ripstop
            gb = np.abs(P[:, j] / ripstop - np.round(P[:, j] / ripstop)) * ripstop
            hh = hh + 0.9 * (np.exp(-(ga / 0.00022) ** 2) + np.exp(-(gb / 0.00022) ** 2))
        h += w[:, ax] * hh
    return h


def _dots(P, N, lam):
    w = np.abs(N) ** 6
    w /= np.maximum(w.sum(1, keepdims=True), 1e-6)
    h = np.zeros(len(P))
    for ax, (i, j) in enumerate(((1, 2), (0, 2), (0, 1))):
        a = P[:, i] / lam
        b = P[:, j] / lam + 0.5 * (np.floor(a) % 2)
        d = np.hypot(a - np.floor(a) - 0.5, b - np.floor(b) - 0.5)
        h += w[:, ax] * smoothstep(0.34, 0.24, d)
    return h


def _seam_samples(mesh, step=0.0003):
    """Glove pattern seams (marked UV seams on glove faces) resampled with arc length."""
    me = mesh.data
    mats = np.empty(len(me.polygons), np.int32)
    me.attributes["sc_mat"].data.foreach_get("value", mats)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    fw = lib.INDEX["fabric_white"]
    edges = [e for e in bm.edges if e.seam and len(e.link_faces) == 2 and all(mats[f.index] == fw for f in e.link_faces)]
    adj = {}
    for e in edges:
        for v in e.verts:
            adj.setdefault(v.index, []).append(e)
    used = set()
    pts, arcs = [], []
    co = {v.index: np.array(v.co) for v in bm.verts}
    for e0 in edges:
        if e0.index in used:
            continue
        # walk to one end of the chain
        chain = [e0]
        used.add(e0.index)
        for direction in (0, 1):
            v = e0.verts[direction].index
            prev = e0
            while True:
                nxt = [e for e in adj.get(v, []) if e.index not in used and e is not prev]
                if len(adj.get(v, [])) != 2 or not nxt:
                    break
                e = nxt[0]
                used.add(e.index)
                if direction == 0:
                    chain.insert(0, e)
                else:
                    chain.append(e)
                v = e.other_vert(bm.verts[v]).index if hasattr(e, "other_vert") else [w.index for w in e.verts if w.index != v][0]
                prev = e
        # order vertices along the chain
        order = []
        for k, e in enumerate(chain):
            a, b = e.verts[0].index, e.verts[1].index
            if k == 0 and len(chain) > 1:
                n1 = chain[1]
                if a in (n1.verts[0].index, n1.verts[1].index):
                    a, b = b, a
            elif order:
                if a != order[-1]:
                    a, b = b, a
            if not order:
                order.append(a)
            order.append(b)
        # smooth the chain (it follows decimated triangle edges): Laplacian on interior points
        cp = np.array([co[v] for v in order])
        closed = len(order) > 3 and order[0] == order[-1]
        for it in range(24):
            q = cp.copy()
            q[1:-1] = 0.5 * cp[1:-1] + 0.25 * (cp[:-2] + cp[2:])
            if closed:
                q[0] = q[-1] = 0.5 * cp[0] + 0.25 * (cp[1] + cp[-2])
            cp = q
        s = 0.0
        for k in range(len(order) - 1):
            pa, pb = cp[k], cp[k + 1]
            L = float(np.linalg.norm(pb - pa))
            n = max(1, int(L / step))
            for t in np.arange(n) / n:
                pts.append(pa + (pb - pa) * t)
                arcs.append(s + L * t)
            s += L
    bm.free()
    return np.array(pts), np.array(arcs)


def _uv_border_dist(cov, maxd=12):
    """Distance in texels from each covered texel to the nearest uncovered texel (capped)."""
    d = np.full(cov.shape, maxd, np.float32)
    cur = cov.copy()
    for k in range(maxd):
        er = cur.copy()
        er[1:, :] &= cur[:-1, :]
        er[:-1, :] &= cur[1:, :]
        er[:, 1:] &= cur[:, :-1]
        er[:, :-1] &= cur[:, 1:]
        d[cur & ~er] = k
        cur = er
    d[~cov] = 0
    return d


def display_ui(P):
    """Wrist display content (emission) from positions on the screen face."""
    ph = math.radians(DISPLAY_PHI)
    radial = np.array([math.cos(ph), 0, math.sin(ph)])
    tang = np.array([-math.sin(ph), 0, math.cos(ph)])
    c = np.array(_radial(DISPLAY_PHI, 0.0542, -0.0528))
    u = (P - c) @ tang / 0.0118     # -1..1 across
    v = (P[:, 1] - c[1]) / 0.0086    # -1..1 along the arm (+ = towards the hand)
    img = np.zeros((len(P), 3))
    cy = PAL["cyan"]
    on = np.zeros(len(P))
    on += 0.55 * (np.abs(np.maximum(np.abs(u), np.abs(v)) - 0.93) < 0.025)           # frame
    r = np.hypot(u + 0.48, v * 0.72)
    ang = np.arctan2(v * 0.72, u + 0.48)
    on += 1.0 * ((np.abs(r - 0.34) < 0.05) & (ang > -2.4) & (ang < 1.4))                # gauge arc
    on += 0.35 * (np.abs(r - 0.34) < 0.05)
    on += 0.9 * ((np.abs(u + 0.48) < 0.12) & (np.abs(v) < 0.10))                      # gauge value
    for k in range(5):                                                                  # bar graph
        x0 = 0.10 + k * 0.15
        hgt = (0.25, 0.55, 0.4, 0.75, 0.6)[k]
        on += 0.8 * ((u > x0) & (u < x0 + 0.09) & (v > -0.7) & (v < -0.7 + hgt * 1.2))
    for k in range(3):                                                                  # text lines
        on += 0.5 * ((u > 0.10) & (u < 0.80 - 0.18 * k) & (np.abs(v - (0.62 - 0.12 * k)) < 0.03))
    on = np.clip(on, 0, 1)
    img = PAL["screen"][None, :] * (1 - on[:, None]) + cy[None, :] * on[:, None]
    return img, on


def bake_textures(mesh, hi, G, o):
    from textures import hero_bake as hb
    from textures.pngio import write_png
    t0 = time.time()
    size = o["tex"]
    sc = bpy.context.scene
    device = hb._gpu(sc)
    sc.cycles.use_denoising = False
    # data attribute for the material pass
    for ob in (hi,):
        me = ob.data
        mats = np.empty(len(me.polygons), np.int32)
        me.attributes["sc_mat"].data.foreach_get("value", mats)
        a = me.attributes.get("hb_mat") or me.attributes.new("hb_mat", "FLOAT", "FACE")
        a.data.foreach_set("value", mats.astype(np.float32))
    co = np.empty(len(hi.data.vertices) * 3)
    hi.data.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    lo_b = co.min(0) - 0.01
    size_b = co.max(0) + 0.01 - lo_b
    mat, wire = _bake_material((lo_b, size_b))
    hi.data.materials.clear()
    hi.data.materials.append(mat)
    tm = bpy.data.materials.new("HB_target")
    try:
        tm.use_nodes = True
    except Exception:
        pass
    tn = tm.node_tree.nodes.new("ShaderNodeTexImage")
    tn.name = "target"
    saved = list(mesh.data.materials)
    mesh.data.materials.clear()
    mesh.data.materials.append(tm)
    hi.data.shade_smooth()
    m8 = 8
    normal = _bake_pass(mesh, hi, wire, "normal", size, 4, m8)[..., :3]
    pos = _bake_pass(mesh, hi, wire, "pos", size, 1, m8)[..., :3]
    nrm = _bake_pass(mesh, hi, wire, "nrm", size, 1, m8)[..., :3]
    matp = _bake_pass(mesh, hi, wire, "mat", size, 1, m8)[..., 0]
    cov0 = _bake_pass(mesh, hi, wire, "one", size, 1, 0)[..., 0] > 0.5
    covx = _bake_pass(mesh, hi, wire, "one", size, 1, m8)[..., 0] > 0.5
    msz = min(size, 2048)
    masks = _bake_pass(mesh, hi, wire, "masks", msz, 48, m8)[..., :3]
    masks = hb._resize(hb._blur(masks, 0.7), size)
    t_bake = time.time() - t0
    mesh.data.materials.clear()
    for m in saved:
        mesh.data.materials.append(m)
    log("bake passes %.0fs (%s)" % (t_bake, device))

    # -------------------------------------------------- per texel data
    H, Wd = pos.shape[:2]
    idx = np.nonzero(covx.ravel())[0]
    P = (pos.reshape(-1, 3)[idx] * size_b + lo_b)
    Nn = nrm.reshape(-1, 3)[idx] * 2 - 1
    Nn /= np.maximum(np.linalg.norm(Nn, axis=1, keepdims=True), 1e-6)
    mid = np.rint(matp.ravel()[idx] * 255).astype(int)
    ao_l = masks.reshape(-1, 3)[idx, 0]
    ao_s = masks.reshape(-1, 3)[idx, 1]
    curv = np.clip(masks.reshape(-1, 3)[idx, 2], 0, 1)
    n = len(idx)
    col = np.zeros((n, 3), np.float32)
    metal = np.zeros(n, np.float32)
    smooth = np.zeros(n, np.float32)
    hgt = np.zeros(n, np.float32)
    emis = np.zeros((n, 3), np.float32)
    K = lib.INDEX
    is_ = lambda k: mid == K[k]   # noqa: E731
    nz = _fbm(P, 180.0, 3, 1)       # broad (~5 mm) breakup
    fine = _fbm(P, 1400.0, 2, 2)    # fine grain

    # -------------------------------------------------- glove body
    gl = np.nonzero(is_("fabric_white"))[0]
    if len(gl):
        Pg, Ng = P[gl], Nn[gl]
        R = {}
        for a in range(0, len(gl), 300000):
            r = G.regions(Pg[a:a + 300000], 0.45)
            for k, v in r.items():
                R.setdefault(k, []).append(v)
        R = {k: np.concatenate(v) for k, v in R.items()}
        rub = np.clip(R["finger_pad"] + R["tip"] + R["palm_pad"] + R["palm_distal"] + R["thenar_pad"], 0, 1)
        plate = np.clip(R["finger_plate"] + R["back_plate"], 0, 1) * (1 - rub)
        guard = R["knuckle_guard"] * (1 - rub)
        strap = R["strap"] * (1 - rub - plate - guard).clip(0, 1)
        fab = np.clip(1 - rub - plate - guard - strap, 0, 1)
        weave = _weave(Pg, Ng, 0.00105, 0.0052)
        grain = _fbm(Pg, 3200.0, 2, 5)
        dots = _dots(Pg, Ng, 0.0024)
        grip_area = np.clip(R["palm_pad"] + R["palm_distal"] + R["thenar_pad"] + R["finger_pad"], 0, 1)
        c = (PAL["fabric"][None] * (0.97 + 0.06 * nz[gl, None]) * fab[:, None]
             + PAL["rubber"][None] * (0.92 + 0.16 * nz[gl, None]) * rub[:, None]
             + PAL["plate"][None] * plate[:, None]
             + PAL["guard"][None] * guard[:, None] * (1 - 0.35 * R["guard_groove"][:, None])
             + PAL["webbing"][None] * strap[:, None])
        # orange centre stripe on the wrist strap, orange pull tab + cyan LED on the back plate
        y, z, x = Pg[:, 1], Pg[:, 2], Pg[:, 0]
        stripe = band(y, -0.0098, -0.0080, 0.0002) * strap
        c = c * (1 - stripe[:, None]) + PAL["orange"][None] * stripe[:, None]
        tab = smoothstep(0.0002, -0.0002, rrect2(z + 0.0135, y - 0.0330, 0.0060, 0.0020, 0.0008)) * R["back_plate"]
        c = c * (1 - tab[:, None]) + PAL["orange"][None] * tab[:, None]
        led = smoothstep(0.0002, -0.0002, rrect2(z - 0.0145, y - 0.0330, 0.0050, 0.0011, 0.0010)) * R["back_plate"]
        c = c * (1 - led[:, None]) + PAL["cyan"][None] * led[:, None]
        em_g = PAL["cyan"][None] * led[:, None]
        sm = 0.20 * fab + 0.34 * rub + 0.52 * plate + 0.40 * guard + 0.22 * strap
        h = (0.00007 * weave * fab + 0.00003 * grain * (rub + guard) + 0.00022 * dots * grip_area * (1 - R["tip"])
             + 0.00004 * grain * plate)
        # webbing ribs across the strap
        h += 0.00009 * strap * (0.5 + 0.5 * np.cos(TAU * y / 0.0011))
        # stitched outline of the padded back plate
        dpl = rrect2(z + 0.001, y - 0.049, 0.0325, 0.0245, 0.012)
        st_line = np.exp(-((dpl + 0.0021) / 0.00028) ** 2) * (x > 0.0)
        dash = (((y + z) / 0.0026) % 1.0) < 0.6
        h += 0.00016 * st_line * dash
        c = c * (1 - (0.6 * st_line * dash)[:, None]) + PAL["thread_light"][None] * (0.6 * st_line * dash)[:, None]
        # grime: palm side and fingertips (contact areas), cavities
        palm_side = smoothstep(-0.004, -0.016, x)
        tipz = R["tip"]
        grime = np.clip((0.55 * palm_side + 0.6 * tipz) * smoothstep(0.35, 0.75, nz[gl]) + 0.5 * smoothstep(0.85, 0.55, ao_s[gl]), 0, 1)
        g_amt = (0.22 * fab + 0.25 * rub + 0.12 * plate)[:, None] * grime[:, None]
        c = c * (1 - g_amt) + PAL["grime"][None] * g_amt * (c.mean(1, keepdims=True) * 1.2 + 0.1)
        sm -= 0.08 * grime
        # scuffed rubber on the very fingertips / pad centres
        scuff = rub * smoothstep(0.5, 0.85, fine[gl]) * (0.35 + 0.65 * tipz)
        c = c * (1 - 0.35 * scuff[:, None]) + PAL["rubber_worn"][None] * 0.35 * scuff[:, None]
        # plate edges: slightly worn
        c = c * (1 - (0.06 * curv[gl] * plate)[:, None])
        col[gl], smooth[gl], hgt[gl], emis[gl] = c, sm, h, em_g
        # pattern seams with double stitching
        seam_p, seam_s = _seam_samples(mesh)
        if len(seam_p):
            from mathutils.kdtree import KDTree
            kd = KDTree(len(seam_p))
            for i, p in enumerate(seam_p):
                kd.insert(V(p.tolist()), i)
            kd.balance()
            bd = _uv_border_dist(cov0).ravel()[idx[gl]]
            cand = np.nonzero(bd <= 11)[0]
            dist = np.full(len(gl), 1.0)
            arc = np.zeros(len(gl))
            for i in cand:
                q, j, d = kd.find(V(Pg[i].tolist()))
                dist[i] = d
                arc[i] = seam_s[j]
            groove = np.exp(-(dist / 0.00045) ** 2)
            stitch = np.exp(-((dist - 0.0016) / 0.00030) ** 2) * ((arc / 0.0027) % 1.0 < 0.62)
            hgt[gl] += -0.00030 * groove + 0.00018 * stitch
            dark = rub > 0.5
            tcol = np.where(dark[:, None], PAL["thread_dark"][None], PAL["thread_light"][None])
            col[gl] = col[gl] * (1 - (0.75 * stitch)[:, None]) + tcol * (0.75 * stitch)[:, None]
            col[gl] *= (1 - 0.18 * groove)[:, None]
            log("seams: %d samples, %d texels near seams" % (len(seam_p), len(cand)))

    # -------------------------------------------------- sleeve (orange suit fabric) + strap
    sl = np.nonzero(is_("fabric_orange"))[0]
    if len(sl):
        Ps, Ns = P[sl], Nn[sl]
        phi = np.arctan2(Ps[:, 2], Ps[:, 0])
        y = Ps[:, 1]
        r = sleeve_radius(-0.15, phi, False)
        c = PAL["sleeve"][None] * (0.94 + 0.10 * nz[sl, None])
        h = 0.00006 * _weave(Ps, Ns, 0.0009, 0.0060)
        sm = np.full(len(sl), 0.24)
        # seam along the underside + stitched hem at the cuff
        dseam = np.abs(np.angle(np.exp(1j * (phi - math.radians(SLEEVE_SEAM_PHI))))) * 0.055
        for dd, wseam in ((dseam, 1.0), (np.abs(y + 0.0835), 0.8)):
            g = np.exp(-(dd / 0.0006) ** 2)
            st = np.exp(-((dd - 0.0022) / 0.0003) ** 2) * (((y + phi * 0.055) / 0.003) % 1.0 < 0.6)
            h += wseam * (-0.0003 * g + 0.0002 * st)
            c = c * (1 - (0.2 * g)[:, None])
            c = c * (1 - (0.5 * st)[:, None]) + _srgb("#F2B184")[None] * (0.5 * st)[:, None]
        # patch: off-white with charcoal border, stitched edge and an original orbit emblem
        arc = (phi - math.radians(PATCH["phi"])) * 0.058
        pd = rrect2(arc, y - PATCH["y"], PATCH["half_arc"], PATCH["half_y"], 0.004)
        inside = smoothstep(0.0003, -0.0003, pd)
        border = inside * smoothstep(-0.0032, -0.0026, pd)
        u, v = arc, y - PATCH["y"]
        ring = np.abs(np.hypot(u, v) - 0.0105) < 0.0012
        orbit = np.abs(np.hypot(u / 1.0, (v - 0.35 * u) / 0.42) - 0.0165) < 0.0009
        dot = np.hypot(u - 0.0125, v - 0.0072) < 0.0022
        emb = (ring | orbit | dot).astype(float) * inside * (1 - border)
        pc = PAL["patch"][None] * (1 - border[:, None]) + PAL["charcoal"][None] * border[:, None]
        pc = pc * (1 - emb[:, None]) + PAL["orange"][None] * emb[:, None]
        c = c * (1 - inside[:, None]) + pc * inside[:, None]
        pst = np.exp(-((pd + 0.0014) / 0.0003) ** 2) * (((u + v) / 0.0026) % 1.0 < 0.6)
        c = c * (1 - (0.7 * pst)[:, None]) + PAL["thread_light"][None] * (0.7 * pst)[:, None]
        h += 0.00015 * pst + 0.00004 * emb
        sm = sm * (1 - inside) + 0.3 * inside
        grime = smoothstep(0.55, 0.85, nz[sl]) * 0.15 + 0.25 * smoothstep(0.85, 0.5, ao_s[sl])
        c *= (1 - grime[:, None] * 0.35)
        col[sl], smooth[sl], hgt[sl] = c, sm, h
    stp = np.nonzero(is_("rubber"))[0]   # sleeve strap (webbing)
    if len(stp):
        Pst = P[stp]
        phi = np.arctan2(Pst[:, 2], Pst[:, 0])
        col[stp] = PAL["webbing"][None] * (0.93 + 0.1 * nz[stp, None])
        hgt[stp] = 0.0001 * (0.5 + 0.5 * np.cos(TAU * phi * 0.055 / 0.0012)) + 0.00003 * fine[stp]
        edge = np.minimum(np.abs(Pst[:, 1] + 0.1250), np.abs(Pst[:, 1] + 0.1410))
        sst = np.exp(-(edge / 0.0003) ** 2) * (((phi * 0.055) / 0.0025) % 1.0 < 0.6)
        col[stp] = col[stp] * (1 - (0.6 * sst)[:, None]) + PAL["thread_dark"][None] * (0.6 * sst)[:, None]
        smooth[stp] = 0.26

    # -------------------------------------------------- hard parts
    def hard(key, base, met, sm, wear_to=None, wear=0.0, chip_col=None):
        ii = np.nonzero(is_(key))[0]
        if not len(ii):
            return ii
        e = curv[ii] * 1.2 + (nz[ii] - 0.5) * 0.8 + (fine[ii] - 0.5) * 0.4
        chip = smoothstep(0.55, 0.62, e) * wear
        c = base[None] * (0.95 + 0.08 * nz[ii, None])
        cc = PAL["alu"] if chip_col is None else chip_col
        c = c * (1 - chip[:, None]) + cc[None] * (0.95 + 0.1 * fine[ii, None]) * chip[:, None]
        col[ii] = c
        metal[ii] = met * (1 - chip) + chip
        smooth[ii] = sm * (1 - chip) + 0.62 * chip
        hgt[ii] = 0.00002 * fine[ii]
        return ii
    ii = hard("steel", PAL["alu"], 1.0, 0.62)
    if len(ii):
        # machined: concentric turning marks, polished worn edges, darker grooves
        rr = np.hypot(P[ii, 0], P[ii, 2])
        hgt[ii] += 0.000012 * np.sin(TAU * P[ii, 1] / 0.00035) + 0.000006 * np.sin(TAU * rr / 0.0003)
        col[ii] *= (1 + 0.18 * curv[ii, None]) * (0.8 + 0.2 * ao_s[ii, None])
        smooth[ii] += 0.12 * curv[ii]
    hard("plastic_white", PAL["plate"], 0.0, 0.52, wear=0.9)
    ii = hard("paint_charcoal", PAL["charcoal"], 0.15, 0.45, wear=1.0)
    if len(ii):
        phi = np.arctan2(P[ii, 2], P[ii, 0])
        rr = np.hypot(P[ii, 0], P[ii, 2])
        collar = (P[ii, 1] < -0.0612) & (P[ii, 1] > -0.0728) & (rr > 0.0500)
        hgt[ii] += 0.00022 * collar * np.clip(np.cos(phi * 60.0) * 1.6, -1, 1)
    hard("paint_orange", PAL["orange"], 0.0, 0.46, wear=0.8)
    hard("rubber_seal", PAL["seal"], 0.0, 0.32)
    ii = np.nonzero(is_("emissive_cyan"))[0]
    col[ii], emis[ii], smooth[ii] = PAL["cyan"][None], PAL["cyan"][None] * 0.9, 0.8
    ii = np.nonzero(is_("screen_cyan"))[0]
    if len(ii):
        ui, on = display_ui(P[ii])
        col[ii] = ui
        emis[ii] = ui * (0.25 + 0.75 * on[:, None])
        smooth[ii] = 0.88

    # -------------------------------------------------- AO into albedo, maps
    occl = np.minimum(ao_l, 0.45 + 0.55 * ao_s)
    col *= (0.82 + 0.18 * occl)[:, None]
    smooth -= 0.08 * (1 - ao_s)

    def img3(vals, fill=0.0):
        a = np.full((H * Wd, vals.shape[1] if vals.ndim > 1 else 1), fill, np.float32)
        a[idx] = vals.reshape(len(idx), -1)
        return a.reshape(H, Wd, -1)
    base = img3(np.clip(col, 0, 1))
    hmap = img3(hgt)[..., 0]
    Pm = img3(P)
    # detail normal from the height map in UV space (metric slopes from the position map)
    du = np.zeros_like(hmap)
    dv = np.zeros_like(hmap)
    lu = np.linalg.norm(Pm[:, 1:] - Pm[:, :-1], axis=-1)
    lv = np.linalg.norm(Pm[:-1] - Pm[1:], axis=-1)
    ok_u = (lu > 1e-6) & (lu < 0.0012) & covx[:, 1:] & covx[:, :-1]
    ok_v = (lv > 1e-6) & (lv < 0.0012) & covx[:-1] & covx[1:]
    su = np.where(ok_u, (hmap[:, 1:] - hmap[:, :-1]) / np.maximum(lu, 1e-6), 0.0)
    sv = np.where(ok_v, (hmap[:-1] - hmap[1:]) / np.maximum(lv, 1e-6), 0.0)
    du[:, :-1] += 0.5 * su
    du[:, 1:] += 0.5 * su
    dv[1:] += 0.5 * sv
    dv[:-1] += 0.5 * sv
    nd = np.stack([-du, -dv, np.ones_like(du)], -1)
    nd /= np.linalg.norm(nd, axis=-1, keepdims=True)
    nb = normal * 2 - 1
    nb[~covx] = (0, 0, 1)
    nn = np.stack([nb[..., 0] + nd[..., 0], nb[..., 1] + nd[..., 1], nb[..., 2] * nd[..., 2]], -1)
    nn /= np.maximum(np.linalg.norm(nn, axis=-1, keepdims=True), 1e-6)
    nmap = np.clip(nn * 0.5 + 0.5, 0, 1)
    msa = np.zeros((H, Wd, 4), np.float32)
    msa[..., 0] = img3(np.clip(metal, 0, 1))[..., 0]
    msa[..., 3] = img3(np.clip(smooth, 0.02, 1), 0.3)[..., 0]
    occ = img3(np.clip(0.2 + 0.8 * occl, 0, 1), 1.0)[..., 0]
    em = img3(np.clip(emis, 0, 1))
    # dilate colour data into the empty space (mip bleeding)
    os.makedirs(HERO_DIR, exist_ok=True)
    files = {}
    for suffix, data in (("BaseColor", base), ("Normal", nmap), ("MetallicSmoothness", msa),
                         ("Occlusion", np.repeat(occ[..., None], 3, -1)), ("Emission", em)):
        pth = "%s_%s.png" % (TEX_PREFIX, suffix)
        write_png(pth, data, level=6)
        files[suffix] = pth
    log("textures written (%dpx) in %.0fs total" % (size, time.time() - t0))
    return {"tex_files": ", ".join(os.path.basename(f) for f in files.values()), "bake_seconds": round(time.time() - t0)}


# =====================================================================================
# Clay preview (shape iteration)
# =====================================================================================

def clay_render(objs, path, views, res=(700, 560), samples=32, center=None, radius=None):
    from rendering import preview
    preview.setup_render(res, samples)
    mat = bpy.data.materials.new("Clay")
    mat.use_nodes = True
    b = mat.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.62, 0.6, 0.57, 1)
    b.inputs["Roughness"].default_value = 0.55
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(mat)
    for o in list(bpy.context.scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    c = V(center or (0, 0.08, 0.01))
    r = radius or 0.13
    preview._lights(c, r)
    cd = bpy.data.cameras.new("C")
    cd.lens = 60
    cam = geo.link(bpy.data.objects.new("C", cd))
    bpy.context.scene.camera = cam
    frames = []
    for az, el in views:
        a, e = math.radians(az), math.radians(el)
        dvec = V((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
        cam.location = c + dvec * r * 3.2
        cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
        frames.append(render_still(res))
    preview._save_jpeg(np.concatenate(frames, axis=1), path)
    log("clay ->", path)


def render_still(res):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = res
    tmp = os.path.join(bpy.app.tempdir or os.environ.get("TEMP", "."), "sc_hand_still.png")
    sc.render.filepath = tmp
    sc.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(tmp)
    w, hgt = im.size
    px = np.empty(w * hgt * 4, np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    os.remove(tmp)
    return px.reshape(hgt, w, 4)


# =====================================================================================
# Main
# =====================================================================================

def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    o = {"render": "--no-render" not in argv, "bake": "--no-bake" not in argv, "only": None, "clay": None,
         "tex": 2048}
    if "--only" in argv:
        o["only"] = argv[argv.index("--only") + 1].upper()
    if "--clay" in argv:
        o["clay"] = argv[argv.index("--clay") + 1]
    if "--tex-size" in argv:
        o["tex"] = int(argv[argv.index("--tex-size") + 1])
    if "--uvdump" in argv:
        o["uvdump"] = argv[argv.index("--uvdump") + 1]
    o["fast"] = "--fast" in argv
    return o


def uv_layout_png(ob, path, size=1024):
    """Debug: UV wireframe coloured by material id."""
    me = ob.data
    img = np.zeros((size, size, 3), np.float32)
    uvs = np.empty(len(me.loops) * 2, np.float32)
    me.uv_layers.active.data.foreach_get("uv", uvs)
    uvs = uvs.reshape(-1, 2)
    mats = np.empty(len(me.polygons), np.int32)
    me.attributes["sc_mat"].data.foreach_get("value", mats)
    rng = np.random.default_rng(1)
    col = rng.uniform(0.3, 1, (256, 3))
    for p in me.polygons:
        ls = list(p.loop_indices)
        c = col[mats[p.index] % 256]
        for a, b in zip(ls, ls[1:] + ls[:1]):
            for t in np.linspace(0, 1, 6):
                q = uvs[a] * (1 - t) + uvs[b] * t
                x, y = int(q[0] * (size - 1)), int((1 - q[1]) * (size - 1))
                if 0 <= x < size and 0 <= y < size:
                    img[y, x] = c
    out = np.ones((size, size, 4), np.float32)
    out[..., :3] = img[::-1]
    from rendering import preview
    preview._save_jpeg(out, path)
    log("uv layout ->", path)


def rig_dump(B):
    """Prints the rig in Unity hand-root space (x, y, z) = Blender (x, z, y), right hand; for HANDS.md / EvaHandRig.cs."""
    def u3(v):
        return "(%.4f, %.4f, %.4f)" % (v[0], v[2], v[1])
    for bn in BONES:
        b = B[bn]
        line = "RIG %-10s head=%s tail=%s" % (bn + "_R", u3(b["head"]), u3(b["tail"]))
        if "u" in b:
            # Blender +theta about u  ==  Unity AngleAxis(+theta, -(M u)), M = (x,y,z)->(x,z,y)
            line += " unity_flex_axis=%s" % u3(-b["u"])
            if bn == "thumb_01":
                line += " unity_twist_axis=%s" % u3(-b["d"])
        log(line)


def main():
    o = parse_args()
    geo.reset_scene()
    B = skeleton()
    G = Glove(B)
    if o["clay"]:
        ob = glove_hi(G, 0.0006)
        os.makedirs(o["clay"], exist_ok=True)
        clay_render([ob], os.path.join(o["clay"], "clay_a.jpg"), ((270, 15), (90, 15), (180, 70)), center=(0, 0.075, 0.01), radius=0.12)
        clay_render([ob], os.path.join(o["clay"], "clay_b.jpg"), ((215, 30), (40, 35), (0, 5)), center=(0, 0.075, 0.01), radius=0.12)
        return
    rig_dump(B)
    mesh, hi, info = build_right(G, B, o)
    Wt = info.pop("Wt")
    if o.get("uvdump"):
        uv_layout_png(mesh, o["uvdump"])
    if o["bake"]:
        info.update(bake_textures(mesh, hi, G, o))
    geo.delete(hi)
    Vt = np.empty(len(mesh.data.vertices) * 3)
    mesh.data.vertices.foreach_get("co", Vt)
    Vt = Vt.reshape(-1, 3)
    tools = {k: build_tool(k) for k in ("magnet", "cutter")}
    solve_poses(B, Vt, Wt, tools)
    for line in pose_table_lines():
        log(line)
    ax, rows, tw, tax = csharp_tables(B)
    log("CS FlexAxisRight\n" + ax)
    log("CS Poses\n" + rows)
    log("CS ThumbTwist { %s }  ThumbTwistAxisRight %s" % (tw, tax))
    pu, eu = grip_unity()
    log("GRIP hand root in tool space (Unity): localPosition (%.4f, %.4f, %.4f) localEulerAngles (%.1f, 0, 0)" % (pu + (eu[0],)))
    report = []
    hands = {}
    for side in (1, -1):
        label = "Right" if side > 0 else "Left"
        if o["only"] and o["only"] != label[0]:
            continue
        m = mesh if side > 0 else mirror_mesh(mesh, "Gear_HandLeft_Mesh")
        arm = finish_hand(m, B, side, Wt)
        path = export_fbx(arm, m, os.path.join(OUT, "Gear_Hand%s.fbx" % label))
        hands[side] = (m, arm)
        report.append("%s: %s tris=%d verts=%d" % (label, os.path.relpath(path, ROOT), tri_count(m), len(m.data.vertices)))
    for k, v in info.items():
        report.append("%s = %s" % (k, v))
    for line in report:
        log(line)
    if o["render"]:
        render_all(hands, B, G, o, tools)
    verify_fbx(hands)


if __name__ == "__main__":
    main()
    sys.stdout.flush()
