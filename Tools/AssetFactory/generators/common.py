"""Reusable sub-assemblies: fasteners, rails, nozzles, antennas, greebles. All sizes in metres."""
import math
import random

from mathutils import Vector

from core import geo


def bolt_head(loc, normal_rot=(0, 0, 0), r=0.012, mat="steel"):
    return geo.cyl(r, r * 0.8, loc, normal_rot, mat, sides=6, bevel=r * 0.15, seg=1, name="bolt")


def bolt_row(start, end, count, r=0.01, rot=(0, 0, 0), mat="steel"):
    s, e = Vector(start), Vector(end)
    return [bolt_head(s.lerp(e, (i + 0.5) / count), rot, r, mat) for i in range(count)]


def handrail(p0, p1, standoff=0.06, r=0.012, mat="paint_yellow", up=(0, 0, 1)):
    """U-shaped grab rail between two points, standing off along `up`."""
    a, b, u = Vector(p0), Vector(p1), Vector(up).normalized()
    pts = [a, a + u * standoff, a.lerp(b, 0.15) + u * standoff, b.lerp(a, 0.15) + u * standoff, b + u * standoff, b]
    rail = geo.sweep(pts, r, mat, sides=8, smooth=2)
    feet = [geo.cyl(r * 1.8, r * 1.2, p, _rot_to(u), "dark_metal", sides=10, name="rail_foot") for p in (a, b)]
    return [rail] + feet


def _rot_to(direction):
    """Euler (degrees) that turns local +Z to `direction`."""
    q = Vector((0, 0, 1)).rotation_difference(Vector(direction).normalized())
    e = q.to_euler()
    return (math.degrees(e.x), math.degrees(e.y), math.degrees(e.z))


rot_to = _rot_to


def nozzle(loc, direction=(0, 0, -1), throat=0.05, exit_r=0.14, length=0.22, mat="burnt_metal", sides=24, inner="burnt_metal"):
    """Bell nozzle pointing along direction (outer shell + inner shell so the mouth is not see-through)."""
    prof = [(throat * 0.9, 0.0), (throat, -0.02), (throat * 1.25, -length * 0.25), (exit_r * 0.8, -length * 0.7), (exit_r, -length)]
    rot = _rot_to(-Vector(direction))
    outer = geo.lathe(prof, loc, rot, mat, sides, "nozzle", close_start=False, close_end=False)
    inner_prof = [(r * 0.94, z) for r, z in prof]
    inn = geo.lathe(inner_prof, loc, rot, inner, sides, "nozzle_in", close_start=False, close_end=False, flip=True)
    lip = geo.torus(exit_r * 0.97, 0.006, Vector(loc) + Vector(direction).normalized() * length, rot, mat, sides, 6, name="lip")
    return [outer, inn, lip]


def antenna_rod(base, direction, length, r=0.008, mat="aluminum", tip="emissive_red"):
    d = Vector(direction).normalized()
    rod = geo.cyl(r, length, Vector(base) + d * length * 0.5, _rot_to(d), mat, sides=8, name="rod")
    knob = geo.sphere(r * 2.2, Vector(base) + d * length, mat=tip, seg_u=10, seg_v=6, name="rod_tip")
    foot = geo.cyl(r * 2.5, r * 3, base, _rot_to(d), "dark_metal", sides=10, name="rod_foot")
    return [rod, knob, foot]


def dish(loc, direction, radius=0.4, depth=0.12, mat="paint_white", back="aluminum", sides=32):
    """Parabolic antenna dish with a rim, back strut and a feed horn on 3 struts."""
    d = Vector(direction).normalized()
    rot = _rot_to(d)
    prof = [(radius * i / 8, depth * (i / 8) ** 2) for i in range(9)]
    front = geo.lathe(prof, loc, rot, mat, sides, "dish", close_start=False, close_end=False, flip=True)
    backp = [(r, z - 0.012) for r, z in prof]
    rear = geo.lathe(backp, loc, rot, back, sides, "dish_back", close_start=False, close_end=False)
    rim = geo.torus(radius, 0.012, Vector(loc) + d * depth, rot, back, sides, 6, name="dish_rim")
    focus = Vector(loc) + d * (depth + radius * 0.55)
    parts = [front, rear, rim]
    parts.append(geo.cyl(0.03, 0.06, focus, rot, "dark_metal", sides=12, name="feed"))
    for k in range(3):
        a = 2 * math.pi * k / 3
        side = d.orthogonal().normalized()
        side2 = d.cross(side)
        p = Vector(loc) + d * depth + (side * math.cos(a) + side2 * math.sin(a)) * radius * 0.92
        parts.append(geo.sweep([p, focus], 0.006, "aluminum", sides=6, smooth=0))
    return parts


def greeble_box(loc, size, rot=(0, 0, 0), mat="dark_metal", seed=0):
    """Small equipment box with a lid line and two bolts."""
    rng = random.Random(seed)
    parts = [geo.box(size, loc, rot, mat, bevel=min(size) * 0.18, seg=2, name="greeble")]
    if min(size) > 0.04 and rng.random() < 0.7:
        top = Vector(loc) + Vector((0, 0, size[2] * 0.5))
        parts.append(geo.box((size[0] * 0.7, size[1] * 0.7, 0.006), top, rot, "led_strip" if rng.random() < 0.3 else "plastic_dark", name="lid"))
    return parts


def cable(points, r=0.012, mat="rubber", plug=True, plug_mat="plastic_dark"):
    parts = [geo.sweep(points, r, mat, sides=8, smooth=4)]
    if plug:
        p, q = Vector(points[-1]), Vector(points[-2])
        d = (p - q).normalized()
        parts.append(geo.cyl(r * 2.0, r * 5, p + d * r * 2, _rot_to(d), plug_mat, sides=10, bevel=r * 0.4, seg=1, name="plug"))
        parts.append(geo.cyl(r * 1.1, r * 2.5, p + d * r * 5.5, _rot_to(d), "copper", sides=8, name="pin"))
    return parts


def strut(p0, p1, r=0.015, mat="aluminum", sides=8):
    return geo.sweep([p0, p1], r, mat, sides=sides, smooth=0)


# ------------------------------------------------------------------ hand-tool kit (A4 tool rework)

def lathe_y(profile, z=0.0, mat="paint_white", name="lathe_y", sides=32, **kw):
    """Lathe whose axis is +Y (tool forward) at height z: profile = [(radius, y), ...]."""
    return geo.lathe(profile, (0, 0, z), (-90, 0, 0), mat, sides, name, **kw)


def ring_y(y, z, r_out, r_in, depth, mat, sides=32, name="ring_y", **kw):
    """Washer / band around the +Y axis at (y, z)."""
    return geo.ring(r_out, r_in, depth, (0, y, z), (-90, 0, 0), mat, sides=sides, name=name, **kw)


def torus_y(y, z, R, r, mat, sides=32, ring_sides=8, name="torus_y"):
    return geo.torus(R, r, (0, y, z), (-90, 0, 0), mat, sides=sides, ring_sides=ring_sides, name=name)


def pistol_grip(height=0.13, width=0.042, depth=0.06, tilt=-14.0, center=(0.0, 0.0, -0.005), mat="rubber_grip",
                top_mat="paint_charcoal", grooves=3, sides=28, name="grip"):
    """
    Ergonomic pistol grip: superellipse sections along the grip axis, finger grooves on the front (+Y),
    palm swell on the back, a frame-coloured top band. Same envelope as a bevelled box of
    (width, depth, height) rotated by `tilt` about X around `center` (the tool convention).
    """
    import bmesh
    rings = []
    steps = 22
    n = 3.2
    for i in range(steps + 1):
        t = i / steps
        z = -height / 2 + height * t
        taper = 1.0 - 0.10 * (1 - t)  # slightly slimmer at the bottom
        front = depth / 2
        if 0.12 < t < 0.82:
            g = (t - 0.12) / 0.70 * grooves
            front -= 0.0032 * (0.5 + 0.5 * math.cos(2 * math.pi * g))
        back = depth / 2 + 0.003 * math.sin(math.pi * min(1.0, t * 1.3))
        end = 1.0 if 0.06 < t < 0.94 else (0.82 + 0.18 * math.sin(math.pi * min(t, 1 - t) / 0.12))
        ring = []
        for j in range(sides):
            a = 2 * math.pi * j / sides
            c, s = math.cos(a), math.sin(a)
            x = math.copysign(abs(c) ** (2 / n), c) * width / 2 * taper * end
            y = math.copysign(abs(s) ** (2 / n), s) * (front if s > 0 else back) * taper * end
            ring.append((x, y, z))
        rings.append(ring)
    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    for i in range(steps):
        for j in range(sides):
            bm.faces.new((vr[i][j], vr[i][(j + 1) % sides], vr[i + 1][(j + 1) % sides], vr[i + 1][j]))
    bm.faces.new(list(reversed(vr[0])))
    bm.faces.new(vr[-1])
    bm.transform(geo.xform(center, (tilt, 0, 0)))
    ob = geo._finish_bm(name, bm, mat, "box")
    ob = geo.finalize(ob, 0.0, 1, smooth_angle=50.0, weighted=False)
    if top_mat:
        attr = ob.data.attributes["sc_mat"]
        top = geo.lib.INDEX[top_mat]
        for i in range(steps * sides):
            if i // sides >= steps - 3:
                attr.data[i].value = top
        # the top cap (last face) too
        attr.data[steps * sides + 1].value = top
    return ob


def trigger(y=0.05, z=0.032, tilt=-10.0, mat="paint_orange", width=0.012, name="trigger"):
    """Curved blade trigger (crescent outline in the YZ plane)."""
    pts = []
    for i in range(9):
        a = math.radians(-70 + 120 * i / 8)
        pts.append((0.022 * math.cos(a) - 0.016, 0.022 * math.sin(a)))
    for i in range(9):
        a = math.radians(50 - 120 * i / 8)
        pts.append((0.015 * math.cos(a) - 0.016 + 0.002, 0.016 * math.sin(a)))
    ob = geo.prism(pts, width, (0, 0, 0), mat=mat, plane="YZ", bevel=0.0025, seg=2, name=name)
    geo.transform(ob, rot=(tilt, 0, 0))
    geo.transform(ob, loc=(0, y, z))
    return ob


def trigger_guard(top=(0, 0.03, 0.058), front=0.092, bottom=(0, 0.035, -0.018), r=0.0055, mat="paint_charcoal"):
    pts = [top, (0, front - 0.004, top[2] - 0.006), (0, front, (top[2] + bottom[2]) * 0.5), (0, front - 0.012, bottom[2] + 0.006),
           bottom]
    return geo.sweep(pts, r, mat, sides=10, smooth=4, name="guard")


def piston(p0, p1, r=0.007, body_mat="dark_metal", rod_mat="chrome", split=0.55):
    """Hydraulic piston: fat cylinder from p0, chrome rod to p1, end eyes."""
    a, b = Vector(p0), Vector(p1)
    d = b - a
    m = a + d * split
    rot = _rot_to(d)
    parts = [geo.cyl(r, (m - a).length, (a + m) * 0.5, rot, body_mat, sides=12, bevel=r * 0.25, seg=1, name="piston_body"),
             geo.cyl(r * 0.5, (b - m).length + r, (m + b) * 0.5, rot, rod_mat, sides=10, name="piston_rod")]
    for p in (a, b):
        parts.append(geo.sphere(r * 1.05, p, mat=body_mat, seg_u=10, seg_v=6, name="piston_eye"))
    return parts


def hose_with_rings(points, r=0.013, mat="rubber", ring_mat="dark_metal", rings=4, span=(1, 2)):
    """Supply hose with crimp rings along one span of its control points."""
    parts = [geo.sweep(points, r, mat, sides=12, smooth=4, name="hose")]
    p, q = Vector(points[span[0]]), Vector(points[span[1]])
    for k in range(rings):
        c = p.lerp(q, (k + 0.5) / rings)
        parts.append(geo.cyl(r * 1.25, r * 0.6, c, _rot_to(q - p), ring_mat, sides=12, bevel=r * 0.12, seg=1, name="hose_ring"))
    return parts


# =====================================================================================
# Profile hull kit (vessel art pass 2): lofted hulls, conformal armour plates, bands, caps.
#
# A *profile* is a closed 2D outline (u, v) = (Blender X, Blender Z) = (Unity x, Unity y), wound
# counter-clockwise, extruded along Blender +Y (= Unity +z). Positions along the extrusion are
# called t. Points on the hull surface are addressed by (s, t), s = arc length along the outline
# (starting at the outline's first point), so plates can be designed as flat 2D shapes and then
# wrapped onto the curved hull ("conformal plates").
# =====================================================================================

def fillet_polygon(points, radius, steps=3, closed=True, skip=()):
    """
    Rounds the corners of a polygon with arcs of `radius` (number or per-corner list). Every rounded
    corner emits exactly steps+1 points (straight corners too), so outlines with the same corner layout
    keep the same point count and can be lofted into each other. Indices in `skip` stay sharp.
    """
    n = len(points)
    radii = list(radius) if isinstance(radius, (list, tuple)) else [radius] * n
    out = []
    for i in range(n):
        p = Vector((points[i][0], points[i][1]))
        if i in skip or (not closed and (i == 0 or i == n - 1)):
            out.append((p.x, p.y))
            continue
        a = Vector((points[i - 1][0], points[i - 1][1]))
        b = Vector((points[(i + 1) % n][0], points[(i + 1) % n][1]))
        d1, d2 = p - a, b - p
        l1, l2 = d1.length, d2.length
        d1.normalize()
        d2.normalize()
        turn = math.acos(max(-1.0, min(1.0, d1.dot(d2))))
        cross = d1.x * d2.y - d1.y * d2.x
        r = radii[i]
        if turn < 1e-3 or r <= 1e-6:
            tl = min(r if r > 0 else 0.01, 0.3 * min(l1, l2))
            for k in range(steps + 1):
                q = p - d1 * tl + (d1 * tl + d2 * tl) * (k / steps)
                out.append((q.x, q.y))
            continue
        tl = r * math.tan(turn / 2)
        lim = 0.49 * min(l1, l2)
        if tl > lim:
            tl = lim
            r = tl / math.tan(turn / 2)
        nl = Vector((-d1.y, d1.x)) * (1.0 if cross > 0 else -1.0)
        start = p - d1 * tl
        c = start + nl * r
        a0 = math.atan2(start.y - c.y, start.x - c.x)
        sg = 1.0 if cross > 0 else -1.0
        for k in range(steps + 1):
            ang = a0 + sg * turn * k / steps
            out.append((c.x + math.cos(ang) * r, c.y + math.sin(ang) * r))
    return out


def rounded_octagon(hw, y0, y1, c_top, c_bot=None, r=0.15, steps=3, x0=0.0):
    """
    Closed CCW outline of a chamfered rectangle (|x - x0| < hw, y0..y1) with rounded corners, starting at
    the bottom centre. Same point count for any parameters (1 + 8 * (steps + 1)), so offset copies loft.
    """
    cb = c_top if c_bot is None else c_bot
    ct = c_top
    pts = [(x0, y0), (x0 + hw - cb, y0), (x0 + hw, y0 + cb), (x0 + hw, y1 - ct), (x0 + hw - ct, y1),
           (x0 - hw + ct, y1), (x0 - hw, y1 - ct), (x0 - hw, y0 + cb), (x0 - hw + cb, y0)]
    return fillet_polygon(pts, r, steps, skip=(0,))


def rounded_octagon_offset(hw, y0, y1, c_top, c_bot, r, d, steps=3):
    """rounded_octagon grown outward by d (negative = shrunk), keeping the point count."""
    cb = c_top if c_bot is None else c_bot
    k = 2.0 - math.sqrt(2.0)
    return rounded_octagon(hw + d, y0 - d, y1 + d, max(0.01, c_top + d * k), max(0.01, cb + d * k),
                           max(0.005, r + d), steps)


class Profile:
    """Arc-length parametrised closed (or open) 2D outline with outward vertex normals (CCW = outward right)."""

    def __init__(self, pts, closed=True):
        self.pts = [Vector((p[0], p[1])) for p in pts]
        self.closed = closed
        n = len(self.pts)
        segs = n if closed else n - 1
        self.s = [0.0]
        en = []
        for i in range(segs):
            d = self.pts[(i + 1) % n] - self.pts[i]
            self.s.append(self.s[-1] + d.length)
            en.append(Vector((d.y, -d.x)).normalized())
        self.length = self.s[-1]
        self.vn = []
        for i in range(n):
            if closed:
                e = en[i - 1] + en[i % segs]
            else:
                e = (en[i - 1] if i > 0 else Vector((0, 0))) + (en[i] if i < segs else Vector((0, 0)))
            self.vn.append(e.normalized())
        self.n = n

    def _seg(self, s):
        if self.closed:
            s = s % self.length
        else:
            s = min(max(s, 0.0), self.length)
        lo, hi = 0, len(self.s) - 1
        while hi - lo > 1:
            mid = (lo + hi) // 2
            if self.s[mid] <= s:
                lo = mid
            else:
                hi = mid
        seg_len = max(self.s[lo + 1] - self.s[lo], 1e-9)
        return lo, (s - self.s[lo]) / seg_len

    def at(self, s):
        """(point, outward normal) at arc length s."""
        i, f = self._seg(s)
        j = (i + 1) % self.n
        p = self.pts[i].lerp(self.pts[j], f)
        nrm = self.vn[i].lerp(self.vn[j], f).normalized()
        return p, nrm

    def tangent(self, s):
        i, _f = self._seg(s)
        return (self.pts[(i + 1) % self.n] - self.pts[i]).normalized()

    def point3(self, s, t, off=0.0):
        """Blender point of surface coordinate (s, t) pushed `off` along the outward normal."""
        p, nrm = self.at(s)
        q = p + nrm * off
        return Vector((q.x, t, q.y))

    def normal3(self, s):
        _p, nrm = self.at(s)
        return Vector((nrm.x, 0.0, nrm.y))

    def project(self, uv):
        """Arc length of the outline point nearest to the 2D point uv."""
        q = Vector((uv[0], uv[1]))
        best, best_s = 1e18, 0.0
        segs = self.n if self.closed else self.n - 1
        for i in range(segs):
            a, b = self.pts[i], self.pts[(i + 1) % self.n]
            ab = b - a
            ln2 = max(ab.length_squared, 1e-12)
            f = min(max((q - a).dot(ab) / ln2, 0.0), 1.0)
            d = (a + ab * f - q).length
            if d < best:
                best, best_s = d, self.s[i] + f * ab.length
        return best_s

    def vertex_s(self, s0, s1):
        """Arc lengths of outline vertices strictly between s0 and s1 (wrapping for closed outlines)."""
        out = []
        ks = (-1, 0, 1, 2) if self.closed else (0,)
        for k in ks:
            for sv in self.s[:self.n]:
                v = sv + k * self.length
                if s0 < v < s1:
                    out.append(v)
        return sorted(out)


def _poly_inside(q, loop):
    inside = False
    n = len(loop)
    for i in range(n):
        a, b = loop[i], loop[(i + 1) % n]
        if (a[1] > q[1]) != (b[1] > q[1]):
            x = a[0] + (q[1] - a[1]) * (b[0] - a[0]) / (b[1] - a[1])
            if x > q[0]:
                inside = not inside
    return inside


def _seg_dist(q, a, b):
    ab = (b[0] - a[0], b[1] - a[1])
    ln2 = ab[0] * ab[0] + ab[1] * ab[1]
    f = 0.0 if ln2 < 1e-12 else min(max(((q[0] - a[0]) * ab[0] + (q[1] - a[1]) * ab[1]) / ln2, 0.0), 1.0)
    x, y = a[0] + ab[0] * f - q[0], a[1] + ab[1] * f - q[1]
    return math.sqrt(x * x + y * y)


def _densify_loop(loop, step, s_cuts):
    """Splits loop edges every `step` and wherever they cross one of the s values in s_cuts."""
    out = []
    n = len(loop)
    for i in range(n):
        a, b = loop[i], loop[(i + 1) % n]
        ts = [0.0]
        ln = math.hypot(b[0] - a[0], b[1] - a[1])
        k = max(1, int(math.ceil(ln / step)))
        ts += [j / k for j in range(1, k)]
        if abs(b[0] - a[0]) > 1e-9:
            for sc in s_cuts:
                f = (sc - a[0]) / (b[0] - a[0])
                if 1e-4 < f < 1 - 1e-4:
                    ts.append(f)
        ts = sorted(set(round(x, 6) for x in ts))
        for f in ts:
            out.append((a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f))
    # drop near-duplicates
    clean = []
    for p in out:
        if not clean or math.hypot(p[0] - clean[-1][0], p[1] - clean[-1][1]) > 1e-5:
            clean.append(p)
    if len(clean) > 2 and math.hypot(clean[0][0] - clean[-1][0], clean[0][1] - clean[-1][1]) < 1e-5:
        clean.pop()
    return clean


def conform_plate(prof, outline, off, thickness, mat="paint_white", holes=(), visible=1, step=0.3,
                  bevel=0.012, seg=2, name="conform", uv="box", angle=40.0):
    """
    A plate shaped by a 2D outline in hull coordinates (s, t), wrapped onto the profile surface.
    visible=+1: seen from outside, its visible face lies `off` along the outward normal and the body goes
    `thickness` back towards the hull. visible=-1: an interior lining plate seen from the cabin (off is
    then usually negative = inward). Holes are (s, t) outlines too. Edges get a real bevel.
    """
    from mathutils import geometry as mg
    loops = [list(outline)] + [list(h) for h in holes]
    s_all = [p[0] for lp in loops for p in lp]
    t_all = [p[1] for lp in loops for p in lp]
    s0, s1, t0, t1 = min(s_all), max(s_all), min(t_all), max(t_all)
    s_cuts = prof.vertex_s(s0, s1)
    dense = [_densify_loop(lp, step, s_cuts) for lp in loops]
    coords, edges, faces = [], [], []
    for lp in dense:
        st = len(coords)
        coords += [Vector(p) for p in lp]
        idx = list(range(st, len(coords)))
        faces.append(idx)
        edges += [(idx[i], idx[(i + 1) % len(idx)]) for i in range(len(idx))]
    # constraint edges along every profile crease inside the plate, so no triangle spans a crease
    nb = len(coords)
    for sc in s_cuts:
        hits = sorted((coords[i].y, i) for i in range(nb) if abs(coords[i].x - sc) < 1e-5)
        if len(hits) != 2 or len(dense) > 1:
            continue
        a, b = hits[0][1], hits[1][1]
        mid = ((coords[a].x + coords[b].x) / 2, (coords[a].y + coords[b].y) / 2)
        if hits[1][0] - hits[0][0] > 0.02 and _poly_inside(mid, dense[0]):
            edges.append((a, b))
    # interior points on the profile's crease columns (and a coarse grid on wide flat spans)
    cols = list(s_cuts)
    span = s1 - s0
    kcols = int(span / max(step * 2.5, 0.05))
    cols += [s0 + span * (j + 0.5) / (kcols + 1) for j in range(kcols + 1)] if kcols > 0 else []
    nt = max(1, int(math.ceil((t1 - t0) / step)))
    clear = step * 0.3
    for sv in cols:
        for k in range(1, nt):
            q = (sv, t0 + (t1 - t0) * k / nt)
            if not _poly_inside(q, dense[0]) or any(_poly_inside(q, h) for h in dense[1:]):
                continue
            if min(_seg_dist(q, lp[i], lp[(i + 1) % len(lp)]) for lp in dense for i in range(len(lp))) < clear:
                continue
            coords.append(Vector(q))
    out = mg.delaunay_2d_cdt(coords, edges, faces, 2, 1e-7)
    vco, ofaces = out[0], out[2]
    bad = {i for i, c in enumerate(vco) if not (s0 - 0.01 <= c.x <= s1 + 0.01 and t0 - 0.01 <= c.y <= t1 + 0.01)}
    if bad:
        ofaces = [f for f in ofaces if not any(i in bad for i in f)]
    bm = bmesh_new()
    back = off - visible * thickness
    top = [bm.verts.new(prof.point3(c.x, c.y, off)) for c in vco]
    bot = [bm.verts.new(prof.point3(c.x, c.y, back)) for c in vco]
    ecount = {}
    for f in ofaces:
        if len(f) < 3:
            continue
        try:
            bm.faces.new([top[i] for i in f])
            bm.faces.new([bot[i] for i in reversed(f)])
        except ValueError:
            continue
        for i in range(len(f)):
            a, b = f[i], f[(i + 1) % len(f)]
            key = (min(a, b), max(a, b))
            ecount[key] = ecount.get(key, 0) + 1
    for (a, b), c in ecount.items():
        if c == 1:
            try:
                bm.faces.new([top[a], top[b], bot[b], bot[a]])
            except ValueError:
                pass
    import bmesh as _bm
    loose = [vv for vv in bm.verts if not vv.link_faces]
    if loose:
        _bm.ops.delete(bm, geom=loose, context="VERTS")
    _bm.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6)
    lo = Vector([min(vv.co[i] for vv in bm.verts) for i in range(3)])
    hi = Vector([max(vv.co[i] for vv in bm.verts) for i in range(3)])
    spare = bm.copy()
    ob = geo.finalize(geo._finish_bm(name, bm, mat, uv, recalc=True), bevel, seg, angle=angle)
    for retry_bevel in (bevel * 0.5, 0.0):
        tol = 0.02 + bevel * 3
        if all(lo[i] - tol <= vv.co[i] <= hi[i] + tol for vv in ob.data.vertices for i in range(3)):
            break
        # the bevel modifier occasionally spikes on sliver triangles: rebuild with a smaller one
        geo.delete(ob)
        bm2 = spare.copy()
        ob = geo.finalize(geo._finish_bm(name, bm2, mat, uv, recalc=True), retry_bevel, seg, angle=angle)
    spare.free()
    return ob


def bmesh_new():
    import bmesh as _bm
    return _bm.new()


def st_rect(s0, s1, t0, t1, r=0.06, steps=3):
    """Rounded rectangle outline in hull (s, t) coordinates."""
    pts = geo.rounded_rect(abs(s1 - s0), abs(t1 - t0), r, steps)
    cs, ct = (s0 + s1) / 2, (t0 + t1) / 2
    return [(cs + x, ct + y) for x, y in pts]


def st_circle(cs, ct, r, sides=20):
    return [(cs + math.cos(2 * math.pi * k / sides) * r, ct + math.sin(2 * math.pi * k / sides) * r) for k in range(sides)]


def loft(sections, mat="paint_white", inward=False, name="loft", bevel=0.0, seg=2, uv="box", angle=40.0, closed=True):
    """
    Surface through cross-sections [(t, pts2d), ...] (same point count each), extruded along Blender Y.
    Faces point away from the section centroid (towards it when inward=True). Open ends.
    """
    bm = bmesh_new()
    rings = []
    for t, pts in sections:
        rings.append([bm.verts.new((p[0], t, p[1])) for p in pts])
    n = len(sections[0][1])
    segs = n if closed else n - 1
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(segs):
            j = (i + 1) % n
            try:
                bm.faces.new([a[i], a[j], b[j], b[i]])
            except ValueError:
                pass
    bm.normal_update()
    cs = []
    for t, pts in sections:
        cs.append(Vector((sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts))))
    tvals = [t for t, _ in sections]
    for f in bm.faces:
        c = f.calc_center_median()
        # centroid of the nearest section
        k = min(range(len(tvals)), key=lambda q: abs(tvals[q] - c.y))
        radial = Vector((c.x - cs[k].x, 0.0, c.z - cs[k].y))
        if radial.length < 1e-6:
            continue
        want = -1.0 if inward else 1.0
        if f.normal.dot(radial) * want < 0:
            f.normal_flip()
    ob = geo._finish_bm(name, bm, mat, uv, recalc=False)
    return geo.finalize(ob, bevel, seg, angle=angle)


def offset_pts(pts, d, closed=True):
    """Offsets a CCW outline outward by d along its (mitred) vertex normals."""
    pr = Profile(pts, closed)
    out = []
    for i, p in enumerate(pr.pts):
        nrm = pr.vn[i]
        # mitre: scale by 1/cos(half angle) between the two edge normals
        a = pr.pts[i - 1] if (closed or i > 0) else p
        b = pr.pts[(i + 1) % pr.n] if (closed or i < pr.n - 1) else p
        e1 = (p - a)
        e2 = (b - p)
        k = 1.0
        if e1.length > 1e-9 and e2.length > 1e-9:
            n1 = Vector((e1.y, -e1.x)).normalized()
            k = 1.0 / max(0.4, n1.dot(nrm))
        q = p + nrm * d * k
        out.append((q.x, q.y))
    return out


def band(pts, t0, t1, d_in, d_out, mat="paint_charcoal", bevel=0.01, seg=2, name="band", angle=40.0):
    """Closed solid ring following an outline between t0 and t1, from offset d_in to d_out (outward)."""
    inn = offset_pts(pts, d_in)
    out = offset_pts(pts, d_out)
    bm = bmesh_new()
    loops = []
    for t, p2 in ((t0, inn), (t0, out), (t1, out), (t1, inn)):
        loops.append([bm.verts.new((p[0], t, p[1])) for p in p2])
    n = len(pts)
    for k in range(4):
        a, b = loops[k], loops[(k + 1) % 4]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new([a[i], a[j], b[j], b[i]])
    ob = geo._finish_bm(name, bm, mat, "box", recalc=True)
    return geo.finalize(ob, bevel, seg, angle=angle)


def cap_plate(outline, t, thickness, facing=1, mat="paint_white", holes=(), density=0.6, bevel=0.01, name="cap"):
    """
    Flat end plate from a 2D outline (Unity x, y) at Blender y = t, its visible face towards +Y (facing=1)
    or -Y (facing=-1); the body goes `thickness` back. Built with rotations only (no mirroring).
    """
    if facing > 0:
        o = [(-x, y) for x, y in reversed(outline)]
        hs = [[(-x, y) for x, y in reversed(h)] for h in holes]
    else:
        o = list(outline)
        hs = [list(h) for h in holes]
    plate = geo.outline_plate(o, thickness, None, (0, 0, 0), mat=mat, holes=hs, density=density, bevel=bevel, name=name)
    if facing > 0:
        geo.transform(plate, rot=(-90, 0, 0))
        geo.transform(plate, rot=(0, 180, 0))
    else:
        geo.transform(plate, rot=(90, 0, 0))
    geo.transform(plate, loc=(0, t, 0))
    return plate


def orient_to(normal, up=(0, 0, 1)):
    """Euler (degrees) turning local +Z to `normal` while keeping local +Y as close to `up` as possible."""
    nz = Vector(normal).normalized()
    upv = Vector(up)
    if abs(nz.dot(upv.normalized())) > 0.98:
        upv = Vector((0, 1, 0)) if abs(nz.y) < 0.9 else Vector((1, 0, 0))
    nx = upv.cross(nz).normalized()
    ny = nz.cross(nx)
    from mathutils import Matrix
    m = Matrix((nx, ny, nz)).transposed()
    e = m.to_euler("XYZ")
    return (math.degrees(e.x), math.degrees(e.y), math.degrees(e.z))


def lathe_part(profile_rz, loc, normal, mat, sides=32, name="lathe", bevel=0.0, seg=2, flip=False, close_start=False,
               close_end=False):
    """geo.lathe whose axis (+Z) points along `normal`."""
    return geo.lathe(profile_rz, loc, orient_to(normal), mat, sides, name, bevel=bevel, seg=seg, close_start=close_start,
                     close_end=close_end, flip=flip)


def light_strip(p0, p1, width=0.05, depth=0.03, normal=(0, 0, 1), mat="emissive_cyan", housing="paint_charcoal", lip=0.018):
    """Recessed emissive strip in a bevelled housing between two points, facing `normal`."""
    a, b = Vector(p0), Vector(p1)
    d = b - a
    ln = d.length
    nz = Vector(normal).normalized()
    rot = orient_to(nz, d.normalized())
    mid = (a + b) / 2
    parts = [geo.box((width + lip * 2, ln + lip * 2, depth), mid, rot, housing, bevel=min(lip * 0.8, depth * 0.4), seg=2, name="strip_housing"),
             geo.box((width, ln, depth * 0.4), mid + nz * (depth * 0.42), rot, mat, name="strip_glow")]
    return parts


def bolt_ring_st(prof, outline_pts, off, count=None, r=0.014, mat="steel", every=None):
    """Bolt heads on a conformal plate, at the given (s, t) points."""
    parts = []
    for s, t in outline_pts:
        p = prof.point3(s, t, off)
        nrm = prof.normal3(s)
        parts.append(geo.cyl(r, r * 0.9, p, orient_to(nrm), mat, sides=6, bevel=r * 0.2, seg=1, name="bolt"))
    return parts
