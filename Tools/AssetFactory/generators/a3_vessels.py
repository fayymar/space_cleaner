"""
A3 vessels: the capsule (exterior shell + cabin interior + console, seat, incinerator, oxygen unit) and the
mother ship (exterior hull, airlock corridor, upgrade hall, terminal, crates).

All of them are authored in the vessel's LOCAL space of the game (pivot=None), so the Unity builder can put
them at the local origin of the existing gameplay objects; the gameplay colliders, oxygen and gravity zones
and the docking pose stay exactly as they were. Blender (x, y, z) = Unity (x, z, y).

Capsule cabin (Unity local): inside |x| < 1.6, y in [-1.2, 1.4], |z| < 3, walls 0.2.
  front window |x| < 1.1, y in [-0.3, 1.0] at z = +3.1; back hatch |x| < 0.7, y in [-1.2, 0.8] at z = -3.1.
Ship (Unity local): corridor |x| < 1.5, y in [0, 3], z in [-8, 0]; hall |x| < 8, y in [0, 6], z in [0, 16];
  back wall z = 0 with corridor opening and two windows |x| in [2.5, 7], y in [1.2, 4.5]; shop at z = 15.65.
Visual geometry inside the walkable space stays within a few centimetres of the walls (no new obstacles).
"""
import math
import random

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C

# Unity -> Blender helper: U(x, y, z) gives Blender coordinates of a Unity-local point.


def U(x, y, z):
    return (x, z, y)


# =====================================================================================
# Capsule exterior
# =====================================================================================

CAB_W, CAB_F, CAB_T, CAB_L, WALL = 1.6, -1.2, 1.4, 3.0, 0.2


def _octagon(w, h, c, zc=0.0):
    pts = geo.chamfer_rect(w, h, c)
    return [(x, y + zc) for x, y in pts]


@family("Capsule_Exterior", "Vessels", "capsule:exterior", variants=1, budget=(8000, 40000), pivot=None,
        lods=(1.0, 0.4, 0.15), views=((40, 18), (150, 15), (300, 30)), render_res=(720, 560))
def capsule_exterior(v, seed):
    rng = random.Random(seed)
    P = []
    hw, h0, h1 = 2.02, -1.52, 1.82      # outer half width, bottom, top (Unity y)
    zc = (h0 + h1) / 2
    H = h1 - h0
    L0, L1 = -3.28, 3.28                # Unity z
    ch = 0.62
    outline = _octagon(hw * 2, H, ch, zc)  # in (x, y_unity)
    n = len(outline)
    # side panels: 8 facets x 3 sections, small gaps = panel lines
    sections = [(L0 + 0.05, -1.05), (-1.0, 1.05), (1.1, L1 - 0.05)]
    for i in range(n):
        a = Vector(outline[i])
        b = Vector(outline[(i + 1) % n])
        mid = (a + b) / 2
        edge = b - a
        length2d = edge.length
        normal2 = Vector((edge.y, -edge.x)).normalized()  # outward for a CCW outline? check sign below
        if normal2.dot(mid - Vector((0, zc))) < 0:
            normal2 = -normal2
        ang = math.degrees(math.atan2(normal2.y, normal2.x))
        for si, (z0, z1) in enumerate(sections):
            is_top = normal2.y > 0.9
            is_side = abs(normal2.x) > 0.9
            mat = "paint_white"
            if is_side and si == 1:
                mat = "paint_orange"
            elif abs(normal2.x) > 0.3 and normal2.y > 0.3 and si != 1:
                mat = "paint_orange"
            elif normal2.y < -0.5:
                mat = "paint_charcoal"
            depth = 0.14
            center = mid - normal2 * depth / 2
            # box: x = along the facet edge, y = thickness (normal), z = length
            pan = geo.box((length2d - 0.04, depth, z1 - z0), (0, 0, 0), mat=mat, bevel=0.035, seg=3, name="hull_panel")
            geo.transform(pan, rot=(0, 0, 0))
            # orient: local x along edge, local y along outward normal, local z along Unity z (Blender Y)
            geo.transform(pan, rot=(90, 0, 0))            # local z -> Blender -Y... then fix with explicit matrix
            P.append(_place_panel(pan, center, normal2, (z0 + z1) / 2))
    # front: window frame ring panel with the opening (Unity z = +3.1..3.3)
    win = [(-1.1, -0.3), (1.1, -0.3), (1.1, 1.0), (-1.1, 1.0)]
    win_r = geo.rounded_rect(2.2, 1.3, 0.12, 3)
    win_r = [(x, y + 0.35) for x, y in win_r]
    front = geo.outline_plate(_octagon(hw * 2 - 0.02, H - 0.02, ch, zc), 0.16, None, (0, 0, 0), mat="paint_white",
                              holes=[list(reversed(win_r))], density=0.25, name="front")
    _to_cap(front, L1 + 0.02)
    P.append(front)
    P.append(_frame(win_r, L1 + 0.04, 0.1, "paint_charcoal"))
    # big glass panes (transparent glass sub-mesh) set into the window
    glass = geo.box((2.2, 0.02, 1.3), U(0, 0.35, L1 - 0.12), mat="glass_clear", name="window_glass")
    P.append(glass)
    # back: hatch opening with a heavy ring frame
    hatch = geo.rounded_rect(1.4, 2.0, 0.25, 4)
    hatch = [(x, y - 0.2) for x, y in hatch]
    back = geo.outline_plate(_octagon(hw * 2 - 0.02, H - 0.02, ch, zc), 0.16, None, (0, 0, 0), mat="paint_white",
                             holes=[list(reversed(hatch))], density=0.25, name="back")
    _to_cap(back, L0 - 0.02, flip=True)
    P.append(back)
    P.append(_frame(hatch, L0 - 0.06, 0.14, "paint_orange", outward=-1))
    P.append(_frame([(x * 1.08, y * 1.04 - 0.01) for x, y in hatch], L0 - 0.1, 0.06, "hazard_stripes", outward=-1))
    # nose & tail rings (reinforcement)
    for zz, m in ((L1 - 0.02, "paint_charcoal"), (L0 + 0.02, "paint_charcoal"), (-1.02, "dark_metal"), (1.07, "dark_metal")):
        P.append(_ring_band(outline, zz, 0.08, 0.05, m))
    # thrusters: 4 rear engines with cyan rings (art board), 4 RCS quads
    for sx in (-1, 1):
        for sy in (-1, 1):
            base = Vector(U(sx * 1.35, zc + sy * 0.9, L0 - 0.05))
            pod = geo.cyl(0.32, 0.45, base + Vector((0, 0.2, 0)), (90, 0, 0), "paint_charcoal", sides=24, bevel=0.04, seg=2, name="pod")
            P.append(pod)
            P.append(geo.torus(0.3, 0.035, base - Vector((0, 0.05, 0)), (90, 0, 0), "emissive_cyan", sides=24, ring_sides=6))
            P += C.nozzle(base - Vector((0, 0.04, 0)), (0, -1, 0), 0.1, 0.24, 0.3, mat="titanium", sides=24, inner="burnt_metal")
    for sx in (-1, 1):
        for zz in (2.3, -2.3):
            p = Vector(U(sx * (hw + 0.02), zc + 0.9, zz))
            P.append(geo.box((0.16, 0.24, 0.24), p, mat="dark_metal", bevel=0.03, name="rcs"))
            for d in ((0, 0, 1), (0, 1, 0), (0, -1, 0)):
                P += C.nozzle(p + Vector(d) * 0.12 + Vector((sx * 0.04, 0, 0)), d, 0.015, 0.035, 0.05, sides=10)
    # roof: antenna dish, beacon mast, light bar, handrails
    top = h1
    P += C.dish(Vector(U(0.9, top + 0.55, -1.6)), Vector((0.3, -0.4, 1)).normalized(), 0.42, 0.12)
    P.append(geo.cyl(0.05, 0.5, U(0.9, top + 0.25, -1.6), mat="aluminum", sides=12, name="dish_mast"))
    P += C.antenna_rod(U(-0.9, top, -2.2), (0, 0, 1), 0.7)
    P.append(geo.box((1.6, 0.2, 0.1), U(0, top + 0.05, 2.2), mat="paint_charcoal", bevel=0.03, name="lightbar"))
    P.append(geo.box((1.4, 0.15, 0.04), U(0, top + 0.12, 2.27), mat="emissive_white", name="lightbar_glow"))
    for sx in (-1, 1):
        P += C.handrail(U(sx * 0.7, top, -1.8), U(sx * 0.7, top, 1.2), 0.12, 0.025, "paint_yellow")
        P += C.handrail(U(sx * (hw + 0.01), 0.4, -2.4), U(sx * (hw + 0.01), 0.4, -0.4), 0.12, 0.025, "paint_yellow", up=(sx, 0, 0))
        # cyan status strips beside the window
        P.append(geo.box((0.05, 0.04, 0.6), U(sx * 1.32, 0.35, L1 + 0.08), mat="emissive_cyan", name="status"))
        # side marker lights
        P.append(geo.box((0.04, 0.2, 0.2), U(sx * (hw + 0.03), 1.2, 2.8), mat="emissive_red" if sx < 0 else "emissive_cyan"))
    # docking collar visible at the hatch side
    P.append(geo.ring(1.25, 1.05, 0.18, U(0, -0.2, L0 - 0.18), (90, 0, 0), "dark_metal", sides=32, bevel=0.03, seg=2, name="dock_collar"))
    for k in range(8):
        a = 2 * math.pi * k / 8
        P.append(geo.box((0.12, 0.16, 0.08), U(math.cos(a) * 1.15, -0.2 + math.sin(a) * 1.15, L0 - 0.28), (0, 0, 0), "paint_charcoal", bevel=0.02, name="latch"))
    # under-body skids and equipment boxes
    for sx in (-1, 1):
        P.append(geo.box((0.18, 5.4, 0.16), U(sx * 1.1, h0 - 0.06, 0)[0:1] + (0.0, h0 - 0.06) if False else (sx * 1.1, 0.0, h0 - 0.06),
                         mat="paint_charcoal", bevel=0.04, name="skid"))
    P += C.greeble_box(U(0.0, h0 - 0.12, 1.2), (0.8, 0.5, 0.18), mat="dark_metal", seed=seed)
    # stencil markings on the orange side panels
    for sx in (-1, 1):
        dec = geo.box((0.01, 1.2, 0.3), U(sx * (hw + 0.005), -0.75, 0.0), mat="marking_chevrons", name="decal", uv="fit_yz")
        P.append(dec)
    ob = geo.join(P, "capsule_exterior")
    geo.wear_swap(ob, seed, 0.25)
    return ob


def _place_panel(pan, center2d, normal2d, z_unity):
    """Rotates a panel built as box(edge, thickness, length) so that x follows the facet edge, its thickness
    points along the facet normal and its length runs along Unity z (Blender Y)."""
    # undo the earlier (90,0,0) we applied: rebuild orientation from scratch
    geo.transform(pan, rot=(-90, 0, 0))
    ang = math.degrees(math.atan2(normal2d.y, normal2d.x)) - 90.0
    # box local: X edge, Y thickness, Z length. Want: Z -> Blender Y (length), Y -> normal in Blender XZ plane.
    geo.transform(pan, rot=(-90, 0, 0))   # Z -> Y(Blender) ; Y -> -Z
    geo.transform(pan, rot=(0, -ang - 180.0, 0))
    geo.transform(pan, loc=(center2d.x, z_unity, center2d.y))
    return pan


def _to_cap(plate, z_unity, flip=False):
    """
    outline_plate is built in Blender XY with +Z outward; turn it into a cap facing Unity +z (or -z when flip).
    Rotations only (no mirroring): a negative scale would invert custom normals and the cap would render
    dark in Unity. Outlines here are symmetric in x, so the 180-degree turn does not change them.
    """
    if flip:
        geo.transform(plate, rot=(90, 0, 0))    # +Z -> -Y (Unity -z), outline y -> +Z
    else:
        geo.transform(plate, rot=(-90, 0, 0))   # +Z -> +Y, outline y -> -Z
        geo.transform(plate, rot=(0, 180, 0))   # outline y -> +Z, normal stays +Y
    geo.transform(plate, loc=(0, z_unity, 0))
    return plate


def _frame(outline, z_unity, depth, mat, width=0.09, outward=1):
    """A raised frame following a 2D outline (x, y_unity) on a cap at Unity z."""
    n = len(outline)
    c = Vector((sum(p[0] for p in outline) / n, sum(p[1] for p in outline) / n))
    outer = []
    for x, y in outline:
        d = (Vector((x, y)) - c)
        outer.append(tuple(Vector((x, y)) + d.normalized() * width))
    plate = geo.outline_plate(outer, depth, None, mat=mat, holes=[list(reversed(outline))], density=0.3, name="frame", bevel=0.01)
    return _to_cap(plate, z_unity + outward * depth * 0.5, flip=outward < 0)


def _ring_band(outline, z_unity, depth, proud, mat):
    """Reinforcement band around the hull at Unity z (octagonal ring slightly proud of the panels)."""
    outer = [(x * (1 + proud / 2.0), (y - 0.15) * (1 + proud / 1.6) + 0.15) for x, y in outline]
    plate = geo.outline_plate(outer, depth, None, mat=mat, holes=[list(reversed(outline))], density=0.4, name="band", bevel=0.01)
    return _to_cap(plate, z_unity)


# =====================================================================================
# Capsule interior (lining, floor, ceiling, ribs, oxygen system, storage)
# =====================================================================================

@family("Capsule_Interior", "Vessels", "capsule:interior", variants=1, budget=(6000, 40000), pivot=None, lods=(1.0,),
        views=((20, 20), (200, 25)), render_res=(720, 520))
def capsule_interior(v, seed):
    P = []
    w, f, t, l = CAB_W, CAB_F, CAB_T, CAB_L
    # floor: tread plates with a grating centre strip (tiled so the patterns keep their real scale)
    for sx in (-1, 1):
        P += geo.panel_grid(1.1, l * 2, 0.75, (sx * 1.05, 0, f + 0.01), "floor_plate")
    P += geo.panel_grid(1.0, l * 2 - 0.4, 0.5, (0, 0, f + 0.012), "floor_grating", thickness=0.022)
    # ceiling panels and warm light strip
    P += geo.panel_grid(w * 2, l * 2, 1.0, (0, 0, t - 0.01), "paint_white")
    P.append(geo.box((0.5, l * 2 - 0.8, 0.03), U(0, t - 0.03, 0), mat="paint_charcoal", bevel=0.01, name="lamp_frame"))
    P.append(geo.box((0.36, l * 2 - 0.9, 0.02), U(0, t - 0.045, 0), mat="emissive_amber", name="lamp"))
    # wall lining: padded panels between ribs (thin, 3 cm from the wall)
    ribs_z = [-2.8, -1.4, 0.0, 1.4, 2.8]
    for sx in (-1, 1):
        x = sx * (w - 0.015)
        for i in range(len(ribs_z) - 1):
            z0, z1 = ribs_z[i] + 0.08, ribs_z[i + 1] - 0.08
            P.append(geo.box((0.03, z1 - z0, 0.9), (x, (z0 + z1) / 2, 0.75), mat="insulation_white", bevel=0.012, name="pad_hi"))
            P.append(geo.box((0.03, z1 - z0, 1.05), (x, (z0 + z1) / 2, -0.62), mat="paint_charcoal", bevel=0.012, name="pad_lo"))
            P.append(geo.box((0.02, z1 - z0 - 0.1, 0.03), (x - sx * 0.012, (z0 + z1) / 2, 0.22), mat="emissive_amber", name="trim"))
        for z in ribs_z:
            P.append(geo.box((0.05, 0.1, t - f), (sx * (w - 0.025), z, (t + f) / 2), mat="dark_metal", bevel=0.015, name="rib"))
        # cable tray along the floor edge
        P.append(geo.box((0.06, l * 2 - 0.4, 0.08), (sx * (w - 0.04), 0, f + 0.08), mat="dark_metal", bevel=0.01, name="tray"))
    for z in ribs_z:
        P.append(geo.box((w * 2, 0.1, 0.05), (0, z, t - 0.03), mat="dark_metal", bevel=0.015, name="rib_top"))
    # oxygen system on the right wall (x = +1.6), between z = -2.6 .. -0.2 : two tanks, regulator, pipes, gauge
    for k, z in enumerate((-2.2, -1.75)):
        P.append(geo.cyl(0.13, 1.0, (w - 0.16, z, 0.0), mat="paint_blue" if k == 0 else "paint_white", sides=20, bevel=0.04, seg=2, name="o2_tank"))
        P.append(geo.torus(0.135, 0.015, (w - 0.16, z, 0.35), mat="dark_metal", sides=20, ring_sides=5))
        P.append(geo.torus(0.135, 0.015, (w - 0.16, z, -0.35), mat="dark_metal", sides=20, ring_sides=5))
        P.append(geo.cyl(0.04, 0.12, (w - 0.16, z, 0.56), mat="steel", sides=10))
    P.append(geo.box((0.14, 0.5, 0.35), (w - 0.09, -1.0, 0.3), mat="paint_charcoal", bevel=0.02, name="regulator"))
    P.append(geo.box((0.02, 0.3, 0.16), (w - 0.165, -1.0, 0.36), mat="screen_cyan", name="o2_screen", uv="fit_yz"))
    P.append(geo.cyl(0.06, 0.02, (w - 0.17, -0.85, 0.15), (0, 90, 0), "emissive_cyan", sides=16, name="gauge"))
    P.append(geo.sweep([(w - 0.16, -2.2, 0.62), (w - 0.1, -2.0, 0.75), (w - 0.1, -1.3, 0.75), (w - 0.09, -1.0, 0.5)], 0.02, "aluminum", sides=8))
    P.append(geo.sweep([(w - 0.16, -1.75, 0.62), (w - 0.12, -1.6, 0.7), (w - 0.1, -1.3, 0.72)], 0.02, "aluminum", sides=8))
    P.append(geo.box((0.04, 0.7, 0.06), (w - 0.05, -1.75, -0.4), mat="paint_yellow", bevel=0.01, name="o2_strap"))
    # storage rack on the right wall forward of the oxygen system (warm shelves, tools - art board)
    for zz in (0.35, 0.85):
        P.append(geo.box((0.32, 1.1, 0.03), (w - 0.17, 1.2, zz), mat="dark_metal", bevel=0.008, name="shelf"))
    P.append(geo.box((0.26, 0.35, 0.2), (w - 0.17, 0.85, 0.47), mat="paint_orange", bevel=0.03, name="toolbox"))
    P.append(geo.box((0.24, 0.3, 0.16), (w - 0.17, 1.4, 0.45), mat="paint_charcoal", bevel=0.025, name="case"))
    P.append(geo.cyl(0.06, 0.24, (w - 0.15, 1.55, 0.99), mat="paint_white", sides=12, bevel=0.02))
    P.append(geo.box((0.02, 1.0, 0.4), (w - 0.02, 1.2, 1.15), mat="paint_charcoal", bevel=0.005, name="tool_board"))
    for k in range(4):
        P.append(geo.box((0.02, 0.04, 0.22), (w - 0.04, 0.85 + k * 0.22, 1.12), (0, 15 * (k % 2), 0), "steel", bevel=0.006, name="wrench"))
    P.append(geo.box((0.03, 1.1, 0.04), (w - 0.03, 1.2, 1.38), mat="emissive_amber", name="rack_light"))
    # hatch inner frame (back wall, Unity z = -3) and window inner frame (front, z = +3)
    hatch = [(x, y - 0.2) for x, y in geo.rounded_rect(1.4, 2.0, 0.15, 3)]
    inner = geo.outline_plate([(x * 1.15, (y + 0.2) * 1.06 - 0.2) for x, y in hatch], 0.04, None, mat="paint_orange",
                              holes=[list(reversed(hatch))], density=0.3, name="hatch_trim")
    _to_cap(inner, -l + 0.02)
    P.append(inner)
    win = [(x, y + 0.35) for x, y in geo.rounded_rect(2.2, 1.3, 0.1, 3)]
    wtrim = geo.outline_plate([(x * 1.06, (y - 0.35) * 1.12 + 0.35) for x, y in win], 0.04, None, mat="paint_charcoal",
                              holes=[list(reversed(win))], density=0.3, name="win_trim")
    _to_cap(wtrim, l - 0.02, flip=True)
    P.append(wtrim)
    # hazard edge on the hatch threshold
    P.append(geo.box((1.4, 0.15, 0.025), U(0, f + 0.022, -l + 0.1), mat="hazard_stripes", name="threshold"))
    # left wall: incinerator surround (the incinerator unit itself is Capsule_Incinerator) - vent above it
    P.append(geo.box((0.03, 0.9, 0.25), (-w + 0.02, -1.6, 1.05), mat="vent_grille", name="vent"))
    return geo.join(P, "capsule_interior")


@family("Capsule_Console", "Vessels", "capsule:console", variants=1, budget=(1500, 15000), pivot=None, lods=(1.0,),
        views=((20, 25), (160, 20)), render_res=(720, 520), notes="Pilot console: bounds of the gameplay box (2.2 x 1 x 0.5) at local (0, -0.7, 2.55).")
def capsule_console(v, seed):
    P = []
    cz, cy = CAB_L - 0.45, CAB_F + 0.5     # Unity: console box centre (0, -0.7, 2.55), size 2.2 x 1 x 0.5
    # sloped desk with three screens, button rows, side cheeks
    P.append(geo.box((2.2, 0.46, 0.7), U(0, cy - 0.15, cz + 0.02), mat="paint_charcoal", bevel=0.04, seg=2, name="desk_body"))
    desk = geo.box((2.24, 0.62, 0.06), (0, 0, 0), mat="paint_white", bevel=0.02, name="desk_top")
    geo.transform(desk, rot=(-28, 0, 0))
    geo.transform(desk, loc=U(0, cy + 0.42, cz - 0.02))
    P.append(desk)
    for k, x in enumerate((-0.68, 0.0, 0.68)):
        scr = geo.box((0.6, 0.36, 0.02), (0, 0, 0), mat="screen_cyan" if k != 2 else "screen_amber", name="screen", uv="fit_xy")
        geo.transform(scr, rot=(-28 + 90 - 90, 0, 0))
        geo.transform(scr, rot=(-28, 0, 0))
        geo.transform(scr, loc=U(x, cy + 0.47, cz - 0.0))
        P.append(scr)
    P.append(geo.box((2.0, 0.12, 0.04), U(0, cy + 0.2, cz - 0.29), mat="led_strip", name="buttons", uv="fit_xy"))
    for sx in (-1, 1):
        P.append(geo.box((0.06, 0.5, 1.1), U(sx * 1.08, cy, cz), mat="paint_orange", bevel=0.02, name="cheek"))
    # autopilot stick and throttle
    P.append(geo.cyl(0.02, 0.18, U(0.35, cy + 0.5, cz - 0.28), mat="dark_metal", sides=10))
    P.append(geo.sphere(0.035, U(0.35, cy + 0.6, cz - 0.28), mat="paint_red", seg_u=12, seg_v=6))
    P.append(geo.box((0.06, 0.04, 0.14), U(-0.4, cy + 0.53, cz - 0.27), (0, 0, 0), "paint_yellow", bevel=0.01, name="throttle"))
    return geo.join(P, "console")


@family("Capsule_Seat", "Vessels", "capsule:seat", variants=1, budget=(1000, 12000), pivot=None, lods=(1.0,),
        views=((40, 20), (200, 20)), render_res=(640, 520))
def capsule_seat(v, seed):
    P = []
    z = 1.55
    f = CAB_F
    P.append(geo.box((0.7, 0.6, 0.14), U(0, f + 0.42, z), mat="rubber", bevel=0.05, seg=3, name="cushion"))
    back = geo.box((0.7, 0.12, 0.85), (0, 0, 0), mat="rubber", bevel=0.05, seg=3, name="back")
    geo.transform(back, rot=(12, 0, 0))
    geo.transform(back, loc=U(0, f + 0.9, z - 0.36))
    P.append(back)
    P.append(geo.box((0.4, 0.12, 0.2), U(0, f + 1.38, z - 0.44), mat="rubber", bevel=0.05, seg=3, name="headrest"))
    for sx in (-1, 1):
        P.append(geo.box((0.06, 0.55, 0.06), U(sx * 0.38, f + 0.6, z - 0.02), mat="paint_charcoal", bevel=0.02, name="arm"))
        P.append(geo.box((0.05, 0.05, 0.75), U(sx * 0.2, f + 0.9, z - 0.31), mat="paint_orange", bevel=0.015, name="strap"))
    P.append(geo.cyl(0.08, 0.32, U(0, f + 0.18, z), mat="dark_metal", sides=16, bevel=0.02, name="pedestal"))
    P.append(geo.cyl(0.3, 0.04, U(0, f + 0.03, z), mat="paint_charcoal", sides=24, bevel=0.01, name="base"))
    return geo.join(P, "seat")


@family("Capsule_Incinerator", "Vessels", "capsule:incinerator", variants=1, budget=(1500, 15000), pivot=None, lods=(1.0,),
        views=((60, 15), (250, 15)), render_res=(640, 560), notes="Local space of the incinerator box (1.2 x 1.4 x 0.6, mouth towards local -Z).")
def capsule_incinerator(v, seed):
    """Authored in the INCINERATOR's local space: box 1.2 (x) x 1.4 (y) x 0.6 (z), mouth on local -Z."""
    P = []
    P.append(geo.box((1.2, 0.6, 1.4), (0, 0.02, 0), mat="paint_charcoal", bevel=0.06, seg=2, name="body"))
    P.append(geo.box((1.0, 0.04, 1.2), (0, -0.29, 0), mat="dark_metal", bevel=0.02, name="face"))
    # mouth: chamfered opening with a glowing core and grille
    mouth = geo.outline_plate(geo.rounded_rect(0.84, 0.74, 0.12, 3), 0.06, None, mat="paint_orange", holes=[list(reversed(geo.rounded_rect(0.66, 0.56, 0.08, 3)))],
                              density=0.2, name="mouth_frame")
    geo.transform(mouth, rot=(90, 0, 0))
    geo.transform(mouth, loc=(0, -0.33, 0.0))
    P.append(mouth)
    P.append(geo.box((0.66, 0.02, 0.56), (0, -0.25, 0), mat="emissive_orange", name="core"))
    for k in range(5):
        P.append(geo.box((0.6, 0.02, 0.025), (0, -0.3, -0.2 + k * 0.1), mat="burnt_metal", name="grille"))
    P.append(geo.box((1.2, 0.05, 0.12), (0, -0.32, 0.55), mat="hazard_stripes", name="stripe"))
    P.append(geo.box((0.3, 0.02, 0.16), (0.35, -0.31, 0.5), mat="screen_amber", name="status", uv="fit_xz"))
    for sx in (-1, 1):
        P.append(geo.box((0.04, 0.5, 1.2), (sx * 0.62, 0.0, 0.0), mat="vent_grille", name="side_vent"))
    P.append(geo.cyl(0.12, 0.3, (0.3, 0.2, 0.82), mat="dark_metal", sides=14, bevel=0.02, name="exhaust"))
    return geo.join(P, "incinerator")


# =====================================================================================
# Mother ship: corridor + hall interior, terminal, crates, exterior
# =====================================================================================

HW, HH, HL = 8.0, 6.0, 16.0
CW, CH, CL = 1.5, 3.0, 8.0


@family("Ship_Interior", "Vessels", "ship:interior", variants=1, budget=(10000, 60000), pivot=None, lods=(1.0,),
        views=((20, 30), (200, 35)), render_res=(800, 600), notes="Hall and corridor lining in ship local space.")
def ship_interior(v, seed):
    P = []
    # --- hall floor: plates with grating walkway and hazard edge around the terminal
    for sx in (-1, 1):
        P += geo.panel_grid(6.5, HL, 1.0, (sx * 4.75, HL / 2, 0.01), "floor_plate", thickness=0.02)
    P += geo.panel_grid(3.0, HL - 1.0, 0.75, (0, HL / 2, 0.012), "floor_grating", thickness=0.022)
    P.append(geo.box((3.4, 0.2, 0.023), U(0, 0.013, HL - 1.3), mat="hazard_stripes", name="terminal_line"))
    # --- hall walls: modular panels 2 m wide, pillars between modules, lower kick plates, cable trays
    for sx in (-1, 1):
        x = sx * (HW - 0.02)
        for i in range(8):
            z = 1.0 + i * 2.0
            P.append(geo.box((0.04, 1.9, 2.4), (x, z, 2.2), mat="paint_white", bevel=0.02, name="wall_panel"))
            P.append(geo.box((0.04, 1.9, 1.0), (x, z, 0.5), mat="paint_charcoal", bevel=0.02, name="kick"))
            P.append(geo.box((0.04, 1.9, 1.6), (x, z, 4.4), mat="vent_grille" if i % 3 == 1 else "paint_white_worn", bevel=0.02, name="upper"))
            P.append(geo.box((0.03, 1.6, 0.04), (x - sx * 0.02, z, 3.42), mat="emissive_amber", name="trim"))
        for i in range(9):
            z = i * 2.0
            P.append(geo.box((0.25, 0.3, HH), (sx * (HW - 0.12), min(max(z, 0.15), HL - 0.15), HH / 2), mat="dark_metal", bevel=0.04, name="pillar"))
        P.append(geo.box((0.12, HL - 0.4, 0.12), (sx * (HW - 0.1), HL / 2, HH - 0.6), mat="paint_charcoal", bevel=0.02, name="tray"))
        for k in range(3):
            P.append(geo.cyl(0.03, HL - 0.6, (sx * (HW - 0.1), HL / 2, HH - 0.48 + k * 0.07), (90, 0, 0), ["paint_orange", "rubber", "paint_yellow"][k], sides=8))
    # --- front wall (z = 16) with terminal alcove frame
    for x in (-6.0, -3.6, 3.6, 6.0):
        P.append(geo.box((2.3, 0.04, 2.4), (x, HL - 0.02, 2.2), mat="paint_white", bevel=0.02, name="front_panel"))
        P.append(geo.box((2.3, 0.04, 1.0), (x, HL - 0.02, 0.5), mat="paint_charcoal", bevel=0.02, name="front_kick"))
    P.append(geo.box((3.4, 0.25, 0.3), (0, HL - 0.12, 3.15), mat="paint_orange", bevel=0.04, name="alcove_top"))
    for sx in (-1, 1):
        P.append(geo.box((0.3, 0.25, 3.0), (sx * 1.6, HL - 0.12, 1.5), mat="paint_orange", bevel=0.04, name="alcove_side"))
    P.append(geo.box((3.0, 0.05, 0.35), (0, HL - 0.04, 2.62), mat="emissive_amber", name="shop_sign_glow"))
    # --- back wall (z = 0): window frames and corridor portal
    for sx in (-1, 1):
        cx = sx * 4.75
        frame = geo.outline_plate(geo.rounded_rect(4.8, 3.6, 0.3, 4), 0.2, None, mat="paint_charcoal",
                                  holes=[list(reversed(geo.rounded_rect(4.5, 3.3, 0.22, 4)))], density=0.5, name="win_frame", bevel=0.015)
        geo.transform(frame, rot=(90, 0, 0))
        geo.transform(frame, loc=(cx, 0.12, 2.85))
        P.append(frame)
        P.append(geo.box((4.4, 0.03, 0.06), (cx, 0.2, 1.12), mat="emissive_cyan", name="sill_glow"))
    portal = geo.outline_plate(geo.rounded_rect(3.6, 3.5, 0.35, 4), 0.3, None, mat="paint_orange",
                               holes=[list(reversed([(x, y) for x, y in geo.rounded_rect(3.0, 3.0, 0.25, 4)]))], density=0.5, name="portal", bevel=0.02)
    geo.transform(portal, rot=(90, 0, 0))
    geo.transform(portal, loc=(0, 0.18, 1.5))
    P.append(portal)
    # --- ceiling: lit panels over the four hall lights, beams
    for i in range(4):
        x = -4.0 if i % 2 == 0 else 4.0
        z = 4.0 if i < 2 else 12.0
        P.append(geo.box((2.6, 2.6, 0.08), (x, z, HH - 0.04), mat="paint_charcoal", bevel=0.03, name="lamp_frame"))
        P.append(geo.box((2.3, 2.3, 0.02), (x, z, HH - 0.09), mat="emissive_white", name="lamp"))
    for i in range(5):
        P.append(geo.box((HW * 2, 0.3, 0.35), (0, 0.4 + i * 3.8, HH - 0.17), mat="dark_metal", bevel=0.04, name="beam"))
    P += geo.panel_grid(HW * 2, HL, 2.0, (0, HL / 2, HH - 0.01), "paint_white_worn")
    # --- corridor: ring frames every 2 m, floor grating, lit strip, wall padding
    P += geo.panel_grid(CW * 2, CL, 0.75, (0, -CL / 2, 0.01), "floor_grating")
    for k in range(5):
        y = -CL + 0.5 + k * 1.75
        ring = geo.outline_plate(geo.rounded_rect(CW * 2 + 0.02, CH + 0.02, 0.4, 4),
                                 0.18, None, mat="paint_orange" if k % 2 == 0 else "paint_white",
                                 holes=[list(reversed(geo.rounded_rect(CW * 2 - 0.16, CH - 0.16, 0.35, 4)))], density=0.5, name="corr_ring", bevel=0.015)
        geo.transform(ring, rot=(90, 0, 0))
        geo.transform(ring, loc=(0, y, CH / 2))
        P.append(ring)
    for sx in (-1, 1):
        P.append(geo.box((0.03, CL - 0.4, 1.6), (sx * (CW - 0.015), -CL / 2, 1.6), mat="insulation_white", bevel=0.01, name="corr_pad"))
        P.append(geo.box((0.03, CL - 0.4, 0.7), (sx * (CW - 0.015), -CL / 2, 0.37), mat="paint_charcoal", bevel=0.01, name="corr_kick"))
        P.append(geo.box((0.02, CL - 0.6, 0.04), (sx * (CW - 0.03), -CL / 2, 2.5), mat="emissive_cyan", name="corr_strip"))
    P.append(geo.box((0.3, CL - 1, 0.03), (0, -CL / 2, CH - 0.02), mat="emissive_white", name="corr_lamp"))
    P.append(geo.box((CW * 2, CL, 0.02), (0, -CL / 2, CH - 0.01), mat="paint_charcoal", name="corr_ceiling"))
    # airlock end ring (where the capsule docks) with hazard stripes
    lock = geo.outline_plate(geo.rounded_rect(CW * 2 + 0.3, CH + 0.3, 0.45, 4), 0.25, None, mat="hazard_stripes",
                             holes=[list(reversed(geo.rounded_rect(CW * 2 - 0.1, CH - 0.1, 0.4, 4)))], density=0.5, name="airlock", bevel=0.02)
    geo.transform(lock, rot=(90, 0, 0))
    geo.transform(lock, loc=(0, -CL + 0.12, CH / 2))
    P.append(lock)
    return geo.join(P, "ship_interior")


@family("Ship_Terminal", "Vessels", "ship:terminal", variants=1, budget=(1500, 15000), pivot=None, lods=(1.0,),
        views=((20, 15), (200, 15)), render_res=(640, 560), notes="Shop terminal in ship local space; gameplay box 2.2 x 2.2 x 0.5 at (0, 1.1, 15.65).")
def ship_terminal(v, seed):
    P = []
    z = HL - 0.35
    P.append(geo.box((2.2, 0.5, 2.2), U(0, 1.1, z), mat="paint_charcoal", bevel=0.08, seg=2, name="body"))
    P.append(geo.box((1.9, 0.05, 1.15), U(0, 1.45, z - 0.26), mat="paint_charcoal", bevel=0.03, name="bezel"))
    P.append(geo.box((1.72, 0.02, 1.0), U(0, 1.45, z - 0.29), mat="screen_cyan", name="screen", uv="fit_xz"))
    desk = geo.box((2.0, 0.45, 0.06), (0, 0, 0), mat="paint_white", bevel=0.02, name="desk")
    geo.transform(desk, rot=(-20, 0, 0))
    geo.transform(desk, loc=U(0, 0.82, z - 0.42))
    P.append(desk)
    P.append(geo.box((1.6, 0.25, 0.03), U(0, 0.85, z - 0.45), mat="led_strip", name="keys", uv="fit_xy"))
    P.append(geo.box((2.24, 0.1, 0.1), U(0, 2.18, z - 0.22), mat="emissive_cyan", name="top_glow"))
    for sx in (-1, 1):
        P.append(geo.box((0.1, 0.55, 2.2), U(sx * 1.08, 1.1, z), mat="paint_orange", bevel=0.03, name="side"))
    return geo.join(P, "terminal")


@family("Ship_Crate", "Vessels", "ship:crate", variants=3, budget=(300, 6000), pivot=None, lods=(1.0, 0.5),
        views=((35, 25),), render_res=(560, 480), notes="Unit cube (1 x 1 x 1) centred; the game scales it to each crate's collider.")
def ship_crate(v, seed):
    P = []
    mat = ["paint_orange", "paint_charcoal", "paint_white_worn"][v]
    P.append(geo.box((0.96, 0.96, 0.96), mat=mat, bevel=0.06, seg=2, name="crate"))
    for sx in (-1, 1):
        for sy in (-1, 1):
            P.append(geo.box((0.1, 0.1, 1.0), (sx * 0.46, sy * 0.46, 0), mat="dark_metal", bevel=0.02, name="corner"))
    P.append(geo.box((1.0, 0.04, 0.08), (0, -0.49, 0.25), mat="hazard_stripes" if v != 1 else "paint_yellow", name="stripe"))
    P.append(geo.box((0.3, 0.02, 0.15), (0.2, -0.49, -0.1), mat="marking_chevrons", name="label", uv="fit_xz"))
    P += C.handrail((-0.25, -0.5, 0.35), (0.25, -0.5, 0.35), 0.05, 0.015, "dark_metal", up=(0, -1, 0))
    return geo.join(P, "crate")


@family("Ship_Exterior", "Vessels", "ship:exterior", variants=1, budget=(15000, 80000), pivot=None, lods=(1.0, 0.35, 0.12),
        views=((215, 20), (35, 25), (150, -15)), render_res=(800, 560), notes="Industrial base hull around the hall/corridor.")
def ship_exterior(v, seed):
    rng = random.Random(seed)
    P = []
    t = 0.2
    # main hull blocks above and below the hall, with chamfers and panel bands
    for zc, h, nm in ((HH + t + 1.4, 2.8, "top"), (-t - 1.4, 2.8, "bottom")):
        outline = geo.chamfer_rect(20.0, 23.0, 1.6)
        blk = geo.prism(outline, h, (0, HL / 2 + 1.5, zc), mat="paint_white", bevel=0.12, seg=2, name="hull_" + nm)
        P.append(blk)
        P.append(geo.prism(geo.chamfer_rect(20.3, 3.0, 0.5), h * 0.7, (0, HL / 2 + 1.5, zc), mat="paint_orange", bevel=0.06, seg=2, name="band"))
        for k in range(6):
            P.append(geo.box((2.6, 3.2, 0.1), (-7 + k * 2.8, 4.5 + (k % 2) * 6, zc + h / 2 + 0.05 if nm == "top" else zc - h / 2 - 0.05),
                             mat="radiator" if k % 2 else "paint_white_worn", bevel=0.03, name="deck_panel"))
    # side pods (engine nacelles / habitat), cylinders along Unity z with caps
    for sx in (-1, 1):
        pod_prof = [(0.0, -1.0), (2.6, -0.6), (3.6, 0.6), (3.6, 22.0), (3.0, 24.0), (1.4, 25.2), (0.0, 25.2)]
        pod = geo.lathe(pod_prof, (sx * 12.5, -9.0, HH / 2), (-90, 0, 0), "paint_white", 24, "pod", bevel=0.0)
        P.append(pod)
        for zz in (-4.0, 3.0, 10.0):
            P.append(geo.ring(3.72, 3.5, 0.5, (sx * 12.5, zz, HH / 2), (90, 0, 0), "paint_charcoal", sides=24, bevel=0.04, seg=1, name="pod_ring"))
        P.append(geo.ring(3.72, 3.5, 1.4, (sx * 12.5, 6.5, HH / 2), (90, 0, 0), "paint_orange", sides=24, bevel=0.04, seg=1, name="pod_band"))
        # pylons
        P.append(geo.box((4.4, 6.0, 1.2), (sx * 9.2, HL / 2, HH / 2), mat="dark_metal", bevel=0.1, name="pylon"))
        # running lights
        P.append(geo.box((0.3, 1.4, 0.3), (sx * 16.15, -3.0, HH / 2), mat="emissive_red" if sx < 0 else "emissive_cyan", name="nav_light"))
        # window strip on the pod
        for k in range(6):
            P.append(geo.box((0.1, 0.9, 0.5), (sx * 16.1, -1.0 + k * 2.2, HH / 2 + 1.2), mat="emissive_amber", name="pod_window"))
    # engine block at the front end (Unity +z) with big nozzles
    P.append(geo.prism(geo.chamfer_rect(16.0, 8.0, 1.5), 5.0, (0, HL + t + 2.5, HH / 2), (90, 0, 0), "paint_charcoal", bevel=0.12, seg=2, name="engine_block"))
    for sx in (-1, 1):
        P += C.nozzle((sx * 5.0, HL + t + 5.0, HH / 2), (0, 1, 0), 1.0, 2.6, 4.0, mat="titanium", sides=32)
        P.append(geo.torus(2.55, 0.15, (sx * 5.0, HL + t + 9.0, HH / 2), (90, 0, 0), "emissive_cyan", sides=32, ring_sides=6, name="engine_glow"))
    # back face around the hall windows: a frame skin with the two window openings and the corridor mouth
    face_outline = geo.chamfer_rect(20.0, 11.6, 1.6)
    holes = []
    for sx in (-1, 1):
        holes.append(list(reversed([(sx * 4.75 + x, y) for x, y in geo.rounded_rect(4.5, 3.3, 0.22, 4)])))
    holes.append(list(reversed([(x, y - 1.35) for x, y in geo.rounded_rect(3.4, 3.4, 0.3, 4)])))
    face = geo.outline_plate([(x, y + 2.85) for x, y in face_outline], 0.4,
                             None, mat="paint_white", holes=[[(x, y + 2.85) for x, y in hh] for hh in holes], density=1.0, name="back_face", bevel=0.05)
    geo.transform(face, rot=(90, 0, 0))  # faces Unity -z (towards the debris field), outline y -> up
    geo.transform(face, loc=(0, -t - 0.05, 0))
    P.append(face)
    # corridor tube exterior with ribs
    tube = geo.lathe([(1.9, -CL - 0.3), (2.05, -CL), (2.05, -0.3)], (0, 0, CH / 2), (-90, 0, 0), "paint_white_worn", 24,
                     "corr_tube", close_start=False, close_end=False)
    geo.transform(tube, loc=(0, 0, 0))
    P.append(tube)
    for k in range(4):
        P.append(geo.ring(2.15, 2.0, 0.3, (0, -CL + 0.6 + k * 2.2, CH / 2), (90, 0, 0), "paint_orange" if k == 0 else "dark_metal", sides=24, bevel=0.03, seg=1))
    # top: comms mast, dish, beacon
    P += C.dish(Vector((3.5, 6.0, HH + t + 3.2)), Vector((0.2, -0.6, 1)).normalized(), 2.0, 0.55)
    P.append(geo.cyl(0.25, 1.2, (3.5, 6.0, HH + t + 3.0), mat="aluminum", sides=12, name="mast"))
    P += C.antenna_rod((-4.0, 2.0, HH + t + 2.8), (0, 0, 1), 3.5, r=0.05)
    P.append(geo.cyl(0.4, 0.5, (0, 1.0, HH + t + 3.0), mat="emissive_red", sides=16, name="beacon"))
    for k in range(10):
        P += C.greeble_box((rng.uniform(-8, 8), rng.uniform(0, 18), HH + t + 2.85), (rng.uniform(0.6, 1.8), rng.uniform(0.6, 2.4), rng.uniform(0.3, 0.8)),
                           mat=rng.choice(["dark_metal", "paint_charcoal", "paint_white_worn"]), seed=seed + k)
    ob = geo.join(P, "ship_exterior")
    geo.wear_swap(ob, seed, 0.3)
    return ob
