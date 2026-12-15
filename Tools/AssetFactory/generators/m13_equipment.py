"""
M13 industrial equipment: hand tools (winch, gravity collector, net launcher, shredder) with their projectiles,
towable cargo container, portable compactor, magnetic beacon, hauler and dismantler drones, orbital recycling
station (+ its rotating ring) and the industrial salvage vessel.

Conventions (see core/geo.py): Blender (x, y, z) = Unity (x, z, y). Hand tools share the A4 tool convention
(origin = grip centre, forward = Blender +Y = Unity +Z, up = +Z, pistol grip tilt -14 deg, trigger at
(0, 0.05, 0.032), same grip / trigger guard / hose as Tool_Magnet), so the first-person hands hold them unchanged.
Tier variants V0..V2 are visual only (V2 = yellow accent, darker chassis, extra light), like the magnet/cutter.

Every anchor the game needs is a module constant (Blender coordinates) and is printed in Unity coordinates in the
family notes (art_manifest.json) - the notes and the geometry come from the same numbers.
"""
import math
import random

from mathutils import Euler, Vector

from core import geo
from core.registry import family
from generators import common as C


# =====================================================================================
# helpers
# =====================================================================================

def U(p):
    """Blender (x, y, z) -> Unity (x, y, z) tuple."""
    return (p[0], p[2], p[1])


def uf(p, nd=3):
    """Unity-coordinate string of a Blender point."""
    q = U(p)
    f = "%%.%df" % nd
    return "(" + ", ".join(f % (c + 0.0) for c in q) + ")"


def rod(p0, p1, r, mat, sides=12, bevel=0.0, seg=1, name="rod"):
    a, b = Vector(p0), Vector(p1)
    return geo.cyl(r, (b - a).length, (a + b) * 0.5, C.rot_to(b - a), mat, sides=sides, bevel=bevel, seg=seg, name=name)


def plank(p0, p1, w, h, mat, normal=(0, 0, 1), bevel=0.0, seg=1, name="plank"):
    """Box from p0 to p1 (length along the segment), cross-section w x h with its h side along `normal`."""
    a, b = Vector(p0), Vector(p1)
    d = (b - a)
    n = Vector(normal)
    n = (n - d.normalized() * n.dot(d.normalized())).normalized()
    return geo.box((w, d.length, h), (a + b) * 0.5, C.orient_to(n, d), mat, bevel=bevel, seg=seg, name=name)


def cyl_ax(center, axis, r, depth, mat, sides=24, bevel=0.0, seg=1, name="cyl", r2=None):
    return geo.cyl(r, depth, center, C.rot_to(axis), mat, sides=sides, bevel=bevel, seg=seg, name=name, r2=r2)


def torus_ax(center, axis, R, r, mat, sides=32, ring_sides=8, name="torus"):
    return geo.torus(R, r, center, C.rot_to(axis), mat, sides=sides, ring_sides=ring_sides, name=name)


def ring_ax(center, axis, r_out, r_in, depth, mat, sides=32, bevel=0.0, seg=1, name="ring"):
    return geo.ring(r_out, r_in, depth, center, C.rot_to(axis), mat, sides=sides, bevel=bevel, seg=seg, name=name)


def move(parts, loc=(0, 0, 0), rot=(0, 0, 0)):
    for p in parts:
        if rot != (0, 0, 0):
            geo.transform(p, rot=rot)
        if loc != (0, 0, 0):
            geo.transform(p, loc=loc)
    return parts


def gauge(center, normal, r, glow="emissive_cyan", face="screen_cyan", body="paint_charcoal", up=(0, 0, 1), needle=40.0,
          ticks=True, name="gauge"):
    """Round dial: charcoal can, screen face, emissive ring, tick dots, orange needle, chrome hub."""
    n = Vector(normal).normalized()
    c = Vector(center)
    rot = C.orient_to(n, up)
    m = Euler([math.radians(a) for a in rot], "XYZ").to_matrix()
    ax, ay = m.col[0], m.col[1]
    d = r * 0.5
    P = [geo.cyl(r * 1.24, d, c - n * d * 0.5, rot, body, sides=28, bevel=d * 0.28, seg=2, name=name + "_body"),
         geo.cyl(r * 0.92, 0.002, c + n * 0.0006, rot, face, sides=28, name=name + "_face"),
         geo.torus(r * 1.04, r * 0.08, c + n * 0.001, rot, glow, sides=28, ring_sides=6, name=name + "_ring")]
    if ticks:
        for k in range(7):
            t = math.radians(-120 + 40 * k)
            p = c + n * 0.0016 + (ax * math.sin(t) + ay * math.cos(t)) * r * 0.78
            P.append(geo.cyl(r * 0.055, 0.0015, p, rot, "emissive_white" if k < 5 else "emissive_red", sides=8, name=name + "_tick"))
    a = math.radians(needle)
    tip = c + n * 0.0026 + (ax * math.sin(a) + ay * math.cos(a)) * r * 0.70
    P.append(geo.sweep([c + n * 0.0026, tip], max(0.0012, r * 0.045), "paint_orange", sides=6, smooth=0, name=name + "_needle"))
    P.append(geo.cyl(r * 0.13, 0.004, c + n * 0.0028, rot, "chrome", sides=12, name=name + "_hub"))
    return P


def tool_handle(P, accent, chassis, body_bottom, tilt=-14.0, hose=True):
    """The magnet's pistol grip, grip cap, trigger, guard, trigger housing and supply hose (identical placement)."""
    P.append(C.pistol_grip(0.13, 0.042, 0.06, tilt, (0, 0, -0.005), "rubber_grip", chassis, name="grip"))
    P.append(geo.box((0.048, 0.07, 0.016), (0, -0.017, -0.073), (tilt, 0, 0), accent, bevel=0.006, seg=2, name="grip_cap"))
    P.append(C.trigger(0.05, 0.032, -10.0, accent, 0.012))
    P.append(C.trigger_guard((0, 0.034, body_bottom - 0.004), 0.094, (0, 0.036, -0.022), 0.0055, chassis))
    frame = geo.prism([(-0.05, -0.025), (-0.035, -0.045), (0.02, -0.045), (0.03, -0.02), (0.085, -0.012), (0.085, 0.0),
                       (-0.045, 0.0)], 0.036, (0, 0, 0), mat=chassis, plane="YZ", bevel=0.005, seg=2, name="trigger_housing")
    geo.transform(frame, loc=(0, 0.0, body_bottom + 0.02))
    P.append(frame)
    if hose:
        pts = [(0, -0.02, -0.08), (0, -0.03, -0.15), (0.01, -0.08, -0.23), (0.03, -0.17, -0.29)]
        P.append(geo.cyl(0.019, 0.022, (0, -0.021, -0.086), (-8, 0, 0), "dark_metal", sides=16, bevel=0.003, seg=1, name="hose_collar"))
        P.extend(C.hose_with_rings(pts, 0.0135, "rubber", "dark_metal", 4, (1, 2)))


def tier_mats(v):
    accent = ["paint_orange", "paint_orange", "paint_yellow"][v]
    chassis = "paint_charcoal" if v < 2 else "dark_metal"
    return accent, chassis


def star(cy, cz, r_out, r_in, teeth, phase=0.0, hook=0.0):
    pts = []
    for i in range(teeth * 2):
        a = math.pi * i / teeth + phase
        r = r_out if i % 2 == 0 else r_in
        a2 = a + (hook if i % 2 == 0 else 0.0)
        pts.append((cy + math.cos(a2) * r, cz + math.sin(a2) * r))
    return pts


def circle(cx, cy, r, n=24):
    return [(cx + math.cos(2 * math.pi * k / n) * r, cy + math.sin(2 * math.pi * k / n) * r) for k in range(n)]


# =====================================================================================
# 1-2. Grappling winch + harpoon head
# =====================================================================================

WINCH_YB = 0.08
HEAD_LEN = 0.25                                  # eye centre -> tip
HEAD_HINGE_Y, HEAD_HINGE_R = 0.166, 0.019        # prong hinges (head local)
WINCH_HEAD_EYE = (0.0, 0.125, WINCH_YB)          # seated head's cable eye (tool local, Blender)
WINCH_TIP = (0.0, WINCH_HEAD_EYE[1] + HEAD_LEN, WINCH_YB)
WINCH_DRUM = (0.0, -0.070, WINCH_YB + 0.080)     # drum axle centre (axis = X)


def harpoon_head(open_deg, accent="paint_orange", glow="emissive_cyan", body_mat=None):
    """Grapnel head, eye at the origin, pointing +Y, 0.25 m to the tip. open_deg = prong swing-out angle."""
    P = []
    P.append(geo.torus(0.0125, 0.0042, (0, 0, 0), (0, 90, 0), "steel", sides=20, ring_sides=8, name="eye"))
    P.append(C.lathe_y([(0.0058, 0.008), (0.0058, 0.032)], 0.0, "chrome", "eye_shank", sides=12, close_start=False,
                       close_end=False))
    body = [(0.0, 0.026), (0.010, 0.026), (0.0150, 0.031), (0.0160, 0.058), (0.0186, 0.064), (0.0186, 0.140),
            (0.0165, 0.148), (0.0, 0.148)]
    P.append(C.lathe_y(body, 0.0, body_mat or accent, "head_body", sides=24, bevel=0.0012, seg=1))
    P.append(C.ring_y(0.094, 0.0, 0.0194, 0.0170, 0.012, "paint_charcoal", sides=24, name="head_band"))
    P.append(C.torus_y(0.094, 0.0, 0.0195, 0.0021, glow, sides=24, ring_sides=6, name="head_glow"))
    for y in (0.070, 0.118, 0.132):
        P.append(C.ring_y(y, 0.0, 0.0190, 0.0170, 0.003, "dark_metal", sides=24, name="head_groove"))
    for k in range(3):  # flats with bolts on the rear body
        a = 60 + 120 * k
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        P.append(geo.cyl(0.0026, 0.002, d * 0.0187 + Vector((0, 0.108, 0)), C.rot_to(d), "steel", sides=6, name="head_bolt"))
    hub = [(0.0, 0.146), (0.0210, 0.148), (0.0222, 0.156), (0.0222, 0.176), (0.0175, 0.184), (0.0, 0.184)]
    P.append(C.lathe_y(hub, 0.0, "dark_metal", "prong_hub", sides=24, bevel=0.0012, seg=1))
    tip = [(0.0170, 0.183), (0.0150, 0.198), (0.0100, 0.224), (0.0040, 0.244), (0.0, HEAD_LEN)]
    P.append(C.lathe_y(tip, 0.0, "chrome", "penetrator", sides=24))
    P.append(C.torus_y(0.186, 0.0, 0.0158, 0.0016, glow, sides=24, ring_sides=6, name="tip_glow"))
    th = math.radians(open_deg)
    base = [(0.008, -0.007), (-0.094, -0.005), (-0.106, 0.002), (-0.093, 0.026), (-0.084, 0.015), (-0.050, 0.013),
            (-0.010, 0.014), (0.009, 0.007)]
    pts = []
    for dy, dr in base:
        pts.append((HEAD_HINGE_Y + dy * math.cos(th) + dr * math.sin(th), HEAD_HINGE_R - dy * math.sin(th) + dr * math.cos(th)))
    for k in range(4):
        a = 45 + 90 * k
        pr = geo.prism(pts, 0.0105, (0, 0, 0), mat="steel", plane="YZ", bevel=0.0018, seg=1, name="prong")
        geo.transform(pr, rot=(0, a, 0))
        P.append(pr)
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        tan = Vector((math.cos(math.radians(a)), 0, -math.sin(math.radians(a))))
        P.append(geo.cyl(0.0045, 0.017, d * HEAD_HINGE_R + Vector((0, HEAD_HINGE_Y, 0)), C.rot_to(tan), "chrome", sides=10,
                         name="prong_pin"))
        # orange claw tip cap on the barb
        bt = Vector((0, -0.093, 0.026))
        by = HEAD_HINGE_Y + bt.y * math.cos(th) + bt.z * math.sin(th)
        br = HEAD_HINGE_R - bt.y * math.sin(th) + bt.z * math.cos(th)
        P.append(geo.sphere(0.0042, d * br + Vector((0, by, 0)), mat=accent, seg_u=10, seg_v=6, name="barb_cap"))
    return P


@family("Tool_WinchHead", "Tools", "tool:winch_head", variants=1, budget=(800, 8000), pivot=None, lods=(1.0, 0.5),
        views=((60, 18), (250, 25)), render_res=(640, 420),
        notes="Harpoon/grapnel head fired by Tool_Winch. Origin = cable eye centre, points +Unity Z; tip at Unity (0, 0, %.3f). "
              "Prongs deployed 38 deg (the head seated in Tool_Winch has them folded to 14 deg). Overall length 0.267 m "
              "(eye ring back edge z -0.017 to tip)." % HEAD_LEN)
def winch_head(v, seed):
    return geo.join(harpoon_head(38.0), "winch_head")


@family("Tool_Winch", "Tools", "tool:winch", variants=3, budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((60, 12), (300, 22), (180, 10)), render_res=(640, 520),
        notes="Grappling winch, tool convention (grip origin). Emitter = harpoon tip at Unity %s. Seated harpoon head "
              "(same mesh as Tool_WinchHead but prongs folded 14 deg) has its cable eye at Unity %s, pointing +Z: hide it and "
              "spawn Tool_WinchHead there on fire. Drum axle (axis Unity X) at %s. V0..V2 visual tiers."
              % (uf(WINCH_TIP), uf(WINCH_HEAD_EYE), uf(WINCH_DRUM)))
def winch(v, seed):
    P = []
    yb = WINCH_YB
    accent, chassis = tier_mats(v)
    glow = "emissive_cyan"

    # ---------------- housing (outline in YZ, extruded along X) + chassis + side armour
    outline = [(-0.200, yb - 0.036), (-0.200, yb + 0.022), (-0.188, yb + 0.034), (0.020, yb + 0.034), (0.052, yb + 0.014),
               (0.052, yb - 0.026), (0.040, yb - 0.038), (-0.188, yb - 0.038)]
    P.append(geo.prism(outline, 0.078, (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.008, seg=3, name="housing"))
    P.append(geo.box((0.084, 0.200, 0.018), (0, -0.092, yb - 0.040), mat=chassis, bevel=0.006, seg=2, name="chassis"))
    P.append(geo.box((0.080, 0.005, 0.074), (0, -0.140, yb - 0.002), mat="paint_charcoal", bevel=0.0015, name="seam"))
    for sx in (-1, 1):
        arm = geo.prism([(-0.192, yb - 0.028), (-0.192, yb + 0.024), (-0.150, yb + 0.024), (-0.128, yb + 0.004),
                         (-0.128, yb - 0.028)], 0.006, (sx * 0.0405, 0, 0), mat=accent, plane="YZ", bevel=0.0022, seg=2,
                        name="side_armor")
        P.append(arm)
        P.append(geo.box((0.004, 0.064, 0.026), (sx * 0.0400, -0.050, yb - 0.008), mat="vent_grille", bevel=0.001, name="vent"))
        P += C.bolt_row((sx * 0.0435, -0.185, yb - 0.020), (sx * 0.0435, -0.135, yb - 0.020), 2, 0.0032, (0, 90 * sx, 0))
        P.append(geo.box((0.003, 0.046, 0.005), (sx * 0.0425, -0.100, yb + 0.022), mat=glow if v else "plastic_dark",
                         bevel=0.001, name="side_led"))
        if v >= 1:  # battery cells along the lower flanks
            P.append(geo.cyl(0.010, 0.080, (sx * 0.044, -0.080, yb - 0.038), (90, 0, 0), "paint_blue", sides=16, bevel=0.003,
                             seg=1, name="cell"))
            P.append(geo.cyl(0.0105, 0.006, (sx * 0.044, -0.080, yb - 0.038), (90, 0, 0), glow, sides=16, name="cell_glow"))
        if v == 2:
            P.append(geo.box((0.004, 0.11, 0.005), (sx * 0.0420, -0.060, yb - 0.030), mat=glow, bevel=0.0015, name="t3_strip"))

    # ---------------- cable drum with visible windings, flanges, frame plates, axle caps
    dy, dz = WINCH_DRUM[1], WINCH_DRUM[2]
    P.append(geo.cyl(0.033, 0.072, (0, dy, dz), (0, 90, 0), "dark_metal", sides=32, name="drum_core"))
    for sx in (-1, 1):
        P.append(geo.cyl(0.054, 0.006, (sx * 0.039, dy, dz), (0, 90, 0), accent, sides=40, bevel=0.0015, seg=1, name="drum_flange"))
        P.append(geo.torus(0.050, 0.0016, (sx * 0.0425, dy, dz), (0, 90, 0), "paint_charcoal", sides=36, ring_sides=4,
                           name="flange_rim"))
        for k in range(6):
            a = 2 * math.pi * k / 6
            P.append(geo.cyl(0.0034, 0.003, (sx * 0.0430, dy + math.cos(a) * 0.026, dz + math.sin(a) * 0.026), (0, 90, 0),
                             "steel", sides=6, name="flange_bolt"))

    def helix(r, x0, x1, pitch, cr, phase):
        turns = (x1 - x0) / pitch
        steps = int(turns * 20)
        pts = []
        for i in range(steps + 1):
            t = i / steps
            a = phase + 2 * math.pi * turns * t
            pts.append((x0 + (x1 - x0) * t, dy + r * math.cos(a), dz + r * math.sin(a)))
        return geo.sweep(pts, cr, "steel", sides=6, smooth=0, name="cable_wind")
    P.append(helix(0.0378, -0.0335, 0.0335, 0.0086, 0.0043, 0.0))
    P.append(helix(0.0462, -0.0335, [0.012, 0.020, 0.028][v], 0.0086, 0.0043, 1.2))
    # frame side plates holding the axle
    plate = [(-0.134, yb + 0.030), (-0.006, yb + 0.030), (-0.046, yb + 0.096), (-0.094, yb + 0.096)]
    for sx in (-1, 1):
        P.append(geo.prism(plate, 0.008, (sx * 0.0505, 0, 0), mat="paint_white", plane="YZ", bevel=0.003, seg=2, name="drum_plate"))
        P.append(geo.cyl(0.017, 0.010, (sx * 0.057, dy, dz), (0, 90, 0), "chrome", sides=20, bevel=0.002, seg=1, name="axle_cap"))
        P.append(geo.box((0.004, 0.060, 0.010), (sx * 0.0555, -0.070, yb + 0.042), mat=accent, bevel=0.0015, name="plate_stripe"))
        P.append(geo.cyl(0.0035, 0.003, (sx * 0.0555, -0.115, yb + 0.040), (0, 90, 0), "steel", sides=6, name="plate_bolt"))
        P.append(geo.cyl(0.0035, 0.003, (sx * 0.0555, -0.025, yb + 0.040), (0, 90, 0), "steel", sides=6, name="plate_bolt"))
    # motor on the left (-X), coaxial with the drum: finned can, white end cap with cyan status ring
    mx0, mx1 = -0.058, -0.112
    P.append(geo.box((0.012, 0.040, 0.040), (-0.058, dy, dz), mat="dark_metal", bevel=0.004, seg=1, name="gearbox"))
    P.append(geo.cyl(0.031, mx0 - mx1, (0.5 * (mx0 + mx1), dy, dz), (0, 90, 0), chassis, sides=28, bevel=0.003, seg=1,
                     name="motor"))
    for k in range(5):
        x = mx0 - 0.007 - k * 0.0085
        P.append(geo.ring(0.0355, 0.030, 0.0035, (x, dy, dz), (0, 90, 0), "aluminum", sides=28, name="motor_fin"))
    cap = [(0.0, -0.112), (0.030, -0.112), (0.032, -0.116), (0.028, -0.124), (0.0, -0.126)]
    P.append(geo.lathe(cap, (0, dy, dz), (0, 90, 0), "paint_white", 28, "motor_cap"))
    P.append(geo.torus(0.021, 0.0028, (-0.1255, dy, dz), (0, 90, 0), glow, sides=28, ring_sides=6, name="motor_glow"))
    P.append(geo.cyl(0.008, 0.006, (-0.127, dy, dz), (0, 90, 0), "chrome", sides=14, name="motor_hub"))
    P += C.hose_with_rings([(-0.090, dy + 0.020, dz - 0.024), (-0.080, dy + 0.050, dz - 0.050), (-0.045, -0.005, yb + 0.010),
                            (-0.040, 0.010, yb)], 0.0042, "rubber", "dark_metal", 2, (1, 2))
    # brake disc + caliper on the right (+X)
    P.append(geo.cyl(0.030, 0.007, (0.0625, dy, dz), (0, 90, 0), accent, sides=28, bevel=0.0015, seg=1, name="brake_disc"))
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.3
        P.append(geo.cyl(0.0032, 0.003, (0.0665, dy + math.cos(a) * 0.020, dz + math.sin(a) * 0.020), (0, 90, 0), "steel",
                         sides=6, name="disc_bolt"))
    P.append(geo.box((0.016, 0.022, 0.018), (0.0625, dy - 0.020, dz + 0.024), (35, 0, 0), "paint_charcoal", bevel=0.004,
                     name="caliper"))

    # ---------------- tension gauge (rear top, tilted towards the player) + status LEDs
    P.append(geo.box((0.052, 0.046, 0.016), (0, -0.160, yb + 0.040), (33.4, 0, 0), chassis, bevel=0.005, seg=2, name="gauge_mount"))
    P += gauge((0, -0.163, yb + 0.050), (0, -0.55, 0.835), 0.019, glow, needle=[30, 55, 75][v], name="tension")
    for k in range(3):
        P.append(geo.box((0.006, 0.006, 0.003), (-0.012 + 0.012 * k, -0.120, yb + 0.0355),
                         mat=(glow if k <= v else "plastic_dark"), bevel=0.001, name="led"))

    # ---------------- fairlead: guide rollers in front of the drum + the cable run into the tube
    for sx in (-1, 1):
        P.append(geo.box((0.008, 0.030, 0.054), (sx * 0.024, 0.014, yb + 0.060), mat="paint_charcoal", bevel=0.002, name="lead_cheek"))
        P.append(geo.cyl(0.0058, 0.032, (sx * 0.0115, 0.014, yb + 0.058), (0, 0, 0), "chrome", sides=12, name="v_roller"))
    for z in (yb + 0.044, yb + 0.072):
        P.append(geo.cyl(0.0072, 0.040, (0, 0.014, z), (0, 90, 0), "steel", sides=14, name="h_roller"))
    P.append(geo.box((0.056, 0.030, 0.006), (0, 0.014, yb + 0.090), mat=accent, bevel=0.002, name="lead_cap"))
    cable = [(0.0, dy + 0.037, dz - 0.029), (0.0, -0.010, yb + 0.058), (0.0, 0.014, yb + 0.058), (0.0, 0.045, yb + 0.044),
             (0.0, 0.070, yb + 0.026)]
    P.append(geo.sweep(cable, 0.0042, "steel", sides=8, smooth=4, name="cable_run"))

    # ---------------- launch tube, muzzle collar with prong slots, gas cartridge, seated harpoon head
    tube = [(0.0, 0.040), (0.030, 0.040), (0.036, 0.047), (0.036, 0.232)]
    P.append(C.lathe_y(tube, yb, "paint_white", "tube", sides=36, close_end=False))
    collar = [(0.0355, 0.228), (0.0420, 0.234), (0.0432, 0.262), (0.0405, 0.271), (0.0300, 0.273)]
    P.append(C.lathe_y(collar, yb, accent, "muzzle", sides=36, close_start=False, close_end=False, bevel=0.001, seg=1))
    P.append(C.lathe_y([(0.0300, 0.273), (0.0290, 0.268), (0.0290, 0.150)], yb, "dark_metal", "bore", sides=36,
                       close_start=False, close_end=False, flip=True))
    P.append(geo.cyl(0.0292, 0.006, (0, 0.152, yb), (90, 0, 0), "dark_metal", sides=24, name="bore_end"))
    P.append(C.torus_y(0.222, yb, 0.0372, 0.0030, glow, sides=36, ring_sides=6, name="ready_ring"))
    if v >= 1:
        P.append(C.torus_y(0.212, yb, 0.0372, 0.0024, glow, sides=36, ring_sides=6, name="ready_ring2"))
    for k in range(4):
        a = 45 + 90 * k
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        P.append(geo.box((0.012, 0.030, 0.004), d * 0.0420 + Vector((0, 0.257, yb)), (0, a, 0), "paint_charcoal", bevel=0.001,
                         name="prong_slot"))
    for y in (0.090, 0.180):
        P.append(C.ring_y(y, yb, 0.0385, 0.035, 0.008, "paint_charcoal", sides=36, name="tube_band", bevel=0.0012, seg=1))
    P.append(geo.box((0.012, 0.060, 0.006), (0, 0.078, yb + 0.034), mat="plastic_dark", bevel=0.0015, name="cable_slot"))
    # under-barrel gas cartridge on a charcoal rail
    P.append(geo.box((0.030, 0.150, 0.018), (0, 0.118, yb - 0.036), mat=chassis, bevel=0.005, seg=2, name="tube_rail"))
    P.append(geo.cyl(0.0135, 0.110, (0, 0.140, yb - 0.054), (90, 0, 0), "paint_blue" if v < 2 else "anodized_blue", sides=20,
                     bevel=0.004, seg=1, name="gas_cart"))
    for y in (0.085, 0.195):
        P.append(geo.cyl(0.0145, 0.008, (0, y, yb - 0.054), (90, 0, 0), "steel", sides=20, bevel=0.0015, seg=1, name="cart_cap"))
    P.append(geo.box((0.022, 0.018, 0.016), (0, 0.072, yb - 0.054), mat="dark_metal", bevel=0.003, name="regulator"))
    P.append(geo.cyl(0.004, 0.003, (0.011, 0.072, yb - 0.054), (0, 90, 0), glow, sides=10, name="reg_led"))
    head = harpoon_head(14.0, accent)
    P += move(head, loc=WINCH_HEAD_EYE)

    tool_handle(P, accent, chassis, yb - 0.038)
    return geo.join(P, "winch")


# =====================================================================================
# 3. Directional gravity collector
# =====================================================================================

GRAV_YB = 0.085
GRAV_MOUTH = (0.0, 0.252, GRAV_YB)
GRAV_MOUTH_R = 0.121
GRAV_CHAMBER = (0.0, 0.080, GRAV_YB)


@family("Tool_GravityCollector", "Tools", "tool:gravity", variants=3, budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((60, 12), (300, 22), (180, 10)), render_res=(640, 520),
        notes="Directional gravity field projector, tool convention. Emitter = centre of the intake mouth (lip plane) at "
              "Unity %s, mouth inner radius %.3f, axis +Z. Receiver chamber (glass, debris enters here) centre %s."
              % (uf(GRAV_MOUTH), GRAV_MOUTH_R, uf(GRAV_CHAMBER)))
def gravity_collector(v, seed):
    P = []
    yb = GRAV_YB
    accent, chassis = tier_mats(v)
    glow = "emissive_cyan"
    # ---------------- octagonal rear body (flat top), rear eye, waist band, top spine with screen
    body = [(0.0, -0.205), (0.036, -0.205), (0.050, -0.197), (0.0565, -0.183), (0.0565, -0.118), (0.0535, -0.112),
            (0.0535, -0.092), (0.0565, -0.086), (0.0565, 0.034), (0.050, 0.042), (0.0, 0.042)]
    P.append(geo.lathe(body, (0, 0, yb), (-90, 0, 0), "paint_white", 8, "body", arc_start=22.5, bevel=0.003, seg=2))
    P.append(geo.lathe([(0.0545, -0.116), (0.0585, -0.112), (0.0585, -0.092), (0.0545, -0.088)], (0, 0, yb), (-90, 0, 0),
                       "paint_charcoal", 8, "waist", arc_start=22.5, close_start=False, close_end=False))
    P.append(geo.lathe([(0.0590, -0.106), (0.0590, -0.098)], (0, 0, yb), (-90, 0, 0), glow, 8, "waist_glow", arc_start=22.5,
                       close_start=False, close_end=False))
    P.append(C.ring_y(-0.2065, yb, 0.0330, 0.0230, 0.006, "paint_charcoal", sides=32, name="eye_rim", bevel=0.001, seg=1))
    P.append(C.torus_y(-0.2075, yb, 0.0275, 0.0038, glow, sides=32, ring_sides=8, name="eye_glow"))
    P.append(C.lathe_y([(0.0, -0.2095), (0.0230, -0.2095), (0.0230, -0.200)], yb, "plastic_dark", "eye_disc", sides=28,
                       close_start=False, close_end=False))
    P.append(C.lathe_y([(0.0, -0.2125), (0.007, -0.2125), (0.011, -0.209), (0.011, -0.204)], yb, "chrome", "eye_hub", sides=18,
                       close_start=False, close_end=False))
    spine = geo.prism(geo.rounded_rect(0.19, 0.024, 0.010), 0.036, (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.005, seg=2,
                      name="spine")
    geo.transform(spine, loc=(0, -0.090, yb + 0.058))
    P.append(spine)
    P.append(geo.box((0.028, 0.140, 0.006), (0, -0.092, yb + 0.0715), mat="paint_charcoal", bevel=0.002, seg=1, name="spine_rail"))
    P.append(geo.box((0.020, 0.058, 0.0025), (0, -0.125, yb + 0.0752), mat="screen_cyan", name="screen", uv="fit_xy"))
    P.append(geo.box((0.024, 0.064, 0.003), (0, -0.125, yb + 0.0740), mat="plastic_dark", bevel=0.001, name="screen_bezel"))
    for k in range(3):
        P.append(geo.box((0.006, 0.006, 0.003), (-0.008 + 0.008 * k, -0.055, yb + 0.0752),
                         mat=(glow if k == 0 else "emissive_amber" if k == 1 else "emissive_red") if v else "plastic_dark",
                         bevel=0.001, name="led"))
    for sx in (-1, 1):
        side = geo.prism(geo.rounded_rect(0.12, 0.040, 0.010), 0.007, (0, 0, 0), mat=accent, plane="YZ", bevel=0.0022, seg=2,
                         name="side_armor")
        geo.transform(side, loc=(sx * 0.0545, -0.160 + 0.0, yb))
        geo.transform(side, loc=(0, 0.0, 0))
        P.append(side)
        P.append(geo.box((0.004, 0.070, 0.024), (sx * 0.0545, -0.035, yb), mat="vent_grille", bevel=0.001, name="vent"))
        P += C.bolt_row((sx * 0.0585, -0.205, yb + 0.016), (sx * 0.0585, -0.115, yb + 0.016), 2, 0.0032, (0, 90 * sx, 0))
        P += C.bolt_row((sx * 0.0585, -0.205, yb - 0.016), (sx * 0.0585, -0.115, yb - 0.016), 2, 0.0032, (0, 90 * sx, 0))
        if v == 2:
            P.append(geo.box((0.004, 0.10, 0.005), (sx * 0.0580, -0.050, yb + 0.030), mat=glow, bevel=0.0015, name="t3_strip"))

    # ---------------- receiver chamber: flanges, glass window, field core, caught debris, ribs
    cy0, cy1 = 0.040, 0.122
    for y in (cy0 + 0.006, cy1 - 0.004):
        P.append(C.ring_y(y, yb, 0.0600, 0.0300, 0.014, "paint_charcoal", sides=36, name="chamber_flange", bevel=0.002, seg=1))
    P.append(C.lathe_y([(0.047, cy0 + 0.012), (0.047, cy1 - 0.010)], yb, "glass_clear", "chamber_glass", sides=36,
                       close_start=False, close_end=False))
    P.append(geo.cyl(0.010, cy1 - cy0, (0, (cy0 + cy1) / 2, yb), (90, 0, 0), glow, sides=16, name="field_core"))
    P.append(C.torus_y((cy0 + cy1) / 2, yb, 0.030, 0.0018, glow, sides=28, ring_sides=4, name="field_ring"))
    rng = random.Random(seed)
    for k in range(5):
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(0.018, 0.034)
        s = rng.uniform(0.007, 0.012)
        P.append(geo.box((s, s * 1.4, s * 0.5), (math.cos(a) * r, rng.uniform(cy0 + 0.02, cy1 - 0.02), yb + math.sin(a) * r),
                         (rng.uniform(0, 90), rng.uniform(0, 90), rng.uniform(0, 90)), "aluminum_raw", bevel=0.001, name="caught"))
    for k in range(6):
        a = 360.0 * k / 6 + 30
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        P.append(geo.box((0.008, cy1 - cy0 - 0.01, 0.007), d * 0.0495 + Vector((0, (cy0 + cy1) / 2, yb)), (0, a, 0), chassis,
                         bevel=0.0015, name="chamber_rib"))

    # ---------------- intake funnel: white shell, dark liner, orange lip, cyan concentric emitter rings, ribs
    outer = [(0.047, 0.118), (0.057, 0.132), (0.090, 0.176), (0.121, 0.218), (0.131, 0.236), (0.131, 0.247)]
    P.append(C.lathe_y(outer, yb, "paint_white", "funnel", sides=48, close_start=False, close_end=False, bevel=0.001, seg=1))
    inner = [(0.036, 0.142), (0.050, 0.160), (0.084, 0.200), (0.114, 0.238), (0.121, 0.252)]
    P.append(C.lathe_y(inner, yb, "paint_charcoal", "funnel_liner", sides=48, close_start=False, close_end=False, flip=True))
    P.append(C.torus_y(0.250, yb, 0.1255, 0.0085, accent, sides=48, ring_sides=10, name="lip"))

    def inner_r(y):
        for (r0, y0), (r1, y1) in zip(inner[:-1], inner[1:]):
            if y0 <= y <= y1:
                return r0 + (r1 - r0) * (y - y0) / (y1 - y0)
        return inner[-1][0]
    ring_ys = [0.168, 0.194, 0.220, 0.240] if v else [0.172, 0.204, 0.236]
    for y in ring_ys:
        P.append(C.torus_y(y, yb, inner_r(y) - 0.0045, 0.0034, glow, sides=48, ring_sides=6, name="emitter_ring"))
    P.append(geo.cyl(0.038, 0.012, (0, 0.140, yb), (90, 0, 0), "dark_metal", sides=32, name="lens_back"))
    P.append(C.ring_y(0.1465, yb, 0.034, 0.024, 0.004, "chrome", sides=32, name="lens_ring"))
    P.append(geo.cyl(0.024, 0.003, (0, 0.1465, yb), (90, 0, 0), "glass_dark", sides=28, name="lens"))
    P.append(geo.cyl(0.011, 0.008, (0, 0.150, yb), (90, 0, 0), glow, sides=20, name="graviton_core"))
    for k in range(8):
        a = math.radians(22.5 + 45 * k)
        rad = Vector((math.cos(a), 0, math.sin(a)))
        p0 = rad * 0.062 + Vector((0, 0.136, yb))
        p1 = rad * 0.135 + Vector((0, 0.232, yb))
        d = (p1 - p0).normalized()
        n = (rad - d * rad.dot(d)).normalized()
        P.append(geo.box((0.010, (p1 - p0).length, 0.006), (p0 + p1) * 0.5, C.orient_to(n, d), accent if v else chassis,
                         bevel=0.002, seg=1, name="funnel_rib"))
        if v == 2:
            P.append(geo.cyl(0.0055, 0.004, rad * 0.1345 + Vector((0, 0.243, yb)), C.rot_to(Vector((0, 1, 0))), glow, sides=12,
                             name="lip_node"))

    # ---------------- side field coils (copper windings between orange caps) on brackets
    for sx in (-1, 1):
        cx, cz = sx * 0.075, yb - 0.004
        y0, y1 = -0.030, 0.098
        P.append(geo.cyl(0.017, y1 - y0, (cx, (y0 + y1) / 2, cz), (90, 0, 0), chassis, sides=20, name="coil_core"))
        n_w = 10
        for k in range(n_w):
            y = y0 + 0.010 + (y1 - y0 - 0.020) * k / (n_w - 1)
            P.append(geo.torus(0.0205, 0.0042, (cx, y, cz), (90, 0, 0), "copper", sides=20, ring_sides=6, name="winding"))
        for y in (y0, y1):
            P.append(geo.cyl(0.0255, 0.010, (cx, y, cz), (90, 0, 0), accent, sides=24, bevel=0.0025, seg=1, name="coil_cap"))
        P.append(geo.torus(0.017, 0.0022, (cx, y1 + 0.0055, cz), (90, 0, 0), glow, sides=20, ring_sides=5, name="coil_glow"))
        P.append(geo.torus(0.017, 0.0022, (cx, y0 - 0.0055, cz), (90, 0, 0), glow if v else "plastic_dark", sides=20, ring_sides=5,
                           name="coil_glow_r"))
        for y in (y0 + 0.016, y1 - 0.016):
            P.append(geo.box((0.024, 0.014, 0.012), (sx * 0.058, y, cz), mat="dark_metal", bevel=0.002, name="coil_bracket"))
        P += C.cable([(cx, y1 + 0.006, cz + 0.016), (cx * 0.9, y1 + 0.030, cz + 0.030), (sx * 0.058, 0.150, yb + 0.040)],
                     0.0032, "copper", plug=False)

    tool_handle(P, accent, chassis, yb - 0.052)
    return geo.join(P, "gravity")


# =====================================================================================
# 4-5. Capture-net launcher + weighted net pod
# =====================================================================================

NET_YB = 0.085
NET_BZ = NET_YB + 0.030                          # barrel axis height
NET_MUZZLE = (0.0, 0.196, NET_BZ)                # canister front centre
NET_POD_OFF = (0.064, 0.054)                     # pod centre offsets (x, z) from the barrel axis
NET_POD_Y = 0.212
NET_PODS = [(sx * NET_POD_OFF[0], NET_POD_Y, NET_BZ + sz * NET_POD_OFF[1]) for sz in (1, -1) for sx in (-1, 1)]


def net_pod_parts(accent="paint_orange", glow="emissive_cyan"):
    """Weighted net corner pod, centre at the origin, nose (weight) towards +Y, cord eye at the rear. 0.128 m long."""
    P = []
    # flat-faced weight puck with a rubber bumper face and a cyan locator LED (a tool, not ordnance)
    head = [(0.0, 0.0560), (0.0170, 0.0560), (0.0230, 0.0530), (0.0255, 0.0470), (0.0255, 0.0180), (0.0215, 0.0140)]
    P.append(C.lathe_y(head, 0.0, "steel", "pod_weight", sides=24, bevel=0.0008, seg=1))
    P.append(C.lathe_y([(0.0, 0.0605), (0.0150, 0.0605), (0.0185, 0.0585), (0.0195, 0.0555)], 0.0, "rubber_seal", "pod_bumper",
                       sides=24, close_end=False))
    P.append(geo.cyl(0.0055, 0.002, (0, 0.0610, 0), (-90, 0, 0), glow, sides=12, name="pod_led"))
    for y in (0.024, 0.032, 0.040):
        P.append(C.ring_y(y, 0.0, 0.0272, 0.0250, 0.0032, "dark_metal", sides=24, name="pod_ridge"))
    P.append(C.lathe_y([(0.0, 0.016), (0.0212, 0.016), (0.0212, -0.031), (0.0, -0.031)], 0.0, accent, "pod_body", sides=24))
    P.append(C.ring_y(0.004, 0.0, 0.0222, 0.0205, 0.010, "paint_white", sides=24, name="pod_band"))
    P.append(C.torus_y(-0.010, 0.0, 0.0213, 0.0021, glow, sides=24, ring_sides=5, name="pod_glow"))
    P.append(C.lathe_y([(0.0212, -0.030), (0.0190, -0.042), (0.0110, -0.050), (0.0, -0.052)], 0.0, "paint_charcoal", "pod_tail",
                       sides=24, close_start=False))
    P.append(geo.torus(0.0062, 0.0021, (0, -0.0575, 0), (0, 90, 0), "steel", sides=14, ring_sides=6, name="pod_eye"))
    for k in range(3):  # net-line clips (the net's corner ropes hook in here)
        a = math.radians(120 * k + 60)
        d = Vector((math.sin(a), 0, math.cos(a)))
        P.append(geo.box((0.008, 0.016, 0.007), d * 0.0225 + Vector((0, -0.022, 0)), (0, math.degrees(a), 0), "dark_metal",
                         bevel=0.0015, seg=1, name="pod_clip"))
        P.append(geo.torus(0.0042, 0.0013, d * 0.0262 + Vector((0, -0.022, 0)), C.rot_to(Vector((math.cos(a), 0, -math.sin(a)))),
                           "steel", sides=10, ring_sides=4, name="clip_loop"))
    return P


@family("Fx_NetPod", "Tools", "fx:net_pod", variants=1, budget=(400, 5000), pivot=None, lods=(1.0, 0.5),
        views=((60, 18), (240, 20)), render_res=(560, 420),
        notes="Weighted net corner pod, origin = centre, nose (+Unity Z) forward, cord eye at Unity (0, 0, -0.058). "
              "0.128 m long (bumper LED to eye), 0.055 m across the ridges. Same mesh is seated in the four Tool_NetLauncher corner tubes.")
def net_pod(v, seed):
    return geo.join(net_pod_parts(), "net_pod")


@family("Tool_NetLauncher", "Tools", "tool:net", variants=3, budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((60, 12), (300, 22), (180, 10)), render_res=(640, 520),
        notes="Capture-net launcher, tool convention. Emitter = net canister front centre at Unity %s (axis +Z). "
              "Seated net pods (Fx_NetPod mesh, nose +Z) centred at Unity %s." % (uf(NET_MUZZLE), ", ".join(uf(p) for p in NET_PODS)))
def net_launcher(v, seed):
    P = []
    yb, bz = NET_YB, NET_BZ
    accent, chassis = tier_mats(v)
    glow = "emissive_cyan"
    # ---------------- rear housing (cutter language)
    outline = [(-0.190, yb - 0.034), (-0.190, yb + 0.036), (-0.178, yb + 0.048), (-0.010, yb + 0.048), (0.040, yb + 0.030),
               (0.040, yb - 0.034), (0.028, yb - 0.044), (-0.178, yb - 0.044)]
    P.append(geo.prism(outline, 0.074, (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.008, seg=3, name="housing"))
    P.append(geo.box((0.080, 0.190, 0.020), (0, -0.090, yb - 0.046), mat=chassis, bevel=0.006, seg=2, name="chassis"))
    P.append(geo.box((0.078, 0.005, 0.084), (0, -0.120, yb + 0.002), mat="paint_charcoal", bevel=0.0015, name="seam"))
    for sx in (-1, 1):
        P.append(geo.prism([(-0.182, yb - 0.030), (-0.182, yb + 0.036), (-0.130, yb + 0.036), (-0.110, yb + 0.010),
                            (-0.110, yb - 0.030)], 0.006, (sx * 0.0385, 0, 0), mat=accent, plane="YZ", bevel=0.0022, seg=2,
                           name="side_armor"))
        P.append(geo.box((0.004, 0.060, 0.030), (sx * 0.0385, -0.050, yb + 0.004), mat="vent_grille", bevel=0.001, name="vent"))
        P += C.bolt_row((sx * 0.0418, -0.175, yb - 0.020), (sx * 0.0418, -0.115, yb - 0.020), 2, 0.0032, (0, 90 * sx, 0))
        if v == 2:
            P.append(geo.box((0.004, 0.10, 0.005), (sx * 0.0410, -0.060, yb - 0.034), mat=glow, bevel=0.0015, name="t3_strip"))
    # gas bottle on the left flank + regulator + feed hose into the barrel
    gb = "paint_blue" if v < 2 else "anodized_blue"
    P.append(geo.cyl(0.0165, 0.125, (-0.056, -0.100, yb - 0.006), (90, 0, 0), gb, sides=20, bevel=0.006, seg=2, name="gas_bottle"))
    P.append(geo.cyl(0.0172, 0.006, (-0.056, -0.100, yb - 0.006), (90, 0, 0), glow if v else "steel", sides=20, name="bottle_band"))
    for y in (-0.140, -0.060):
        P.append(geo.box((0.024, 0.010, 0.040), (-0.046, y, yb - 0.006), mat="dark_metal", bevel=0.002, name="bottle_clamp"))
    P.append(geo.cyl(0.008, 0.020, (-0.056, -0.028, yb - 0.006), (90, 0, 0), "steel", sides=12, name="valve"))
    P += C.hose_with_rings([(-0.056, -0.018, yb - 0.006), (-0.060, 0.010, yb + 0.000), (-0.070, 0.045, bz - 0.010),
                            (-0.086, 0.080, bz - 0.020)], 0.0045, "rubber", "dark_metal", 2, (1, 2))
    # neck between housing and barrel
    P.append(geo.box((0.064, 0.050, 0.070), (0, 0.055, bz - 0.008), mat=chassis, bevel=0.008, seg=2, name="neck"))

    # ---------------- broad short barrel (chamfered square section)
    bw, bh, bc = 0.196, 0.172, 0.036
    barrel = geo.prism(geo.chamfer_rect(bw, bh, bc), 0.118, (0, 0.129, bz), mat="paint_white", plane="XZ", bevel=0.007, seg=2,
                       name="barrel")
    P.append(barrel)
    for y in (0.084, 0.150):
        P.append(geo.prism(geo.chamfer_rect(bw + 0.008, bh + 0.008, bc + 0.003), 0.010, (0, y, bz), mat="paint_charcoal",
                           plane="XZ", bevel=0.002, seg=1, name="barrel_band"))
    # orange bumper rails on the four chamfered edges, charcoal side plates with vents
    for sx in (-1, 1):
        for sz in (-1, 1):
            c = Vector((sx * (bw / 2 - bc / 2 + 0.002), 0.129, bz + sz * (bh / 2 - bc / 2 + 0.002)))
            P.append(geo.box((0.016, 0.104, 0.010), c, (0, 45 * sx * sz, 0), accent, bevel=0.003, seg=2, name="edge_bumper"))
        side = geo.prism(geo.rounded_rect(0.100, 0.090, 0.012), 0.006, (0, 0, 0), mat=chassis, plane="YZ", bevel=0.002, seg=2,
                         name="b_side_plate")
        geo.transform(side, loc=(sx * (bw / 2 + 0.001), 0.124, bz - 0.004))
        P.append(side)
        P.append(geo.box((0.004, 0.044, 0.050), (sx * (bw / 2 + 0.004), 0.112, bz - 0.006), mat="vent_grille", bevel=0.001, name="b_vent"))
        P.append(geo.box((0.005, 0.016, 0.040), (sx * (bw / 2 + 0.005), 0.153, bz - 0.006), mat="hazard_stripes", bevel=0.001,
                         name="b_mark"))
        P += C.bolt_row((sx * (bw / 2 + 0.005), 0.082, bz + 0.034), (sx * (bw / 2 + 0.005), 0.166, bz + 0.034), 3, 0.0034,
                        (0, 90 * sx, 0))
        P += C.bolt_row((sx * (bw / 2 + 0.005), 0.082, bz - 0.042), (sx * (bw / 2 + 0.005), 0.166, bz - 0.042), 3, 0.0034,
                        (0, 90 * sx, 0))
    # muzzle bezel: orange plate with the canister opening and four pod tubes
    holes = [list(reversed(circle(0, 0, 0.047, 32)))]
    for sz in (1, -1):
        for sx in (-1, 1):
            holes.append(list(reversed(circle(sx * NET_POD_OFF[0], -sz * NET_POD_OFF[1], 0.0285, 20))))
    bezel = geo.outline_plate(geo.chamfer_rect(bw + 0.010, bh + 0.010, bc + 0.004), 0.014, None, (0, 0, 0), mat=accent,
                              holes=holes, density=0.03, bevel=0.0025, name="bezel")
    geo.transform(bezel, rot=(-90, 0, 0))
    geo.transform(bezel, loc=(0, 0.192, bz))
    P.append(bezel)
    for (px, py, pz) in NET_PODS:
        P.append(geo.cyl(0.0290, 0.040, (px, 0.168, pz), (90, 0, 0), "dark_metal", sides=20, name="pod_tube"))
        P.append(geo.torus(0.0300, 0.0022, (px, 0.1925, pz), (90, 0, 0), "steel", sides=20, ring_sides=5, name="tube_lip"))
    # net canister: dark can, folded net face, centre cap, cyan rim ring, cords to the pods
    P.append(geo.cyl(0.0470, 0.040, (0, 0.170, bz), (90, 0, 0), "paint_charcoal", sides=32, name="canister"))
    P.append(geo.cyl(0.0440, 0.006, (0, 0.193, bz), (90, 0, 0), "fabric_white", sides=32, name="net_pack"))
    for k in range(8):
        a = 360.0 * k / 8
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        P.append(geo.box((0.0025, 0.003, 0.030), d * 0.026 + Vector((0, 0.1962, bz)), (0, a, 0), "rubber", name="net_fold"))
    P.append(geo.cyl(0.013, 0.006, (0, 0.197, bz), (90, 0, 0), accent, sides=20, bevel=0.0015, seg=1, name="net_cap"))
    P.append(geo.cyl(0.005, 0.003, (0, 0.2005, bz), (90, 0, 0), glow, sides=12, name="net_cap_led"))
    P.append(geo.torus(0.0455, 0.0026, (0, 0.1955, bz), (90, 0, 0), glow, sides=32, ring_sides=6, name="canister_ring"))
    for (px, py, pz) in NET_PODS:
        P += move(net_pod_parts(accent, glow), loc=(px, py, pz))
        d = Vector((px, 0, pz - bz)).normalized()
        a = Vector((0, 0.1985, bz)) + d * 0.040
        b = Vector((px, 0.196, pz)) - d * 0.022
        m = (a + b) * 0.5 + Vector((0, 0.010, 0))
        P.append(geo.sweep([a, m, b], 0.0016, "fabric_white", sides=6, smooth=3, name="net_cord"))
    # rangefinder (top left) + cyan readout on the barrel's rear face (towards the player)
    rx, ry, rz = -0.058, 0.122, bz + bh / 2 + 0.016
    P.append(geo.box((0.040, 0.068, 0.028), (rx, ry, rz), mat="paint_charcoal", bevel=0.006, seg=2, name="rangefinder"))
    P.append(geo.box((0.020, 0.040, 0.008), (rx, ry - 0.004, rz - 0.016), mat="dark_metal", bevel=0.002, name="rf_mount"))
    for lx, lr, lm in ((-0.008, 0.0090, "glass_dark"), (0.010, 0.0060, "glass_dark")):
        P.append(geo.cyl(lr + 0.0025, 0.010, (rx + lx, ry + 0.035, rz + 0.001), (90, 0, 0), "chrome", sides=16, name="rf_bezel"))
        P.append(geo.cyl(lr, 0.003, (rx + lx, ry + 0.0405, rz + 0.001), (90, 0, 0), lm, sides=16, name="rf_lens"))
    P.append(geo.cyl(0.0025, 0.003, (rx + 0.010, ry + 0.0425, rz + 0.001), (90, 0, 0), "emissive_red", sides=8, name="rf_laser"))
    P.append(geo.box((0.030, 0.003, 0.010), (rx, ry - 0.0345, rz + 0.004), mat="screen_cyan", name="rf_screen"))
    P.append(geo.box((0.096, 0.004, 0.046), (0.022, 0.0685, bz + 0.052), mat="plastic_dark", bevel=0.002, name="readout_bezel"))
    P.append(geo.box((0.086, 0.003, 0.036), (0.022, 0.0665, bz + 0.052), mat="screen_cyan", name="readout", uv="fit_xz"))
    for k in range(4):
        P.append(geo.box((0.008, 0.004, 0.005), (-0.040 + 0.012 * k, 0.0675, bz + 0.064),
                         mat=glow if k <= v + 1 else "plastic_dark", bevel=0.001, name="ready_led"))
    # carry handle (top right) along the barrel
    hx = 0.040
    pts = [(hx, 0.088, bz + bh / 2), (hx, 0.092, bz + bh / 2 + 0.030), (hx, 0.160, bz + bh / 2 + 0.030), (hx, 0.166, bz + bh / 2)]
    P.append(geo.sweep(pts, 0.0058, "dark_metal", sides=10, smooth=3, name="handle"))
    for p in (pts[0], pts[-1]):
        P.append(geo.cyl(0.0095, 0.008, p, (0, 0, 0), "steel", sides=12, name="handle_foot"))
    if v >= 1:
        P.append(geo.box((0.004, 0.060, 0.006), (bw / 2 + 0.002, 0.129, bz + 0.030), mat=glow, bevel=0.0015, name="side_glow"))
        P.append(geo.box((0.004, 0.060, 0.006), (-bw / 2 - 0.002, 0.129, bz + 0.030), mat=glow, bevel=0.0015, name="side_glow"))
    tool_handle(P, accent, chassis, yb - 0.044)
    return geo.join(P, "net_launcher")


# =====================================================================================
# 6. Heavy industrial shredder
# =====================================================================================

SHRED_YB = 0.105
SHRED_INTAKE = (0.0, 0.214, SHRED_YB)            # intake mouth centre (frame front plane)
SHRED_ROLLERS = ((0.0, 0.170, SHRED_YB + 0.026), (0.0, 0.170, SHRED_YB - 0.026))
SHRED_OUTPUT = (0.0, -0.282, SHRED_YB - 0.112)   # bale chute exit (bottom rear)
SHRED_FOREGRIP = (-0.130, 0.040, SHRED_YB - 0.045)


@family("Tool_Shredder", "Tools", "tool:shredder", variants=3, budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((60, 12), (300, 22), (180, 10)), render_res=(640, 520),
        notes="Heavy two-handed shredder, tool convention (right grip at the origin). Emitter = intake mouth centre at Unity "
              "%s (axis +Z), counter-rotating rollers (axis X) at %s; bale/output chute exit %s (opens -Y); left-hand "
              "foregrip centre %s (vertical)." % (uf(SHRED_INTAKE), " / ".join(uf(p) for p in SHRED_ROLLERS), uf(SHRED_OUTPUT),
                                                  uf(SHRED_FOREGRIP)))
def shredder(v, seed):
    P = []
    yb = SHRED_YB
    accent, chassis = tier_mats(v)
    glow = "emissive_cyan"
    # ---------------- main body
    outline = [(-0.215, yb - 0.050), (-0.215, yb + 0.052), (-0.198, yb + 0.074), (0.070, yb + 0.074), (0.112, yb + 0.052),
               (0.112, yb - 0.056), (0.094, yb - 0.068), (-0.198, yb - 0.068)]
    P.append(geo.prism(outline, 0.170, (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.010, seg=3, name="body"))
    P.append(geo.box((0.172, 0.006, 0.136), (0, -0.090, yb + 0.003), mat="paint_charcoal", bevel=0.002, name="seam"))
    for sx in (-1, 1):
        side = geo.prism(geo.rounded_rect(0.250, 0.096, 0.016), 0.008, (0, 0, 0), mat=chassis, plane="YZ", bevel=0.003, seg=2,
                         name="side_frame")
        geo.transform(side, loc=(sx * 0.087, -0.060, yb - 0.004))
        P.append(side)
        pnl = geo.prism(geo.rounded_rect(0.110, 0.052, 0.010), 0.006, (0, 0, 0), mat=accent, plane="YZ", bevel=0.002, seg=2,
                        name="side_panel")
        geo.transform(pnl, loc=(sx * 0.0915, -0.115, yb + 0.010))
        P.append(pnl)
        P.append(geo.box((0.004, 0.090, 0.034), (sx * 0.0915, 0.020, yb + 0.006), mat="vent_grille", bevel=0.001, name="vent"))
        P.append(geo.box((0.004, 0.024, 0.090), (sx * 0.0912, 0.088, yb - 0.004), mat="hazard_stripes", bevel=0.001, name="side_hazard"))
        P += C.bolt_row((sx * 0.0925, -0.170, yb - 0.036), (sx * 0.0925, -0.060, yb - 0.036), 3, 0.0036, (0, 90 * sx, 0))
        P += C.bolt_row((sx * 0.0925, -0.170, yb + 0.034), (sx * 0.0925, -0.060, yb + 0.034), 3, 0.0036, (0, 90 * sx, 0))
        if v >= 1:
            P.append(geo.box((0.004, 0.090, 0.005), (sx * 0.0920, -0.115, yb - 0.026), mat=glow, bevel=0.0015, name="side_glow"))
    # ---------------- intake: throat, orange frame with hazard faces, flared lips, toothed rollers
    P.append(geo.box((0.160, 0.012, 0.124), (0, 0.118, yb), mat="paint_charcoal", name="throat"))
    fw, fh, fd, fy = 0.212, 0.164, 0.100, 0.164
    for sz in (1, -1):
        P.append(geo.box((fw, fd, 0.026), (0, fy, yb + sz * (fh / 2 - 0.013)), mat=accent, bevel=0.005, seg=2, name="frame_h"))
        P.append(geo.box((fw - 0.012, 0.004, 0.020), (0, fy + fd / 2 + 0.001, yb + sz * (fh / 2 - 0.013)), mat="hazard_stripes",
                         name="frame_hazard"))
        P.append(geo.box((fw, 0.034, 0.008), (0, 0.228, yb + sz * (fh / 2 + 0.006)), (sz * 28, 0, 0), "paint_charcoal", bevel=0.003,
                         name="lip_h"))
    for sx in (-1, 1):
        P.append(geo.box((0.026, fd, fh), (sx * (fw / 2 - 0.013), fy, yb), mat=accent, bevel=0.005, seg=2, name="frame_v"))
        P.append(geo.box((0.020, 0.004, fh - 0.052), (sx * (fw / 2 - 0.013), fy + fd / 2 + 0.001, yb), mat="hazard_stripes",
                         name="frame_hazard"))
        P.append(geo.box((0.008, 0.034, fh), (sx * (fw / 2 + 0.006), 0.228, yb), (0, 0, -28 * sx), "paint_charcoal", bevel=0.003,
                         name="lip_v"))
        # cheek outer face: charcoal plate, hazard band, bolts, cyan intake-ready light
        P.append(geo.box((0.004, 0.070, 0.110), (sx * (fw / 2 + 0.001), fy - 0.004, yb), mat="paint_charcoal", bevel=0.0015,
                         name="cheek_plate"))
        P.append(geo.box((0.004, 0.018, 0.112), (sx * (fw / 2 + 0.003), fy + 0.034, yb), mat="hazard_stripes", name="cheek_hazard"))
        for z in (yb - 0.045, yb + 0.045):
            for y in (fy - 0.030, fy + 0.020):
                P.append(geo.cyl(0.0040, 0.003, (sx * (fw / 2 + 0.0035), y, z), (0, 90, 0), "steel", sides=6, name="cheek_bolt"))
        P.append(geo.box((0.004, 0.030, 0.006), (sx * (fw / 2 + 0.0035), fy - 0.010, yb + 0.062), mat=glow, name="cheek_led"))
        P.append(geo.cyl(0.016, 0.010, (sx * 0.084, 0.170, yb + 0.026), (0, 90, 0), "chrome", sides=16, name="bearing"))
        P.append(geo.cyl(0.016, 0.010, (sx * 0.084, 0.170, yb - 0.026), (0, 90, 0), "chrome", sides=16, name="bearing"))
    for i, (rx, ry, rz) in enumerate(SHRED_ROLLERS):
        P.append(geo.cyl(0.0175, 0.160, (0, ry, rz), (0, 90, 0), "dark_metal", sides=20, name="roller_core"))
        off = 0.0 if i == 0 else 0.0085
        for k in range(9):
            x = -0.068 + off + k * 0.017
            if abs(x) > 0.078:
                continue
            pts = star(ry, rz, 0.0275, 0.0195, 7, phase=(k * 0.35 + i * 0.22), hook=0.10 if i == 0 else -0.10)
            P.append(geo.prism(pts, 0.0072, (x, 0, 0), mat="steel", plane="YZ", bevel=0.0008, seg=1, name="cutter_disc"))
    # ---------------- hydraulic rams body -> frame (both sides, top and bottom)
    for sx in (-1, 1):
        for sz, z0, z1 in ((1, yb + 0.046, yb + 0.060), (-1, yb - 0.040, yb - 0.054)):
            p0 = (sx * 0.097, -0.030, z0)
            p1 = (sx * 0.113, 0.150, z1)
            P += C.piston(p0, p1, 0.0090, split=0.55)
            P.append(geo.box((0.014, 0.022, 0.020), (sx * 0.0925, -0.030, z0), mat="dark_metal", bevel=0.003, name="ram_lug"))
            P.append(geo.box((0.010, 0.020, 0.020), (sx * 0.110, 0.150, z1), mat="dark_metal", bevel=0.003, name="ram_lug"))
    # ---------------- drive motor on top (axis X), finned, orange end caps, cyan status
    mz = yb + 0.100
    P.append(geo.box((0.090, 0.060, 0.022), (0, -0.050, yb + 0.080), mat=chassis, bevel=0.005, seg=2, name="motor_saddle"))
    P.append(geo.cyl(0.030, 0.150, (0, -0.050, mz), (0, 90, 0), chassis, sides=28, bevel=0.003, seg=1, name="motor"))
    for k in range(7):
        P.append(geo.ring(0.0345, 0.029, 0.004, (-0.054 + 0.018 * k, -0.050, mz), (0, 90, 0), "aluminum", sides=28, name="motor_fin"))
    for sx in (-1, 1):
        P.append(geo.cyl(0.033, 0.014, (sx * 0.082, -0.050, mz), (0, 90, 0), accent, sides=28, bevel=0.003, seg=1, name="motor_cap"))
        P.append(geo.torus(0.021, 0.0026, (sx * 0.0895, -0.050, mz), (0, 90, 0), glow, sides=24, ring_sides=5, name="motor_glow"))
    P.append(geo.box((0.022, 0.120, 0.030), (0.076, 0.020, yb + 0.084), mat="paint_charcoal", bevel=0.005, seg=2, name="belt_cover"))
    # ---------------- top carry handle with rubber sleeve
    hp = [(0, -0.190, yb + 0.074), (0, -0.186, yb + 0.150), (0, 0.040, yb + 0.150), (0, 0.062, yb + 0.074)]
    P.append(geo.sweep(hp, 0.0075, "dark_metal", sides=10, smooth=3, name="carry"))
    P.append(geo.sweep([(0, -0.130, yb + 0.1505), (0, -0.010, yb + 0.1505)], 0.0115, "rubber_grip", sides=12, smooth=0, name="carry_grip"))
    for p in (hp[0], hp[-1]):
        P.append(geo.cyl(0.013, 0.010, p, (0, 0, 0), "steel", sides=12, name="carry_foot"))
    # ---------------- left vertical foregrip (second hand)
    fx, fy_, fz = SHRED_FOREGRIP
    P.append(geo.box((0.050, 0.040, 0.026), (-0.110, fy_, yb + 0.006), mat=chassis, bevel=0.006, seg=2, name="fg_bracket"))
    P.append(geo.cyl(0.0165, 0.110, (fx, fy_, fz), (0, 0, 0), "rubber_grip", sides=20, bevel=0.004, seg=1, name="foregrip"))
    P.append(geo.cyl(0.020, 0.012, (fx, fy_, fz - 0.058), (0, 0, 0), accent, sides=20, bevel=0.003, seg=1, name="fg_cap"))
    P.append(geo.cyl(0.004, 0.003, (fx, fy_, fz - 0.0655), (0, 0, 0), glow, sides=10, name="fg_led"))
    # ---------------- rear compactor + output chute with a pressed bale, rear readout and gauge (player side)
    P.append(geo.box((0.150, 0.080, 0.120), (0, -0.252, yb - 0.004), mat=chassis, bevel=0.010, seg=2, name="compactor"))
    P.append(geo.box((0.120, 0.006, 0.094), (0, -0.212, yb - 0.004), mat=accent, bevel=0.002, name="comp_plate"))
    P += C.piston((0, -0.205, yb + 0.068), (0, -0.282, yb + 0.068), 0.010, split=0.6)
    P.append(geo.box((0.024, 0.016, 0.024), (0, -0.287, yb + 0.068), mat="dark_metal", bevel=0.003, name="ram_end"))
    P.append(geo.box((0.106, 0.064, 0.050), (0, -0.264, yb - 0.083), mat="paint_charcoal", bevel=0.008, seg=2, name="chute"))
    P.append(geo.box((0.086, 0.046, 0.006), (0, -0.264, yb - 0.1085), mat="plastic_dark", name="chute_mouth"))
    P.append(geo.box((0.112, 0.004, 0.012), (0, -0.2985, yb - 0.098), mat="hazard_stripes", name="chute_hazard"))
    P.append(geo.box((0.050, 0.040, 0.034), (0.006, -0.268, yb - 0.118), (8, 6, 14), "aluminum_raw", bevel=0.004, seg=1, name="bale"))
    P.append(geo.box((0.080, 0.004, 0.034), (-0.020, -0.2935, yb + 0.022), mat="plastic_dark", bevel=0.0015, name="rear_bezel"))
    P.append(geo.box((0.072, 0.003, 0.026), (-0.020, -0.2955, yb + 0.022), mat="screen_cyan", name="rear_screen", uv="fit_xz"))
    P += gauge((0.048, -0.293, yb + 0.022), (0, -1, 0), 0.018, glow, needle=[20, 50, 80][v], name="pressure")
    for k in range(4):
        P.append(geo.box((0.008, 0.004, 0.005), (-0.048 + 0.012 * k, -0.2935, yb - 0.008),
                         mat=glow if k <= v + 1 else "plastic_dark", bevel=0.001, name="ready_led"))
    tool_handle(P, accent, chassis, yb - 0.068)
    return geo.join(P, "shredder")


# =====================================================================================
# 7. Towable cargo container (3 capacity tiers)
# =====================================================================================

# body length, width, height, tow-ring distance in front of the body, ring R, ring r
TOW = [(1.20, 0.95, 0.85, 0.300, 0.070, 0.018), (1.72, 1.15, 1.00, 0.340, 0.080, 0.020), (2.40, 1.40, 1.20, 0.420, 0.100, 0.024)]


def tow_slot(i):
    L, W, H = TOW[i][:3]
    return dict(x=W / 2 + 0.007, y=-0.03 * L, z=H / 2 * 0.40, length=0.62 * L, height=[0.080, 0.090, 0.100][i])


def tow_ring(i):
    L = TOW[i][0]
    return (0.0, L / 2 + TOW[i][3], 0.0)


def _tow_notes():
    s = []
    for i in range(3):
        L, W, H, yoke, R, r = TOW[i]
        sl = tow_slot(i)
        s.append("V%d: body %.2f x %.2f x %.2f m (Unity x,y,z = W,H,L), tow ring centre %s (ring in the YZ plane, R %.3f); "
                 "fill slot quad centre Unity (+-%.3f, %.3f, %.3f), size %.3f (along Z) x %.3f (Y), facing +-X"
                 % (i, W, H, L, uf(tow_ring(i)), R, sl["x"], sl["z"], sl["y"], sl["length"], sl["height"]))
    return "Towable container, origin = body centre (tow yoke excluded), tow eye at +Z. " + "; ".join(s) + "."


@family("Equip_TowContainer", "Equipment", "equip:tow_container", variants=3, budget=(2000, 20000), pivot=None,
        lods=(1.0, 0.45, 0.18), views=((35, 25), (215, 18)), render_res=(720, 520), notes=_tow_notes())
def tow_container(v, seed):
    P = []
    L, W, H, yoke, R, rr = TOW[v]
    hl, hw, hh = L / 2, W / 2, H / 2
    accent = "paint_orange"
    glow = "emissive_cyan"
    P.append(geo.box((W - 0.08, L - 0.04, H - 0.08), (0, 0, 0), mat="paint_charcoal", name="core"))
    # corner longerons
    for sx in (-1, 1):
        for sz in (-1, 1):
            P.append(geo.box((0.085, L - 0.10, 0.085), (sx * (hw - 0.032), 0, sz * (hh - 0.032)), mat="paint_charcoal", bevel=0.014,
                             seg=2, name="longeron"))
    # ring frames: ends + intermediates; side bars split around the fill slot
    sl = tow_slot(v)
    n_mid = max(1, int(round(L / 0.6)) - 1)
    ys = [-(hl - 0.045), hl - 0.045] + [-hl + L * (k + 1) / (n_mid + 1) for k in range(n_mid)]
    for j, y in enumerate(ys):
        fw = 0.07 if j < 2 else 0.05
        for sz in (-1, 1):
            P.append(geo.box((W + 0.02, fw, 0.05), (0, y, sz * (hh - 0.005)), mat=accent, bevel=0.012, seg=2, name="frame_h"))
        for sx in (-1, 1):
            z_lo, z_hi = sl["z"] - sl["height"] / 2 - 0.035, sl["z"] + sl["height"] / 2 + 0.035
            inside = abs(y - sl["y"]) < sl["length"] / 2 + 0.03
            segs = [(-hh + 0.02, z_lo), (z_hi, hh - 0.02)] if inside else [(-hh + 0.02, hh - 0.02)]
            for z0, z1 in segs:
                P.append(geo.box((0.05, fw, z1 - z0), (sx * (hw - 0.005), y, (z0 + z1) / 2), mat=accent, bevel=0.012, seg=2,
                                 name="frame_v"))
    # panels between frames (sides, top, bottom)
    ys_sorted = sorted(ys)
    for a, b in zip(ys_sorted[:-1], ys_sorted[1:]):
        y0, y1 = a + 0.035, b - 0.035
        cy, ln = (y0 + y1) / 2, (y1 - y0)
        for sx in (-1, 1):
            P.append(geo.box((0.024, ln, H - 0.17), (sx * (hw - 0.025), cy, 0), mat="paint_white", bevel=0.008, seg=2, name="side_panel"))
            P.append(geo.box((0.006, ln * 0.6, 0.05), (sx * (hw - 0.012), cy, -hh * 0.45), mat="paint_charcoal", bevel=0.002,
                             name="panel_inset"))
        for sz in (-1, 1):
            P.append(geo.box((W - 0.17, ln, 0.024), (0, cy, sz * (hh - 0.025)), mat="marking_panel_lines" if sz > 0 else "paint_white",
                             bevel=0.008, seg=2, name="top_panel"))
    # fill-gauge slots (both sides): dark recessed base, raised lips, cyan ticks and end lights
    for sx in (-1, 1):
        x = sx * hw
        Ls, Hs, cy, cz = sl["length"], sl["height"], sl["y"], sl["z"]
        P.append(geo.box((0.010, Ls + 0.02, Hs + 0.02), (x, cy, cz), mat="plastic_dark", name="slot_base"))
        for sz in (-1, 1):
            P.append(geo.box((0.030, Ls + 0.05, 0.022), (x + sx * 0.010, cy, cz + sz * (Hs / 2 + 0.011)), mat="paint_charcoal",
                             bevel=0.005, seg=1, name="slot_lip"))
        for sy in (-1, 1):
            P.append(geo.box((0.030, 0.022, Hs + 0.044), (x + sx * 0.010, cy + sy * (Ls / 2 + 0.011), cz), mat="paint_charcoal",
                             bevel=0.005, seg=1, name="slot_lip"))
            P.append(geo.box((0.006, 0.012, Hs * 0.6), (x + sx * 0.026, cy + sy * (Ls / 2 + 0.011), cz), mat=glow, name="slot_end"))
        for k in range(1, 10):
            P.append(geo.box((0.004, 0.004, 0.010), (x + sx * 0.0255, cy - Ls / 2 + Ls * k / 10, cz + Hs / 2 + 0.011), mat=glow,
                             name="slot_tick"))
    # docking clamps on top and bottom
    for sz in (-1, 1):
        for y in (-0.3 * L, 0.3 * L):
            z = sz * (hh + 0.010)
            P.append(geo.box((0.20, 0.13, 0.040), (0, y, z), mat="dark_metal", bevel=0.010, seg=2, name="clamp_base"))
            for sx in (-1, 1):
                jaw = geo.prism([(-0.035, 0.0), (0.035, 0.0), (0.030, 0.045), (0.012, 0.060), (-0.035, 0.060)], 0.024, (0, 0, 0),
                                mat=accent, plane="XZ", bevel=0.004, seg=1, name="clamp_jaw")
                geo.transform(jaw, scale=(sx, 1, sz))
                geo.transform(jaw, loc=(sx * 0.060, y, z + sz * 0.018))
                P.append(jaw)
            P.append(geo.box((0.05, 0.016, 0.010), (0, y + 0.065, z + sz * 0.022), mat=glow, name="clamp_led"))
    # front end: plate with chevrons + tier pips, tow yoke, hub, ring
    P.append(geo.box((W - 0.12, 0.030, H - 0.12), (0, hl - 0.005, 0), mat="paint_white", bevel=0.010, seg=2, name="front_plate"))
    P.append(geo.box((W - 0.26, 0.006, 0.09), (0, hl + 0.012, -hh * 0.55), mat="marking_chevrons", name="chevrons", uv="fit_xz"))
    for k in range(v + 1):
        P.append(geo.box((0.05, 0.008, 0.05), (-0.08 * v / 2 + 0.08 * k, hl + 0.012, hh * 0.55), mat=accent, bevel=0.002, name="tier_pip"))
    hub_y0, hub_y1 = hl + 0.02, hl + yoke - R - 0.010
    hr = 0.055 + 0.012 * v
    for sx in (-1, 1):
        for sz in (-1, 1):
            P.append(rod((sx * (hw - 0.12), hl + 0.01, sz * (hh - 0.12)), (sx * hr * 0.6, hub_y0 + (hub_y1 - hub_y0) * 0.45,
                                                                        sz * hr * 0.6), 0.022 + 0.004 * v, "dark_metal", sides=10,
                         name="yoke_strut"))
    P.append(geo.cyl(hr, hub_y1 - hub_y0, (0, (hub_y0 + hub_y1) / 2, 0), (90, 0, 0), accent, sides=24, bevel=0.010, seg=2, name="tow_hub"))
    P.append(geo.cyl(hr * 0.75, 0.020, (0, hub_y1 + 0.005, 0), (90, 0, 0), "steel", sides=20, bevel=0.004, seg=1, name="hub_nose"))
    P.append(geo.box((rr * 1.6, R * 0.9, rr * 2.4), (0, hub_y1 + R * 0.35, 0), mat="steel", bevel=rr * 0.4, seg=1, name="ring_lug"))
    P.append(geo.torus(R, rr, tow_ring(v), (0, 90, 0), "chrome", sides=28, ring_sides=10, name="tow_ring"))
    P.append(geo.torus(hr * 1.02, 0.006, (0, hub_y0 + 0.03, 0), (90, 0, 0), glow, sides=24, ring_sides=5, name="hub_glow"))
    # rear: hatch door, handles, locking bars, hazard band
    P.append(geo.box((W - 0.22, 0.040, H - 0.22), (0, -hl + 0.000, 0), mat="paint_white", bevel=0.012, seg=2, name="rear_hatch"))
    P.append(geo.box((W - 0.30, 0.010, 0.06), (0, -hl - 0.022, -hh * 0.5), mat="hazard_stripes", name="rear_hazard"))
    for sx in (-1, 1):
        P.append(geo.box((0.030, 0.020, H - 0.32), (sx * (hw * 0.45), -hl - 0.025, 0.02), mat="steel", bevel=0.006, name="lock_bar"))
    P += C.handrail((-0.16, -hl - 0.022, hh * 0.25), (0.16, -hl - 0.022, hh * 0.25), 0.05, 0.012, "paint_yellow", up=(0, -1, 0))
    P.append(geo.box((0.09, 0.010, 0.03), (0, -hl - 0.024, hh * 0.5), mat=glow, name="rear_light"))
    # corner RCS blocks with two outward nozzles each
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                c = Vector((sx * (hw - 0.01), sy * (hl - 0.06), sz * (hh - 0.01)))
                P.append(geo.box((0.10, 0.10, 0.10), c, mat="dark_metal", bevel=0.015, seg=2, name="rcs_block"))
                P += C.nozzle(c + Vector((sx * 0.05, 0, 0)), (sx, 0, 0), 0.010, 0.022, 0.035, mat="titanium", sides=10)
                P += C.nozzle(c + Vector((0, 0, sz * 0.05)), (0, 0, sz), 0.010, 0.022, 0.035, mat="titanium", sides=10)
                P.append(geo.box((0.02, 0.02, 0.02), c + Vector((0, sy * 0.05, 0)), mat="emissive_amber" if sy > 0 else "emissive_red",
                                 name="nav_light"))
    ob = geo.join(P, "tow_container")
    geo.wear_swap(ob, seed, 0.25)
    return ob


# =====================================================================================
# 8. Portable cargo compactor (jetpack module)
# =====================================================================================

COMP_GAUGE = (0.105, -0.252, 0.236)


@family("Equip_Compactor", "Equipment", "equip:compactor", variants=3, budget=(3000, 20000), pivot=None, lods=(1.0, 0.5),
        views=((215, 18), (35, 25)), render_res=(640, 560),
        notes="Backpack compactor module. Origin = centre of the mounting face (plane Unity z = 0, normal +Z: this face goes "
              "against the jetpack's outer face; four latch lugs stick out to z +0.012). The module extends to Unity z -0.31 "
              "(door handle); bounds 0.51 (x) x 0.64 (y) x 0.33 (z) m. Pressure gauge centre %s facing -Z. V0..V2 visual tiers." % uf(COMP_GAUGE))
def compactor(v, seed):
    P = []
    accent, chassis = tier_mats(v)
    glow = "emissive_cyan"
    # mounting plate + latch lugs
    P.append(geo.box((0.36, 0.024, 0.46), (0, -0.012, -0.01), mat="paint_charcoal", bevel=0.008, seg=2, name="mount_plate"))
    for sx in (-1, 1):
        for sz in (-1, 1):
            P.append(geo.box((0.050, 0.012, 0.040), (sx * 0.13, 0.006, -0.01 + sz * 0.19), mat="dark_metal", bevel=0.004, name="latch"))
            P.append(geo.cyl(0.008, 0.016, (sx * 0.13, 0.004, -0.01 + sz * 0.19), (90, 0, 0), "steel", sides=12, name="latch_pin"))
    # press chamber body
    P.append(geo.prism(geo.chamfer_rect(0.40, 0.44, 0.05), 0.220, (0, -0.135, -0.03), mat="paint_white", plane="XZ", bevel=0.010,
                       seg=2, name="chamber"))
    for z in (-0.17, 0.11):
        P.append(geo.prism(geo.chamfer_rect(0.408, 0.016, 0.004), 0.226, (0, -0.135, z), mat="paint_charcoal", plane="XZ",
                           bevel=0.002, name="chamber_band"))
    # outer face: framed loading door with a window onto the pressed bale
    door = geo.outline_plate(geo.chamfer_rect(0.30, 0.30, 0.03), 0.020, None, (0, 0, 0), mat=accent,
                             holes=[list(reversed(geo.rounded_rect(0.20, 0.12, 0.02)))], density=0.05, bevel=0.003, name="door")
    geo.transform(door, rot=(90, 0, 0))
    geo.transform(door, loc=(0, -0.262, -0.050))
    P.append(door)
    P.append(geo.box((0.20, 0.006, 0.12), (0, -0.250, -0.050), mat="glass_dark", name="door_window"))
    P.append(geo.box((0.18, 0.004, 0.10), (0, -0.236, -0.050), mat="emissive_amber" if v else "aluminum_raw", name="bale_glow"))
    for sx in (-1, 1):
        P.append(geo.box((0.024, 0.020, 0.30), (sx * 0.150, -0.250, -0.050), mat="steel", bevel=0.005, seg=1, name="door_hinge"))
    P += C.handrail((-0.09, -0.262, -0.175), (0.09, -0.262, -0.175), 0.04, 0.010, "paint_yellow", up=(0, -1, 0))
    P.append(geo.box((0.30, 0.006, 0.030), (0, -0.249, -0.222), mat="hazard_stripes", name="door_hazard"))
    P.append(geo.box((0.008, 0.006, 0.22), (-0.168, -0.249, -0.050), mat=glow, name="door_led"))
    # top press head, hydraulic pistons, pump motor, hoses
    P.append(geo.box((0.40, 0.210, 0.090), (0, -0.130, 0.235), mat=chassis, bevel=0.014, seg=2, name="press_head"))
    P.append(geo.box((0.30, 0.006, 0.050), (-0.04, -0.2375, 0.235), mat="vent_grille", bevel=0.002, name="head_vent"))
    P += gauge(COMP_GAUGE, (0, -1, 0.0), 0.038, glow, needle=[25, 55, 85][v], name="pressure")
    pr = 0.017 + 0.003 * v
    for sx in (-1, 1):
        P += C.piston((sx * 0.218, -0.135, 0.262), (sx * 0.218, -0.135, -0.16), pr, split=0.5)
        P.append(geo.box((0.040, 0.050, 0.030), (sx * 0.208, -0.135, 0.262), mat="dark_metal", bevel=0.006, name="piston_lug"))
        P.append(geo.box((0.040, 0.050, 0.030), (sx * 0.208, -0.135, -0.16), mat="dark_metal", bevel=0.006, name="piston_lug"))
    P.append(geo.cyl(0.042, 0.240, (0, -0.110, 0.312), (0, 90, 0), accent, sides=24, bevel=0.006, seg=2, name="pump"))
    for k in range(6):
        P.append(geo.ring(0.047, 0.041, 0.006, (-0.075 + 0.030 * k, -0.110, 0.312), (0, 90, 0), "aluminum", sides=24, name="pump_fin"))
    for sx in (-1, 1):
        P.append(geo.cyl(0.046, 0.012, (sx * 0.122, -0.110, 0.312), (0, 90, 0), "paint_charcoal", sides=24, bevel=0.003, name="pump_cap"))
        P.append(geo.torus(0.028, 0.0035, (sx * 0.129, -0.110, 0.312), (0, 90, 0), glow, sides=20, ring_sides=5, name="pump_glow"))
        P += C.hose_with_rings([(sx * 0.10, -0.080, 0.330), (sx * 0.16, -0.060, 0.330), (sx * 0.215, -0.090, 0.300),
                                (sx * 0.218, -0.110, 0.278)], 0.008, "rubber", "dark_metal", 2, (1, 2))
    # bottom output hatch, side handles, coolant / second gauge on higher tiers
    P.append(geo.box((0.30, 0.18, 0.030), (0, -0.135, -0.262), mat="dark_metal", bevel=0.008, seg=2, name="output_hatch"))
    P.append(geo.box((0.32, 0.020, 0.024), (0, -0.233, -0.262), mat="hazard_stripes", name="hatch_hazard"))
    for sx in (-1, 1):
        P += C.handrail((sx * 0.200, -0.200, -0.10), (sx * 0.200, -0.200, 0.08), 0.04, 0.011, "paint_yellow", up=(sx, 0, 0))
    if v >= 1:
        P.append(geo.cyl(0.032, 0.20, (0.120, -0.252, -0.050), (0, 0, 0), "paint_blue", sides=18, bevel=0.008, seg=1, name="coolant"))
        P.append(geo.cyl(0.033, 0.010, (0.120, -0.252, -0.050), (0, 0, 0), glow, sides=18, name="coolant_band"))
        P += gauge((-0.105, -0.252, 0.236), (0, -1, 0), 0.026, "emissive_amber", "screen_amber", needle=-30, name="temp")
    if v == 2:
        for sx in (-1, 1):
            P.append(geo.box((0.006, 0.006, 0.36), (sx * 0.2015, -0.240, -0.03), mat=glow, name="t3_strip"))
    return geo.join(P, "compactor")


# =====================================================================================
# 9. Deployable magnetic beacon
# =====================================================================================

BEACON_TOP = 1.75          # top of the status light (Blender z)
BEACON_FOOT_Z = -0.65
BEACON_CAGE_R = 0.52
BEACON_COILS = [[0.62, 0.92, 1.22], [0.58, 0.82, 1.06, 1.30], [0.56, 0.76, 0.96, 1.16, 1.36]]


@family("Equip_MagBeacon", "Equipment", "equip:beacon", variants=3, budget=(4000, 30000), pivot=None, lods=(1.0, 0.45, 0.18),
        views=((35, 15), (200, 30)), render_res=(560, 720),
        notes="Magnetic beacon, origin = centre of the collection cage (cage radius %.2f, Unity y -0.35..0.35). Feet at Unity y "
              "%.2f (3 legs, radius 0.95), status light top y %.2f; coil centres (Unity y): V0 %s, V1 %s, V2 %s."
              % (BEACON_CAGE_R, BEACON_FOOT_Z, BEACON_TOP, BEACON_COILS[0], BEACON_COILS[1], BEACON_COILS[2]))
def mag_beacon(v, seed):
    P = []
    accent = ["paint_orange", "paint_orange", "paint_yellow"][v]
    glow = "emissive_cyan"
    rc = BEACON_CAGE_R
    # base hub under the cage (octagonal), orange band
    P.append(geo.lathe([(0, -0.52), (0.22, -0.52), (0.26, -0.48), (0.26, -0.38), (0.20, -0.34), (0, -0.34)], (0, 0, 0), (0, 0, 0),
                       "paint_charcoal", 8, "hub", arc_start=22.5, bevel=0.012, seg=2))
    P.append(geo.ring(0.268, 0.24, 0.05, (0, 0, -0.43), mat=accent, sides=8, arc_start=22.5, name="hub_band"))
    # collection cage: rings, bars, grated floor, caught debris
    P.append(geo.torus(rc, 0.028, (0, 0, -0.34), mat="paint_white", sides=40, ring_sides=8, name="cage_ring_lo"))
    P.append(geo.torus(rc, 0.024, (0, 0, 0.34), mat="paint_white", sides=40, ring_sides=8, name="cage_ring_hi"))
    P.append(geo.torus(rc, 0.012, (0, 0, 0.0), mat=accent, sides=40, ring_sides=6, name="cage_ring_mid"))
    for k in range(12):
        a = 2 * math.pi * k / 12
        P.append(rod((math.cos(a) * rc, math.sin(a) * rc, -0.34), (math.cos(a) * rc, math.sin(a) * rc, 0.34), 0.014, "steel", sides=8,
                     name="cage_bar"))
    P.append(geo.cyl(rc - 0.01, 0.03, (0, 0, -0.335), mat="floor_grating", sides=32, name="cage_floor"))
    P.append(geo.torus(rc * 0.55, 0.010, (0, 0, -0.318), mat=glow, sides=32, ring_sides=5, name="floor_glow"))
    rng = random.Random(seed)
    for k in range(7 + 2 * v):
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(0.18, 0.40)
        s = rng.uniform(0.06, 0.12)
        P.append(geo.box((s, s * rng.uniform(0.5, 1.4), s * 0.35), (math.cos(a) * r, math.sin(a) * r, -0.30 + s * 0.2),
                         (rng.uniform(-30, 30), rng.uniform(-30, 30), rng.uniform(0, 180)),
                         rng.choice(["aluminum_raw", "paint_white_worn", "solar_cell_damaged", "titanium", "gold_foil"]),
                         bevel=0.006, seg=1, name="caught"))
    # mast + electronics collar (orange / white panels with vents)
    P.append(geo.cyl(0.055, 2.02, (0, 0, 0.62), mat="paint_charcoal", sides=16, bevel=0.01, seg=1, name="mast"))
    for k in range(4):
        a = 90 * k
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        P.append(geo.box((0.05, 0.16, 0.18), d * 0.10, (0, 0, a), accent if k % 2 else "paint_white", bevel=0.012, seg=2,
                         name="collar_panel"))
        geo.transform(P[-1], loc=(0, 0, 0.44))
        P.append(geo.box((0.006, 0.10, 0.08), d * 0.128 + Vector((0, 0, 0.44)), (0, 0, a), "vent_grille", name="collar_vent"))
        P.append(geo.box((0.006, 0.03, 0.02), d * 0.128 + Vector((0, 0, 0.51)), (0, 0, a), glow, name="collar_led"))
    # stacked toroidal coils: white housing, copper winding on the inside, cyan equator ring, dark spacers
    zs = BEACON_COILS[v]
    for z in zs:
        P.append(geo.torus(0.215, 0.062, (0, 0, z), mat="paint_white", sides=40, ring_sides=12, name="coil_housing"))
        P.append(geo.torus(0.152, 0.030, (0, 0, z), mat="copper", sides=32, ring_sides=8, name="coil_winding"))
        P.append(geo.torus(0.279, 0.011, (0, 0, z), mat=glow, sides=40, ring_sides=6, name="coil_glow"))
        P.append(geo.cyl(0.085, 0.10, (0, 0, z), mat="dark_metal", sides=16, bevel=0.01, seg=1, name="coil_hub"))
        for k in range(4):
            a = math.radians(45 + 90 * k)
            P.append(geo.box((0.10, 0.026, 0.02), (math.cos(a) * 0.12, math.sin(a) * 0.12, z), (0, 0, math.degrees(a)), "dark_metal",
                             name="coil_spoke"))
    for z0, z1 in zip(zs[:-1], zs[1:]):
        P.append(geo.cyl(0.07, (z1 - z0) - 0.10, (0, 0, (z0 + z1) / 2), mat=accent, sides=16, bevel=0.008, seg=1, name="spacer"))
    # top: cap, status light dome with guard, antenna
    zt = zs[-1] + 0.10
    P.append(geo.lathe([(0, zt), (0.10, zt), (0.11, zt + 0.04), (0.08, 1.60), (0, 1.60)], (0, 0, 0), (0, 0, 0), "paint_white", 16,
                       "top_cap", bevel=0.006, seg=1))
    P.append(geo.cyl(0.075, 0.04, (0, 0, 1.62), mat="paint_charcoal", sides=16, name="light_base"))
    P.append(geo.sphere(0.065, (0, 0, 1.655), mat="emissive_amber", seg_u=16, seg_v=8, scale=(1, 1, 1.4), name="status_light"))
    for k in range(3):
        a = 2 * math.pi * k / 3
        P.append(geo.sweep([(math.cos(a) * 0.07, math.sin(a) * 0.07, 1.64), (math.cos(a) * 0.085, math.sin(a) * 0.085, 1.72),
                            (0, 0, BEACON_TOP - 0.008)], 0.006, "steel", sides=6, smooth=3, name="light_guard"))
    P += C.antenna_rod((0.06, 0.0, 1.60), (0.25, 0, 1), 0.22, r=0.006, tip="emissive_red")
    # three folding stabiliser legs with fins, pistons and magnetic foot pads
    for k in range(3):
        a = math.radians(90 + 120 * k)
        d = Vector((math.cos(a), math.sin(a), 0))
        hinge = d * 0.26 + Vector((0, 0, -0.46))
        foot = d * 0.95 + Vector((0, 0, BEACON_FOOT_Z + 0.04))
        P.append(geo.box((0.09, 0.08, 0.10), hinge, (0, 0, math.degrees(a)), "dark_metal", bevel=0.012, seg=1, name="leg_hinge"))
        P.append(plank(hinge, foot, 0.07, 0.06, "paint_white", normal=(0, 0, 1), bevel=0.012, seg=2, name="leg"))
        fin = geo.prism([(0.0, 0.0), (0.58, -0.10), (0.60, 0.02), (0.15, 0.28)], 0.014, (0, 0, 0), mat=accent, plane="XZ",
                        bevel=0.004, seg=1, name="fin")
        geo.transform(fin, rot=(0, 0, math.degrees(a)))
        geo.transform(fin, loc=hinge + Vector((0, 0, 0.02)))
        P.append(fin)
        P += C.piston(d * 0.18 + Vector((0, 0, -0.30)), d * 0.62 + Vector((0, 0, -0.56)), 0.018, split=0.5)
        P.append(geo.cyl(0.10, 0.03, foot + Vector((0, 0, -0.025)), mat="paint_charcoal", sides=20, bevel=0.008, seg=1, name="foot"))
        P.append(geo.torus(0.07, 0.008, foot + Vector((0, 0, -0.040)), mat=glow, sides=20, ring_sides=4, name="foot_glow"))
    ob = geo.join(P, "mag_beacon")
    geo.wear_swap(ob, seed, 0.2)
    return ob


# =====================================================================================
# 10. Hauler drone (under-slung cargo pod)
# =====================================================================================

@family("Drone_Hauler", "Drones", "drone:hauler", variants=1, budget=(3000, 16000), max_dim=1.6, lods=(1.0, 0.4),
        views=((35, 22), (210, 12)), render_res=(640, 480),
        notes="Transport drone, ~1.5x Drone_Collector (largest side 1.6 m), forward = Unity +Z, centred on its bounds. "
              "Long hull, four ducted fans on two outrigger beams, under-slung cargo pod held by four clamp arms.")
def drone_hauler(v, seed):
    P = []
    glow = "emissive_cyan"
    # hull: chamfered box, nose sensor head, top fairing, rear thrusters
    P.append(geo.prism(geo.chamfer_rect(0.46, 0.26, 0.07), 0.90, (0, 0, 0.05), mat="paint_white", plane="XZ", bevel=0.020, seg=2,
                       name="hull"))
    P.append(geo.prism(geo.chamfer_rect(0.47, 0.16, 0.04), 0.06, (0, 0.30, 0.03), mat="paint_charcoal", plane="XZ", bevel=0.006,
                       name="hull_band"))
    P.append(geo.prism(geo.chamfer_rect(0.47, 0.16, 0.04), 0.06, (0, -0.30, 0.03), mat="paint_charcoal", plane="XZ", bevel=0.006,
                       name="hull_band"))
    nose = [(0.0, 0.45), (0.19, 0.45), (0.17, 0.52), (0.12, 0.575), (0.0, 0.59)]
    P.append(geo.lathe(nose, (0, 0, 0.05), (-90, 0, 0), "paint_charcoal", 8, "nose", arc_start=22.5, bevel=0.008, seg=1))
    P.append(geo.lathe([(0.188, 0.452), (0.198, 0.456), (0.198, 0.478), (0.184, 0.482)], (0, 0, 0.05), (-90, 0, 0), "paint_orange", 8,
                       "nose_band", arc_start=22.5, close_start=False, close_end=False))
    P.append(geo.box((0.20, 0.02, 0.045), (0, 0.58, 0.07), mat="glass_dark", bevel=0.006, name="visor"))
    P.append(geo.box((0.16, 0.012, 0.012), (0, 0.592, 0.07), mat=glow, name="eye_strip"))
    P.append(geo.box((0.20, 0.50, 0.05), (0, -0.04, 0.20), mat="paint_charcoal", bevel=0.018, seg=2, name="fairing"))
    P.append(geo.box((0.14, 0.24, 0.006), (0, -0.06, 0.228), mat="vent_grille", name="fairing_vent"))
    P += C.antenna_rod((0.06, -0.26, 0.225), (0, -0.2, 1), 0.16, r=0.006, tip="emissive_red")
    for sx in (-1, 1):
        P.append(geo.box((0.006, 0.60, 0.035), (sx * 0.232, 0.0, 0.10), mat="paint_orange", name="side_stripe"))
        P.append(geo.box((0.006, 0.20, 0.012), (sx * 0.233, 0.0, 0.0), mat=glow, name="side_glow"))
        P += C.nozzle((sx * 0.10, -0.45, 0.05), (0, -1, 0), 0.025, 0.055, 0.08, mat="titanium", sides=14)
        P.append(geo.torus(0.053, 0.006, (sx * 0.10, -0.53, 0.05), (90, 0, 0), glow, sides=16, ring_sides=4, name="thr_glow"))
    # outriggers + four ducted fans
    for y in (-0.30, 0.30):
        P.append(geo.box((1.12, 0.07, 0.06), (0, y, 0.10), mat="dark_metal", bevel=0.015, seg=2, name="outrigger"))
        for sx in (-1, 1):
            c = Vector((sx * 0.60, y, 0.10))
            P.append(geo.ring(0.185, 0.155, 0.11, c, mat="paint_white", sides=28, bevel=0.012, seg=1, name="duct"))
            P.append(geo.ring(0.190, 0.180, 0.03, c + Vector((0, 0, -0.03)), mat="paint_orange", sides=28, name="duct_band"))
            P.append(geo.torus(0.170, 0.006, c + Vector((0, 0, 0.057)), mat=glow, sides=28, ring_sides=4, name="duct_glow"))
            P.append(geo.cyl(0.035, 0.05, c, mat="steel", sides=12, name="fan_hub"))
            for b in range(4):
                ba = math.pi * b / 2 + (0.4 if sx > 0 else 0.0)
                P.append(geo.box((0.12, 0.032, 0.006), c + Vector((math.cos(ba) * 0.085, math.sin(ba) * 0.085, 0)),
                                 (14, 0, math.degrees(ba)), "plastic_dark", name="blade"))
            for k in range(3):
                a = math.radians(90 * k + (0 if sx > 0 else 180) - 90)
                P.append(geo.box((0.15, 0.012, 0.012), c + Vector((math.cos(a) * 0.08, math.sin(a) * 0.08, -0.04)), (0, 0, math.degrees(a)),
                                 "dark_metal", name="duct_strut"))
    # under-slung cargo pod and clamp
    P.append(geo.box((0.30, 0.40, 0.05), (0, 0, -0.105), mat="paint_charcoal", bevel=0.012, seg=2, name="clamp_plate"))
    P.append(geo.box((0.10, 0.10, 0.03), (0, 0, -0.14), mat="dark_metal", bevel=0.008, name="clamp_head"))
    pod_c = Vector((0, 0, -0.37))
    P.append(geo.box((0.56, 0.80, 0.34), pod_c, mat="paint_white", bevel=0.025, seg=2, name="pod"))
    for y in (-0.36, -0.12, 0.12, 0.36):
        P.append(geo.box((0.58, 0.035, 0.36), pod_c + Vector((0, y, 0)), mat="paint_orange", bevel=0.010, seg=1, name="pod_rib"))
    for sx in (-1, 1):
        P.append(geo.box((0.006, 0.60, 0.022), pod_c + Vector((sx * 0.282, 0, 0.08)), mat=glow, name="pod_glow"))
        P.append(geo.box((0.006, 0.18, 0.10), pod_c + Vector((sx * 0.282, 0.24, -0.06)), mat="hazard_stripes", name="pod_hazard"))
    P.append(geo.box((0.40, 0.006, 0.20), pod_c + Vector((0, 0.403, 0)), mat="marking_chevrons", name="pod_front", uv="fit_xz"))
    for sx in (-1, 1):
        for sy in (-1, 1):
            top = Vector((sx * 0.13, sy * 0.17, -0.12))
            side = Vector((sx * 0.30, sy * 0.24, -0.25))
            P.append(plank(top, side, 0.04, 0.03, "dark_metal", normal=(0, 0, 1), bevel=0.008, name="clamp_arm"))
            P.append(plank(side, side + Vector((0, 0, -0.10)), 0.04, 0.035, "paint_orange", normal=(sx, 0, 0), bevel=0.008,
                           name="clamp_jaw"))
            P += C.piston(Vector((sx * 0.08, sy * 0.12, -0.10)), side + Vector((-sx * 0.04, 0, 0.03)), 0.010, split=0.5)
    return geo.join(P, "drone_hauler")


# =====================================================================================
# 11. Dismantler drone (two manipulator arms: saw head + gripper)
# =====================================================================================

@family("Drone_Dismantler", "Drones", "drone:dismantler", variants=1, budget=(3000, 16000), max_dim=1.35, lods=(1.0, 0.4),
        views=((35, 22), (210, 15)), render_res=(640, 480),
        notes="Dismantling drone, ~1.3x Drone_Collector (largest side 1.35 m), forward = Unity +Z, centred on its bounds. "
              "Right arm (+X) = circular saw cutter head, left arm (-X) = 3-finger gripper, both reaching forward.")
def drone_dismantler(v, seed):
    P = []
    glow = "emissive_cyan"
    # compact octagonal hull, hazard band, sensor face
    hull = [(0.0, -0.13), (0.19, -0.13), (0.25, -0.07), (0.25, 0.05), (0.19, 0.13), (0.0, 0.15)]
    P.append(geo.lathe(hull, (0, 0, 0), (0, 0, 0), "paint_white", 8, "hull", arc_start=22.5, bevel=0.012, seg=2))
    P.append(geo.ring(0.258, 0.24, 0.06, (0, 0, -0.03), mat="hazard_stripes", sides=8, arc_start=22.5, name="hazard_band"))
    P.append(geo.cyl(0.17, 0.03, (0, 0, -0.14), mat="paint_charcoal", sides=8, name="belly"))
    P.append(geo.box((0.20, 0.08, 0.12), (0, 0.24, 0.02), mat="paint_charcoal", bevel=0.02, seg=2, name="face"))
    P.append(geo.box((0.16, 0.012, 0.05), (0, 0.283, 0.04), mat="glass_dark", bevel=0.005, name="visor"))
    P.append(geo.box((0.05, 0.006, 0.018), (0, 0.290, 0.04), mat=glow, name="eye"))
    for sx in (-1, 1):
        P.append(geo.cyl(0.022, 0.012, (sx * 0.06, 0.286, -0.015), (90, 0, 0), "emissive_white", sides=14, name="spot"))
    P.append(geo.box((0.18, 0.18, 0.012), (0, -0.02, 0.152), mat="vent_grille", name="top_vent"))
    P += C.antenna_rod((-0.10, -0.12, 0.14), (0, 0, 1), 0.14, r=0.005, tip="emissive_amber")
    # side ducts + rear duct
    for sx in (-1, 1):
        c = Vector((sx * 0.44, -0.04, 0.02))
        P.append(plank((sx * 0.22, -0.04, 0.02), c - Vector((sx * 0.15, 0, 0)), 0.06, 0.05, "dark_metal", bevel=0.012, name="duct_arm"))
        P.append(geo.ring(0.165, 0.135, 0.10, c, mat="paint_charcoal", sides=24, bevel=0.010, seg=1, name="duct"))
        P.append(geo.ring(0.168, 0.150, 0.03, c + Vector((0, 0, 0.03)), mat="paint_orange", sides=24, name="duct_band"))
        P.append(geo.torus(0.150, 0.005, c + Vector((0, 0, 0.052)), mat=glow, sides=24, ring_sides=4, name="duct_glow"))
        P.append(geo.cyl(0.03, 0.05, c, mat="steel", sides=12, name="hub"))
        for b in range(3):
            ba = 2 * math.pi * b / 3
            P.append(geo.box((0.11, 0.03, 0.006), c + Vector((math.cos(ba) * 0.075, math.sin(ba) * 0.075, 0)), (12, 0, math.degrees(ba)),
                             "plastic_dark", name="blade"))
    rc = Vector((0, -0.40, 0.04))
    P.append(plank((0, -0.20, 0.04), rc + Vector((0, 0.10, 0)), 0.05, 0.05, "dark_metal", bevel=0.01, name="tail_boom"))
    P.append(geo.ring(0.11, 0.09, 0.07, rc, (90, 0, 0), "paint_white", sides=20, bevel=0.008, seg=1, name="tail_duct"))
    P.append(geo.torus(0.10, 0.004, rc + Vector((0, -0.036, 0)), (90, 0, 0), glow, sides=20, ring_sides=4, name="tail_glow"))
    P.append(geo.prism([(-0.30, 0.0), (-0.46, 0.0), (-0.44, 0.16), (-0.36, 0.16)], 0.012, (0, 0, 0.08), mat="paint_orange",
                       plane="YZ", bevel=0.004, name="tail_fin"))
    # arms
    for sx in (-1, 1):
        sh = Vector((sx * 0.17, 0.20, -0.06))
        el = Vector((sx * 0.25, 0.44, 0.05))
        wr = Vector((sx * 0.17, 0.66, -0.07))
        P.append(geo.sphere(0.055, sh, mat="paint_charcoal", seg_u=16, seg_v=8, name="shoulder"))
        P.append(geo.cyl(0.045, 0.06, sh + Vector((sx * 0.03, 0, 0)), (0, 90, 0), "dark_metal", sides=16, name="shoulder_motor"))
        P.append(plank(sh, el, 0.07, 0.06, "paint_white", normal=(0, 0, 1), bevel=0.014, seg=2, name="upper_arm"))
        P.append(plank(sh.lerp(el, 0.25), sh.lerp(el, 0.65), 0.074, 0.02, "hazard_stripes", normal=(0, 0, 1), name="arm_hazard"))
        geo.transform(P[-1], loc=(0, 0, 0.022))
        P.append(geo.cyl(0.042, 0.09, el, (0, 90, 0), "paint_orange", sides=18, bevel=0.008, seg=1, name="elbow"))
        P.append(geo.cyl(0.020, 0.095, el, (0, 90, 0), "chrome", sides=12, name="elbow_pin"))
        P.append(plank(el, wr, 0.055, 0.05, "paint_charcoal", normal=(0, 0, 1), bevel=0.012, seg=2, name="forearm"))
        P += C.piston(sh + Vector((0, 0.03, -0.05)), el.lerp(wr, 0.35) + Vector((0, 0, -0.035)), 0.012, split=0.5)
        P.append(geo.cyl(0.035, 0.05, wr, C.rot_to(wr - el), "dark_metal", sides=16, bevel=0.006, seg=1, name="wrist"))
        P.append(geo.torus(0.036, 0.004, wr, C.rot_to(wr - el), glow, sides=16, ring_sides=4, name="wrist_glow"))
    # right tool: circular saw (axis X) with orange guard
    sc = Vector((0.17, 0.75, -0.10))
    P.append(geo.box((0.05, 0.10, 0.05), Vector((0.17, 0.70, -0.085)), mat="paint_charcoal", bevel=0.01, name="saw_motor"))
    P.append(geo.prism(star(sc.y, sc.z, 0.085, 0.074, 24, hook=0.06), 0.006, (sc.x - 0.02, 0, 0), mat="steel", plane="YZ",
                       name="saw_blade"))
    P.append(geo.cyl(0.03, 0.03, sc + Vector((-0.005, 0, 0)), (0, 90, 0), "chrome", sides=16, name="saw_hub"))
    P.append(geo.lathe([(0.093, -0.025), (0.093, 0.025)], sc + Vector((-0.02, 0, 0)), (0, 90, 0), "paint_orange", 24, "saw_guard",
                       arc=200.0, arc_start=-10.0, close_start=False, close_end=False))
    P.append(geo.box((0.006, 0.05, 0.012), sc + Vector((0.008, -0.03, 0.06)), mat="emissive_orange", name="saw_led"))
    # left tool: three-finger gripper
    gc = Vector((-0.17, 0.72, -0.09))
    P.append(geo.cyl(0.05, 0.05, gc, (90, 0, 0), "paint_charcoal", sides=16, bevel=0.008, seg=1, name="gripper_palm"))
    P.append(geo.cyl(0.022, 0.006, gc + Vector((0, 0.027, 0)), (90, 0, 0), glow, sides=14, name="gripper_eye"))
    for k in range(3):
        a = math.radians(90 + 120 * k)
        d = Vector((math.cos(a), 0, math.sin(a)))
        p0 = gc + d * 0.04 + Vector((0, 0.01, 0))
        p1 = gc + d * 0.075 + Vector((0, 0.07, 0))
        p2 = gc + d * 0.045 + Vector((0, 0.13, 0))
        P.append(geo.sweep([p0, p1, p2], 0.012, "steel", sides=8, smooth=3, name="finger"))
        P.append(geo.sphere(0.016, p1, mat="paint_orange", seg_u=10, seg_v=6, name="knuckle"))
        P.append(geo.sphere(0.012, p2, mat="rubber", seg_u=10, seg_v=6, name="finger_tip"))
    return geo.join(P, "drone_dismantler")


# =====================================================================================
# 12. Orbital recycling station + rotating ring
# =====================================================================================

ST_SPINE_R = 2.6
ST_CH = {"A": (2.0, 10.0), "B": (-10.0, -2.0)}  # processing chambers (Blender y ranges), radius 6.6 (octagon)
ST_CH_R = 6.6
ST_WIN_X = ST_CH_R * math.cos(math.radians(22.5)) + 0.22
ST_WINDOWS = [(sx * ST_WIN_X, (y0 + y1) / 2, 0.0) for (y0, y1) in (ST_CH["A"], ST_CH["B"]) for sx in (1, -1)]
# intake bays: (name, centre, facing) - bays are 7 x 7 x 7 m, open on the facing side
ST_BAYS = [("front", (0.0, 27.5, 0.0), (0, 1, 0)), ("right", (17.0, 14.0, 0.0), (1, 0, 0)), ("left", (-17.0, -14.0, 0.0), (-1, 0, 0))]
ST_BAY = 7.0
ST_CONVEYORS = {
    "front": [(0.0, 24.0, 4.2), (0.0, 10.0, 4.2)],
    "right": [(13.5, 14.0, 0.0), (4.5, 14.0, 0.0), (4.5, 10.0, 0.0)],
    "left": [(-13.5, -14.0, 0.0), (-4.5, -14.0, 0.0), (-4.5, -10.0, 0.0)],
}
ST_RING_R = (13.6, 16.2)  # rotating ring inner / outer radius, |y| < 1.4


def _bay_mouth(c, f):
    return tuple(c[i] + f[i] * ST_BAY / 2 for i in range(3))


def _station_notes():
    mouths = "; ".join("%s %s facing %s" % (n, uf(_bay_mouth(c, f), 2), uf(f, 0)) for n, c, f in ST_BAYS)
    wins = "; ".join(uf(w, 2) for w in ST_WINDOWS)
    conv = "; ".join("%s: %s" % (n, " -> ".join(uf(p, 2) for p in pts)) for n, pts in ST_CONVEYORS.items())
    return ("Orbital recycler, origin = station centre, spine along Unity Z. Intake bay mouths (7 x 7 m openings): %s. "
            "Furnace windows (2.8 x 1.8 m, chamber A z 2..10, B z -10..-2): %s. Conveyor paths (bay -> chamber; the front bay first rises from (0, 0, 24) to the start point on a vertical truss): %s. "
            "Rotating ring = separate family Station_RecyclerRing (same origin, axis Unity Z, |z| < 1.4)."
            % (mouths, wins, conv))


def truss(p0, p1, wd, mat="aluminum", r=0.12, bay=2.6, belt="floor_plate", lights=True):
    a, b = Vector(p0), Vector(p1)
    d = b - a
    L = d.length
    dn = d.normalized()
    up = Vector((0, 0, 1)) if abs(dn.z) < 0.9 else Vector((1, 0, 0))
    s1 = dn.cross(up).normalized()
    s2 = s1.cross(dn).normalized()
    h = wd / 2
    cs = [s1 * h + s2 * h, -s1 * h + s2 * h, -s1 * h - s2 * h, s1 * h - s2 * h]
    P = [rod(a + c, b + c, r, mat, sides=6, name="truss_long") for c in cs]
    n = max(1, int(L / bay))
    for i in range(n + 1):
        q = a + d * (i / n)
        for k in range(4):
            P.append(rod(q + cs[k], q + cs[(k + 1) % 4], r * 0.8, mat, sides=6, name="truss_frame"))
    for i in range(n):
        q0, q1 = a + d * (i / n), a + d * ((i + 1) / n)
        for k in range(4):
            c0, c1 = (cs[k], cs[(k + 1) % 4]) if i % 2 == 0 else (cs[(k + 1) % 4], cs[k])
            P.append(rod(q0 + c0, q1 + c1, r * 0.6, mat, sides=5, name="truss_diag"))
    if belt:
        P.append(geo.box((wd * 0.78, L, 0.12), (a + b) * 0.5 - s2 * (h * 0.55), C.orient_to(s2, dn), belt, name="belt"))
        for i in range(n):
            q = a + d * ((i + 0.5) / n)
            P.append(geo.box((wd * 0.70, 0.12, 0.06), q - s2 * (h * 0.55) + s2 * 0.07, C.orient_to(s2, dn), "paint_yellow",
                             name="belt_mark"))
    if lights:
        for i in range(n + 1):
            q = a + d * (i / n)
            P.append(geo.box((0.22, 0.22, 0.22), q + cs[0], (0, 0, 0), "emissive_cyan", name="truss_light"))
    return P


def intake_bay(accent="paint_orange"):
    """7 m intake airlock/dock bay in local space: centred at the origin, mouth (opening) facing +Y, doors swung open."""
    P = []
    S = ST_BAY
    t = 0.45
    h = S / 2
    P.append(geo.box((S, t, S), (0, -h + t / 2, 0), mat="paint_white", bevel=0.12, seg=1, name="bay_back"))
    for sz in (-1, 1):
        P.append(geo.box((S, S, t), (0, 0, sz * (h - t / 2)), mat="paint_white", bevel=0.12, seg=1, name="bay_wall"))
    for sx in (-1, 1):
        P.append(geo.box((t, S, S), (sx * (h - t / 2), 0, 0), mat="paint_white", bevel=0.12, seg=1, name="bay_wall"))
    # dark interior lining, grated floor, guide lights, receiver hatch on the back wall
    li = S - 2 * t
    for sz in (-1, 1):
        P.append(geo.box((li, S - t, 0.06), (0, t / 2, sz * (h - t - 0.03)), mat="paint_charcoal", name="lining"))
    for sx in (-1, 1):
        P.append(geo.box((0.06, S - t, li), (sx * (h - t - 0.03), t / 2, 0), mat="paint_charcoal", name="lining"))
        P.append(geo.box((0.10, S - t - 0.6, 0.14), (sx * (h - t - 0.08), t / 2, -h + t + 0.5), mat="emissive_cyan", name="guide_light"))
        P.append(geo.box((0.10, S - t - 0.6, 0.14), (sx * (h - t - 0.08), t / 2, h - t - 0.5), mat="emissive_white", name="bay_light"))
    P.append(geo.box((li, 0.06, li), (0, -h + t + 0.03, 0), mat="paint_charcoal", name="lining"))
    P.append(geo.box((li - 0.4, S - t - 0.4, 0.08), (0, t / 2, -h + t + 0.1), mat="floor_grating", name="bay_floor"))
    P.append(geo.cyl(1.5, 0.2, (0, -h + t + 0.12, 0), (90, 0, 0), "dark_metal", sides=24, name="receiver"))
    P.append(geo.torus(1.5, 0.08, (0, -h + t + 0.22, 0), (90, 0, 0), "emissive_cyan", sides=24, ring_sides=5, name="receiver_glow"))
    # orange mouth frame with hazard faces, open doors (top and bottom leaves swung out)
    fw = 0.6
    for sz in (-1, 1):
        P.append(geo.box((S + 0.6, fw, fw), (0, h - fw / 2 + 0.1, sz * (h + 0.05)), mat=accent, bevel=0.1, seg=1, name="mouth_frame"))
        P.append(geo.box((S + 0.4, 0.04, fw - 0.15), (0, h + 0.42, sz * (h + 0.05)), mat="hazard_stripes", name="mouth_hazard"))
    for sx in (-1, 1):
        P.append(geo.box((fw, fw, S + 0.6), (sx * (h + 0.05), h - fw / 2 + 0.1, 0), mat=accent, bevel=0.1, seg=1, name="mouth_frame"))
        P.append(geo.box((fw - 0.15, 0.04, S - 0.4), (sx * (h + 0.05), h + 0.42, 0), mat="hazard_stripes", name="mouth_hazard"))
        for sz in (-1, 1):
            P.append(geo.box((0.4, 0.2, 0.4), (sx * (h + 0.05), h + 0.45, sz * (h + 0.05)), mat="emissive_cyan", name="mouth_light"))
    for sz in (-1, 1):
        hinge = Vector((0, h + 0.2, sz * h))
        ang = 22.0 * sz
        dr = Vector((0, math.cos(math.radians(ang)), math.sin(math.radians(ang))))
        leaf_len = S * 0.5
        P.append(geo.box((S - 0.8, leaf_len, 0.25), hinge + dr * (leaf_len / 2 + 0.2), (ang, 0, 0), "paint_white", bevel=0.08, seg=1,
                         name="door_leaf"))
        P.append(geo.box((S - 1.2, leaf_len * 0.3, 0.05), hinge + dr * (leaf_len * 0.55) + Vector((0, 0, sz * 0.14)), (ang, 0, 0),
                         accent, name="door_stripe"))
        P.append(geo.box((S - 1.0, 0.16, 0.30), hinge + dr * (leaf_len + 0.25), (ang, 0, 0), "emissive_cyan", name="door_edge"))
        P.append(geo.cyl(0.25, S - 0.6, hinge, (0, 90, 0), "dark_metal", sides=12, name="door_hinge"))
    return P


def _oct_lathe(profile, mat, name, loc=(0, 0, 0), bevel=0.0, **kw):
    return geo.lathe(profile, loc, (-90, 0, 0), mat, 8, name, arc_start=22.5, bevel=bevel, seg=1, **kw)


@family("Station_Recycler", "Stations", "station:recycler", variants=1, budget=(20000, 120000), pivot=None,
        lods=(1.0, 0.35, 0.12), views=((35, 28), (215, 20), (300, -25)), render_res=(800, 560), notes=_station_notes())
def station_recycler(v, seed):
    P = []
    glow = "emissive_cyan"
    accent = "paint_orange"
    # ---------------- spine with bands and light rows
    P.append(_oct_lathe([(0.0, -24.5), (ST_SPINE_R, -24.5), (ST_SPINE_R, 24.5), (0.0, 24.5)], "marking_panel_lines", "spine"))
    for y in range(-22, 24, 4):
        if any(y0 - 0.5 < y < y1 + 0.5 for (y0, y1) in ST_CH.values()) or abs(y) < 2:
            continue
        P.append(_oct_lathe([(ST_SPINE_R - 0.05, y - 0.35), (ST_SPINE_R + 0.18, y - 0.3), (ST_SPINE_R + 0.18, y + 0.3),
                             (ST_SPINE_R - 0.05, y + 0.35)], "paint_charcoal", "spine_band", close_start=False, close_end=False))
        P.append(geo.box((0.3, 0.3, 0.12), (0, y + 1.2, ST_SPINE_R * math.cos(math.radians(22.5)) + 0.05), mat=glow, name="spine_light"))
    # ---------------- processing chambers (octagonal drums) with furnace windows, bands, rim lights, vents
    for key, (y0, y1) in ST_CH.items():
        R = ST_CH_R
        P.append(_oct_lathe([(0.0, y0), (R - 1.0, y0), (R, y0 + 1.0), (R, y1 - 1.0), (R - 1.0, y1), (0.0, y1)], "paint_white",
                            "chamber", bevel=0.15))
        P.append(_oct_lathe([(R - 0.05, (y0 + y1) / 2 - 0.9), (R + 0.2, (y0 + y1) / 2 - 0.8), (R + 0.2, (y0 + y1) / 2 + 0.8),
                             (R - 0.05, (y0 + y1) / 2 + 0.9)], accent, "chamber_band", close_start=False, close_end=False))
        for yy in (y0 + 1.0, y1 - 1.0):
            P.append(_oct_lathe([(R - 0.05, yy - 0.2), (R + 0.12, yy - 0.15), (R + 0.12, yy + 0.15), (R - 0.05, yy + 0.2)],
                                "paint_charcoal", "chamber_rib", close_start=False, close_end=False))
        for k in range(8):
            a = math.radians(45 * k)
            for yy, f in ((y0 - 0.06, -1), (y1 + 0.06, 1)):
                P.append(geo.box((0.4, 0.12, 0.4), (math.cos(a) * (R - 1.6), yy, math.sin(a) * (R - 1.6)), mat=glow, name="rim_light"))
        # top and bottom vent stacks (heat exhaust)
        for sz in (-1, 1):
            zf = sz * R * math.cos(math.radians(22.5))
            P.append(geo.box((2.6, 4.0, 0.5), (0, (y0 + y1) / 2, zf + sz * 0.2), mat="vent_grille", bevel=0.1, name="chamber_vent"))
            for xx in (-2.6, 2.6):
                P.append(geo.cyl(0.55, 1.2, (xx, (y0 + y1) / 2, zf + sz * 0.6), (0, 0, 0), "paint_charcoal", sides=12, bevel=0.08,
                                 name="stack"))
                P.append(geo.cyl(0.42, 0.12, (xx, (y0 + y1) / 2, zf + sz * 1.21), (0, 0, 0), "emissive_orange", sides=12, name="stack_glow"))
    for (wx, wy, wz) in ST_WINDOWS:
        sx = 1 if wx > 0 else -1
        P.append(geo.box((0.5, 3.4, 2.4), (wx - sx * 0.22, wy, wz), mat="paint_charcoal", bevel=0.12, seg=1, name="window_frame"))
        P.append(geo.box((0.2, 2.8, 1.8), (wx - sx * 0.02, wy, wz), mat="emissive_orange", name="furnace_window"))
        for k in range(4):
            P.append(geo.box((0.14, 0.14, 1.9), (wx + sx * 0.04, wy - 1.05 + 0.7 * k, wz), mat="dark_metal", name="window_bar"))
        P.append(geo.box((0.3, 3.6, 0.3), (wx - sx * 0.05, wy, wz + 1.45), mat="hazard_stripes", name="window_hazard"))
    # ---------------- intake bays + conveyor trusses (with transfer hoods at both ends)
    for name, c, f in ST_BAYS:
        rz = {(0, 1, 0): 0, (1, 0, 0): -90, (-1, 0, 0): 90}[tuple(f)]
        P += move(intake_bay(accent), loc=c, rot=(0, 0, rz))
    P += truss((0, 24.0, 0.0), (0, 24.0, 4.2), 1.2, "aluminum", r=0.10, belt=None, lights=False)
    for name, pts in ST_CONVEYORS.items():
        for a, b in zip(pts[:-1], pts[1:]):
            P += truss(a, b, 1.6, "aluminum", r=0.11)
        for p, q in ((pts[0], pts[1]), (pts[-1], pts[-2])):
            dvec = (Vector(q) - Vector(p)).normalized()
            P.append(geo.box((2.2, 2.2, 1.0), Vector(p) + dvec * 0.5, C.orient_to(dvec, (0, 0, 1)) if abs(dvec.z) < 0.9 else (0, 0, 0),
                             "paint_charcoal", bevel=0.1, seg=1, name="transfer_hood"))
        for p in pts[1:-1]:
            P.append(geo.box((2.0, 2.0, 2.0), p, mat="paint_charcoal", bevel=0.12, seg=1, name="conveyor_corner"))
            P.append(geo.box((0.3, 0.3, 0.3), Vector(p) + Vector((0, 0, 1.05)), mat=glow, name="corner_light"))
    # structural arms from the spine to the side bays (under the conveyors)
    for name, c, f in ST_BAYS[1:]:
        sx = f[0]
        P.append(plank((sx * 2.4, c[1], -1.6), (sx * (abs(c[0]) - 3.5), c[1], -1.6), 1.2, 1.0, "paint_charcoal", bevel=0.12, seg=1,
                       name="bay_arm"))
    # ---------------- storage tanks (rear) and container racks
    for sx in (-1, 1):
        for sz in (-1, 1):
            tc = (sx * 4.6, -19.0, sz * 2.4)
            prof = [(0.0, -3.0), (1.2, -2.85), (1.75, -2.3), (1.8, -1.6), (1.8, 1.6), (1.75, 2.3), (1.2, 2.85), (0.0, 3.0)]
            P.append(geo.lathe(prof, tc, (-90, 0, 0), "paint_white", 20, "tank", bevel=0.0))
            P.append(ring_ax((tc[0], tc[1], tc[2]), (0, 1, 0), 1.86, 1.75, 0.6, accent, sides=20, name="tank_band"))
            P.append(rod((sx * 2.4, -19.0, sz * 1.2), tc, 0.25, "dark_metal", sides=8, name="tank_strut"))
    for k in range(3):
        for sx in (-1, 1):
            P.append(geo.box((2.4, 5.6, 2.4), (sx * 4.2, 17.5 - 2.6 * 0.0 - k * 0.0, -4.0 - 2.5 * k), (0, 0, 0),
                             ["paint_orange", "paint_blue", "paint_white"][(k + (sx > 0)) % 3], bevel=0.12, seg=1, name="container"))
    # control / habitat module under the spine (window band, docking port, lights)
    P.append(geo.cyl(1.9, 4.6, (0, 12.6, -4.2), (90, 0, 0), "paint_white", sides=16, bevel=0.15, seg=1, name="hab_module"))
    P.append(geo.ring(1.96, 1.85, 0.5, (0, 12.6, -4.2), (90, 0, 0), "paint_orange", sides=16, name="hab_band"))
    for sx in (-1, 1):
        P.append(geo.box((0.12, 3.2, 0.35), (sx * 1.88, 12.6, -3.7), mat="emissive_white", name="hab_windows"))
    P.append(plank((0, 12.6, -2.3), (0, 12.6, -2.6), 1.4, 1.4, "paint_charcoal", name="hab_neck"))
    P.append(geo.cyl(0.9, 0.8, (0, 12.6, -6.4), (0, 0, 0), "paint_charcoal", sides=12, bevel=0.08, name="hab_port"))
    P.append(geo.torus(0.8, 0.07, (0, 12.6, -6.82), (0, 0, 0), "emissive_cyan", sides=12, ring_sides=4, name="port_glow"))
    # equipment boxes on the chambers' diagonal faces
    for key, (y0, y1) in ST_CH.items():
        for k in range(4):
            a = math.radians(45 + 90 * k)
            d = Vector((math.cos(a), 0, math.sin(a)))
            for yy in (y0 + 2.6, y1 - 2.6):
                P.append(geo.box((1.6, 1.4, 0.7), d * (ST_CH_R * math.cos(math.radians(22.5)) + 0.3) + Vector((0, yy, 0)),
                                 C.orient_to(d, (0, 1, 0)), "paint_charcoal" if k % 2 else "paint_white", bevel=0.1, seg=1, name="greeble"))
                P.append(geo.box((0.3, 0.3, 0.1), d * (ST_CH_R * math.cos(math.radians(22.5)) + 0.68) + Vector((0, yy + 0.4, 0)),
                                 C.orient_to(d, (0, 1, 0)), glow, name="greeble_light"))
    P.append(plank((-6.0, 17.5, -3.2), (6.0, 17.5, -3.2), 0.5, 0.5, "paint_charcoal", bevel=0.05, name="rack_beam"))
    P.append(plank((0, 17.5, -2.4), (0, 17.5, -9.5), 0.5, 0.5, "paint_charcoal", bevel=0.05, name="rack_post"))
    # ---------------- radiators (up / down) at y -13
    for sz in (-1, 1):
        P.append(plank((0, -13.0, sz * 2.3), (0, -13.0, sz * 5.0), 0.6, 0.6, "paint_charcoal", bevel=0.06, name="rad_boom"))
        P.append(geo.box((0.25, 6.0, 12.0), (0, -13.0, sz * 11.0), mat="radiator", bevel=0.05, seg=1, name="radiator"))
        for yy in (-16.0, -10.0):
            P.append(geo.box((0.4, 0.3, 12.2), (0, yy, sz * 11.0), mat="paint_charcoal", name="rad_frame"))
        P.append(geo.box((0.4, 6.3, 0.3), (0, -13.0, sz * 17.05), mat="paint_charcoal", name="rad_frame"))
        P.append(geo.box((0.5, 0.5, 0.5), (0, -13.0, sz * 17.3), mat="emissive_red", name="rad_beacon"))
    # ---------------- solar / energy modules at y -23
    for sx in (-1, 1):
        P += truss((sx * 2.4, -23.0, 0.0), (sx * 7.5, -23.0, 0.0), 1.0, "aluminum", r=0.08, belt=None, lights=False)
        P.append(geo.box((1.6, 1.6, 1.6), (sx * 7.6, -23.0, 0.0), mat="paint_charcoal", bevel=0.1, seg=1, name="solar_gimbal"))
        for k in range(3):
            x = sx * (9.8 + 3.3 * k)
            P.append(geo.box((3.1, 4.6, 0.12), (x, -23.0, 0.0), mat="solar_cell", name="solar_panel", uv="fit_xy"))
            P.append(geo.box((3.2, 4.7, 0.08), (x, -23.0, -0.08), mat="paint_charcoal", name="solar_back"))
        P.append(geo.box((10.2, 0.16, 0.16), (sx * 13.1, -23.0, 0.0), mat="aluminum", name="solar_spar"))
        P.append(geo.box((1.4, 1.2, 1.0), (sx * 5.0, -23.0, 1.4), mat="paint_blue", bevel=0.1, name="battery"))
        P.append(geo.box((1.42, 0.2, 0.2), (sx * 5.0, -22.4, 1.6), mat=glow, name="battery_light"))
    # ---------------- engine block and nozzles, RCS pods
    P.append(_oct_lathe([(0.0, -24.0), (3.2, -24.0), (3.6, -24.6), (3.6, -27.4), (3.2, -28.0), (0.0, -28.0)], "paint_charcoal",
                        "engine_block", bevel=0.1))
    P.append(_oct_lathe([(3.55, -26.2), (3.75, -26.1), (3.75, -25.5), (3.55, -25.4)], accent, "engine_band", close_start=False,
                        close_end=False))
    for e in ST_ENGINES:
        P += C.nozzle((e[0], -28.0, e[2]), (0, -1, 0), 0.55, 1.25, 2.4, mat="titanium", sides=20)
        P.append(geo.torus(1.24, 0.08, (e[0], e[1], e[2]), (90, 0, 0), glow, sides=20, ring_sides=5, name="engine_glow"))
    for y in (-26.0, 21.0):
        for k in range(4):
            a = math.radians(45 + 90 * k)
            d = Vector((math.cos(a), 0, math.sin(a)))
            p = d * (3.4 if y < 0 else 2.55) + Vector((0, y, 0))
            P.append(geo.box((0.9, 0.9, 0.9), p, mat="paint_white", bevel=0.12, seg=1, name="rcs_pod"))
            for dd in (d, Vector((0, 1, 0)), Vector((0, -1, 0))):
                P += C.nozzle(p + dd * 0.45, tuple(dd), 0.08, 0.18, 0.35, mat="titanium", sides=10)
            P.append(geo.box((0.2, 0.2, 0.2), p + d * 0.5, mat=glow, name="rcs_light"))
    # hub collar under the rotating ring (static part)
    P.append(_oct_lathe([(ST_SPINE_R - 0.1, -1.9), (3.1, -1.8), (3.1, 1.8), (ST_SPINE_R - 0.1, 1.9)], "paint_charcoal", "ring_bearing",
                        close_start=False, close_end=False))
    P += C.antenna_rod((0.8, 23.0, 2.4), (0, 0, 1), 3.0, r=0.06, tip="emissive_red")
    P += C.dish((-1.2, -20.0, 2.4), (0, -0.4, 1), radius=1.6, depth=0.5)
    ob = geo.join(P, "station_recycler")
    geo.wear_swap(ob, seed, 0.25)
    return ob


ST_ENGINES = [(0.0, -30.4, 1.6), (1.5, -30.4, -0.9), (-1.5, -30.4, -0.9)]   # nozzle exit centres (exit r 1.25)


@family("Station_RecyclerRing", "Stations", "station:recycler_ring", variants=1, budget=(2000, 40000), pivot=None,
        lods=(1.0, 0.35, 0.12), views=((35, 28), (120, 10)), render_res=(720, 560),
        notes="Rotating habitat/centrifuge ring of Station_Recycler: same origin (station centre); rotate about Unity Z "
              "(the spine axis, through the origin). Ring radius %.1f..%.1f m, |z| < 1.4, 4 spokes to a hub collar r 3.3."
              % ST_RING_R)
def station_ring(v, seed):
    P = []
    r0, r1 = ST_RING_R
    hw = 1.4
    P.append(geo.lathe([(r0, -hw), (r1 - 0.4, -hw), (r1, -hw + 0.4), (r1, hw - 0.4), (r1 - 0.4, hw), (r0, hw), (r0, -hw)], (0, 0, 0),
                       (-90, 0, 0), "paint_white", 48, "ring", close_start=False, close_end=False))
    P.append(geo.lathe([(r1 + 0.02, -0.5), (r1 + 0.15, -0.45), (r1 + 0.15, 0.45), (r1 + 0.02, 0.5)], (0, 0, 0), (-90, 0, 0),
                       "paint_orange", 48, "ring_band", close_start=False, close_end=False))
    for k in range(48):
        a = 2 * math.pi * (k + 0.5) / 48
        d = Vector((math.cos(a), 0, math.sin(a)))
        if k % 2 == 0:
            for wy in (0.85, -0.85):
                P.append(geo.box((0.6, 0.35, 0.12), d * (r1 * math.cos(math.pi / 48) + 0.02) + Vector((0, wy, 0)),
                                 C.orient_to(d, (0, 1, 0)), "emissive_white", name="ring_window"))
        if k % 6 == 0:
            P.append(geo.box((0.3, 0.3, 0.3), d * (r1 + 0.2), mat="emissive_cyan", name="ring_light"))
    for k in range(4):
        a = math.radians(45 + 90 * k)
        d = Vector((math.cos(a), 0, math.sin(a)))
        P.append(plank(d * 3.2, d * (r0 + 0.1), 1.1, 1.1, "paint_charcoal", normal=(0, 1, 0), bevel=0.1, seg=1, name="spoke"))
        P.append(plank(d * 5.0, d * (r0 - 1.0), 1.14, 0.2, "hazard_stripes", normal=(0, 1, 0), name="spoke_stripe"))
        geo.transform(P[-1], loc=(0, 0.57, 0))
        for t in (0.3, 0.6, 0.9):
            P.append(geo.box((0.25, 0.25, 0.25), d * (3.2 + (r0 - 3.2) * t) + Vector((0, 0.6, 0)), mat="emissive_cyan", name="spoke_light"))
    P.append(_oct_lathe([(3.15, -1.5), (3.5, -1.4), (3.5, 1.4), (3.15, 1.5)], "paint_orange", "hub_collar", close_start=False,
                        close_end=False))
    # 12 module joints (charcoal collars) and docking hatches between them, inner-face light strip
    for k in range(12):
        a0 = 30.0 * k
        dj = Vector((math.cos(math.radians(a0)), 0, -math.sin(math.radians(a0))))
        P.append(geo.box((0.8, 2 * hw + 0.24, r1 - r0 + 0.24), dj * ((r0 + r1) / 2), C.orient_to(dj, (0, 1, 0)), "paint_charcoal",
                         bevel=0.06, seg=1, name="ring_joint"))
        a = math.radians(a0 + 15.0)
        d = Vector((math.cos(a), 0, -math.sin(a)))
        P.append(geo.cyl(0.55, 0.25, d * (r1 + 0.05) + Vector((0, 0, 0)), C.rot_to(d), "paint_white", sides=12, bevel=0.05,
                         name="ring_hatch"))
        P.append(geo.torus(0.5, 0.05, d * (r1 + 0.18), C.rot_to(d), "emissive_cyan", sides=12, ring_sides=4, name="hatch_glow"))
        P.append(geo.box((0.25, 0.6, 0.12), d * (r0 - 0.03), C.orient_to(-d, (0, 1, 0)), "emissive_white", name="inner_light"))
    ob = geo.join(P, "station_ring")
    geo.wear_swap(ob, seed, 0.25)
    return ob


# =====================================================================================
# 13. Industrial salvage vessel
# =====================================================================================

SV_HULL = (-30.0, 22.0)          # hull y range
SV_HW, SV_HH = 7.0, 5.0          # hull half width / half height
SV_MOUTH = (0.0, 37.5, 0.0)      # intake maw lip centre
SV_MOUTH_R = 9.6
SV_HANGAR = (-SV_HW - 3.0, -11.0, -0.5)   # hangar bay mouth centre (opens -X)
SV_ENGINES = [(sx * 3.6, -41.0, sz * 2.4) for sz in (1, -1) for sx in (-1, 1)]   # nozzle exit centres (exit r 2.0)
SV_CRANE_BASE = [(sx * 4.6, 19.5, SV_HH) for sx in (-1, 1)]
SV_CRANE_ELBOW = [(sx * 7.0, 27.0, SV_HH + 11.0) for sx in (-1, 1)]
SV_CRANE_TIP = [(sx * 9.0, 35.0, SV_HH + 6.0) for sx in (-1, 1)]
SV_BRIDGE = (0.0, -18.1, SV_HH + 7.5)    # bridge window band centre (faces +Z, tilted 18 deg)


@family("Vessel_Salvage", "Vessels", "vessel:salvage", variants=1, budget=(20000, 120000), pivot=None,
        lods=(1.0, 0.35, 0.12), views=((35, 22), (215, 20), (300, -20)), render_res=(800, 560),
        notes="Industrial salvage ship, origin = hull centre line (Unity y 0 = hull mid-height), bow towards +Z, ~85 m long (scoop teeth z +44.4 to nozzle exits z -41). "
              "Intake maw lip centre %s, radius %.1f, axis +Z; drone hangar mouth %s (6 x 8 m opening facing -X); engine "
              "nozzle exits %s (exit radius 2.0, thrust -Z); crane claw tips %s; bridge window band centre %s."
              % (uf(SV_MOUTH, 1), SV_MOUTH_R, uf(SV_HANGAR, 1), "; ".join(uf(e, 1) for e in SV_ENGINES),
                 "; ".join(uf(t, 1) for t in SV_CRANE_TIP), uf(SV_BRIDGE, 1)))
def salvage_vessel(v, seed):
    P = []
    glow = "emissive_cyan"
    accent = "paint_orange"
    y0, y1 = SV_HULL
    hw, hh = SV_HW, SV_HH
    L = y1 - y0
    # ---------------- hull core + armour panels (sides, top, belly)
    P.append(geo.box((2 * hw, L, 2 * hh), (0, (y0 + y1) / 2, 0), mat="paint_charcoal", bevel=1.0, seg=2, name="hull"))
    nseg = 9
    seg_len = L / nseg
    for i in range(nseg):
        cy = y0 + seg_len * (i + 0.5)
        for sx in (-1, 1):
            for row, zc in enumerate((-2.1, 2.1)):
                if sx < 0 and SV_HANGAR[1] - 5 < cy < SV_HANGAR[1] + 5:
                    continue
                mat = accent if (i + row) % 4 == 1 else "paint_white"
                P.append(geo.box((0.3, seg_len - 0.35, 3.6), (sx * (hw + 0.1), cy, zc), mat=mat, bevel=0.1, seg=1, name="side_panel"))
            P.append(geo.box((0.2, seg_len - 0.6, 0.25), (sx * (hw + 0.3), cy, 0.0), mat=glow if i % 2 == 0 else "paint_charcoal",
                             name="side_line"))
        for col in (-1, 0, 1):
            if -6.5 < cy < 16.5 and col != 0:
                continue
            P.append(geo.box((4.2, seg_len - 0.35, 0.3), (col * 4.5, cy, hh + 0.1), mat="paint_white" if col else "marking_panel_lines",
                             bevel=0.1, seg=1, name="top_panel"))
            P.append(geo.box((4.2, seg_len - 0.35, 0.3), (col * 4.5, cy, -hh - 0.1), mat="paint_white", bevel=0.1, seg=1, name="belly_panel"))
    for sx in (-1, 1):
        for i in range(0, 12):
            P.append(geo.box((0.4, 0.4, 0.4), (sx * (hw + 0.25), y0 + 2 + i * 4.3, hh - 0.2), mat="emissive_red" if sx < 0 else "emissive_white",
                             name="nav_light"))
    # ---------------- intake maw: octagonal funnel, dark liner, rings, grinder, scoop jaws
    P.append(_oct_lathe([(5.8, y1 - 0.2), (6.6, y1 + 1.0), (9.4, y1 + 9.0), (10.3, SV_MOUTH[1] - 0.6), (10.3, SV_MOUTH[1])],
                        "paint_white", "maw", close_start=False, close_end=False, bevel=0.0))
    P.append(_oct_lathe([(4.2, y1 + 1.5), (5.0, y1 + 3.0), (8.6, y1 + 10.0), (9.6, SV_MOUTH[1])], "paint_charcoal", "maw_liner",
                        close_start=False, close_end=False, flip=True))
    P.append(_oct_lathe([(9.5, SV_MOUTH[1] - 0.5), (10.6, SV_MOUTH[1] - 0.5), (10.6, SV_MOUTH[1] + 0.6), (9.5, SV_MOUTH[1] + 0.6)],
                        accent, "maw_lip", close_start=False, close_end=False))
    liner = [(4.2, y1 + 1.5), (5.0, y1 + 3.0), (8.6, y1 + 10.0), (9.6, SV_MOUTH[1])]

    def liner_r(y):
        for (r0, a), (r1, b) in zip(liner[:-1], liner[1:]):
            if a <= y <= b:
                return r0 + (r1 - r0) * (y - a) / (b - a)
        return liner[-1][0]
    for y in (y1 + 4.5, y1 + 8.5, y1 + 12.5):
        P.append(geo.torus(liner_r(y) * math.cos(math.radians(22.5)) * 0.95, 0.12, (0, y, 0), (90, 0, 0), glow, sides=32,
                           ring_sides=5, name="maw_ring"))
    P.append(geo.cyl(4.4, 0.4, (0, y1 + 1.4, 0), (90, 0, 0), "dark_metal", sides=24, name="grinder_back"))
    for k in range(12):
        a = 2 * math.pi * k / 12
        P.append(geo.box((0.5, 1.2, 1.4), (math.cos(a) * 2.6, y1 + 2.0, math.sin(a) * 2.6), (0, -math.degrees(a), 0), "steel",
                         bevel=0.1, name="grinder_tooth"))
    P.append(geo.cyl(1.2, 0.6, (0, y1 + 2.0, 0), (90, 0, 0), "emissive_orange", sides=16, name="grinder_core"))
    for k in range(8):
        a = math.radians(22.5 + 45 * k)
        rad = Vector((math.cos(a), 0, math.sin(a)))
        P.append(plank(rad * 6.9 + Vector((0, y1 + 1.0, 0)), rad * 10.7 + Vector((0, SV_MOUTH[1] - 0.6, 0)), 0.8, 0.5, "paint_charcoal",
                       normal=rad, bevel=0.08, name="maw_rib"))
    # scoop jaws: long lower scoop with teeth, short upper visor
    jaw = geo.prism([(SV_MOUTH[1] - 1.0, -9.3), (SV_MOUTH[1] + 5.5, -7.6), (SV_MOUTH[1] + 5.5, -6.9), (SV_MOUTH[1] - 1.0, -8.3)], 15.0,
                    (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.15, seg=1, name="scoop")
    P.append(jaw)
    for k in range(7):
        x = -6.0 + 2.0 * k
        P.append(geo.prism([(SV_MOUTH[1] + 5.4, -7.7), (SV_MOUTH[1] + 6.9, -7.2), (SV_MOUTH[1] + 5.4, -6.9)], 0.9, (x, 0, 0),
                           mat="steel", plane="YZ", bevel=0.05, name="scoop_tooth"))
    P.append(geo.box((15.0, 0.3, 0.6), (0, SV_MOUTH[1] + 2.2, -8.4), (14, 0, 0), "hazard_stripes", name="scoop_hazard"))
    visor = geo.prism([(SV_MOUTH[1] - 1.0, 9.3), (SV_MOUTH[1] + 2.0, 8.6), (SV_MOUTH[1] + 2.0, 8.0), (SV_MOUTH[1] - 1.0, 8.4)], 14.0,
                      (0, 0, 0), mat=accent, plane="YZ", bevel=0.15, seg=1, name="visor")
    P.append(visor)
    for sx in (-1, 1):
        P += C.piston((sx * 6.0, y1 + 3.0, -6.0), (sx * 6.0, SV_MOUTH[1] + 1.5, -7.9), 0.35, split=0.5)
        P.append(geo.box((0.5, 0.5, 0.5), (sx * 7.6, SV_MOUTH[1] + 5.0, -7.3), mat="emissive_amber", name="scoop_light"))
    # ---------------- cargo hold: frame arches + stacked containers
    for y in (-6.0, 1.5, 9.0, 16.5):
        for sx in (-1, 1):
            P.append(geo.box((0.8, 0.8, 6.2), (sx * 6.6, y, hh + 3.1), mat="paint_charcoal", bevel=0.08, seg=1, name="hold_post"))
        P.append(geo.box((14.0, 0.8, 0.8), (0, y, hh + 6.2), mat=accent, bevel=0.08, seg=1, name="hold_arch"))
        P.append(geo.box((0.3, 0.3, 0.3), (0, y, hh + 6.7), mat=glow, name="arch_light"))
    rng = random.Random(seed)
    cmat = ["paint_white", "paint_orange", "paint_blue", "paint_charcoal", "paint_white", "paint_yellow"]
    for ix in (-1, 0, 1):
        for iy in range(3):
            for iz in range(2):
                if iz == 1 and rng.random() < 0.3:
                    continue
                cx, cy, cz = ix * 4.2, -2.25 + iy * 7.5, hh + 0.2 + 1.35 + iz * 2.75
                P.append(geo.box((3.9, 6.6, 2.6), (cx, cy, cz), mat=rng.choice(cmat), bevel=0.1, seg=1, name="container"))
                P.append(geo.box((3.5, 0.1, 2.2), (cx, cy + 3.32, cz), mat="paint_charcoal", name="container_door"))
                for yy in (-2.6, 0.0, 2.6):
                    P.append(geo.box((3.95, 0.25, 2.65), (cx, cy + yy, cz), mat="dark_metal", name="container_rib"))
    # ---------------- cranes
    for sx_i, sx in enumerate((-1, 1)):
        base = Vector(SV_CRANE_BASE[sx_i])
        elbow = Vector(SV_CRANE_ELBOW[sx_i])
        tip = Vector(SV_CRANE_TIP[sx_i])
        P.append(geo.cyl(1.5, 1.4, base + Vector((0, 0, 0.7)), mat="paint_white", sides=16, bevel=0.15, seg=1, name="crane_turret"))
        P.append(geo.cyl(1.55, 0.3, base + Vector((0, 0, 0.3)), mat=accent, sides=16, name="turret_band"))
        piv = base + Vector((0, 0, 1.8))
        P.append(geo.box((1.6, 1.6, 1.4), piv, mat="paint_charcoal", bevel=0.15, seg=1, name="crane_pivot"))
        P.append(plank(piv, elbow, 1.2, 1.2, accent, normal=(sx, 0, 0), bevel=0.15, seg=1, name="crane_boom"))
        P.append(plank(piv.lerp(elbow, 0.2), piv.lerp(elbow, 0.45), 1.24, 0.3, "hazard_stripes", normal=(0, -1, 1), name="boom_hazard"))
        P.append(geo.cyl(0.8, 1.5, elbow, (0, 90, 0), "paint_charcoal", sides=14, name="crane_elbow"))
        P.append(plank(elbow, tip, 0.85, 0.85, "paint_white", normal=(sx, 0, 0), bevel=0.1, seg=1, name="crane_jib"))
        P += C.piston(base + Vector((0, 1.4, 1.5)), piv.lerp(elbow, 0.55) + Vector((0, 0, -0.6)), 0.35, split=0.5)
        P.append(geo.box((1.2, 1.2, 1.0), tip, mat="paint_charcoal", bevel=0.12, seg=1, name="claw_head"))
        P.append(geo.box((0.4, 0.4, 0.4), tip + Vector((0, 0, 0.7)), mat=glow, name="claw_light"))
        for k in range(3):
            a = 2 * math.pi * k / 3
            d = Vector((math.cos(a), math.sin(a), 0))
            P.append(geo.sweep([tip + d * 0.4, tip + d * 1.2 + Vector((0, 0, -1.0)), tip + d * 0.6 + Vector((0, 0, -2.2))], 0.18, "steel",
                               sides=6, smooth=3, name="claw_finger"))
    # ---------------- drone hangar (port side): open bay with lit interior and fold-out doors
    hx, hy, hz = SV_HANGAR
    bd, bl, bh = 3.0, 8.0, 6.0
    cxh = -hw - bd / 2
    P.append(geo.box((bd, bl + 0.8, 0.4), (cxh, hy, hz + bh / 2 + 0.2), mat="paint_white", bevel=0.1, seg=1, name="hangar_roof"))
    P.append(geo.box((bd, bl + 0.8, 0.4), (cxh, hy, hz - bh / 2 - 0.2), mat="paint_white", bevel=0.1, seg=1, name="hangar_floor_s"))
    for sy in (-1, 1):
        P.append(geo.box((bd, 0.4, bh + 0.8), (cxh, hy + sy * (bl / 2 + 0.2), hz), mat="paint_white", bevel=0.1, seg=1, name="hangar_wall"))
    P.append(geo.box((0.1, bl, bh), (-hw - 0.05, hy, hz), mat="paint_charcoal", name="hangar_back"))
    P.append(geo.box((bd - 0.2, bl - 0.2, 0.1), (cxh, hy, hz - bh / 2 + 0.05), mat="floor_plate", name="hangar_deck"))
    for k in range(3):
        P.append(geo.box((bd - 0.6, 0.3, 0.1), (cxh, hy - 2.5 + 2.5 * k, hz + bh / 2 - 0.05), mat="emissive_white", name="hangar_lamp"))
        P.append(geo.torus(0.9, 0.06, (cxh + 0.2, hy - 2.5 + 2.5 * k, hz - bh / 2 + 0.12), mat=glow, sides=16, ring_sides=4, name="pad_ring"))
        P.append(geo.box((0.15, 0.15, 0.15), (hx - 0.1, hy - 3.6 + 3.6 * k, hz + bh / 2 + 0.3), mat="emissive_amber", name="bay_beacon"))
    for sz in (-1, 1):
        P.append(geo.box((0.3, bl - 0.4, 2.4), (hx - 1.2, hy, hz + sz * (bh / 2 + 1.2)), (0, sz * 35, 0), accent, bevel=0.08, name="hangar_door"))
    P.append(geo.box((0.2, bl + 0.6, 0.4), (hx + 0.1, hy, hz + bh / 2 + 0.6), mat="hazard_stripes", name="hangar_hazard"))
    # ---------------- bridge tower (rear top)
    tb = [(-4.0, -26.0), (4.0, -26.0), (3.4, -17.0), (-3.4, -17.0)]
    P.append(geo.prism([(x, y) for x, y in tb], 6.5, (0, 0, hh + 3.25), mat="paint_white", plane="XY", bevel=0.25, seg=1, name="tower"))
    P.append(geo.prism([(-3.6, -25.6), (3.6, -25.6), (3.1, -18.2), (-3.1, -18.2)], 2.0, (0, 0, hh + 7.4), mat="paint_charcoal",
                       plane="XY", bevel=0.2, seg=1, name="bridge"))
    P.append(geo.box((5.6, 0.2, 1.1), (0, -18.05, hh + 7.5), (-18, 0, 0), "glass_dark", name="bridge_window"))
    P.append(geo.box((5.2, 0.1, 0.8), (0, -18.15, hh + 7.5), (-18, 0, 0), "emissive_white", name="bridge_glow"))
    P.append(geo.box((8.3, 0.4, 0.5), (0, -21.6, hh + 6.3), mat=accent, name="tower_band"))
    P.append(geo.box((6.6, 8.0, 0.3), (0, -21.9, hh + 8.5), mat="paint_white", bevel=0.1, name="bridge_roof"))
    P += C.antenna_rod((2.0, -23.0, hh + 8.6), (0, 0, 1), 4.0, r=0.08, tip="emissive_red")
    P += C.antenna_rod((-2.4, -24.5, hh + 8.6), (0.1, -0.2, 1), 3.0, r=0.06, tip="emissive_red")
    P += C.dish((-1.0, -20.0, hh + 8.7), (0, 0.6, 1), radius=1.4, depth=0.45)
    # ---------------- engine block + nozzles + radiator fins
    P.append(geo.box((16.0, 7.0, 11.0), (0, y0 - 3.5, 0), mat="paint_charcoal", bevel=0.5, seg=2, name="engine_block"))
    for sx in (-1, 1):
        P.append(geo.box((0.3, 6.0, 9.0), (sx * 8.1, y0 - 3.5, 0), mat="paint_white", bevel=0.1, name="engine_panel"))
        P.append(geo.box((0.4, 6.2, 1.0), (sx * 8.15, y0 - 3.5, 2.8), mat="hazard_stripes", name="engine_hazard"))
        for k in range(3):
            P.append(geo.box((3.6, 1.2, 0.15), (sx * 9.9, y0 - 1.6 - 1.9 * k, 0), mat="radiator", name="engine_fin"))
    for e in SV_ENGINES:
        P += C.nozzle((e[0], y0 - 7.0, e[2]), (0, -1, 0), 0.9, 2.0, 4.0, mat="titanium", sides=24)
        P.append(geo.torus(1.98, 0.12, e, (90, 0, 0), glow, sides=24, ring_sides=5, name="engine_glow"))
    for sx in (-1, 1):
        for sz in (-1, 1):
            p = Vector((sx * (hw + 0.5), 18.0, sz * (hh - 0.5)))
            P.append(geo.box((1.0, 1.0, 1.0), p, mat="paint_white", bevel=0.12, name="rcs_pod"))
            P += C.nozzle(p + Vector((sx * 0.5, 0, 0)), (sx, 0, 0), 0.1, 0.22, 0.4, mat="titanium", sides=10)
            P += C.nozzle(p + Vector((0, 0, sz * 0.5)), (0, 0, sz), 0.1, 0.22, 0.4, mat="titanium", sides=10)
    ob = geo.join(P, "salvage_vessel")
    geo.wear_swap(ob, seed, 0.25)
    return ob
