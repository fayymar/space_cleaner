"""
M12 research: strategic holo table, research lab zone of the mother-ship hall, research components and the
floating component container.

Blender (x, y, z) = Unity (x, z, y). Ship-local families (pivot=None) use the hall's coordinates
(see a3_vessels.py): hall |x| < 8, y in [0, 6], z in [0, 16]; side walls x = +-8 with panels up to y 4.5,
catwalk at y 3.5 above |x| 6.98..7.62, ribs at z = 2, 6, 10, 14 protruding to |x| = 7.64.

Ship_HoloTable is authored around its own floor centre (placed by code at ship-local (-4.2, 0, 8.0)).
The volume above the tabletop (Unity y 1.05 .. 2.7) is kept empty for the runtime hologram.

Ship_Lab occupies the hall's right-front area x 4.3..7.95, z 8.3..15.3, below y 3.3, leaving the entry
from -X and a >= 1.2 m path (z 10.6..12.7) from the walkway to the research terminal free.
"""
import math

import bmesh
from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C

# =====================================================================================
# Reported anchor points (Unity coordinates). Kept as constants so the notes and the code agree.
# =====================================================================================

HOLO_TABLE_EMITTER = (0.0, 0.995, 0.0)     # top of the projector's cyan core (under the lens dome, apex y 1.032), table-local
HOLO_TABLE_RING_R = 0.64                    # emissive ring segments radius
HOLO_TABLE_BOWL_R = 0.90                    # projector bowl (hologram footprint) radius
HOLO_TABLE_TOP_Y = 1.02                     # deck top

TERM_Y0, TERM_Y1 = 10.9, 12.7               # research terminal gameplay box z range (Unity z = Blender y)
TERM_SCREEN_TILT = 12.0
TERM_SCREEN_BEZEL = (7.45, 11.8, 1.5)       # Blender coordinates of the main screen bezel centre
LAB_HOLO_WALL = (7.84, 2.40, 11.8)          # wall holo frame centre (frame plane x = 7.84, opening 1.1 x 0.46)
LAB_HOLO_BENCH = (7.22, 1.005, 13.45)       # emitter puck on the workbench (top face centre)
LAB_HOLO_PEDESTAL = (5.0, 1.12, 9.2)        # free-standing emitter pedestal (top face centre)
LAB_HOLO_ANALYZER = (6.5, 1.735, 9.35)      # emitter puck on top of the analysis chamber
LAB_CHAMBER = (6.5, 1.17, 9.35)             # analysis chamber centre
LAB_BENCH_TOP = (7.3, 0.95, 14.075)         # workbench top centre


def B(x, y, z):
    """Unity (x, y, z) -> Blender (x, z, y)."""
    return (x, z, y)


def rod(p0, p1, r, mat, sides=12, bevel=0.0, seg=1, name="rod"):
    a, b = Vector(p0), Vector(p1)
    return geo.cyl(r, (b - a).length, (a + b) * 0.5, C.rot_to(b - a), mat, sides=sides, bevel=bevel, seg=seg, name=name)


def beam(p0, p1, w, h, mat, bevel=0.02, name="beam"):
    """Rounded box from p0 to p1 (local Z along the segment)."""
    a, b = Vector(p0), Vector(p1)
    return geo.box((w, h, (b - a).length), (a + b) * 0.5, C.rot_to(b - a), mat, bevel=bevel, seg=2, name=name)


def puck(loc, r, h, body="paint_charcoal", ring="emissive_cyan", sides=32, name="holo_puck"):
    """Holo emitter puck standing on loc (Blender), top face at loc.z + h: body, cyan ring, lens dots."""
    x, y, z = loc
    P = [geo.lathe([(0, z), (r, z), (r, z + h * 0.7), (r * 0.9, z + h), (0, z + h)], (0, 0, 0), (0, 0, 0), body, sides,
                   name, bevel=0.004, seg=1)]
    geo.transform(P[0], loc=(x, y, 0))
    P.append(geo.torus(r * 0.72, max(0.006, r * 0.06), (x, y, z + h), mat=ring, sides=sides, ring_sides=6, name="puck_ring"))
    P.append(geo.cyl(r * 0.3, 0.006, (x, y, z + h + 0.002), mat="glass_dark", sides=16, name="puck_lens"))
    P.append(geo.cyl(r * 0.14, 0.008, (x, y, z + h + 0.003), mat=ring, sides=12, name="puck_core"))
    return P


# =====================================================================================
# 1. Strategic holo table
# =====================================================================================

OCT = 22.5   # octagon lathes: vertices at 22.5 + 45k degrees, flat faces facing 0, 45, 90 ... degrees


def _oct(profile, mat, name, bevel=0.0, seg=2):
    return geo.lathe(profile, (0, 0, 0), (0, 0, 0), mat, 8, name, arc_start=OCT, bevel=bevel, seg=seg)


def _oct_pts(R, n=8):
    return [(math.cos(math.radians(OCT + 45 * k)) * R, math.sin(math.radians(OCT + 45 * k)) * R) for k in range(n)]


@family("Ship_HoloTable", "Vessels", "ship:holotable", variants=1, budget=(8000, 25000), pivot=None, lods=(1.0, 0.5),
        views=((60, 28), (220, 35)), render_res=(720, 560),
        notes="Strategic holo table, local origin = floor centre (placed at ship-local (-4.2, 0, 8.0)). Octagonal, "
              "2.6 m across the rim vertices; deck top y %.2f; projector lens centre %s, emissive ring r %.2f, bowl r %.2f. "
              "Interaction panel on +X. Nothing above y 1.05 (hologram volume)."
              % (HOLO_TABLE_TOP_Y, HOLO_TABLE_EMITTER, HOLO_TABLE_RING_R, HOLO_TABLE_BOWL_R))
def holo_table(v, seed):
    P = []
    # ---- plinth (charcoal) with a recessed dark toe ring
    P.append(_oct([(0, 0.0), (1.14, 0.0), (1.17, 0.025), (1.17, 0.09), (1.14, 0.115), (0, 0.115)], "paint_charcoal", "plinth",
                  bevel=0.012))
    P.append(_oct([(0, 0.1), (1.0, 0.1), (1.0, 0.27), (0, 0.27)], "dark_metal", "toe"))
    # ---- main body (white) with a flared shoulder, charcoal waist band, orange rim band
    P.append(_oct([(0, 0.24), (1.05, 0.24), (1.08, 0.27), (1.08, 0.63), (1.24, 0.83), (1.24, 0.88), (0, 0.88)], "paint_white",
                  "body", bevel=0.02))
    P.append(geo.ring(1.1, 1.04, 0.05, (0, 0, 0.645), mat="paint_charcoal", sides=8, arc_start=OCT, name="waist", bevel=0.008, seg=1))
    rim = [(0.96, 0.85), (1.27, 0.85), (1.30, 0.88), (1.30, 0.965), (1.27, 0.995), (0.96, 0.995), (0.96, 0.85)]
    P.append(geo.lathe(rim, (0, 0, 0), (0, 0, 0), "paint_orange", 8, "rim", arc_start=OCT, bevel=0.012, seg=2,
                       close_start=False, close_end=False))
    # ---- deck: octagonal white plate with the round projector opening
    hole = [(math.cos(2 * math.pi * k / 64) * 0.9, math.sin(2 * math.pi * k / 64) * 0.9) for k in range(64)]
    deck = geo.outline_plate(_oct_pts(1.255), 0.03, None, (0, 0, HOLO_TABLE_TOP_Y), mat="paint_white",
                             holes=[list(reversed(hole))], density=0.3, bevel=0.008, name="deck")
    P.append(deck)
    P.append(geo.ring(0.94, 0.885, 0.03, (0, 0, 1.005), mat="paint_charcoal", sides=64, name="bowl_trim", bevel=0.006, seg=1))
    # ---- projector bowl (solid puck with a dished top), segmented emitter ring, inner glow lip
    bowl = [(0, 0.80), (0.91, 0.80), (0.91, 1.0), (0.87, 0.995), (0.80, 0.958), (0.72, 0.94), (0.56, 0.94), (0.53, 0.92),
            (0.0, 0.92)]
    P.append(geo.lathe(bowl, (0, 0, 0), (0, 0, 0), "dark_metal", 64, "bowl"))
    for k in range(16):
        a = 360.0 * (k + 0.5) / 16
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        P.append(geo.box((0.12, 0.19, 0.012), d * HOLO_TABLE_RING_R + Vector((0, 0, 0.944)), (0, 0, a), "emissive_cyan",
                         bevel=0.003, seg=1, name="ring_seg"))
    for k in range(32):  # tick marks on the bowl slope (sector graduation)
        a = 360.0 * k / 32
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        P.append(geo.box((0.06, 0.012, 0.006), d * 0.815 + Vector((0, 0, 0.962)), (0, -28, a), "emissive_cyan" if k % 4 == 0 else "aluminum",
                         name="tick"))
    P.append(geo.torus(0.535, 0.011, (0, 0, 0.925), mat="emissive_cyan", sides=48, ring_sides=6, name="lip_glow"))
    # centre projector: charcoal puck, glass lens dome over a cyan core, lens dots
    P.append(geo.lathe([(0, 0.92), (0.30, 0.92), (0.30, 0.95), (0.27, 0.972), (0.19, 0.98), (0, 0.98)], (0, 0, 0), (0, 0, 0),
                       "paint_charcoal", 40, "projector", bevel=0.004, seg=1))
    P.append(geo.ring(0.215, 0.165, 0.016, (0, 0, 0.982), mat="aluminum", sides=40, name="lens_ring"))
    P.append(geo.cyl(0.1, 0.02, (0, 0, 0.985), mat="emissive_cyan", sides=24, name="core"))
    P.append(geo.lathe([(0.165, 0.98), (0.155, 1.0), (0.11, 1.022), (0.05, 1.03), (0, 1.032)], (0, 0, 0), (0, 0, 0), "glass_clear",
                       32, "lens"))
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        P.append(geo.cyl(0.016, 0.012, (math.cos(a) * 0.245, math.sin(a) * 0.245, 0.978), mat="emissive_cyan", sides=10, name="lens_dot"))
    # three angled secondary projectors on the bowl slope
    for k in range(3):
        a = math.radians(60 + 120 * k)
        base = Vector((math.cos(a) * 0.79, math.sin(a) * 0.79, 0.955))
        dirv = (Vector((0, 0, 1.7)) - base).normalized()
        P.append(geo.box((0.1, 0.08, 0.04), base, (0, 0, math.degrees(a)), "paint_charcoal", bevel=0.012, name="aux_base"))
        P.append(geo.cyl(0.032, 0.07, base + dirv * 0.04 + Vector((0, 0, 0.01)), C.rot_to(dirv), "paint_white", sides=16, bevel=0.008,
                         seg=1, name="aux_head"))
        P.append(geo.cyl(0.02, 0.006, base + dirv * 0.077 + Vector((0, 0, 0.01)), C.rot_to(dirv), "emissive_cyan", sides=12, name="aux_lens"))
    # ---- deck details: radial vents, status lights at the corners, small bolts
    for k in range(1, 8):
        a = 45.0 * k
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        P.append(geo.box((0.2, 0.075, 0.008), d * 1.04 + Vector((0, 0, 1.021)), (0, 0, a), "vent_grille", bevel=0.002, name="deck_vent"))
        P.append(geo.box((0.22, 0.095, 0.006), d * 1.04 + Vector((0, 0, 1.017)), (0, 0, a), "paint_charcoal", bevel=0.0015, seg=1, name="vent_frame"))
    for k in range(8):
        a = OCT + 45.0 * k
        if k in (0, 7):
            continue  # console sector
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        P.append(geo.box((0.05, 0.03, 0.01), d * 1.17 + Vector((0, 0, 1.022)), (0, 0, a), "emissive_amber" if k % 2 else "emissive_cyan",
                         bevel=0.003, seg=1, name="status"))
        for s in (-1, 1):
            t = Vector((-d.y, d.x, 0))
            P.append(C.bolt_head(d * 1.1 + t * 0.07 * s + Vector((0, 0, 1.021)), r=0.009))
    # ---- body side faces: orange service panels with vents / cyan light strips; conduit junction at the back
    for k in range(1, 8):
        a = 45.0 * k
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        t = Vector((-d.y, d.x, 0))
        ap = 1.08 * math.cos(math.radians(22.5))
        if k == 4:
            P.append(geo.box((0.05, 0.62, 0.3), d * (ap + 0.01) + Vector((0, 0, 0.42)), (0, 0, a), "paint_charcoal", bevel=0.015,
                             name="junction"))
            P.append(geo.box((0.012, 0.5, 0.04), d * (ap + 0.037) + Vector((0, 0, 0.53)), (0, 0, a), "hazard_stripes", name="junction_stripe"))
            continue
        if k % 2 == 0:
            P.append(geo.box((0.03, 0.56, 0.3), d * (ap + 0.004) + Vector((0, 0, 0.44)), (0, 0, a), "paint_orange", bevel=0.01,
                             name="panel"))
            P.append(geo.box((0.012, 0.4, 0.12), d * (ap + 0.02) + Vector((0, 0, 0.41)), (0, 0, a), "vent_grille", name="panel_vent"))
            P.append(geo.box((0.012, 0.18, 0.04), d * (ap + 0.02) + Vector((0, 0, 0.53)), (0, 0, a), "marking_chevrons", name="decal",
                             uv="fit_xy"))
            for sx in (-1, 1):
                for sz in (0.32, 0.56):
                    P.append(C.bolt_head(d * (ap + 0.02) + t * 0.25 * sx + Vector((0, 0, sz)), C.rot_to(d), r=0.01))
        else:
            P += C.light_strip(d * (ap - 0.005) + Vector((0, 0, 0.32)), d * (ap - 0.005) + Vector((0, 0, 0.58)), 0.04, 0.04,
                               tuple(d), "emissive_cyan")
            P.append(geo.box((0.012, 0.16, 0.05), d * (ap + 0.004) + t * 0.2 + Vector((0, 0, 0.5)), (0, 0, a), "paint_charcoal",
                             bevel=0.004, name="label"))
    # cable conduits from the back junction into the floor
    d = Vector((-1, 0, 0))
    for off in (-0.18, 0.0, 0.18):
        pts = [Vector((-0.99, off, 0.36)), Vector((-1.16, off, 0.36)), Vector((-1.3, off * 1.1, 0.27)), Vector((-1.38, off * 1.2, 0.12)),
               Vector((-1.4, off * 1.2, 0.0))]
        P.append(geo.sweep(pts, 0.04, "paint_charcoal" if off else "paint_orange", sides=12, smooth=4, name="conduit"))
        P.append(geo.cyl(0.05, 0.04, pts[1] + Vector((-0.02, 0, 0)), (0, 90, 0), "dark_metal", sides=12, bevel=0.006, seg=1, name="conduit_clamp"))
        P.append(geo.cyl(0.07, 0.03, (-1.4, off * 1.2, 0.015), mat="dark_metal", sides=16, bevel=0.006, seg=1, name="floor_collar"))
    P.append(geo.box((0.3, 0.62, 0.016), (-1.4, 0, 0.008), mat="hazard_stripes", bevel=0.004, name="floor_plate"))
    # ---- interaction console on +X (slanted panel facing the walkway)
    side = [(0.95, 0.27), (1.31, 0.27), (1.33, 0.6), (1.5, 0.78), (1.5, 0.85), (1.27, 0.995), (0.95, 0.995)]
    side = C.fillet_polygon(side, [0, 0.02, 0.04, 0.03, 0.03, 0.02, 0], 2, skip=(0, 6))
    P.append(geo.prism(side, 0.86, (0, 0, 0), mat="paint_charcoal", plane="XZ", bevel=0.01, seg=2, name="console"))
    cheek = [(1.0, 0.25), (1.34, 0.25), (1.36, 0.6), (1.53, 0.78), (1.53, 0.87), (1.28, 1.01), (1.0, 1.01)]
    cheek = C.fillet_polygon(cheek, [0, 0.02, 0.04, 0.03, 0.03, 0.02, 0], 2, skip=(0, 6))
    for sy in (-1, 1):
        P.append(geo.prism(cheek, 0.05, (0, sy * 0.455, 0), mat="paint_orange", plane="XZ", bevel=0.012, seg=2, name="cheek"))
        P += C.handrail((1.38, sy * 0.485, 0.42), (1.38, sy * 0.485, 0.72), 0.06, 0.016, "paint_yellow", up=(0, sy, 0))
    a0, a1 = Vector((1.5, 0, 0.85)), Vector((1.27, 0, 0.995))
    n = Vector((a1.z - a0.z, 0, a0.x - a1.x)).normalized()
    tilt = math.degrees(math.atan2(n.x, n.z))
    mid = (a0 + a1) * 0.5
    P.append(geo.box((0.21, 0.72, 0.02), mid + n * 0.008, (0, tilt, 0), "plastic_dark", bevel=0.006, seg=1, name="bezel"))
    P.append(geo.box((0.15, 0.5, 0.006), mid + n * 0.02 + Vector((0.012, 0, 0.007)), (0, tilt, 0), "screen_cyan", name="screen", uv="fit_xy"))
    P.append(geo.box((0.035, 0.6, 0.006), mid + n * 0.02 + (a0 - mid) * 0.72, (0, tilt, 0), "led_strip", name="keys", uv="fit_xy"))
    for k, (yy, m) in enumerate(((-0.31, "paint_red"), (0.27, "emissive_cyan"), (0.31, "emissive_amber"))):
        P.append(geo.cyl(0.016, 0.014, mid + n * 0.022 + Vector((0, yy, 0)), (0, tilt, 0), m, sides=12, name="btn"))
    P.append(geo.box((0.012, 0.62, 0.2), (1.335, 0, 0.42), (0, -3, 0), "vent_grille", name="console_vent"))
    P.append(geo.box((0.012, 0.62, 0.025), (1.345, 0, 0.57), (0, -3, 0), "emissive_cyan", name="console_glow"))
    # ---- rim handrail (open at the console), on brackets
    pts = []
    for k in range(0, 37):
        a = math.radians(34 + (326 - 34) * k / 36)
        pts.append(Vector((math.cos(a) * 1.38, math.sin(a) * 1.38, 0.93)))
    P.append(geo.sweep(pts, 0.024, "aluminum", sides=12, smooth=0, name="rail"))
    for p in (pts[0], pts[-1]):
        P.append(geo.sphere(0.03, p, mat="paint_charcoal", seg_u=12, seg_v=8, name="rail_cap"))
    for k in range(1, 8):
        a = 45.0 * k
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        P.append(geo.box((0.16, 0.05, 0.05), d * 1.31 + Vector((0, 0, 0.93)), (0, 0, a), "paint_charcoal", bevel=0.012, name="rail_bracket"))
    return geo.join(P, "holo_table")


# =====================================================================================
# 2. Research lab zone (ship local)
# =====================================================================================

def _floor_zone(P):
    x0, x1, y0, y1 = 4.3, 7.95, 8.3, 15.3
    P += geo.panel_grid(x1 - x0 - 0.12, y1 - y0 - 0.12, 0.9, ((x0 + x1) / 2 + 0.06, (y0 + y1) / 2 + 0.06, 0.03), "floor_plate",
                        thickness=0.04, gap=0.014)
    # hazard edge (raised lip) on the open sides, with cyan floor LEDs
    P.append(geo.box((0.12, y1 - y0, 0.055), (x0 + 0.06, (y0 + y1) / 2, 0.0275), mat="paint_charcoal", bevel=0.015, name="edge"))
    P.append(geo.box((0.1, y1 - y0 - 0.02, 0.01), (x0 + 0.06, (y0 + y1) / 2, 0.056), mat="hazard_stripes", name="edge_stripe"))
    P.append(geo.box((x1 - x0, 0.12, 0.055), ((x0 + x1) / 2, y0 + 0.06, 0.0275), mat="paint_charcoal", bevel=0.015, name="edge"))
    P.append(geo.box((x1 - x0 - 0.02, 0.1, 0.01), ((x0 + x1) / 2, y0 + 0.06, 0.056), mat="hazard_stripes", name="edge_stripe"))
    P.append(geo.box((x1 - x0, 0.12, 0.055), ((x0 + x1) / 2, y1 - 0.06, 0.0275), mat="paint_charcoal", bevel=0.015, name="edge"))
    P.append(geo.box((x1 - x0 - 0.02, 0.1, 0.01), ((x0 + x1) / 2, y1 - 0.06, 0.056), mat="hazard_stripes", name="edge_stripe"))
    for k in range(7):
        P.append(geo.box((0.03, 0.14, 0.012), (x0 + 0.15, y0 + 0.55 + k * 1.0, 0.052), mat="emissive_cyan", name="zone_led"))
    # entry marking (chevrons towards the terminal) on the free path
    for k in range(3):
        P.append(geo.box((0.34, 0.5, 0.006), (4.9 + k * 0.5, 11.8, 0.052), (0, 0, -90), "marking_chevrons", name="entry_arrow", uv="fit_xy"))
    # corner posts and low glass partition rails (rear edge, short return along -X); the -X side stays open
    posts = [(4.36, 8.36), (5.85, 8.36), (7.34, 8.36), (4.36, 9.75), (4.36, 15.24)]
    for (x, y) in posts:
        P.append(geo.cyl(0.05, 1.05, (x, y, 0.58), mat="paint_charcoal", sides=16, bevel=0.01, seg=1, name="post"))
        P.append(geo.cyl(0.065, 0.06, (x, y, 0.08), mat="dark_metal", sides=16, bevel=0.01, seg=1, name="post_foot"))
        P.append(geo.cyl(0.055, 0.05, (x, y, 1.12), mat="paint_orange", sides=16, bevel=0.012, seg=1, name="post_cap"))
        P.append(geo.cyl(0.04, 0.02, (x, y, 1.15), mat="emissive_amber", sides=16, name="post_light"))
    spans = [((4.36, 8.36), (5.85, 8.36)), ((5.85, 8.36), (7.34, 8.36)), ((4.36, 8.36), (4.36, 9.75))]
    for a, b in spans:
        a, b = Vector((a[0], a[1], 0)), Vector((b[0], b[1], 0))
        mid = (a + b) * 0.5
        ln = (b - a).length - 0.1
        ang = math.degrees(math.atan2(b.y - a.y, b.x - a.x))
        P.append(geo.box((ln, 0.02, 0.72), mid + Vector((0, 0, 0.6)), (0, 0, ang), "glass_clear", name="glass"))
        P.append(geo.box((ln, 0.06, 0.06), mid + Vector((0, 0, 0.2)), (0, 0, ang), "paint_charcoal", bevel=0.015, name="rail_low"))
        P.append(geo.cyl(0.024, ln, mid + Vector((0, 0, 1.0)), (0, 90, ang), "aluminum", sides=12, name="rail_top"))
        P.append(geo.box((ln, 0.026, 0.02), mid + Vector((0, 0, 0.245)), (0, 0, ang), "emissive_cyan", name="rail_glow"))


def _terminal(P):
    yc = (TERM_Y0 + TERM_Y1) / 2
    w = TERM_Y1 - TERM_Y0
    # side profile (x, height): cabinet with toe recess, desk overhang, screen tower; extruded along hall z
    body = [(7.28, 0.0), (7.9, 0.0), (7.9, 1.96), (7.52, 1.96), (7.48, 1.06), (6.86, 0.985), (6.82, 0.94), (6.86, 0.88),
            (7.2, 0.82), (7.22, 0.12), (7.28, 0.1)]
    body = C.fillet_polygon(body, [0, 0, 0.04, 0.04, 0.03, 0.02, 0.02, 0.02, 0.03, 0.02, 0], 2, skip=(0, 1, 10))
    P.append(geo.prism(body, w - 0.16, (0, yc, 0), mat="paint_charcoal", plane="XZ", bevel=0.015, seg=2, name="term_body"))
    cheek = [(7.2, 0.0), (7.9, 0.0), (7.9, 2.0), (7.5, 2.0), (7.42, 1.9), (7.42, 1.08), (6.84, 1.005), (6.8, 0.94), (6.84, 0.86),
             (7.16, 0.8), (7.16, 0.06)]
    cheek = C.fillet_polygon(cheek, [0, 0, 0.05, 0.06, 0.04, 0.04, 0.03, 0.02, 0.03, 0.03, 0], 3, skip=(0, 1, 10))
    for s, y in ((-1, TERM_Y0 + 0.04), (1, TERM_Y1 - 0.04)):
        P.append(geo.prism(cheek, 0.08, (0, y, 0), mat="paint_orange", plane="XZ", bevel=0.018, seg=2, name="term_cheek"))
        P.append(geo.box((0.4, 0.012, 0.03), (7.1, y + s * 0.042, 0.93), (0, 6, 0), "emissive_cyan", name="cheek_strip"))
        P.append(geo.box((0.03, 0.012, 0.75), (7.47, y + s * 0.042, 1.5), mat="emissive_cyan", name="cheek_strip"))
    # white desk skin (slightly tilted towards the user), keys, hand scanner, amber pad
    deck_tilt = -math.degrees(math.atan2(1.06 - 0.985, 7.48 - 6.86))
    dmid = Vector(((6.86 + 7.46) / 2, yc, (0.985 + 1.06) / 2 + 0.018))
    P.append(geo.box((0.64, w - 0.18, 0.03), dmid, (0, deck_tilt, 0), "paint_white", bevel=0.012, seg=2, name="term_deck"))
    dn = Vector((math.sin(math.radians(deck_tilt)), 0, math.cos(math.radians(deck_tilt))))
    P.append(geo.box((0.2, 0.9, 0.008), dmid + dn * 0.017 + Vector((-0.12, 0, 0)), (0, deck_tilt, 0), "led_strip", name="term_keys", uv="fit_xy"))
    P.append(geo.box((0.18, 0.24, 0.008), dmid + dn * 0.017 + Vector((-0.1, -0.6, 0)), (0, deck_tilt, 0), "emissive_cyan", name="hand_scan"))
    P.append(geo.box((0.16, 0.22, 0.008), dmid + dn * 0.017 + Vector((-0.1, 0.6, 0)), (0, deck_tilt, 0), "screen_amber", name="pad", uv="fit_xy"))
    for k in range(4):
        P.append(geo.cyl(0.018, 0.016, dmid + dn * 0.02 + Vector((0.12, -0.3 + k * 0.2, 0)), (0, deck_tilt, 0),
                         ["paint_red", "paint_yellow", "emissive_cyan", "emissive_cyan"][k], sides=12, name="term_btn"))
    # big main screen (tilted back) in a bezel, two angled side monitors
    t = math.radians(TERM_SCREEN_TILT)
    n = Vector((-math.cos(t), 0, math.sin(t)))
    sc = Vector(TERM_SCREEN_BEZEL)
    P.append(geo.box((0.06, 0.98, 0.7), sc, (0, TERM_SCREEN_TILT, 0), "plastic_dark", bevel=0.02, seg=2, name="main_bezel"))
    P.append(geo.box((0.012, 0.9, 0.6), sc + n * 0.031, (0, TERM_SCREEN_TILT, 0), "screen_cyan", name="main_screen", uv="fit_yz"))
    P.append(geo.box((0.012, 0.9, 0.02), sc + n * 0.034 + Vector((0.07, 0, -0.33)), (0, TERM_SCREEN_TILT, 0), "emissive_cyan", name="main_glow"))
    for s in (-1, 1):
        mc = Vector((7.43, yc + s * 0.665, 1.42))
        yaw = s * 26.0
        P.append(geo.box((0.05, 0.28, 0.42), mc, (0, 8, yaw), "plastic_dark", bevel=0.015, seg=2, name="side_bezel"))
        sn = Vector((-math.cos(math.radians(yaw)), -math.sin(math.radians(yaw)), 0))
        P.append(geo.box((0.012, 0.23, 0.35), mc + sn * 0.026, (0, 8, yaw), "screen_cyan" if s < 0 else "screen_amber", name="side_screen",
                         uv="fit_yz"))
    # header with amber title glow, top vents, kick vent + strip
    P.append(geo.box((0.1, w - 0.2, 0.12), (7.47, yc, 1.88), (0, TERM_SCREEN_TILT, 0), "paint_charcoal", bevel=0.025, name="term_header"))
    P.append(geo.box((0.012, w - 0.5, 0.05), (7.412, yc, 1.88), (0, TERM_SCREEN_TILT, 0), "emissive_amber", name="term_header_glow"))
    P.append(geo.box((0.3, w - 0.4, 0.012), (7.72, yc, 1.965), mat="vent_grille", name="term_top_vent"))
    P.append(geo.box((0.012, w - 0.5, 0.36), (7.215, yc, 0.42), mat="vent_grille", name="term_kick_vent"))
    P.append(geo.box((0.012, w - 0.5, 0.03), (7.212, yc, 0.68), mat="emissive_cyan", name="term_kick_glow"))
    P.append(geo.box((0.012, 0.3, 0.12), (7.212, yc + 0.5, 0.2), mat="marking_chevrons", name="term_label", uv="fit_yz"))


def _workbench(P):
    x0, x1, y0, y1, zt = 7.0, 7.6, 12.95, 15.2, 0.95
    xc, yc = (x0 + x1) / 2, (y0 + y1) / 2
    P.append(geo.box((x1 - x0, y1 - y0, 0.05), (xc, yc, zt - 0.025), mat="plastic_dark", bevel=0.015, seg=2, name="bench_top"))
    P.append(geo.box((0.04, y1 - y0 + 0.02, 0.07), (x0 - 0.005, yc, zt - 0.03), mat="paint_orange", bevel=0.012, name="bench_edge"))
    P.append(geo.box((x1 - x0 - 0.06, y1 - y0 - 0.06, 0.05), (xc, yc, 0.26), mat="paint_charcoal", bevel=0.012, name="bench_shelf"))
    for x in (x0 + 0.05, x1 - 0.05):
        for y in (y0 + 0.05, y1 - 0.05):
            P.append(geo.box((0.06, 0.06, zt - 0.06), (x, y, (zt - 0.06) / 2), mat="paint_charcoal", bevel=0.015, name="bench_leg"))
            P.append(geo.box((0.1, 0.1, 0.02), (x, y, 0.01), mat="dark_metal", bevel=0.006, name="bench_foot"))
    # drawer unit (orange) with white fronts + handles
    P.append(geo.box((0.5, 0.7, 0.62), (7.32, 14.78, 0.6), mat="paint_orange", bevel=0.02, seg=2, name="drawers"))
    for k in range(3):
        z = 0.42 + k * 0.19
        P.append(geo.box((0.012, 0.64, 0.16), (7.065, 14.78, z), mat="paint_white", bevel=0.004, seg=1, name="drawer_front"))
        P.append(geo.box((0.02, 0.24, 0.02), (7.05, 14.78, z + 0.03), mat="aluminum", bevel=0.006, name="drawer_handle"))
    # back pegboard with hanging tools
    P.append(geo.box((0.03, 0.72, 0.6), (7.615, 13.33, 1.25), mat="paint_charcoal", bevel=0.01, name="pegboard"))
    P.append(geo.box((0.012, 0.66, 0.54), (7.596, 13.33, 1.25), mat="vent_grille", name="pegboard_holes"))
    P.append(geo.box((0.02, 0.035, 0.26), (7.57, 13.1, 1.28), (12, 0, 0), "steel", bevel=0.006, name="wrench"))
    P.append(geo.cyl(0.026, 0.02, (7.57, 13.1 - 0.027, 1.41), (0, 90, 0), "steel", sides=6, name="wrench_head"))
    P.append(geo.cyl(0.016, 0.12, (7.57, 13.3, 1.32), mat="paint_yellow", sides=10, bevel=0.004, seg=1, name="driver_grip"))
    P.append(geo.cyl(0.005, 0.12, (7.57, 13.3, 1.2), mat="chrome", sides=8, name="driver_shaft"))
    P.append(geo.cyl(0.016, 0.12, (7.57, 13.42, 1.32), mat="paint_red", sides=10, bevel=0.004, seg=1, name="driver_grip"))
    P.append(geo.cyl(0.005, 0.12, (7.57, 13.42, 1.2), mat="chrome", sides=8, name="driver_shaft"))
    P.append(geo.box((0.03, 0.12, 0.08), (7.57, 13.56, 1.36), mat="paint_orange", bevel=0.01, name="meter"))
    P.append(geo.box((0.006, 0.08, 0.035), (7.553, 13.56, 1.37), mat="screen_amber", name="meter_screen", uv="fit_yz"))
    # bench vise / clamp
    P.append(geo.box((0.18, 0.12, 0.05), (7.2, 13.12, zt + 0.025), mat="dark_metal", bevel=0.01, name="vise_base"))
    for dy in (-0.05, 0.05):
        P.append(geo.box((0.14, 0.035, 0.08), (7.2, 13.12 + dy, zt + 0.09), mat="paint_orange", bevel=0.01, name="vise_jaw"))
    P.append(geo.cyl(0.01, 0.22, (7.2, 13.12, zt + 0.07), (90, 0, 0), "chrome", sides=8, name="vise_screw"))
    P.append(geo.cyl(0.006, 0.12, (7.2, 13.24, zt + 0.07), (0, 90, 0), "steel", sides=8, name="vise_bar"))
    # component in a holder: two-arm jig holding a glowing cell
    jy = 13.85
    P.append(geo.box((0.22, 0.3, 0.03), (7.25, jy, zt + 0.015), mat="paint_charcoal", bevel=0.008, name="jig_base"))
    for dy in (-0.12, 0.12):
        P.append(geo.box((0.06, 0.03, 0.16), (7.25, jy + dy, zt + 0.1), mat="aluminum", bevel=0.008, name="jig_arm"))
    P.append(geo.cyl(0.045, 0.18, (7.25, jy, zt + 0.15), (90, 0, 0), "paint_white", sides=20, bevel=0.008, seg=1, name="jig_cell"))
    P.append(geo.cyl(0.047, 0.07, (7.25, jy, zt + 0.15), (90, 0, 0), "emissive_cyan", sides=20, name="jig_cell_core"))
    for dy in (-0.08, 0.08):
        P.append(geo.cyl(0.05, 0.02, (7.25, jy + dy, zt + 0.15), (90, 0, 0), "paint_orange", sides=20, name="jig_cell_band"))
    P += C.cable([(7.25, jy + 0.12, zt + 0.15), (7.4, jy + 0.2, zt + 0.05), (7.5, jy + 0.35, zt + 0.02)], 0.008, "rubber", plug=False)
    # task lamp
    lb = Vector((7.48, 14.55, zt))
    P.append(geo.cyl(0.07, 0.03, lb + Vector((0, 0, 0.015)), mat="paint_charcoal", sides=20, bevel=0.008, seg=1, name="lamp_base"))
    j1, j2, hd = lb + Vector((0, 0, 0.42)), lb + Vector((-0.25, -0.15, 0.6)), lb + Vector((-0.3, -0.3, 0.48))
    P.append(beam(lb + Vector((0, 0, 0.03)), j1, 0.025, 0.025, "paint_white", 0.008, "lamp_arm"))
    P.append(beam(j1, j2, 0.025, 0.025, "paint_white", 0.008, "lamp_arm"))
    for j in (j1, j2):
        P.append(geo.sphere(0.024, j, mat="paint_orange", seg_u=12, seg_v=8, name="lamp_joint"))
    hdir = (hd - j2).normalized()
    P.append(geo.lathe([(0.02, 0.0), (0.05, 0.04), (0.075, 0.1), (0.075, 0.11)], j2 + hdir * 0.02, C.rot_to(-Vector((0.3, 0.2, 1))), "paint_charcoal",
                       20, "lamp_head", close_start=True, close_end=False))
    P.append(geo.cyl(0.068, 0.008, j2 + hdir * 0.02 - Vector((0.3, 0.2, 1)).normalized() * 0.108, C.rot_to(Vector((0.3, 0.2, 1))),
                     "emissive_white", sides=20, name="lamp_glow"))
    # tray of sealed sample canisters on the bench
    P.append(geo.box((0.26, 0.36, 0.04), (7.22, 14.3, zt + 0.02), mat="paint_charcoal", bevel=0.01, name="tray"))
    caps = ["paint_red", "paint_yellow", "paint_blue", "emissive_cyan", "paint_orange", "emissive_violet"]
    for i in range(2):
        for j in range(4):
            x, y = 7.16 + i * 0.12, 14.165 + j * 0.09
            P.append(geo.cyl(0.032, 0.11, (x, y, zt + 0.095), mat="glass_clear", sides=14, name="sample"))
            P.append(geo.cyl(0.024, 0.08, (x, y, zt + 0.085), mat=["emissive_cyan", "paint_yellow", "emissive_violet", "paint_white"][(i + j) % 4],
                             sides=10, name="sample_fill"))
            P.append(geo.cyl(0.035, 0.03, (x, y, zt + 0.163), mat=caps[(i * 4 + j) % len(caps)], sides=14, bevel=0.006, seg=1, name="sample_cap"))
    # holo emitter puck (research indicator) on the bench
    P += puck((LAB_HOLO_BENCH[0], LAB_HOLO_BENCH[2], zt), 0.1, LAB_HOLO_BENCH[1] - zt, "paint_white", name="bench_puck")
    # wall shelves with sealed canisters above the drawers (between the rib at z 14 and the bench end)
    for zs in (1.25, 1.62):
        P.append(geo.box((0.26, 0.86, 0.03), (7.78, 14.76, zs), mat="paint_white", bevel=0.008, name="shelf"))
        P.append(geo.box((0.012, 0.86, 0.03), (7.645, 14.76, zs + 0.02), mat="paint_orange", name="shelf_lip"))
        for k in range(7):
            y = 14.42 + k * 0.115
            P.append(geo.cyl(0.04, 0.16, (7.78, y, zs + 0.095), mat="aluminum", sides=14, bevel=0.005, seg=1, name="canister"))
            P.append(geo.cyl(0.041, 0.04, (7.78, y, zs + 0.09), mat="paint_white", sides=14, name="canister_label"))
            P.append(geo.cyl(0.043, 0.03, (7.78, y, zs + 0.185), mat=caps[(k + int(zs * 10)) % len(caps)], sides=14, bevel=0.006, seg=1, name="canister_cap"))
    for y in (14.36, 15.16):
        P.append(geo.box((0.26, 0.03, 0.45), (7.78, y, 1.45), mat="paint_charcoal", bevel=0.008, name="shelf_side"))
    # wall monitor over the bench
    P.append(geo.box((0.06, 0.72, 0.5), (7.86, 13.32, 1.84), mat="paint_charcoal", bevel=0.02, seg=2, name="wall_mon"))
    P.append(geo.box((0.012, 0.64, 0.42), (7.827, 13.32, 1.84), mat="screen_cyan", name="wall_mon_screen", uv="fit_yz"))
    P.append(geo.box((0.012, 0.2, 0.02), (7.825, 13.12, 1.6), mat="emissive_amber", name="wall_mon_led"))


def _cryo_cabinet(P):
    x0, x1, y0, y1, h = 7.35, 7.9, 8.45, 9.55, 1.9
    xc, yc = (x0 + x1) / 2, (y0 + y1) / 2
    zb, zt = 0.36, h - 0.28        # opening between the base unit and the top unit
    # hollow shell: back, sides, base unit, top unit (so the vials read through the glass door)
    P.append(geo.box((0.08, y1 - y0, h), (x1 - 0.04, yc, h / 2), mat="paint_white", bevel=0.02, name="cryo_back"))
    for y in (y0 + 0.04, y1 - 0.04):
        P.append(geo.box((x1 - x0, 0.08, h), (xc, y, h / 2), mat="paint_white", bevel=0.025, seg=2, name="cryo_side"))
    P.append(geo.box((x1 - x0, y1 - y0, zb), (xc, yc, zb / 2), mat="paint_white", bevel=0.025, seg=2, name="cryo_base"))
    P.append(geo.box((x1 - x0, y1 - y0, h - zt), (xc, yc, (h + zt) / 2), mat="paint_white", bevel=0.025, seg=2, name="cryo_top"))
    P.append(geo.box((0.02, y1 - y0 - 0.16, zt - zb), (x1 - 0.085, yc, (zb + zt) / 2), mat="emissive_cyan", name="cryo_backlight"))
    for y in (y0 + 0.085, y1 - 0.085):
        P.append(geo.box((x1 - x0 - 0.1, 0.012, zt - zb), (xc - 0.04, y, (zb + zt) / 2), mat="insulation_white", name="cryo_liner"))
    # door: charcoal frame around a clear glass pane
    oy0, oy1 = y0 + 0.08, y1 - 0.08
    for z in (zb + 0.02, zt - 0.02):
        P.append(geo.box((0.05, oy1 - oy0 + 0.08, 0.07), (x0 - 0.01, yc, z), mat="paint_charcoal", bevel=0.015, name="cryo_door"))
    for y in (oy0 + 0.0, oy1 - 0.0):
        P.append(geo.box((0.05, 0.07, zt - zb + 0.02), (x0 - 0.01, y, (zb + zt) / 2), mat="paint_charcoal", bevel=0.015, name="cryo_door"))
    P.append(geo.box((0.012, oy1 - oy0, zt - zb), (x0 - 0.01, yc, (zb + zt) / 2), mat="glass_clear", name="cryo_glass"))
    for zs in (0.62, 0.98, 1.34):
        P.append(geo.box((0.36, y1 - y0 - 0.18, 0.02), (x0 + 0.2, yc, zs), mat="aluminum", name="cryo_shelf"))
        for k in range(6):
            y = y0 + 0.24 + k * 0.125
            P.append(geo.cyl(0.035, 0.18, (x0 + 0.16, y, zs + 0.1), mat="plastic_white", sides=12, name="cryo_vial"))
            P.append(geo.cyl(0.037, 0.03, (x0 + 0.16, y, zs + 0.2), mat=["paint_blue", "emissive_cyan", "paint_red"][k % 3], sides=12, name="cryo_cap"))
    P.append(geo.box((0.04, 0.04, 0.6), (x0 - 0.06, y1 - 0.13, 1.0), mat="aluminum", bevel=0.012, name="cryo_handle"))
    P.append(geo.box((0.02, y1 - y0 - 0.2, 0.18), (x0 - 0.005, yc, 0.15), mat="vent_grille", name="cryo_vent"))
    P.append(geo.box((0.02, y1 - y0 - 0.06, 0.1), (x0 - 0.005, yc, h - 0.1), mat="hazard_stripes", name="cryo_stripe"))
    P.append(geo.box((0.012, 0.22, 0.1), (x0 - 0.016, y0 + 0.25, h - 0.21), mat="screen_amber", name="cryo_display", uv="fit_yz"))
    P.append(geo.box((0.012, 0.1, 0.03), (x0 - 0.016, y1 - 0.25, h - 0.21), mat="emissive_cyan", name="cryo_led"))
    P.append(geo.box((0.4, 0.8, 0.12), (xc + 0.05, yc, h + 0.06), mat="paint_charcoal", bevel=0.02, name="cryo_compressor"))
    P.append(geo.box((0.3, 0.6, 0.012), (xc + 0.05, yc, h + 0.125), mat="vent_grille", name="cryo_top_vent"))
    P += C.cable([(xc + 0.2, y1 - 0.03, h + 0.1), (7.88, y1 - 0.03, h + 0.25), (7.9, y1 - 0.03, h + 0.7)], 0.02, "rubber", plug=False)
    # wall monitor above the cabinet
    P.append(geo.box((0.06, 0.9, 0.5), (7.86, yc, 2.42), mat="paint_charcoal", bevel=0.02, seg=2, name="wall_mon"))
    P.append(geo.box((0.012, 0.82, 0.42), (7.827, yc, 2.42), mat="screen_cyan", name="wall_mon_screen", uv="fit_yz"))


def _analyzer(P):
    cx, cy = LAB_CHAMBER[0], LAB_CHAMBER[2]
    # pedestal: charcoal octagon plinth, white body, orange band with vents
    pl = _oct([(0, 0.0), (0.6, 0.0), (0.62, 0.02), (0.62, 0.09), (0.6, 0.11), (0, 0.11)], "paint_charcoal", "an_plinth", bevel=0.01)
    body = geo.lathe([(0, 0.1), (0.5, 0.1), (0.54, 0.14), (0.54, 0.62), (0.5, 0.7), (0, 0.7)], (0, 0, 0), (0, 0, 0), "paint_white", 32,
                     "an_body", bevel=0.01, seg=2)
    band = geo.ring(0.555, 0.5, 0.12, (0, 0, 0.36), mat="paint_orange", sides=32, name="an_band", bevel=0.008, seg=1)
    for o in (pl, body, band):
        geo.transform(o, loc=(cx, cy, 0))
        P.append(o)
    for k in range(6):
        a = math.radians(30 + 60 * k)
        d = Vector((math.cos(a), math.sin(a), 0))
        P.append(geo.box((0.012, 0.16, 0.07), Vector((cx, cy, 0.36)) + d * 0.556, (0, 0, math.degrees(a)), "vent_grille", name="an_vent"))
    # chamber: collars, glass cylinder, inner stage, sample, scanning ring, guide rails
    for z0, z1, r in ((0.7, 0.83, 0.49), (1.51, 1.6, 0.49)):
        P.append(geo.cyl(r, z1 - z0, (cx, cy, (z0 + z1) / 2), mat="dark_metal", sides=40, bevel=0.012, seg=2, name="an_collar"))
    P.append(geo.cyl(0.43, 0.72, (cx, cy, 1.17), mat="glass_clear", sides=40, name="an_glass"))
    P.append(geo.cyl(0.16, 0.08, (cx, cy, 0.87), mat="aluminum", sides=24, bevel=0.01, seg=1, name="an_stage"))
    P.append(geo.cyl(0.11, 0.02, (cx, cy, 0.92), mat="emissive_cyan", sides=24, name="an_stage_glow"))
    for k in range(3):
        a = math.radians(90 + 120 * k)
        P.append(rod((cx + math.cos(a) * 0.09, cy + math.sin(a) * 0.09, 0.92), (cx + math.cos(a) * 0.05, cy + math.sin(a) * 0.05, 1.1),
                     0.008, "chrome", 8, name="an_prong"))
    # sample: faceted crystal shard
    bm = bmesh.new()
    pts = [Vector((math.cos(math.radians(60 * k)) * 0.06, math.sin(math.radians(60 * k)) * 0.06, 0)) for k in range(6)]
    pts += [Vector((0, 0, 0.11)), Vector((0, 0, -0.07))]
    for p in pts:
        bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bm.transform(geo.xform((cx, cy, LAB_CHAMBER[1]), (10, 15, 20)))
    P.append(geo.finalize(geo._finish_bm("an_sample", bm, "emissive_violet"), 0.0, 1, smooth_angle=10.0))
    P.append(geo.torus(0.35, 0.016, (cx, cy, 1.26), mat="emissive_cyan", sides=40, ring_sides=6, name="an_scan_ring"))
    P.append(geo.torus(0.35, 0.022, (cx, cy, 1.26), (0, 0, 0), "paint_charcoal", sides=40, ring_sides=6, name="an_scan_ring_back"))
    for s in (-1, 1):
        P.append(geo.cyl(0.012, 0.68, (cx + s * 0.37, cy, 1.17), mat="chrome", sides=8, name="an_rail"))
        P.append(geo.box((0.05, 0.05, 0.05), (cx + s * 0.35, cy, 1.26), mat="paint_orange", bevel=0.01, name="an_carriage"))
    # top cap with the holo emitter puck
    cap = geo.lathe([(0, 1.6), (0.47, 1.6), (0.47, 1.64), (0.42, 1.68), (0.2, 1.7), (0, 1.7)], (0, 0, 0), (0, 0, 0), "paint_white", 40,
                    "an_cap", bevel=0.006, seg=1)
    geo.transform(cap, loc=(cx, cy, 0))
    P.append(cap)
    P += puck((cx, cy, 1.695), 0.13, LAB_HOLO_ANALYZER[1] - 1.695, "paint_charcoal", name="an_puck")
    # spectrometer cabinet on the -X side (amber readout facing the room)
    sx, sy = 5.76, 9.35
    P.append(geo.box((0.26, 0.42, 0.95), (sx, sy, 0.475), mat="paint_white", bevel=0.025, seg=2, name="spec_body"))
    P.append(geo.box((0.28, 0.44, 0.08), (sx, sy, 0.04), mat="paint_charcoal", bevel=0.015, name="spec_foot"))
    P.append(geo.box((0.04, 0.34, 0.26), (sx - 0.13, sy, 0.74), (0, 12, 0), "plastic_dark", bevel=0.01, name="spec_bezel"))
    P.append(geo.box((0.012, 0.3, 0.22), (sx - 0.152, sy, 0.745), (0, 12, 0), "screen_amber", name="spec_screen", uv="fit_yz"))
    P.append(geo.box((0.012, 0.3, 0.1), (sx - 0.132, sy, 0.45), mat="vent_grille", name="spec_vent"))
    P.append(geo.box((0.012, 0.36, 0.05), (sx - 0.132, sy, 0.28), mat="hazard_stripes", name="spec_stripe"))
    P.append(geo.cyl(0.03, 0.04, (sx, sy, 0.97), mat="emissive_amber", sides=14, name="spec_beacon"))
    P += C.cable([(sx + 0.13, sy + 0.1, 0.3), (sx + 0.3, sy + 0.12, 0.05), (cx - 0.55, cy + 0.1, 0.06), (cx - 0.5, cy + 0.1, 0.25)], 0.02, "rubber",
                 plug=False)
    # robotic arm on its own column behind the chamber (orange segments, charcoal joints)
    base = Vector((7.12, 10.2, 0.0))
    P.append(geo.cyl(0.2, 0.05, base + Vector((0, 0, 0.025)), mat="paint_charcoal", sides=24, bevel=0.012, seg=1, name="arm_foot"))
    P.append(geo.cyl(0.11, 1.15, base + Vector((0, 0, 0.6)), mat="paint_white", sides=24, bevel=0.015, seg=1, name="arm_column"))
    P.append(geo.cyl(0.115, 0.04, base + Vector((0, 0, 0.9)), mat="hazard_stripes", sides=24, name="arm_column_band"))
    sh = base + Vector((0, 0, 1.3))
    P.append(geo.cyl(0.14, 0.18, sh, mat="paint_charcoal", sides=24, bevel=0.02, seg=2, name="arm_turret"))
    el = Vector((6.95, 9.92, 2.02))
    wr = Vector((6.7, 9.6, 1.98))
    tip = Vector((6.68, 9.58, 1.8))
    up_dir = (el - sh)
    side = up_dir.cross(Vector((0, 0, 1))).normalized()
    P.append(beam(sh + Vector((0, 0, 0.06)), el, 0.11, 0.09, "paint_orange", 0.03, "arm_upper"))
    P.append(beam(el, wr, 0.08, 0.07, "paint_orange", 0.025, "arm_fore"))
    for j, r in ((sh + Vector((0, 0, 0.08)), 0.09), (el, 0.075), (wr, 0.055)):
        P.append(geo.cyl(r, 0.14, j, C.rot_to(side), "paint_charcoal", sides=20, bevel=0.012, seg=1, name="arm_joint"))
        P.append(geo.cyl(r * 0.55, 0.145, j, C.rot_to(side), "dark_metal", sides=16, name="arm_joint_cap"))
    P.append(rod(wr, tip + Vector((0, 0, 0.06)), 0.035, "dark_metal", 16, name="arm_wrist"))
    P.append(geo.cyl(0.045, 0.02, tip + Vector((0, 0, 0.05)), mat="emissive_cyan", sides=16, name="arm_wrist_glow"))
    for s in (-1, 1):
        P.append(geo.box((0.015, 0.03, 0.08), tip + side * 0.025 * s, mat="aluminum", bevel=0.005, name="arm_finger"))
    P += C.cable([sh + Vector((0.08, 0.05, -0.1)), sh + Vector((0.15, 0.1, 0.25)), el + Vector((0.08, 0.06, 0.05))], 0.014, "rubber", plug=False)


def _sample_cart(P):
    """Low mobile rack of sealed sample canisters (front-left of the zone, outside the walking path)."""
    x0, x1, y0, y1 = 5.3, 6.3, 13.95, 14.55
    xc, yc = (x0 + x1) / 2, (y0 + y1) / 2
    for x in (x0 + 0.03, x1 - 0.03):
        for y in (y0 + 0.03, y1 - 0.03):
            P.append(geo.box((0.04, 0.04, 0.84), (x, y, 0.5), mat="paint_charcoal", bevel=0.01, name="cart_post"))
            P.append(geo.cyl(0.035, 0.03, (x, y, 0.065), (90, 0, 0), "rubber", sides=12, name="caster"))
            P.append(geo.box((0.05, 0.05, 0.03), (x, y, 0.095), mat="dark_metal", bevel=0.006, name="caster_fork"))
    caps = ["paint_red", "paint_yellow", "paint_blue", "emissive_cyan", "paint_orange", "emissive_violet"]
    for si, z in enumerate((0.16, 0.5, 0.84)):
        P.append(geo.box((x1 - x0, y1 - y0, 0.03), (xc, yc, z), mat="paint_white", bevel=0.008, name="cart_shelf"))
        P.append(geo.box((x1 - x0 + 0.01, 0.02, 0.05), (xc, y0 - 0.005, z + 0.02), mat="paint_orange", bevel=0.006, name="cart_lip"))
        if si == 0:
            P.append(geo.box((0.5, 0.4, 0.22), (xc - 0.15, yc, z + 0.125), mat="paint_orange", bevel=0.02, seg=2, name="cart_case"))
            P.append(geo.box((0.3, 0.01, 0.06), (xc - 0.15, yc - 0.2, z + 0.15), mat="marking_chevrons", name="cart_case_label", uv="fit_xz"))
            continue
        for i in range(7):
            for j in range(3):
                x, y = x0 + 0.1 + i * 0.133, y0 + 0.13 + j * 0.17
                h = 0.17 if si == 1 else 0.13
                P.append(geo.cyl(0.042, h, (x, y, z + 0.015 + h / 2), mat="aluminum" if (i + j) % 3 else "plastic_white", sides=12,
                                 bevel=0.004, seg=1, name="cart_canister"))
                P.append(geo.cyl(0.044, 0.03, (x, y, z + 0.015 + h + 0.012), mat=caps[(i * 3 + j + si) % len(caps)], sides=12,
                                 bevel=0.005, seg=1, name="cart_cap"))
    P += C.handrail((x0 - 0.02, y0 + 0.1, 0.84), (x0 - 0.02, y1 - 0.1, 0.84), 0.09, 0.016, "paint_yellow", up=(-1, 0, 0))
    P.append(geo.box((0.012, 0.14, 0.05), (x0 - 0.005, yc, 0.6), mat="screen_amber", name="cart_tag", uv="fit_yz"))


def _holo_indicators(P):
    # wall holo frame above the terminal: charcoal frame with an inner cyan emitter edge, opening left empty
    xw, cy, cz = LAB_HOLO_WALL[0], LAB_HOLO_WALL[2], LAB_HOLO_WALL[1]
    W, H = 1.2, 0.56
    for dz in (-H / 2, H / 2):
        P.append(geo.box((0.06, W + 0.1, 0.05), (xw + 0.03, cy, cz + dz), mat="paint_charcoal", bevel=0.015, name="hframe"))
        P.append(geo.box((0.012, W - 0.04, 0.014), (xw - 0.005, cy, cz + dz - math.copysign(0.03, dz)), mat="emissive_cyan", name="hframe_glow"))
    for dy in (-W / 2, W / 2):
        P.append(geo.box((0.06, 0.05, H + 0.05), (xw + 0.03, cy + dy, cz), mat="paint_charcoal", bevel=0.015, name="hframe"))
        P.append(geo.box((0.012, 0.014, H - 0.06), (xw - 0.005, cy + dy - math.copysign(0.03, dy), cz), mat="emissive_cyan", name="hframe_glow"))
    for dy in (-W / 2, W / 2):  # emitter nodes in the bottom corners
        P.append(geo.box((0.08, 0.1, 0.06), (xw + 0.0, cy + dy, cz - H / 2), mat="paint_orange", bevel=0.015, name="hframe_node"))
    # free-standing emitter pedestal near the rear partition
    px, py = LAB_HOLO_PEDESTAL[0], LAB_HOLO_PEDESTAL[2]
    P.append(geo.cyl(0.24, 0.05, (px, py, 0.075), mat="paint_charcoal", sides=24, bevel=0.012, seg=1, name="ped_base"))
    P.append(geo.cyl(0.05, 0.9, (px, py, 0.55), mat="aluminum", sides=16, name="ped_column"))
    P.append(geo.cyl(0.07, 0.06, (px, py, 0.3), mat="paint_orange", sides=16, bevel=0.01, seg=1, name="ped_collar"))
    P.append(geo.lathe([(0, 0.98), (0.08, 0.98), (0.17, 1.05), (0.17, 1.08), (0, 1.08)], (px, py, 0), (0, 0, 0), "paint_white", 32,
                       "ped_head", bevel=0.006, seg=1))
    P += puck((px, py, 1.08), 0.15, LAB_HOLO_PEDESTAL[1] - 1.08, "paint_orange", name="ped_puck")


@family("Ship_Lab", "Vessels", "ship:lab", variants=1, budget=(25000, 60000), pivot=None, lods=(1.0,),
        views=((240, 28), (300, 40)), render_res=(820, 600),
        notes="Research lab zone in ship local space x 4.3..7.95, z 8.3..15.3, below y 3.3. Research terminal fills the "
              "gameplay box centre (7.35, 1.0, 11.8) size (1.1, 2.0, 1.8), screen faces -X. Holo emitters: wall frame %s, "
              "bench %s, pedestal %s, analyser %s; analysis chamber %s; workbench top %s."
              % (LAB_HOLO_WALL, LAB_HOLO_BENCH, LAB_HOLO_PEDESTAL, LAB_HOLO_ANALYZER, LAB_CHAMBER, LAB_BENCH_TOP))
def ship_lab(v, seed):
    P = []
    _floor_zone(P)
    _terminal(P)
    _workbench(P)
    _cryo_cabinet(P)
    _analyzer(P)
    _sample_cart(P)
    _holo_indicators(P)
    return geo.join(P, "lab")


# =====================================================================================
# 3. Research components (hand-held, pivot centre) and the floating component container
# =====================================================================================

def _comp(name, role, budget=(600, 3000), notes="", max_dim=None):
    return family(name, "Components", role, variants=1, budget=budget, pivot="center", lods=(1.0, 0.5), max_dim=max_dim,
                  views=((35, 25), (215, 20)), render_res=(560, 480), notes=notes)


@_comp("Component_SatelliteCpu", "component:satellite_cpu", notes="Satellite processor board, 0.26 x 0.2 m.")
def comp_satellite_cpu(v, seed):
    P = []
    P.append(geo.box((0.26, 0.2, 0.012), (0, 0, 0), mat="pcb_green", bevel=0.002, seg=1, name="board"))
    P.append(geo.box((0.25, 0.19, 0.014), (0, 0, -0.012), mat="dark_metal", bevel=0.003, seg=1, name="stiffener"))
    # gold edge fingers along -Y
    for k in range(14):
        P.append(geo.box((0.009, 0.022, 0.0125), (-0.085 + k * 0.013, -0.088, 0.0003), mat="gold_foil", name="finger"))
    # big processor: package, gold pin rows, heat spreader with a stamped logo groove
    P.append(geo.box((0.11, 0.11, 0.008), (0.01, 0.015, 0.01), mat="plastic_dark", bevel=0.002, seg=1, name="package"))
    for k in range(9):
        o = -0.044 + k * 0.011
        for (x, y, rz) in ((0.01 + o, 0.015 - 0.061, 0), (0.01 + o, 0.015 + 0.061, 0), (0.01 - 0.061, 0.015 + o, 90), (0.01 + 0.061, 0.015 + o, 90)):
            P.append(geo.box((0.004, 0.014, 0.003), (x, y, 0.0075), (0, 0, rz), "gold_foil", name="pin"))
    P.append(geo.box((0.088, 0.088, 0.012), (0.01, 0.015, 0.02), mat="aluminum", bevel=0.004, seg=2, name="spreader"))
    P.append(geo.box((0.05, 0.012, 0.002), (0.01, 0.0, 0.0265), mat="paint_charcoal", name="logo"))
    P.append(geo.box((0.03, 0.03, 0.002), (0.01, 0.03, 0.0265), mat="paint_orange", name="logo_mark"))
    # secondary chips, capacitors, connector, status LED, mounting standoffs
    for (x, y) in ((-0.085, 0.05), (-0.085, 0.0)):
        P.append(geo.box((0.04, 0.03, 0.006), (x, y, 0.009), mat="plastic_dark", bevel=0.0015, seg=1, name="chip"))
    for k in range(5):
        P.append(geo.cyl(0.0075, 0.018, (0.1, -0.06 + k * 0.022, 0.015), mat="aluminum", sides=12, bevel=0.002, seg=1, name="cap"))
        P.append(geo.cyl(0.0076, 0.003, (0.1, -0.06 + k * 0.022, 0.0245), mat="paint_blue", sides=12, name="cap_top"))
    P.append(geo.box((0.06, 0.03, 0.022), (-0.08, 0.085, 0.016), mat="paint_orange", bevel=0.004, seg=1, name="connector"))
    P.append(geo.box((0.05, 0.012, 0.012), (-0.08, 0.1, 0.016), mat="plastic_dark", name="connector_mouth"))
    P.append(geo.box((0.012, 0.008, 0.004), (0.1, 0.085, 0.008), mat="emissive_cyan", name="led"))
    P.append(geo.box((0.012, 0.008, 0.004), (0.08, 0.085, 0.008), mat="emissive_amber", name="led"))
    for sx in (-1, 1):
        for sy in (-1, 1):
            P.append(geo.cyl(0.008, 0.004, (sx * 0.118, sy * 0.085, 0.007), mat="gold_foil", sides=12, name="pad"))
            P.append(geo.cyl(0.004, 0.006, (sx * 0.118, sy * 0.085, 0.009), mat="steel", sides=6, name="screw"))
    return geo.join(P, "satellite_cpu")


def _torus_coil(R, r, turns, loc, mat, sides=96, ring_sides=8, amp=0.18):
    """Torus whose surface carries `turns` winding ridges (displaced along the tube normal)."""
    ob = geo.torus(R, r, (0, 0, 0), (0, 0, 0), mat, sides=sides, ring_sides=ring_sides, name="coil")
    for vtx in ob.data.vertices:
        phi = math.atan2(vtx.co.y, vtx.co.x)
        c = Vector((math.cos(phi) * R, math.sin(phi) * R, 0))
        d = vtx.co - c
        k = 1.0 + amp * (abs(math.cos(phi * turns * 0.5)) ** 0.6 - 0.5)
        vtx.co = c + d * k
    ob.data.update()
    geo.transform(ob, loc=loc)
    return ob


@_comp("Component_MagneticCoil", "component:magnetic_coil", notes="Copper toroid on a core post, terminals; 0.26 m.")
def comp_magnetic_coil(v, seed):
    P = []
    P.append(geo.box((0.26, 0.26, 0.025), (0, 0, -0.06), mat="paint_charcoal", bevel=0.008, seg=2, name="base"))
    P.append(geo.box((0.2, 0.2, 0.008), (0, 0, -0.045), mat="paint_orange", bevel=0.003, seg=1, name="base_top"))
    P.append(_torus_coil(0.075, 0.042, 32, (0, 0, -0.0), "copper"))
    P.append(geo.cyl(0.034, 0.13, (0, 0, -0.0), mat="dark_metal", sides=20, bevel=0.004, seg=1, name="core"))
    P.append(geo.cyl(0.05, 0.016, (0, 0, 0.065), mat="paint_orange", sides=24, bevel=0.005, seg=1, name="core_cap"))
    P.append(geo.cyl(0.014, 0.008, (0, 0, 0.076), mat="emissive_cyan", sides=16, name="core_glow"))
    for a in (45, 225):  # orange insulating straps over the winding
        d = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        pts = [d * 0.03 + Vector((0, 0, 0.058)), d * 0.075 + Vector((0, 0, 0.05)), d * 0.12 + Vector((0, 0, 0.0)), d * 0.12 + Vector((0, 0, -0.042))]
        P.append(geo.sweep(pts, 0.007, "paint_orange", sides=6, smooth=3, name="strap"))
    for s in (-1, 1):  # two terminals with copper caps and wire leads
        tp = Vector((s * 0.105, -0.105, -0.03))
        P.append(geo.cyl(0.014, 0.04, tp, mat="plastic_white", sides=12, bevel=0.003, seg=1, name="insulator"))
        P.append(geo.cyl(0.009, 0.03, tp + Vector((0, 0, 0.03)), mat="copper", sides=6, name="terminal"))
        P.append(geo.cyl(0.013, 0.006, tp + Vector((0, 0, 0.026)), mat="steel", sides=6, name="nut"))
        P.append(geo.sweep([Vector((s * 0.06, -0.08, 0.0)), Vector((s * 0.09, -0.1, 0.02)), tp + Vector((0, 0, 0.04))], 0.003, "copper", sides=6,
                           smooth=3, name="lead"))
    P.append(geo.box((0.06, 0.01, 0.012), (0.0, -0.131, -0.06), mat="hazard_stripes", name="label"))
    return geo.join(P, "magnetic_coil")


@_comp("Component_EnergyCore", "component:energy_core", notes="Cylindrical cell along X, cyan core window; 0.34 m.")
def comp_energy_core(v, seed):
    P = []
    P.append(geo.cyl(0.045, 0.2, (0, 0, 0), (0, 90, 0), "emissive_cyan", sides=24, name="core"))
    P.append(geo.cyl(0.06, 0.2, (0, 0, 0), (0, 90, 0), "glass_clear", sides=24, name="window"))
    for k in range(6):
        a = math.radians(30 + 60 * k)
        P.append(geo.box((0.2, 0.014, 0.01), (0, math.cos(a) * 0.064, math.sin(a) * 0.064), (math.degrees(a) - 90, 0, 0), "paint_charcoal",
                         bevel=0.003, seg=1, name="cage_bar"))
    for s in (-1, 1):
        prof = [(0.058, 0.09), (0.074, 0.1), (0.076, 0.112), (0.076, 0.14), (0.07, 0.155), (0.05, 0.162), (0.03, 0.166), (0.0, 0.166)]
        P.append(geo.lathe(prof, (0, 0, 0), (0, 90 * s, 0), "paint_white", 28, "end_cap"))
        P.append(geo.ring(0.079, 0.07, 0.014, (s * 0.106, 0, 0), (0, 90, 0), "paint_orange", sides=32, name="band"))
        P.append(geo.ring(0.0605, 0.045, 0.012, (s * 0.096, 0, 0), (0, 90, 0), "dark_metal", sides=32, name="window_ring"))
        P.append(geo.cyl(0.022, 0.016, (s * 0.17, 0, 0), (0, 90, 0), "copper" if s > 0 else "chrome", sides=16, bevel=0.004, seg=1, name="terminal"))
        P.append(geo.ring(0.035, 0.024, 0.01, (s * 0.166, 0, 0), (0, 90, 0), "paint_charcoal", sides=24, name="terminal_ring"))
    for k in range(3):  # charge LEDs on one cap
        P.append(geo.box((0.006, 0.012, 0.004), (0.118 + k * 0.009, 0.0, 0.0765), mat="emissive_cyan" if k < 2 else "emissive_amber", name="led"))
    P.append(geo.box((0.04, 0.012, 0.004), (-0.125, 0, 0.0778), mat="hazard_stripes", name="stripe"))
    return geo.join(P, "energy_core")


@_comp("Component_Gyroscope", "component:gyroscope", notes="Three nested gimbal rings around a chrome rotor on a stand; 0.3 m.")
def comp_gyroscope(v, seed):
    P = []
    # outer ring (vertical, axis Y) on a stand, middle ring (vertical, axis X), inner ring (horizontal)
    P.append(geo.ring(0.14, 0.122, 0.034, (0, 0, 0), (90, 0, 0), "paint_orange", sides=36, name="outer", bevel=0.004, seg=1))
    P.append(geo.ring(0.106, 0.092, 0.026, (0, 0, 0), (0, 90, 0), "paint_white", sides=32, name="middle", bevel=0.003, seg=1))
    P.append(geo.ring(0.078, 0.067, 0.02, (0, 0, 0), (0, 0, 0), "paint_charcoal", sides=28, name="inner", bevel=0.0, seg=1))
    P.append(geo.torus(0.072, 0.004, (0, 0, 0.0105), mat="emissive_cyan", sides=28, ring_sides=4, name="inner_glow"))
    # pivots: outer<->middle along Z, middle<->inner along Y, rotor axle along X
    for s in (-1, 1):
        P.append(geo.cyl(0.009, 0.04, (0, 0, s * 0.113), mat="chrome", sides=10, name="pivot_z"))
        P.append(geo.cyl(0.009, 0.034, (0, s * 0.083, 0), (90, 0, 0), "chrome", sides=10, name="pivot_y"))
        P.append(geo.cyl(0.006, 0.07, (s * 0.04, 0, 0), (0, 90, 0), "steel", sides=10, name="axle"))
        P.append(geo.cyl(0.014, 0.012, (0, 0, s * 0.133), mat="paint_charcoal", sides=12, bevel=0.003, seg=1, name="bearing"))
    rotor = [(0.0, -0.012), (0.05, -0.012), (0.058, -0.006), (0.058, 0.006), (0.05, 0.012), (0.018, 0.012), (0.014, 0.018), (0.0, 0.018)]
    P.append(geo.lathe(rotor, (0, 0, 0), (0, 90, 0), "chrome", 28, "rotor"))
    P.append(geo.ring(0.046, 0.03, 0.026, (0, 0, 0), (0, 90, 0), "anodized_blue", sides=28, name="rotor_band"))
    # stand: fork post under the outer ring and a heavy base
    P.append(geo.cyl(0.016, 0.05, (0, 0, -0.16), mat="dark_metal", sides=14, name="post"))
    P.append(geo.lathe([(0, -0.22), (0.1, -0.22), (0.1, -0.2), (0.07, -0.185), (0.025, -0.18), (0, -0.18)], (0, 0, 0), (0, 0, 0), "paint_charcoal",
                       32, "stand", bevel=0.004, seg=1))
    P.append(geo.box((0.05, 0.012, 0.012), (0, -0.088, -0.205), (-30, 0, 0), "screen_cyan", name="stand_display", uv="fit_xz"))
    return geo.join(P, "gyroscope")


@_comp("Component_FilterModule", "component:filter_module", notes="Filter cartridge: end caps, exposed yellow pleats, ports; 0.3 m.")
def comp_filter_module(v, seed):
    P = []
    # pleated core: star outline extruded along Z
    star = []
    for k in range(64):
        a = 2 * math.pi * k / 64
        r = 0.066 if k % 2 == 0 else 0.056
        star.append((math.cos(a) * r, math.sin(a) * r))
    P.append(geo.prism(star, 0.17, (0, 0, 0), mat="paint_yellow", name="pleats"))
    P.append(geo.cyl(0.05, 0.172, (0, 0, 0), mat="vent_grille", sides=20, name="inner"))
    for k in range(4):  # cage bars
        a = math.radians(45 + 90 * k)
        P.append(geo.box((0.012, 0.012, 0.17), (math.cos(a) * 0.07, math.sin(a) * 0.07, 0), (0, 0, 45 + 90 * k), "paint_charcoal", bevel=0.003,
                         seg=1, name="cage"))
    P.append(geo.torus(0.07, 0.004, (0, 0, 0), mat="aluminum", sides=32, ring_sides=6, name="cage_ring"))
    for s in (-1, 1):
        prof = [(0, 0.085), (0.078, 0.085), (0.082, 0.095), (0.082, 0.12), (0.074, 0.132), (0.03, 0.138), (0, 0.138)]
        cap = geo.lathe([(r, z * s) for r, z in prof], (0, 0, 0), (0, 0, 0), "paint_white", 32, "cap", bevel=0.003, seg=1)
        P.append(cap)
        P.append(geo.ring(0.0835, 0.074, 0.012, (0, 0, s * 0.1), mat="paint_orange" if s > 0 else "paint_charcoal", sides=32, name="cap_band"))
    # top: central port with hex nut and orange collar; side port; bottom drain
    P.append(geo.lathe([(0.026, 0.135), (0.026, 0.16), (0.02, 0.165), (0.02, 0.19), (0.024, 0.195), (0.024, 0.2), (0.0, 0.2)], (0, 0, 0), (0, 0, 0),
                       "aluminum", 24, "port"))
    P.append(geo.cyl(0.034, 0.014, (0, 0, 0.15), mat="steel", sides=6, bevel=0.002, seg=1, name="nut"))
    P.append(geo.cyl(0.03, 0.01, (0, 0, 0.17), mat="paint_orange", sides=20, name="collar"))
    P.append(geo.cyl(0.016, 0.05, (0.07, 0, 0.11), (0, 90, 0), "aluminum", sides=16, bevel=0.003, seg=1, name="side_port"))
    P.append(geo.cyl(0.02, 0.012, (0.098, 0, 0.11), (0, 90, 0), "paint_blue", sides=16, name="side_port_cap"))
    P.append(geo.cyl(0.018, 0.03, (0, 0, -0.15), mat="aluminum", sides=16, name="drain"))
    P.append(geo.box((0.012, 0.03, 0.008), (0, -0.082, 0.11), (0, 0, 0), "emissive_cyan", name="led"))
    P.append(geo.box((0.05, 0.004, 0.016), (0.025, -0.081, -0.11), mat="hazard_stripes", name="label"))
    return geo.join(P, "filter_module")


@_comp("Component_DataBlock", "component:data_block", notes="Ruggedised data brick with orange bumpers, connector and LEDs; 0.27 m.")
def comp_data_block(v, seed):
    P = []
    P.append(geo.box((0.24, 0.15, 0.064), (0, 0, 0), mat="paint_charcoal", bevel=0.01, seg=2, name="body"))
    for sx in (-1, 1):  # orange bumper end-frames
        P.append(geo.box((0.03, 0.162, 0.076), (sx * 0.11, 0, 0), mat="paint_orange", bevel=0.012, seg=2, name="bumper"))
    for k in range(5):  # side grip ribs
        P.append(geo.box((0.012, 0.156, 0.05), (-0.05 + k * 0.025, 0, 0), mat="dark_metal", bevel=0.003, seg=1, name="rib"))
    # top: white label plate with stencil, LED row
    P.append(geo.box((0.1, 0.08, 0.006), (-0.02, 0.0, 0.033), mat="paint_white", bevel=0.002, seg=1, name="label"))
    P.append(geo.box((0.07, 0.03, 0.002), (-0.03, 0.01, 0.0365), mat="marking_chevrons", name="stencil", uv="fit_xy"))
    P.append(geo.box((0.02, 0.06, 0.002), (0.015, 0.0, 0.0365), mat="hazard_stripes", name="stencil2"))
    for k in range(4):
        P.append(geo.box((0.008, 0.012, 0.004), (0.05 + k * 0.0, -0.045 + k * 0.022, 0.033), mat="emissive_amber" if k == 3 else "emissive_cyan",
                         name="led"))
    # connector at +X end: shroud + gold pins; dust-cap tether ring on -X
    P.append(geo.box((0.02, 0.09, 0.034), (0.133, 0, 0), mat="dark_metal", bevel=0.004, seg=1, name="shroud"))
    P.append(geo.box((0.006, 0.074, 0.02), (0.141, 0, 0), mat="plastic_dark", name="socket"))
    for k in range(8):
        P.append(geo.box((0.006, 0.004, 0.012), (0.144, -0.028 + k * 0.008, 0), mat="gold_foil", name="pin"))
    P.append(geo.torus(0.016, 0.004, (-0.135, 0, 0), (0, 90, 0), "steel", sides=16, ring_sides=6, name="tether"))
    P.append(geo.box((0.03, 0.002, 0.03), (0.0, -0.0761, 0.0), mat="screen_cyan", name="side_window", uv="fit_xz"))
    return geo.join(P, "data_block")


@_comp("Component_HydraulicDrive", "component:hydraulic_drive", notes="Tie-rod hydraulic actuator with chrome piston and hoses; fitted to 0.44 m.",
       max_dim=0.44)
def comp_hydraulic_drive(v, seed):
    P = []
    P.append(geo.cyl(0.045, 0.22, (-0.06, 0, 0), (0, 90, 0), "paint_yellow", sides=28, bevel=0.004, seg=1, name="barrel"))
    for x in (-0.175, 0.055):
        P.append(geo.box((0.03, 0.115, 0.115), (x, 0, 0), mat="dark_metal", bevel=0.01, seg=2, name="end_plate"))
    for sy in (-1, 1):
        for sz in (-1, 1):
            P.append(geo.cyl(0.006, 0.25, (-0.06, sy * 0.045, sz * 0.045), (0, 90, 0), "steel", sides=8, name="tie_rod"))
            for x in (-0.192, 0.072):
                P.append(geo.cyl(0.01, 0.008, (x, sy * 0.045, sz * 0.045), (0, 90, 0), "steel", sides=6, name="tie_nut"))
    P.append(geo.cyl(0.024, 0.02, (0.08, 0, 0), (0, 90, 0), "dark_metal", sides=20, bevel=0.003, seg=1, name="gland"))
    P.append(geo.cyl(0.017, 0.13, (0.15, 0, 0), (0, 90, 0), "chrome", sides=20, name="rod"))
    for x, s in ((0.225, 1), (-0.2, -1)):  # clevis eyes
        P.append(geo.box((0.04, 0.03, 0.05), (x - s * 0.01, 0, 0), mat="dark_metal", bevel=0.008, seg=1, name="clevis"))
        P.append(geo.ring(0.024, 0.011, 0.03, (x + s * 0.012, 0, 0), (90, 0, 0), "steel", sides=20, name="eye", bevel=0.003, seg=1))
    # ports + hoses to a top valve block with an orange knob
    for x in (-0.15, 0.03):
        P.append(geo.cyl(0.011, 0.024, (x, 0, 0.068), mat="aluminum", sides=6, name="fitting"))
    P.append(geo.box((0.07, 0.05, 0.04), (-0.06, 0.0, 0.11), mat="paint_charcoal", bevel=0.008, seg=2, name="valve"))
    P.append(geo.cyl(0.014, 0.022, (-0.06, -0.034, 0.115), (90, 0, 0), "paint_orange", sides=14, bevel=0.003, seg=1, name="knob"))
    P.append(geo.box((0.008, 0.002, 0.008), (-0.045, -0.0255, 0.12), mat="emissive_amber", name="led"))
    P += C.hose_with_rings([(-0.15, 0, 0.08), (-0.15, 0.01, 0.1), (-0.12, 0.012, 0.115), (-0.095, 0.0, 0.112)], 0.008, "rubber", "aluminum", 2, (0, 1))
    P += C.hose_with_rings([(0.03, 0, 0.08), (0.03, 0.01, 0.1), (0.0, 0.012, 0.115), (-0.025, 0.0, 0.112)], 0.008, "rubber", "aluminum", 2, (0, 1))
    P.append(geo.box((0.08, 0.002, 0.02), (-0.06, -0.0455, 0.0), mat="hazard_stripes", name="stripe", uv="fit_xz"))
    return geo.join(P, "hydraulic_drive")


@_comp("Component_RareAlloy", "component:rare_alloy", notes="Machined faceted alloy billet with stamped marks; 0.27 m.")
def comp_rare_alloy(v, seed):
    P = []
    # faceted ingot: convex hull of a tapered hexagonal section
    sec = [(-0.062, 0.0), (0.062, 0.0), (0.072, 0.03), (0.046, 0.068), (-0.046, 0.068), (-0.072, 0.03)]
    bm = bmesh.new()
    for x, k in ((-0.135, 0.8), (-0.115, 1.0), (0.115, 1.0), (0.135, 0.8)):
        for y, z in sec:
            bm.verts.new((x, y * k, z * (0.92 if k < 1 else 1.0) + (0.006 if k < 1 else 0.0)))
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1.0), verts=bm.verts[:], edges=bm.edges[:])
    ingot = geo._finish_bm("ingot", bm, "alloy_gold")
    P.append(geo.finalize(ingot, 0.004, 3, angle=12.0, smooth_angle=12.0))
    geo.transform(P[0], loc=(0, 0, -0.034))
    # stamped marks: recessed cartouche, serial dots, a ribbon of anodised colour (iridescent heat band)
    P.append(geo.box((0.09, 0.04, 0.003), (0.0, 0.0, 0.0345), mat="titanium", bevel=0.001, seg=1, name="cartouche"))
    P.append(geo.box((0.05, 0.014, 0.0015), (-0.012, 0.004, 0.0365), mat="dark_metal", name="stamp"))
    for k in range(4):
        P.append(geo.cyl(0.003, 0.0015, (0.025 + k * 0.009, -0.01, 0.0362), mat="dark_metal", sides=8, name="dot"))
    for x in (-0.07, 0.07):
        P.append(geo.box((0.012, 0.09, 0.0025), (x, 0.0, 0.0346), mat="anodized_blue", name="heat_band"))
    P.append(geo.box((0.04, 0.0015, 0.012), (0.03, -0.0655, -0.004), (-22, 0, 0), "anodized_orange", name="side_stamp"))
    return geo.join(P, "rare_alloy")


@_comp("Component_QuantumModule", "component:quantum_module", notes="Sealed cryo module with a violet/cyan core window; 0.26 m.")
def comp_quantum_module(v, seed):
    P = []
    # hexagonal white shell with charcoal end frames
    P.append(geo.cyl(0.095, 0.2, (0, 0, 0), (0, 90, 0), "paint_white", sides=6, bevel=0.012, seg=2, name="shell"))
    for s in (-1, 1):
        P.append(geo.cyl(0.104, 0.035, (s * 0.105, 0, 0), (0, 90, 0), "paint_charcoal", sides=6, bevel=0.01, seg=2, name="frame"))
        P.append(geo.cyl(0.05, 0.02, (s * 0.128, 0, 0), (0, 90, 0), "anodized_blue", sides=24, bevel=0.004, seg=1, name="cryo_port"))
        P.append(geo.torus(0.038, 0.004, (s * 0.139, 0, 0), (0, 90, 0), "emissive_cyan", sides=24, ring_sides=4, name="port_glow"))
        P.append(geo.cyl(0.016, 0.02, (s * 0.142, 0, 0), (0, 90, 0), "chrome", sides=12, name="valve"))
    # core window on the front (-Y) and top: violet core sphere with a cyan orbit ring, glass cover
    P.append(geo.ring(0.062, 0.046, 0.034, (0, -0.097, 0), (90, 0, 0), "paint_charcoal", sides=28, bevel=0.004, seg=1, name="window_frame"))
    P.append(geo.cyl(0.047, 0.006, (0, -0.083, 0), (90, 0, 0), "dark_metal", sides=28, name="window_well"))
    P.append(geo.sphere(0.024, (0, -0.092, 0), mat="emissive_violet", seg_u=20, seg_v=12, name="core"))
    P.append(geo.torus(0.036, 0.0035, (0, -0.094, 0), (90, 25, 0), "emissive_cyan", sides=28, ring_sides=4, name="orbit"))
    P.append(geo.cyl(0.047, 0.003, (0, -0.1155, 0), (90, 0, 0), "glass_clear", sides=28, name="window_glass"))
    # top: frost fins along the ridge; side: status LEDs, warning stripe
    for k in range(5):
        P.append(geo.box((0.006, 0.07, 0.024), (-0.05 + k * 0.025, 0.0, 0.085), mat="aluminum", bevel=0.002, seg=1, name="fin"))
    for k in range(3):
        P.append(geo.box((0.008, 0.002, 0.008), (0.05 + k * 0.012, -0.0825, -0.035), mat="emissive_cyan" if k < 2 else "emissive_violet", name="led"))
    P.append(geo.box((0.05, 0.002, 0.012), (-0.055, -0.0825, -0.035), mat="hazard_stripes", name="stripe"))
    return geo.join(P, "quantum_module")


@family("Component_Container", "Components", "component:container", variants=1, budget=(1500, 5000), pivot="center", lods=(1.0, 0.5),
        views=((35, 25), (215, 20)), render_res=(640, 520), notes="Floating technical container holding components; 0.9 x 0.55 x 0.55 m.")
def comp_container(v, seed):
    P = []
    L, Wd, Ht = 0.9, 0.55, 0.55
    body = geo.rounded_rect(Wd - 0.06, Ht - 0.07, 0.07, 4)
    P.append(geo.prism(body, L - 0.14, (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.01, seg=2, name="body"))
    end = geo.rounded_rect(Wd, Ht, 0.09, 4)
    for s in (-1, 1):
        P.append(geo.prism(end, 0.08, (s * (L / 2 - 0.04), 0, 0), mat="paint_orange", plane="YZ", bevel=0.018, seg=2, name="end_cap"))
        P.append(geo.box((0.02, 0.3, 0.2), (s * (L / 2 + 0.002), 0, 0.02), mat="paint_charcoal", bevel=0.006, seg=1, name="end_recess"))
        P += C.handrail((s * (L / 2 + 0.01), -0.11, 0.02), (s * (L / 2 + 0.01), 0.11, 0.02), 0.05, 0.014, "dark_metal", up=(s, 0, 0))
        for sy in (-1, 1):
            for sz in (-1, 1):
                P.append(C.bolt_head((s * (L / 2 + 0.001), sy * 0.2, sz * 0.2), (0, 90, 0), r=0.012))
    # reinforcement hoops (charcoal) around the body
    ring_out = geo.rounded_rect(Wd - 0.02, Ht - 0.03, 0.08, 4)
    ring_in = geo.rounded_rect(Wd - 0.08, Ht - 0.09, 0.06, 4)
    for x in (-0.16, 0.16):
        hoop = geo.outline_plate(ring_out, 0.04, None, (0, 0, 0), mat="paint_charcoal", holes=[list(reversed(ring_in))], density=0.2,
                                 bevel=0.006, name="hoop")
        geo.transform(hoop, rot=(0, 90, 0))
        geo.transform(hoop, loc=(x + 0.02, 0, 0))
        P.append(hoop)
    # lid seam, latches, carry handle on top
    for sy in (-1, 1):
        P.append(geo.box((L - 0.16, 0.012, 0.016), (0, sy * (Wd / 2 - 0.03), 0.1), mat="paint_charcoal", name="seam"))
        for x in (-0.3, 0.3):
            P.append(geo.box((0.06, 0.02, 0.07), (x, sy * (Wd / 2 - 0.02), 0.1), mat="steel", bevel=0.006, seg=1, name="latch"))
            P.append(geo.box((0.04, 0.012, 0.03), (x, sy * (Wd / 2 - 0.007), 0.115), mat="paint_yellow", bevel=0.004, seg=1, name="latch_lever"))
    P += C.handrail((-0.12, 0, Ht / 2 - 0.035), (0.12, 0, Ht / 2 - 0.035), 0.05, 0.015, "paint_charcoal", up=(0, 0, 1))
    # front (-Y) markings: chevron stencil, hazard band, status light, ID plate
    fy = -(Wd / 2 - 0.03) - 0.001
    P.append(geo.box((0.22, 0.004, 0.1), (-0.04, fy, -0.06), mat="marking_chevrons", name="stencil", uv="fit_xz"))
    P.append(geo.box((0.56, 0.004, 0.05), (0, fy, -0.17), mat="hazard_stripes", name="band"))
    P.append(geo.box((0.09, 0.02, 0.05), (0.2, fy, 0.0), mat="paint_charcoal", bevel=0.008, seg=1, name="status_housing"))
    P.append(geo.box((0.03, 0.004, 0.025), (0.18, fy - 0.01, 0.0), mat="emissive_cyan", name="status_cyan"))
    P.append(geo.box((0.03, 0.004, 0.025), (0.22, fy - 0.01, 0.0), mat="emissive_amber", name="status_amber"))
    P.append(geo.box((0.12, 0.004, 0.05), (0.18, -fy, -0.06), mat="screen_cyan", name="id_display", uv="fit_xz"))
    P.append(geo.box((0.12, 0.02, 0.004), (-0.25, 0.0, Ht / 2 - 0.034), mat="hazard_stripes", name="top_stripe"))
    for sx in (-1, 1):  # rubber skids under the case
        P.append(geo.box((L - 0.2, 0.05, 0.02), (0, sx * 0.17, -(Ht / 2 - 0.035) - 0.008), mat="rubber", bevel=0.006, seg=1, name="skid"))
    return geo.join(P, "component_container")
