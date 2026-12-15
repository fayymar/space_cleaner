"""
M14.3 debris variety: 56 visual FAMILIES of ordinary space debris (2-4 variants each), all on the shared atlas.

Economics are unchanged: every family maps to ONE existing economic debris type through its role
    debrisv:<typeId>:<FamilyName>        typeId in {bolt, wire, board, panel, tank}
(value, units, magnet rules and the save format stay those of the type; the family is purely visual).

Conventions (same as a2_debris.py):
  * Blender Z up / +Y forward -> Unity (x, z, y) via FBX + Bake Axis Conversion; pivot = bounds centre.
  * Every variant is centred and scaled so its LONGEST side is MAX_DIM[typeId] model units (1.0 for all
    types, the game applies the per-type MinScale..MaxScale of GameBalance on top).
  * Low budgets for dense clouds: LOD0 ~150-900 tris for small items, <= 1600 for the largest
    (tanks / hull), LOD1 50 %, LOD2 20 % (collapse decimation in export/fbx.py).
  * Only existing atlas materials are used (no new swatches -> the atlas textures are untouched).
    Glass panes use the opaque `glass_dark` swatch, so debris keeps one material slot (no SC_Glass).
  * Deterministic: shapes come from (family name, variant) seeds.
Families are grouped by category prefix: Fastener*, Elec*, Mech*, Hull*, Crew*, Hw*.
"""
import math
import random

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C

# longest side of every variant (model units); the game scales by the type's MinScale..MaxScale
MAX_DIM = {"bolt": 1.1, "wire": 1.4, "board": 1.2, "panel": 1.45, "tank": 1.25}  # match the a2 families on screen (wire: compact crew items, not 1.9 m cables)
# LOD0 triangle budget (min, max) per type: small items <= 900, the big ones <= 1600
BUDGET = {"bolt": (150, 900), "wire": (150, 900), "board": (150, 900), "panel": (150, 1300), "tank": (250, 1600)}
LODS = (1.0, 0.5, 0.2)
CATEGORY = "DebrisVariants"


def deb(name, tid, variants=3, budget=None, views=((35, 30), (215, 22)), res=(560, 400), notes=""):
    """@family for a debris visual family of economic type `tid`."""
    assert tid in MAX_DIM, tid
    return family(name, CATEGORY, "debrisv:%s:%s" % (tid, name), variants=variants, lods=LODS,
                  budget=budget or BUDGET[tid], max_dim=MAX_DIM[tid], views=views, render_res=res,
                  notes=notes or ("M14.3 debris visual family, economic type '%s'" % tid))


# =====================================================================================
# helpers
# =====================================================================================

def polar(r, a, cx=0.0, cy=0.0):
    return (cx + math.cos(a) * r, cy + math.sin(a) * r)


def circle(r, n=16, cx=0.0, cy=0.0, a0=0.0):
    return [polar(r, a0 + 2 * math.pi * k / n, cx, cy) for k in range(n)]


def rod(p0, p1, r, mat, sides=8, bevel=0.0, seg=1, name="rod", r2=None):
    a, b = Vector(p0), Vector(p1)
    return geo.cyl(r, (b - a).length, (a + b) * 0.5, C.rot_to(b - a), mat, sides=sides, bevel=bevel, seg=seg, name=name, r2=r2)


def plank(p0, p1, w, h, mat, normal=(0, 0, 1), bevel=0.0, seg=1, name="plank"):
    """Box from p0 to p1, cross-section w x h with its h side along `normal`."""
    a, b = Vector(p0), Vector(p1)
    d = b - a
    n = Vector(normal)
    n = (n - d.normalized() * n.dot(d.normalized())).normalized()
    return geo.box((w, d.length, h), (a + b) * 0.5, C.orient_to(n, d), mat, bevel=bevel, seg=seg, name=name)


def _simple_bend(ob, deg, axis):
    b = ob.modifiers.new("Bend", "SIMPLE_DEFORM")
    b.deform_method = "BEND"
    b.angle = math.radians(deg)
    b.deform_axis = axis
    geo.apply_modifiers(ob)
    return ob


def bend(ob, deg, along="X"):
    """
    Bends a part that is long along `along` by `deg` degrees over its length (a real arc, centred on the origin).
    X- and Y-long parts curve towards Z (plates lying in XY curl up), Z-long parts curve towards X.
    SIMPLE_DEFORM only gives a true `deg` arc for Z-long geometry (deform axis X or Y), so the part is rotated so its
    length lies on Z, bent, and rotated back.
    """
    if along == "Z":
        return _simple_bend(ob, deg, "X")
    if along == "X":
        geo.transform(ob, rot=(0, 90, 0))
        _simple_bend(ob, deg, "Y")
        return geo.transform(ob, rot=(0, -90, 0))
    geo.transform(ob, rot=(90, 0, 0))
    _simple_bend(ob, deg, "X")
    return geo.transform(ob, rot=(-90, 0, 0))


def press(ob, center, radius, depth, direction=(0, 0, -1), seed=0):
    """Dent along a fixed direction (thin sheets: both faces move together, the back never pokes through)."""
    from mathutils import noise
    c = Vector(center)
    d = Vector(direction).normalized()
    for v in ob.data.vertices:
        dist = (Vector((v.co.x, v.co.y, 0)) - Vector((c.x, c.y, 0))).length if abs(d.z) > 0.9 else (v.co - c).length
        if dist < radius:
            f = (1.0 - dist / radius) ** 2 * (0.75 + 0.5 * noise.noise(v.co * 6.0 + Vector((seed, 0, 0))))
            v.co += d * depth * f
    ob.data.update()
    return ob


def twist(ob, deg, axis="Z"):
    b = ob.modifiers.new("Twist", "SIMPLE_DEFORM")
    b.deform_method = "TWIST"
    b.angle = math.radians(deg)
    b.deform_axis = axis
    geo.apply_modifiers(ob)
    return ob


def taper_flat(ob, axis=2, k=0.5):
    """Squashes a mesh along `axis` (crushed cans, flattened tubes)."""
    s = [1.0, 1.0, 1.0]
    s[axis] = k
    return geo.transform(ob, scale=s)


def shell(profile, thickness, mat, sides=24, arc=360.0, loc=(0, 0, 0), rot=(0, 0, 0), name="shell", arc_start=0.0):
    """Lathe surface given a real wall (solidify inward): closed manifold, so it can be boolean-torn."""
    sh = geo.lathe(profile, loc, rot, mat, sides, name, close_start=False, close_end=False, arc=arc, arc_start=arc_start)
    s = sh.modifiers.new("Wall", "SOLIDIFY")
    s.thickness = thickness
    s.offset = -1
    s.use_even_offset = True
    geo.apply_modifiers(sh)
    return sh


def tear(ob, seed, z_cut, amount=0.12, size=3.0, keep_top=True, mat="burnt_metal", plane_rot=(90, 0, 0), subdiv=7):
    """Boolean rip: removes everything beyond a jagged line (z > z_cut when keep_top=False, below otherwise)."""
    h = size
    if keep_top:
        rect = [(-h, z_cut - h), (h, z_cut - h), (h, z_cut), (-h, z_cut)]
        keep = lambda i: i != 2
    else:
        rect = [(-h, z_cut), (h, z_cut), (h, z_cut + h), (-h, z_cut + h)]
        keep = lambda i: i != 0
    cut = geo.prism(geo.jagged(rect, amount, seed, keep=keep, subdiv=subdiv), size * 2, (0, 0, 0), plane_rot, mat, name="cut")
    return geo.boolean_cut(ob, cut)


def paint_by_normal(ob, mat, direction, thresh=0.3, only_from=None):
    from materials import library as lib
    me = ob.data
    attr = me.attributes["sc_mat"]
    mi = lib.INDEX[mat]
    d = Vector(direction).normalized()
    allowed = None if only_from is None else {lib.INDEX[k] for k in only_from}
    for p in me.polygons:
        if allowed is not None and attr.data[p.index].value not in allowed:
            continue
        if p.normal.dot(d) > thresh:
            attr.data[p.index].value = mi
    return ob


def hard_plate(outline, thickness, loc=(0, 0, 0), mat="steel", holes=(), name="plate", **kw):
    """
    Unbevelled solid plate (gears, flanges) with crisp hard edges at a fraction of the bevelled triangle count.
    geo.outline_plate marks sharp edges before its Solidify, so its rim would shade like a pillow without a bevel;
    finalizing the solid again re-detects the hard edges and rebuilds the weighted normals.
    """
    ob = geo.outline_plate(outline, thickness, None, loc, mat=mat, holes=holes, density=10, bevel=0.0, name=name, **kw)
    return geo.finalize(ob, 0.0, 1)


def thread_shank(r, z0, z1, pitch=0.07, mat="steel", sides=10, point=False, plain=0.08):
    """Threaded shank as ONE lathe (zig-zag profile): cheap threads that read at debris distance."""
    if point:
        prof = [(0.0, z0), (r * 0.55, z0 + pitch * 1.2)]
        z = z0 + pitch * 1.2
    else:
        prof = [(0.0, z0), (r * 0.72, z0), (r * 0.94, z0 + pitch * 0.35)]
        z = z0 + pitch * 0.35
    hi = True
    while z + pitch * 0.5 < z1 - plain:
        z += pitch * 0.5
        prof.append((r if hi else r * 0.84, z))
        hi = not hi
    prof.append((r * 0.97, z1 - plain * 0.5))
    prof.append((r * 0.97, z1))
    return geo.lathe(prof, mat=mat, sides=sides, close_start=False, close_end=False, name="shank")


def helix(r, z0, z1, turns, per=10, a0=0.0, r1=None):
    n = max(3, int(turns * per) + 1)
    out = []
    for i in range(n):
        t = i / (n - 1)
        rr = r if r1 is None else r + (r1 - r) * t
        a = a0 + 2 * math.pi * turns * t
        out.append((math.cos(a) * rr, math.sin(a) * rr, z0 + (z1 - z0) * t))
    return out


def gear_pts(r_root, r_tip, teeth, missing=(), chipped=()):
    pts = []
    da = 2 * math.pi / teeth
    for k in range(teeth):
        a0 = da * k
        if k in missing:
            pts += [polar(r_root, a0), polar(r_root * 0.97, a0 + da * 0.35), polar(r_root, a0 + da * 0.7)]
        elif k in chipped:
            rm = r_root + (r_tip - r_root) * 0.45
            pts += [polar(r_root, a0), polar(r_root, a0 + da * 0.18), polar(rm, a0 + da * 0.3), polar(rm * 0.98, a0 + da * 0.6),
                    polar(r_root, a0 + da * 0.72)]
        else:
            pts += [polar(r_root, a0), polar(r_root, a0 + da * 0.18), polar(r_tip, a0 + da * 0.33), polar(r_tip, a0 + da * 0.57),
                    polar(r_root, a0 + da * 0.72)]
    return pts


def roll_pt(u, y, R, off=0.0):
    """Point on a plate rolled with radius R (geo.outline_plate radius convention), `off` above its surface."""
    if not R:
        return (u, y, off)
    a = u / R
    return (math.sin(a) * (R + off), y, math.cos(a) * (R + off) - R)


def roll_rot(u, R, extra=(0, 0, 0)):
    if not R:
        return extra
    return (extra[0], extra[1] + math.degrees(u / R), extra[2])


def finish(P, name, seed=0, wear=0.0, scorch=None, dents=(), warp=None):
    ob = geo.join(P, name)
    for dn in dents:  # (centre, radius, depth) along the vertex normals, or (..., direction) for thin sheets
        if len(dn) > 3:
            press(ob, dn[0], dn[1], dn[2], dn[3], seed)
        else:
            geo.dent(ob, dn[0], dn[1], dn[2], seed)
    if warp:
        geo.warp(ob, warp[0], warp[1], seed)
    if scorch:
        geo.scorch(ob, scorch[0], scorch[1], seed, core=scorch[2] if len(scorch) > 2 else 0.45)
    if wear:
        geo.wear_swap(ob, seed, wear)
    return ob


def led(loc, rot=(0, 0, 0), r=0.025, mat="emissive_cyan"):
    return geo.cyl(r, r * 0.8, loc, rot, mat, sides=8, name="led")


# =====================================================================================
# FASTENERS -> bolt
# =====================================================================================

@deb("Debris_FastenerHexBolt", "bolt", 3)
def fastener_hex_bolt(v, seed):
    mat = ["steel", "dark_metal", "titanium"][v]
    L = [0.85, 0.6, 0.95][v]
    P = [geo.hex_prism(0.3, 0.2, (0, 0, L / 2 + 0.12), mat=mat, bevel=0.03, seg=1),
         geo.cyl(0.34, 0.045, (0, 0, L / 2 + 0.0), mat=mat, sides=18, bevel=0.012, seg=1, name="flange"),
         thread_shank(0.13, -L / 2, L / 2, 0.07, mat, sides=10)]
    if v == 0:  # torque-seal stripe across head and flange
        P.append(geo.box((0.05, 0.36, 0.012), (0.04, 0.0, L / 2 + 0.225), mat="paint_orange", name="torque"))
        P.append(geo.box((0.05, 0.012, 0.2), (0.04, -0.262, L / 2 + 0.1), mat="paint_orange", name="torque"))
    if v == 1:  # nut and washer still on the thread
        P.append(geo.hex_prism(0.24, 0.15, (0, 0, -L / 2 + 0.2), (0, 0, 17), mat="steel", bevel=0.02, seg=1))
        P.append(geo.ring(0.3, 0.14, 0.03, (0, 0, -L / 2 + 0.29), mat="copper", sides=16))
    ob = geo.join(P, "hexbolt")
    if v == 2:
        bend(ob, 50, "Z")
    return ob


@deb("Debris_FastenerNut", "bolt", 4)
def fastener_nut(v, seed):
    P = []
    if v in (0, 1, 2):
        mat = ["steel", "steel", "dark_metal"][v]
        hexo = circle(0.5, 6, a0=math.pi / 6)
        nut = geo.outline_plate(hexo, 0.42, None, (0, 0, 0.21), mat=mat, holes=[circle(0.22, 14)], density=10, bevel=0.05, name="nut")
        if v == 2:  # castellated: slots (cut while the nut is still a closed solid)
            for a in (0, 60, 120):
                geo.boolean_cut(nut, geo.box((1.2, 0.11, 0.2), (0, 0, 0.21), (0, 0, a), "dark_metal", name="slot"))
            P.append(geo.sweep([(-0.45, 0.0, 0.16), (-0.1, 0.0, 0.16), (0.3, 0.02, 0.16), (0.45, 0.12, 0.08), (0.5, 0.25, 0.0)], 0.035,
                               "steel", sides=6, smooth=2, name="cotter"))
        P.append(nut)
        P.append(geo.lathe([(0.22, -0.21 + 0.02 + i * 0.05) if i % 2 == 0 else (0.25, -0.21 + 0.02 + i * 0.05) for i in range(8)],
                           mat="dark_metal", sides=14, close_start=False, close_end=False, flip=True, name="thread"))
        if v == 1:  # nyloc: round collar with the nylon insert
            P.append(geo.cyl(0.42, 0.1, (0, 0, 0.25), mat=mat, sides=18, bevel=0.025, seg=1, name="collar"))
            P.append(geo.ring(0.34, 0.2, 0.06, (0, 0, 0.3), mat="plastic_white", sides=18))
    else:  # wing nut
        P.append(geo.lathe([(0.12, -0.2), (0.26, -0.2), (0.24, 0.05), (0.16, 0.16), (0.12, 0.16)], mat="titanium", sides=16,
                           close_start=False, close_end=False, bevel=0.0, name="body"))
        P.append(geo.lathe([(0.12, -0.2), (0.12, 0.16)], mat="dark_metal", sides=12, close_start=False, close_end=False, flip=True))
        for s in (-1, 1):
            wing = geo.prism([(0.0, -0.18), (0.42, -0.1), (0.5, 0.25), (0.38, 0.38), (0.12, 0.12), (0.0, 0.1)], 0.07, (0, 0, 0),
                             mat="titanium", bevel=0.02, seg=1, plane="XZ", name="wing")
            geo.transform(wing, loc=(0.18, 0, 0))
            if s < 0:
                geo.transform(wing, rot=(0, 0, 180))
            P.append(wing)
    return geo.join(P, "nut")


@deb("Debris_FastenerWasher", "bolt", 4)
def fastener_washer(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # fanned stack
        for i, m in enumerate(("steel", "copper", "aluminum", "steel")):
            P.append(geo.ring(0.5 - i * 0.04, 0.2, 0.05, (rng.uniform(-0.06, 0.06), rng.uniform(-0.06, 0.06), i * 0.07),
                              (rng.uniform(-8, 8), rng.uniform(-8, 8), 0), mat=m, sides=18))
    elif v == 1:  # split lock washers
        for k, (x, m) in enumerate(((-0.25, "dark_metal"), (0.3, "steel"))):
            pts = helix(0.3, -0.06, 0.06, 0.92, per=22, a0=k * 1.3)
            w = geo.sweep(pts, 0.07, m, sides=4, smooth=0, name="lockwasher")
            geo.transform(w, rot=(0, 0, 45) if k else (20, 0, 0), loc=(x, 0, k * 0.15))
            P.append(w)
    elif v == 2:  # bent fender washer with a small one stuck on it
        w = geo.ring(0.55, 0.12, 0.04, mat="aluminum_raw", sides=24, bevel=0.01, seg=1)
        bend(w, 40, "X")
        P.append(w)
        P.append(geo.ring(0.22, 0.12, 0.05, (0.05, 0, 0.1), mat="copper", sides=18, bevel=0.01, seg=1))
    else:  # toothed (star) lock washer + flat
        pts = []
        n = 10
        for k in range(n):
            a = 2 * math.pi * k / n
            pts += [polar(0.36, a), polar(0.5, a + 0.12), polar(0.5, a + 0.3), polar(0.36, a + 0.42)]
        P.append(geo.outline_plate(pts, 0.05, None, mat="steel", holes=[circle(0.2, 14)], density=10, bevel=0.006, name="star"))
        P.append(geo.ring(0.48, 0.2, 0.05, (0.12, -0.08, -0.12), (14, 0, 0), mat="dark_metal", sides=18))
    return geo.join(P, "washer")


@deb("Debris_FastenerScrew", "bolt", 3)
def fastener_screw(v, seed):
    P = []
    if v == 0:  # pan head, cross recess, pointed sheet-metal screw
        head = geo.lathe([(0.0, 0.62), (0.18, 0.6), (0.3, 0.52), (0.32, 0.44), (0.0, 0.44)], mat="steel", sides=20, name="head")
        for a in (0, 90):
            geo.boolean_cut(head, geo.box((0.34, 0.07, 0.2), (0, 0, 0.64), (0, 0, a), "dark_metal", name="slot"))
        P += [head, thread_shank(0.11, -0.6, 0.45, 0.08, "steel", sides=10, point=True)]
    elif v == 1:  # countersunk hex socket, titanium
        head = geo.lathe([(0.0, 0.5), (0.34, 0.5), (0.34, 0.47), (0.13, 0.3), (0.0, 0.3)], mat="titanium", sides=20, name="head")
        geo.boolean_cut(head, geo.hex_prism(0.1, 0.24, (0, 0, 0.52), mat="dark_metal"))
        P += [head, thread_shank(0.12, -0.6, 0.31, 0.075, "titanium", sides=10)]
    else:  # black socket cap screw with knurled head, sheared and bent
        head = geo.cyl(0.24, 0.28, (0, 0, 0.42), mat="dark_metal", sides=18, bevel=0.03, seg=1, name="head")
        geo.boolean_cut(head, geo.hex_prism(0.11, 0.2, (0, 0, 0.56), mat="dark_metal"))
        P += [head, thread_shank(0.12, -0.45, 0.29, 0.07, "dark_metal", sides=10)]
        P.append(geo.cyl(0.13, 0.05, (0, 0, -0.47), (8, 6, 0), "burnt_metal", sides=10, name="shear"))
    ob = geo.join(P, "screw")
    if v == 2:
        bend(ob, 45, "Z")
    return ob


@deb("Debris_FastenerSpring", "bolt", 3)
def fastener_spring(v, seed):
    P = []
    if v == 0:  # compression spring with closed ends
        pts = helix(0.3, -0.04, 0.04, 0.9, per=12) + helix(0.3, 0.06, 0.94, 5.0, per=11, a0=2 * math.pi * 0.9)[1:]
        pts = [(x, y, z - 0.47) for x, y, z in pts]
        P.append(geo.sweep(pts, 0.055, "steel", sides=6, smooth=0, name="spring"))
    elif v == 1:  # extension spring with hooks
        pts = helix(0.22, -0.32, 0.32, 7.0, per=8)
        P.append(geo.sweep(pts, 0.045, "dark_metal", sides=6, smooth=0, name="spring"))
        for s in (-1, 1):
            z = 0.32 * s
            hook = [(0.22, 0, z), (0.05, 0, z + 0.1 * s), (0.0, 0, z + 0.25 * s), (-0.1, 0, z + 0.38 * s), (-0.16, 0, z + 0.27 * s)]
            P.append(geo.sweep(hook, 0.045, "dark_metal", sides=6, smooth=2, name="hook"))
    else:  # orange-coated valve spring, overstretched and kinked
        pts = helix(0.26, -0.5, 0.5, 5.5, per=9)
        pts = [(x, y, z * (1.0 + 0.5 * max(0.0, z))) for x, y, z in pts]
        P.append(geo.sweep(pts, 0.05, "paint_orange", sides=6, smooth=0, name="spring"))
        P.append(geo.ring(0.34, 0.15, 0.06, (0, 0, -0.52), mat="steel", sides=16, bevel=0.01, seg=1, name="seat"))
    ob = geo.join(P, "spring")
    if v == 2:
        bend(ob, 70, "Z")
    return ob


@deb("Debris_FastenerRivet", "bolt", 3)
def fastener_rivet(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # loose blind (pop) rivets
        for k in range(4):
            loc = Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(-0.15, 0.15)))
            rot = (rng.uniform(-80, 80), rng.uniform(-80, 80), 0)
            parts = [geo.cyl(0.11, 0.035, (0, 0, 0.12), mat="aluminum", sides=12, bevel=0.012, seg=1, name="flange"),
                     geo.cyl(0.055, 0.22, (0, 0, 0.0), mat="aluminum", sides=10, name="body"),
                     geo.cyl(0.022, 0.3 if k % 2 else 0.12, (0, 0, 0.25 if k % 2 else 0.18), mat="steel", sides=6, name="mandrel")]
            for p in parts:
                geo.transform(p, rot=rot)
                geo.transform(p, loc=loc)
            P += parts
    elif v == 1:  # torn joint strip with a rivet row
        outline = geo.jagged([(-0.5, -0.12), (0.5, -0.12), (0.5, 0.12), (-0.5, 0.12)], 0.06, seed, keep=lambda i: i in (0, 2), subdiv=3)
        P.append(geo.outline_plate(outline, 0.03, None, mat="aluminum_raw", density=0.12, bevel=0.004, name="strip"))
        P.append(geo.outline_plate(geo.jagged([(-0.35, -0.16), (0.42, -0.16), (0.42, 0.1), (-0.35, 0.1)], 0.07, seed + 1, subdiv=3),
                                   0.03, None, (0, 0, -0.03), mat="paint_white_worn", density=0.12, bevel=0.004, name="strip2"))
        for k in range(5):
            P.append(geo.lathe([(0.0, 0.035), (0.04, 0.03), (0.055, 0.0)], (-0.4 + k * 0.2, 0, 0.0), mat="steel", sides=10, name="rivet"))
    else:  # rivet nuts on a torn tab
        P.append(geo.outline_plate(geo.jagged(geo.rounded_rect(0.8, 0.45, 0.18, 3), 0.08, seed, keep=lambda i: i < 9, subdiv=2), 0.04,
                                   None, mat="paint_charcoal", density=10, bevel=0.006, name="tab"))
        for x in (-0.2, 0.18):
            P.append(geo.cyl(0.12, 0.04, (x, 0, 0.02), mat="steel", sides=14, bevel=0.01, seg=1))
            P.append(geo.hex_prism(0.08, 0.2, (x, 0, -0.12), mat="steel"))
        P.append(geo.cyl(0.06, 0.06, (0.36, 0.05, 0.02), mat="burnt_metal", sides=8, name="sheared"))
    ob = geo.join(P, "rivet")
    if v == 1:
        bend(ob, 30, "X")
    return ob


@deb("Debris_FastenerBracket", "bolt", 3)
def fastener_bracket(v, seed):
    P = []
    if v == 0:  # L-bracket with slotted holes, one bolt left
        slot = [(x - 0.05, y) for x, y in geo.rounded_rect(0.22, 0.08, 0.04, 2)]
        base = geo.outline_plate(geo.chamfer_rect(0.8, 0.42, 0.08), 0.06, None, (0, 0, 0), mat="paint_charcoal",
                                 holes=[[(x - 0.1, y) for x, y in slot]], density=10, bevel=0.012, name="base")
        up = geo.outline_plate(geo.chamfer_rect(0.42, 0.6, 0.08), 0.06, None, (0.37, 0, 0.27), (0, 90, 0), mat="paint_charcoal",
                               holes=[circle(0.07, 10, 0.05, 0)], density=10, bevel=0.012, name="up")
        P += [base, up]
        P.append(geo.prism([(0, 0), (0.22, 0), (0, 0.22)], 0.04, (0.34, 0, -0.03), (90, 0, 180), "paint_charcoal", bevel=0.008, seg=1))
        P.append(geo.hex_prism(0.08, 0.06, (-0.15, 0, 0.03), mat="steel", bevel=0.01))
        P.append(geo.cyl(0.04, 0.25, (-0.15, 0, -0.1), mat="steel", sides=8))
        P.append(geo.box((0.12, 0.1, 0.008), (0.2, 0.12, 0.002), mat="hazard_stripes", name="tag", uv="fit_xy"))
    elif v == 1:  # anodised U channel clip, squashed
        prof = [(-0.3, 0.3), (-0.3, -0.25), (-0.22, -0.3), (0.22, -0.3), (0.3, -0.25), (0.3, 0.3), (0.24, 0.3), (0.24, -0.22),
                (-0.24, -0.22), (-0.24, 0.3)]
        u = geo.prism(prof, 0.9, (0, 0, 0), (0, 0, 0), "anodized_orange", bevel=0.012, seg=1, plane="XZ", name="channel")
        for yy in (-0.3, 0.3):
            geo.boolean_cut(u, geo.cyl(0.07, 1.0, (0, yy, 0.0), (0, 90, 0), "anodized_orange", sides=10, name="hole"))
        P.append(u)
        P.append(rod((-0.4, 0.3, 0.0), (0.42, 0.3, 0.0), 0.04, "steel", sides=8))
        P.append(geo.hex_prism(0.07, 0.06, (0.44, 0.3, 0.0), (0, 90, 0), "steel"))
    else:  # torn gusset plate with lightening hole
        tri = geo.jagged([(-0.45, -0.4), (0.5, -0.4), (-0.45, 0.5)], 0.08, seed, keep=lambda i: i != 1, subdiv=5)
        P.append(geo.outline_plate(tri, 0.05, None, mat="paint_white_worn", holes=[circle(0.13, 14, -0.15, -0.1)], density=10,
                                   bevel=0.01, name="gusset"))
        P.append(geo.box((0.95, 0.07, 0.07), (0.02, -0.4, -0.06), mat="dark_metal", bevel=0.012, seg=1))
        P.append(geo.box((0.07, 0.9, 0.07), (-0.45, 0.05, -0.06), mat="dark_metal", bevel=0.012, seg=1))
        for x, y in ((-0.35, -0.32), (0.1, -0.32), (-0.37, 0.15)):
            P.append(C.bolt_head((x, y, 0.03), r=0.04))
    return finish(P, "bracket", seed, wear=0.5)


@deb("Debris_FastenerClamp", "bolt", 3)
def fastener_clamp(v, seed):
    P = []
    if v == 0:  # worm-drive hose clamp, sprung open
        band = geo.lathe([(0.4, -0.07), (0.4, 0.07)], mat="steel", sides=28, arc=320, arc_start=20, close_start=False, close_end=False)
        s = band.modifiers.new("W", "SOLIDIFY")
        s.thickness = 0.025
        geo.apply_modifiers(band)
        P.append(band)
        P.append(geo.box((0.22, 0.14, 0.16), (0.4, 0, 0), (0, 0, 90), "steel", bevel=0.02, seg=1, name="housing"))
        P.append(rod((0.48, -0.12, 0), (0.48, 0.14, 0), 0.04, "steel", sides=8))
        P.append(geo.hex_prism(0.06, 0.07, (0.48, -0.15, 0), (90, 0, 0), "steel"))
    elif v == 1:  # rubber-cushioned P-clip: steel band around a rubber liner, two tabs with a hole
        a0 = 14
        band = shell([(0.3, -0.13), (0.3, 0.13)], 0.03, "steel", sides=22, arc=360 - 2 * a0, arc_start=a0, name="band")
        geo.transform(band, rot=(0, 0, 0))
        P.append(band)
        P.append(shell([(0.27, -0.12), (0.27, 0.12)], 0.05, "rubber", sides=20, arc=360 - 2 * a0, arc_start=a0, name="liner"))
        for s in (-1, 1):
            y = s * (math.sin(math.radians(a0)) * 0.3 - 0.015)
            tab = geo.outline_plate(geo.rounded_rect(0.38, 0.26, 0.08, 2), 0.03, None, (0, 0, 0), mat="steel", holes=[circle(0.05, 10, 0.06, 0)],
                                    density=10, bevel=0.006, name="tab")
            geo.transform(tab, rot=(90, 0, 0), loc=(0.47, y + s * 0.015, 0))
            P.append(tab)
    else:  # V-band clamp segment with T-bolt
        prof = [(0.38, -0.08), (0.44, -0.03), (0.44, 0.03), (0.38, 0.08), (0.36, 0.08), (0.41, 0.03), (0.41, -0.03), (0.36, -0.08)]
        P.append(geo.lathe(prof + [prof[0]], mat="dark_metal", sides=22, arc=200, close_start=False, close_end=False, name="vband"))
        P.append(geo.box((0.12, 0.18, 0.2), (0.0, -0.44, 0), mat="dark_metal", bevel=0.02, seg=1, name="lug"))
        P.append(rod((-0.35, -0.48, 0), (0.25, -0.48, 0), 0.04, "steel", sides=8))
        P.append(geo.hex_prism(0.07, 0.08, (0.28, -0.48, 0), (0, 90, 0), "paint_orange", bevel=0.01))
    return geo.join(P, "clamp")


# =====================================================================================
# ELECTRONICS -> board
# =====================================================================================

def _pcb_components(P, rng, x0, x1, y0, y1, z, n=7, inside=None):
    """SMD chips, electrolytic caps, a header and a port on a board (top at height z)."""
    def ok(x, y):
        return inside is None or C._poly_inside((x, y), inside)
    for k in range(n):
        x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
        if not ok(x, y):
            continue
        w, h = rng.uniform(0.08, 0.2), rng.uniform(0.06, 0.16)
        P.append(geo.box((w, h, 0.035), (x, y, z + 0.0175), mat="plastic_dark", name="chip"))
    for k in range(3):
        x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
        if ok(x, y):
            P.append(geo.cyl(0.04, 0.11, (x, y, z + 0.055), mat=["aluminum", "paint_blue", "plastic_dark"][k], sides=10, bevel=0.008, seg=1, name="cap"))
    x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
    if ok(x, y):
        P.append(geo.box((0.22, 0.05, 0.05), (x, y, z + 0.025), mat="led_strip", name="header", uv="fit_xz"))


@deb("Debris_ElecPcbGreen", "board", 3)
def elec_pcb_green(v, seed):
    rng = random.Random(seed)
    P = []
    rect = [(-0.55, -0.38), (0.55, -0.38), (0.55, 0.38), (-0.55, 0.38)]
    outline = geo.jagged(rect, 0.2, seed, keep=lambda i: i != (v % 4), subdiv=5)
    P.append(geo.outline_plate(outline, 0.035, None, mat="pcb_green", density=0.25, bevel=0.003, name="pcb", uv="fit_xy"))
    _pcb_components(P, rng, -0.42, 0.42, -0.28, 0.28, 0.0, n=8, inside=outline)
    P.append(geo.box((0.2, 0.2, 0.06), (rng.uniform(-0.2, 0.2), rng.uniform(-0.1, 0.1), 0.03), mat="plastic_dark", bevel=0.008, seg=1, name="mcu"))
    if v == 1:  # gold edge fingers
        P.append(geo.box((0.5, 0.06, 0.004), (0.0, -0.33, 0.002), mat="gold_foil", name="fingers", uv="fit_xy"))
    P.append(led((0.35, 0.25, 0.015), r=0.02))
    return finish(P, "pcb", seed, scorch=((rng.uniform(-0.3, 0.3), rng.uniform(-0.2, 0.2), 0.1), 0.3) if v == 2 else None,
                  warp=(0.02, 2.0) if v == 2 else None)


@deb("Debris_ElecPcbDark", "board", 3)
def elec_pcb_dark(v, seed):
    rng = random.Random(seed)
    P = []
    rect = [(-0.6, -0.32), (0.6, -0.32), (0.6, 0.32), (-0.6, 0.32)]
    outline = geo.jagged(rect, 0.22, seed, keep=lambda i: i != 1, subdiv=5)
    P.append(geo.outline_plate(outline, 0.035, None, mat="pcb_dark", density=0.3, bevel=0.003, name="pcb", uv="fit_xy"))
    # processor with heat spreader
    P.append(geo.box((0.26, 0.26, 0.03), (-0.25, 0, 0.015), mat="plastic_dark", name="bga"))
    if v == 1:  # heat-sink tower with a fan ring
        P.append(geo.box((0.3, 0.3, 0.05), (-0.25, 0, 0.055), mat="aluminum", bevel=0.01, seg=1))
        for k in range(5):
            P.append(geo.box((0.3, 0.02, 0.12), (-0.25, -0.12 + k * 0.06, 0.14), mat="aluminum", name="fin"))
        P.append(geo.ring(0.15, 0.13, 0.04, (-0.25, 0, 0.22), mat="plastic_dark", sides=16))
    else:
        P.append(geo.box((0.2, 0.2, 0.025), (-0.25, 0, 0.042), mat="aluminum", bevel=0.006, seg=1, name="ihs"))
    for k in range(2):  # memory modules standing upright
        y = -0.18 + k * 0.12
        P.append(geo.box((0.4, 0.02, 0.025), (0.25, y, 0.012), mat="plastic_dark", name="slot"))
        if not (v == 2 and k == 1):
            P.append(geo.box((0.36, 0.012, 0.16), (0.25, y, 0.1), mat="pcb_green", name="dimm", uv="fit_xz"))
            P.append(geo.box((0.06, 0.016, 0.05), (0.18, y, 0.1), mat="plastic_dark"))
    P.append(geo.box((0.16, 0.09, 0.06), (0.45, 0.2, 0.03), mat="steel", bevel=0.008, seg=1, name="port"))
    P.append(led((0.05, 0.22, 0.012), r=0.018))
    ob = finish(P, "pcb", seed)
    if v == 2:
        bend(ob, 25, "X")
    return ob


@deb("Debris_ElecChip", "board", 3)
def elec_chip(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # QFP with legs on four sides, some bent
        P.append(geo.box((0.7, 0.7, 0.12), mat="plastic_dark", bevel=0.02, seg=1, name="body"))
        P.append(geo.cyl(0.04, 0.01, (-0.24, -0.24, 0.06), mat="aluminum", sides=8, name="pin1"))
        for side in range(4):
            for k in range(7):
                t = -0.27 + k * 0.09
                bent = rng.random() < 0.15
                leg = geo.box((0.14, 0.035, 0.02), (0.41, t, -0.03 - (0.06 if bent else 0)), (0, 25 if bent else 0, 0), "steel", name="leg")
                geo.transform(leg, rot=(0, 0, 90 * side))
                P.append(leg)
    elif v == 1:  # CPU: substrate, gold heat spreader, contact pads underneath
        P.append(geo.box((0.9, 0.9, 0.06), mat="pcb_green", bevel=0.01, seg=1, name="substrate", uv="fit_xy"))
        P.append(geo.box((0.62, 0.62, 0.06), (0, 0, 0.06), mat="aluminum", bevel=0.02, seg=1, name="ihs"))
        P.append(geo.box((0.7, 0.7, 0.004), (0, 0, -0.032), mat="gold_foil", name="pads", uv="fit_xy"))
        for k in range(6):
            P.append(geo.box((0.06, 0.03, 0.01), (-0.38 + k * 0.03, 0.4, 0.035), mat="plastic_dark"))
    else:  # power transistors on a finned heat sink
        P.append(geo.box((0.9, 0.18, 0.5), (0, -0.05, 0), mat="aluminum", bevel=0.015, seg=1, name="sink"))
        for k in range(6):
            P.append(geo.box((0.04, 0.3, 0.5), (-0.4 + k * 0.16, 0.18, 0), mat="aluminum", name="fin"))
        for k in range(3):
            x = -0.28 + k * 0.28
            P.append(geo.box((0.2, 0.06, 0.24), (x, -0.17, 0.08), mat="plastic_dark", bevel=0.008, seg=1, name="to220"))
            P.append(geo.box((0.18, 0.02, 0.1), (x, -0.15, 0.25), mat="steel", name="tab"))
            for l in (-0.06, 0, 0.06):
                P.append(geo.box((0.02, 0.012, 0.2), (x + l, -0.17, -0.12), mat="steel", name="lead"))
    ob = finish(P, "chip", seed)
    if v == 2:
        geo.scorch(ob, (0.3, -0.2, 0.1), 0.3, seed)
    return ob


@deb("Debris_ElecConnector", "board", 3)
def elec_connector(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # D-sub with cable stubs
        shell_pts = [(-0.42, 0.16), (0.42, 0.16), (0.36, -0.16), (-0.36, -0.16)]
        P.append(geo.prism(shell_pts, 0.14, (0, 0.0, 0), (0, 0, 0), "steel", bevel=0.02, seg=1, plane="XZ", name="shell"))
        P.append(geo.box((1.0, 0.03, 0.42), (0, 0.08, 0), mat="steel", bevel=0.01, seg=1, name="flange"))
        P.append(geo.prism([(x * 0.85, y * 0.8) for x, y in shell_pts], 0.02, (0, -0.075, 0), (0, 0, 0), "plastic_dark", plane="XZ"))
        P.append(geo.box((0.6, 0.3, 0.26), (0, 0.25, 0), mat="plastic_dark", bevel=0.03, seg=1, name="hood"))
        for x in (-0.44, 0.44):
            P.append(geo.hex_prism(0.04, 0.06, (x, 0.0, 0), (90, 0, 0), "steel"))
        for k in range(3):
            P += C.cable([(-0.12 + k * 0.12, 0.4, 0), (-0.1 + k * 0.1, 0.6, 0.05), (rng.uniform(-0.3, 0.3), 0.78, rng.uniform(-0.15, 0.1))],
                         0.03, ["paint_orange", "plastic_white", "paint_red"][k], plug=False)
    elif v == 1:  # circular MIL connector with knurled coupling ring and cable boot
        P.append(geo.lathe([(0.0, 0.42), (0.18, 0.42), (0.2, 0.3), (0.22, 0.12), (0.26, 0.1), (0.26, -0.05)], mat="anodized_blue", sides=18,
                           close_start=False, close_end=False, name="body"))
        P.append(geo.cyl(0.33, 0.18, (0, 0, 0.0), mat="dark_metal", sides=18, bevel=0.015, seg=1, name="coupling"))
        P.append(geo.cyl(0.17, 0.01, (0, 0, 0.425), mat="plastic_dark", sides=14, name="insert"))
        P.append(geo.lathe([(0.24, -0.08), (0.2, -0.3), (0.1, -0.45), (0.1, -0.5)], mat="rubber", sides=14, close_start=False,
                           close_end=False, name="boot"))
        P += C.cable([(0, 0, -0.48), (0.05, 0.1, -0.62), (0.2, 0.25, -0.62)], 0.08, "rubber", plug=False)
    else:  # ribbon connector with a torn ribbon cable
        P.append(geo.box((0.6, 0.14, 0.12), (0, -0.4, 0), mat="plastic_dark", bevel=0.015, seg=1, name="idc"))
        P.append(geo.box((0.52, 0.04, 0.06), (0, -0.48, 0), mat="led_strip", uv="fit_xz"))
        rib = geo.box((0.5, 0.9, 0.015), (0, 0.1, 0), mat="plastic_white", name="ribbon", uv="fit_xy")
        P.append(rib)
        for k in range(5):
            P.append(geo.box((0.012, 0.9, 0.018), (-0.2 + k * 0.1, 0.1, 0.0), mat="paint_charcoal" if k else "paint_red", name="stripe"))
        P.append(geo.box((0.6, 0.12, 0.1), (0, 0.6, 0), mat="plastic_dark", bevel=0.015, seg=1, name="idc2"))
    ob = geo.join(P, "connector")
    if v == 2:
        bend(ob, 120, "Y")
        twist(ob, 25, "Y")
    return ob


@deb("Debris_ElecBattery", "board", 3)
def elec_battery(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # 2x3 cell pack in a tray, one cell missing, status LED
        P.append(geo.box((0.8, 0.52, 0.06), (0, 0, -0.22), mat="paint_charcoal", bevel=0.015, seg=1, name="tray"))
        P.append(geo.box((0.04, 0.52, 0.32), (-0.42, 0, -0.06), mat="paint_charcoal", bevel=0.01, seg=1))
        for i in range(3):
            for j in range(2):
                if i == 2 and j == 0:
                    continue
                x, y = -0.25 + i * 0.25, -0.12 + j * 0.24
                P.append(geo.cyl(0.11, 0.36, (x, y, -0.01), mat="paint_orange" if (i + j) % 2 else "paint_white", sides=14, bevel=0.012, seg=1))
                P.append(geo.cyl(0.045, 0.03, (x, y, 0.18), mat="steel", sides=8))
        P.append(geo.box((0.58, 0.05, 0.015), (-0.12, 0.12, 0.2), mat="copper", name="busbar"))
        P.append(geo.box((0.12, 0.08, 0.04), (-0.44, 0.15, 0.04), mat="plastic_dark", bevel=0.008, seg=1))
        P.append(led((-0.465, 0.15, 0.04), (0, 90, 0), r=0.018))
    elif v == 1:  # swollen pouch cell with tabs
        pouch = geo.box((0.75, 0.5, 0.1), mat="silver_foil", bevel=0.04, seg=2, name="pouch")
        geo.transform(pouch, scale=(1, 1, 1))
        P.append(pouch)
        for x in (-0.15, 0.15):
            P.append(geo.box((0.1, 0.14, 0.012), (x, 0.31, 0), mat="aluminum" if x < 0 else "copper", name="tab"))
        P.append(geo.box((0.4, 0.2, 0.004), (-0.05, -0.05, 0.052), mat="marking_chevrons", name="label", uv="fit_xy"))
        P.append(geo.box((0.5, 0.06, 0.03), (0, 0.27, 0.0), mat="pcb_green", name="bms", uv="fit_xy"))
        P.append(geo.box((0.1, 0.05, 0.016), (0.0, 0.27, 0.022), mat="plastic_dark", name="bms_chip"))
        P.append(geo.box((0.06, 0.5, 0.108), (0.3, 0.0, 0.0), mat="paint_orange", name="kapton"))
        ob = geo.join(P, "battery")
        for vv in ob.data.vertices:  # swelling
            k = max(0.0, 1.0 - (vv.co.x / 0.4) ** 2 - (vv.co.y / 0.27) ** 2)
            vv.co.z *= 1.0 + 1.6 * k
        ob.data.update()
        geo.warp(ob, 0.015, 3.0, seed)
        return ob
    else:  # strapped big round cells with leads
        for k in range(3):
            P.append(geo.cyl(0.14, 0.62, (-0.15 + k * 0.15, (k % 2) * 0.12 - 0.06, 0), (0, 90, 90), "paint_blue", sides=14, bevel=0.015, seg=1))
        for y in (-0.18, 0.18):
            P.append(geo.box((0.5, 0.07, 0.33), (0.0, y, 0.0), mat="fabric_orange", bevel=0.02, seg=1, name="strap"))
        P += C.cable([(0.0, 0.32, 0.05), (0.1, 0.48, 0.15), (0.3, 0.52, 0.05)], 0.025, "paint_red", plug=False)
        P += C.cable([(0.0, 0.32, -0.05), (-0.15, 0.5, -0.1), (-0.25, 0.42, -0.25)], 0.025, "plastic_dark", plug=False)
    ob = finish(P, "battery", seed)
    if v == 0:
        geo.scorch(ob, (0.25, -0.12, 0.2), 0.25, seed)
    return ob


@deb("Debris_ElecFuse", "board", 3)
def elec_fuse(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # fuse block with blade fuses (some missing)
        P.append(geo.box((0.9, 0.4, 0.14), mat="plastic_dark", bevel=0.025, seg=1, name="block"))
        cols = ["paint_red", "paint_yellow", "paint_blue", "paint_orange", "plastic_white", "paint_yellow"]
        for k in range(6):
            if k == 3:
                continue
            x = -0.35 + k * 0.14
            P.append(geo.box((0.1, 0.05, 0.14), (x, 0, 0.13), mat=cols[k], bevel=0.008, seg=1, name="fuse"))
        P.append(geo.box((0.12, 0.3, 0.02), (0.39, 0, 0.08), mat="copper"))
        P.append(geo.box((0.3, 0.06, 0.004), (-0.2, -0.17, 0.072), mat="marking_chevrons", uv="fit_xy"))
    elif v == 1:  # cartridge fuses in clips
        P.append(geo.box((0.9, 0.5, 0.05), mat="paint_charcoal", bevel=0.012, seg=1, name="base"))
        for k in range(2):
            y = -0.12 + k * 0.24
            if k == 0:
                P.append(geo.cyl(0.07, 0.5, (0, y, 0.14), (0, 90, 0), "glass_dark", sides=12, name="glass"))
            for x in (-0.28, 0.28):
                P.append(geo.cyl(0.08, 0.1, (x, y, 0.14), (0, 90, 0), "steel", sides=12, bevel=0.01, seg=1, name="cap"))
                P.append(geo.box((0.06, 0.2, 0.14), (x * 1.08, y, 0.07), mat="copper", name="clip"))
        P.append(geo.cyl(0.08, 0.1, (0.15, 0.05, 0.3), (40, 70, 0), "steel", sides=12, bevel=0.01, seg=1, name="loose_cap"))
    else:  # relay with pins and a scorched case
        P.append(geo.box((0.5, 0.42, 0.55), mat="plastic_dark", bevel=0.03, seg=1, name="relay"))
        P.append(geo.box((0.4, 0.004, 0.25), (0, -0.212, 0.05), mat="marking_chevrons", uv="fit_xz"))
        for x in (-0.15, 0.0, 0.15):
            for y in (-0.1, 0.1):
                P.append(geo.box((0.04, 0.012, 0.25), (x, y, -0.38), mat="steel", name="pin"))
        P.append(led((0.18, -0.215, 0.22), (90, 0, 0), r=0.02, mat="emissive_amber"))
    ob = finish(P, "fuse", seed)
    if v == 2:
        geo.scorch(ob, (0.2, 0.2, 0.25), 0.3, seed)
        geo.dent(ob, (0.25, 0.0, 0.2), 0.25, 0.05, seed)
    return ob


@deb("Debris_ElecModule", "board", 3)
def elec_module(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # avionics card in an aluminium frame with a front panel
        P.append(geo.box((0.9, 0.04, 0.6), (0, 0, 0), mat="pcb_green", name="card", uv="fit_xz"))
        P.append(geo.box((0.06, 0.12, 0.64), (-0.45, 0, 0), mat="aluminum", bevel=0.01, seg=1))
        P.append(geo.box((0.06, 0.12, 0.64), (0.45, 0, 0), mat="aluminum", bevel=0.01, seg=1))
        P.append(geo.box((0.96, 0.16, 0.08), (0, 0, 0.33), mat="paint_charcoal", bevel=0.015, seg=1, name="front"))
        for k in range(4):
            P.append(geo.box((0.16, 0.06, 0.12), (-0.25 + k * 0.17, -0.05, 0.05 - (k % 2) * 0.18), mat="plastic_dark", name="ic"))
        P.append(led((0.3, -0.08, 0.33), (90, 0, 0), r=0.02))
        P.append(geo.cyl(0.05, 0.08, (-0.25, 0, 0.4), mat="steel", sides=10, bevel=0.008, seg=1))
    elif v == 1:  # sealed gold-wrapped module with connectors
        P.append(geo.box((0.8, 0.6, 0.35), mat="gold_foil", bevel=0.04, seg=1, name="box"))
        P.append(geo.box((0.84, 0.64, 0.05), (0, 0, -0.17), mat="aluminum", bevel=0.012, seg=1, name="base"))
        for x in (-0.25, 0.1):
            P.append(geo.cyl(0.08, 0.12, (x, 0.34, 0.0), (90, 0, 0), "dark_metal", sides=12, bevel=0.01, seg=1))
        P.append(geo.box((0.3, 0.004, 0.12), (0.2, -0.3, 0.05), mat="marking_chevrons", uv="fit_xz"))
        for x, y in ((-0.38, -0.28), (0.38, -0.28), (0.38, 0.28), (-0.38, 0.28)):
            P.append(C.bolt_head((x, y, -0.14), r=0.03))
    else:  # power module with fin block and screws
        P.append(geo.box((0.8, 0.5, 0.18), mat="paint_white_worn", bevel=0.025, seg=1, name="case"))
        for k in range(7):
            P.append(geo.box((0.03, 0.5, 0.2), (-0.33 + k * 0.11, 0, -0.18), mat="anodized_blue", name="fin"))
        P.append(geo.box((0.84, 0.54, 0.04), (0, 0, -0.08), mat="anodized_blue", bevel=0.01, seg=1))
        for x in (-0.2, 0.0, 0.2):
            P.append(geo.cyl(0.04, 0.05, (x, 0.1, 0.1), mat="steel", sides=8))
        P.append(geo.box((0.3, 0.1, 0.004), (0.15, -0.15, 0.091), mat="hazard_stripes", uv="fit_xy"))
        P.append(led((-0.3, -0.15, 0.092), r=0.02))
    ob = finish(P, "module", seed, wear=0.5)
    if v == 1:
        geo.dent(ob, (0.3, 0.2, 0.18), 0.3, 0.06, seed)
        geo.scorch(ob, (-0.3, -0.25, 0.15), 0.3, seed)
    return ob


@deb("Debris_ElecScreen", "board", 3)
def elec_screen(v, seed):
    rng = random.Random(seed)
    P = []
    W, H = (0.9, 0.6) if v != 2 else (0.6, 0.5)
    frame_mat = ["paint_charcoal", "plastic_white", "paint_charcoal"][v]
    frame = geo.outline_plate(geo.rounded_rect(W, H, 0.06 if v == 1 else 0.03, 2), 0.06, None, mat=frame_mat,
                              holes=[geo.rounded_rect(W - 0.1, H - 0.1, 0.02, 1)], density=10, bevel=0.012, name="frame")
    P.append(frame)
    P.append(geo.box((W - 0.06, H - 0.06, 0.03), (0, 0, -0.045), mat="dark_metal", name="back"))
    # shattered glass: shards of the cover at slightly different tilts, one missing corner shows the backlight
    cx, cy = rng.uniform(-0.15, 0.15), rng.uniform(-0.1, 0.1)
    corners = [(-W / 2 + 0.05, -H / 2 + 0.05), (W / 2 - 0.05, -H / 2 + 0.05), (W / 2 - 0.05, H / 2 - 0.05), (-W / 2 + 0.05, H / 2 - 0.05)]
    mids = [((corners[i][0] + corners[(i + 1) % 4][0]) / 2 + rng.uniform(-0.1, 0.1), (corners[i][1] + corners[(i + 1) % 4][1]) / 2 + rng.uniform(-0.06, 0.06))
            for i in range(4)]
    ring = []
    for i in range(4):
        ring += [corners[i], mids[i]]
    for i in range(8):
        if v == 0 and i == 5:
            continue
        a, b = ring[i], ring[(i + 1) % 8]
        tri = [(cx, cy), a, b]
        sh = geo.prism(tri, 0.012, (0, 0, -0.022), mat="glass_dark", name="shard")
        geo.transform(sh, rot=(rng.uniform(-2, 2), rng.uniform(-2, 2), 0))
        P.append(sh)
    P.append(geo.box((W - 0.14, H - 0.14, 0.004), (0, 0, -0.03), mat="screen_cyan" if v != 1 else "screen_amber", name="backlight", uv="fit_xy"))
    if v == 2:  # instrument bezel with buttons
        for k in range(4):
            P.append(geo.box((0.09, 0.06, 0.04), (-0.2 + k * 0.13, -H / 2 - 0.07, 0.0), mat="rubber_grip" if k else "paint_orange", bevel=0.01, seg=1))
        P.append(geo.box((W + 0.04, 0.16, 0.06), (0, -H / 2 - 0.07, -0.03), mat="paint_charcoal", bevel=0.012, seg=1))
    ob = finish(P, "screen", seed)
    if v == 1:
        bend(ob, 12, "X")
    return ob


@deb("Debris_ElecPowerSupply", "board", 3)
def elec_power_supply(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # PSU box with vent grille, fan guard and a cable tail
        P.append(geo.box((0.8, 0.55, 0.4), mat="paint_charcoal", bevel=0.03, seg=1, name="case"))
        P.append(geo.box((0.5, 0.004, 0.25), (-0.1, -0.277, 0.0), mat="vent_grille", uv="fit_xz"))
        P.append(geo.ring(0.17, 0.15, 0.03, (0.0, 0.0, 0.2), mat="steel", sides=18))
        P.append(geo.ring(0.1, 0.085, 0.03, (0.0, 0.0, 0.2), mat="steel", sides=14))
        for k in range(4):
            P.append(geo.box((0.34, 0.015, 0.015), (0, 0, 0.21), (0, 0, k * 45), "steel"))
        P.append(geo.box((0.12, 0.004, 0.08), (0.3, -0.277, 0.12), mat="hazard_stripes", uv="fit_xz"))
        P += C.cable([(0.4, 0.15, -0.05), (0.55, 0.25, 0.0), (0.62, 0.45, -0.15)], 0.035, "plastic_dark")
        P.append(led((0.25, -0.278, -0.12), (90, 0, 0), r=0.02))
    elif v == 1:  # toroidal transformer and capacitors on a torn board
        P.append(geo.outline_plate(geo.jagged([(-0.5, -0.4), (0.5, -0.4), (0.5, 0.4), (-0.5, 0.4)], 0.15, seed, keep=lambda i: i != 2, subdiv=4),
                                   0.035, None, mat="pcb_green", density=10, bevel=0.003, name="pcb", uv="fit_xy"))
        P.append(geo.torus(0.22, 0.09, (-0.15, 0, 0.1), mat="copper", sides=18, ring_sides=6, name="toroid"))
        P.append(geo.cyl(0.08, 0.06, (-0.15, 0, 0.1), mat="paint_charcoal", sides=10))
        for k in range(2):
            P.append(geo.cyl(0.08, 0.26, (0.28, -0.15 + k * 0.28, 0.13), mat="paint_blue", sides=12, bevel=0.012, seg=1, name="cap"))
            P.append(geo.cyl(0.07, 0.01, (0.28, -0.15 + k * 0.28, 0.265), mat="aluminum", sides=12))
    else:  # capacitor bank: four cans on a strap, one ruptured
        P.append(geo.box((0.9, 0.3, 0.05), (0, 0, -0.25), mat="paint_charcoal", bevel=0.012, seg=1, name="strap"))
        for k in range(4):
            x = -0.33 + k * 0.22
            h = 0.45 if k != 2 else 0.32
            P.append(geo.cyl(0.1, h, (x, 0, -0.22 + h / 2), mat="aluminum", sides=14, bevel=0.012, seg=1, name="can"))
            P.append(geo.cyl(0.101, h * 0.6, (x, 0, -0.22 + h * 0.4), mat="paint_blue" if k % 2 else "plastic_dark", sides=14, name="sleeve"))
            if k == 2:
                P.append(geo.cyl(0.1, 0.06, (x, 0, -0.22 + h + 0.03), (12, 0, 0), "burnt_metal", sides=8, name="burst"))
        P.append(geo.box((0.8, 0.05, 0.015), (0, 0.05, 0.24), mat="copper"))
    return finish(P, "psu", seed, scorch=((0.1, -0.2, 0.2), 0.3) if v == 0 else None)


@deb("Debris_ElecDataDrive", "board", 3)
def elec_data_drive(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # rugged drive with ribbed aluminium case and connector
        P.append(geo.box((0.75, 0.5, 0.14), mat="aluminum", bevel=0.03, seg=1, name="case"))
        for k in range(5):
            P.append(geo.box((0.7, 0.03, 0.02), (0, -0.18 + k * 0.09, 0.075), mat="aluminum"))
        P.append(geo.box((0.2, 0.16, 0.08), (0.42, 0.0, 0.0), mat="dark_metal", bevel=0.01, seg=1, name="conn"))
        P.append(geo.box((0.25, 0.12, 0.004), (-0.15, 0.15, 0.072), mat="marking_chevrons", uv="fit_xy"))
        P.append(led((-0.3, -0.18, 0.08), r=0.018))
    elif v == 1:  # two memory sticks with gold contacts, one snapped
        for k in range(2):
            ln = 0.8 if k == 0 else 0.5  # the second one snapped
            x0 = -0.4 + ln / 2
            outline = [(-0.4, -0.11), (-0.4 + ln, -0.11), (-0.4 + ln - 0.04, 0.0), (-0.4 + ln + 0.02, 0.11), (-0.4, 0.11)] if k else \
                [(-0.4, -0.11), (0.4, -0.11), (0.4, 0.11), (-0.4, 0.11)]
            stick = [geo.outline_plate(outline, 0.02, None, (0, 0, 0.01), mat="pcb_dark", density=10, bevel=0.002, name="stick", uv="fit_xy"),
                     geo.box((ln - 0.1, 0.03, 0.022), (x0, -0.095, 0), mat="gold_foil", name="contacts", uv="fit_xy")]
            for c in range(4 if k == 0 else 2):
                stick.append(geo.box((0.12, 0.1, 0.02), (-0.27 + c * 0.18, 0.03, 0.02), mat="plastic_dark", name="ic"))
            for s in stick:
                geo.transform(s, rot=(0, 0, 0) if k == 0 else (25, 10, 30), loc=(0, 0, 0) if k == 0 else (0.05, 0.2, 0.15))
            P += stick
    else:  # opened hard drive: platter and arm
        P.append(geo.box((0.75, 0.55, 0.12), mat="aluminum_raw", bevel=0.02, seg=1, name="chassis"))
        geo.boolean_cut(P[0], geo.box((0.68, 0.48, 0.12), (0, 0, 0.06), mat="dark_metal", name="pocket"))
        P.append(geo.cyl(0.22, 0.012, (-0.1, 0, 0.02), mat="chrome", sides=24, name="platter"))
        P.append(geo.cyl(0.06, 0.03, (-0.1, 0, 0.03), mat="steel", sides=12))
        P.append(geo.cyl(0.05, 0.05, (0.25, -0.15, 0.03), mat="dark_metal", sides=10))
        P.append(plank((0.25, -0.15, 0.04), (0.0, 0.05, 0.04), 0.04, 0.01, "steel", name="arm"))
    return finish(P, "drive", seed)


# =====================================================================================
# MECHANICAL -> bolt (gears, bearings, valves, flanges, linkages, couplings) / wire (pistons, actuators, pipes, hoses)
# =====================================================================================

@deb("Debris_MechGear", "bolt", 3)
def mech_gear(v, seed):
    P = []
    if v == 0:  # spur gear with keyway hole, broken and chipped teeth
        holes = [[(x, y) for x, y in circle(0.12, 12)]]
        P.append(hard_plate(gear_pts(0.4, 0.5, 16, missing=(3, 4), chipped=(11,)), 0.16, (0, 0, 0.08), "steel", holes, "gear"))
        P.append(geo.ring(0.2, 0.12, 0.26, (0, 0, 0.0), mat="steel", sides=16, bevel=0.012, seg=1, name="hub"))
        P.append(geo.box((0.04, 0.06, 0.26), (0.13, 0, 0.0), mat="dark_metal", name="key"))
    elif v == 1:  # compound gear on a sheared shaft
        P.append(hard_plate(gear_pts(0.4, 0.49, 15, chipped=(2, 9)), 0.12, (0, 0, 0.0), "dark_metal", name="gear_big"))
        P.append(hard_plate(gear_pts(0.2, 0.27, 10), 0.14, (0, 0, 0.14), "steel", name="gear_small"))
        P.append(geo.cyl(0.08, 0.7, (0, 0, 0.0), mat="chrome", sides=10, name="shaft"))
        P.append(geo.cyl(0.081, 0.04, (0, 0, -0.35), (10, 0, 0), "burnt_metal", sides=10, name="shear"))
    else:  # half of a large bronze gear, torn through the web
        pts = gear_pts(0.4, 0.5, 20)
        gear = geo.outline_plate(pts, 0.1, None, (0, 0, 0.05), mat="copper", holes=[circle(0.26, 16)], density=10, bevel=0.01, name="rim")
        P.append(gear)
        for k in range(3):
            a = math.pi / 6 + k * math.pi / 3
            P.append(plank((math.cos(a) * 0.1, math.sin(a) * 0.1, 0), (math.cos(a) * 0.3, math.sin(a) * 0.3, 0), 0.06, 0.06, "copper"))
        P.append(geo.ring(0.12, 0.06, 0.14, mat="copper", sides=14, bevel=0.01, seg=1, name="hub"))
        ob = geo.join(P, "gear")
        tear(ob, seed, -0.02, 0.08, 1.0, keep_top=False, plane_rot=(0, 0, 0))
        return ob
    return geo.join(P, "gear")


@deb("Debris_MechBearing", "bolt", 3)
def mech_bearing(v, seed):
    P = []
    if v == 0:  # ball bearing, outer race split open, balls showing
        P.append(geo.lathe([(0.38, -0.12), (0.5, -0.12), (0.5, 0.12), (0.38, 0.12), (0.36, 0.0), (0.38, -0.12)], mat="steel", sides=24,
                           arc=290, close_start=False, close_end=False, name="outer"))
        P.append(geo.ring(0.26, 0.16, 0.24, mat="chrome", sides=20, name="inner"))
        for k in range(8):
            a = 2 * math.pi * k / 8
            if k == 6:
                continue
            P.append(geo.sphere(0.065, (math.cos(a) * 0.32, math.sin(a) * 0.32, 0), mat="chrome", seg_u=6, seg_v=4, name="ball"))
        P.append(geo.sphere(0.065, (0.55, -0.45, 0.15), mat="chrome", seg_u=6, seg_v=4, name="ball_loose"))
        P.append(geo.ring(0.35, 0.29, 0.03, (0, 0, 0.09), mat="copper", sides=20, name="cage"))
    elif v == 1:  # pillow block
        body = geo.lathe([(0.2, -0.17), (0.34, -0.17), (0.34, 0.17), (0.2, 0.17)], mat="paint_charcoal", sides=20, close_start=False,
                         close_end=False, name="housing")
        geo.transform(body, rot=(90, 0, 0), loc=(0, 0, 0.1))
        P.append(body)
        P.append(geo.box((0.9, 0.3, 0.1), (0, 0, -0.22), mat="paint_charcoal", bevel=0.02, seg=1, name="foot"))
        P.append(geo.box((0.4, 0.3, 0.2), (0, 0, -0.12), mat="paint_charcoal", bevel=0.02, seg=1))
        P.append(geo.ring(0.2, 0.1, 0.36, (0, 0, 0.1), (90, 0, 0), mat="chrome", sides=16, name="insert"))
        for x in (-0.36, 0.36):
            P.append(geo.hex_prism(0.06, 0.06, (x, 0, -0.14), mat="steel"))
            P.append(geo.cyl(0.03, 0.2, (x, 0, -0.27), mat="steel", sides=8))
        P.append(geo.cyl(0.03, 0.06, (0, 0, 0.46), mat="copper", sides=8, name="grease_nipple"))
    else:  # square flanged bearing, orange anodised
        P.append(geo.outline_plate(geo.chamfer_rect(0.95, 0.95, 0.18), 0.1, None, (0, 0, 0.05), mat="anodized_orange",
                                   holes=[circle(0.07, 10, x, y) for x in (-0.33, 0.33) for y in (-0.33, 0.33)], density=10, bevel=0.012, name="flange"))
        P.append(geo.cyl(0.32, 0.2, (0, 0, 0.12), mat="anodized_orange", sides=22, bevel=0.02, seg=1, name="boss"))
        P.append(geo.ring(0.2, 0.1, 0.24, (0, 0, 0.14), mat="chrome", sides=18, name="insert"))
        P.append(geo.hex_prism(0.06, 0.06, (0.33, 0.33, 0.12), mat="steel"))
    ob = finish(P, "bearing", seed, wear=0.3)
    if v == 1:
        geo.scorch(ob, (0.3, -0.2, 0.2), 0.35, seed)
    return ob


@deb("Debris_MechValve", "bolt", 3)
def mech_valve(v, seed):
    P = []
    if v == 0:  # ball valve with red lever
        P.append(geo.cyl(0.2, 0.55, (0, 0, 0), (0, 90, 0), "steel", sides=16, bevel=0.02, seg=1, name="body"))
        for x in (-0.33, 0.33):
            P.append(geo.hex_prism(0.18, 0.12, (x, 0, 0), (0, 90, 0), "steel", bevel=0.015))
            P.append(geo.ring(0.12, 0.08, 0.06, (x * 1.2, 0, 0), (0, 90, 0), "dark_metal", sides=12))
        P.append(geo.cyl(0.05, 0.16, (0, 0, 0.25), mat="steel", sides=10))
        P.append(geo.box((0.6, 0.09, 0.04), (0.22, 0, 0.34), mat="paint_red", bevel=0.012, seg=1, name="lever"))
        P.append(geo.box((0.24, 0.11, 0.06), (0.44, 0, 0.34), mat="rubber_grip", bevel=0.015, seg=1))
    elif v == 1:  # gate valve with yellow hand wheel (a spoke broken)
        P.append(geo.cyl(0.22, 0.6, (0, 0, -0.15), (0, 90, 0), "dark_metal", sides=16, bevel=0.02, seg=1, name="body"))
        for x in (-0.3, 0.3):
            P.append(geo.cyl(0.26, 0.05, (x, 0, -0.15), (0, 90, 0), "dark_metal", sides=16, bevel=0.01, seg=1, name="flange"))
        P.append(geo.cyl(0.12, 0.3, (0, 0, 0.12), mat="dark_metal", sides=12, bevel=0.015, seg=1, name="bonnet"))
        P.append(geo.cyl(0.03, 0.2, (0, 0, 0.35), mat="chrome", sides=8))
        P.append(geo.torus(0.26, 0.03, (0, 0, 0.42), mat="paint_yellow", sides=20, ring_sides=5, name="wheel"))
        for k in range(3):
            if k == 2:
                continue
            a = 2 * math.pi * k / 3
            P.append(rod((0, 0, 0.42), (math.cos(a) * 0.26, math.sin(a) * 0.26, 0.42), 0.022, "paint_yellow", sides=6))
    else:  # solenoid valve with coil box, connector and status LED
        P.append(geo.box((0.6, 0.3, 0.26), (0, 0, -0.15), mat="steel", bevel=0.03, seg=1, name="body"))
        for x in (-0.34, 0.34):
            P.append(geo.hex_prism(0.11, 0.1, (x, 0, -0.15), (0, 90, 0), "steel", bevel=0.01))
        P.append(geo.cyl(0.08, 0.12, (0, 0, 0.0), mat="steel", sides=10))
        P.append(geo.box((0.34, 0.34, 0.34), (0, 0, 0.2), mat="paint_charcoal", bevel=0.03, seg=1, name="coil"))
        P.append(geo.box((0.16, 0.1, 0.16), (0.0, -0.22, 0.25), mat="plastic_dark", bevel=0.015, seg=1, name="plug"))
        P.append(led((0.1, -0.172, 0.3), (90, 0, 0), r=0.02))
        P.append(geo.box((0.2, 0.004, 0.08), (0.05, 0.172, 0.25), mat="hazard_stripes", uv="fit_xz"))
    ob = finish(P, "valve", seed, wear=0.5)
    if v == 1:
        geo.dent(ob, (0.2, 0.2, -0.05), 0.25, 0.05, seed)
    return ob


@deb("Debris_MechFlange", "bolt", 3)
def mech_flange(v, seed):
    P = []
    holes = [circle(0.05, 6, math.cos(a) * 0.38, math.sin(a) * 0.38) for a in [2 * math.pi * k / 6 for k in range(6)]]
    if v == 0:  # weld-neck flange with torn pipe stub
        P.append(hard_plate(circle(0.5, 20), 0.1, (0, 0, 0.05), "steel", holes + [circle(0.2, 14)], "flange"))
        neck = shell([(0.3, 0.0), (0.22, 0.18), (0.22, 0.7)], 0.03, "steel", sides=18)
        tear(neck, seed, 0.45, 0.15, 1.2, keep_top=False)
        P.append(neck)
    elif v == 1:  # blind flange, orange, with bolts and nuts still in
        P.append(geo.cyl(0.5, 0.12, (0, 0, 0), mat="paint_orange_worn", sides=22, bevel=0.02, seg=1, name="blind"))
        for k in range(6):
            a = 2 * math.pi * k / 6
            x, y = math.cos(a) * 0.38, math.sin(a) * 0.38
            if k in (1, 4):
                continue
            P.append(geo.hex_prism(0.06, 0.06, (x, y, 0.09), mat="steel"))
            P.append(geo.cyl(0.03, 0.3, (x, y, -0.05), mat="steel", sides=6))
            P.append(geo.hex_prism(0.06, 0.06, (x, y, -0.15), mat="steel"))
        P.append(geo.cyl(0.08, 0.05, (0, 0, 0.08), mat="steel", sides=12, name="plug"))
    else:  # flange pair with gasket, sheared bolts
        for z, m in ((0.07, "dark_metal"), (-0.07, "steel")):
            P.append(hard_plate(circle(0.48, 18), 0.11, (0, 0, z + 0.055), m, holes + [circle(0.2, 12)], "flange"))
        P.append(geo.ring(0.42, 0.2, 0.03, (0, 0, 0.0), mat="rubber_seal", sides=18, name="gasket"))
        for k in (0, 2, 3, 5):
            a = 2 * math.pi * k / 6
            P.append(geo.cyl(0.04, 0.34, (math.cos(a) * 0.38, math.sin(a) * 0.38, 0.0), mat="burnt_metal" if k == 3 else "steel", sides=8))
    ob = finish(P, "flange", seed)
    geo.scorch(ob, (0.4, 0.0, 0.1), 0.35, seed)
    return ob


@deb("Debris_MechLinkage", "bolt", 3)
def mech_linkage(v, seed):
    P = []
    if v == 0:  # dog-bone link with bushings
        outline = [polar(0.18, a, -0.38, 0) for a in [math.pi / 2 + math.pi * k / 8 for k in range(9)]] + \
                  [polar(0.18, a, 0.38, 0) for a in [-math.pi / 2 + math.pi * k / 8 for k in range(9)]]
        outline = [(x, y * (0.6 if abs(x) < 0.3 else 1.0)) for x, y in outline]
        P.append(geo.outline_plate(outline, 0.09, None, (0, 0, 0.045), mat="paint_charcoal",
                                   holes=[circle(0.08, 12, -0.38, 0), circle(0.08, 12, 0.38, 0)], density=10, bevel=0.015, name="link"))
        for x in (-0.38, 0.38):
            P.append(geo.ring(0.09, 0.05, 0.14, (x, 0, 0), mat="copper", sides=12))
        P.append(geo.cyl(0.05, 0.35, (0.38, 0, 0), mat="chrome", sides=10, name="pin"))
    elif v == 1:  # clevis with pin and threaded rod end
        prof = [(-0.2, -0.15), (0.2, -0.15), (0.2, 0.15), (0.13, 0.15), (0.13, -0.08), (-0.13, -0.08), (-0.13, 0.15), (-0.2, 0.15)]
        P.append(geo.prism(prof, 0.24, (0, 0, 0.1), (0, 0, 0), "steel", bevel=0.015, seg=1, plane="XZ", name="clevis"))
        P.append(geo.cyl(0.04, 0.5, (0, 0, 0.18), (0, 90, 0), "chrome", sides=10, name="pin"))
        P.append(geo.cyl(0.03, 0.08, (0.27, 0, 0.18), (90, 0, 0), "steel", sides=6, name="cotter"))
        P.append(thread_shank(0.07, -0.55, -0.05, 0.06, "steel", sides=8))
        P.append(geo.hex_prism(0.1, 0.08, (0, 0, -0.18), mat="steel", bevel=0.01))
        P.append(geo.ring(0.08, 0.04, 0.14, (0, 0, 0.18), (0, 90, 0), "dark_metal", sides=12, name="eye"))
    else:  # bent crank arm with a ball joint
        P.append(plank((-0.45, 0, 0), (0.35, 0, 0), 0.16, 0.08, "paint_orange_worn", bevel=0.02))
        P.append(geo.cyl(0.14, 0.12, (-0.45, 0, 0), mat="paint_orange_worn", sides=16, bevel=0.015, seg=1, name="boss"))
        P.append(geo.cyl(0.06, 0.3, (-0.45, 0, -0.12), mat="chrome", sides=10, name="shaft"))
        P.append(geo.sphere(0.1, (0.42, 0, 0.05), mat="chrome", seg_u=10, seg_v=6, name="ball"))
        P.append(geo.cyl(0.12, 0.1, (0.42, 0, 0.0), mat="rubber", sides=12, bevel=0.015, seg=1, name="boot"))
    ob = finish(P, "linkage", seed, wear=0.5)
    if v == 2:
        bend(ob, 30, "X")
    return ob


@deb("Debris_MechCoupling", "bolt", 3)
def mech_coupling(v, seed):
    P = []
    if v == 0:  # jaw coupling: two hubs and the rubber spider, shaft stubs
        for z, m in ((0.18, "aluminum"), (-0.18, "aluminum")):
            P.append(geo.cyl(0.28, 0.26, (0, 0, z), mat=m, sides=18, bevel=0.02, seg=1, name="hub"))
            P.append(geo.cyl(0.08, 0.3, (0, 0, z * 2.3), mat="chrome", sides=10, name="shaft"))
            P.append(geo.cyl(0.03, 0.06, (0.28, 0, z), (0, 90, 0), "dark_metal", sides=6, name="setscrew"))
        for k in range(6):
            a = 2 * math.pi * k / 6
            P.append(geo.box((0.12, 0.16, 0.12), (math.cos(a) * 0.17, math.sin(a) * 0.17, 0), (0, 0, math.degrees(a)),
                             "rubber" if k % 2 else "paint_orange", bevel=0.02, seg=1))
    elif v == 1:  # universal joint: two yokes and the cross
        for s in (1, -1):
            yoke = geo.prism([(-0.22, 0.0), (0.22, 0.0), (0.22, 0.3), (0.14, 0.3), (0.14, 0.08), (-0.14, 0.08), (-0.14, 0.3), (-0.22, 0.3)],
                             0.14, (0, 0, 0), (0, 0, 0), "steel", bevel=0.015, seg=1, plane="XZ", name="yoke")
            geo.transform(yoke, loc=(0, 0, 0.1))
            if s < 0:
                geo.transform(yoke, rot=(180, 0, 90))
            P.append(yoke)
            P.append(geo.cyl(0.1, 0.3, (0, 0, 0.1 * s + 0.3 * s), mat="steel", sides=12, bevel=0.01, seg=1, name="shaft"))
        P.append(geo.cyl(0.05, 0.42, (0, 0, 0.26), (0, 90, 0), "chrome", sides=8, name="cross"))
        P.append(geo.cyl(0.05, 0.42, (0, 0, -0.26), (90, 0, 0), "chrome", sides=8, name="cross"))
    else:  # rigid sleeve coupling, one shaft sheared off
        P.append(geo.cyl(0.2, 0.55, (0, 0, 0), mat="dark_metal", sides=16, bevel=0.02, seg=1, name="sleeve"))
        P.append(geo.box((0.05, 0.42, 0.56), (0.0, 0.0, 0.0), mat="dark_metal", name="slit"))
        for z in (-0.15, 0.15):
            P.append(geo.hex_prism(0.05, 0.1, (0.0, 0.25, z), (90, 0, 0), "steel"))
        P.append(geo.cyl(0.11, 0.5, (0, 0, 0.45), mat="chrome", sides=12, name="shaft"))
        P.append(geo.cyl(0.11, 0.06, (0, 0, -0.3), (12, 0, 0), "burnt_metal", sides=12, name="stub"))
    ob = finish(P, "coupling", seed)
    if v == 2:
        geo.scorch(ob, (0, 0, -0.3), 0.3, seed)
    return ob


@deb("Debris_MechPiston", "wire", 3)
def mech_piston(v, seed):
    P = []
    prof = [(0.0, 0.32), (0.3, 0.32), (0.32, 0.3), (0.32, 0.22), (0.31, 0.21), (0.32, 0.2), (0.32, 0.15), (0.31, 0.14), (0.32, 0.13),
            (0.32, -0.15), (0.3, -0.18)]
    if v in (0, 1):
        crown = geo.lathe(prof, mat="aluminum" if v == 0 else "titanium", sides=22, close_start=False, close_end=False, name="piston")
        P.append(crown)
        P.append(geo.cyl(0.06, 0.6, (0, 0, -0.03), (0, 90, 0), "chrome", sides=10, name="wrist_pin"))
        if v == 0:  # with conrod
            P.append(plank((0, 0, -0.05), (0, 0, -0.85), 0.12, 0.1, "steel", normal=(0, 1, 0), bevel=0.02))
            P.append(geo.ring(0.17, 0.1, 0.12, (0, 0, -0.9), (90, 0, 0), "steel", sides=16, bevel=0.012, seg=1, name="big_end"))
            for x in (-0.15, 0.15):
                P.append(geo.cyl(0.03, 0.2, (x, 0, -1.0), mat="steel", sides=6))
        else:  # scorched crown, cracked skirt
            P.append(geo.cyl(0.3, 0.02, (0, 0, 0.33), mat="burnt_metal", sides=22, name="crown_burn"))
    else:  # bent conrod with bearing cap
        P.append(plank((0, 0, 0.35), (0, 0, -0.45), 0.12, 0.1, "steel", normal=(0, 1, 0), bevel=0.02))
        P.append(geo.ring(0.1, 0.06, 0.12, (0, 0, 0.42), (90, 0, 0), "steel", sides=14, bevel=0.01, seg=1, name="small_end"))
        P.append(geo.ring(0.2, 0.13, 0.12, (0, 0, -0.55), (90, 0, 0), "steel", sides=18, bevel=0.012, seg=1, name="big_end"))
        P.append(geo.ring(0.13, 0.12, 0.1, (0, 0, -0.55), (90, 0, 0), "copper", sides=18, name="shell"))
    ob = finish(P, "piston", seed)
    if v == 1:
        geo.scorch(ob, (0, 0, 0.35), 0.4, seed)
        geo.dent(ob, (0.3, 0.0, -0.1), 0.2, 0.04, seed)
    if v == 2:
        bend(ob, 30, "Z")
    return ob


@deb("Debris_MechActuator", "wire", 3)
def mech_actuator(v, seed):
    P = []
    if v in (0, 1):  # hydraulic cylinder: charcoal barrel, chrome rod, clevis eyes, hose port
        P.append(geo.cyl(0.13, 0.75, (0, 0, -0.15), (0, 90, 0), "paint_charcoal", sides=14, name="barrel"))
        for x in (-0.53, 0.23):
            P.append(geo.cyl(0.155, 0.07, (x, 0, -0.15), (0, 90, 0), "dark_metal", sides=14, bevel=0.01, seg=1, name="gland"))
        P.append(geo.cyl(0.055, 0.6, (0.52, 0, -0.15), (0, 90, 0), "chrome", sides=12, name="rod"))
        P.append(geo.ring(0.08, 0.04, 0.08, (-0.65, 0, -0.15), (90, 0, 0), "dark_metal", sides=12, name="eye"))
        P.append(geo.ring(0.08, 0.04, 0.08, (0.85, 0, -0.15), (90, 0, 0), "steel", sides=12, name="eye"))
        P.append(geo.sweep([(-0.4, 0, -0.02), (-0.38, 0, 0.12), (-0.1, 0.05, 0.2), (0.15, 0.1, 0.1)], 0.03, "rubber", sides=8, smooth=3,
                           name="hose"))
        P.append(geo.cyl(0.04, 0.06, (-0.39, 0, 0.0), mat="steel", sides=8, name="hose_ring"))
        P.append(geo.box((0.2, 0.004, 0.08), (-0.2, -0.13, -0.15), mat="hazard_stripes", uv="fit_xz"))
    else:  # linear electric actuator: aluminium tube + orange motor block
        P.append(geo.box((0.75, 0.16, 0.16), (0.05, 0, 0), mat="aluminum", bevel=0.03, seg=1, name="tube"))
        P.append(geo.box((0.3, 0.22, 0.26), (-0.42, 0.0, 0.04), mat="anodized_orange", bevel=0.035, seg=1, name="motor"))
        P.append(geo.cyl(0.04, 0.35, (0.55, 0, 0), (0, 90, 0), "chrome", sides=10, name="rod"))
        P.append(geo.ring(0.07, 0.035, 0.06, (0.74, 0, 0), (90, 0, 0), "steel", sides=10))
        P += C.cable([(-0.42, 0.12, 0.1), (-0.5, 0.3, 0.15), (-0.3, 0.42, 0.05)], 0.025, "plastic_dark")
        P.append(led((-0.25, -0.111, 0.1), (90, 0, 0), r=0.018))
    ob = finish(P, "actuator", seed, wear=0.4)
    if v == 1:  # rod bent, mount torn
        bend(ob, 25, "X")
        geo.scorch(ob, (-0.6, 0, -0.15), 0.3, seed)
    return ob


@deb("Debris_MechPipe", "wire", 3)
def mech_pipe(v, seed):
    P = []
    if v == 0:  # bent pipe with a flange and a torn end
        pts = [(-0.5, 0, -0.2), (-0.15, 0, -0.2), (0.15, 0.05, 0.05), (0.3, 0.08, 0.4)]
        P.append(geo.sweep(pts, 0.09, "aluminum", sides=12, smooth=4, name="pipe"))
        P.append(geo.cyl(0.17, 0.05, pts[0], (0, 90, 0), "dark_metal", sides=14, bevel=0.01, seg=1, name="flange"))
        for k in range(4):
            a = 2 * math.pi * k / 4 + 0.4
            P.append(C.bolt_head((pts[0][0] - 0.03, math.cos(a) * 0.12, -0.2 + math.sin(a) * 0.12), (0, -90, 0), 0.025))
        P.append(geo.cyl(0.092, 0.04, pts[-1], C.rot_to(Vector(pts[-1]) - Vector(pts[-2])), "burnt_metal", sides=12, name="torn"))
        P.append(geo.ring(0.1, 0.09, 0.08, (-0.3, 0, -0.2), (0, 90, 0), "paint_orange", sides=12, name="band"))
    elif v == 1:  # tee fitting with stubs
        P.append(geo.cyl(0.11, 0.9, (0, 0, 0), (0, 90, 0), "steel", sides=14, name="run"))
        P.append(geo.cyl(0.11, 0.35, (0, 0, 0.17), mat="steel", sides=14, name="branch"))
        P.append(geo.sphere(0.135, mat="steel", seg_u=14, seg_v=7, name="tee"))
        for x in (-0.45, 0.45):
            P.append(geo.hex_prism(0.15, 0.1, (x, 0, 0), (0, 90, 0), "steel", bevel=0.01))
        P.append(geo.hex_prism(0.15, 0.1, (0, 0, 0.36), mat="steel", bevel=0.01))
        P.append(geo.ring(0.12, 0.11, 0.1, (0.25, 0, 0), (0, 90, 0), "paint_yellow", sides=14))
    else:  # corrugated bellows with end fittings
        prof = []
        for k in range(15):
            z = -0.4 + k * 0.8 / 14
            prof.append((0.2 if k % 2 else 0.16, z))
        P.append(geo.lathe(prof, mat="steel", sides=12, close_start=False, close_end=False, name="bellows"))
        for z in (-0.45, 0.45):
            P.append(geo.cyl(0.2, 0.1, (0, 0, z), mat="dark_metal", sides=14, bevel=0.012, seg=1, name="fitting"))
            P.append(geo.hex_prism(0.13, 0.08, (0, 0, z * 1.2), mat="steel", bevel=0.01))
    ob = finish(P, "pipe", seed, wear=0.5)
    if v == 2:
        bend(ob, 40, "Z")
    if v == 0:
        geo.dent(ob, (0.0, -0.05, -0.1), 0.2, 0.04, seed)
    return ob


@deb("Debris_MechHose", "wire", 3)
def mech_hose(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # braided steel hose with crimped fittings
        pts = [(-0.5, 0, 0), (-0.2, 0.15, 0.1), (0.1, -0.1, 0.05), (0.45, 0.05, -0.15)]
        P.append(geo.sweep(pts, 0.05, "steel", sides=8, smooth=4, name="braid"))
        for p, q in ((pts[0], pts[1]), (pts[-1], pts[-2])):
            d = (Vector(p) - Vector(q)).normalized()
            P.append(geo.cyl(0.07, 0.14, Vector(p), C.rot_to(d), "chrome", sides=10, bevel=0.01, seg=1, name="crimp"))
            P.append(geo.hex_prism(0.08, 0.06, Vector(p) + d * 0.1, C.rot_to(d), "steel"))
    elif v == 1:  # ripped rubber hose with frayed end
        pts = [(-0.5, 0, 0.1), (-0.15, 0.1, -0.05), (0.2, -0.05, 0.05), (0.45, 0.1, -0.05)]
        P.append(geo.sweep(pts, 0.065, "rubber", sides=10, smooth=4, name="hose"))
        P.append(geo.cyl(0.08, 0.15, pts[0], (0, 90, 0), "paint_orange", sides=12, bevel=0.012, seg=1, name="coupler"))
        for k in range(5):
            a = 2 * math.pi * k / 5
            p = Vector(pts[-1]) + Vector((0.0, math.cos(a) * 0.04, math.sin(a) * 0.04))
            P.append(geo.sweep([p, p + Vector((0.12, rng.uniform(-0.08, 0.08), rng.uniform(-0.08, 0.08)))], 0.008, "steel", sides=4, smooth=0))
    else:  # coiled hose with a quick-connect
        pts = []
        for i in range(26):
            a = i / 25 * math.pi * 2.4
            r = 0.42 - i * 0.004
            pts.append((math.cos(a) * r, math.sin(a) * r, -0.12 + i * 0.01))
        P.append(geo.sweep(pts, 0.045, "plastic_white", sides=8, smooth=1, name="coil"))
        P.append(geo.cyl(0.07, 0.16, pts[-1], (0, 90, 40), "anodized_orange", sides=12, bevel=0.012, seg=1, name="qc"))
        P.append(geo.ring(0.075, 0.05, 0.05, pts[0], (0, 90, 0), "steel", sides=12))
    return finish(P, "hose", seed)


# =====================================================================================
# HULL / CLADDING -> panel
# =====================================================================================

def _hull_plate(P, seed, R, mat, inner="aluminum_raw", w=1.1, h=0.8, tear_amt=0.13, keep_edges=(0,), holes=(), density=0.12,
                thick=0.035):
    rect = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    outline = geo.jagged(rect, tear_amt, seed, keep=lambda i: i in keep_edges, subdiv=5)
    for k in range(6):  # some torn outlines give a spiking sliver (CDT + solidify): retry with another tear
        if k:
            outline = geo.jagged(rect, tear_amt, seed + 101 * k, keep=lambda i: i in keep_edges, subdiv=5)
        skin = geo.outline_plate(outline, thick, R, mat=mat, inner_mat=inner, holes=holes, density=density, seed=seed + k, name="skin")
        lo, hi = geo.bounds(skin)
        if max(hi.x - lo.x, hi.y - lo.y) < max(w, h) + 0.05 and hi.z - lo.z < 0.5:
            break
        if k < 5:
            geo.delete(skin)
    P.append(skin)
    return outline


def _plate_bolts(P, R, us, y, r=0.02, mat="steel"):
    for u in us:
        P.append(geo.cyl(r, r * 0.8, roll_pt(u, y, R, 0.004), roll_rot(u, R), mat, sides=6, name="rivet"))


def _stringer(P, R, u, h=0.75, depth=0.06, thick=0.035, mat="dark_metal"):
    P.append(geo.box((0.05, h, depth), roll_pt(u, 0.0, R, -thick - depth / 2), roll_rot(u, R), mat, bevel=0.01, seg=1, name="stringer"))


@deb("Debris_HullPlateWhite", "panel", 3)
def hull_plate_white(v, seed):
    rng = random.Random(seed)
    P = []
    R = [1.6, 2.4, 1.2][v]
    holes = [geo.rounded_rect(0.3, 0.22, 0.06, 2)] if v == 2 else ()
    if holes:
        holes = [[(x + 0.15, y + 0.05) for x, y in holes[0]]]
    _hull_plate(P, seed, R, "marking_panel_lines", keep_edges=(0,), holes=holes)
    _plate_bolts(P, R, [-0.45 + k * 0.15 for k in range(7)], -0.35)
    _stringer(P, R, -0.25)
    _stringer(P, R, 0.3)
    if v == 1:  # handrail stub
        a, b = roll_pt(-0.2, 0.1, R, 0.0), roll_pt(0.25, 0.1, R, 0.0)
        P += C.handrail(a, b, 0.07, 0.022, "paint_yellow")
    if v == 2:  # hatch frame around the hole
        P.append(geo.outline_plate([(x + 0.15, y + 0.05) for x, y in geo.rounded_rect(0.38, 0.3, 0.08, 2)], 0.012, R, (0, 0, 0.012),
                                   mat="paint_charcoal", holes=holes, density=10, name="hatch_frame"))
    return finish(P, "hull_white", seed, wear=0.5, dents=[((rng.uniform(-0.2, 0.2), rng.uniform(-0.1, 0.2), 0.0), 0.3, 0.05, (0, 0, -1))],
                  scorch=((0.45, 0.3, 0.0), 0.3) if v != 1 else None)


@deb("Debris_HullPlateOrange", "panel", 3)
def hull_plate_orange(v, seed):
    rng = random.Random(seed)
    P = []
    R = [2.0, None, 1.4][v]
    _hull_plate(P, seed, R, "paint_orange", keep_edges=(3,), tear_amt=0.12)
    deco = "hazard_stripes" if v != 2 else "marking_chevrons"
    P.append(geo.outline_plate(geo.rounded_rect(0.45, 0.14, 0.025, 1), 0.006, R, (0, 0, 0.006), mat=deco, density=0.04, bevel=0.0, name="decal", uv="fit_xy"))
    geo.transform(P[-1], loc=(0, 0.22, 0))
    _plate_bolts(P, R, [-0.4 + k * 0.16 for k in range(6)], 0.36)
    _stringer(P, R, 0.0, 0.7)
    if v == 1:  # bent-up flap along a crease
        flap = geo.outline_plate(geo.jagged([(-0.5, 0.0), (0.5, 0.0), (0.45, 0.35), (-0.5, 0.3)], 0.08, seed + 3, keep=lambda i: i == 0, subdiv=4),
                                 0.035, None, mat="paint_orange_worn", inner_mat="aluminum_raw", density=0.15, seed=seed, name="flap")
        geo.transform(flap, rot=(55, 0, 0))
        geo.transform(flap, loc=(0, -0.4, 0.0))
        P.append(flap)
    ob = finish(P, "hull_orange", seed, wear=0.6)
    for k in range(2):
        press(ob, (rng.uniform(-0.35, 0.35), rng.uniform(-0.25, 0.15), 0.0), 0.22, 0.06, seed=seed + k)
    return ob


@deb("Debris_HullComposite", "panel", 3)
def hull_composite(v, seed):
    rng = random.Random(seed)
    P = []
    w, h = 1.1, 0.75
    rect = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    outline = geo.jagged(rect, 0.14, seed, keep=lambda i: i in (0, 3), subdiv=5)
    top = geo.outline_plate(outline, 0.018, None, (0, 0, 0.05), mat="composite", density=0.2, seed=seed, name="skin_top")
    bot = geo.outline_plate(outline, 0.018, None, (0, 0, -0.04), mat="composite", density=10, seed=seed, name="skin_bot")
    core = geo.outline_plate([(x * 0.97, y * 0.97) for x, y in outline], 0.072, None, (0, 0, 0.032), mat="vent_grille", density=10,
                             seed=seed, name="honeycomb", uv="fit_xy")
    P += [top, bot, core]
    if v == 1:  # bonded inserts and a cut-out
        for x, y in ((-0.35, -0.25), (0.35, -0.25), (-0.35, 0.2)):
            P.append(geo.cyl(0.05, 0.03, (x, y, 0.06), mat="aluminum", sides=10, bevel=0.006, seg=1, name="insert"))
        P.append(geo.box((0.4, 0.16, 0.004), (0.05, 0.2, 0.052), mat="paint_white", name="label"))
    if v == 2:  # top skin delaminated and peeled up
        geo.delete(top)
        P.remove(top)
        peel = geo.outline_plate(geo.jagged([(-0.5, -0.05), (0.5, -0.05), (0.5, 0.3), (-0.5, 0.3)], 0.08, seed, keep=lambda i: i == 0, subdiv=4),
                                 0.018, None, mat="composite", density=0.15, seed=seed, name="peel")
        bend(peel, 40, "X")
        geo.transform(peel, rot=(25, 0, 0), loc=(0, 0.08, 0.06))
        P.append(peel)
        P.append(geo.outline_plate([(-0.5, -0.36), (0.5, -0.36), (0.5, -0.05), (-0.5, -0.05)], 0.018, None, (0, 0, 0.05), mat="composite",
                                   density=10, name="skin_rest"))
    ob = finish(P, "composite", seed, scorch=((0.4, -0.2, 0.05), 0.3))
    if v == 0:
        bend(ob, 14, "X")
    return ob


@deb("Debris_HullBurnedSkin", "panel", 3)
def hull_burned_skin(v, seed):
    rng = random.Random(seed)
    P = []
    R = [1.3, 1.8, 1.0][v]
    _hull_plate(P, seed, R, "paint_white" if v == 2 else "paint_white_worn", inner="burnt_metal", tear_amt=0.16, keep_edges=())
    _stringer(P, R, 0.1, 0.6, mat="burnt_metal")
    if v == 1:  # re-entry melt beads along the edge
        for k in range(6):
            u, y = rng.uniform(-0.45, 0.45), rng.uniform(-0.3, -0.15)
            P.append(geo.sphere(rng.uniform(0.02, 0.04), roll_pt(u, y, R, 0.01), mat="burnt_metal", seg_u=6, seg_v=4, name="bead"))
    ob = finish(P, "burned", seed, warp=(0.04, 1.6))
    geo.scorch(ob, (rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0.0), 0.7 if v != 2 else 0.4, seed, core=0.5)
    geo.scorch(ob, (0.5, -0.3, 0.0), 0.4, seed + 1, core=0.6)
    if v != 1:
        bend(ob, 35 if v == 0 else 25, "Y")
    return ob


@deb("Debris_HullInsulation", "panel", 3)
def hull_insulation(v, seed):
    rng = random.Random(seed)
    P = []
    w, h = 1.1, 0.75
    outline = geo.jagged([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], 0.13, seed, keep=lambda i: i == 0, subdiv=5)
    P.append(geo.outline_plate(outline, 0.06, None, mat="insulation_white", inner_mat="silver_foil", density=0.1, seed=seed, bevel=0.02,
                               name="blanket"))
    P.append(geo.box((w * 0.95, 0.05, 0.03), (0, -h / 2 + 0.03, 0.01), mat="fabric_white", bevel=0.008, seg=1, name="seam"))
    for x in (-0.35, 0.05, 0.4):
        P.append(geo.box((0.12, 0.08, 0.02), (x, -h / 2 + 0.02, 0.025), mat="fabric_orange", bevel=0.006, seg=1, name="velcro"))
    P.append(geo.ring(0.05, 0.03, 0.015, (0.25, 0.1, 0.005), mat="aluminum", sides=10, name="grommet"))
    ob = finish(P, "blanket", seed, warp=(0.06, 2.0))
    if v == 1:
        bend(ob, 80, "X")
    if v == 2:
        geo.scorch(ob, (0.2, 0.1, 0.0), 0.45, seed, core=0.35)
        bend(ob, 30, "Y")
    return ob


@deb("Debris_HullMliFoil", "panel", 4)
def hull_mli_foil(v, seed):
    rng = random.Random(seed)
    P = []
    if v < 3:
        top, bottom = [("gold_foil", "silver_foil"), ("silver_foil", "gold_foil"), ("gold_foil", "silver_foil")][v]
        outline = geo.jagged([(-0.55, -0.4), (0.55, -0.4), (0.55, 0.4), (-0.55, 0.4)], 0.16, seed, subdiv=6)
        sheet = geo.outline_plate(outline, 0.012, None, mat=top, inner_mat=bottom, density=0.075, seed=seed, bevel=0.0, name="mli")
        geo.warp(sheet, 0.09, 3.2, seed)
        geo.warp(sheet, 0.03, 8.0, seed + 1)
        P.append(sheet)
        if v == 2:  # a second layer peeling off
            o2 = geo.jagged([(-0.4, -0.3), (0.3, -0.3), (0.35, 0.25), (-0.4, 0.3)], 0.15, seed + 5, subdiv=5)
            s2 = geo.outline_plate(o2, 0.01, None, (0.1, 0.05, 0.08), mat="silver_foil", inner_mat="gold_foil", density=0.09, seed=seed + 5,
                                   bevel=0.0, name="layer")
            geo.warp(s2, 0.08, 3.0, seed + 5)
            bend(s2, 40, "X")
            P.append(s2)
        P.append(geo.box((0.6, 0.035, 0.012), (-0.05, 0.28, 0.03), mat="fabric_white", name="tape"))
        ob = finish(P, "mli", seed)
        if v == 1:
            bend(ob, 60, "Y")
        return ob
    # crumpled ball of foil
    ball = geo.sphere(0.4, mat="gold_foil", seg_u=14, seg_v=8, scale=(1.25, 1.0, 0.8), name="crumple")
    geo.warp(ball, 0.14, 2.6, seed)
    geo.warp(ball, 0.05, 7.0, seed + 2)
    paint_by_normal(ball, "silver_foil", (0.3, -0.6, -0.7), 0.55)
    P.append(ball)
    tail = geo.outline_plate(geo.jagged([(0.0, -0.15), (0.45, -0.2), (0.5, 0.15), (0.0, 0.18)], 0.1, seed, subdiv=4), 0.01, None,
                             (0.35, 0.0, 0.0), mat="gold_foil", inner_mat="silver_foil", density=0.09, seed=seed, bevel=0.0, name="tail")
    geo.warp(tail, 0.06, 4.0, seed)
    P.append(tail)
    return geo.join(P, "mli")


@deb("Debris_HullSolarCell", "panel", 3)
def hull_solar_cell(v, seed):
    rng = random.Random(seed)
    P = []
    w, h = 1.1, 0.75
    outline = geo.jagged([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], 0.18, seed, keep=lambda i: i in (0, 3), subdiv=5)
    P.append(geo.outline_plate(outline, 0.03, None, mat="composite", density=10, seed=seed, name="substrate"))
    nx, ny = 4, 3
    cw, ch = w / nx, h / ny
    for i in range(nx):
        for j in range(ny):
            cx, cy = -w / 2 + cw * (i + 0.5), -h / 2 + ch * (j + 0.5)
            if not C._poly_inside((cx, cy), outline):
                continue
            if v == 1 and rng.random() < 0.2:
                continue
            dmg = (v == 2 and rng.random() < 0.7) or rng.random() < 0.25
            cell = geo.box((cw - 0.025, ch - 0.025, 0.012), (cx, cy, 0.008), mat="solar_cell_damaged" if dmg else "solar_cell", name="cell",
                           uv="fit_xy")
            if dmg and v == 2:
                geo.transform(cell, rot=(rng.uniform(-4, 4), rng.uniform(-4, 4), 0))
            P.append(cell)
    for j in range(ny + 1):
        P.append(geo.box((w * 0.9, 0.01, 0.004), (0, -h / 2 + ch * j, 0.012), mat="silver_foil", name="interconnect"))
    P.append(geo.box((0.06, h * 0.8, 0.05), (-w / 2 + 0.05, 0, -0.04), mat="aluminum", bevel=0.01, seg=1, name="frame"))
    ob = finish(P, "solar", seed)
    if v == 2:
        bend(ob, 25, "X")
        geo.scorch(ob, (0.3, 0.2, 0.0), 0.35, seed)
    return ob


@deb("Debris_HullGlassPane", "panel", 3)
def hull_glass_pane(v, seed):
    rng = random.Random(seed)
    P = []
    if v == 0:  # window frame corner with seal and shattered glass
        frame = geo.outline_plate(geo.jagged(geo.chamfer_rect(1.0, 0.75, 0.15), 0.12, seed, keep=lambda i: i in (1, 2, 3), subdiv=4), 0.08,
                                  None, mat="paint_white_worn", holes=[geo.chamfer_rect(0.78, 0.53, 0.1)], density=10, bevel=0.015, name="frame")
        P.append(frame)
        P.append(geo.outline_plate(geo.chamfer_rect(0.8, 0.55, 0.1), 0.02, None, (0, 0, -0.03), mat="rubber_seal",
                                   holes=[geo.chamfer_rect(0.74, 0.49, 0.09)], density=10, name="seal"))
        pts = geo.chamfer_rect(0.76, 0.51, 0.095)
        c = (rng.uniform(-0.1, 0.1), rng.uniform(-0.08, 0.08))
        for i in range(len(pts)):
            if i in (2, 5):
                continue
            sh = geo.prism([c, pts[i], pts[(i + 1) % len(pts)]], 0.02, (0, 0, -0.035), mat="glass_dark", name="shard")
            geo.transform(sh, rot=(rng.uniform(-2.5, 2.5), rng.uniform(-2.5, 2.5), 0))
            P.append(sh)
        for k in range(4):
            P.append(C.bolt_head((-0.36 + k * 0.24, 0.33, 0.045), r=0.02))
    elif v == 1:  # loose thick shards
        for k in range(3):
            pts = [polar(rng.uniform(0.15, 0.38), a) for a in sorted(rng.uniform(0, 2 * math.pi) for _ in range(5))]
            sh = geo.prism(pts, 0.05, (-0.3 + k * 0.3, rng.uniform(-0.1, 0.1), k * 0.06), (rng.uniform(-30, 30), rng.uniform(-30, 30), rng.uniform(0, 90)),
                           "glass_dark", bevel=0.006, seg=1, name="shard")
            P.append(sh)
        P.append(geo.box((0.4, 0.06, 0.06), (0.1, -0.3, -0.05), (0, 0, 20), "rubber_seal", bevel=0.01, seg=1))
    else:  # porthole ring with cracked glass
        P.append(geo.ring(0.5, 0.36, 0.12, mat="aluminum", sides=24, bevel=0.015, seg=1, name="ring"))
        P.append(geo.ring(0.38, 0.33, 0.06, (0, 0, -0.02), mat="rubber_seal", sides=20, name="seal"))
        for k in range(10):
            a = 2 * math.pi * k / 10
            P.append(C.bolt_head((math.cos(a) * 0.44, math.sin(a) * 0.44, 0.065), r=0.022))
        c = (0.08, -0.05)
        ring = circle(0.35, 14)
        for i in range(0, 14, 2):
            if i == 8:
                continue
            sh = geo.prism([c, ring[i], ring[(i + 1) % 14], ring[(i + 2) % 14]], 0.02, (0, 0, -0.01), mat="glass_dark", name="shard")
            geo.transform(sh, rot=(rng.uniform(-2, 2), rng.uniform(-2, 2), 0))
            P.append(sh)
    return finish(P, "glass", seed, wear=0.5)


@deb("Debris_HullIsogrid", "panel", 3)
def hull_isogrid(v, seed):
    rng = random.Random(seed)
    P = []
    w, h = 1.1, 0.8
    outline = geo.jagged([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], 0.18, seed, keep=lambda i: i == 3, subdiv=6)
    skin_mat = "aluminum_raw" if v != 1 else "paint_white"
    P.append(geo.outline_plate(outline, 0.03, None, mat=skin_mat, inner_mat="aluminum_raw", density=10, seed=seed, name="skin"))
    segs = []
    if v != 1:  # triangular isogrid ribs on the inner side (+Z here)
        s = 0.26
        for row in range(-3, 4):
            y = row * s * 0.866
            for col in range(-4, 4):
                x = col * s + (s / 2 if row % 2 else 0)
                a = (x, y)
                for b in ((x + s, y), (x + s / 2, y + s * 0.866), (x - s / 2, y + s * 0.866)):
                    segs.append((a, b))
    else:  # orthogrid
        for x in [-0.45 + k * 0.225 for k in range(5)]:
            for y in [-0.3 + k * 0.2 for k in range(3)]:
                segs.append(((x, y), (x, y + 0.2)))
                segs.append(((x, y), (x + 0.225, y)))
    for a, b in segs:
        if C._poly_inside(a, outline) and C._poly_inside(b, outline):
            P.append(plank((a[0], a[1], 0.04), (b[0], b[1], 0.04), 0.022, 0.08, "aluminum_raw", name="rib"))
    for k in range(4):
        x, y = rng.uniform(-0.3, 0.3), rng.uniform(-0.2, 0.2)
        if C._poly_inside((x, y), outline):
            P.append(geo.cyl(0.04, 0.09, (x, y, 0.045), mat="aluminum", sides=8, name="node"))
    if v == 1:
        P.append(geo.box((0.3, 0.1, 0.004), (0.1, -0.25, -0.032), mat="hazard_stripes", name="decal", uv="fit_xy"))
    ob = finish(P, "isogrid", seed, scorch=((0.45, 0.25, 0.0), 0.35))
    if v == 2:
        bend(ob, 25, "X")
        press(ob, (0.0, 0.0, 0.0), 0.35, 0.06, seed=seed)
    return ob


# =====================================================================================
# CREW / HOUSEHOLD -> wire (light trash), bolt (hand tools), tank (storage)
# =====================================================================================

@deb("Debris_CrewFoodPack", "wire", 3)
def crew_food_pack(v, seed):
    rng = random.Random(seed)
    P = []
    mat = ["silver_foil", "plastic_white", "gold_foil"][v]
    pouch = geo.box((0.6, 0.85, 0.16), mat=mat, bevel=0.06, seg=2, name="pouch")
    for vv in pouch.data.vertices:  # pillow shape: thin at the sealed edges
        k = max(0.0, 1.0 - (vv.co.x / 0.31) ** 2) * max(0.0, 1.0 - (vv.co.y / 0.44) ** 4)
        vv.co.z *= 0.25 + 0.75 * k
    pouch.data.update()
    P.append(pouch)
    P.append(geo.box((0.62, 0.08, 0.02), (0, -0.42, 0), mat=mat, name="seal"))
    label = geo.box((0.4, 0.2, 0.004), (0, 0.05, 0.078), mat="paint_orange" if v != 1 else "marking_chevrons", name="label", uv="fit_xy")
    for vv in label.data.vertices:  # follow the pillow surface
        k = max(0.0, 1.0 - (vv.co.x / 0.3) ** 2) * max(0.0, 1.0 - (vv.co.y / 0.43) ** 4)
        vv.co.z *= 0.25 + 0.75 * k
    label.data.update()
    P.append(label)
    if v != 2:  # drinking spout with cap
        P.append(geo.cyl(0.06, 0.12, (0.12, 0.46, 0), (90, 0, 0), "plastic_white", sides=10, bevel=0.01, seg=1, name="spout"))
        P.append(geo.cyl(0.075, 0.07, (0.12, 0.54, 0), (90, 0, 0), "paint_orange" if v else "paint_blue", sides=10, bevel=0.012, seg=1, name="cap"))
    else:  # torn open corner, second seal, a spoon drifting out
        P.append(geo.box((0.14, 0.12, 0.02), (0.25, 0.45, 0.04), (25, 0, 30), "gold_foil", name="flap"))
        P.append(geo.box((0.5, 0.06, 0.02), (-0.05, 0.42, 0), mat=mat, name="seal_top"))
        P.append(geo.box((0.06, 0.3, 0.015), (0.32, 0.6, 0.06), (0, 0, -20), "plastic_white", bevel=0.006, seg=1, name="spoon"))
        P.append(geo.sphere(0.06, (0.27, 0.77, 0.06), mat="plastic_white", seg_u=8, seg_v=4, scale=(1, 1.4, 0.35), name="spoon_bowl"))
    return finish(P, "foodpack", seed, warp=(0.05, 2.5))


@deb("Debris_CrewSqueezeTube", "wire", 3)
def crew_squeeze_tube(v, seed):
    rng = random.Random(seed)
    P = []
    secs = []
    n = 10
    for k in range(7):
        t = k / 6
        y = -0.4 + 0.75 * t
        flat = t ** 1.5
        r = 0.13
        pts = [(math.cos(2 * math.pi * i / n) * r * (1 + 0.45 * flat), math.sin(2 * math.pi * i / n) * r * (1 - 0.92 * flat)) for i in range(n)]
        secs.append((y, pts))
    mat = ["aluminum_raw", "plastic_white", "paint_white"][v]
    P.append(C.loft(secs, mat=mat, name="tube"))
    P.append(geo.box((0.4, 0.06, 0.03), (0, 0.38, 0), mat=mat, name="crimp"))
    P.append(geo.cyl(0.13, 0.04, (0, -0.4, 0), (90, 0, 0), mat, sides=n, name="shoulder"))
    P.append(geo.cyl(0.06, 0.08, (0, -0.45, 0), (90, 0, 0), mat, sides=10, name="neck"))
    cap_mat = ["paint_red", "paint_orange", "paint_blue"][v]
    if v != 1:
        P.append(geo.cyl(0.09, 0.14, (0, -0.55, 0), (90, 0, 0), cap_mat, sides=12, bevel=0.015, seg=1, name="cap"))
    else:  # cap floating off
        P.append(geo.cyl(0.09, 0.14, (0.15, -0.62, 0.1), (60, 20, 0), cap_mat, sides=12, bevel=0.015, seg=1, name="cap"))
    P.append(geo.ring(0.137, 0.12, 0.12, (0, -0.31, 0), (90, 0, 0), "paint_orange" if v != 2 else "paint_red", sides=n, name="band"))
    ob = finish(P, "tube", seed, warp=(0.015, 3.0))
    bend(ob, [25, -15, 40][v], "Y")
    return ob


def _finger(base, direction, length, r, mat, curl=0.0):
    d = Vector(direction).normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 1e-6:
        side = Vector((1, 0, 0))
    up = side.cross(d).normalized()
    b = Vector(base)
    pts = [b, b + d * length * 0.5 - up * curl * 0.3, b + d * length - up * curl]
    return geo.sweep(pts, r, mat, sides=8, smooth=2, radius_end=r * 0.85, name="finger")


@deb("Debris_CrewGlove", "wire", 3)
def crew_glove(v, seed):
    P = []
    body = ["fabric_white", "fabric_orange", "fabric_white"][v]
    palm = geo.box((0.36, 0.11, 0.38), (0, 0, 0), mat=body, bevel=0.045, seg=2, name="palm")
    P.append(palm)
    curls = [(0.0, 0.0, 0.0, 0.0), (0.12, 0.2, 0.15, 0.1), (0.0, 0.05, 0.25, 0.25)][v]
    for k in range(4):
        x = -0.13 + k * 0.087
        L = [0.26, 0.3, 0.28, 0.22][k]
        P.append(_finger((x, 0, 0.17), (0.03 * (k - 1.5), 0, 1), L, 0.04, body, curl=curls[k]))
    P.append(_finger((0.17, 0, -0.03), (1, 0, 0.8), 0.22, 0.045, body, curl=0.05))
    P.append(geo.box((0.28, 0.024, 0.22), (0, -0.058, -0.02), mat="rubber_grip", bevel=0.006, seg=1, name="palm_pad"))
    cuff = geo.ring(0.21, 0.15, 0.1, (0, 0, -0.24), mat="paint_orange" if v != 1 else "aluminum", sides=16, bevel=0.012, seg=1, name="cuff")
    geo.transform(cuff, scale=(1.0, 0.45, 1.0))
    P.append(cuff)
    ob = finish(P, "glove", seed, warp=(0.02, 3.0))
    if v == 2:
        geo.scorch(ob, (0.0, 0.0, -0.1), 0.3, seed)
    return ob


@deb("Debris_CrewFabric", "wire", 3)
def crew_fabric(v, seed):
    rng = random.Random(seed)
    P = []
    outline = geo.jagged([(-0.5, -0.35), (0.5, -0.35), (0.5, 0.35), (-0.5, 0.35)], 0.15, seed, keep=lambda i: i == 0, subdiv=5)
    top = ["fabric_white", "fabric_orange", "fabric_white"][v]
    P.append(geo.outline_plate(outline, 0.025, None, mat=top, inner_mat="silver_foil" if v == 2 else top, density=0.09, seed=seed, bevel=0.0,
                               name="cloth"))
    if v == 0:  # mission patch + zipper
        P.append(geo.cyl(0.13, 0.01, (0.2, 0.08, 0.01), mat="paint_blue", sides=14, name="patch"))
        P.append(geo.cyl(0.09, 0.012, (0.2, 0.08, 0.012), mat="paint_orange", sides=6, name="patch_emblem"))
        P.append(geo.box((0.9, 0.04, 0.02), (0, -0.25, 0.012), mat="rubber", name="zip_tape"))
        for k in range(14):
            P.append(geo.box((0.03, 0.03, 0.015), (-0.42 + k * 0.064, -0.25, 0.022), mat="steel", name="zip"))
        P.append(geo.box((0.05, 0.08, 0.02), (0.15, -0.3, 0.03), mat="steel", bevel=0.006, seg=1, name="slider"))
    elif v == 1:  # reflective strips
        for y in (-0.15, 0.12):
            P.append(geo.box((0.95, 0.06, 0.006), (0, y, 0.012), mat="silver_foil", name="reflector"))
    else:  # torn layers with a hose port ring
        P.append(geo.ring(0.11, 0.07, 0.05, (-0.1, 0.05, 0.02), mat="aluminum", sides=14, bevel=0.008, seg=1, name="port"))
        P.append(geo.box((0.06, 0.6, 0.01), (0.3, 0.0, 0.012), mat="fabric_orange", name="webbing"))
    ob = finish(P, "fabric", seed, warp=(0.07, 2.2))
    if v == 1:
        bend(ob, 90, "X")
    return ob


@deb("Debris_CrewCup", "wire", 3)
def crew_cup(v, seed):
    P = []
    if v in (0, 2):  # drink container with lid and straw clip
        prof = [(0.0, -0.4), (0.22, -0.4), (0.25, -0.36), (0.28, 0.3), (0.26, 0.33)]
        P.append(geo.lathe(prof, mat="plastic_white", sides=18, close_start=False, close_end=False, name="cup"))
        P.append(geo.cyl(0.29, 0.08, (0, 0, 0.36), mat="paint_orange" if v == 0 else "paint_blue", sides=18, bevel=0.015, seg=1, name="lid"))
        P.append(rod((0.1, 0, 0.38), (0.15, 0.05, 0.62), 0.025, "plastic_white", sides=6, name="straw"))
        P.append(geo.box((0.06, 0.05, 0.05), (0.15, 0.05, 0.63), mat="paint_red", bevel=0.01, seg=1, name="clip"))
        P.append(geo.ring(0.282, 0.27, 0.16, (0, 0, -0.05), mat="paint_charcoal", sides=18, name="grip"))
    else:  # mug with handle and a magnetic base
        P.append(geo.lathe([(0.0, -0.3), (0.25, -0.3), (0.27, 0.3), (0.24, 0.3), (0.22, -0.22), (0.0, -0.22)], mat="paint_white",
                           sides=18, close_start=False, close_end=False, name="mug"))
        P.append(geo.sweep([(0.26, 0, 0.18), (0.42, 0, 0.15), (0.43, 0, -0.1), (0.26, 0, -0.15)], 0.04, "paint_white", sides=6, smooth=2, name="handle"))
        P.append(geo.cyl(0.22, 0.05, (0, 0, -0.33), mat="dark_metal", sides=16, bevel=0.01, seg=1, name="magnet"))
        P.append(geo.ring(0.272, 0.26, 0.08, (0, 0, 0.12), mat="paint_orange", sides=18, name="band"))
    ob = finish(P, "cup", seed, wear=0.4)
    if v == 2:  # crushed
        taper_flat(ob, 1, 0.55)
        geo.warp(ob, 0.04, 3.0, seed)
    return ob


@deb("Debris_CrewNotebook", "wire", 3)
def crew_notebook(v, seed):
    rng = random.Random(seed)
    P = []
    cover = ["paint_orange", "paint_blue", "paint_charcoal"][v]
    if v != 2:
        P.append(geo.box((0.6, 0.85, 0.02), (0, 0, -0.04), mat=cover, bevel=0.008, seg=1, name="back"))
        P.append(geo.box((0.57, 0.82, 0.06), (0.0, 0, 0.0), mat="plastic_white", name="pages"))
        front = geo.box((0.6, 0.85, 0.02), (0.3, 0, 0.0), mat=cover, bevel=0.008, seg=1, name="front")
        geo.transform(front, loc=(0, 0, 0))
        geo.transform(front, rot=(0, -60 if v == 0 else -20, 0))
        geo.transform(front, loc=(-0.3, 0, 0.05))
        P.append(front)
        if v == 0:
            sh = geo.box((0.57, 0.82, 0.006), (0.285, 0, 0), mat="plastic_white", name="loose_page")
            geo.transform(sh, rot=(0, -25, 0))
            geo.transform(sh, loc=(-0.3, 0, 0.04))
            P.append(sh)
        for k in range(6):  # spiral binding
            P.append(geo.torus(0.035, 0.008, (-0.31, -0.35 + k * 0.14, 0.0), (90, 0, 0), "steel", sides=8, ring_sides=3, name="coil"))
        P.append(geo.box((0.2, 0.3, 0.004), (0.08, 0.15, 0.032), mat="marking_chevrons", name="label", uv="fit_xy"))
    else:  # clipboard with a sheet and a pen on a tether
        P.append(geo.box((0.62, 0.88, 0.03), mat="paint_charcoal", bevel=0.012, seg=1, name="board"))
        P.append(geo.box((0.55, 0.75, 0.006), (0, -0.04, 0.018), mat="plastic_white", name="sheet"))
        P.append(geo.box((0.3, 0.1, 0.05), (0, 0.38, 0.03), mat="steel", bevel=0.012, seg=1, name="clip"))
        P.append(rod((-0.2, -0.3, 0.05), (0.25, 0.1, 0.06), 0.02, "paint_orange", sides=6, name="pen"))
        P.append(geo.sweep([(0.25, 0.1, 0.06), (0.35, 0.25, 0.1), (0.15, 0.4, 0.05)], 0.008, "rubber", sides=4, smooth=2, name="tether"))
    ob = finish(P, "notebook", seed, warp=(0.012, 3.0))
    return ob


@deb("Debris_CrewPersonal", "wire", 3)
def crew_personal(v, seed):
    P = []
    if v == 0:  # toothbrush-like grooming tool
        handle = [(-0.5, -0.04), (0.1, -0.05), (0.3, -0.035), (0.5, -0.03), (0.5, 0.03), (0.3, 0.035), (0.1, 0.05), (-0.5, 0.04)]
        P.append(geo.prism(handle, 0.05, (0, 0, 0), mat="plastic_white", bevel=0.015, seg=1, name="handle"))
        P.append(geo.box((0.25, 0.05, 0.03), (-0.15, 0, 0.03), mat="paint_blue", bevel=0.01, seg=1, name="grip"))
        P.append(geo.box((0.16, 0.07, 0.08), (0.4, 0, 0.06), mat="fabric_white", bevel=0.01, seg=1, name="bristles"))
        ob = geo.join(P, "personal")
        bend(ob, 12, "X")
        return ob
    if v == 1:  # ID card on a lanyard
        P.append(geo.box((0.55, 0.36, 0.012), mat="plastic_white", bevel=0.004, seg=1, name="card"))
        P.append(geo.box((0.5, 0.08, 0.004), (0, 0.11, 0.007), mat="paint_orange", name="band"))
        P.append(geo.box((0.14, 0.16, 0.004), (-0.15, -0.05, 0.007), mat="paint_charcoal", name="photo"))
        P.append(geo.box((0.08, 0.06, 0.004), (0.15, -0.08, 0.007), mat="gold_foil", name="chip"))
        P.append(geo.box((0.12, 0.08, 0.02), (0, 0.22, 0), mat="paint_charcoal", bevel=0.006, seg=1, name="holder_clip"))
        P.append(geo.sweep([(0, 0.25, 0), (0.1, 0.4, 0.05), (0.3, 0.42, 0.1), (0.45, 0.25, 0.05), (0.38, 0.05, -0.05)], 0.018, "fabric_orange",
                           sides=4, smooth=2, name="lanyard"))
        return finish(P, "personal", 0)
    # pen + flashlight pair
    P.append(geo.lathe([(0.0, -0.45), (0.07, -0.43), (0.08, 0.2), (0.11, 0.25), (0.11, 0.45), (0.0, 0.45)], mat="anodized_blue", sides=12,
                       name="flashlight"))
    P.append(geo.cyl(0.09, 0.01, (0, 0, 0.455), mat="emissive_white", sides=12, name="lens"))
    P.append(geo.ring(0.082, 0.078, 0.2, (0, 0, -0.1), mat="rubber_grip", sides=12, name="grip"))
    P.append(geo.box((0.03, 0.03, 0.06), (0.09, 0, 0.1), mat="paint_orange", name="switch"))
    pen = [rod((0, 0, -0.35), (0, 0, 0.3), 0.03, "paint_charcoal", sides=8), rod((0, 0, 0.3), (0, 0, 0.36), 0.03, "steel", sides=8, r2=0.008),
           geo.box((0.012, 0.03, 0.2), (0.035, 0, 0.15), mat="steel", name="pen_clip")]
    for p in pen:
        geo.transform(p, rot=(0, 25, 0), loc=(0.25, 0.1, 0))
    P += pen
    return finish(P, "personal", 0)


@deb("Debris_CrewWrench", "bolt", 3)
def crew_wrench(v, seed):
    P = []
    if v in (0, 2):  # combination spanner (open end + ring end)
        # one CCW silhouette: handle bottom -> open-jaw head with its notch -> handle top -> ring end
        deg = math.radians
        out = [polar(0.16, deg(a), 0.37, 0) for a in range(-160, -34, 25)]
        out += [polar(0.16, deg(-35), 0.37, 0), (0.48, -0.046), (0.36, -0.046), (0.335, -0.025), (0.33, 0.0), (0.335, 0.025), (0.36, 0.046),
                (0.48, 0.046), polar(0.16, deg(35), 0.37, 0)]
        out += [polar(0.16, deg(a), 0.37, 0) for a in range(60, 161, 25)]
        out += [polar(0.13, deg(a), -0.37, 0) for a in range(20, 341, 32)]
        metal = "chrome" if v == 0 else "steel"
        P.append(geo.outline_plate(out, 0.05, None, (0, 0, 0.025), mat=metal, holes=[circle(0.07, 12, -0.37, 0, a0=0.26)], density=10,
                                   bevel=0.008, name="spanner"))
        P.append(geo.box((0.22, 0.05, 0.006), (0, 0, 0.027), mat="paint_orange", name="size_mark"))
        ob = geo.join(P, "wrench")
        if v == 2:
            bend(ob, 20, "X")
            geo.scorch(ob, (0.3, 0, 0), 0.25, seed)
        return ob
    # adjustable wrench with orange grip
    P.append(geo.box((0.6, 0.1, 0.05), (-0.15, 0, 0), mat="steel", bevel=0.015, seg=1, name="handle"))
    P.append(geo.box((0.4, 0.12, 0.07), (-0.2, 0, 0), mat="rubber_grip", bevel=0.025, seg=1, name="grip"))
    P.append(geo.box((0.06, 0.12, 0.074), (-0.43, 0, 0), mat="paint_orange", bevel=0.02, seg=1))
    P.append(geo.prism([(0.12, -0.08), (0.3, -0.12), (0.45, -0.06), (0.42, 0.0), (0.3, -0.02), (0.22, 0.04), (0.12, 0.08)], 0.06, mat="steel",
                       bevel=0.01, seg=1, name="head"))
    P.append(geo.prism([(0.22, 0.06), (0.3, 0.05), (0.43, 0.1), (0.42, 0.16), (0.24, 0.12)], 0.05, mat="chrome", bevel=0.008, seg=1, name="jaw"))
    P.append(geo.cyl(0.03, 0.06, (0.2, 0.06, 0), (90, 0, 0), "steel", sides=8, name="worm"))
    return geo.join(P, "wrench")


@deb("Debris_CrewScrewdriver", "bolt", 3)
def crew_screwdriver(v, seed):
    P = []
    hmat = ["paint_orange", "paint_yellow", "paint_charcoal"][v]
    handle = geo.lathe([(0.0, -0.5), (0.08, -0.49), (0.1, -0.4), (0.1, -0.15), (0.075, -0.08), (0.05, -0.05), (0.0, -0.05)], mat=hmat, sides=8,
                       name="handle")
    P.append(handle)
    P.append(geo.ring(0.102, 0.09, 0.14, (0, 0, -0.28), mat="rubber_grip", sides=8, name="grip"))
    L = 0.5 if v != 2 else 0.25
    P.append(geo.cyl(0.028, L, (0, 0, -0.05 + L / 2), mat="chrome", sides=8, name="shaft"))
    tip_z = -0.05 + L
    if v == 0:  # flat blade
        P.append(geo.box((0.07, 0.012, 0.06), (0, 0, tip_z + 0.025), mat="dark_metal", name="tip"))
    elif v == 1:  # cross tip
        P.append(geo.cyl(0.028, 0.06, (0, 0, tip_z + 0.03), mat="dark_metal", sides=4, r2=0.004, name="tip"))
    else:  # snapped shaft
        P.append(geo.cyl(0.029, 0.02, (0, 0, tip_z), (15, 0, 0), "burnt_metal", sides=8, name="snap"))
    ob = finish(P, "screwdriver", seed)
    geo.transform(ob, rot=(0, 90, 0))  # lying along X (long thin tools frame better in the previews)
    if v == 1:
        bend(ob, 12, "X")
    return ob


@deb("Debris_CrewStorageBox", "tank", 3)
def crew_storage_box(v, seed):
    rng = random.Random(seed)
    P = []
    if v in (0, 1):  # hard-shell container, lid closed (v0) or torn open (v1)
        body = geo.box((0.9, 0.6, 0.45), (0, 0, -0.05), mat="paint_white_worn", bevel=0.035, seg=1, name="body")
        if v == 1:
            geo.boolean_cut(body, geo.box((0.82, 0.52, 0.45), (0, 0, 0.1), mat="dark_metal", name="cavity"))
        P.append(body)
        P.append(geo.outline_plate(geo.rounded_rect(0.94, 0.64, 0.04, 2), 0.05, None, (0, 0, 0.195), mat="paint_charcoal",
                                   holes=[geo.rounded_rect(0.82, 0.52, 0.02, 1)], density=10, bevel=0.01, name="rim"))
        lid = geo.box((0.92, 0.62, 0.1), (0, 0.0, 0.05), mat="paint_orange", bevel=0.03, seg=1, name="lid")
        if v == 1:
            geo.transform(lid, loc=(0, -0.31, 0.0))
            geo.transform(lid, rot=(-115, 0, 0))
            geo.transform(lid, loc=(0, 0.31, 0.2))
            P.append(geo.box((0.4, 0.3, 0.12), (0.1, 0.0, 0.0), (0, 0, 20), "silver_foil", bevel=0.03, seg=1, name="ration"))
        else:
            geo.transform(lid, loc=(0, 0, 0.2))
        P.append(lid)
        for x in (-0.3, 0.3):
            P.append(geo.box((0.1, 0.04, 0.14), (x, -0.32, 0.12), mat="steel", bevel=0.012, seg=1, name="latch"))
        P.append(geo.sweep([(-0.15, 0, 0), (-0.12, 0, 0.06), (0.12, 0, 0.06), (0.15, 0, 0)], 0.02, "rubber", sides=6, smooth=2, name="handle"))
        geo.transform(P[-1], rot=(0, 90, 0), loc=(0.47, 0, 0.0))
        P.append(geo.box((0.35, 0.004, 0.12), (-0.15, -0.301, -0.05), mat="marking_chevrons", uv="fit_xz"))
        P.append(led((0.3, -0.303, -0.12), (90, 0, 0), r=0.018))
    else:  # soft cargo bag with straps
        bag = geo.box((0.9, 0.55, 0.5), mat="fabric_white", bevel=0.09, seg=2, name="bag")
        P.append(bag)
        for x in (-0.22, 0.22):
            P.append(geo.box((0.07, 0.6, 0.55), (x, 0, 0), mat="fabric_orange", bevel=0.02, seg=1, name="strap"))
        P.append(geo.box((0.4, 0.004, 0.18), (0, -0.28, 0.05), mat="marking_chevrons", uv="fit_xz"))
        P.append(geo.box((0.3, 0.03, 0.03), (0, 0, 0.27), mat="steel", name="zip"))
        for x in (-0.22, 0.22):
            P.append(geo.box((0.11, 0.05, 0.08), (x, -0.31, -0.05), mat="steel", bevel=0.012, seg=1, name="buckle"))
        P.append(geo.sweep([(-0.2, 0, 0.25), (-0.12, 0, 0.36), (0.12, 0, 0.36), (0.2, 0, 0.25)], 0.025, "fabric_orange", sides=6, smooth=2,
                           name="handle"))
    ob = finish(P, "storage", seed, wear=0.5 if v != 2 else 0.0, warp=(0.03, 2.0) if v == 2 else None)
    if v == 0:
        geo.dent(ob, (0.4, -0.25, 0.1), 0.3, 0.07, seed)
        geo.scorch(ob, (-0.4, 0.3, 0.2), 0.35, seed)
    return ob


# =====================================================================================
# SPACE HARDWARE -> tank
# =====================================================================================

@deb("Debris_HwFilter", "tank", 3)
def hw_filter(v, seed):
    P = []
    if v in (0, 1):  # canister, v1 cut open to show the pleated element
        can = shell([(0.3, -0.45), (0.33, -0.4), (0.33, 0.38), (0.28, 0.45)], 0.02, "paint_white_worn" if v == 0 else "aluminum", sides=22)
        if v == 1:
            tear(can, seed, 0.0, 0.14, 1.2, keep_top=True, plane_rot=(0, 90, 0))
        P.append(can)
        pleat = []
        for k in range(36):
            a = 2 * math.pi * k / 36
            pleat.append(polar(0.3 if k % 2 else 0.24, a))
        P.append(geo.prism(pleat, 0.78, (0, 0, -0.02), mat="fabric_white", name="pleats"))
        P.append(geo.cyl(0.34, 0.08, (0, 0, 0.45), mat="paint_charcoal", sides=22, bevel=0.015, seg=1, name="cap"))
        P.append(geo.cyl(0.1, 0.12, (0, 0, 0.53), mat="steel", sides=12, bevel=0.01, seg=1, name="port"))
        P.append(geo.ring(0.335, 0.33, 0.08, (0, 0, 0.1), mat="paint_orange", sides=22, name="band"))
        P.append(geo.cyl(0.32, 0.05, (0, 0, -0.47), mat="paint_charcoal", sides=22, bevel=0.012, seg=1, name="base"))
    else:  # flat cartridge filter with handle
        P.append(geo.box((0.9, 0.6, 0.18), mat="paint_charcoal", bevel=0.025, seg=1, name="frame"))
        P.append(geo.box((0.8, 0.5, 0.004), (0, 0, 0.091), mat="vent_grille", name="mesh", uv="fit_xy"))
        P.append(geo.box((0.8, 0.5, 0.004), (0, 0, -0.091), mat="vent_grille", name="mesh2", uv="fit_xy"))
        P.append(geo.sweep([(-0.15, -0.3, 0), (-0.12, -0.4, 0), (0.12, -0.4, 0), (0.15, -0.3, 0)], 0.025, "paint_orange", sides=6, smooth=2))
        P.append(geo.box((0.25, 0.004, 0.1), (0.25, -0.301, 0), mat="hazard_stripes", uv="fit_xz"))
        P.append(geo.outline_plate(geo.rounded_rect(0.9, 0.6, 0.05, 2), 0.03, None, (0, 0, 0.11), mat="rubber_seal",
                                   holes=[geo.rounded_rect(0.8, 0.5, 0.03, 1)], density=10, name="gasket"))
        for x, y in ((-0.4, -0.25), (0.4, -0.25), (0.4, 0.25), (-0.4, 0.25)):
            P.append(C.bolt_head((x, y, 0.1), r=0.025))
    ob = finish(P, "filter", seed, wear=0.4)
    geo.dent(ob, (0.3, -0.15, 0.1), 0.3, 0.05, seed)
    return ob


@deb("Debris_HwSensorHead", "tank", 3)
def hw_sensor_head(v, seed):
    P = []
    if v == 0:  # star tracker: box, conical baffle, lens
        P.append(geo.box((0.4, 0.4, 0.35), (0, 0, -0.3), mat="paint_white_worn", bevel=0.03, seg=1, name="body"))
        baffle = shell([(0.13, -0.12), (0.22, 0.2), (0.3, 0.5)], 0.015, "paint_charcoal", sides=20)
        P.append(baffle)
        for z, r in ((0.1, 0.19), (0.3, 0.25)):
            P.append(geo.ring(r, r - 0.04, 0.012, (0, 0, z), mat="dark_metal", sides=20, name="vane"))
        P.append(geo.cyl(0.12, 0.02, (0, 0, -0.12), mat="glass_dark", sides=16, name="lens"))
        P.append(geo.box((0.42, 0.42, 0.04), (0, 0, -0.1), mat="gold_foil", bevel=0.01, seg=1, name="mli"))
        P.append(geo.box((0.12, 0.1, 0.1), (0.25, 0, -0.35), mat="dark_metal", bevel=0.01, seg=1, name="conn"))
    elif v == 1:  # sun sensor: flat head with quadrant cells on a bracket
        P.append(geo.cyl(0.35, 0.1, (0, 0, 0.1), mat="aluminum", sides=20, bevel=0.015, seg=1, name="head"))
        for k in range(4):
            a = math.pi / 4 + k * math.pi / 2
            P.append(geo.box((0.16, 0.16, 0.01), (math.cos(a) * 0.14, math.sin(a) * 0.14, 0.155), (0, 0, 45), "solar_cell", name="cell", uv="fit_xy"))
        P.append(geo.box((0.06, 0.06, 0.012), (0, 0, 0.158), mat="emissive_cyan", name="aperture"))
        P.append(plank((0, 0, 0.05), (0, -0.2, -0.45), 0.18, 0.06, "paint_charcoal", normal=(0, 1, 0), bevel=0.01))
        P.append(geo.box((0.3, 0.2, 0.06), (0, -0.25, -0.5), mat="paint_charcoal", bevel=0.012, seg=1, name="foot"))
        P += C.cable([(0.1, 0.0, 0.05), (0.2, -0.1, -0.2), (0.3, -0.25, -0.45)], 0.02, "rubber", plug=False)
    else:  # sensor pod with dome window, torn off its mount
        P.append(geo.cyl(0.3, 0.45, (0, 0, -0.1), mat="paint_white", sides=20, bevel=0.03, seg=1, name="pod"))
        P.append(geo.lathe([(0.0, 0.36), (0.12, 0.33), (0.2, 0.24), (0.24, 0.12)], mat="glass_dark", sides=20, close_start=False,
                           close_end=False, name="dome"))
        P.append(geo.ring(0.27, 0.22, 0.06, (0, 0, 0.12), mat="paint_charcoal", sides=20, name="dome_ring"))
        P.append(geo.cyl(0.18, 0.12, (0, 0, -0.38), mat="burnt_metal", sides=14, name="mount_stub"))
        P.append(geo.ring(0.302, 0.29, 0.06, (0, 0, -0.05), mat="paint_orange", sides=20, name="band"))
    ob = finish(P, "sensor", seed, wear=0.4)
    geo.scorch(ob, (0.25, 0.2, -0.2), 0.3, seed)
    return ob


@deb("Debris_HwAntennaDish", "tank", 3)
def hw_antenna_dish(v, seed):
    rng = random.Random(seed)
    P = []
    if v in (0, 1):  # dish fragment (solid shell, torn), ribs on the back, feed stub
        prof = [(0.5 * i / 8, 0.22 * (i / 8) ** 2) for i in range(9)]
        d = shell(prof, 0.025, "paint_white", sides=24, arc=360 if v == 0 else 200)
        paint_by_normal(d, "aluminum", (0, 0, -1), 0.3)
        tear(d, seed, -0.22 if v == 0 else -0.05, 0.16, 1.5, keep_top=True, plane_rot=(0, 90, 0))
        P.append(d)
        for k in range(3):
            a = 2 * math.pi * k / 3 + 0.3
            P.append(rod((0, 0, 0.0), (math.cos(a) * 0.42, math.sin(a) * 0.42, 0.1), 0.02, "aluminum", sides=6))
        P.append(geo.cyl(0.06, 0.2, (0, 0, -0.05), mat="dark_metal", sides=12, bevel=0.01, seg=1, name="hub"))
        if v == 0:
            P.append(rod((0, 0, 0.0), (0.05, 0.0, 0.35), 0.015, "aluminum", sides=6))
            P.append(geo.cyl(0.045, 0.08, (0.05, 0.0, 0.38), mat="paint_orange", sides=10, bevel=0.008, seg=1, name="feed"))
    else:  # helical antenna on a ground plane
        P.append(geo.cyl(0.35, 0.04, (0, 0, -0.45), mat="aluminum", sides=20, bevel=0.01, seg=1, name="ground"))
        P.append(geo.sweep(helix(0.13, -0.4, 0.45, 6, per=10), 0.018, "copper", sides=5, smooth=0, name="helix"))
        P.append(geo.cyl(0.03, 0.9, (0, 0, 0.0), mat="plastic_white", sides=8, name="core"))
        P.append(geo.cyl(0.08, 0.1, (0, 0, -0.52), mat="dark_metal", sides=10, name="conn"))
    ob = finish(P, "dish", seed)
    if v != 2:
        geo.scorch(ob, (0.3, -0.2, 0.15), 0.3, seed)
    else:
        bend(ob, 20, "Z")
    return ob


@deb("Debris_HwGyroHousing", "tank", 3)
def hw_gyro_housing(v, seed):
    P = []
    if v in (0, 1):  # hemispherical housing on a bolted flange; v1 dome cracked open
        prof = [(0.38 * math.cos(math.pi / 2 * (1 - i / 7)), 0.38 * math.sin(math.pi / 2 * (1 - i / 7))) for i in range(8)]
        dome = shell(prof, 0.025, "paint_white" if v == 0 else "paint_white_worn", sides=20)
        if v == 1:
            tear(dome, seed, -0.08, 0.12, 1.2, keep_top=True, plane_rot=(0, 90, 0))
            P.append(geo.cyl(0.25, 0.08, (0, 0, 0.1), (90, 0, 0), "chrome", sides=20, bevel=0.01, seg=1, name="rotor"))
            P.append(geo.ring(0.3, 0.27, 0.05, (0, 0, 0.1), (90, 0, 0), "dark_metal", sides=20, name="gimbal"))
        P.append(dome)
        P.append(geo.cyl(0.48, 0.06, (0, 0, -0.03), mat="paint_charcoal", sides=20, bevel=0.012, seg=1, name="flange"))
        for k in range(6):
            a = 2 * math.pi * k / 6
            P.append(C.bolt_head((math.cos(a) * 0.43, math.sin(a) * 0.43, 0.01), r=0.025))
        P.append(geo.box((0.14, 0.12, 0.12), (0.0, -0.45, -0.1), mat="dark_metal", bevel=0.015, seg=1, name="conn"))
        P.append(geo.cyl(0.4, 0.12, (0, 0, -0.12), mat="gold_foil", sides=20, name="mli_skirt"))
        P.append(led((0.3, -0.28, 0.08), (40, 0, 0), r=0.02))
    else:  # gimbal ring assembly
        P.append(geo.ring(0.48, 0.4, 0.1, (0, 0, 0), (90, 0, 0), "aluminum", sides=24, bevel=0.012, seg=1, name="outer"))
        P.append(geo.ring(0.36, 0.3, 0.08, (0, 0, 0), (90, 0, 30), "anodized_orange", sides=24, bevel=0.01, seg=1, name="inner"))
        P.append(geo.cyl(0.2, 0.18, (0, 0, 0), mat="dark_metal", sides=18, bevel=0.015, seg=1, name="rotor"))
        P.append(geo.cyl(0.03, 0.96, (0, 0, 0), (0, 90, 0), "chrome", sides=8, name="axis"))
        for x in (-0.46, 0.46):
            P.append(geo.cyl(0.06, 0.08, (x, 0, 0), (0, 90, 0), "steel", sides=10, name="bearing"))
    ob = finish(P, "gyro", seed, wear=0.4)
    if v == 0:
        geo.dent(ob, (0.2, 0.15, 0.3), 0.25, 0.06, seed)
    geo.scorch(ob, (-0.3, 0.2, 0.1), 0.3, seed)
    return ob


@deb("Debris_HwCameraTube", "tank", 3)
def hw_camera_tube(v, seed):
    P = []
    L = [0.9, 0.7, 0.9][v]
    P.append(shell([(0.22, -L / 2), (0.22, L / 2)], 0.02, "paint_charcoal" if v != 1 else "paint_white_worn", sides=20, name="tube"))
    for z in (-L / 2 + 0.05, -0.05, L / 2 - 0.04):
        P.append(geo.ring(0.245, 0.215, 0.06, (0, 0, z), mat="dark_metal", sides=20, name="band"))
    P.append(geo.cyl(0.2, 0.03, (0, 0, L / 2 - 0.12), mat="glass_dark", sides=20, name="lens"))
    P.append(geo.cyl(0.21, 0.1, (0, 0, -L / 2 + 0.02), mat="dark_metal", sides=20, bevel=0.012, seg=1, name="back"))
    P.append(geo.box((0.3, 0.22, 0.2), (0, 0, -L / 2 - 0.08), mat="paint_white" if v != 1 else "gold_foil", bevel=0.025, seg=1, name="sensor_box"))
    P.append(geo.ring(0.225, 0.222, 0.1, (0, 0, 0.15), mat="paint_orange", sides=20, name="stripe"))
    if v == 2:  # sunshade hood, cracked lens
        hood = shell([(0.23, L / 2), (0.3, L / 2 + 0.25)], 0.012, "paint_charcoal", sides=20, arc=230)
        P.append(hood)
    P.append(led((0.16, 0.0, -L / 2 - 0.08), (0, 90, 0), r=0.02))
    ob = finish(P, "camera", seed, wear=0.3)
    if v == 1:
        geo.dent(ob, (0.2, 0.0, 0.1), 0.25, 0.06, seed)
    geo.scorch(ob, (-0.2, 0.15, -0.2), 0.3, seed)
    geo.transform(ob, rot=(0, 90, 0))
    return ob


@deb("Debris_HwOxygenBottle", "tank", 3)
def hw_oxygen_bottle(v, seed):
    P = []
    mat = ["paint_white", "paint_blue", "paint_yellow"][v]
    prof = [(0.0, -0.45), (0.17, -0.45), (0.21, -0.4), (0.21, 0.28)] + \
           [(0.21 * math.cos(math.pi / 2 * i / 4), 0.28 + 0.14 * math.sin(math.pi / 2 * i / 4)) for i in range(1, 4)] + [(0.04, 0.43)]
    P.append(geo.lathe(prof, mat=mat, sides=20, close_start=False, close_end=False, name="bottle"))
    P.append(geo.ring(0.215, 0.2, 0.1, (0, 0, 0.1), mat="hazard_stripes" if v != 2 else "paint_charcoal", sides=20, name="band"))
    P.append(geo.cyl(0.05, 0.1, (0, 0, 0.47), mat="steel", sides=10, name="neck"))
    P.append(geo.box((0.14, 0.1, 0.1), (0, 0, 0.56), mat="chrome", bevel=0.015, seg=1, name="valve"))
    P.append(geo.cyl(0.07, 0.04, (0, 0, 0.64), mat="paint_charcoal" if v else "paint_orange", sides=12, bevel=0.01, seg=1, name="knob"))
    P.append(geo.cyl(0.03, 0.12, (0.1, 0, 0.56), (0, 90, 0), "steel", sides=8, name="outlet"))
    if v == 0:  # pressure gauge
        P.append(geo.cyl(0.06, 0.03, (0, -0.07, 0.6), (90, 0, 0), "steel", sides=12, name="gauge"))
        P.append(geo.cyl(0.05, 0.01, (0, -0.088, 0.6), (90, 0, 0), "screen_cyan", sides=12, name="gauge_face"))
    if v == 1:  # twin-bottle strap
        P.append(geo.lathe(prof, (0.44, 0, 0), mat=mat, sides=20, close_start=False, close_end=False, name="bottle2"))
        P.append(geo.cyl(0.06, 0.06, (0.44, 0, 0.45), mat="burnt_metal", sides=10, name="sheared_valve"))
        for z in (-0.25, 0.15):
            P.append(geo.box((0.9, 0.46, 0.06), (0.22, 0, z), mat="paint_charcoal", bevel=0.02, seg=1, name="strap"))
    ob = finish(P, "o2", seed, wear=0.5)
    geo.dent(ob, (0.2, -0.1, -0.1), 0.22, 0.05, seed)
    geo.scorch(ob, (-0.2, 0.15, -0.3), 0.3, seed)
    return ob


@deb("Debris_HwNozzle", "tank", 3)
def hw_nozzle(v, seed):
    P = []
    if v == 0:  # small RCS thruster with valve block
        P += C.nozzle((0, 0, 0.1), (0, 0, -1), 0.08, 0.28, 0.55, mat="titanium", sides=20)
        P.append(geo.box((0.3, 0.3, 0.2), (0, 0, 0.22), mat="dark_metal", bevel=0.03, seg=1, name="valve_block"))
        P.append(geo.cyl(0.1, 0.18, (0, 0, 0.4), mat="paint_charcoal", sides=12, bevel=0.012, seg=1, name="solenoid"))
        P += C.cable([(0.1, 0.0, 0.45), (0.25, 0.1, 0.5), (0.35, 0.2, 0.35)], 0.02, "rubber", plug=False)
        P.append(geo.sweep([(-0.15, 0, 0.25), (-0.3, 0, 0.3), (-0.4, 0.1, 0.45)], 0.025, "steel", sides=6, smooth=2, name="feed"))
    elif v == 1:  # torn bell section of a bigger engine (solid shell)
        prof = [(0.12, 0.45), (0.16, 0.3), (0.28, 0.0), (0.4, -0.3), (0.46, -0.45)]
        bell = shell(prof, 0.025, "burnt_metal", sides=24, arc=230)
        tear(bell, seed, -0.25, 0.15, 1.3, keep_top=True)
        P.append(bell)
        for k in range(6):
            a = math.radians(10 + k * 38)
            P.append(geo.sweep([(math.cos(a) * 0.13, math.sin(a) * 0.13, 0.43), (math.cos(a) * 0.29, math.sin(a) * 0.29, -0.02)], 0.012,
                               "copper", sides=4, smooth=0))
        P.append(geo.cyl(0.17, 0.08, (0, 0, 0.47), mat="titanium", sides=20, bevel=0.01, seg=1, name="throat_ring"))
    else:  # quad RCS cluster block, one nozzle sheared
        P.append(geo.box((0.45, 0.45, 0.3), mat="paint_white_worn", bevel=0.04, seg=1, name="block"))
        dirs = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, 0, -1)]
        for k, d in enumerate(dirs):
            dv = Vector(d)
            base = dv * 0.22 if d[2] == 0 else Vector((0, 0, -0.15))
            if k == 1:
                P.append(geo.cyl(0.07, 0.04, base + dv * 0.02, C.rot_to(dv), "burnt_metal", sides=10, name="sheared"))
                continue
            P += C.nozzle(base, d, 0.04, 0.12, 0.22, mat="titanium", sides=14)
        P.append(geo.box((0.46, 0.46, 0.04), (0, 0, 0.12), mat="gold_foil", bevel=0.01, seg=1, name="mli"))
    ob = finish(P, "nozzle", seed)
    geo.scorch(ob, (0, 0, -0.4), 0.5, seed)
    return ob


@deb("Debris_HwReactionWheel", "tank", 3)
def hw_reaction_wheel(v, seed):
    P = []
    if v in (0, 1):  # housing; v1 cover torn off, flywheel visible
        # v1: a third of the housing is ripped away (partial lathe with a real wall) so the flywheel shows
        can = shell([(0.0, 0.2), (0.4, 0.2), (0.46, 0.14), (0.46, -0.14), (0.4, -0.2)], 0.025, "paint_charcoal" if v == 0 else "anodized_blue",
                    sides=24 if v == 0 else 17, arc=360 if v == 0 else 250, arc_start=0 if v == 0 else 200)
        if v == 1:
            geo.set_material_where(can, "burnt_metal", lambda c: abs(math.atan2(c.y, c.x) - math.radians(200 - 360)) < 0.12
                                   or abs(math.atan2(c.y, c.x) - math.radians(90)) < 0.12)
        if v == 1:
            P.append(geo.ring(0.38, 0.28, 0.12, (0, 0, 0.02), mat="chrome", sides=24, bevel=0.01, seg=1, name="flywheel"))
            P.append(geo.cyl(0.1, 0.16, (0, 0, 0.02), mat="steel", sides=14, bevel=0.01, seg=1, name="hub"))
            for k in range(4):
                a = math.pi / 4 + k * math.pi / 2
                P.append(plank((math.cos(a) * 0.1, math.sin(a) * 0.1, 0.02), (math.cos(a) * 0.29, math.sin(a) * 0.29, 0.02), 0.05, 0.04, "steel"))
        P.append(can)
        P.append(geo.cyl(0.42, 0.05, (0, 0, -0.22), mat="dark_metal", sides=24, bevel=0.01, seg=1, name="base"))
        for k in range(4):
            a = math.pi / 4 + k * math.pi / 2
            P.append(geo.box((0.12, 0.1, 0.04), (math.cos(a) * 0.48, math.sin(a) * 0.48, -0.22), (0, 0, math.degrees(a)), "dark_metal", bevel=0.01, seg=1))
        P.append(geo.box((0.12, 0.1, 0.1), (0.0, -0.48, -0.12), mat="plastic_dark", bevel=0.012, seg=1, name="conn"))
        P.append(geo.cyl(0.15, 0.006, (0, 0, 0.205), mat="marking_chevrons", sides=16, name="label"))
    else:  # loose flywheel disc with a broken shaft
        P.append(geo.lathe([(0.1, -0.06), (0.48, -0.06), (0.5, -0.03), (0.5, 0.03), (0.48, 0.06), (0.1, 0.06), (0.1, -0.06)], mat="chrome", sides=24,
                           close_start=False, close_end=False, name="disc"))
        P.append(geo.cyl(0.12, 0.3, (0, 0, 0), mat="steel", sides=14, bevel=0.01, seg=1, name="hub"))
        P.append(geo.cyl(0.05, 0.4, (0, 0, 0.3), mat="steel", sides=10, name="shaft"))
        P.append(geo.cyl(0.051, 0.03, (0, 0, 0.5), (14, 0, 0), "burnt_metal", sides=10, name="break"))
        for k in range(6):
            a = 2 * math.pi * k / 6
            P.append(geo.cyl(0.035, 0.13, (math.cos(a) * 0.3, math.sin(a) * 0.3, 0), mat="dark_metal", sides=8, name="balance"))
    ob = finish(P, "rwheel", seed)
    geo.scorch(ob, (0.35, 0.2, 0.15), 0.3, seed)
    return ob


@deb("Debris_HwPropTank", "tank", 3)
def hw_prop_tank(v, seed):
    P = []
    prof = [(0.45 * math.cos(math.pi / 2 * (1 - i / 7)), 0.45 * math.sin(math.pi / 2 * (1 - i / 7))) for i in range(8)]
    if v == 0:  # half sphere torn at the girth weld, tabs
        dome = shell(prof, 0.02, "titanium", sides=24)
        tear(dome, seed, -0.22, 0.14, 1.2, keep_top=True, plane_rot=(0, 90, 0))
        P.append(dome)
        P.append(geo.ring(0.47, 0.43, 0.05, (0, 0, 0.01), mat="dark_metal", sides=24, name="girth"))
        P.append(geo.cyl(0.07, 0.1, (0, 0, 0.47), mat="steel", sides=12, bevel=0.01, seg=1, name="port"))
    else:  # complete small sphere with mounting tabs (v2 with gold MLI)
        P.append(geo.sphere(0.42, mat="gold_foil" if v == 2 else "titanium", seg_u=20, seg_v=10, name="sphere"))
        P.append(geo.ring(0.43, 0.4, 0.05, mat="dark_metal", sides=20, name="girth"))
        for k in range(4):
            a = 2 * math.pi * k / 4
            P.append(geo.box((0.14, 0.06, 0.04), (math.cos(a) * 0.48, math.sin(a) * 0.48, 0), (0, 0, math.degrees(a)), "dark_metal", bevel=0.01, seg=1, name="tab"))
        P.append(geo.cyl(0.06, 0.12, (0, 0, 0.45), mat="steel", sides=12, bevel=0.01, seg=1, name="port"))
        P += C.cable([(0, 0, 0.5), (0.1, 0.05, 0.58), (0.3, 0.1, 0.55)], 0.025, "steel", plug=False)
    ob = finish(P, "proptank", seed)
    geo.dent(ob, (0.3, -0.2, 0.15), 0.25, 0.06, seed)
    geo.scorch(ob, (-0.3, 0.2, 0.1), 0.35, seed)
    return ob
