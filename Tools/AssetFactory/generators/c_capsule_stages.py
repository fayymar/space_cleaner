"""
Art V1 wave C: work capsule development stages II-IV (board 08_capsule, docs/art/approved).

The game derives the stage from what was bought (GameSession.CapsuleStage, M19): I work capsule, II cargo capsule,
III industrial shuttle, IV mobile work station. Stage I is the existing Capsule_Exterior, unchanged. Each later stage
is an ADD-ON KIT shown on top of it (cumulative: IV contains III contains II), so the hull, the side hatch, the
interior, the colliders and the docking pose never change.

Kits are authored in capsule-local Unity space (pivot=None) like Capsule_Exterior. Keep-out volumes:
  * docking (side-on, A12): when docked the ship's corridor tube and collar occupy capsule x > 2.25 for
    z in [-2.95, 2.05], y in [-2.1, 2.85]; nothing of a kit goes beyond x = +1.6 at all (right side = hatch side).
  * the side hatch, its door swing and the EVA exit path (+x side, z -1.4 .. 0.5): untouched.
  * the front window (z > 3.0) and the back docking plane (z < -3.2): untouched.
  * thruster pods on both sides at z +-2.08 reach y 0.2 and x -2.35: modules above them start at y 0.28.
Visual only: no colliders (the game keeps the capsule's own colliders).
"""
import math
import random

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C

TOP = 1.925          # roof plate top (Capsule_Exterior: CX_Y1 + 0.065)
SIDE_X = 2.12        # outer face of the side armour plates (|x|)
STAGE_NAMES = {2: "cargo capsule", 3: "industrial shuttle", 4: "mobile work station"}


def U(x, y, z):
    """Unity capsule-local point -> Blender coordinates."""
    return (x, z, y)


def S(x, y, z):
    """Unity size (x, y, z) -> Blender box size."""
    return (x, z, y)


ALONG_X = (0, 90, 0)     # cylinder axis (Blender local Z) along Unity x
ALONG_Z = (90, 0, 0)     # ... along Unity z


def _box(c, size, mat, bevel=0.0, rot=(0, 0, 0), name="kit_box", **kw):
    return geo.box(S(*size), U(*c), rot, mat, bevel=bevel, name=name, **kw)


def _place(parts, loc, rot):
    """Turns parts built around the Blender origin by `rot` (Euler degrees) and moves them to `loc` (Blender)."""
    for p in parts:
        geo.transform(p, loc=loc, rot=rot)
    return parts


# =====================================================================================
# Sub-assemblies
# =====================================================================================

def _solar_panel(cx, w, l):
    """Flat panel in the Blender XY plane around (cx, 0, 0): w along x (outboard), l along y (= Unity z), face +Z."""
    P = [geo.box((w, l, 0.03), (cx, 0, -0.004), mat="aluminum", bevel=0.006, name="panel_back"),
         geo.box((w - 0.05, l - 0.05, 0.006), (cx, 0, 0.013), mat="solar_cell", name="panel_cells")]
    for sy in (-1, 1):
        P.append(geo.box((w, 0.028, 0.038), (cx, sy * (l / 2 - 0.014), 0.006), mat="paint_charcoal", bevel=0.006, name="panel_frame"))
    for sx in (-1, 1):
        P.append(geo.box((0.028, l, 0.038), (cx + sx * (w / 2 - 0.014), 0, 0.006), mat="paint_charcoal", bevel=0.006, name="panel_frame"))
    P.append(geo.box((w - 0.04, 0.018, 0.012), (cx, 0, 0.018), mat="dark_metal", name="panel_bus"))
    for dy in (-l * 0.3, l * 0.3):
        P.append(geo.box((w - 0.1, 0.04, 0.03), (cx, dy, -0.032), mat="dark_metal", bevel=0.005, name="panel_rib"))
    return P


def _solar_wing(zc, panels, seed, brace=True):
    """Left-side solar wing: chamfer mount, boom, gimbal, a row of `panels` 1.2 x 1.4 m panels tilted 15 deg up."""
    P = []
    # mount block on the upper-left chamfer (surface normal Unity (-0.707, 0.707, 0))
    P.append(_box((-1.66, 1.53, zc), (0.34, 0.16, 0.56), "paint_charcoal", bevel=0.03, rot=(0, -45, 0), name="wing_mount"))
    P.append(_box((-1.73, 1.6, zc), (0.2, 0.04, 0.42), "dark_metal", bevel=0.01, rot=(0, -45, 0), name="wing_mount_plate"))
    for dz in (-0.2, 0.2):
        P.append(C.bolt_head(U(-1.77, 1.65, zc + dz), (0, -45, 0), 0.016, "steel"))
    # boom along -x and the gimbal drum at its end
    gx, gy = -2.45, 1.74
    P.append(geo.cyl(0.045, 0.82, U(-2.04, gy, zc), ALONG_X, "aluminum", sides=12, name="wing_boom"))
    P.append(geo.cyl(0.075, 0.16, U(gx + 0.08, gy, zc), ALONG_X, "paint_charcoal", sides=16, bevel=0.012, name="wing_gimbal"))
    P.append(geo.torus(0.075, 0.012, U(gx + 0.17, gy, zc), ALONG_X, "paint_orange", sides=16, ring_sides=6, name="wing_gimbal_ring"))
    P.append(_box((gx + 0.1, gy + 0.11, zc), (0.12, 0.08, 0.14), "dark_metal", bevel=0.012, name="wing_motor"))
    if brace:
        # struts from the roof edge to the boom (keep the side free for the modules below)
        for dz in (-0.5, 0.5):
            P.append(C.strut(U(-1.22, TOP, zc + dz), U(-2.3, gy, zc), r=0.018, mat="aluminum"))
            P.append(geo.cyl(0.04, 0.03, U(-1.22, TOP + 0.01, zc + dz), mat="dark_metal", sides=10, name="strut_foot"))
    # outboard assembly around the gimbal: beam under the panels + panels, tilted 15 deg (outer edge up)
    out = []
    pitch = 1.25
    length = 0.12 + panels * pitch
    out.append(geo.box((length, 0.07, 0.06), (-length / 2, 0, -0.05), mat="dark_metal", bevel=0.01, name="wing_beam"))
    for k in range(panels):
        cx = -(0.14 + 0.6 + k * pitch)
        out += _solar_panel(cx, 1.2, 1.4)
        if k > 0:
            for dy in (-0.45, 0.45):
                out.append(geo.box((0.1, 0.08, 0.035), (cx + 0.625, dy, -0.004), mat="paint_charcoal", bevel=0.008, name="panel_hinge"))
    out.append(geo.box((0.05, 0.05, 0.05), (-length + 0.02, 0, -0.02), mat="emissive_red", bevel=0.01, name="wing_tip_light"))
    P += _place(out, U(gx, gy + 0.03, zc), (0, 15, 0))
    return P


def _container(c, size, seed, body="paint_orange"):
    """Cargo container whose service face looks to -x (outboard on the left side)."""
    rng = random.Random(seed)
    cx, cy, cz = c
    sx, sy, sz = size
    f = 0.06
    P = [_box(c, (sx - 0.04, sy - 0.04, sz - 0.04), body, bevel=0.025, name="cont_body")]
    # corner posts and edge frames (charcoal)
    for ex in (-1, 1):
        for ez in (-1, 1):
            P.append(_box((cx + ex * (sx / 2 - f / 2), cy, cz + ez * (sz / 2 - f / 2)), (f, sy, f), "paint_charcoal", bevel=0.012, name="cont_post"))
        for ey in (-1, 1):
            P.append(_box((cx + ex * (sx / 2 - f / 2), cy + ey * (sy / 2 - f / 2), cz), (f, f, sz), "paint_charcoal", bevel=0.012, name="cont_rail"))
    for ey in (-1, 1):
        for ez in (-1, 1):
            P.append(_box((cx, cy + ey * (sy / 2 - f / 2), cz + ez * (sz / 2 - f / 2)), (sx, f, f), "paint_charcoal", bevel=0.012, name="cont_rail"))
    xf = cx - sx / 2          # outboard face
    # ribs, label plate, stencil, latch handles, status lamp
    for dz in (-sz * 0.3, sz * 0.3):
        P.append(_box((xf - 0.005, cy, cz + dz), (0.03, sy - 0.16, 0.05), body, bevel=0.01, name="cont_rib"))
    P.append(_box((xf - 0.012, cy + sy * 0.18, cz), (0.012, sy * 0.28, sz * 0.36), "paint_white", bevel=0.005, name="cont_label"))
    P.append(geo.box(S(0.004, sy * 0.08, sz * 0.32), U(xf - 0.02, cy + sy * 0.18, cz), mat="marking_chevrons", name="cont_stencil", uv="fit_yz"))
    P.append(geo.box(S(0.004, 0.06, sz - 0.2), U(xf - 0.012, cy - sy * 0.34, cz), mat="hazard_stripes", name="cont_stripe", uv="fit_yz"))
    P += C.handrail(U(xf - 0.01, cy - sy * 0.1, cz - sz * 0.18), U(xf - 0.01, cy - sy * 0.1, cz + sz * 0.18), 0.06, 0.014, "paint_yellow", up=(-1, 0, 0))
    P.append(_box((xf - 0.015, cy + sy / 2 - 0.12, cz + sz / 2 - 0.13), (0.02, 0.05, 0.08), "emissive_amber" if rng.random() < 0.6 else "emissive_cyan",
                  name="cont_lamp"))
    return P


def _cargo_rack(seed):
    """Stage II: rail rack on the left orange armour (mid section) with two containers, tie-down straps."""
    P = []
    for y in (-1.0, 0.24):
        P.append(_box((-2.17, y, 0.0), (0.1, 0.1, 2.06), "paint_charcoal", bevel=0.02, name="rack_rail"))
        for z in (-0.95, 0.0, 0.95):
            P.append(C.bolt_head(U(-2.225, y, z), (0, 90, 0), 0.016, "steel"))
    for z in (-1.0, 1.0):
        P.append(_box((-2.17, -0.38, z), (0.1, 1.34, 0.08), "paint_charcoal", bevel=0.02, name="rack_post"))
    for k, z in enumerate((-0.49, 0.49)):
        P += _container((-2.6, -0.38, z), (0.7, 1.16, 0.88), seed + k)
        # straps over the outboard face
        for dy in (-0.44, 0.44):
            P.append(_box((-2.962, -0.38 + dy, z), (0.012, 0.05, 0.9), "dark_metal", name="strap"))
    return P


def _roof_tanks():
    """Stage II: two life-support tanks on cradles on the forward roof, manifold and feed pipes into the spine."""
    P = []
    yc = TOP + 0.24
    for sx in (-1, 1):
        x = sx * 0.3
        P.append(geo.cyl(0.17, 1.2, U(x, yc, 1.5), ALONG_Z, "paint_white", sides=24, name="tank"))
        for zend, d in ((0.9, -1), (2.1, 1)):
            P.append(geo.sphere(0.17, U(x, yc, zend), mat="paint_white", seg_u=24, seg_v=10, scale=(1, 0.5, 1), name="tank_cap"))
        for zb in (1.05, 1.95):
            P.append(geo.ring(0.178, 0.165, 0.05, U(x, yc, zb), ALONG_Z, "paint_orange", sides=24, name="tank_band"))
        P.append(geo.box(S(0.004, 0.1, 0.5), U(x - sx * 0.172, yc, 1.5), mat="marking_panel_lines", name="tank_label", uv="fit_yz"))
        for zc in (1.15, 1.85):
            P.append(_box((x, TOP + 0.04, zc), (0.36, 0.1, 0.09), "paint_charcoal", bevel=0.015, name="tank_cradle"))
            P.append(geo.ring(0.19, 0.172, 0.035, U(x, yc, zc), ALONG_Z, "dark_metal", sides=24, name="tank_strap"))
        # feed pipe from the rear cap to the manifold
        P.append(geo.sweep([U(x, yc, 0.84), U(x, yc, 0.74), U(x * 0.4, TOP + 0.12, 0.7)], 0.022, "steel", sides=8, smooth=2))
    P.append(_box((0.0, TOP + 0.08, 0.68), (0.32, 0.14, 0.16), "paint_charcoal", bevel=0.02, name="manifold"))
    P.append(geo.cyl(0.03, 0.04, U(0.0, TOP + 0.17, 0.68), mat="paint_red", sides=12, bevel=0.006, name="valve"))
    P.append(_box((0.0, TOP + 0.08, 0.6), (0.14, 0.06, 0.012), "emissive_cyan", name="manifold_lamp"))
    return P


def _processing_module(seed):
    """Stage III: scrap processor on the left front side: hopper, amber furnace window, vents, exhaust, feed pipes."""
    P = []
    x0, x1, y0, y1, z0, z1 = -2.95, -2.15, 0.3, 1.08, 1.32, 2.78
    cx, cy, cz = (x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2
    P.append(_box((cx, cy, cz), (x1 - x0, y1 - y0, z1 - z0), "paint_charcoal", bevel=0.04, name="proc_body"))
    P.append(_box((cx - 0.02, y1 - 0.08, cz), (x1 - x0 - 0.02, 0.16, z1 - z0 + 0.03), "paint_orange", bevel=0.03, name="proc_lid"))
    xf = x0 - 0.005
    # furnace window: frame, glowing core, bars
    P.append(_box((xf, 0.66, 1.88), (0.04, 0.3, 0.6), "dark_metal", bevel=0.012, name="proc_window_frame"))
    P.append(_box((xf - 0.012, 0.66, 1.88), (0.012, 0.22, 0.52), "emissive_orange", name="proc_window_glow"))
    for dz in (-0.18, -0.06, 0.06, 0.18):
        P.append(_box((xf - 0.025, 0.66, 1.88 + dz), (0.014, 0.24, 0.018), "paint_charcoal", name="proc_bar"))
    # status screen and vents
    P.append(_box((xf - 0.004, 0.62, 2.45), (0.014, 0.2, 0.32), "screen_amber", name="proc_screen", uv="fit_yz"))
    P.append(_box((xf - 0.004, 0.42, 1.48), (0.014, 0.12, 0.26), "vent_grille", name="proc_vent", uv="fit_yz"))
    P.append(geo.box(S(0.004, 0.05, z1 - z0 - 0.2), U(xf - 0.01, y0 + 0.06, cz), mat="hazard_stripes", name="proc_stripe", uv="fit_yz"))
    P.append(geo.box(S(0.004, 0.08, 0.36), U(xf - 0.01, 0.92, 2.45), mat="marking_chevrons", name="proc_stencil", uv="fit_yz"))
    # intake hopper on top (funnel with a yellow rim), exhaust stack with a scorched cap
    hop = [(0.1, 0.0), (0.12, 0.06), (0.24, 0.24), (0.25, 0.27)]
    P.append(geo.lathe(hop, U(-2.58, y1 + 0.02, 1.68), (0, 0, 0), "steel", sides=24, name="proc_hopper", close_start=True, close_end=False))
    P.append(geo.torus(0.25, 0.018, U(-2.58, y1 + 0.29, 1.68), (0, 0, 0), "paint_yellow", sides=24, ring_sides=6, name="proc_hopper_rim"))
    P.append(geo.cyl(0.055, 0.42, U(-2.38, y1 + 0.2, 2.5), mat="burnt_metal", sides=14, name="proc_stack"))
    P.append(geo.cyl(0.075, 0.05, U(-2.38, y1 + 0.42, 2.5), mat="paint_charcoal", sides=14, bevel=0.01, name="proc_stack_cap"))
    # support brackets and pipes into the hull
    for z in (1.4, 2.7):        # clear of the front thruster pod (z 1.52 .. 2.64 below y 0.2)
        tri = [(0.0, 0.0), (0.0, 0.34), (-0.3, 0.34)]
        P.append(geo.prism(tri, 0.06, U(x1, y0 - 0.34, z), mat="dark_metal", bevel=0.01, name="proc_bracket", plane="XZ"))
    for k, z in enumerate((1.6, 2.2)):
        P.append(geo.sweep([U(x1 - 0.02, 0.9, z), U(-2.08, 0.95, z), U(-2.02, 1.0, z)], 0.03, "rubber", sides=8, smooth=2))
    return P


def _long_range_dish():
    """Stage III: long-range comms / scanner dish on a mast, roof right rear (inside x < 1.6)."""
    P = []
    x, z = 0.98, -2.55
    P.append(geo.cyl(0.14, 0.06, U(x, TOP + 0.03, z), mat="paint_charcoal", sides=20, bevel=0.015, name="lr_base"))
    P.append(geo.cyl(0.05, 0.42, U(x, TOP + 0.27, z), mat="aluminum", sides=14, name="lr_mast"))
    P.append(_box((x, TOP + 0.5, z), (0.16, 0.12, 0.18), "paint_charcoal", bevel=0.02, name="lr_yoke"))
    d = Vector((0.28, -0.42, 1.0)).normalized()    # Blender direction = Unity (0.28, 1.0, -0.42): up, a little aft/out
    P += C.dish(Vector(U(x, TOP + 0.58, z)), d, 0.5, 0.15, mat="paint_white", back="aluminum", sides=32)
    P += C.antenna_rod(U(x - 0.12, TOP + 0.03, z + 0.18), (0, 0, 1), 0.3, r=0.007, tip="emissive_red")
    return P


def _tow_winch():
    """Stage III: towing winch under the front belly (between the skids), arm and hook forward."""
    P = []
    y = -1.9
    P.append(_box((0.0, y, 2.02), (0.84, 0.36, 0.66), "paint_charcoal", bevel=0.03, name="winch_housing"))
    for sx in (-1, 1):
        P.append(_box((sx * 0.4, y - 0.02, 2.02), (0.04, 0.42, 0.62), "paint_orange", bevel=0.012, name="winch_cheek"))
    P.append(geo.cyl(0.13, 0.7, U(0.0, y - 0.17, 2.02), ALONG_X, "steel", sides=20, name="winch_drum"))
    for k in range(5):
        P.append(geo.torus(0.135, 0.012, U(-0.24 + k * 0.12, y - 0.17, 2.02), ALONG_X, "rubber", sides=20, ring_sides=5, name="winch_cable"))
    for sz in (1.78, 2.26):
        for sx in (-0.3, 0.3):
            P.append(_box((sx, -1.66, sz), (0.06, 0.1, 0.06), "dark_metal", bevel=0.01, name="winch_hanger"))
    P.append(_box((0.0, y - 0.06, 2.72), (0.14, 0.12, 0.76), "paint_charcoal", bevel=0.02, name="tow_arm"))
    P.append(geo.box(S(0.004, 0.06, 0.6), U(0.072, y - 0.06, 2.72), mat="hazard_stripes", name="tow_stripe", uv="fit_yz"))
    P.append(geo.box(S(0.004, 0.06, 0.6), U(-0.072, y - 0.06, 2.72), mat="hazard_stripes", name="tow_stripe", uv="fit_yz"))
    P.append(geo.torus(0.07, 0.022, U(0.0, y - 0.06, 3.16), ALONG_X, "paint_yellow", sides=16, ring_sides=6, name="tow_hook"))
    P.append(_box((0.0, -1.8, 2.355), (0.24, 0.04, 0.012), "emissive_amber", name="tow_lamp"))
    return P


def _drone_pad():
    """Stage IV: drone landing / charging deck on legs over the forward roof (above the tanks)."""
    P = []
    y0, y1 = 2.55, 2.63
    x_h, z0, z1 = 0.85, 0.85, 2.3
    zc = (z0 + z1) / 2
    for lx in (-0.58, 0.58):
        for lz in (0.95, 2.2):
            P.append(geo.cyl(0.035, y0 - TOP, U(lx, (TOP + y0) / 2, lz), mat="aluminum", sides=10, name="pad_leg"))
            P.append(geo.cyl(0.06, 0.03, U(lx, TOP + 0.015, lz), mat="dark_metal", sides=12, name="pad_foot"))
        P.append(C.strut(U(lx, TOP + 0.05, 0.95), U(lx, y0 - 0.05, 2.2), r=0.014, mat="aluminum"))
    P.append(_box((0.0, (y0 + y1) / 2, zc), (2 * x_h, y1 - y0, z1 - z0), "paint_charcoal", bevel=0.02, name="pad_deck"))
    P.append(_box((0.0, y1 + 0.004, zc), (2 * x_h - 0.16, 0.01, z1 - z0 - 0.16), "floor_grating", name="pad_grating"))
    P.append(geo.ring(0.5, 0.44, 0.012, U(0.0, y1 + 0.012, zc), (0, 0, 0), "paint_yellow", sides=32, name="pad_ring"))
    for k in range(8):
        a = 2 * math.pi * k / 8
        P.append(geo.cyl(0.02, 0.014, U(math.cos(a) * 0.56, y1 + 0.012, zc + math.sin(a) * 0.56), mat="emissive_amber", sides=8, name="pad_lamp"))
    for sz in (-1, 1):
        P.append(geo.box(S(2 * x_h - 0.04, 0.006, 0.06), U(0.0, y1 + 0.008, zc + sz * ((z1 - z0) / 2 - 0.045)), mat="hazard_stripes",
                         name="pad_edge", uv="fit_xz"))
    for cx_ in (-1, 1):
        for cz_ in (-1, 1):
            p = (cx_ * (x_h - 0.04), y1 + 0.05, zc + cz_ * ((z1 - z0) / 2 - 0.04))
            P.append(_box(p, (0.06, 0.1, 0.06), "paint_charcoal", bevel=0.01, name="pad_post"))
            P.append(_box((p[0], p[1] + 0.06, p[2]), (0.045, 0.025, 0.045), "emissive_amber", name="pad_post_lamp"))
    for dx in (-0.09, 0.09):
        P.append(_box((dx, y1 + 0.014, zc), (0.05, 0.012, 0.24), "copper", name="pad_contact"))
    P += C.light_strip(U(-x_h - 0.005, y1 - 0.04, z0 + 0.2), U(-x_h - 0.005, y1 - 0.04, z1 - 0.2), 0.03, 0.025, (-1, 0, 0), "emissive_amber")
    P += C.light_strip(U(x_h + 0.005, y1 - 0.04, z0 + 0.2), U(x_h + 0.005, y1 - 0.04, z1 - 0.2), 0.03, 0.025, (1, 0, 0), "emissive_amber")
    return P


def _battery_bank():
    """Stage IV: energy storage under the rear belly between the skids, radiator fins, cyan charge LEDs."""
    P = []
    y0, y1, z0, z1, hx = -2.18, -1.78, -2.85, -0.95, 0.74
    yc, zc = (y0 + y1) / 2, (z0 + z1) / 2
    P.append(_box((0.0, yc, zc), (2 * hx, y1 - y0, z1 - z0), "dark_metal", bevel=0.03, name="bat_body"))
    P.append(_box((0.0, y0 + 0.02, zc), (2 * hx - 0.1, 0.04, z1 - z0 - 0.1), "paint_charcoal", bevel=0.012, name="bat_bottom"))
    for sx in (-1, 1):
        for k in range(9):
            z = z0 + 0.15 + k * (z1 - z0 - 0.3) / 8
            P.append(_box((sx * (hx + 0.03), yc, z), (0.06, y1 - y0 - 0.08, 0.025), "radiator", name="bat_fin"))
    P += C.light_strip(U(-0.5, y0 + 0.002, z1 - 0.06), U(0.5, y0 + 0.002, z1 - 0.06), 0.03, 0.025, (0, 0, -1), "emissive_cyan")
    for k in range(4):
        P.append(_box((-0.45 + k * 0.3, y0 - 0.002, zc), (0.2, 0.012, 0.5), "paint_orange", bevel=0.006, name="bat_cell_cover"))
    for sx in (-0.55, 0.55):
        for sz in (z0 + 0.2, z1 - 0.2):
            P.append(_box((sx, -1.7, sz), (0.08, 0.16, 0.05), "paint_charcoal", bevel=0.01, name="bat_hanger"))
    return P


def _hab_module():
    """Stage IV: long-stay life-support module (cylinder) on the left rear side, above the thruster pod."""
    P = []
    x, y, z0, z1, r = -2.64, 0.7, -2.6, -1.35, 0.4
    zc = (z0 + z1) / 2
    P.append(geo.cyl(r, z1 - z0 - 0.16, U(x, y, zc), ALONG_Z, "paint_white", sides=28, name="hab_shell"))
    for zend, d in ((z0 + 0.08, -1), (z1 - 0.08, 1)):
        prof = [(r, 0.0), (r - 0.02, d * 0.06), (r * 0.7, d * 0.12), (0.0, d * 0.14)]
        P.append(geo.lathe(prof, U(x, y, zend), (-90, 0, 0), "paint_white", sides=28, name="hab_cap",
                           close_start=False, close_end=False))
        P.append(geo.ring(r + 0.02, r - 0.01, 0.06, U(x, y, zend), ALONG_Z, "paint_orange", sides=28, bevel=0.01, name="hab_ring"))
    for dz in (-0.25, 0.25):
        c = Vector(U(x - r + 0.02, y + 0.05, zc + dz))
        P.append(geo.ring(0.1, 0.065, 0.06, c, ALONG_X, "paint_charcoal", sides=20, bevel=0.01, name="hab_port_ring"))
        P.append(geo.cyl(0.068, 0.02, c + Vector((0.01, 0, 0)), ALONG_X, "glass_dark", sides=20, name="hab_port"))
    P += C.light_strip(U(x - 0.2, y + r - 0.06, z0 + 0.2), U(x - 0.2, y + r - 0.06, z1 - 0.2), 0.03, 0.025, (-0.5, 0, 0.87), "emissive_cyan")
    for z in (z0 + 0.25, z1 - 0.25):
        P.append(_box((-2.2, y - 0.05, z), (0.16, 0.2, 0.1), "paint_charcoal", bevel=0.015, name="hab_saddle"))
    P.append(geo.sweep([U(-2.3, y + 0.25, zc), U(-2.12, y + 0.35, zc + 0.1), U(-2.05, y + 0.4, zc + 0.2)], 0.028, "rubber", sides=8, smooth=2))
    return P


# =====================================================================================
# Stage kits (cumulative)
# =====================================================================================

def _kit(stage, seed):
    P = []
    # II cargo capsule: bigger hold (container rack), better life support (roof tanks), first solar panel
    P += _cargo_rack(seed)
    P += _roof_tanks()
    wing_panels = 1
    if stage >= 3:
        # III industrial shuttle: heavy processing, towing, better scanning, second panel
        P += _processing_module(seed)
        P += _long_range_dish()
        P += _tow_winch()
        wing_panels = 2
    P += _solar_wing(-2.15, wing_panels, seed)
    if stage >= 4:
        # IV mobile work station: drone deck, energy storage, long-stay module, second wing
        P += _drone_pad()
        P += _battery_bank()
        P += _hab_module()
        P += _solar_wing(2.05, 2, seed + 7)
    ob = geo.join(P, "capsule_stage%d" % stage)
    geo.wear_swap(ob, seed, 0.25)
    return ob


_NOTES = ("Add-on kit drawn over Capsule_Exterior (capsule-local, identity pose) when GameSession.CapsuleStage >= %d (%s); "
          "cumulative. Nothing beyond x = +1.6 (hatch side / side-on docking), z in [-3.2, 3.2]. Visual only.")


@family("Capsule_Stage2", "Vessels", "capsule:stage2", variants=1, budget=(2000, 40000), pivot=None, lods=(1.0, 0.4, 0.15),
        views=((40, 18), (150, 15), (300, 30)), render_res=(720, 560), notes=_NOTES % (2, STAGE_NAMES[2]))
def capsule_stage2(v, seed):
    return _kit(2, seed)


@family("Capsule_Stage3", "Vessels", "capsule:stage3", variants=1, budget=(2000, 45000), pivot=None, lods=(1.0, 0.4, 0.15),
        views=((40, 18), (150, 15), (300, 30)), render_res=(720, 560), notes=_NOTES % (3, STAGE_NAMES[3]))
def capsule_stage3(v, seed):
    return _kit(3, seed)


@family("Capsule_Stage4", "Vessels", "capsule:stage4", variants=1, budget=(2000, 60000), pivot=None, lods=(1.0, 0.4, 0.15),
        views=((40, 18), (150, 15), (300, 30)), render_res=(720, 560), notes=_NOTES % (4, STAGE_NAMES[4]))
def capsule_stage4(v, seed):
    return _kit(4, seed)
