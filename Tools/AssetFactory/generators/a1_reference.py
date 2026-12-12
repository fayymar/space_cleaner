"""
A1 reference assets (art pass quality bar):
  1. Wreck_Satellite      damaged satellite body          (game: wreck type 0 "satellite" body)
  2. Debris_SolarPanel    damaged solar panel             (game: debris type 5, wreck part)
  3. Wreck_FuelTank       damaged fuel tank body          (game: wreck type 1 "fuel_tank" body)
  4. Debris_HullSection   ship hull fragment              (game: debris type 6, wreck part / core)
  5. Tool_Magnet          magnetic grabber (first person) (game: magnet tool view model)

Wreck bodies keep the game's conventions: vertical axis, unit radius (attachment points sit 1 unit
from the axis at height 0, at the angles of WreckFieldGenerator.PointAngle: 0 deg = +Z(Unity) = +Y
here, 90 deg = +X), half heights 0.85 / 1.5 / 1.8; the game scales them by WreckType.Radius.
Wreck parts are long along +Y here (= Unity +Z), centred, about one unit long.
"""
import math
import random

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C


def unity_dir(angle_deg):
    """Horizontal direction of a wreck attachment angle, in Blender coordinates."""
    a = math.radians(angle_deg)
    return Vector((math.sin(a), math.cos(a), 0.0))


# =====================================================================================
# 1. Damaged satellite
# =====================================================================================

@family("Wreck_Satellite", "Wrecks", "wreck_body:0", variants=2, budget=(3000, 20000), pivot=None,
        lods=(1.0, 0.4, 0.15), views=((35, 20), (160, 25), (270, -15)), render_res=(640, 560),
        notes="Body only; solar panels are separate cuttable parts (Debris_SolarPanel) at the 4 drives.")
def satellite(v, seed):
    rng = random.Random(seed)
    P = []
    half_h = 0.72
    if v == 0:
        w = 1.22
        outline = geo.chamfer_rect(w, w, 0.2)
        P.append(geo.prism(outline, half_h * 2 - 0.1, (0, 0, 0), mat="gold_foil", bevel=0.02, seg=2, name="bus"))
        for z in (half_h - 0.03, -half_h + 0.03):
            P.append(geo.prism(geo.chamfer_rect(w + 0.06, w + 0.06, 0.22), 0.07, (0, 0, z), mat="paint_white",
                               bevel=0.018, seg=2, name="deck"))
        # corner posts
        for sx in (-1, 1):
            for sy in (-1, 1):
                p = Vector((sx * (w / 2 - 0.07), sy * (w / 2 - 0.07), 0))
                P.append(geo.box((0.07, 0.07, half_h * 2 - 0.1), p, (0, 0, 45), "paint_white_worn", bevel=0.015, name="post"))
        # equipment panels above/below the drives on each face
        for k, ang in enumerate((0, 90, 180, 270)):
            d = unity_dir(ang)
            side = Vector((d.y, -d.x, 0))
            face = d * (w / 2 + 0.012)
            rot = (90, 0, math.degrees(math.atan2(-d.x, d.y)))
            mat = "radiator" if k % 2 == 0 else "marking_panel_lines"
            P.append(geo.box((w * 0.62, 0.30, 0.02), face + Vector((0, 0, 0.36)), rot, mat, bevel=0.006, seg=1, name="panel"))
            P.append(geo.box((w * 0.5, 0.18, 0.02), face + Vector((0, 0, -0.42)), rot, "paint_white", bevel=0.006, seg=1, name="panel_lo"))
            P += C.bolt_row(face + side * 0.3 + Vector((0, 0, 0.52)), face - side * 0.3 + Vector((0, 0, 0.52)), 5, 0.009, rot)
    else:
        # cylindrical science bus
        prof = [(0.0, -half_h), (0.56, -half_h), (0.6, -half_h + 0.05), (0.6, half_h - 0.05), (0.56, half_h), (0.0, half_h)]
        P.append(geo.lathe(prof, mat="silver_foil", sides=16, name="bus", bevel=0.01, seg=1))
        for z, h, m in ((0.45, 0.18, "paint_white"), (-0.5, 0.12, "paint_orange"), (0.05, 0.08, "hazard_stripes")):
            P.append(geo.ring(0.625, 0.58, h, (0, 0, z), mat=m, sides=16, bevel=0.008, seg=1))
        for z in (half_h + 0.03, -half_h - 0.03):
            P.append(geo.cyl(0.64, 0.06, (0, 0, z), mat="paint_white_worn", sides=16, bevel=0.015, name="deck"))
    # solar array drives at the 4 attachment angles (y = 0, reach ~0.95 units)
    inner = 0.6 if v == 0 else 0.6
    for ang in (0, 90, 180, 270):
        d = unity_dir(ang)
        rot = C.rot_to(d)
        P.append(geo.cyl(0.11, 0.05, d * (inner + 0.03), rot, "dark_metal", sides=16, bevel=0.01, name="drive_flange"))
        P.append(geo.cyl(0.075, 0.28, d * (inner + 0.18), rot, "aluminum", sides=16, bevel=0.01, name="drive"))
        P.append(geo.cyl(0.09, 0.06, d * (inner + 0.33), rot, "paint_orange", sides=16, bevel=0.01, name="drive_collar"))
        P.append(geo.box((0.16, 0.04, 0.05), d * (inner + 0.38), (0, 0, math.degrees(math.atan2(-d.x, d.y))), "dark_metal", bevel=0.008, name="yoke"))
    # top: high-gain dish on a mast (V0) or boom + magnetometer (V1)
    top = half_h + 0.06
    if v == 0:
        P.append(geo.cyl(0.035, 0.26, (0.15, -0.1, top + 0.13), mat="aluminum", sides=10, name="mast"))
        dish_dir = Vector((0.35, -0.5, 0.8)).normalized()
        P += C.dish(Vector((0.15, -0.1, top + 0.27)), dish_dir, 0.36, 0.1)
        P += C.antenna_rod((-0.4, 0.4, top), (-0.2, 0.25, 1), 0.38)
        # broken omni antenna (snapped, bent)
        P += C.antenna_rod((0.42, 0.42, top), (0.9, 0.3, 0.3), 0.14, tip="aluminum")
        P.append(geo.cyl(0.05, 0.08, (-0.35, -0.35, top + 0.04), mat="plastic_dark", sides=12, bevel=0.01, name="tracker"))
        P.append(geo.cyl(0.035, 0.012, (-0.35, -0.35, top + 0.085), mat="glass_dark", sides=12, name="tracker_lens"))
    else:
        P.append(geo.cyl(0.02, 0.9, (0.0, 0.0, top + 0.45), mat="composite", sides=8, name="boom"))
        P.append(geo.cyl(0.07, 0.16, (0.0, 0.0, top + 0.95), mat="paint_white", sides=12, bevel=0.02, name="magnetometer"))
        P += C.dish(Vector((0.3, -0.35, top)), Vector((0.3, -0.6, 0.6)).normalized(), 0.28, 0.08)
    # bottom: main engine + RCS quads
    bot = -half_h - 0.06
    P += C.nozzle((0, 0, bot), (0, 0, -1), 0.05, 0.13, 0.17)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = Vector((sx * 0.42, sy * 0.42, bot + 0.02))
            P.append(geo.box((0.08, 0.08, 0.06), p, mat="dark_metal", bevel=0.01, name="rcs"))
            P += C.nozzle(p + Vector((sx * 0.05, 0, -0.01)), (sx, 0, -0.3), 0.01, 0.022, 0.04, sides=10)
    # torn foil flap hanging from a face
    flap = geo.prism(geo.jagged([(-0.18, 0), (0.18, 0), (0.12, -0.32), (-0.1, -0.26)], 0.03, seed, subdiv=2), 0.006,
                     (0.0, 0, 0), mat="gold_foil", name="flap")
    geo.warp(flap, 0.02, 4.0, seed)
    geo.transform(flap, loc=(-0.2, -0.64, -0.18), rot=(-28, 0, 8))
    P.append(flap)
    body = geo.join(P, "satellite")
    # damage: dents on decks, scorched corner, worn paint on some parts
    geo.dent(body, (0.5, -0.5, half_h + 0.03), 0.25, 0.04, seed)
    geo.scorch(body, (-0.55, -0.45, -0.3), 0.42, seed)
    geo.wear_swap(body, seed, 0.35)
    return body


# =====================================================================================
# 2. Damaged solar panel (wreck part, long along +Y, boom/hinge at -Y)
# =====================================================================================

@family("Debris_SolarPanel", "Debris", "debris:5", variants=4, budget=(600, 4000), max_dim=1.05,
        views=((25, 35), (200, 30)), render_res=(960, 420))
def solar_panel(v, seed):
    rng = random.Random(seed)
    P = []
    W, L = 0.9, 0.86
    y0 = 0.1  # panel centre
    # boom and hinge yoke at the inner (-Y) end
    P.append(geo.cyl(0.032, 0.2, (0, -0.44, 0), (90, 0, 0), "aluminum", sides=12, bevel=0.006, name="boom"))
    P.append(geo.cyl(0.05, 0.05, (0, -0.55, 0), (90, 0, 0), "paint_orange", sides=12, bevel=0.008, name="boom_cap"))
    P.append(geo.box((0.16, 0.06, 0.06), (0, -0.33, 0), mat="dark_metal", bevel=0.01, name="hinge"))
    for sx in (-1, 1):
        P.append(C.strut((sx * 0.06, -0.33, 0), (sx * W * 0.45, y0 - L / 2 + 0.02, 0), 0.012, "aluminum"))
    damaged_cells = v in (1, 2, 3) or rng.random() < 0.5
    torn_half = 1 if v == 1 else None
    missing_half = 0 if v == 2 else None
    for half, sx in enumerate((-1, 1)):
        cx = sx * W / 4
        if half == missing_half:
            # only a twisted frame stub remains
            P.append(geo.box((0.025, L * 0.45, 0.03), (sx * (W / 2 - 0.012), y0 - L * 0.25, 0), (0, 0, 6 * sx), "aluminum", bevel=0.005, name="stub"))
            continue
        keep = None
        if half == torn_half:
            keep = lambda u, vv, s=seed: not (u > 0.05 and vv > 0.12 - 0.25 * (u - 0.05) + 0.08 * math.sin(u * 40 + s))
        mat = "solar_cell_damaged" if (damaged_cells and (half == 1 or v == 3)) else "solar_cell"
        cells = geo.curved_plate(W / 2 - 0.03, L - 0.04, 0.012, None, (cx, y0, 0.006), mat=mat, inner_mat="composite",
                                 keep=keep, seg=(8, 8), jitter=0.02 if keep else 0.0, seed=seed, uv="fit_xy", bevel=0.002)
        P.append(cells)
        # aluminium frame rails around this half
        rails = [((W / 2, 0.022, 0.03), (cx, y0 - L / 2 + 0.011, 0)), ((0.022, L, 0.03), (cx - W / 4 + 0.011, y0, 0)),
                 ((0.022, L, 0.03), (cx + W / 4 - 0.011, y0, 0))]
        if half != torn_half:
            rails.append(((W / 2, 0.022, 0.03), (cx, y0 + L / 2 - 0.011, 0)))
        for size, loc in rails:
            P.append(geo.box(size, loc, mat="aluminum", bevel=0.005, seg=1, name="rail"))
        # back stiffeners
        P.append(geo.box((0.02, L * 0.9, 0.02), (cx, y0, -0.02), mat="dark_metal", bevel=0.004, seg=1, name="rib"))
    # hinge rods between halves
    for yy in (y0 - L * 0.3, y0 + L * 0.3):
        P.append(geo.cyl(0.012, 0.06, (0, yy, 0.0), (0, 90, 0), "steel", sides=10, name="hinge_rod"))
    if v == 3:
        # snapped frame, dangling harness
        P += C.cable([(0.02, -0.3, -0.02), (0.08, -0.15, -0.1), (0.2, -0.12, -0.18), (0.32, -0.2, -0.16)], 0.008, "rubber")
    body = geo.join(P, "solar_panel")
    if v == 2:
        body = geo.apply_modifiers(body)
        geo.warp(body, 0.03, 1.2, seed)
    if v in (1, 3):
        geo.scorch(body, (0.3, y0 + 0.35, 0), 0.22, seed)
    if v == 3:
        b = body.modifiers.new("Bend", "SIMPLE_DEFORM")
        b.deform_method = "BEND"
        b.angle = math.radians(-22)
        b.deform_axis = "X"
        geo.apply_modifiers(body)
    return body


# =====================================================================================
# 3. Damaged fuel tank (wreck body: unit radius, half height 1.5, 3 attachment lugs)
# =====================================================================================

@family("Wreck_FuelTank", "Wrecks", "wreck_body:1", variants=2, budget=(3000, 20000), pivot=None,
        lods=(1.0, 0.4, 0.15), views=((30, 15), (200, 20)), render_res=(560, 720))
def fuel_tank(v, seed):
    rng = random.Random(seed)
    P = []
    R, H = 0.8, 1.5
    zc = 1.0  # cylinder part
    prof = [(0.0, -H)]
    for i in range(1, 7):  # elliptical dome
        a = math.pi / 2 * i / 6
        prof.append((R * math.sin(a), -zc - (H - zc) * math.cos(a)))
    steps = 20
    for i in range(1, steps):
        prof.append((R, -zc + 2 * zc * i / steps))
    for i in range(6, -1, -1):
        a = math.pi / 2 * i / 6
        prof.append((R * math.sin(a), zc + (H - zc) * math.cos(a)))
    shell = geo.lathe(prof, mat="paint_white", sides=48, name="shell")
    if v == 1:
        # wall thickness, then a torn rupture cut through it (inner wall reads as burnt metal)
        s = shell.modifiers.new("Wall", "SOLIDIFY")
        s.thickness = 0.03
        s.offset = -1.0
        s.use_even_offset = True
        geo.apply_modifiers(shell)
        me = shell.data
        attr = me.attributes["sc_mat"]
        for p in me.polygons:
            if Vector((p.center.x, p.center.y, 0)).dot(p.normal) < 0 and abs(p.center.z) < H - 0.05:
                attr.data[p.index].value = geo.lib.INDEX["burnt_metal"]
        d = unity_dir(200)
        c = d * R + Vector((0, 0, 0.25))
        n = 20
        outline = [(math.cos(2 * math.pi * k / n) * 0.3 * (0.7 + 0.6 * rng.random()),
                    math.sin(2 * math.pi * k / n) * 0.4 * (0.7 + 0.6 * rng.random())) for k in range(n)]
        cutter = geo.prism(outline, 0.5, (0, 0, 0), mat="burnt_metal", name="cutter")
        geo.transform(cutter, rot=C.rot_to(d))
        geo.transform(cutter, loc=c)
        geo.boolean_cut(shell, cutter)
        # bent-out petals of skin around the rupture
        side = Vector((d.y, -d.x, 0))
        for k in range(7):
            a = 2 * math.pi * k / 7 + rng.random() * 0.5
            radial = (side * math.cos(a) * 0.3 + Vector((0, 0, 1)) * math.sin(a) * 0.4)
            rim = c + radial * 0.95 - d * 0.02
            pts = geo.jagged([(-0.08, 0), (0.08, 0), (0.0, 0.2 + rng.random() * 0.1)], 0.015, seed + k, subdiv=2)
            petal = geo.prism(pts, 0.01, mat="paint_white_scorched", name="petal", bevel=0.002, seg=1)
            # petal points outward along the radial direction, tilted out of the surface
            fwd = (radial.normalized() * 0.8 + d * 0.6).normalized()
            geo.transform(petal, rot=(90, 0, 0))  # local +Y (petal length) -> +Z
            geo.transform(petal, rot=C.rot_to(fwd))
            geo.transform(petal, loc=rim)
            P.append(petal)
    P.append(shell)
    # orange insulation bands and hazard band
    for z, h, m in ((zc - 0.05, 0.16, "paint_orange"), (-zc + 0.05, 0.16, "paint_orange"), (0.55, 0.07, "hazard_stripes")):
        P.append(geo.ring(R + 0.018, R - 0.01, h, (0, 0, z), mat=m, sides=40, bevel=0.006, seg=1, name="band"))
    # stringers
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        p = Vector((math.cos(a) * (R + 0.01), math.sin(a) * (R + 0.01), 0))
        P.append(geo.box((0.012, 0.06, zc * 2 - 0.36), p, (0, 0, math.degrees(a)), "aluminum", bevel=0.006, seg=1, name="stringer"))
    # mounting collar at y=0 with 3 lugs at 0/120/240 deg (game attachment points)
    P.append(geo.ring(R + 0.08, R - 0.02, 0.16, (0, 0, 0), mat="dark_metal", sides=40, bevel=0.012, seg=2, name="collar"))
    for ang in (0, 120, 240):
        d = unity_dir(ang)
        P.append(geo.box((0.18, 0.16, 0.12), d * (R + 0.13), (0, 0, math.degrees(math.atan2(-d.x, d.y))), "paint_charcoal", bevel=0.02, name="lug"))
        P.append(geo.cyl(0.04, 0.2, d * (R + 0.16), C.rot_to(Vector((d.y, -d.x, 0))), "steel", sides=12, name="lug_pin"))
    # feed line, valves, top & bottom fittings
    ang = math.radians(60)
    line_r = R + 0.07
    pts = [(math.cos(ang) * 0.3, math.sin(ang) * 0.3, H + 0.02), (math.cos(ang) * 0.55, math.sin(ang) * 0.55, H - 0.12),
           (math.cos(ang) * line_r, math.sin(ang) * line_r, zc - 0.1), (math.cos(ang) * line_r, math.sin(ang) * line_r, -zc + 0.1),
           (math.cos(ang) * 0.55, math.sin(ang) * 0.55, -H + 0.12), (math.cos(ang) * 0.2, math.sin(ang) * 0.2, -H - 0.02)]
    P.append(geo.sweep(pts, 0.035, "aluminum", sides=10, smooth=4))
    for z in (0.25, -0.35):
        P.append(geo.cyl(0.06, 0.1, (math.cos(ang) * line_r, math.sin(ang) * line_r, z), mat="paint_charcoal", sides=12, bevel=0.012, name="valve"))
    P.append(geo.cyl(0.14, 0.1, (0, 0, H + 0.03), mat="dark_metal", sides=16, bevel=0.015, name="top_port"))
    P.append(geo.cyl(0.18, 0.08, (0, 0, -H - 0.02), mat="dark_metal", sides=16, bevel=0.015, name="bottom_port"))
    P.append(geo.cyl(0.08, 0.14, (0, 0, -H - 0.1), mat="steel", sides=12, bevel=0.01, name="outlet"))
    for k in range(8):
        a = 2 * math.pi * k / 8
        P.append(C.bolt_head((math.cos(a) * 0.15, math.sin(a) * 0.15, -H - 0.065), (180, 0, 0), 0.012))
    body = geo.join(P, "fuel_tank")
    for k in range(3):
        a = rng.random() * 2 * math.pi
        z = rng.uniform(-0.8, 0.9)
        geo.dent(body, (math.cos(a) * R, math.sin(a) * R, z), rng.uniform(0.15, 0.3), rng.uniform(0.03, 0.06), seed + k)
    geo.scorch(body, (unity_dir(200) * R) + Vector((0, 0, -0.6 if v == 0 else 0.25)), 0.7 if v else 0.45, seed, core=0.22)
    geo.wear_swap(body, seed, 0.5)
    return body


# =====================================================================================
# 4. Hull fragment (wreck part / core, long along +Y, attachment bracket at -Y)
# =====================================================================================

@family("Debris_HullSection", "Debris", "debris:6", variants=4, budget=(600, 4000), max_dim=1.0,
        views=((30, 35), (210, -25)), render_res=(960, 420))
def hull_section(v, seed):
    rng = random.Random(seed)
    P = []
    W, L, R = 0.82, 0.95, 1.1
    hole = None
    if v == 1:
        hole = (rng.uniform(-0.12, 0.12), rng.uniform(0.0, 0.15), 0.13)
    if v == 2:
        hole = (0.0, 0.05, 0.13)  # window port
    rect = [(-W / 2, -L / 2), (W / 2, -L / 2), (W / 2, L / 2 - (0.12 if v % 2 else 0.0)), (-W / 2, L / 2)]
    torn_edges = {2} | ({1} if v in (1, 3) else set()) | ({3} if v == 0 else set())
    outline = geo.jagged(rect, 0.13, seed, keep=lambda i: i not in torn_edges, subdiv=9)
    holes = []
    if hole:
        n = 18
        hx, hy, hr = hole
        ring_pts = [(hx + math.cos(2 * math.pi * k / n) * hr, hy + math.sin(2 * math.pi * k / n) * hr) for k in range(n)]
        if v == 1:
            ring_pts = [(hx + (x - hx) * (0.8 + 0.4 * rng.random()), hy + (y - hy) * (0.8 + 0.4 * rng.random())) for x, y in ring_pts]
        holes.append(list(reversed(ring_pts)))

    skin_mat = ["paint_white", "paint_white_worn", "paint_white", "gold_foil"][v]
    skin = geo.outline_plate(outline, 0.025, R, (0, 0, 0), mat=skin_mat, inner_mat="aluminum_raw", holes=holes,
                             density=0.07, seed=seed, name="skin")
    P.append(skin)
    if v in (0, 2):
        # orange panel band and chevron marking (thin overlay plates following the curve)
        P.append(geo.curved_plate(W * 0.98, 0.16, 0.006, R + 0.001, (0, -L / 2 + 0.2, 0.004), mat="paint_orange",
                                  seg=(12, 2), name="band", keep=lambda u, vv: True))
        P.append(geo.curved_plate(0.3, 0.1, 0.004, R + 0.002, (-0.18 if v == 2 else 0.18, -0.08, 0.006), mat="marking_chevrons",
                                  seg=(4, 1), name="decal", uv="fit_xy"))
    # internal frame: two curved ribs across the width and three stringers along the length
    arc = math.degrees(W / R) * 0.92
    for yy in (-L / 2 + 0.12, 0.12):
        prof = [(R - 0.03, -0.012), (R - 0.09, -0.012), (R - 0.09, 0.012), (R - 0.03, 0.012), (R - 0.03, -0.012)]
        rib = geo.lathe(prof, (0, yy, -R), (90, 0, 0), "dark_metal", 16, "rib", arc=arc, arc_start=90 - arc / 2,
                        close_start=False, close_end=False)
        P.append(rib)
    for u in (-0.25, 0.0, 0.25):
        z = math.cos(u / R) * R - R - 0.05
        x = math.sin(u / R) * R
        ln = L * 0.7 if abs(u) > 0.1 else L * 0.85
        P.append(geo.box((0.025, ln, 0.05), (x * 0.95, -L / 2 + ln / 2 + 0.02, z), (0, math.degrees(u / R), 0), "dark_metal",
                         bevel=0.005, seg=1, name="stringer"))
    # mounting bracket at the inner end (where it was attached)
    P.append(geo.box((0.22, 0.1, 0.12), (0, -L / 2 - 0.02, -0.09), mat="paint_charcoal", bevel=0.015, name="bracket"))
    P.append(geo.cyl(0.035, 0.26, (0, -L / 2 - 0.02, -0.09), (0, 90, 0), "steel", sides=12, name="bracket_pin"))
    P += C.bolt_row((-W * 0.4, -L / 2 + 0.06, 0.004), (W * 0.4, -L / 2 + 0.06, 0.004), 7, 0.01)
    if v == 2:
        # window port with frame and dark glass (the plate has a real opening under it)
        hx, hy, hr = hole
        z = math.cos(hx / R) * R - R
        P.append(geo.ring(hr + 0.035, hr - 0.01, 0.045, (hx, hy, z - 0.008), mat="aluminum", sides=24, bevel=0.006, seg=1, name="port"))
        P.append(geo.cyl(hr, 0.01, (hx, hy, z - 0.015), mat="glass_dark", sides=24, name="glass"))
        P += C.bolt_row((hx - hr - 0.02, hy - hr - 0.02, z + 0.012), (hx + hr + 0.02, hy - hr - 0.02, z + 0.012), 4, 0.007)
    if v == 3:
        # insulation blanket sagging out of the tear
        flap = geo.outline_plate(geo.jagged([(-0.2, -0.15), (0.2, -0.15), (0.2, 0.15), (-0.2, 0.15)], 0.06, seed + 3, subdiv=4),
                                 0.012, None, (0.1, L / 2 - 0.3, -0.06), mat="insulation_white", density=0.05, name="blanket")
        geo.warp(flap, 0.05, 3.0, seed)
        P.append(flap)
    if v in (1, 3):
        P += C.cable([(-0.2, 0.0, -0.08), (-0.25, 0.25, -0.1), (-0.15, 0.45, -0.16), (-0.05, 0.55, -0.12)], 0.01, "rubber")
    body = geo.join(P, "hull_section")
    geo.dent(body, (rng.uniform(-0.2, 0.2), rng.uniform(-0.1, 0.3), 0.0), 0.22, 0.035, seed)
    if v == 1:
        geo.scorch(body, (hole[0], hole[1], 0.0), 0.38, seed)
    elif v == 3:
        geo.scorch(body, (0.25, 0.3, 0.0), 0.25, seed)
    geo.wear_swap(body, seed, 0.4)
    # rotate so the outside faces Unity +Y-ish (Blender +Z) is kept; part already long along +Y
    return body


# =====================================================================================
# 5. Magnetic grabber (first-person view model). Origin = grip centre, forward = +Y (Unity +Z).
# =====================================================================================

@family("Tool_Magnet", "Tools", "tool:magnet", variants=3, budget=(3000, 16000), pivot=None, lods=(1.0, 0.5),
        views=((60, 12), (300, 22), (180, 10)), render_res=(640, 520),
        notes="V0 = base tool, V1 = upgraded (range), V2 = top tier: visual only, same stats.")
def magnet(v, seed):
    P = []
    accent = ["paint_orange", "paint_orange", "paint_yellow"][v]
    glow = "emissive_cyan"
    yb = 0.08  # body axis height above the grip origin

    def along_y(profile, mat, name, sides=28, **kw):
        return geo.lathe(profile, (0, 0, yb), (-90, 0, 0), mat, sides, name, **kw)

    # main body: lathe along +Y (rot -90 about X maps lathe Z to +Y)
    body = [(0.0, -0.20), (0.034, -0.20), (0.042, -0.195), (0.046, -0.18), (0.047, -0.10), (0.050, -0.095),
            (0.050, 0.02), (0.046, 0.05), (0.044, 0.08)]
    P.append(along_y(body, "plastic_white" if v < 2 else "paint_white", "body", bevel=0.003, seg=2))
    P.append(along_y([(0.053, -0.005), (0.057, 0.0), (0.057, 0.06), (0.053, 0.065)], accent, "collar", close_start=False, close_end=False))
    P.append(along_y([(0.0505, -0.16), (0.0505, -0.145)], "paint_charcoal", "groove", close_start=False, close_end=False))
    P.append(along_y([(0.0515, -0.085), (0.0515, -0.07)], glow, "ring_light", close_start=False, close_end=False))
    if v >= 1:
        P.append(along_y([(0.0515, -0.125), (0.0515, -0.113)], glow, "ring_light2", close_start=False, close_end=False))
    # rear cap with a glowing ring
    P.append(geo.ring(0.036, 0.022, 0.012, (0, -0.205, yb), (90, 0, 0), glow, sides=28, name="rear_ring"))
    P.append(geo.cyl(0.018, 0.012, (0, -0.205, yb), (90, 0, 0), "plastic_dark", sides=20, name="rear_dot"))
    # neck towards the emitter
    P.append(along_y([(0.040, 0.06), (0.042, 0.11), (0.034, 0.15)], "dark_metal", "neck", close_start=False, close_end=False))
    # C-shaped emitter claws (open to the front), outline in the YZ plane, extruded along X
    cy, cz = 0.29, yb
    ro, ri = 0.15, 0.108

    def arc(r, a0, a1, n=16):
        return [(cy + math.cos(math.radians(a)) * r, cz + math.sin(math.radians(a)) * r)
                for a in [a0 + (a1 - a0) * i / n for i in range(n + 1)]]
    gap = 36 if v < 2 else 28
    for sgn in (1, -1):
        a0, a1 = (gap, 180 - 24) if sgn > 0 else (-(180 - 24), -gap)
        outer = arc(ro, a0, a1)
        inner = arc(ri, a1, a0)
        P.append(geo.prism(outer + inner, 0.062, (0, 0, 0), mat="plastic_white" if v < 2 else "paint_white", plane="YZ",
                           bevel=0.01, seg=2, name="claw"))
        t0, t1 = (a0, a0 + 22) if sgn > 0 else (a1 - 22, a1)
        tip = arc(ro + 0.004, t0, t1, 5) + arc(ri - 0.004, t1, t0, 5)
        P.append(geo.prism(tip, 0.068, (0, 0, 0), mat=accent, plane="YZ", bevel=0.008, seg=2, name="claw_tip"))
        strip = arc(ri + 0.003, a0 + 10, a1 - 8) + arc(ri - 0.004, a1 - 8, a0 + 10)
        P.append(geo.prism(strip, 0.026, (0, 0, 0), mat=glow, plane="YZ", name="claw_glow"))
        # dark hinge block where the claw meets the neck
        P.append(geo.box((0.07, 0.06, 0.05), (0, cy - ri - 0.03, cz + sgn * 0.055), (sgn * 35, 0, 0), "dark_metal", bevel=0.01, name="claw_root"))
        P.append(geo.cyl(0.02, 0.078, (0, cy - ri - 0.03, cz + sgn * 0.055), (0, 90, 0), "steel", sides=12, name="claw_pin"))
    # emitter core
    P.append(geo.cyl(0.03, 0.04, (0, cy - ri + 0.005, cz), (-90, 0, 0), "chrome", sides=20, bevel=0.005, name="core"))
    P.append(geo.cyl(0.019, 0.006, (0, cy - ri + 0.026, cz), (-90, 0, 0), glow, sides=20, name="core_glow"))
    # top rail with status screen and side plates
    P.append(geo.box((0.034, 0.17, 0.018), (0, -0.07, yb + 0.058), mat="paint_charcoal", bevel=0.006, name="rail"))
    P.append(geo.box((0.024, 0.05, 0.004), (0, -0.1, yb + 0.068), mat="screen_cyan", name="screen", uv="fit_xy"))
    P.append(geo.box((0.02, 0.012, 0.004), (0, -0.03, yb + 0.068), mat="emissive_cyan" if v else "emissive_amber", name="led"))
    for sx in (-1, 1):
        P.append(geo.box((0.006, 0.12, 0.05), (sx * 0.057, -0.06, yb), mat="vent_grille", bevel=0.002, name="vent"))
        P += C.bolt_row((sx * 0.06, -0.14, yb + 0.03), (sx * 0.06, 0.0, yb + 0.03), 3, 0.004, (0, 90 * sx, 0))
    if v == 2:
        for sx in (-1, 1):
            P.append(geo.box((0.012, 0.09, 0.02), (sx * 0.064, 0.02, yb - 0.035), mat="emissive_cyan", bevel=0.003, name="t3_strip"))
    # pistol grip, trigger and guard
    P.append(geo.box((0.042, 0.06, 0.13), (0, 0, -0.005), (-14, 0, 0), "rubber_grip", bevel=0.016, seg=3, name="grip"))
    P.append(geo.box((0.046, 0.066, 0.02), (0, 0.016, -0.072), (-14, 0, 0), "paint_charcoal", bevel=0.006, name="grip_cap"))
    P.append(geo.box((0.014, 0.02, 0.036), (0, 0.05, 0.032), (-10, 0, 0), accent, bevel=0.005, name="trigger"))
    P.append(geo.sweep([(0, 0.03, 0.06), (0, 0.085, 0.045), (0, 0.085, 0.005), (0, 0.04, -0.02)], 0.006, "dark_metal", sides=8, smooth=3))
    # supply hose from the grip bottom
    hose = [(0, 0.02, -0.08), (0, 0.0, -0.16), (0.01, -0.06, -0.24), (0.03, -0.16, -0.3)]
    P.append(geo.sweep(hose, 0.014, "rubber", sides=10, smooth=4))
    for k in range(4):
        p = Vector(hose[1]).lerp(Vector(hose[2]), k / 4)
        P.append(geo.cyl(0.017, 0.008, p, C.rot_to(Vector(hose[2]) - Vector(hose[1])), "dark_metal", sides=10, name="hose_ring"))
    tool = geo.join(P, "magnet")
    return tool
