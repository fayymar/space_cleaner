"""
A2 debris library: visual variants of the EXISTING debris types (no new game types). The game picks a
variant from the piece id, so value, units, magnet rules and the save format are unchanged.

  debris:0 bolt   -> bolts, nuts, washers, brackets, rivet plates      (max dim 1.1, like the prototype)
  debris:1 wire   -> cables with plugs, bundles, pipes, hoses           (max dim 1.9)
  debris:2 board  -> circuit boards, modules, battery packs, antennas  (max dim 1.2)
  debris:3 panel  -> hull plates, insulation, radiator fins, truss bits (max dim 1.45)
  debris:4 tank   -> tank shells, pressure spheres, bottles, nozzles   (max dim 1.25)
  debris:7 engine_block -> engines (wreck core)                         (max dim 1.0)
  wreck_body:2 rocket stage body (unit radius, half height 1.8, 5 attachment points)
  decor:*   far set dressing for the sectors (visual only, no collision, no gameplay)
"""
import math
import random

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C


# =====================================================================================
# debris:0 - fasteners
# =====================================================================================

def _thread(P, z0, z1, r, mat="steel"):
    n = int((z1 - z0) / 0.06)
    for i in range(n):
        P.append(geo.torus(r, r * 0.12, (0, 0, z0 + (i + 0.5) * (z1 - z0) / n), mat=mat, sides=12, ring_sides=4, name="thread"))


@family("Debris_Bolt", "Debris", "debris:0", variants=6, budget=(100, 1600), max_dim=1.1, views=((35, 25), (200, 15)),
        render_res=(720, 380))
def bolt(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # hex bolt with washer, threaded shank
        P.append(geo.hex_prism(0.34, 0.22, (0, 0, 0.42), mat="steel", bevel=0.03, name="head"))
        P.append(geo.cyl(0.38, 0.04, (0, 0, 0.29), mat="steel", sides=24, bevel=0.01, name="washer"))
        P.append(geo.cyl(0.15, 0.75, (0, 0, -0.1), mat="steel", sides=16, bevel=0.02, name="shank"))
        _thread(P, -0.46, 0.05, 0.152)
    elif v == 1:  # big nut
        P.append(geo.hex_prism(0.5, 0.36, mat="steel", bevel=0.04, name="nut"))
        geo.boolean_cut(P[0], geo.cyl(0.22, 0.6, mat="dark_metal", sides=20, name="cut"))
        _thread(P, -0.16, 0.16, 0.23, "dark_metal")
    elif v == 2:  # stack of washers on a short stud, one bent
        for i in range(3):
            w = geo.ring(0.42, 0.17, 0.05, (0, 0, i * 0.07), (rng.uniform(-6, 6), rng.uniform(-6, 6), 0),
                         mat=["steel", "copper", "aluminum"][i], sides=28, bevel=0.012, seg=1)
            P.append(w)
        P.append(geo.cyl(0.15, 0.45, (0, 0, 0.05), mat="steel", sides=16, bevel=0.02, name="stud"))
        P.append(geo.hex_prism(0.24, 0.14, (0, 0, 0.3), mat="steel", bevel=0.02, name="nut"))
    elif v == 3:  # L bracket with two bolts
        P.append(geo.box((0.7, 0.32, 0.06), (0, 0, -0.2), mat="paint_charcoal", bevel=0.02, name="base"))
        P.append(geo.box((0.06, 0.32, 0.5), (0.32, 0, 0.02), mat="paint_charcoal", bevel=0.02, name="upright"))
        P.append(geo.prism([(0, 0), (0.25, 0), (0, 0.25)], 0.04, (0.29, 0, -0.17), (90, 0, 180), "paint_charcoal", bevel=0.01, name="gusset"))
        for x in (-0.2, 0.05):
            P.append(geo.hex_prism(0.08, 0.06, (x, 0, -0.14), mat="steel", bevel=0.01))
            P.append(geo.cyl(0.04, 0.25, (x, 0, -0.26), mat="steel", sides=10))
    elif v == 4:  # torn rivet plate
        pts = geo.jagged([(-0.45, -0.3), (0.45, -0.3), (0.45, 0.3), (-0.45, 0.3)], 0.12, seed, subdiv=3)
        P.append(geo.outline_plate(pts, 0.05, None, mat="aluminum_raw", density=0.12, name="plate"))
        for x in (-0.3, -0.1, 0.1, 0.3):
            for y in (-0.15, 0.15):
                P.append(geo.cyl(0.05, 0.05, (x, y, 0.02), mat="steel", sides=10, bevel=0.015, seg=1))
        P.append(geo.hex_prism(0.11, 0.1, (0.0, 0.0, 0.08), mat="paint_orange", bevel=0.015))
    else:  # socket cap screw, bent
        P.append(geo.cyl(0.26, 0.26, (0, 0, 0.4), mat="dark_metal", sides=24, bevel=0.035, name="head"))
        P.append(geo.cyl(0.13, 0.8, (0, 0, -0.12), mat="dark_metal", sides=16, bevel=0.02, name="shank"))
        _thread(P, -0.5, 0.0, 0.132, "dark_metal")
    ob = geo.join(P, "bolt")
    if v == 5:
        b = ob.modifiers.new("Bend", "SIMPLE_DEFORM")
        b.deform_method = "BEND"
        b.angle = math.radians(25)
        b.deform_axis = "X"
        geo.apply_modifiers(ob)
    return ob


# =====================================================================================
# debris:1 - cables, pipes, hoses
# =====================================================================================

def _wiggle(rng, n, length, amp):
    pts = []
    for i in range(n):
        t = i / (n - 1)
        pts.append((-length / 2 + length * t, (rng.random() - 0.5) * amp, (rng.random() - 0.5) * amp))
    return pts


@family("Debris_Wire", "Debris", "debris:1", variants=5, budget=(200, 2500), max_dim=1.9, views=((30, 35), (200, 20)),
        render_res=(720, 380))
def wire(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # cable with connectors at both ends
        pts = _wiggle(rng, 6, 1.8, 0.45)
        P += C.cable(pts, 0.05, "plastic_dark")
        P += C.cable(list(reversed(pts[:2])) + [pts[0]], 0.05, "plastic_dark") if False else []
        P.append(geo.box((0.16, 0.12, 0.12), pts[0], mat="paint_orange", bevel=0.02, name="plug0"))
    elif v == 1:  # bundle of 3 cables with ties
        base = _wiggle(rng, 6, 1.8, 0.35)
        cols = ["paint_orange", "plastic_dark", "paint_red"]
        for k in range(3):
            off = Vector((0, math.cos(k * 2.1) * 0.06, math.sin(k * 2.1) * 0.06))
            P.append(geo.sweep([Vector(p) + off for p in base], 0.035, cols[k], sides=8, smooth=4))
        for t in (0.25, 0.5, 0.75):
            i = int(t * (len(base) - 1))
            p = Vector(base[i]).lerp(Vector(base[i + 1]), 0.5)
            d = Vector(base[i + 1]) - Vector(base[i])
            P.append(geo.torus(0.11, 0.018, p, C.rot_to(d), "plastic_white", sides=14, ring_sides=5))
        # frayed ends
        for k in range(5):
            P.append(geo.sweep([base[-1], Vector(base[-1]) + Vector((0.1, (rng.random() - 0.5) * 0.15, (rng.random() - 0.5) * 0.15))],
                               0.008, "copper", sides=5, smooth=0))
    elif v == 2:  # bent pipe with flanges
        pts = [(-0.85, 0, 0), (-0.3, 0, 0), (0.1, 0.25, 0.1), (0.4, 0.6, 0.15)]
        P.append(geo.sweep(pts, 0.08, "aluminum", sides=14, smooth=5))
        P.append(geo.cyl(0.15, 0.05, pts[0], (0, 90, 0), "dark_metal", sides=16, bevel=0.01))
        for k in range(6):
            a = 2 * math.pi * k / 6
            P.append(C.bolt_head((pts[0][0] - 0.03, math.cos(a) * 0.115, math.sin(a) * 0.115), (0, -90, 0), 0.02))
        P.append(geo.cyl(0.1, 0.1, (-0.45, 0, 0), (0, 90, 0), "paint_charcoal", sides=14, bevel=0.015, name="valve"))
        P.append(geo.cyl(0.03, 0.12, (-0.45, 0, 0.13), mat="steel", sides=8))
        P.append(geo.box((0.22, 0.04, 0.03), (-0.45, 0, 0.2), mat="paint_red", bevel=0.01))
    elif v == 3:  # coiled hose with fitting
        pts = []
        for i in range(40):
            a = i / 39 * math.pi * 3.2
            r = 0.45 - i * 0.004
            pts.append((math.cos(a) * r, math.sin(a) * r, -0.15 + i * 0.008))
        P.append(geo.sweep(pts, 0.045, "rubber", sides=8, smooth=1))
        P.append(geo.cyl(0.07, 0.14, pts[-1], (0, 90, 30), "steel", sides=12, bevel=0.01))
    else:  # connector block with cable stubs
        P.append(geo.box((0.4, 0.3, 0.22), mat="plastic_dark", bevel=0.04, name="block"))
        P.append(geo.box((0.3, 0.02, 0.12), (0, 0.16, 0), mat="led_strip", name="pins", uv="fit_xz"))
        for k in range(3):
            y = -0.1 + k * 0.1
            P += C.cable([(0.2, y, 0), (0.5, y + 0.05, 0.1), (0.8, y + (rng.random() - 0.5) * 0.3, -0.1)], 0.03,
                         ["paint_orange", "paint_yellow", "plastic_white"][k], plug=False)
    return geo.join(P, "wire")


# =====================================================================================
# debris:2 - electronics
# =====================================================================================

@family("Debris_Board", "Debris", "debris:2", variants=5, budget=(200, 3000), max_dim=1.2, views=((30, 40), (210, 25)),
        render_res=(720, 400))
def board(v, seed):
    rng = random.Random(seed)
    P = []
    if v in (0, 3):  # circuit board with components (v3: snapped)
        outline = [(-0.6, -0.4), (0.6, -0.4), (0.6, 0.4), (-0.6, 0.4)]
        if v == 3:
            outline = geo.jagged(outline, 0.18, seed, keep=lambda i: i != 1, subdiv=5)
        P.append(geo.outline_plate(outline, 0.04, None, mat="pcb_green", density=0.15, name="pcb", uv="fit_xy"))
        for k in range(rng.randint(5, 8)):
            x, y = rng.uniform(-0.45, 0.4), rng.uniform(-0.28, 0.28)
            w, h = rng.uniform(0.08, 0.22), rng.uniform(0.06, 0.18)
            P.append(geo.box((w, h, 0.04), (x, y, 0.04), mat="plastic_dark", bevel=0.006, seg=1, name="chip"))
        for k in range(4):
            P.append(geo.cyl(0.035, 0.09, (rng.uniform(-0.5, 0.5), rng.uniform(-0.3, 0.3), 0.065), mat="aluminum", sides=12, bevel=0.006, seg=1))
        P.append(geo.box((0.18, 0.08, 0.07), (0.48, 0.25, 0.055), mat="steel", bevel=0.01, name="port"))
        P.append(geo.box((0.12, 0.12, 0.05), (-0.2, 0.0, 0.065), mat="vent_grille", bevel=0.005, name="heatsink"))
    elif v == 1:  # avionics module box with fins and connectors
        P.append(geo.box((0.9, 0.55, 0.35), mat="paint_white_worn", bevel=0.04, name="box"))
        for k in range(7):
            P.append(geo.box((0.02, 0.5, 0.1), (-0.36 + k * 0.12, 0, 0.22), mat="aluminum", bevel=0.005, seg=1, name="fin"))
        P.append(geo.box((0.5, 0.02, 0.12), (0, -0.285, -0.02), mat="led_strip", name="leds", uv="fit_xz"))
        for x in (-0.3, 0.3):
            P.append(geo.cyl(0.07, 0.1, (x, 0.3, 0), (90, 0, 0), "steel", sides=14, bevel=0.01))
        P.append(geo.box((0.2, 0.01, 0.08), (0.2, -0.28, 0.1), mat="marking_chevrons", name="label", uv="fit_xz"))
    elif v == 2:  # battery pack: cells in a frame
        P.append(geo.box((0.9, 0.5, 0.08), (0, 0, -0.22), mat="paint_charcoal", bevel=0.02, name="tray"))
        for i in range(4):
            for j in range(2):
                cell = geo.cyl(0.1, 0.36, (-0.33 + i * 0.22, -0.12 + j * 0.24, 0.0), mat="paint_blue" if (i + j) % 3 else "paint_orange",
                               sides=16, bevel=0.015)
                P.append(cell)
                P.append(geo.cyl(0.04, 0.03, (-0.33 + i * 0.22, -0.12 + j * 0.24, 0.19), mat="steel", sides=10))
        P.append(geo.box((0.9, 0.04, 0.06), (0, 0, 0.2), mat="copper", bevel=0.01, name="busbar"))
        P.append(geo.box((0.06, 0.5, 0.42), (-0.47, 0, -0.02), mat="paint_charcoal", bevel=0.015))
    else:  # patch antenna / sensor module
        P.append(geo.box((0.7, 0.7, 0.06), mat="aluminum", bevel=0.02, name="ground"))
        for i in range(2):
            for j in range(2):
                P.append(geo.box((0.22, 0.22, 0.02), (-0.16 + i * 0.32, -0.16 + j * 0.32, 0.04), mat="gold_foil", bevel=0.004, seg=1))
        P.append(geo.cyl(0.08, 0.3, (0, 0, -0.18), mat="plastic_dark", sides=14, bevel=0.02))
        P += C.cable([(0, 0, -0.33), (0.1, 0.2, -0.45), (0.35, 0.25, -0.5)], 0.02, "rubber")
    ob = geo.join(P, "board")
    if rng.random() < 0.5:
        geo.scorch(ob, (rng.uniform(-0.3, 0.3), rng.uniform(-0.2, 0.2), 0.1), 0.25, seed)
    return ob


# =====================================================================================
# debris:3 - plates, insulation, radiator, truss
# =====================================================================================

@family("Debris_Panel", "Debris", "debris:3", variants=5, budget=(200, 3000), max_dim=1.45, views=((30, 40), (210, -25)),
        render_res=(720, 420))
def panel(v, seed):
    rng = random.Random(seed)
    P = []
    rect = [(-0.7, -0.5), (0.7, -0.5), (0.7, 0.5), (-0.7, 0.5)]
    if v in (0, 1):
        outline = geo.jagged(rect, 0.16, seed, keep=lambda i: i in (0,) if v == 0 else i in (3,), subdiv=7)
        mat = "marking_panel_lines" if v == 0 else "paint_orange_worn"
        P.append(geo.outline_plate(outline, 0.035, 2.5 if v == 1 else None, mat=mat, inner_mat="aluminum_raw", density=0.09, seed=seed))
        P.append(geo.box((1.3, 0.05, 0.06), (0, -0.1, -0.05), mat="dark_metal", bevel=0.01, name="stiffener"))
        P += C.bolt_row((-0.6, -0.44, 0.02), (0.6, -0.44, 0.02), 8, 0.018)
        if v == 0:
            P.append(geo.box((0.4, 0.14, 0.006), (0.25, 0.25, 0.02), mat="hazard_stripes", name="decal", uv="fit_xy"))
    elif v == 2:  # gold MLI blanket fragment
        outline = geo.jagged(rect, 0.2, seed, subdiv=6)
        b = geo.outline_plate(outline, 0.03, None, mat="gold_foil", inner_mat="silver_foil", density=0.06, seed=seed, name="mli")
        geo.warp(b, 0.07, 2.2, seed)
        P.append(b)
        P.append(geo.box((1.0, 0.04, 0.02), (0, 0.3, 0.02), mat="fabric_white", bevel=0.005, name="seam"))
    elif v == 3:  # radiator fin panel
        P.append(geo.box((1.3, 0.9, 0.04), mat="radiator", bevel=0.01, name="radiator", uv="fit_xy"))
        for k in range(6):
            P.append(geo.cyl(0.02, 0.86, (-0.55 + k * 0.22, 0, -0.04), (90, 0, 0), "aluminum", sides=8))
        P.append(geo.cyl(0.04, 1.3, (0, -0.46, -0.04), (0, 90, 0), "aluminum", sides=10))
        P.append(geo.box((0.12, 0.12, 0.08), (0.62, -0.46, -0.04), mat="dark_metal", bevel=0.015))
    else:  # truss piece
        L = 1.4
        for y, z in ((-0.15, -0.15), (0.15, -0.15), (0.0, 0.12)):
            P.append(geo.cyl(0.035, L, (0, y, z), (0, 90, 0), "aluminum", sides=10, bevel=0.005))
        nodes = [(-L / 2 + L * k / 4) for k in range(5)]
        for k, x in enumerate(nodes[:-1]):
            x2 = nodes[k + 1]
            P.append(C.strut((x, -0.15, -0.15), (x2, 0.15, -0.15), 0.018))
            P.append(C.strut((x, 0.15, -0.15), (x2, 0.0, 0.12), 0.018))
            P.append(C.strut((x, 0.0, 0.12), (x2, -0.15, -0.15), 0.018))
        for x in nodes:
            P.append(geo.box((0.06, 0.38, 0.06), (x, 0, -0.15), mat="paint_charcoal", bevel=0.01, name="node"))
        P.append(geo.box((0.06, 0.06, 0.32), (nodes[-1], 0, -0.02), mat="paint_orange", bevel=0.01))
    ob = geo.join(P, "panel")
    if v in (0, 1):
        geo.dent(ob, (rng.uniform(-0.3, 0.3), rng.uniform(-0.2, 0.2), 0.0), 0.3, 0.05, seed)
    if v == 4 and rng.random() < 0.6:
        b = ob.modifiers.new("Bend", "SIMPLE_DEFORM")
        b.deform_method = "BEND"
        b.angle = math.radians(18)
        b.deform_axis = "Y"
        geo.apply_modifiers(ob)
    geo.wear_swap(ob, seed, 0.4)
    return ob


# =====================================================================================
# debris:4 - tanks & pressure vessels
# =====================================================================================

@family("Debris_Tank", "Debris", "debris:4", variants=4, budget=(400, 4000), max_dim=1.25, views=((30, 25), (210, 15)),
        render_res=(640, 460))
def tank(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # torn cylinder end of a tank: dome + short barrel, open edge
        prof = [(0.0, 0.55)] + [(0.45 * math.sin(math.pi / 2 * i / 6), 0.25 + 0.3 * math.cos(math.pi / 2 * i / 6)) for i in range(1, 7)]
        prof += [(0.45, 0.25 - 0.08 * i) for i in range(1, 10)]
        shell = geo.lathe(prof, mat="paint_white_worn", sides=32, close_start=False, close_end=False, name="shell")
        s = shell.modifiers.new("Wall", "SOLIDIFY")
        s.thickness = 0.025
        s.offset = -1
        geo.apply_modifiers(shell)
        cut = geo.prism(geo.jagged([(-0.8, -0.9), (0.8, -0.9), (0.8, -0.35), (-0.8, -0.35)], 0.18, seed, keep=lambda i: i != 2, subdiv=8),
                        1.2, (0, 0, 0), (90, 0, 0), "burnt_metal", name="cut")
        geo.boolean_cut(shell, cut)
        P.append(shell)
        P.append(geo.ring(0.47, 0.44, 0.08, (0, 0, 0.18), mat="paint_orange", sides=32, bevel=0.006, seg=1))
        P.append(geo.cyl(0.08, 0.12, (0, 0, 0.58), mat="dark_metal", sides=12, bevel=0.01))
    elif v == 1:  # spherical pressure vessel with straps (COPV)
        P.append(geo.sphere(0.45, mat="composite", seg_u=28, seg_v=14, name="sphere"))
        for a in (0, 90):
            P.append(geo.torus(0.46, 0.02, rot=(90, 0, a), mat="paint_charcoal", sides=32, ring_sides=5))
        P.append(geo.cyl(0.08, 0.16, (0, 0, 0.5), mat="steel", sides=12, bevel=0.01))
        P.append(geo.hex_prism(0.06, 0.08, (0, 0, 0.6), mat="paint_orange", bevel=0.01))
        P += C.cable([(0, 0, 0.62), (0.1, 0.1, 0.75), (0.35, 0.15, 0.7)], 0.02, "aluminum", plug=False)
    elif v == 2:  # gas bottle
        prof = [(0.0, -0.55), (0.25, -0.55), (0.28, -0.5), (0.28, 0.35)] + \
               [(0.28 * math.cos(math.pi / 2 * i / 5), 0.35 + 0.2 * math.sin(math.pi / 2 * i / 5)) for i in range(1, 5)] + [(0.0, 0.57)]
        P.append(geo.lathe(prof, mat="paint_yellow", sides=24, name="bottle", bevel=0.01, seg=1))
        P.append(geo.ring(0.29, 0.27, 0.12, (0, 0, -0.1), mat="hazard_stripes", sides=24))
        P.append(geo.cyl(0.06, 0.14, (0, 0, 0.62), mat="steel", sides=12, bevel=0.01))
        P.append(geo.cyl(0.03, 0.18, (0.06, 0, 0.66), (0, 90, 0), "steel", sides=8))
        P.append(geo.cyl(0.06, 0.03, (0, 0, 0.7), mat="paint_red", sides=12))
    else:  # nozzle fragment
        P += C.nozzle((0, 0, 0.35), (0, 0, -1), 0.12, 0.45, 0.8, mat="burnt_metal", sides=28)
        P.append(geo.cyl(0.16, 0.12, (0, 0, 0.42), mat="dark_metal", sides=16, bevel=0.015))
        for k in range(3):
            a = 2 * math.pi * k / 3
            P.append(geo.box((0.06, 0.06, 0.3), (math.cos(a) * 0.2, math.sin(a) * 0.2, 0.3), (0, 0, math.degrees(a)), "steel", bevel=0.01))
    ob = geo.join(P, "tank")
    if v in (0, 2):
        geo.dent(ob, (0.3, 0.2, 0.0), 0.3, 0.05, seed)
    geo.scorch(ob, (rng.uniform(-0.4, 0.4), -0.4, rng.uniform(-0.3, 0.3)), 0.35, seed)
    return ob


# =====================================================================================
# debris:7 - engine block (core of the rocket stage; nozzle down)
# =====================================================================================

@family("Debris_EngineBlock", "Debris", "debris:7", variants=3, budget=(1500, 8000), max_dim=1.0, views=((30, 15), (200, 30)),
        render_res=(560, 520))
def engine(v, seed):
    rng = random.Random(seed)
    P = []
    if v in (0, 1):
        P += C.nozzle((0, 0, -0.05), (0, 0, -1), 0.1, 0.36, 0.5, mat="burnt_metal" if v else "titanium", sides=32)
        for k in range(10):  # cooling channels on the bell
            a = 2 * math.pi * k / 10
            P.append(geo.sweep([(math.cos(a) * 0.11, math.sin(a) * 0.11, -0.08), (math.cos(a) * 0.36, math.sin(a) * 0.36, -0.55)],
                               0.01, "copper", sides=5, smooth=0))
        P.append(geo.cyl(0.16, 0.25, (0, 0, 0.1), mat="dark_metal", sides=20, bevel=0.02, name="chamber"))
        P.append(geo.cyl(0.38, 0.06, (0, 0, 0.42), mat="paint_charcoal", sides=24, bevel=0.015, name="mount"))
        for k in range(4):
            a = 2 * math.pi * k / 4 + math.pi / 4
            P.append(C.strut((math.cos(a) * 0.32, math.sin(a) * 0.32, 0.4), (math.cos(a) * 0.12, math.sin(a) * 0.12, 0.15), 0.025, "steel"))
        for sx, m in ((1, "paint_orange"), (-1, "aluminum")):
            P.append(geo.cyl(0.08, 0.22, (sx * 0.22, 0.05, 0.22), mat=m, sides=14, bevel=0.015, name="pump"))
            P.append(geo.sweep([(sx * 0.22, 0.05, 0.1), (sx * 0.16, 0.0, 0.0), (sx * 0.06, 0.0, 0.05)], 0.025, "steel", sides=8, smooth=3))
        P.append(geo.cyl(0.06, 0.18, (0, -0.25, 0.28), (90, 0, 0), "steel", sides=12, name="line"))
    else:  # cluster of 3 thrusters on a plate
        P.append(geo.cyl(0.42, 0.08, (0, 0, 0.3), mat="paint_charcoal", sides=6, bevel=0.02, name="plate"))
        for k in range(3):
            a = 2 * math.pi * k / 3
            c = (math.cos(a) * 0.2, math.sin(a) * 0.2, 0.2)
            P += C.nozzle(c, (0, 0, -1), 0.05, 0.16, 0.42, mat="titanium" if k else "burnt_metal", sides=20)
            P.append(geo.cyl(0.07, 0.12, (c[0], c[1], 0.32), mat="dark_metal", sides=12, bevel=0.01))
        P.append(geo.box((0.2, 0.2, 0.2), (0, 0, 0.45), mat="paint_white_worn", bevel=0.03))
    ob = geo.join(P, "engine")
    geo.scorch(ob, (0, 0, -0.4), 0.5, seed)
    return ob


# =====================================================================================
# wreck_body:2 - rocket stage (unit radius, half height 1.8, 5 attachment points at y = 0)
# =====================================================================================

@family("Wreck_RocketStage", "Wrecks", "wreck_body:2", variants=2, budget=(3000, 20000), pivot=None, lods=(1.0, 0.4, 0.15),
        views=((30, 12), (200, 18)), render_res=(480, 720))
def rocket_stage(v, seed):
    rng = random.Random(seed)
    P = []
    R = 0.82
    # tank barrel with ribs
    prof = [(R * 0.96, -1.05), (R, -0.98)] + [(R, -0.98 + 0.12 * i) for i in range(1, 19)] + [(R * 0.96, 1.25), (R * 0.9, 1.4)]
    body = geo.lathe(prof, mat="paint_white_worn" if v else "paint_white", sides=40, close_start=False, close_end=False, name="barrel")
    P.append(body)
    P.append(geo.cyl(R * 0.9, 0.04, (0, 0, 1.4), mat="dark_metal", sides=40, name="top_cap"))
    # interstage (torn open top)
    inter = geo.lathe([(R * 0.9, 1.4), (R * 0.86, 1.8)], mat="paint_charcoal", sides=40, close_start=False, close_end=False, name="interstage")
    s = inter.modifiers.new("Wall", "SOLIDIFY")
    s.thickness = 0.03
    geo.apply_modifiers(inter)
    cut = geo.prism(geo.jagged([(-1.2, 0.0), (1.2, 0.0), (1.2, 0.6), (-1.2, 0.6)], 0.25, seed, keep=lambda i: i != 0, subdiv=10),
                    2.4, (0, 0, 1.62), (90, 0, 0), "burnt_metal", name="cut")
    geo.boolean_cut(inter, cut)
    P.append(inter)
    # bands & markings
    P.append(geo.ring(R + 0.012, R - 0.01, 0.22, (0, 0, 0.95), mat="paint_orange", sides=40, bevel=0.005, seg=1))
    P.append(geo.ring(R + 0.012, R - 0.01, 0.08, (0, 0, 0.55), mat="hazard_stripes", sides=40))
    P.append(geo.ring(R + 0.012, R - 0.01, 0.3, (0, 0, -0.65), mat="paint_charcoal", sides=40, bevel=0.005, seg=1))
    # mounting collar at y=0 (5 attachment lugs at 0, 72, ... deg)
    P.append(geo.ring(R + 0.07, R - 0.02, 0.14, (0, 0, 0), mat="dark_metal", sides=40, bevel=0.01, seg=2))
    for k in range(5):
        a = math.radians(72 * k)
        d = Vector((math.sin(a), math.cos(a), 0))
        P.append(geo.box((0.16, 0.14, 0.12), d * (R + 0.11), (0, 0, -math.degrees(a)), "paint_charcoal", bevel=0.02, name="lug"))
    # thrust structure and engine bay (the engine itself is the cuttable core)
    P.append(geo.cyl(R * 0.98, 0.25, (0, 0, -1.17), mat="dark_metal", sides=40, bevel=0.02, name="thrust_frame"))
    P.append(geo.lathe([(R * 0.95, -1.3), (R * 0.7, -1.8)], mat="paint_charcoal", sides=40, close_start=False, close_end=False, name="skirt"))
    for k in range(8):
        a = 2 * math.pi * k / 8
        P.append(C.strut((math.cos(a) * R * 0.9, math.sin(a) * R * 0.9, -1.3), (math.cos(a) * 0.3, math.sin(a) * 0.3, -1.75), 0.03, "steel"))
    P.append(geo.cyl(0.32, 0.12, (0, 0, -1.7), mat="burnt_metal", sides=24, bevel=0.02, name="engine_mount"))
    # raceway & feedlines
    for side in (0.3, 2.4):
        a = side
        P.append(geo.box((0.1, 0.07, 2.2), (math.cos(a) * (R + 0.03), math.sin(a) * (R + 0.03), 0.15), (0, 0, math.degrees(a)),
                         "paint_charcoal", bevel=0.02, name="raceway"))
    # fins (2 of 4 broken off)
    for k in range(4):
        if v == 1 and k in (1, 2):
            continue
        a = math.pi / 4 + k * math.pi / 2
        fin = geo.prism([(0, 0), (0.45, -0.2), (0.45, -0.55), (0, -0.7)], 0.04, (0, 0, 0), mat="paint_charcoal", bevel=0.01, name="fin", plane="XZ")
        geo.transform(fin, loc=(R, 0, -1.1))
        geo.transform(fin, rot=(0, 0, math.degrees(a)))
        P.append(fin)
    ob = geo.join(P, "rocket_stage")
    for k in range(3):
        a = rng.random() * 2 * math.pi
        geo.dent(ob, (math.cos(a) * R, math.sin(a) * R, rng.uniform(-0.7, 1.1)), 0.3, 0.05, seed + k)
    geo.scorch(ob, (0, 0, -1.5), 0.9, seed, core=0.3)
    geo.scorch(ob, (0.5, -0.6, 1.5), 0.6, seed + 1, core=0.25)
    geo.wear_swap(ob, seed, 0.4)
    return ob


# =====================================================================================
# decor - far set dressing for the sectors (visual only)
# =====================================================================================

@family("Decor_StationModule", "Decor", "decor:station_module", variants=2, budget=(3000, 25000), max_dim=14.0,
        lods=(1.0, 0.35, 0.12), views=((35, 20),), render_res=(960, 540))
def station_module(v, seed):
    rng = random.Random(seed)
    P = []
    R, L = 2.0, 9.0
    prof = [(R * 0.5, -L / 2 - 0.4), (R * 0.8, -L / 2 - 0.2), (R, -L / 2)] + [(R, -L / 2 + L * i / 12) for i in range(1, 12)] + [(R, L / 2), (R * 0.8, L / 2 + 0.2), (R * 0.5, L / 2 + 0.4)]
    shell = geo.lathe(prof, (0, 0, 0), (0, 90, 0), "insulation_white", 32, close_start=True, close_end=True, name="module")
    P.append(shell)
    for k, x in enumerate((-3.0, 0.0, 3.0)):
        P.append(geo.ring(R + 0.06, R - 0.02, 0.3, (x, 0, 0), (0, 90, 0), "paint_white", sides=32, bevel=0.03, seg=1))
    for sx in (-1, 1):
        P.append(geo.ring(R * 0.55, R * 0.35, 0.5, (sx * (L / 2 + 0.5), 0, 0), (0, 90, 0), "dark_metal", sides=24, bevel=0.04, seg=2, name="port"))
    # windows strip
    for k in range(4):
        P.append(geo.cyl(0.22, 0.1, (-2.2 + k * 1.4, 0, R + 0.02), mat="glass_dark", sides=16))
        P.append(geo.torus(0.24, 0.04, (-2.2 + k * 1.4, 0, R + 0.03), mat="aluminum", sides=16, ring_sides=5))
    # radiator wing (one torn)
    for sy in (-1, 1):
        w = 5.5 if (v == 0 or sy > 0) else 2.6
        P.append(geo.box((w, 0.04, 1.6), (0.5, sy * (R + w / 2 + 0.3), 0.3), mat="radiator", bevel=0.02, name="rad", uv="fit_xz"))
        P.append(geo.cyl(0.08, w + 0.4, (0.5, sy * (R + w / 2 + 0.1), -0.55), (90, 0, 0), "aluminum", sides=10))
    for k in range(6):
        P += C.handrail((-3.5 + k * 1.3, -0.6, R + 0.01), (-3.5 + k * 1.3, 0.6, R + 0.01), 0.12, 0.03)
    ob = geo.join(P, "station_module")
    geo.scorch(ob, (2.5, -1.5, 1.0), 2.5, seed)
    geo.wear_swap(ob, seed, 0.5)
    return ob


@family("Decor_DockingRing", "Decor", "decor:docking_ring", variants=1, budget=(1000, 12000), max_dim=6.0, lods=(1.0, 0.35, 0.12),
        views=((35, 25),), render_res=(800, 600))
def docking_ring(v, seed):
    P = [geo.ring(2.6, 2.0, 0.6, mat="paint_white_worn", sides=48, bevel=0.06, seg=2, name="ring")]
    P.append(geo.ring(2.65, 2.55, 0.65, mat="paint_orange", sides=48, name="band"))
    for k in range(12):
        a = 2 * math.pi * k / 12
        P.append(geo.box((0.35, 0.25, 0.5), (math.cos(a) * 2.0, math.sin(a) * 2.0, 0.35), (0, 0, math.degrees(a)), "dark_metal", bevel=0.04, name="latch"))
        P.append(geo.box((0.08, 0.2, 0.06), (math.cos(a) * 2.3, math.sin(a) * 2.3, 0.33), (0, 0, math.degrees(a)), "emissive_amber" if k % 3 == 0 else "paint_charcoal"))
    ob = geo.join(P, "docking_ring")
    cut = geo.prism(geo.jagged([(1.5, -3), (3, -3), (3, -0.5), (1.5, -1.2)], 0.4, seed, subdiv=5), 2.0, mat="burnt_metal", name="cut")
    geo.boolean_cut(ob, cut)
    geo.scorch(ob, (2.3, -1.5, 0), 1.2, seed)
    return ob


@family("Decor_AntennaArray", "Decor", "decor:antenna", variants=1, budget=(1500, 12000), max_dim=7.0, lods=(1.0, 0.35, 0.12),
        views=((40, 20),), render_res=(800, 600))
def antenna_array(v, seed):
    P = []
    P += C.dish((0, 0, 1.0), Vector((0.2, -0.4, 1)).normalized(), 2.4, 0.7)
    P.append(geo.cyl(0.18, 1.6, (0, 0, 0.1), mat="paint_white_worn", sides=16, bevel=0.03, name="mast"))
    P.append(geo.box((1.6, 1.6, 0.6), (0, 0, -0.8), mat="gold_foil", bevel=0.06, name="base"))
    P.append(geo.box((1.7, 1.7, 0.1), (0, 0, -0.45), mat="paint_white", bevel=0.03))
    for k in range(3):
        P += C.antenna_rod((0.6 - k * 0.6, 0.7, -0.45), (0.1 * k, 0.2, 1), 1.8)
    return geo.join(P, "antenna_array")
