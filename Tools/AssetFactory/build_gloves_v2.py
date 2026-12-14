"""
SPACE CLEANER - rigged first-person EVA gloves, "Gloves v2" (stylish industrial sci-fi work glove).
Standalone Blender script, deterministic, one command:

  blender -b --factory-startup --python Tools/AssetFactory/build_gloves_v2.py -- [options]

    --no-render        FBX (+ textures) only
    --no-bake          keep the existing Gear_Hand_* textures (geometry / rig iteration; UVs are deterministic)
    --renders a,b,...  only these render sheets (leftright, palms, back, fingers, cuff, computer, poses, fp)
    --fast             fewer render samples
    --tex-size N       bake size (default 2048)
    --clay DIR         shape iteration: clay renders of the high-res glove + plates into DIR, nothing written

Keeps the A12 rig contract of build_hands.py (same 17 bones, frames, names, paths, FBX settings, pose table);
the LEFT hand additionally carries a non-skinned locator bone `wrist_screen_L` (child of forearm_L) at the
centre of the wrist computer screen. See Tools/AssetFactory/HANDS.md, section "Gloves v2".

Build:
  * glove body = the build_hands SDF (same palm / finger volumes, cupped palm, smooth webs) with new region
    masks: graphite technical fabric everywhere, raised black rubber grip pads on the palm side, rubber
    fingertip caps, ribbed wrist elastic; joint creases / knuckle wrinkles / gauntlet folds as displacement.
  * armour = separate closed shells generated from the same field (offset shell of the glove surface
    intersected with a rounded region in phalanx coordinates): one rounded composite plate per phalanx
    (15), one padded bump per knuckle (4), the back-of-hand plate with a recessed light strip and a
    chevron logo plate near the wrist. Every shell is weighted rigidly to one bone.
  * cuff = lathed multilayer ring (dark seal, chunky white composite ring, steel rings, orange band,
    second white ring, suit seal); left: wrist computer (housing, bezel, flat screen quad, buttons);
    right: small status panel with a cyan LED strip. Sleeve: white-grey suit fabric with dark segment bands.
  * one UV set / one material slot: both cuff variants have their own islands in the shared atlas.
  * textures: Cycles bakes (exploded: plates and computer are moved away during the bake) + numpy painting.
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
from mathutils import Matrix, Vector  # noqa: E402

import build_hands as bh  # noqa: E402
from core import geo  # noqa: E402
from materials import library as lib  # noqa: E402

ROOT, OUT, RENDERS, TEX, HERO_DIR, TEX_PREFIX, SLOT = bh.ROOT, bh.OUT, bh.RENDERS, bh.TEX, bh.HERO_DIR, bh.TEX_PREFIX, bh.SLOT
V = Vector
TAU = 2.0 * math.pi
smoothstep, smin, smax, rrect2, band, _n = bh.smoothstep, bh.smin, bh.smax, bh.rrect2, bh.band, bh._n
BONES = bh.BONES
FINGER_NAMES = bh.FINGER_NAMES
K = lib.INDEX
BONE_IDX = {b: i for i, b in enumerate(BONES)}


def log(*a):
    print("GLOVES2", *a)
    sys.stdout.flush()


# =====================================================================================
# Glove body (fabric + rubber), right hand, Blender hand space (fingers +Y, thumb +Z, palm -X)
# =====================================================================================

class GloveV2(bh.Glove):

    def regions(self, P, sharp=1.0, fc=None, inset=0.0):
        """Region masks (0..1). inset (m) shrinks every pad (used for stitch lines inside the pad borders)."""
        if fc is None:
            fc = self.finger_coords(P)
        W, S, C, Lt, D = fc
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        e = 0.0007 * sharp
        ea = e * 40
        ci = inset / 0.010
        n = len(P)
        R = {}
        fpad = np.zeros(n)
        ftip = np.zeros(n)
        for fi in range(5):
            s, c = S[fi], C[fi]
            j = self.joint_s(fi)
            sP, sD, sT = j[1], j[2], j[3]
            if fi == 0:
                pad = band(s, sP + 0.004 + inset, sD - 0.0035 - inset, e) + band(s, sD + 0.0035 + inset, sT + 0.02, e)
                pad *= smoothstep(0.05 + ci - ea, 0.05 + ci + ea, c)
            else:
                pad = (band(s, 0.0125 + inset, sP - 0.0042 - inset, e) + band(s, sP + 0.0042 + inset, sD - 0.0038 - inset, e)
                       + band(s, sD + 0.0038 + inset, sT + 0.02, e))
                pad *= smoothstep(0.12 + ci - ea, 0.12 + ci + ea, c)
            # rubber cap: starts just past the distal plate on the back, further back on the pad side
            edge = sT + 0.0009 - 0.0062 * np.clip(c, 0, 1) + inset
            tip = smoothstep(edge - e, edge + e, s)
            fpad += W[fi] * pad.clip(0, 1)
            ftip += W[fi] * tip
        R["finger_pad"] = fpad * (1 - ftip)
        R["tip"] = ftip
        ext = np.zeros(n)
        for fi in range(5):
            root = 0.024 if fi == 0 else 0.0
            ext += W[fi] * smoothstep(root - 0.003, root + 0.004, S[fi])
        palm_area = 1.0 - ext
        palmside = smoothstep(-0.004 + e, -0.010 - e, x)
        main = rrect2(z + 0.008, y - 0.038, 0.035, 0.024, 0.012)
        main = smax(main, (z - y * 0.25) - 0.012, 0.004) + inset
        distal = rrect2(z + 0.003, y - 0.0845 + 0.10 * (z * z), 0.040, 0.0075, 0.006) + inset
        thenar_c = self.B["thumb_01"]["head"] + self.B["thumb_01"]["d"] * 0.018
        tq = (P - thenar_c) @ self.thumb_frame.T
        thenar = rrect2(tq[:, 0] + 0.002, tq[:, 1], 0.0115, 0.020, 0.009) + inset
        R["palm_pad"] = smoothstep(e, -e, main) * palmside * palm_area
        R["palm_distal"] = smoothstep(e, -e, distal) * palmside * palm_area
        R["thenar_pad"] = smoothstep(e, -e, thenar) * smoothstep(0.004, -0.004, tq[:, 2]) * W[0] * \
            smoothstep(0.034, 0.028, S[0]) * smoothstep(-ea - 0.2, ea - 0.2, C[0])
        R["strap"] = band(y, -0.0145 + inset, -0.0035 - inset, e) * smoothstep(0.02, 0.0, y)
        R["gauntlet"] = smoothstep(-0.002, -0.006, y)
        R["palm_area"] = palm_area
        R["ext"] = ext
        R["cpad"] = (W * C).sum(0)
        return R

    def sdf(self, P, detail=True):
        d = smin(self.palm(P), self.wrist(P), 0.020)
        for fi, df in enumerate(self.fingers(P)):
            d = smin(d, df, 0.012 if fi == 0 else 0.0062)
        if not detail:
            return d
        fc = self.finger_coords(P)
        W, S, C, Lt, D = fc
        R = self.regions(P, 1.6, fc)
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        h = (0.0011 * R["finger_pad"] + 0.0010 * R["tip"] + 0.0016 * R["palm_pad"] + 0.0014 * R["palm_distal"]
             + 0.0016 * R["thenar_pad"] + 0.0009 * R["strap"])
        crease = np.zeros(len(P))
        wrink = np.zeros(len(P))
        for fi in range(5):
            s, c, lt = S[fi], C[fi], Lt[fi]
            j = self.joint_s(fi)
            for k, sj in enumerate(j[1:3]):
                g = np.exp(-((s - sj) / 0.0019) ** 2)
                crease += W[fi] * g * smoothstep(0.2, 0.6, c)
                ph = (s - sj + 0.0010 * np.sin(5 * lt)) / 0.0045
                wv = np.cos(ph * TAU) * np.exp(-((s - sj) / 0.0032) ** 2)
                wrink += W[fi] * wv * smoothstep(-0.2, -0.6, c) * smoothstep(0.85, 0.45, np.abs(lt)) * (1.0 if k == 0 else 0.7)
            if fi > 0:
                crease += W[fi] * np.exp(-((s - 0.0085) / 0.0022) ** 2) * smoothstep(0.2, 0.6, c)
        wrink *= (1 - R["tip"])
        h -= 0.0007 * crease
        h += 0.00011 * wrink
        phi = np.arctan2(z, x)
        g = R["gauntlet"] * smoothstep(-0.050, -0.040, y)
        folds = 0.0
        for k, (yk, amp) in enumerate(((-0.0200, 1.0), (-0.0290, 0.9))):
            yy = yk + 0.0020 * np.sin(2 * phi + k * 1.7) + 0.0010 * np.sin(5 * phi + k)
            folds = folds + amp * np.exp(-((y - yy) / 0.0024) ** 2) * (0.75 + 0.25 * np.sin(3 * phi + 2 * k))
        h += 0.0009 * folds * g * (1 - R["strap"])
        return d - h


# =====================================================================================
# Armour shells (plates, knuckle bumps, back plate, logo), all rigid to one bone
# =====================================================================================

PLATE_O = 0.00030    # gap between fabric surface and the plate underside
PLATE_T = 0.00165    # finger plate thickness
PLATE_MATS = ("plastic_white", "insulation_white", "paint_white_worn")
BACK_STRIP = dict(zc=-0.0010, yc=0.0530, hz=0.0195, hy=0.0017, r=0.0012, depth=0.0009)
LOGO_OUT = [(-0.0085, 0.0095), (0.0085, 0.0095), (0.0, 0.0255)]
LOGO_IN = [(-0.0146, -0.0100), (0.0146, -0.0100), (0.0, 0.0175)]


def phalanx_coords(P, b):
    """t along the bone from its head, angle around it (0 = back of the finger), arc radius, radial excess."""
    a, d, u, w = b["head"], b["d"], b["u"], b["w"]
    q = P - a
    t = q @ d
    q2 = q - t[:, None] * d
    ang = np.arctan2(q2 @ u, -(q2 @ w))
    r = b["r0"] + (b["r1"] - b["r0"]) * np.clip(t / b["L"], 0, 1)
    rad = np.linalg.norm(q2, axis=1)
    return t, ang, r + 0.0025, rad - (r + 0.0090)


def poly_sd(z, y, pts):
    d = np.full(len(z), -1e9)
    n = len(pts)
    for i in range(n):
        (z0, y0), (z1, y1) = pts[i], pts[(i + 1) % n]
        ez, ey = z1 - z0, y1 - y0
        L = math.hypot(ez, ey)
        d = np.maximum(d, (z - z0) * (ey / L) + (y - y0) * (-ez / L))
    return d


def logo_sd(z, y):
    return smax(poly_sd(z, y, LOGO_OUT) - 0.0003, -poly_sd(z, y, LOGO_IN), 0.0005)


def strip_sd(P):
    s = BACK_STRIP
    return rrect2(P[:, 2] - s["zc"], P[:, 1] - s["yc"], s["hz"], s["hy"], s["r"])


def plate_specs(B):
    S = []
    for f in FINGER_NAMES:
        for k in range(3):
            bn = "%s_%02d" % (f, k + 1)
            b = B[bn]
            L = b["L"]
            if f == "thumb":
                t0, t1, ha = [(0.0215, L - 0.0042, 52), (0.0042, L - 0.0042, 58), (0.0040, L - 0.0004, 62)][k]
            else:
                t0, t1, ha = [(0.0110, L - 0.0042, 49), (0.0040, L - 0.0040, 56), (0.0038, L - 0.0004, 62)][k]
            S.append(dict(name="plate_" + bn, bone=bn, kind="finger", b=b, t0=t0, t1=t1, ha=math.radians(ha),
                          rc=0.0034 if k < 2 else 0.0042, mat="plastic_white"))
    for f, hw in (("index", 0.0088), ("middle", 0.0090), ("ring", 0.0085), ("pinky", 0.0071)):
        S.append(dict(name="knuckle_" + f, bone="hand", kind="knuckle", b=B[f + "_01"], tc=-0.0028,
                      ht=0.0063 if f != "pinky" else 0.0056, hw=hw, mat="insulation_white"))
    S.append(dict(name="back_plate", bone="hand", kind="back", mat="plastic_white"))
    S.append(dict(name="logo_plate", bone="hand", kind="logo", mat="paint_white_worn"))
    return S


def region_sd(sp, P):
    """2D rounded region (metres, < 0 inside) extruded through the glove surface."""
    k = sp["kind"]
    if k == "finger":
        t, ang, r, rx = phalanx_coords(P, sp["b"])
        tc, ht = 0.5 * (sp["t0"] + sp["t1"]), 0.5 * (sp["t1"] - sp["t0"])
        d = rrect2(t - tc, ang * r, ht, sp["ha"] * r, sp["rc"])
        return np.maximum(d, rx)
    if k == "knuckle":
        t, ang, r, rx = phalanx_coords(P, sp["b"])
        d = rrect2(t - sp["tc"], ang * r, sp["ht"], sp["hw"], min(sp["ht"], sp["hw"]) * 0.92)
        return np.maximum(d, rx)
    x, y, z = P[:, 0], P[:, 1], P[:, 2]
    if k == "back":
        d = rrect2(z + 0.0010, y - 0.0515, 0.0305, 0.0205, 0.0095)
    else:
        d = logo_sd(z, y)
    return smax(d, 0.006 - x, 0.0015)


def plate_thickness(sp, P):
    k = sp["kind"]
    if k == "finger":
        return PLATE_T
    if k == "knuckle":
        t, ang, r, rx = phalanx_coords(P, sp["b"])
        rho2 = ((t - sp["tc"]) / sp["ht"]) ** 2 + (ang * r / sp["hw"]) ** 2
        return 0.0011 + 0.0024 * np.clip(1 - rho2, 0, 1) ** 0.6
    if k == "back":
        return 0.0021 + 0.0005 * np.clip(1 - ((P[:, 2] + 0.001) / 0.031) ** 2, 0, 1)
    return 0.0013


def plate_field(G, sp):
    def f(P):
        g = G.sdf(P, detail=False)
        T = plate_thickness(sp, P)
        shell = np.maximum(g - (PLATE_O + T), PLATE_O - g)
        d = smax(shell, region_sd(sp, P), 0.0008)
        if sp["kind"] == "back":
            carve = np.maximum(strip_sd(P), (PLATE_O + T - BACK_STRIP["depth"]) - g)
            d = smax(d, -carve, 0.00025)
        return d
    return f


def plate_bbox(sp):
    k = sp["kind"]
    if k == "finger":
        b = sp["b"]
        p0 = b["head"] + b["d"] * sp["t0"]
        p1 = b["head"] + b["d"] * sp["t1"]
        m = b["r0"] + 0.0065
        return np.minimum(p0, p1) - m, np.maximum(p0, p1) + m
    if k == "knuckle":
        b = sp["b"]
        c = b["head"] + b["d"] * sp["tc"]
        return c - 0.0175, c + 0.0175
    if k == "back":
        return np.array([0.004, 0.024, -0.038]), np.array([0.038, 0.080, 0.036])
    return np.array([0.004, 0.003, -0.014]), np.array([0.036, 0.032, 0.014])


def build_plates_hi(G, specs, h):
    out = []
    for sp in specs:
        fn = plate_field(G, sp)
        lo, hi = plate_bbox(sp)
        Vt, Q = bh.surface_nets(fn, lo, hi, h)
        Vt = bh.project(fn, Vt, h, iters=3)
        ob = bh.mesh_from_arrays(sp["name"] + "_hi", Vt, Q)
        ob.data.shade_smooth()
        set_attrs(ob, sp["mat"], BONE_IDX[sp["bone"]], 0)
        out.append(ob)
    return out


def plate_owner(P, specs):
    best = np.full(len(P), 1e9)
    own = np.full(len(P), -1, np.int32)
    for i, sp in enumerate(specs):
        d = region_sd(sp, P)
        upd = d < best
        best = np.where(upd, d, best)
        own = np.where(upd, i, own)
    return best, own


# =====================================================================================
# Face attributes
# =====================================================================================

def set_attrs(ob, mat=None, bone=None, var=None):
    me = ob.data
    n = len(me.polygons)
    for name, val in (("sc_mat", None if mat is None else K[mat]), ("sc_bone", bone), ("sc_var", var)):
        if val is None:
            continue
        a = me.attributes.get(name) or me.attributes.new(name, "INT", "FACE")
        a.data.foreach_set("value", np.full(n, val, np.int32))


def face_attr(me, name):
    a = np.empty(len(me.polygons), np.int32)
    me.attributes[name].data.foreach_get("value", a)
    return a


def verts_of_faces(me, fmask):
    start = np.empty(len(me.polygons), np.int32)
    total = np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("loop_start", start)
    me.polygons.foreach_get("loop_total", total)
    lv = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", lv)
    lf = np.repeat(np.arange(len(me.polygons)), total)
    vm = np.zeros(len(me.vertices), bool)
    vm[lv[fmask[lf]]] = True
    return vm


def get_co(me):
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    return co.reshape(-1, 3)


def set_co(me, co):
    me.vertices.foreach_set("co", np.asarray(co, np.float32).ravel())
    me.update()


# =====================================================================================
# Cuff, wrist computer (left), status panel (right), sleeve
# =====================================================================================

COMP = dict(phi=40.0, y=-0.0600, r_top=0.0580, screen_r=0.05822, screen=(0.034, 0.022))   # screen: along arm x across
SLEEVE_Y0, SLEEVE_Y1 = -0.0840, -0.3950
SLEEVE_BANDS = (-0.1180, -0.2050, -0.2920)
SLEEVE_SEAM_PHI = -115.0


def _radial(phi, r, y):
    a = math.radians(phi)
    return (r * math.cos(a), y, r * math.sin(a))


def _frame(phi):
    a = math.radians(phi)
    radial = np.array([math.cos(a), 0.0, math.sin(a)])
    tang = np.array([-math.sin(a), 0.0, math.cos(a)])
    return radial, np.array([0.0, 1.0, 0.0]), tang


def screen_frame():
    """Screen centre / normal / up / across (right-hand Blender space; the computer is mirrored onto the left hand)."""
    radial, up, tang = _frame(COMP["phi"])
    c = np.array(_radial(COMP["phi"], COMP["screen_r"], COMP["y"]))
    return c, radial, up, tang


def lathe(prof, mat, name, sides=56):
    ob = geo.lathe(prof, (0, 0, 0), (-90, 0, 0), mat, sides, name, seg=2, close_start=False, close_end=False)
    ob["lathe"] = True
    return ob


def build_cuff():
    P = []
    P.append(geo.torus(0.0374, 0.0030, (0, -0.0356, 0), (-90, 0, 0), "rubber_seal", sides=56, ring_sides=8, name="seal_glove"))
    P.append(lathe([(0.0362, -0.0352), (0.0425, -0.0350), (0.0462, -0.0364), (0.0480, -0.0392), (0.0487, -0.0430),
                    (0.0487, -0.0526), (0.0479, -0.0545), (0.0362, -0.0549), (0.0362, -0.0352)], "paint_white", "ring_a"))
    P.append(lathe([(0.0470, -0.0545), (0.0482, -0.0546), (0.0484, -0.0556), (0.0482, -0.0566), (0.0470, -0.0567),
                    (0.0470, -0.0545)], "steel", "metal_a", sides=56))
    P.append(lathe([(0.0474, -0.0565), (0.0488, -0.0567), (0.0493, -0.0577), (0.0493, -0.0629), (0.0488, -0.0640),
                    (0.0474, -0.0642), (0.0474, -0.0565)], "paint_orange", "orange_band"))
    P.append(lathe([(0.0472, -0.0640), (0.0485, -0.0641), (0.0487, -0.0650), (0.0485, -0.0660), (0.0472, -0.0661),
                    (0.0472, -0.0640)], "steel", "metal_b", sides=56))
    P.append(lathe([(0.0474, -0.0657), (0.0495, -0.0659), (0.0506, -0.0673), (0.0509, -0.0702), (0.0509, -0.0798),
                    (0.0501, -0.0824), (0.0481, -0.0838), (0.0474, -0.0838), (0.0474, -0.0657)], "paint_white", "ring_b"))
    P.append(geo.torus(0.0482, 0.0030, (0, -0.0848, 0), (-90, 0, 0), "rubber_seal", sides=56, ring_sides=8, name="seal_suit"))
    for k, ph in enumerate((185.0, 275.0)):
        P.append(geo.box((0.0042, 0.0130, 0.0085), _radial(ph, 0.0516, -0.0745), (0.0, -ph, 0.0), "steel",
                         bevel=0.0011, seg=2, name="latch%d" % k))
        P.append(geo.box((0.0016, 0.0040, 0.0050), _radial(ph, 0.0540, -0.0745), (0.0, -ph, 0.0), "paint_charcoal",
                         bevel=0.0005, seg=1, name="latch_pin%d" % k))
    for o in P:
        set_attrs(o, None, BONE_IDX["forearm"], 0)
    return P


def build_status_panel():
    """RIGHT hand only: small status panel with a cyan LED strip (same spot as the left wrist computer)."""
    ph = COMP["phi"]
    P = [geo.box((0.0095, 0.0200, 0.0150), _radial(ph, 0.0488, COMP["y"]), (0.0, -ph, 0.0), "plastic_dark",
                 bevel=0.0016, seg=2, name="status_panel"),
         geo.box((0.0012, 0.0112, 0.0026), _radial(ph, 0.0535, COMP["y"] + 0.0020), (0.0, -ph, 0.0), "led_strip",
                 bevel=0.0003, seg=1, name="status_led"),
         geo.cyl(0.0012, 0.0012, _radial(ph - 6.0, 0.0538, COMP["y"] - 0.0060), (0, 90 - ph + 6.0, 0), "paint_orange",
                 sides=10, name="status_btn")]
    for o in P:
        set_attrs(o, None, BONE_IDX["forearm"], 1)
    return P


def build_computer():
    """LEFT hand only (built in right-hand space, mirrored with the mesh): housing, bezel, screen quad, buttons."""
    ph, yc = COMP["phi"], COMP["y"]
    rot = (0.0, -ph, 0.0)
    radial, up, tang = _frame(ph)
    sl, sw = COMP["screen"]
    P = [geo.box((0.0140, 0.0460, 0.0360), _radial(ph, COMP["r_top"] - 0.0070, yc), rot, "dark_metal", bevel=0.0019,
                 seg=3, name="comp_housing")]
    rb = COMP["r_top"] + 0.0004
    bw = 0.0016
    for k, s in enumerate((-1, 1)):
        P.append(geo.box((0.0012, sl + 2 * bw, bw), _radial(ph, rb, yc), rot, "dark_metal", bevel=0.0004, seg=1,
                         name="bezel_l%d" % k))
        P[-1].data.transform(Matrix.Translation(V((tang * s * (sw / 2 + bw / 2)).tolist())))
        P.append(geo.box((0.0012, bw, sw), _radial(ph, rb, yc + s * (sl / 2 + bw / 2)), rot, "dark_metal", bevel=0.0004,
                         seg=1, name="bezel_w%d" % k))
    # flat screen quad (2 triangles), normal = radial
    c, n, upv, ac = screen_frame()
    corners = [c - upv * sl / 2 - ac * sw / 2, c - upv * sl / 2 + ac * sw / 2, c + upv * sl / 2 + ac * sw / 2,
               c + upv * sl / 2 - ac * sw / 2]
    scr = bh.mesh_from_arrays("comp_screen", np.array(corners), np.array([[0, 1, 2, 3]]))
    fn = np.array(scr.data.polygons[0].normal)
    if fn @ n < 0:
        scr.data.flip_normals()
    lay = scr.data.uv_layers.new(name="UVMap")
    lay.data.foreach_set("uv", np.array([[0, 0], [sw, 0], [sw, sl], [0, sl]], np.float32).ravel())
    scr["flat_uv"] = True
    P.append(scr)
    for k, (dy, mat) in enumerate(((0.0075, "paint_orange"), (-0.0075, "rubber_grip"))):
        loc = np.array(_radial(ph, COMP["r_top"] + 0.0004, yc + dy)) + tang * 0.0153
        P.append(geo.cyl(0.0014, 0.0014, tuple(loc), (0, 90 - ph, 0), mat, sides=12, name="comp_btn%d" % k))
    set_attrs(scr, "screen_cyan", None, None)
    for o in P:
        set_attrs(o, None, BONE_IDX["forearm"], 2)
    return P


def sleeve_radius(y, phi, fine):
    y = np.asarray(y, float)
    phi = np.asarray(phi, float)
    a = np.clip((-y - 0.086) / 0.30, 0, 1)
    r = 0.0478 + 0.0125 * a ** 0.85
    f = np.zeros(np.broadcast(y, phi).shape)
    for k, yk in enumerate((-0.0980, -0.1440, -0.1660, -0.2330, -0.2560, -0.3200)):
        yy = yk + 0.0035 * np.sin(2 * phi + k * 1.3) + 0.0015 * np.sin(3 * phi + k)
        f += 0.0018 * np.exp(-((y - yy) / 0.0058) ** 2) * (0.6 + 0.4 * np.sin(2 * phi + 1.1 * k))
    for yb in SLEEVE_BANDS:
        f += 0.0011 * band(y, yb - 0.0058, yb + 0.0058, 0.0009)
    if fine:
        env = smoothstep(-0.090, -0.11, y)
        f += 0.00040 * env * np.sin(TAU * (y / 0.0140) + 3 * phi + 1.7 * np.sin(2 * phi)) * (0.6 + 0.4 * np.sin(5 * phi - y * 40))
        for yb in SLEEVE_BANDS:   # stitched band edges
            f -= 0.00025 * (np.exp(-((y - yb - 0.0058) / 0.0005) ** 2) + np.exp(-((y - yb + 0.0058) / 0.0005) ** 2))
    return r + f


def sleeve_mesh(name, nphi, ny, fine, y0=SLEEVE_Y0, y1=SLEEVE_Y1):
    t = np.linspace(0, 1, ny)
    ys = y0 + (y1 - y0) * t ** 1.2
    ph = np.radians(SLEEVE_SEAM_PHI) + TAU * np.arange(nphi) / nphi
    Y, PH = np.meshgrid(ys, ph, indexing="ij")
    R = sleeve_radius(Y, PH, fine)
    verts = np.stack([np.cos(PH) * R * 0.985, Y, np.sin(PH) * R], -1).reshape(-1, 3)
    i, j = np.meshgrid(np.arange(ny - 1), np.arange(nphi), indexing="ij")
    i, j = i.ravel(), j.ravel()
    j1 = (j + 1) % nphi
    quads = np.stack([i * nphi + j, i * nphi + j1, (i + 1) * nphi + j1, (i + 1) * nphi + j], -1)
    c = len(verts)
    verts = np.vstack([verts, [[0, y1 - 0.004, 0]]])
    last = (ny - 1) * nphi
    tris = np.stack([last + np.arange(nphi), np.full(nphi, c), last + (np.arange(nphi) + 1) % nphi], -1)
    ob = bh.mesh_from_arrays(name, verts, [quads, tris])
    ob.data.shade_smooth()
    rm = float(R.mean())
    u0 = (j / nphi) * TAU * rm
    u1 = ((j + 1) / nphi) * TAU * rm
    quv = np.stack([np.stack([u0, ys[i]], -1), np.stack([u1, ys[i]], -1), np.stack([u1, ys[i + 1]], -1),
                    np.stack([u0, ys[i + 1]], -1)], 1)
    cap = verts[tris.ravel()][:, [0, 2]].reshape(-1, 3, 2) * 0.6 + np.array([0.6, 0.0])
    uvs = np.concatenate([quv.reshape(-1, 2), cap.reshape(-1, 2)])
    lay = ob.data.uv_layers.new(name="UVMap")
    lay.data.foreach_set("uv", uvs.astype(np.float32).ravel())
    set_attrs(ob, "fabric_orange", BONE_IDX["forearm"], 0)
    return ob


# =====================================================================================
# UVs
# =====================================================================================

def plate_uv(ob, G):
    """Each closed shell is cut along its rim into an outer and an inner disc, unwrapped angle based."""
    me = ob.data
    cen = bh.face_arrays(me)
    nrm = np.empty(len(me.polygons) * 3)
    me.polygons.foreach_get("normal", nrm)
    nrm = nrm.reshape(-1, 3)
    eps = 0.0002
    g0 = G.sdf(cen, detail=False)
    grad = np.stack([(G.sdf(cen + np.array(o) * eps, detail=False) - g0) / eps for o in ((1, 0, 0), (0, 1, 0), (0, 0, 1))], -1)
    outer = (nrm * grad).sum(1) >= 0
    bm = bmesh.new()
    bm.from_mesh(me)
    for e in bm.edges:
        lf = e.link_faces
        e.seam = bool(len(lf) == 2 and outer[lf[0].index] != outer[lf[1].index])
    bm.to_mesh(me)
    bm.free()
    bh.unwrap_seams(ob)
    bh.scale_islands_to_metres(ob, np.where(outer, 1.35, 0.22))


def uv_part(o):
    if o.get("flat_uv"):
        bh.scale_islands_to_metres(o)
        return
    if o.get("lathe"):
        bh.lathe_seams(o)
        bh.unwrap_seams(o)
    else:
        bh.smart_uv(o)
    bh.scale_islands_to_metres(o)


# =====================================================================================
# Assembly (one combined mesh with both cuff variants: sc_var 0 common, 1 right only, 2 left only)
# =====================================================================================

BAKE_OFF_PLATES = np.array([0.5, 0.0, 0.0])
BAKE_OFF_COMP = np.array([0.0, 0.0, 0.5])


def offset_faces(me, fmask, off):
    vm = verts_of_faces(me, fmask)
    co = get_co(me)
    co[vm] += off
    set_co(me, co)


def build_all(G, B, specs, o):
    t0 = time.time()
    hi_glove = bh.glove_hi(G, 0.0005)
    set_attrs(hi_glove, "fabric_white", -1, 0)
    plates_hi = build_plates_hi(G, specs, 0.00025)
    log("plates hi: %d quads" % sum(len(p.data.polygons) for p in plates_hi))
    cuff = build_cuff()
    right = build_status_panel()
    comp = build_computer()
    sleeve_lo = sleeve_mesh("sleeve", 36, 46, False)
    sleeve_hi = sleeve_mesh("sleeve_hi", 192, 420, True)
    # triangle budget: common + max(right-only, left-only) <= budget
    tri = bh.tri_count
    hard = sum(tri(p) for p in cuff) + tri(sleeve_lo)
    var = max(sum(tri(p) for p in right), sum(tri(p) for p in comp))
    budget = o.get("budget", 29800)
    plate_budget = 8600
    glove_budget = budget - hard - var - plate_budget
    # plates: decimated copies, budget split by high-res face count
    nq = np.array([len(p.data.polygons) * (2.2 if sp["kind"] == "knuckle" else 1.0) for p, sp in zip(plates_hi, specs)], float)
    plates_lo = []
    for p, q, sp in zip(plates_hi, nq, specs):
        lo = geo.duplicate(p, sp["name"])
        bh.decimate(lo, max(150, int(plate_budget * q / nq.sum())))
        lo.data.shade_smooth()
        plates_lo.append(lo)
    glove = geo.duplicate(hi_glove, "glove")
    bh.decimate(glove, glove_budget)
    log("tris: glove %d, plates %d, cuff+sleeve %d, right panel %d, left computer %d" % (
        tri(glove), sum(tri(p) for p in plates_lo), hard, sum(tri(p) for p in right), sum(tri(p) for p in comp)))
    # ---- UVs
    bh.glove_labels(G, glove)
    bh.unwrap_seams(glove)
    cen = bh.face_arrays(glove.data)
    under, _ = plate_owner(cen, specs)
    fac = np.where(cen[:, 1] < -0.044, 0.15, np.where(under < -0.0012, 0.6, 1.0))
    bh.scale_islands_to_metres(glove, fac)
    plates = geo.join(plates_lo, "plates")
    plate_uv(plates, G)
    for p in cuff + right + comp:
        uv_part(p)
    cs = bh.face_arrays(sleeve_lo.data)
    f = np.where(cs[:, 1] > -0.20, 0.55, 0.38)
    f[-36:] = 0.05
    bh.scale_islands_to_metres(sleeve_lo, f)
    # ---- exploded bake layout: plates and the computer are moved away (lo and hi alike)
    if o["bake"]:
        for ob, off in [(plates, BAKE_OFF_PLATES)] + [(p, BAKE_OFF_COMP) for p in comp]:
            ob.data.transform(Matrix.Translation(V(off.tolist())))
        for p in plates_hi:
            p.data.transform(Matrix.Translation(V(BAKE_OFF_PLATES.tolist())))
        hi = geo.join([hi_glove, sleeve_hi] + plates_hi + [geo.duplicate(p, p.name + "_hi") for p in cuff + right + comp],
                      "Gear_Hand_Hi")
    else:
        hi = None
        geo.delete([hi_glove, sleeve_hi] + plates_hi)
    mesh = geo.join([glove, plates, sleeve_lo] + cuff + right + comp, "Gear_Hand_All")
    bh.pack(mesh, o["tex"])
    me = mesh.data
    mats = face_attr(me, "sc_mat")
    d_all = bh.uv_stats(mesh, o["tex"])
    cen = bh.face_arrays(me)
    d_glove = bh.uv_stats(mesh, o["tex"], (mats == K["fabric_white"]) & (cen[:, 1] > -0.03))
    d_plate = bh.uv_stats(mesh, o["tex"], mats == K["plastic_white"])
    d_slv = bh.uv_stats(mesh, o["tex"], (mats == K["fabric_orange"]) & (cen[:, 1] > -0.2))
    info = dict(density_glove=round(d_glove[0]), density_plates=round(d_plate[0]), density_sleeve_near=round(d_slv[0]),
                density_all=round(d_all[0]), uv_coverage=round(d_all[1], 3), islands=d_all[2])
    log("uv: %s" % info)
    info["time_build"] = round(time.time() - t0)
    return mesh, hi, info


def unexplode(mesh):
    me = mesh.data
    mats = face_attr(me, "sc_mat")
    var = face_attr(me, "sc_var")
    offset_faces(me, np.isin(mats, [K[m] for m in PLATE_MATS]), -BAKE_OFF_PLATES)
    offset_faces(me, var == 2, -BAKE_OFF_COMP)


def compute_weights(mesh, G):
    me = mesh.data
    Vt = get_co(me)
    fb = face_attr(me, "sc_bone")
    glove_v = verts_of_faces(me, fb < 0)
    Wt = np.zeros((len(Vt), len(BONES)))
    Wt[glove_v] = bh.glove_weights(G, Vt[glove_v])
    for bi in np.unique(fb[fb >= 0]):
        vm = verts_of_faces(me, fb == bi) & ~glove_v
        Wt[vm, bi] = 1.0
    Ws = bh.smooth_weights(me, Wt, 6, 0.5)
    Wt[glove_v] = Ws[glove_v]
    return bh.limit_normalize(Wt)


def drop_variant(ob, var):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    lay = bm.faces.layers.int["sc_var"]
    faces = [f for f in bm.faces if f[lay] == var]
    bmesh.ops.delete(bm, geom=faces, context="FACES")
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()


def make_hand(full, side):
    label = "Right" if side > 0 else "Left"
    ob = geo.duplicate(full, "Gear_Hand%s_Mesh" % label)
    drop_variant(ob, 2 if side > 0 else 1)
    if side < 0:
        me = ob.data
        me.transform(Matrix.Scale(-1.0, 4, (1, 0, 0)))
        me.flip_normals()
        me.update()
        for g in ob.vertex_groups:
            g.name = g.name[:-2] + "_L"
    return ob


def screen_bone_data(side):
    c, n, up, ac = screen_frame()
    m = np.array([side, 1.0, 1.0])
    return c * m, n * m, up * m


def finish_hand(mesh, B, side):
    sfx = "_R" if side > 0 else "_L"
    label = "Right" if side > 0 else "Left"
    me = mesh.data
    me.materials.clear()
    mat = bpy.data.materials.get(SLOT) or bpy.data.materials.new(SLOT)
    me.materials.append(mat)
    me.polygons.foreach_set("material_index", np.zeros(len(me.polygons), np.int32))
    arm = bh.build_armature(B, side, "Gear_Hand%s_Rig" % label)
    if side < 0:
        c, n, up = screen_bone_data(side)
        bpy.context.view_layer.objects.active = arm
        bpy.ops.object.mode_set(mode="EDIT")
        eb = arm.data.edit_bones.new("wrist_screen" + sfx)
        eb.head = V(c.tolist())
        eb.tail = V((c + up * 0.020).tolist())
        eb.align_roll(V(n.tolist()))
        eb.parent = arm.data.edit_bones["forearm" + sfx]
        eb.use_connect = False
        eb.use_deform = True   # deform-only FBX export would drop it otherwise; it has no vertex group (zero weights)
        bpy.ops.object.mode_set(mode="OBJECT")
    mesh.parent = arm
    mod = mesh.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    mod.use_vertex_groups = True
    mesh["sc_hero_tex"] = TEX_PREFIX
    return arm


def verify_fbx(hands):
    for side in hands:
        label = "Right" if side > 0 else "Left"
        sfx = "_R" if side > 0 else "_L"
        path = os.path.join(OUT, "Gear_Hand%s.fbx" % label)
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=path)
        new = [o for o in bpy.data.objects if o not in before]
        arm = next(o for o in new if o.type == "ARMATURE")
        mesh = next(o for o in new if o.type == "MESH")
        bones = [b.name for b in arm.data.bones]
        roots = [b.name for b in arm.data.bones if b.parent is None]
        slots = [s.material.name.split(".")[0] if s.material else None for s in mesh.material_slots]
        me = mesh.data
        counts = np.array([len([g for g in v.groups if g.weight > 1e-4]) for v in me.vertices])
        sums = np.array([sum(g.weight for g in v.groups) for v in me.vertices])
        gi = mesh.vertex_groups["index_03" + sfx].index
        tipv = max((v for v in me.vertices if any(g.group == gi and g.weight > 0.9 for g in v.groups)),
                   key=lambda v: (mesh.matrix_world @ v.co).length)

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
        palm = (arm.matrix_world.to_3x3() @ V((-side, 0, 0))).normalized()
        toward = (p1 - p0).dot(palm)
        extra = ""
        if side < 0:
            b = arm.data.bones.get("wrist_screen_L")
            if b is None:
                extra = " wrist_screen_L MISSING"
            else:
                m = arm.matrix_world @ b.matrix_local
                c, n, up = screen_bone_data(-1)
                # imported armature space = Blender hand space rotated by the FBX axis conversion: compare via the mesh
                hw = arm.matrix_world.inverted() @ m
                extra = " wrist_screen_L parent=%s head=%s z_axis=%s y_axis=%s (expected head %s normal %s up %s)" % (
                    b.parent.name if b.parent else None, tuple(round(x, 4) for x in hw.translation),
                    tuple(round(x, 3) for x in hw.col[2][:3]), tuple(round(x, 3) for x in hw.col[1][:3]),
                    tuple(np.round(c, 4)), tuple(np.round(n, 3)), tuple(np.round(up, 3)))
        log("VERIFY %s: bones=%d roots=%s slots=%s tris=%d max_influences=%d weight_sum=[%.3f, %.3f] curl+60 tip -> palm %.4f m (%s)%s" % (
            label, len(bones), roots, slots, bh.tri_count(mesh), counts.max(), sums.min(), sums.max(), toward,
            "OK" if toward > 0.01 else "WRONG", extra))
        for ob in new:
            bpy.data.objects.remove(ob, do_unlink=True)


# =====================================================================================
# Texture painting
# =====================================================================================

def _srgb(h):
    return bh._srgb(h)


PAL = dict(
    fabric=_srgb("#3A3D43"), fabric_dark=_srgb("#2B2D32"), rubber=_srgb("#1A1B1E"), rubber_worn=_srgb("#36383C"),
    elastic=_srgb("#202226"), plate=_srgb("#D9DBDA"), plate_scuff=_srgb("#A7AAAB"), knuckle=_srgb("#D2D5D5"),
    orange=_srgb("#E8762C"), thread_orange=_srgb("#F0893E"), thread_dark=_srgb("#55585E"), cyan=_srgb("#38DDEB"),
    metal=_srgb("#AEB3B9"), seal=_srgb("#151619"), sleeve=_srgb("#CDD0D0"), sleeve_band=_srgb("#2E3136"),
    housing=_srgb("#2A2D32"), glass=_srgb("#05080B"), panel=_srgb("#2C2F35"), grime=_srgb("#6B665C"),
    cuff=_srgb("#D3D6D6"),
)


def _hash(I, seed):
    n = np.sin(I[:, 0] * 127.1 + I[:, 1] * 311.7 + I[:, 2] * 74.7 + seed * 19.19) * 43758.5453
    return n - np.floor(n)


def scratches(P, cell=0.0035, seed=3, width=0.000045, keep=0.55):
    """Short straight micro scratches: random planes through random cells intersected with the surface."""
    acc = np.zeros(len(P))
    for g in range(2):
        Q = P / cell + g * 0.5
        I = np.floor(Q)
        F = Q - I
        h1, h2, h3, h4 = (_hash(I, seed + 10 * g + k) for k in range(4))
        th, ph = h1 * TAU, np.arccos(2 * h2 - 1)
        nrm = np.stack([np.sin(ph) * np.cos(th), np.sin(ph) * np.sin(th), np.cos(ph)], -1)
        c = 0.5 + (np.stack([h3, h4, h1 * h2], -1) - 0.5) * 0.4
        q = F - c
        d = np.abs((q * nrm).sum(1)) * cell
        r = np.linalg.norm(q, axis=1)
        acc += np.exp(-(d / width) ** 2) * smoothstep(0.45, 0.25, r) * (h3 < keep)
    return np.clip(acc, 0, 1)


def dash(P, period=0.0025, duty=0.62):
    return (((P[:, 0] * 0.61 + P[:, 1] + P[:, 2] * 0.83) / period) % 1.0) < duty


def bake_and_paint(mesh, hi, G, specs, o):
    from textures import hero_bake as hb
    from textures.pngio import write_png
    t0 = time.time()
    size = o["tex"]
    sc = bpy.context.scene
    device = hb._gpu(sc)
    sc.cycles.use_denoising = False
    me = hi.data
    a = me.attributes.get("hb_mat") or me.attributes.new("hb_mat", "FLOAT", "FACE")
    a.data.foreach_set("value", face_attr(me, "sc_mat").astype(np.float32))
    co = get_co(me)
    lo_b = co.min(0) - 0.01
    size_b = co.max(0) + 0.01 - lo_b
    mat, wire = bh._bake_material((lo_b, size_b))
    me.materials.clear()
    me.materials.append(mat)
    tm = bpy.data.materials.new("HB_target")
    try:
        tm.use_nodes = True
    except Exception:
        pass
    tn =tm.node_tree.nodes.new("ShaderNodeTexImage")
    tn.name = "target"
    mesh.data.materials.clear()
    mesh.data.materials.append(tm)
    hi.data.shade_smooth()
    m8 = 8
    normal = bh._bake_pass(mesh, hi, wire, "normal", size, 4, m8)[..., :3]
    pos = bh._bake_pass(mesh, hi, wire, "pos", size, 1, m8)[..., :3]
    nrm = bh._bake_pass(mesh, hi, wire, "nrm", size, 1, m8)[..., :3]
    matp = bh._bake_pass(mesh, hi, wire, "mat", size, 1, m8)[..., 0]
    cov0 = bh._bake_pass(mesh, hi, wire, "one", size, 1, 0)[..., 0] > 0.5
    covx = bh._bake_pass(mesh, hi, wire, "one", size, 1, m8)[..., 0] > 0.5
    masks = bh._bake_pass(mesh, hi, wire, "masks", min(size, 2048), 40, m8)[..., :3]
    masks = hb._resize(hb._blur(masks, 0.7), size)
    mesh.data.materials.clear()
    log("bake passes %.0fs (%s)" % (time.time() - t0, device))

    H, Wd = pos.shape[:2]
    idx = np.nonzero(covx.ravel())[0]
    P = pos.reshape(-1, 3)[idx] * size_b + lo_b
    P[P[:, 0] > 0.25, 0] -= BAKE_OFF_PLATES[0]
    P[P[:, 2] > 0.25, 2] -= BAKE_OFF_COMP[2]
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
    is_ = lambda k: mid == K[k]   # noqa: E731
    nz = bh._fbm(P, 120.0, 3, 1)       # broad (~8 mm), used only at low amplitude
    fine = bh._fbm(P, 1400.0, 2, 2)

    def mix(c, m, colr):
        return c * (1 - m[:, None]) + colr[None] * m[:, None]

    # -------------------------------------------------- glove body: graphite fabric, black rubber, elastic
    gl = np.nonzero(is_("fabric_white"))[0]
    if len(gl):
        Pg, Ng = P[gl], Nn[gl]

        def regs(sharp, inset):
            out = {}
            for a0 in range(0, len(gl), 250000):
                r = G.regions(Pg[a0:a0 + 250000], sharp, inset=inset)
                for kk, v in r.items():
                    out.setdefault(kk, []).append(v)
            return {kk: np.concatenate(v) for kk, v in out.items()}
        R = regs(0.45, 0.0)
        RI = regs(0.25, 0.0011)
        RO = regs(0.25, 0.0016)

        def rubber_of(r):
            return np.clip(r["finger_pad"] + r["tip"] + r["palm_pad"] + r["palm_distal"] + r["thenar_pad"], 0, 1)
        rub = rubber_of(R)
        strap = R["strap"] * (1 - rub)
        fab = np.clip(1 - rub - strap, 0, 1)
        weave = bh._weave(Pg, Ng, 0.00062)
        grain = bh._fbm(Pg, 3200.0, 2, 5)
        dots = bh._dots(Pg, Ng, 0.0021)
        x, y, z = Pg[:, 0], Pg[:, 1], Pg[:, 2]
        c = (PAL["fabric"][None] * (0.90 + 0.13 * weave[:, None] + 0.03 * nz[gl, None]) * fab[:, None]
             + PAL["rubber"][None] * (0.94 + 0.10 * grain[:, None]) * rub[:, None]
             + PAL["elastic"][None] * strap[:, None])
        sm = 0.20 * fab + 0.40 * rub + 0.26 * strap
        h = 0.00006 * weave * fab + 0.00003 * grain * rub
        grip = np.clip(R["finger_pad"] + R["thenar_pad"] + R["palm_distal"], 0, 1) * (1 - R["tip"])
        h += 0.00018 * dots * grip
        # quilted main palm pad: diamond channels with dark stitching
        pq = np.clip(RO["palm_pad"], 0, 1)
        ca, sa = math.cos(math.radians(38)), math.sin(math.radians(38))
        qd = np.full(len(gl), 1.0)
        for sgn in (1, -1):
            q = (y * ca + sgn * z * sa) / 0.0078
            qd = np.minimum(qd, np.abs(q - np.round(q)) * 0.0078)
        groove = np.exp(-(qd / 0.00032) ** 2) * pq
        qst = np.exp(-((qd - 0.00085) / 0.00016) ** 2) * pq * dash(Pg, 0.0022)
        h += -0.00030 * groove + 0.00010 * qst + 0.00012 * pq * smoothstep(0.0008, 0.0030, qd)
        c = c * (1 - 0.35 * groove[:, None])
        c = mix(c, 0.65 * qst, PAL["thread_dark"])
        # orange contrast stitching just inside every palm-side pad border
        pst = np.clip(rubber_of(RI) - rubber_of(RO), 0, 1) * (1 - R["tip"]) * dash(Pg)
        h += 0.00014 * pst
        c = mix(c, 0.85 * pst, PAL["thread_orange"])
        # ribbed wrist elastic
        h += 0.00010 * strap * (0.5 + 0.5 * np.cos(TAU * y / 0.0012))
        # contact shadow of the armour on the fabric
        pd, _ = plate_owner(Pg, specs)
        shade = np.exp(-np.maximum(pd, 0) / 0.0011) * fab
        c = c * (1 - 0.40 * shade[:, None])
        # grime: palm side / fingertips (contact), cavities; low amplitude, no coarse blotches
        palm_side = smoothstep(-0.004, -0.016, x)
        grime = np.clip((0.30 * palm_side + 0.45 * R["tip"]) * (0.6 + 0.4 * nz[gl]) + 0.35 * smoothstep(0.85, 0.55, ao_s[gl]), 0, 1)
        g_amt = (0.12 * fab + 0.22 * rub)[:, None] * grime[:, None]
        c = c * (1 - g_amt) + PAL["grime"][None] * g_amt * 0.6
        sm -= 0.06 * grime
        scuff = rub * smoothstep(0.55, 0.85, fine[gl]) * (0.25 + 0.75 * R["tip"])
        c = mix(c, 0.35 * scuff, PAL["rubber_worn"])
        sm -= 0.08 * scuff
        col[gl], smooth[gl], hgt[gl] = c, sm, h
        # pattern seams (glove chart borders): orange double stitching
        seam_p, seam_s = bh._seam_samples(mesh)
        if len(seam_p):
            from mathutils.kdtree import KDTree
            kd = KDTree(len(seam_p))
            for i, p in enumerate(seam_p):
                kd.insert(V(p.tolist()), i)
            kd.balance()
            bd = bh._uv_border_dist(cov0).ravel()[idx[gl]]
            cand = np.nonzero(bd <= 11)[0]
            dist = np.full(len(gl), 1.0)
            arc = np.zeros(len(gl))
            for i in cand:
                q, j, dd = kd.find(V(Pg[i].tolist()))
                dist[i] = dd
                arc[i] = seam_s[j]
            sgroove = np.exp(-(dist / 0.00042) ** 2)
            stitch = np.exp(-((dist - 0.0015) / 0.00028) ** 2) * ((arc / 0.0026) % 1.0 < 0.62)
            # no stitching across the armoured back (fingers / back of the hand): it only clutters the plates
            backside = ((R["cpad"] < -0.45) & (R["ext"] > 0.5)) | ((Pg[:, 0] > 0.004) & (R["ext"] < 0.5) & (Pg[:, 1] > 0.0))
            stitch = stitch * ~backside
            hgt[gl] += -0.00028 * sgroove + 0.00016 * stitch
            col[gl] = mix(col[gl] * (1 - 0.25 * sgroove)[:, None], 0.85 * stitch, PAL["thread_orange"])
            log("seams: %d samples, %d texels near seams" % (len(seam_p), len(cand)))

    # -------------------------------------------------- armour: composite plates with orange trims
    pspecs = [sp for sp in specs if sp["kind"] in ("finger", "back")]
    ii = np.nonzero(is_("plastic_white"))[0]
    if len(ii):
        Pp = P[ii]
        rsd, own = plate_owner(Pp, pspecs)
        back = np.array([pspecs[k]["kind"] == "back" for k in own])
        c = PAL["plate"][None] * (0.975 + 0.035 * nz[ii, None] + 0.015 * fine[ii, None])
        sm = np.full(len(ii), 0.56)
        trim = band(-rsd, 0.00075, 0.00175, 0.00015)
        c = mix(c, trim, PAL["orange"])
        h = 0.00004 * trim + 0.000015 * fine[ii]
        # back plate: recessed cyan light strip framed by orange
        ssd = strip_sd(Pp)
        light = smoothstep(-0.00015, -0.00040, ssd) * back
        wall = band(ssd, -0.00040, 0.00010, 0.00008) * back
        frame = band(ssd, 0.00055, 0.00150, 0.00010) * back
        c = mix(c, frame, PAL["orange"])
        c = mix(c, wall, PAL["fabric_dark"])
        c = mix(c, light, PAL["cyan"])
        emis[ii] = PAL["cyan"][None] * light[:, None] * 0.95
        sm = sm * (1 - light) + 0.85 * light
        # wear: scuffed edges, micro scratches
        e = curv[ii] * 1.25 + (fine[ii] - 0.5) * 0.6 + (nz[ii] - 0.5) * 0.25
        scuff = smoothstep(0.62, 0.85, e) * (1 - light)
        c = mix(c, 0.55 * scuff, PAL["plate_scuff"])
        sm -= 0.18 * scuff
        scr = scratches(Pp) * (1 - light) * (1 - trim)
        c = c * (1 + 0.06 * scr[:, None])
        sm -= 0.12 * scr
        h -= 0.000006 * scr
        col[ii], smooth[ii], hgt[ii] = c, sm, h
    ii = np.nonzero(is_("insulation_white"))[0]   # padded knuckle bumps
    if len(ii):
        Pk = P[ii]
        c = PAL["knuckle"][None] * (0.97 + 0.04 * nz[ii, None])
        e = curv[ii] * 1.1 + (fine[ii] - 0.5) * 0.6
        scuff = smoothstep(0.65, 0.9, e)
        c = mix(c, 0.45 * scuff, PAL["plate_scuff"])
        scr = scratches(Pk, seed=7)
        col[ii] = c * (1 + 0.05 * scr[:, None])
        smooth[ii] = 0.44 - 0.12 * scuff - 0.1 * scr
        hgt[ii] = 0.00002 * bh._fbm(Pk, 2600.0, 2, 9)
    ii = np.nonzero(is_("paint_white_worn"))[0]   # chevron logo plate
    if len(ii):
        Pl = P[ii]
        lsd = logo_sd(Pl[:, 2], Pl[:, 1])
        inl = smoothstep(-0.00085, -0.00115, lsd)
        c = mix(PAL["plate"][None] * np.ones((len(ii), 1)), inl, PAL["orange"])
        scuff = smoothstep(0.65, 0.9, curv[ii] * 1.2 + (fine[ii] - 0.5) * 0.6)
        col[ii] = mix(c, 0.5 * scuff, PAL["plate_scuff"])
        smooth[ii] = 0.55 - 0.15 * scuff
        hgt[ii] = 0.00007 * inl

    # -------------------------------------------------- sleeve: white-grey suit fabric, dark segment bands
    sl = np.nonzero(is_("fabric_orange"))[0]
    if len(sl):
        Ps, Ns = P[sl], Nn[sl]
        phi = np.arctan2(Ps[:, 2], Ps[:, 0])
        y = Ps[:, 1]
        bandm = np.zeros(len(sl))
        for yb in SLEEVE_BANDS:
            bandm = np.maximum(bandm, band(y, yb - 0.0058, yb + 0.0058, 0.0003))
        wv = bh._weave(Ps, Ns, 0.0008)
        c = mix(PAL["sleeve"][None] * (0.93 + 0.08 * wv[:, None] + 0.03 * nz[sl, None]), bandm, PAL["sleeve_band"])
        h = 0.00006 * wv
        sm = 0.24 * (1 - bandm) + 0.32 * bandm
        st = np.zeros(len(sl))
        for yb in SLEEVE_BANDS:
            for s in (-1, 1):
                dd = np.abs(y - (yb + s * 0.0058))
                st = np.maximum(st, np.exp(-((dd - 0.0013) / 0.0003) ** 2))
        dseam = np.abs(np.angle(np.exp(1j * (phi - math.radians(SLEEVE_SEAM_PHI))))) * 0.055
        sg = np.exp(-(dseam / 0.0006) ** 2)
        st = np.maximum(st, np.exp(-((dseam - 0.0021) / 0.0003) ** 2))
        st *= (((y + phi * 0.055) / 0.0028) % 1.0 < 0.6)
        h += 0.00016 * st - 0.0003 * sg
        c = c * (1 - 0.2 * sg[:, None])
        c = mix(c, 0.6 * st, PAL["thread_dark"])
        grime = 0.30 * smoothstep(0.85, 0.5, ao_s[sl]) + 0.06 * nz[sl]
        c *= (1 - grime[:, None] * 0.30)
        col[sl], smooth[sl], hgt[sl] = c, sm, h

    # -------------------------------------------------- hard parts
    def hard(key, base, met, sm, wear=0.0, chip_col=None, scratch=0.0):
        ii = np.nonzero(is_(key))[0]
        if not len(ii):
            return ii
        e = curv[ii] * 1.2 + (nz[ii] - 0.5) * 0.4 + (fine[ii] - 0.5) * 0.5
        chip = smoothstep(0.62, 0.72, e) * wear
        c = base[None] * (0.96 + 0.05 * nz[ii, None])
        cc = PAL["metal"] if chip_col is None else chip_col
        c = mix(c, chip, cc)
        metal[ii] = met * (1 - chip) + (chip if chip_col is None else 0.0)
        smooth[ii] = sm * (1 - chip) + 0.55 * chip
        hgt[ii] = 0.00002 * fine[ii]
        if scratch:
            scr = scratches(P[ii], seed=11)
            c = c * (1 + scratch * scr[:, None])
            smooth[ii] -= 0.1 * scr
        col[ii] = c
        return ii
    ii = hard("steel", PAL["metal"], 1.0, 0.64)
    if len(ii):
        hgt[ii] += 0.000012 * np.sin(TAU * P[ii, 1] / 0.00035)
        col[ii] *= (1 + 0.15 * curv[ii, None]) * (0.82 + 0.18 * ao_s[ii, None])
        smooth[ii] += 0.10 * curv[ii]
    hard("paint_white", PAL["cuff"], 0.0, 0.50, wear=0.7, chip_col=PAL["plate_scuff"], scratch=0.05)
    hard("paint_orange", PAL["orange"], 0.0, 0.48, wear=0.6, chip_col=_srgb("#9C5A2E"))
    hard("paint_charcoal", PAL["housing"], 0.2, 0.45, wear=0.8)
    hard("rubber_seal", PAL["seal"], 0.0, 0.34)
    hard("rubber_grip", PAL["rubber"], 0.0, 0.36)
    hard("plastic_dark", PAL["panel"], 0.0, 0.46, wear=0.6, chip_col=_srgb("#5B5F66"), scratch=0.08)
    ii = hard("dark_metal", PAL["housing"], 0.35, 0.50, wear=0.9, scratch=0.10)
    ii = np.nonzero(is_("led_strip"))[0]
    if len(ii):
        pos_y = P[ii, 1] - (COMP["y"] + 0.0020)
        seg = (np.abs(((pos_y + 0.0055) / 0.00375) % 1.0 - 0.5) < 0.36).astype(float)
        col[ii] = mix(PAL["panel"][None] * np.ones((len(ii), 1)), seg, PAL["cyan"])
        emis[ii] = PAL["cyan"][None] * seg[:, None] * 0.95
        smooth[ii] = 0.8
    ii = np.nonzero(is_("screen_cyan"))[0]
    if len(ii):
        c, nn_, up, ac = screen_frame()
        q = P[ii] - c
        al, acr = q @ up, q @ ac
        sl_, sw_ = COMP["screen"]
        dm = np.minimum(sl_ / 2 - np.abs(al), sw_ / 2 - np.abs(acr))
        fr = band(dm, 0.00045, 0.00095, 0.00008)
        corner = ((np.abs(al) > sl_ / 2 - 0.0042) & (np.abs(acr) > sw_ / 2 - 0.0042)).astype(float) * band(dm, 0.00045, 0.0016, 0.0001)
        on = np.clip(0.55 * fr + corner, 0, 1)
        col[ii] = mix(PAL["glass"][None] * np.ones((len(ii), 1)), on, PAL["cyan"])
        emis[ii] = PAL["cyan"][None] * on[:, None] * 0.9
        smooth[ii] = 0.92

    # -------------------------------------------------- AO, maps
    occl = np.minimum(ao_l, 0.45 + 0.55 * ao_s)
    col *= (0.80 + 0.20 * occl)[:, None]
    smooth -= 0.06 * (1 - ao_s)

    def img(vals, fill=0.0):
        a = np.full((H * Wd, vals.shape[1] if vals.ndim > 1 else 1), fill, np.float32)
        a[idx] = vals.reshape(len(idx), -1)
        return a.reshape(H, Wd, -1)
    base = img(np.clip(col, 0, 1))
    hmap = img(hgt)[..., 0]
    Pm = img(P)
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
    msa[..., 0] = img(np.clip(metal, 0, 1))[..., 0]
    msa[..., 3] = img(np.clip(smooth, 0.02, 1), 0.3)[..., 0]
    occ = img(np.clip(0.2 + 0.8 * occl, 0, 1), 1.0)[..., 0]
    em = img(np.clip(emis, 0, 1))
    os.makedirs(HERO_DIR, exist_ok=True)
    for suffix, data in (("BaseColor", base), ("Normal", nmap), ("MetallicSmoothness", msa),
                         ("Occlusion", np.repeat(occ[..., None], 3, -1)), ("Emission", em)):
        write_png("%s_%s.png" % (TEX_PREFIX, suffix), data, level=6)
    log("textures written (%dpx) in %.0fs total" % (size, time.time() - t0))
    return {"bake_seconds": round(time.time() - t0)}


# =====================================================================================
# Renders
# =====================================================================================

POSE_TABLE = {   # HANDS.md pose table (EvaHandRig), RIGHT hand flex (MCP, PIP, DIP) + thumb_01 twist
    "Open": {},
    "MagnetGrip": {"thumb": (30, 10, 4), "index": (24, 54, 38), "middle": (68, 47, 34), "ring": (66, 46, 33), "pinky": (57, 40, 28), "twist": 10},
    "CutterGrip": {"thumb": (26, 8, 4), "index": (31, 52, 85), "middle": (69, 48, 34), "ring": (66, 46, 33), "pinky": (57, 40, 28), "twist": 6},
    "Fist": {"thumb": (28, 34, 34), "index": (86, 100, 58), "middle": (88, 102, 58), "ring": (88, 102, 58), "pinky": (88, 98, 56), "twist": 26},
    "Relaxed": {"thumb": (24, 12, 16), "index": (12, 20, 12), "middle": (16, 26, 15), "ring": (20, 30, 17), "pinky": (24, 34, 19), "twist": 14},
    "Reach": {"thumb": (36, 6, 8), "index": (-6, 2, 2), "middle": (-4, 3, 2), "ring": (-2, 4, 3), "pinky": (0, 5, 3), "twist": 30},
    "Hold": {"thumb": (30, 4, 4), "index": (32, 22, 45), "middle": (12, 40, 28), "ring": (4, 38, 27), "pinky": (14, 9, 30), "twist": 34},
    "Point": {"thumb": (26, 30, 26), "index": (2, 4, 2), "middle": (84, 100, 56), "ring": (86, 100, 56), "pinky": (86, 96, 54), "twist": 24},
    "Handle": {"thumb": (34, 24, 22), "index": (63, 55, 39), "middle": (74, 51, 47), "ring": (72, 50, 36), "pinky": (58, 41, 29), "twist": 22},
}
bh.POSES.update(POSE_TABLE)

FP_R = dict(pos=(0.140, -0.152, 0.270), euler=(-10.0, -18.0, 85.0), scale=0.7)
FP_L = dict(pos=(-0.146, -0.160, 0.280), euler=(-6.0, 22.0, -78.0), scale=0.7)
SHOULDER_R = (0.19, -0.32, -0.06)
SHOULDER_L = (-0.19, -0.32, -0.06)


def setup_world(res, samples):
    from rendering import preview
    preview.setup_render(res, samples)
    bpy.context.scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.012, 0.016, 0.03, 1)
    for ob in list(bpy.context.scene.objects):
        if ob.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(ob, do_unlink=True)


def add_light(name, kind, loc, target, energy, color, size=1.0):
    ld = bpy.data.lights.new(name, kind)
    ld.energy = energy
    ld.color = color
    if kind == "AREA":
        ld.size = size
    ob = geo.link(bpy.data.objects.new(name, ld))
    ob.location = V(tuple(loc))
    ob.rotation_euler = (V(tuple(target)) - V(tuple(loc))).to_track_quat("-Z", "Y").to_euler()
    return ob


def studio(c, rad, fwd, up):
    right = _n(np.cross(fwd, up))
    add_light("Key", "SUN", c - fwd * 3 + up * 2.6 - right * 2.0, c, 3.6, (1.0, 0.95, 0.88))
    add_light("Fill", "AREA", c - fwd * rad * 4 + right * rad * 3.5 - up * rad * 0.5, c, 170 * rad * rad, (0.72, 0.82, 1.0), rad * 3)
    add_light("Rim", "AREA", c + fwd * rad * 3 + up * rad * 2.2 + right * rad * 1.2, c, 650 * rad * rad, (0.55, 0.80, 1.0), rad * 2)
    add_light("Kick", "AREA", c + fwd * rad * 2 - up * rad * 1.5 - right * rad * 2.5, c, 260 * rad * rad, (1.0, 0.85, 0.7), rad * 2)


def shoot(pts, fwd, up, res, samples, lens=55.0, pad=1.06, center=None):
    fwd = _n(fwd)
    right = _n(np.cross(fwd, up))
    up2 = np.cross(right, fwd)
    lo, hi = pts.min(0), pts.max(0)
    c = (lo + hi) * 0.5 if center is None else np.asarray(center, float)
    q = pts - c
    aspect = res[0] / res[1]
    fov_h = 2 * math.atan(18.0 / lens)
    fov_v = 2 * math.atan(math.tan(fov_h / 2) / aspect)
    ex = np.abs(q @ right).max()
    ey = np.abs(q @ up2).max()
    back = float((q @ -fwd).max())
    dist = max(ex / math.tan(fov_h / 2), ey / math.tan(fov_v / 2)) * pad + back
    rad = float(np.linalg.norm(hi - lo)) * 0.5
    setup_world(res, samples)
    studio(c, max(rad, 0.06), fwd, up2)
    cd = bpy.data.cameras.new("Cam")
    cd.lens = lens
    cd.clip_start = 0.005
    cam = geo.link(bpy.data.objects.new("Cam", cd))
    m = Matrix((right.tolist(), up2.tolist(), (-fwd).tolist())).transposed()
    cam.matrix_world = Matrix.Translation(V((c - fwd * dist).tolist())) @ m.to_4x4()
    bpy.context.scene.camera = cam
    return bh.render_still(res)


def pts_of(mesh, ymin=None, ymax=None):
    """Posed world points of a hand mesh, filtered by the rest-pose y (along the arm)."""
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    ev = mesh.evaluated_get(dg)
    tmesh = ev.to_mesh()
    co = np.empty(len(tmesh.vertices) * 3)
    tmesh.vertices.foreach_get("co", co)
    ev.to_mesh_clear()
    co = co.reshape(-1, 3)
    rest = get_co(mesh.data)
    keep = np.ones(len(co), bool)
    if ymin is not None:
        keep &= rest[:, 1] > ymin
    if ymax is not None:
        keep &= rest[:, 1] < ymax
    mw = np.array(mesh.matrix_world)
    return co[keep] @ mw[:3, :3].T + mw[:3, 3]


def place(arm, rot_deg=(0, 0, 0), loc=(0, 0, 0)):
    from mathutils import Euler
    arm.matrix_world = Matrix.Translation(V(loc)) @ Euler([math.radians(a) for a in rot_deg], "XYZ").to_matrix().to_4x4()
    bpy.context.view_layer.update()


def reset(hands):
    for side, (mesh, arm) in hands.items():
        arm.matrix_world = Matrix.Identity(4)
        bh.set_pose(arm, "Open", side, B_GLOBAL[0])
        bh.reset_forearm(arm, side)
    bpy.context.view_layer.update()


B_GLOBAL = [None]


def render_all(hands, B, o, which):
    s = 28 if o.get("fast") else 64
    mR, aR = hands[1]
    mL, aL = hands[-1]
    for side, (mesh, arm) in hands.items():
        bh.apply_materials([mesh])
    path = lambda name: os.path.join(RENDERS, "Gloves_v2_%s.jpg" % name)   # noqa: E731

    def want(k):
        return which is None or k in which
    if want("leftright"):
        reset(hands)
        for side, (mesh, arm) in hands.items():
            bh.set_pose(arm, "Relaxed", side, B)
        place(aR, (0, 0, 0), (0, 0, -0.105))
        place(aL, (0, 180, 0), (0, 0, 0.105))
        bh.show_only([mR, mL])
        pts = np.vstack([pts_of(mR, -0.13), pts_of(mL, -0.13)])
        img = shoot(pts, (-1, 0.0, 0.0), (0, 1, 0), (1600, 1000), s, lens=60)
        bh.save_sheet([[img]], path("LeftRight"))
    if want("palms"):
        reset(hands)
        for side, (mesh, arm) in hands.items():
            bh.set_pose(arm, "Relaxed", side, B)
        place(aR, (0, 180, 0), (0, 0, -0.105))
        place(aL, (0, 0, 0), (0, 0, 0.105))
        bh.show_only([mR, mL])
        pts = np.vstack([pts_of(mR, -0.13), pts_of(mL, -0.13)])
        img = shoot(pts, (-1, 0.0, 0.0), (0, 1, 0), (1600, 1000), s, lens=60)
        bh.save_sheet([[img]], path("Palms"))
    if want("back"):
        reset(hands)
        bh.show_only([mR])
        frames = []
        for fwd, up in (((-0.85, 0.30, -0.42), (0, 1, 0)), ((-0.55, 0.25, -0.80), (0.3, 1, 0)), ((-0.62, 0.35, 0.70), (0.3, 1, 0))):
            pts = pts_of(mR, -0.10)
            frames.append(shoot(pts, fwd, up, (720, 720), s))
        bh.save_sheet([frames], path("Back"))
    if want("fingers"):
        reset(hands)
        bh.show_only([mR])
        frames = []
        pts = pts_of(mR, 0.060)
        frames.append(shoot(pts, (-0.80, -0.30, -0.52), (0, 1, 0), (900, 720), s, lens=70))
        bh.set_pose(aR, "Fist", 1, B)
        pts = pts_of(mR, 0.040)
        frames.append(shoot(pts, (-0.75, -0.45, -0.48), (0, 1, 0), (900, 720), s, lens=70))
        bh.save_sheet([frames], path("Fingers_Closeup"))
    if want("cuff"):
        reset(hands)
        frames = []
        bh.show_only([mR])
        pts = pts_of(mR, -0.10, 0.03)
        frames.append(shoot(pts, (-0.70, 0.35, -0.62), (0, 1, 0), (720, 720), s, lens=70))
        frames.append(shoot(pts, (0.75, 0.30, 0.59), (0, 1, 0), (720, 720), s, lens=70))
        bh.show_only([mL])
        pts = pts_of(mL, -0.10, 0.03)
        frames.append(shoot(pts, (0.70, 0.35, -0.62), (0, 1, 0), (720, 720), s, lens=70))
        bh.save_sheet([frames], path("Cuff_Closeup"))
    if want("computer"):
        reset(hands)
        bh.show_only([mL])
        c, n, up = screen_bone_data(-1)
        pts = pts_of(mL, -0.095, -0.025)
        f1 = shoot(pts, -n, up, (900, 720), s, lens=80, center=c)
        f2 = shoot(pts, -_n(n + np.array([0.0, -0.5, 0.0]) + np.cross(up, n) * 0.6), up, (900, 720), s, lens=70)
        bh.save_sheet([[f1, f2]], path("WristComputer"))
    if want("poses"):
        rows = []
        for pose in ("Relaxed", "MagnetGrip", "CutterGrip", "Fist", "Reach", "Point"):
            reset(hands)
            bh.set_pose(aR, pose, 1, B)
            bh.set_pose(aL, pose, -1, B)
            fr = []
            bh.show_only([mR])
            pts = pts_of(mR, -0.06)
            fr.append(shoot(pts, (-0.80, 0.35, -0.48), (0, 1, 0), (520, 440), max(20, s // 2)))
            fr.append(shoot(pts, (0.70, 0.15, -0.70), (0, 1, 0), (520, 440), max(20, s // 2)))
            bh.show_only([mL])
            pts = pts_of(mL, -0.06)
            fr.append(shoot(pts, (0.80, 0.35, -0.48), (0, 1, 0), (520, 440), max(20, s // 2)))
            rows.append(fr)
        bh.save_sheet(rows, path("Poses"))
    if want("fp"):
        reset(hands)
        render_fp(hands, B, path("FirstPerson"), s)
    reset(hands)


def aim(arm, side, shoulder_u):
    s = V((shoulder_u[0], shoulder_u[2], shoulder_u[1]))
    bh.aim_forearm(arm, side, s - arm.matrix_world.translation)


def render_fp(hands, B, out, samples):
    from rendering import preview
    mR, aR = hands[1]
    mL, aL = hands[-1]
    bh.set_pose(aR, "Relaxed", 1, B)
    bh.set_pose(aL, "Relaxed", -1, B)
    bh.place_hand_fp(aR, 1, FP_R)
    bh.place_hand_fp(aL, -1, FP_L)
    aim(aR, 1, SHOULDER_R)
    aim(aL, -1, SHOULDER_L)
    preview.setup_render((1600, 900), samples)
    bpy.context.scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.010, 0.014, 0.030, 1)
    for ob in list(bpy.context.scene.objects):
        if ob.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(ob, do_unlink=True)
    bh.fp_lights()
    bh.fp_camera((1600, 900))
    bh.show_only([mR, mL])
    img = bh.render_still((1600, 900))
    preview._save_jpeg(img, out)
    log("render ->", out)


# =====================================================================================
# Clay preview
# =====================================================================================

def clay(G, specs, d):
    os.makedirs(d, exist_ok=True)
    gl = bh.glove_hi(G, 0.0006)
    pl = build_plates_hi(G, specs, 0.00035)
    objs = [gl] + pl
    bh.clay_render(objs, os.path.join(d, "clay_a.jpg"), ((270, 15), (90, 25), (180, 70)), center=(0, 0.075, 0.01), radius=0.12)
    bh.clay_render(objs, os.path.join(d, "clay_b.jpg"), ((115, 35), (60, 10), (0, 5)), center=(0, 0.08, 0.01), radius=0.10)
    bh.clay_render(objs, os.path.join(d, "clay_c.jpg"), ((100, 40), (60, 60), (140, 30)), center=(0.0, 0.125, 0.0), radius=0.045)


# =====================================================================================
# Main
# =====================================================================================

def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    o = {"render": "--no-render" not in argv, "bake": "--no-bake" not in argv, "clay": None, "tex": 2048,
         "fast": "--fast" in argv, "renders": None}
    if "--clay" in argv:
        o["clay"] = argv[argv.index("--clay") + 1]
    if "--tex-size" in argv:
        o["tex"] = int(argv[argv.index("--tex-size") + 1])
    if "--renders" in argv:
        o["renders"] = set(argv[argv.index("--renders") + 1].split(","))
    return o


def to_unity(v):
    return (float(v[0]), float(v[2]), float(v[1]))


def main():
    t_start = time.time()
    o = parse_args()
    geo.reset_scene()
    B = bh.skeleton()
    B_GLOBAL[0] = B
    G = GloveV2(B)
    specs = plate_specs(B)
    if o["clay"]:
        clay(G, specs, o["clay"])
        return
    bh.rig_dump(B)
    mesh, hi, info = build_all(G, B, specs, o)
    if o["bake"]:
        info.update(bake_and_paint(mesh, hi, G, specs, o))
        geo.delete(hi)
        unexplode(mesh)
    Wt = compute_weights(mesh, G)
    bh.write_groups(mesh, Wt, "_R")
    hands = {}
    report = []
    for side in (1, -1):
        label = "Right" if side > 0 else "Left"
        m = make_hand(mesh, side)
        arm = finish_hand(m, B, side)
        pth = bh.export_fbx(arm, m, os.path.join(OUT, "Gear_Hand%s.fbx" % label))
        hands[side] = (m, arm)
        report.append("%s: %s tris=%d verts=%d" % (label, os.path.relpath(pth, ROOT), bh.tri_count(m), len(m.data.vertices)))
    geo.delete(mesh)
    c, n, up = screen_bone_data(-1)
    report.append("wrist_screen_L (Unity hand-root space, LEFT): head %s tail %s normal %s up %s" % (
        tuple(round(x, 4) for x in to_unity(c)), tuple(round(x, 4) for x in to_unity(c + up * 0.02)),
        tuple(round(x, 3) for x in to_unity(n)), tuple(round(x, 3) for x in to_unity(up))))
    for k, v in info.items():
        report.append("%s = %s" % (k, v))
    for line in report:
        log(line)
    verify_fbx(hands)
    if o["render"]:
        render_all(hands, B, o, o["renders"])
    log("FP right %s / left %s" % (FP_R, FP_L))
    log("total %.0fs" % (time.time() - t_start))


if __name__ == "__main__":
    main()
    sys.stdout.flush()
