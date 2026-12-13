"""
A3 vessels: the capsule (exterior shell + cabin interior + console, seat, incinerator, oxygen unit) and the
mother ship (exterior hull, airlock corridor, upgrade hall, terminal, crates).

All of them are authored in the vessel's LOCAL space of the game (pivot=None), so the Unity builder can put
them at the local origin of the existing gameplay objects; the gameplay colliders, oxygen and gravity zones
and the docking pose stay exactly as they were. Blender (x, y, z) = Unity (x, z, y).

Capsule cabin (Unity local): inside |x| < 1.6, y in [-1.2, 1.4], |z| < 3, walls 0.2.
  front window |x| < 1.1, y in [-0.3, 1.0] at z = +3.1; the back end (z = -3.2) is a closed bulkhead.
  Side hatch in the RIGHT wall (+x): clear opening z in [-1.0, 0.1], y in [-1.2, 0.85] (top corners r 0.22),
  a through-tunnel from the cabin to the hull; door leaf = Capsule_HatchDoor, hinged on its forward edge
  (vertical axis at HINGE), opening = rotation about Unity +Y by a negative angle.
Ship (Unity local): corridor |x| < 1.5, y in [0, 3], z in [-8, 0]; hall |x| < 8, y in [0, 6], z in [0, 16];
  back wall z = 0 with corridor opening and two windows |x| in [2.5, 7], y in [1.2, 4.5]; shop at z = 15.65.
Visual geometry inside the walkable space stays within a few centimetres of the walls (no new obstacles).

Art pass 2: hulls and linings are built from cross-section *profiles* (generators/common.py profile kit):
a charcoal lofted hull carries conformal armour plates wrapped onto it (the dark gaps read as panel seams);
interiors are a dark backing skin with conformal padded / painted panels, ribs, cove and ceiling lights.
Mirrored parts are regenerated on the other side (never negative scale). Docking: nothing of the capsule
goes behind z = -3.235 and the ship's docking collar face is at z = -7.965 (mating plane z = -8 / -3.2).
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


# Capsule hull cross-section (Unity x, y): rounded octagon enclosing the cabin box with its 0.2 m walls.
CX_HW, CX_Y0, CX_Y1, CX_CT, CX_CB, CX_R = 2.0, -1.56, 1.86, 0.82, 0.55, 0.32
CX_BACK = -3.235      # nothing of the capsule goes further back (docking plane with the ship corridor)


def _cx_outline(d=0.0):
    return C.rounded_octagon_offset(CX_HW, CX_Y0, CX_Y1, CX_CT, CX_CB, CX_R, d)


def _corner_s(prof, steps=3):
    """Arc lengths of the 8 rounded-corner midpoints of a rounded_octagon profile (c1..c8)."""
    out = []
    for k in range(8):
        i = 1 + k * (steps + 1)
        out.append((prof.s[i + 1] + prof.s[i + 2]) / 2.0)
    return out


def _window_outline(grow=0.0):
    pts = geo.rounded_rect(2.3 + grow * 2, 1.4 + grow * 2, 0.2 + grow, 4)
    return [(x, y + 0.35) for x, y in pts]


# =====================================================================================
# Side hatch (right wall, +x): shared by Capsule_Exterior, Capsule_Interior and Capsule_HatchDoor
# =====================================================================================
# Clear opening (Unity z, y). Everything is a through-tunnel along x: interior trim x 1.425..1.62,
# exterior liner 1.62..2.08, seat (gasket) 2.08..2.125; door skin flush with the orange collar at 2.17.
H_Z0, H_Z1, H_Y0, H_Y1, H_R = -1.0, 0.1, -1.2, 0.85, 0.22
H_ZC, H_YC = (H_Z0 + H_Z1) / 2, (H_Y0 + H_Y1) / 2
HX_IN, HX_WALL, HX_SEAT, HX_SKIN, HX_RIM = 1.44, 1.62, 2.125, 2.17, 2.22
HINGE = (2.33, H_YC, 0.14)          # Unity capsule-local hinge point = Capsule_HatchDoor origin
HINGE_YS = (0.60, -0.80)            # the two hinge knuckle sets (Unity y)
H_FRAME = (-1.30, 0.40, 1.15)       # exterior frame: z0, z1, top y
H_BAY = (-1.39, 0.40, 1.14)         # interior door bay bulkhead: z0, z1, soffit y
H_SILL_BOTTOM = -1.27               # U-shaped bands run down to here (buried in the sill / step)

# Indicator light sockets (dark recessed bezels only; the coloured lenses are added in Unity):
# name -> (lens centre Unity xyz, outward normal, size (w, h) or diameter). Used by the builders below.
HATCH_SOCKETS = {
    "outer_panel": ((2.305, 0.285, -1.28), (1, 0, 0), 0.04),
    "inner_panel": ((1.367, 0.31, -1.26), (-1, 0, 0), 0.04),
    "outer_strip": ((2.226, 1.065, H_ZC), (1, 0, 0), (0.62, 0.035)),
    "inner_strip": ((1.464, 0.975, H_ZC), (-1, 0, 0), (0.60, 0.035)),
    "door_outer": ((2.184, 0.10, -0.80), (1, 0, 0), 0.03),     # on the door leaf (closed pose; moves with it)
}


def _hatch_zy(d=0.0, bottom=None):
    """Closed CCW outline (Unity z, y) of the side doorway grown by d; bottom edge at `bottom` (default floor - d)."""
    yb = H_Y0 - d if bottom is None else bottom
    r = H_R + d
    pts = [(H_ZC, yb), (H_Z1 + d, yb), (H_Z1 + d, H_Y1 + d), (H_Z0 - d, H_Y1 + d), (H_Z0 - d, yb)]
    return C.fillet_polygon(pts, [0, 0, r, r, 0], 4, skip=(0, 1, 4))


def _hatch_u_zy(d=0.0, bottom=H_Y0):
    """Open U polyline (forward side up, over the rounded top, aft side down) of the doorway grown by d."""
    r = H_R + d
    pts = [(H_Z1 + d, bottom), (H_Z1 + d, H_Y1 + d), (H_Z0 - d, H_Y1 + d), (H_Z0 - d, bottom)]
    return C.fillet_polygon(pts, [0, r, r, 0], 4, closed=False)


def _u_frame_zy(d_in, z0, z1, ytop, rtop, bottom):
    """Closed CCW outline of a U frame: rounded rectangle (z0..z1, bottom..ytop) minus the doorway grown by d_in."""
    outer = C.fillet_polygon([(z1, bottom), (z1, ytop), (z0, ytop), (z0, bottom)], [0, rtop, rtop, 0], 4, closed=False)
    return outer + list(reversed(_hatch_u_zy(d_in, bottom)))


def _lz(pts_zy):
    """(Unity z, y) outline -> local build plane (u, v) = (-z, y), still CCW. Parts built on that plane with the
    profile kit (t = Unity x along Blender Y) are turned onto the right wall by _side()."""
    return [(-z, y) for z, y in reversed(pts_zy)]


def _side(ob):
    """Local (u, t, v) -> Blender (t, -u, v), i.e. Unity (x = t, y = v, z = -u)."""
    return geo.transform(ob, rot=(0, 0, -90))


def _open_band(pts, t0, t1, d_in, d_out, mat, bevel=0.01, seg=2, name="uband"):
    """Solid band along an OPEN polyline (closed ends), the open counterpart of C.band."""
    inn = C.offset_pts(pts, d_in, closed=False)
    out = C.offset_pts(pts, d_out, closed=False)
    bm = C.bmesh_new()
    loops = [[bm.verts.new((p[0], t, p[1])) for p in p2] for t, p2 in ((t0, inn), (t0, out), (t1, out), (t1, inn))]
    n = len(pts)
    for k in range(4):
        a, b = loops[k], loops[(k + 1) % 4]
        for i in range(n - 1):
            bm.faces.new([a[i], a[i + 1], b[i + 1], b[i]])
    for end in (0, n - 1):
        bm.faces.new([loops[k][end] for k in range(4)])
    ob = geo._finish_bm(name, bm, mat, "box", recalc=True)
    return geo.finalize(ob, bevel, seg)


def _sband(pts_zy, x0, x1, d_in, d_out, mat, bevel=0.01, closed=True, name="hband"):
    """Band around a doorway outline on the right wall, from x0 to x1 (offsets d_in..d_out outward)."""
    p = _lz(pts_zy)
    ob = C.band(p, x0, x1, d_in, d_out, mat, bevel=bevel, name=name) if closed else _open_band(p, x0, x1, d_in, d_out, mat, bevel, name=name)
    return _side(ob)


def _sslab(outline_zy, x_face, thick, mat, facing=1, holes=(), bevel=0.012, name="hslab", density=0.5):
    """Flat plate on the right wall: visible face at x_face towards +x (facing=1) or -x, `thick` behind it."""
    hs = [list(reversed(_lz(h))) for h in holes]
    ob = C.cap_plate(_lz(outline_zy), x_face, thick, facing, mat, holes=hs, density=density, bevel=bevel, name=name)
    return _side(ob)


def _insert_y(outline, i, j, y, ref):
    """Inserts a point between outline[i] and outline[j] at the fraction where the reference outline reaches height y
    (same fraction for every offset copy, so lofted sections keep matching point counts)."""
    f = (y - ref[i][1]) / (ref[j][1] - ref[i][1])
    a, b = outline[i], outline[j]
    return list(outline[:j]) + [(a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)] + list(outline[j:])


def _circle_zy(zc, yc, r, n=24):
    return [(zc + math.cos(2 * math.pi * k / n) * r, yc + math.sin(2 * math.pi * k / n) * r) for k in range(n)]


def _xbolt(x, y, z, sign=1, r=0.013, mat="steel"):
    return C.bolt_head(U(x, y, z), (0, 90 * sign, 0), r, mat)


def _along(pts, step):
    """Points every `step` metres along an open polyline [(a, b)]."""
    out, acc = [pts[0]], 0.0
    for (a0, b0), (a1, b1) in zip(pts[:-1], pts[1:]):
        seg = math.hypot(a1 - a0, b1 - b0)
        pos = step - acc
        while pos <= seg:
            f = pos / seg
            out.append((a0 + (a1 - a0) * f, b0 + (b1 - b0) * f))
            pos += step
        acc = (acc + seg) % step
    return out


def _socket(name):
    """Dark recessed bezel for a runtime indicator lens (HATCH_SOCKETS): bezel ring + black socket floor."""
    (cx, cy, cz), (nx, _ny, _nz), size = HATCH_SOCKETS[name]
    sgn = 1 if nx > 0 else -1
    floor_x = cx - sgn * 0.003            # the socket floor sits 3 mm behind the reported lens centre
    P = []
    if isinstance(size, tuple):
        w, h = size
        rr = [(-cz + x, cy + y) for x, y in geo.rounded_rect(w, h, min(h, w) * 0.45, 3)]   # (u, v) plane, CCW
        x0, x1 = (floor_x - sgn * 0.006, floor_x + sgn * 0.014)
        P.append(_side(C.band(rr, min(x0, x1), max(x0, x1), 0.0, 0.013, "dark_metal", bevel=0.004, name="bezel")))
        P.append(geo.box((0.008, w + 0.006, h + 0.006), U(floor_x - sgn * 0.004, cy, cz), mat="plastic_dark", name="socket"))
    else:
        r = size / 2
        P.append(geo.ring(r + 0.011, r, 0.02, U(floor_x + sgn * 0.004, cy, cz), (0, 90, 0), "dark_metal", sides=20, bevel=0.003,
                          name="bezel"))
        P.append(geo.cyl(r + 0.002, 0.008, U(floor_x - sgn * 0.004, cy, cz), (0, 90, 0), "plastic_dark", sides=20, name="socket"))
    return P


def _bvh(ob):
    from mathutils.bvhtree import BVHTree
    me = ob.data
    return BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons])


def _inside_mesh(bvh, co):
    """Point-in-closed-mesh by ray parity."""
    d = Vector((0.5731, 0.6123, 0.5446)).normalized()
    o, n = Vector(co), 0
    for _ in range(64):
        hit = bvh.ray_cast(o, d)
        if hit[0] is None:
            break
        n += 1
        o = hit[0] + d * 1e-5
    return n % 2 == 1


def _cut_away(parts, cutter):
    """Boolean-subtracts `cutter` from every part it actually intersects (the doorway through walls / linings)."""
    lo_c, hi_c = geo.bounds(cutter)
    bc = _bvh(cutter)
    for p in parts:
        if p is None or not p.data.polygons:
            continue
        lo, hi = geo.bounds(p)
        if any(hi[i] < lo_c[i] or lo[i] > hi_c[i] for i in range(3)):
            continue
        if not bc.overlap(_bvh(p)):
            if _inside_mesh(bc, p.data.vertices[0].co):
                p.data.clear_geometry()       # entirely inside the cut volume
            continue
        c = geo.duplicate(cutter, "cutter_tmp")
        c.hide_render = True
        mod = p.modifiers.new("Cut", "BOOLEAN")
        mod.operation = "DIFFERENCE"
        mod.solver = "EXACT"
        mod.object = c
        try:
            mod.use_hole_tolerant = True
        except AttributeError:
            pass
        geo.apply_modifiers(p)
        geo.delete(c)
    geo.delete(cutter)
    return parts


@family("Capsule_Exterior", "Vessels", "capsule:exterior", variants=1, budget=(15000, 60000), pivot=None,
        lods=(1.0, 0.4, 0.15), views=((40, 18), (150, 15), (300, 30)), render_res=(720, 560))
def capsule_exterior(v, seed):
    P = []
    full = _cx_outline(0.0)
    prof = C.Profile(full)
    L = prof.length
    c1, c2, c3, c4, c5, c6, c7, c8 = _corner_s(prof)
    # --- base hull: charcoal loft (reads as the dark seams between the armour plates), chamfered ends. Extra
    # sections / one extra profile point on the right lower chamfer bound the side-hatch hole, whose faces are
    # deleted (the hatch frame, sill and tunnel cover its edges).
    fz0, fz1 = -1.16, 0.30
    ins = lambda o: _insert_y(o, 4, 5, -1.33, full)
    hull = C.loft([(CX_BACK + 0.035, ins(_cx_outline(-0.13))), (-3.06, ins(full)), (fz0, ins(full)), (fz1, ins(full)), (3.12, ins(full)),
                   (3.28, ins(_cx_outline(-0.15)))], "paint_charcoal", name="hull", bevel=0.03, seg=2, angle=30)
    geo.delete_faces_where(hull, lambda c: c.x > 1.5 and fz0 < c.y < fz1 and -1.335 < c.z < 0.93)
    P.append(hull)
    # end frames and section seams (heavy charcoal rings, the "frames" of the concept)
    for t0, t1, d1 in ((-3.08, -2.97, 0.105), (3.01, 3.12, 0.105), (-1.16, -1.06, 0.08), (1.06, 1.16, 0.08)):
        P.append(C.band(full, t0, t1, -0.02, d1, "paint_charcoal", bevel=0.018, name="frame_ring"))
    # --- armour plates wrapped on the hull
    g = 0.035
    sections = {"rear": (-2.94, -1.2), "mid": (-1.02, 1.02), "front": (1.2, 2.98)}
    pods = {"rear": -2.08, "front": 2.08}
    s_pod = prof.project((CX_HW, -0.36))
    pod_r = 0.52

    def plate(s0, s1, t0, t1, mat, off=0.065, thick=0.08, holes=(), r=0.07, mirror=True, bevel=0.016, sides=None):
        res = []
        for side in (sides or ((1, -1) if mirror else (1,))):
            if side == 1:
                o = C.st_rect(s0, s1, t0, t1, r)
                hs = holes
            else:
                o = [(L - s, t) for s, t in reversed(C.st_rect(s0, s1, t0, t1, r))]
                hs = [[(L - s, t) for s, t in reversed(h)] for h in holes]
            res.append(C.conform_plate(prof, o, off, thick, mat, holes=hs, bevel=bevel, name="armour"))
        return res

    for key, (t0, t1) in sections.items():
        # roof (single plate across the top, split in two along x for a centre seam)
        P += plate(c4 + g, (c4 + c5) / 2 - g * 0.5, t0, t1, "paint_white")
        # bottom
        P.append(C.conform_plate(prof, C.st_rect(c8 - L + g, c1 - g, t0, t1, 0.05), 0.05, 0.07, "paint_charcoal", bevel=0.012))
        # upper chamfers: orange on the end sections, white in the middle
        P += plate(c3 + g, c4 - g, t0, t1, "paint_orange" if key != "mid" else "paint_white")
        if key == "mid":
            # LEFT: big orange side armour wrapping the lower chamfer and the side (raised more, bolted).
            # RIGHT: the side hatch module (_hatch_exterior) + a narrower orange plate forward of its frame.
            P += plate(c1 + g, c3 - g, t0 + 0.02, t1 - 0.02, "paint_orange", off=0.115, thick=0.13, r=0.12, bevel=0.022, sides=(-1,))
            for (ss, tt) in ((c1 + 0.14, t0 + 0.14), (c1 + 0.14, t1 - 0.14), (c3 - 0.14, t0 + 0.14), (c3 - 0.14, t1 - 0.14)):
                P += C.bolt_ring_st(prof, [(L - ss, tt)], 0.118, r=0.022, mat="dark_metal")
            P += plate(c1 + g, c3 - g, H_FRAME[1] + 0.07, t1 - 0.02, "paint_orange", off=0.115, thick=0.13, r=0.1, bevel=0.022, sides=(1,))
            for (ss, tt) in ((c1 + 0.13, 0.58), (c1 + 0.13, t1 - 0.12), (c3 - 0.13, 0.58), (c3 - 0.13, t1 - 0.12)):
                P += C.bolt_ring_st(prof, [(ss, tt)], 0.118, r=0.022, mat="dark_metal")
        else:
            P += plate(c1 + g, c2 - g, t0, t1, "paint_charcoal", off=0.055, thick=0.07)
            tp = pods[key]
            hole = C.st_circle(s_pod, tp, pod_r + 0.06, 24)
            P += plate(c2 + g, c3 - g, t0, t1, "paint_white", holes=[hole])
            # layered sub-panel above the pod
            s_a, s_b = prof.project((CX_HW, 0.28)), c3 - 0.12
            ta, tb = (t0 + 0.1, t1 - 0.1)
            P += plate(s_a, s_b, ta, tb, "paint_white_worn", off=0.078, thick=0.02, r=0.05, bevel=0.006)
            # pod: mount flange + orange housing + cyan ring (art board thruster pods)
            for side in (1, -1):
                s_ = s_pod if side == 1 else L - s_pod
                base = prof.point3(s_, tp, -0.01)
                nrm = prof.normal3(s_)
                P += _thruster_pod(base, nrm, pod_r)
    # chevron decal on the orange armour and side vents
    for side in (1, -1):
        x = side * (CX_HW + 0.118)
        if side < 0:
            P.append(geo.box((0.012, 1.3, 0.34), U(x, -0.62, 0.0), mat="marking_chevrons", name="decal", uv="fit_yz"))
        else:   # small stencil + vertical grab rail on the plate forward of the hatch
            P.append(geo.box((0.012, 0.36, 0.12), U(x, 0.74, 0.74), mat="marking_chevrons", name="decal", uv="fit_yz"))
            P += C.handrail(U(CX_HW + 0.115, -0.78, 0.74), U(CX_HW + 0.115, 0.52, 0.74), 0.1, 0.022, "paint_yellow", up=(1, 0, 0))
        # vent grilles above the pods on the white side plates
        for tz in (-2.08, 2.08):
            s_v = prof.project((CX_HW, 0.62))
            o = C.st_rect(s_v - 0.08, s_v + 0.08, tz - 0.4, tz + 0.4, 0.04)
            if side == -1:
                o = [(L - s, t) for s, t in reversed(o)]
            P.append(C.conform_plate(prof, o, 0.092, 0.03, "vent_grille", bevel=0.006, name="side_vent"))
        # yellow handrails on the side above the orange armour (left; the right side has the hatch) and aft
        if side < 0:
            P += C.handrail(U(x - side * 0.04, 0.78, -0.9), U(x - side * 0.04, 0.78, 0.9), 0.1, 0.022, "paint_yellow", up=(side, 0, 0))
        P += C.handrail(U(side * (CX_HW + 0.06), -0.2, -2.78), U(side * (CX_HW + 0.06), 0.85, -2.78), 0.1, 0.022, "paint_yellow", up=(side, 0, 0))
    # --- RCS quads on the upper chamfers near both ends
    s_rcs = (c3 + c4) / 2
    for side in (1, -1):
        s_ = s_rcs if side == 1 else L - s_rcs
        nrm = prof.normal3(s_)
        for tz, d in ((-2.62, -1), (2.62, 1)):
            p = prof.point3(s_, tz, 0.065)
            rot = C.orient_to(nrm, (0, 1, 0))
            P.append(geo.box((0.22, 0.26, 0.12), p + nrm * 0.06, rot, "paint_charcoal", bevel=0.03, seg=2, name="rcs"))
            P.append(geo.box((0.16, 0.2, 0.02), p + nrm * 0.125, rot, "dark_metal", bevel=0.006, name="rcs_lid"))
            for dv in (nrm, Vector((0, d, 0))):
                P += C.nozzle(p + nrm * 0.06 + dv * (0.07 if dv is nrm else 0.13), dv, 0.016, 0.036, 0.05, mat="titanium", sides=10)
    # --- back face: closed rear bulkhead (the entrance is the side hatch): raised service frame with an inset
    # panel, orange service hatch, umbilical sockets, vents, docking camera, warning lamps, cyan strips, rails.
    # Nothing goes behind z = -3.30.
    P += _rear_bulkhead()
    # --- front face: window with deep frame, orange visor, headlights, status strips
    win = _window_outline()
    P.append(C.cap_plate(_cx_outline(-0.15), 3.28, 0.1, 1, "paint_white", holes=[win], density=0.7, bevel=0.012, name="front_cap"))
    P.append(C.loft([(2.97, win), (3.245, win)], "dark_metal", inward=True, name="window_tunnel"))
    P.append(C.band(win, 3.24, 3.40, 0.0, 0.11, "paint_charcoal", bevel=0.025, name="window_frame"))
    P.append(geo.box((2.3, 0.02, 1.4), U(0, 0.35, 3.14), mat="glass_clear", name="window_glass"))
    visor = [(-1.45, 1.12), (1.45, 1.12), (1.62, 1.3), (1.2, 1.58), (-1.2, 1.58), (-1.62, 1.3)]
    visor = C.fillet_polygon(visor, 0.08, 3)
    vz = geo.prism(visor, 0.26, U(0, 0, 3.38), mat="paint_orange", bevel=0.03, seg=2, name="visor", plane="XZ")
    P.append(vz)
    for sx in (-1, 1):
        cheek = [(sx * 1.25, -1.33), (sx * 1.62, -1.33), (sx * 1.7, -1.0), (sx * 1.7, -0.45), (sx * 1.38, -0.45)]
        if sx < 0:
            cheek = list(reversed(cheek))
        P.append(geo.prism(C.fillet_polygon(cheek, 0.06, 2), 0.18, U(0, 0, 3.34), mat="paint_orange", bevel=0.025, seg=2, name="cheek", plane="XZ"))
        lamp_c = Vector(U(sx * 1.48, -0.88, 3.44))
        P.append(geo.cyl(0.12, 0.08, lamp_c, (90, 0, 0), "paint_charcoal", sides=20, bevel=0.015, name="headlight"))
        P.append(geo.cyl(0.085, 0.02, lamp_c + Vector((0, 0.04, 0)), (90, 0, 0), "emissive_white", sides=20, name="headlight_lens"))
        P += C.light_strip(U(sx * 1.36, -0.2, 3.3), U(sx * 1.36, 0.85, 3.3), 0.05, 0.04, (0, 1, 0), "emissive_cyan")
    P.append(geo.sphere(0.1, U(0, -0.72, 3.3), mat="glass_dark", seg_u=16, seg_v=8, name="sensor"))
    P.append(geo.cyl(0.14, 0.06, U(0, -0.72, 3.29), (90, 0, 0), "paint_charcoal", sides=16, bevel=0.012, name="sensor_ring"))
    # --- roof: beacon mast (the prototype's beacon light sits at (0.8, 2.4, -1.5)), dish, antennas, spine, light bar
    top = CX_Y1 + 0.065
    P.append(geo.cyl(0.11, 0.06, U(0.8, top + 0.02, -1.5), mat="paint_charcoal", sides=16, bevel=0.015, name="mast_base"))
    P.append(geo.cyl(0.035, 0.42, U(0.8, top + 0.24, -1.5), mat="aluminum", sides=12, name="beacon_mast"))
    P.append(geo.sphere(0.075, U(0.8, 2.4, -1.5), mat="emissive_red", seg_u=16, seg_v=8, name="beacon"))
    P.append(geo.torus(0.08, 0.012, U(0.8, 2.4, -1.5), mat="dark_metal", sides=16, ring_sides=5, name="beacon_cage"))
    P.append(geo.cyl(0.05, 0.03, U(0.8, 2.48, -1.5), mat="dark_metal", sides=12, name="beacon_cap"))
    P.append(geo.cyl(0.1, 0.06, U(-0.72, top + 0.02, -2.2), mat="paint_charcoal", sides=16, bevel=0.015, name="dish_base"))
    P.append(geo.cyl(0.045, 0.34, U(-0.72, top + 0.2, -2.2), mat="aluminum", sides=12, name="dish_mast"))
    P += C.dish(Vector(U(-0.72, top + 0.42, -2.2)), Vector((-0.25, -0.45, 1)).normalized(), 0.46, 0.13)
    P += C.antenna_rod(U(-1.0, top, 0.55), (0, 0, 1), 0.85, r=0.01, tip="emissive_cyan")
    P += C.antenna_rod(U(1.05, top, 0.25), (0, 0, 1), 0.5, r=0.009)
    spine = C.fillet_polygon([(-0.38, 0), (0.38, 0), (0.3, 0.16), (-0.3, 0.16)], 0.05, 2)
    P.append(geo.prism(spine, 1.5, U(0, top, -0.25), mat="paint_charcoal", bevel=0.02, seg=2, name="spine", plane="XZ"))
    P.append(geo.box((0.44, 1.2, 0.02), U(0, top + 0.16, -0.25), mat="vent_grille", name="spine_vent"))
    P.append(geo.box((1.4, 0.22, 0.12), U(0, top + 0.05, 2.62), mat="paint_charcoal", bevel=0.03, name="lightbar"))
    P.append(geo.box((1.24, 0.04, 0.07), U(0, top + 0.06, 2.735), mat="emissive_white", name="lightbar_glow"))
    for sx in (-1, 1):
        for t0, t1 in ((-2.8, -1.35), (1.35, 2.35)):
            P += C.handrail(U(sx * 0.72, top, t0), U(sx * 0.72, top, t1), 0.1, 0.022, "paint_yellow")
        # side marker lights at the front corners (red port / cyan starboard)
        P.append(geo.box((0.05, 0.16, 0.12), U(sx * (CX_HW + 0.09), 0.98, 2.94), mat="emissive_red" if sx < 0 else "emissive_cyan", bevel=0.01, name="marker"))
    # --- underside: skids on struts, equipment boxes
    yb = CX_Y0 - 0.05
    for sx in (-1, 1):
        P.append(geo.box((0.14, 5.3, 0.1), (sx * 1.05, 0.0, yb - 0.17), mat="paint_charcoal", bevel=0.04, seg=2, name="skid"))
        for tz in (-2.0, 0.0, 2.0):
            P.append(geo.box((0.08, 0.12, 0.16), (sx * 1.05, tz, yb - 0.06), mat="dark_metal", bevel=0.015, name="skid_strut"))
    P += C.greeble_box(U(0.0, yb - 0.08, 1.2), (0.9, 0.18, 0.6), mat="dark_metal", seed=seed)
    P += C.greeble_box(U(0.0, yb - 0.06, -1.6), (0.7, 0.14, 0.5), mat="paint_charcoal", seed=seed + 1)
    P.append(geo.box((0.3, 0.04, 0.03), U(0, yb - 0.02, 2.6), mat="emissive_amber", name="belly_light"))
    # --- side hatch: cut the doorway through the hull (4 mm oversize, hidden behind the tunnel liner), add the module
    _cut_away(P[1:], geo.prism(_hatch_zy(0.004), 1.1, (2.05, 0, 0), mat="paint_charcoal", name="door_cutter", plane="YZ"))
    P += _hatch_exterior()
    ob = geo.join(P, "capsule_exterior")
    geo.wear_swap(ob, seed, 0.2)
    return ob


def _rear_bulkhead():
    zb = CX_BACK + 0.035          # -3.2: visible face of the back cap
    P = [C.cap_plate(_cx_outline(-0.13), zb, 0.1, -1, "paint_white", density=0.7, bevel=0.012, name="back_cap")]
    # raised charcoal service frame around an inset (worn) panel
    svc = [(x, y - 0.18) for x, y in geo.rounded_rect(1.7, 1.55, 0.16, 4)]
    P.append(C.band(svc, zb - 0.045, zb + 0.01, 0.0, 0.09, "paint_charcoal", bevel=0.018, name="svc_frame"))
    P.append(C.cap_plate(svc, zb - 0.02, 0.03, -1, "paint_white_worn", density=0.5, bevel=0.008, name="svc_panel"))
    for x, y in _along(C.offset_pts(svc, 0.045) + [C.offset_pts(svc, 0.045)[0]], 0.27)[:-1]:
        if abs(y + 0.18) < 0.55 and abs(x) > 0.7:
            continue        # keep the side bars clean for the rails' visual line
        P.append(C.bolt_head(U(x, y, zb - 0.047), (90, 0, 0), 0.014, "steel"))
    # orange service hatch (centre) with a recessed yellow pull handle and a stencil
    sh = [(x, y - 0.45) for x, y in geo.rounded_rect(0.8, 0.62, 0.08, 4)]
    P.append(C.band(sh, zb - 0.034, zb - 0.015, 0.0, 0.035, "paint_charcoal", bevel=0.008, name="svc_hatch_frame"))
    P.append(C.cap_plate(sh, zb - 0.03, 0.02, -1, "paint_orange", density=0.5, bevel=0.008, name="svc_hatch"))
    P += C.handrail(U(-0.2, -0.66, zb - 0.03), U(0.2, -0.66, zb - 0.03), 0.05, 0.015, "paint_yellow", up=(0, -1, 0))
    P.append(geo.box((0.5, 0.004, 0.1), U(0, -0.27, zb - 0.032), mat="marking_chevrons", name="svc_stencil", uv="fit_xz"))
    for sx in (-1, 1):
        for sy in (-0.2, -0.7):
            P.append(C.bolt_head(U(sx * 0.33, sy, zb - 0.032), (90, 0, 0), 0.012, "steel"))
    # hazard band under the hatch
    P.append(geo.box((1.3, 0.006, 0.08), U(0, -0.86, zb - 0.022), mat="hazard_stripes", name="svc_stripe", uv="fit_xz"))
    for sx in (-1, 1):
        # umbilical sockets either side of the service hatch: ring, dark recess, orange dust cap
        c = Vector(U(sx * 0.63, -0.45, zb - 0.03))
        P.append(geo.ring(0.1, 0.06, 0.04, c, (90, 0, 0), "paint_charcoal", sides=24, bevel=0.008, name="umbilical_ring"))
        P.append(geo.cyl(0.062, 0.02, c + Vector((0, 0.005, 0)), (90, 0, 0), "dark_metal", sides=24, name="umbilical_recess"))
        P.append(geo.cyl(0.048, 0.035, c + Vector((0, -0.01, 0)), (90, 0, 0), "paint_orange", sides=20, bevel=0.008, name="umbilical_cap"))
        # cyan status strips, vertical yellow rails, warm warning lamps beside the camera
        P += C.light_strip(U(sx * 1.36, -0.95, zb + 0.005), U(sx * 1.36, 0.55, zb + 0.005), 0.06, 0.04, (0, -1, 0), "emissive_cyan")
        P += C.handrail(U(sx * 1.08, -0.7, zb), U(sx * 1.08, 0.38, zb), 0.08, 0.02, "paint_yellow", up=(0, -1, 0))
        lc = Vector(U(sx * 0.5, 1.02, zb - 0.025))
        P.append(geo.box((0.26, 0.05, 0.1), lc, mat="paint_charcoal", bevel=0.015, name="warn_lamp_housing"))
        P.append(geo.box((0.2, 0.02, 0.05), lc + Vector((0, -0.022, 0)), mat="emissive_amber", name="warn_lamp"))
    # upper half of the inset panel (asymmetric): a wide vent grille on the left, a power / data port block on the right
    P.append(geo.box((0.78, 0.02, 0.22), U(-0.3, 0.32, zb - 0.03), mat="paint_charcoal", bevel=0.008, name="vent_surround"))
    P.append(geo.box((0.7, 0.012, 0.15), U(-0.3, 0.32, zb - 0.04), mat="vent_grille", name="rear_vent", uv="fit_xz"))
    P.append(geo.box((0.36, 0.05, 0.3), U(0.5, 0.28, zb - 0.04), mat="paint_charcoal", bevel=0.015, name="port_block"))
    for k, px in enumerate((0.41, 0.5, 0.59)):
        c = Vector(U(px, 0.33, zb - 0.066))
        P.append(geo.ring(0.032, 0.02, 0.012, c, (90, 0, 0), "dark_metal", sides=16, name="data_port"))
        P.append(geo.cyl(0.021, 0.006, c + Vector((0, 0.004, 0)), (90, 0, 0), "plastic_dark", sides=16, name="data_port_socket"))
    P.append(geo.box((0.26, 0.004, 0.05), U(0.5, 0.2, zb - 0.066), mat="marking_panel_lines", name="port_label", uv="fit_xz"))
    P.append(geo.box((0.06, 0.006, 0.06), U(0.5, 0.405, zb - 0.066), mat="paint_yellow", bevel=0.004, name="port_tab"))
    # docking / rear-view camera pod at the top centre
    cam = Vector(U(0, 1.05, zb - 0.035))
    P.append(geo.box((0.3, 0.03, 0.26), cam + Vector((0, 0.02, 0)), mat="paint_charcoal", bevel=0.012, name="cam_plate"))
    P.append(geo.cyl(0.1, 0.07, cam, (90, 0, 0), "paint_charcoal", sides=24, bevel=0.012, name="cam_housing"))
    P.append(geo.ring(0.078, 0.06, 0.02, cam + Vector((0, -0.04, 0)), (90, 0, 0), "dark_metal", sides=24, name="cam_ring"))
    P.append(geo.cyl(0.062, 0.012, cam + Vector((0, -0.036, 0)), (90, 0, 0), "glass_dark", sides=24, name="cam_lens"))
    P.append(geo.box((0.26, 0.08, 0.025), cam + Vector((0, -0.025, 0.115)), mat="paint_charcoal", bevel=0.008, name="cam_hood"))
    P.append(geo.sphere(0.014, cam + Vector((0.13, -0.02, -0.06)), mat="emissive_red", seg_u=10, seg_v=6, name="cam_tally"))
    return P


def _hatch_exterior():
    """Side hatch frame on the hull (right side, +x): tunnel liner, gasket seat, orange collar, heavy charcoal U frame,
    sill + step, fixed hinge brackets with pins, outer control panel, rails, floodlights, stripes, bolts, sockets."""
    P = []
    z0, z1, ytop = H_FRAME
    yb = H_SILL_BOTTOM
    # through-tunnel liner from the interior trim (x = 1.62) to the seat; the floor is the sill tread below
    # (solid band, so the cavity behind it stays closed). The seat is set back 2 cm from the jamb so the door's
    # pressure plug clears it while swinging out (the plug's aft edge first moves aft, then outward).
    P.append(_sband(_hatch_u_zy(0.0, H_Y0), HX_WALL, 2.08, 0.0, 0.055, "dark_metal", bevel=0.0, closed=False, name="hatch_tunnel"))
    P.append(_sband(_hatch_u_zy(0.0, yb), 2.08, HX_SEAT, 0.02, 0.07, "rubber_seal", bevel=0.006, closed=False, name="hatch_seat"))
    P.append(_sband(_hatch_u_zy(0.0, yb), 1.70, HX_SKIN, 0.05, 0.13, "paint_orange", bevel=0.016, closed=False, name="hatch_collar"))
    P.append(_sslab(_u_frame_zy(0.125, z0, z1, ytop, 0.42, yb), HX_RIM, HX_RIM - 1.64, "paint_charcoal", bevel=0.026,
                    name="hatch_frame"))
    # inner lip ring of the frame (a second, thinner charcoal layer just outside the collar)
    P.append(_sband(_hatch_u_zy(0.0, yb), HX_RIM - 0.01, HX_RIM + 0.018, 0.125, 0.165, "dark_metal", bevel=0.008, closed=False,
                    name="hatch_lip"))
    # sill block + tread (top flush with the cabin floor y = -1.2) and the lower outer step
    zc, zw = (z0 + z1) / 2, z1 - z0
    P.append(geo.box((2.12 - HX_WALL, zw, 0.165), U((HX_WALL + 2.12) / 2, -1.2975, zc), mat="paint_charcoal", bevel=0.012, name="sill"))
    P.append(geo.box((2.12 - HX_WALL, H_Z1 - H_Z0, 0.015), U((HX_WALL + 2.12) / 2, -1.2075, H_ZC), mat="floor_plate",
                     bevel=0.003, name="sill_tread"))
    P.append(geo.box((0.17, zw + 0.04, 0.145), U(2.185, -1.3275, zc), mat="paint_charcoal", bevel=0.02, name="step"))
    P.append(geo.box((0.006, zw - 0.06, 0.1), U(2.271, -1.33, zc), mat="hazard_stripes", name="step_stripe", uv="fit_yz"))
    # hazard stripes on the frame's side bars
    P.append(geo.box((0.006, 0.11, 0.9), U(HX_RIM + 0.003, -0.69, -1.23), mat="hazard_stripes", name="frame_stripe", uv="fit_yz"))
    P.append(geo.box((0.006, 0.1, 0.84), U(HX_RIM + 0.003, -0.1, 0.32), mat="hazard_stripes", name="frame_stripe", uv="fit_yz"))
    # bolts around the frame (skipping rails, panel, stripes, hinge plates and the indicator strip)
    for z, y in _along(_hatch_u_zy(0.25, H_Y0 - 0.02), 0.2):
        if (z > 0.2 and y < 0.85) or (z < -1.1 and y < 0.42) or (y > 0.95 and -0.82 < z < -0.08):
            continue
        P.append(_xbolt(HX_RIM + 0.004, y, z, 1, 0.015))
    # fixed hinge: base plates on the forward frame bar, brackets, knuckles above/below the door's, pins
    hx, _hy, hz = HINGE
    for yh in HINGE_YS:
        P.append(geo.box((0.03, 0.15, 0.42), U(HX_RIM + 0.01, yh, 0.31), mat="paint_charcoal", bevel=0.01, name="hinge_base"))
        for dy in (-0.15, 0.15):
            for dz in (0.255, 0.365):
                P.append(_xbolt(HX_RIM + 0.026, yh + dy, dz, 1, 0.011))
        for sy in (-1, 1):
            yk = yh + sy * 0.1225
            P.append(geo.cyl(0.045, 0.095, U(hx, yk, hz), mat="paint_charcoal", sides=20, bevel=0.01, name="hinge_knuckle"))
            br = C.fillet_polygon([(2.362, 0.125), (2.375, 0.2), (2.3, 0.355), (2.225, 0.375), (2.225, 0.245), (2.29, 0.165)], 0.02, 2)
            P.append(geo.prism(br, 0.075, (0, 0, yk), mat="paint_charcoal", bevel=0.01, name="hinge_bracket", plane="XY"))
        P.append(geo.cyl(0.016, 0.42, U(hx, yh, hz), mat="steel", sides=12, name="hinge_pin"))
        for sy in (-1, 1):
            P.append(geo.cyl(0.024, 0.02, U(hx, yh + sy * 0.215, hz), mat="steel", sides=12, bevel=0.005, name="pin_cap"))
    # outer control panel just aft of the door (on the frame's aft bar), facing +x
    pz, py = -1.28, 0.11
    P.append(geo.box((0.24, 0.24, 0.5), U(2.17, py, pz), mat="paint_charcoal", bevel=0.03, seg=3, name="ext_panel"))
    P.append(geo.box((0.012, 0.17, 0.42), U(2.292, py, pz), mat="dark_metal", bevel=0.004, name="ext_panel_face"))
    P.append(geo.box((0.012, 0.15, 0.1), U(2.299, 0.17, pz), mat="screen_cyan", name="ext_panel_screen", uv="fit_yz"))
    P.append(geo.box((0.05, 0.19, 0.016), U(2.31, 0.235, pz), mat="paint_charcoal", bevel=0.005, name="ext_panel_hood"))
    P.append(geo.box((0.008, 0.14, 0.07), U(2.299, 0.035, pz), mat="led_strip", name="ext_panel_keys", uv="fit_yz"))
    for k, (dz, m) in enumerate(((-0.045, "paint_yellow"), (0.045, "paint_red"))):
        P.append(geo.cyl(0.022, 0.025, U(2.302, -0.07, pz + dz), (0, 90, 0), m, sides=16, bevel=0.005, name="ext_panel_btn"))
    P += _socket("outer_panel")
    # aft vertical grab rail on the frame bar, floodlights above the door, indicator strip socket
    P += C.handrail(U(HX_RIM, -1.0, -1.23), U(HX_RIM, -0.28, -1.23), 0.09, 0.022, "paint_yellow", up=(1, 0, 0))
    for fz in (-1.06, 0.16):
        c = Vector(U(2.13, ytop + 0.07, fz))
        P.append(geo.box((0.06, 0.1, 0.09), c + Vector((-0.03, 0, -0.05)), mat="dark_metal", bevel=0.01, name="flood_mount"))
        P.append(geo.box((0.15, 0.16, 0.08), c, (0, 30, 0), "paint_charcoal", bevel=0.02, name="flood_housing"))
        n = Vector((math.cos(math.radians(30)), 0, -math.sin(math.radians(30))))
        P.append(geo.box((0.012, 0.12, 0.05), c + n * 0.074, (0, 30, 0), "emissive_white", name="flood_lens"))
    P += _socket("outer_strip")
    return P


@family("Capsule_HatchDoor", "Vessels", "capsule:hatch_door", variants=1, budget=(2000, 12000), pivot=None, lods=(1.0, 0.5),
        views=((62, 12), (242, 12)), render_res=(640, 720),
        notes="Side hatch door leaf (plug door). Origin = hinge point H = capsule-local Unity (2.33, -0.175, 0.14), axes = capsule "
              "axes: placed at H with identity rotation it is CLOSED; opening = rotation about local +Y by a NEGATIVE angle "
              "(0 .. -105 deg). Status lens socket on the outer face (door-local (-0.146, 0.275, -0.94), normal +x).")
def capsule_hatch_door(v, seed):
    """Built in capsule space (closed pose), then moved so the hinge point is the origin."""
    P = []
    port = _circle_zy(H_ZC, 0.30, 0.15, 28)
    # outer skin (flush with the orange collar, 4 cm overlap flange), pressure plug (fits the opening with 12 mm
    # clearance, 11 cm deep), gaskets, inner liner panel
    P.append(_sslab(_hatch_zy(0.04), HX_SKIN, 0.04, "paint_white", holes=[port], bevel=0.008, name="door_skin"))
    P.append(_sband(_hatch_zy(0.0), HX_SKIN - 0.005, HX_SKIN + 0.02, -0.07, 0.035, "paint_charcoal", bevel=0.01, name="door_border"))
    # stepped plug: outer step 12 mm inside the jamb, inner step 25 mm (clears the jamb on the swing, see HINGE)
    plug = _hatch_zy(-0.012, bottom=H_Y0 + 0.012)
    P.append(_sslab(plug, 2.13, 0.06, "paint_charcoal", holes=[port], bevel=0.01, name="door_plug"))
    P.append(_sslab(_hatch_zy(-0.026, bottom=H_Y0 + 0.014), 2.072, 0.052, "paint_charcoal", holes=[port], bevel=0.012, name="door_plug_in"))
    P.append(_sband(plug, 2.09, 2.124, -0.004, 0.009, "rubber_seal", bevel=0.004, name="plug_gasket"))
    P.append(_sband(_hatch_zy(0.0), 2.128, 2.136, 0.0, 0.03, "rubber_seal", bevel=0.002, name="skin_gasket"))
    P.append(_sslab(_hatch_zy(-0.09, bottom=H_Y0 + 0.09), 2.005, 0.02, "paint_white_worn", facing=-1, holes=[port], bevel=0.008,
                    name="door_inner"))
    # round viewport: tube through the door, glass, bolted outer bezel, inner ring
    pc = Vector(U(2.0, 0.30, H_ZC))
    P.append(geo.ring(0.152, 0.128, 0.2, pc + Vector((0.095, 0, 0)), (0, 90, 0), "dark_metal", sides=28, name="port_tube"))
    P.append(geo.cyl(0.13, 0.01, pc + Vector((0.1, 0, 0)), (0, 90, 0), "glass_clear", sides=28, name="port_glass"))
    P.append(geo.lathe([(0.128, -0.012), (0.19, -0.012), (0.19, 0.012), (0.17, 0.026), (0.128, 0.026), (0.128, -0.012)], pc + Vector((0.185, 0, 0)),
                       (0, 90, 0), "paint_charcoal", 28, "port_bezel", close_start=False, close_end=False))
    P.append(geo.ring(0.17, 0.128, 0.02, pc + Vector((0.0, 0, 0)), (0, 90, 0), "paint_charcoal", sides=28, bevel=0.004, name="port_ring_in"))
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        P.append(_xbolt(2.212, 0.30 + math.sin(a) * 0.16, H_ZC + math.cos(a) * 0.16, 1, 0.01))
    # outer face: raised inner panel, orange lever plate, locking lever (pointing at the hinge = locked), pull handle,
    # hazard band, stencils, status socket
    P.append(_sslab(_hatch_zy(-0.13, bottom=H_Y0 + 0.3), HX_SKIN + 0.008, 0.012, "paint_white_worn", holes=[_circle_zy(H_ZC, 0.30, 0.2, 28)],
                    bevel=0.005, name="door_panel"))
    lp = [(z - 0.7, y - 0.05) for z, y in geo.rounded_rect(0.36, 0.18, 0.05, 3)]
    P.append(_sslab(lp, HX_SKIN + 0.014, 0.01, "paint_orange", bevel=0.004, name="lever_plate"))
    P.append(geo.cyl(0.055, 0.03, U(2.185, -0.05, -0.80), (0, 90, 0), "paint_charcoal", sides=20, bevel=0.008, name="lever_boss"))
    P.append(geo.cyl(0.03, 0.03, U(2.21, -0.05, -0.80), (0, 90, 0), "steel", sides=16, bevel=0.006, name="lever_hub"))
    P.append(geo.box((0.03, 0.3, 0.05), U(2.225, -0.05, -0.66), mat="paint_yellow", bevel=0.012, name="lever"))
    P.append(geo.box((0.04, 0.09, 0.06), U(2.228, -0.05, -0.53), mat="rubber_grip", bevel=0.015, name="lever_grip"))
    P += C.handrail(U(HX_SKIN, -0.64, -0.82), U(HX_SKIN, -0.3, -0.82), 0.055, 0.016, "paint_yellow", up=(1, 0, 0))
    P.append(geo.box((0.006, H_Z1 - H_Z0 - 0.16, 0.13), U(HX_SKIN + 0.003, -1.055, H_ZC), mat="hazard_stripes", name="door_stripe", uv="fit_yz"))
    P.append(geo.box((0.006, 0.36, 0.11), U(HX_SKIN + 0.011, -0.82, -0.55), mat="marking_chevrons", name="door_stencil", uv="fit_yz"))
    P.append(geo.box((0.006, 0.3, 0.05), U(HX_SKIN + 0.011, 0.62, H_ZC - 0.12), mat="marking_panel_lines", name="door_tag", uv="fit_yz"))
    P += _socket("door_outer")
    # bolts on the raised border
    for z, y in _along(_hatch_zy(-0.0175) + [_hatch_zy(-0.0175)[0]], 0.17):
        if any(abs(y - yh) < 0.12 for yh in HINGE_YS) and z > -0.4:
            continue
        P.append(_xbolt(HX_SKIN + 0.021, y, z, 1, 0.011))
    # inner face: lever, pull handle, hazard band
    P.append(geo.cyl(0.05, 0.03, U(1.995, -0.05, -0.80), (0, -90, 0), "paint_charcoal", sides=20, bevel=0.008, name="lever_boss_in"))
    P.append(geo.box((0.03, 0.28, 0.045), U(1.972, -0.05, -0.67), mat="paint_yellow", bevel=0.012, name="lever_in"))
    P.append(geo.box((0.04, 0.08, 0.055), U(1.968, -0.05, -0.55), mat="rubber_grip", bevel=0.014, name="lever_grip_in"))
    P += C.handrail(U(2.005, -0.64, -0.82), U(2.005, -0.3, -0.82), 0.05, 0.016, "paint_yellow", up=(-1, 0, 0))
    P.append(geo.box((0.006, H_Z1 - H_Z0 - 0.3, 0.1), U(2.002, -0.98, H_ZC), mat="hazard_stripes", name="door_stripe_in", uv="fit_yz"))
    # hinge side: knuckles on the axis (between the hull's fixed knuckles), gooseneck arms, bolted arm plates
    hx, _hy, hz = HINGE
    arm = [(2.362, 0.112), (2.35, 0.03), (2.3, -0.08), (2.245, -0.3), (2.19, -0.3), (2.19, -0.1), (2.255, 0.0), (2.298, 0.112)]
    arm = C.fillet_polygon(arm, [0.0, 0.03, 0.05, 0.03, 0.01, 0.03, 0.05, 0.0], 2)
    for yh in HINGE_YS:
        P.append(geo.ring(0.045, 0.019, 0.13, U(hx, yh, hz), (0, 0, 0), "paint_charcoal", sides=20, bevel=0.006, name="door_knuckle"))
        P.append(geo.prism(arm, 0.11, (0, 0, yh), mat="paint_charcoal", bevel=0.012, name="hinge_arm", plane="XY"))
        P.append(geo.box((0.022, 0.3, 0.17), U(HX_SKIN + 0.011, yh, -0.17), mat="dark_metal", bevel=0.006, name="arm_plate"))
        for dz in (-0.29, -0.05):
            for dy in (-0.07, 0.07):
                P.append(_xbolt(HX_SKIN + 0.023, yh + dy, dz, 1, 0.01))
    ob = geo.join(P, "hatch_door")
    geo.wear_swap(ob, seed, 0.12)
    hb = Vector(U(*HINGE))
    geo.transform(ob, loc=(-hb.x, -hb.y, -hb.z))
    return ob



def _thruster_pod(base, nrm, r):
    """Round side thruster pod (art board): charcoal mount, orange rounded housing, recessed cyan ring and hub."""
    n = Vector(nrm)
    rot = C.orient_to(n)
    housing = [(r + 0.02, 0.07), (r + 0.035, 0.16), (r + 0.02, 0.27), (r - 0.03, 0.33), (r - 0.12, 0.345), (r - 0.165, 0.31),
               (r - 0.175, 0.12), (r - 0.1, 0.07), (r + 0.02, 0.07)]
    parts = [geo.cyl(r + 0.07, 0.08, base + n * 0.04, rot, "paint_charcoal", sides=32, bevel=0.015, seg=2, name="pod_mount"),
             geo.lathe(housing, base, rot, "paint_orange", 32, "pod_housing", close_start=False, close_end=False)]
    parts.append(geo.cyl(r - 0.16, 0.04, base + n * 0.12, rot, "dark_metal", sides=32, name="pod_recess"))
    parts.append(geo.cyl(0.16, 0.16, base + n * 0.2, rot, "paint_charcoal", sides=24, bevel=0.02, seg=2, name="pod_hub"))
    parts.append(geo.torus(r - 0.27, 0.032, base + n * 0.2, rot, "emissive_cyan", sides=32, ring_sides=6, name="pod_glow"))
    parts.append(geo.cyl(0.085, 0.015, base + n * 0.285, rot, "emissive_cyan", sides=20, name="pod_core"))
    for k in range(6):
        a = 2 * math.pi * (k + 0.5) / 6
        side = n.orthogonal().normalized()
        side2 = n.cross(side)
        p = base + n * 0.05 + (side * math.cos(a) + side2 * math.sin(a)) * (r + 0.03)
        parts.append(geo.cyl(0.018, 0.02, p, C.orient_to(n), "steel", sides=6, name="pod_bolt"))
    return parts

# =====================================================================================
# Capsule interior: curved lining with padded bays, ribs, cove + ceiling lights, life support, storage
# =====================================================================================

# Cabin cross-section (Unity x, y): flat floor, straight walls, big rounded chamfers to the ceiling.
# Everything stays inside |x| < 1.6, y in [-1.2, 1.4]; the walls only gain a few centimetres of lining.
CAB_PTS = [(0.0, -1.2), (1.6, -1.2), (1.6, 0.72), (1.02, 1.4), (-1.02, 1.4), (-1.6, 0.72), (-1.6, -1.2)]
CAB_RIBS = (-2.92, -1.46, 0.0, 1.46, 2.92)


def _cab_outline():
    return C.fillet_polygon(CAB_PTS, [0, 0.05, 0.2, 0.16, 0.16, 0.2, 0.05], 3, skip=(0,))


def _cab_corner_s(prof):
    out = []
    for k in range(6):
        i = 1 + k * 4
        out.append((prof.s[i + 1] + prof.s[i + 2]) / 2.0)
    return out


def _mir(prof, outline, side):
    """Right-hand (s, t) outline -> the same shape on the given side of a symmetric profile."""
    if side == 1:
        return outline
    return [(prof.length - s, t) for s, t in reversed(outline)]


@family("Capsule_Interior", "Vessels", "capsule:interior", variants=1, budget=(15000, 60000), pivot=None, lods=(1.0,),
        views=((20, 20), (200, 25)), render_res=(720, 520),
        notes="Cabin lining. Warm emissive: ceiling lamps at Unity (0, 1.34, +-0.73 / +-2.19), cove strips along x = +-1.5, y = 0.78. "
              "Side hatch bay on the right wall z -1.39..0.40 (doorway z -1.0..0.1, y -1.2..0.85); amber door lamp (1.44, 1.08, -0.45), "
              "soffit downlight (1.22, 1.13, -0.45).")
def capsule_interior(v, seed):
    P = []
    out = _cab_outline()
    prof = C.Profile(out)
    L = prof.length
    k1, k2, k3, k4, k5, k6 = _cab_corner_s(prof)
    s_y = lambda y: prof.project((1.6, y))   # right-wall arc length at height y
    # dark backing skin behind everything (shows in the panel gaps); open over the hatch bay (sections at the bay
    # ends + a profile point on the right chamfer at the soffit height bound the deleted faces)
    bz0, bz1, by1 = H_BAY
    so = _insert_y(out, 8, 9, by1 + 0.01, out)
    skin = C.loft([(-3.0, so), (bz0 + 0.005, so), (bz1 - 0.005, so), (3.0, so)], "dark_metal", inward=True, name="skin")
    geo.delete_faces_where(skin, lambda c: c.x > 1.3 and bz0 < c.y < bz1 and -1.175 < c.z < by1)
    P.append(skin)
    bays = [(CAB_RIBS[i] + 0.085, CAB_RIBS[i + 1] - 0.085) for i in range(4)]
    # --- ribs: charcoal frames following the cross-section from floor to floor, orange brackets at the cove
    for z in CAB_RIBS:
        P.append(C.conform_plate(prof, C.st_rect(k1 + 0.04, k6 - 0.04, z - 0.065, z + 0.065, 0.02), -0.085, 0.1,
                                 "paint_charcoal", visible=-1, bevel=0.02, step=0.35, name="rib"))
        for side in (1, -1):
            o = _mir(prof, C.st_rect(k2 - 0.16, k2 + 0.12, z - 0.075, z + 0.075, 0.03), side)
            P.append(C.conform_plate(prof, o, -0.1, 0.03, "paint_orange", visible=-1, bevel=0.01, name="rib_bracket"))
    # --- wall bays (right side = +x). Some bays are replaced by equipment backplates.
    special = {(1, 0): "o2", (1, 1): "o2", (1, 2): "shelf", (-1, 2): "eva", (-1, 3): "locker"}
    s_kick0, s_kick1 = s_y(-1.16), s_y(-0.74)
    s_pad0, s_pad1 = s_y(-0.68), s_y(0.5)
    s_cove0, s_cove1 = s_y(0.56), k2 + 0.1
    for side in (1, -1):
        for bi, (t0, t1) in enumerate(bays):
            kind = special.get((side, bi))
            P.append(C.conform_plate(prof, _mir(prof, C.st_rect(s_kick0, s_kick1, t0, t1, 0.03), side), -0.035, 0.05,
                                     "paint_charcoal", visible=-1, bevel=0.012, name="kick"))
            if kind is None:
                # padded quilted panel, two cushions per bay
                tm = (t0 + t1) / 2
                for a, b in ((t0, tm - 0.02), (tm + 0.02, t1)):
                    P.append(C.conform_plate(prof, _mir(prof, C.st_rect(s_pad0, s_pad1, a, b, 0.09), side), -0.08, 0.08,
                                             "insulation_white", visible=-1, bevel=0.035, seg=3, name="pad"))
            elif kind in ("o2", "eva", "shelf", "locker"):
                P.append(C.conform_plate(prof, _mir(prof, C.st_rect(s_pad0, s_pad1, t0, t1, 0.04), side), -0.03, 0.04,
                                         "paint_charcoal" if kind != "locker" else "dark_metal", visible=-1, bevel=0.01, name="backplate"))
            # upper chamfer panels (white, every other one with a vent)
            mat = "vent_grille" if (bi + (side > 0)) % 2 == 0 else "paint_white"
            P.append(C.conform_plate(prof, _mir(prof, C.st_rect(s_cove1 + 0.04, k3 - 0.06, t0, t1, 0.05), side), -0.04, 0.05,
                                     "paint_white", visible=-1, bevel=0.014, name="upper"))
            if mat == "vent_grille":
                tm = (t0 + t1) / 2
                sm = (s_cove1 + k3) / 2
                P.append(C.conform_plate(prof, _mir(prof, C.st_rect(sm - 0.07, sm + 0.07, tm - 0.45, tm + 0.45, 0.03), side), -0.05,
                                         0.02, "vent_grille", visible=-1, bevel=0.005, name="vent"))
        # cove light channel along the whole wall (warm indirect light under the chamfer)
        for (t0, t1) in bays:
            P.append(C.conform_plate(prof, _mir(prof, C.st_rect(s_cove0, s_cove1, t0, t1, 0.02), side), -0.045, 0.05,
                                     "paint_charcoal", visible=-1, bevel=0.01, name="cove"))
            P.append(C.conform_plate(prof, _mir(prof, C.st_rect(s_cove0 + 0.05, s_cove1 - 0.07, t0 + 0.04, t1 - 0.04, 0.01), side),
                                     -0.05, 0.01, "emissive_amber", visible=-1, bevel=0.0, name="cove_light"))
        # cable tray + conduit along the floor edge
        x = side * 1.5
        P.append(geo.box((0.12, 5.9, 0.07), (x, 0, -1.135), mat="paint_charcoal", bevel=0.015, name="tray"))
        for k, (dy, m) in enumerate(((0.0, "paint_orange"), (0.045, "rubber"))):
            P.append(geo.cyl(0.018, 5.8, (x - side * (0.02 + 0.04 * k), 0, -1.08 + dy * 0.2), (90, 0, 0), m, sides=8, name="conduit"))
    # --- ceiling: panels either side of a lamp channel, one warm lamp per bay
    s_mid = (k3 + k4) / 2
    for (t0, t1) in bays:
        for a, b in ((k3 + 0.05, s_mid - 0.3), (s_mid + 0.3, k4 - 0.05)):
            P.append(C.conform_plate(prof, C.st_rect(a, b, t0, t1, 0.05), -0.035, 0.05, "paint_white", visible=-1, bevel=0.014, name="ceil"))
        P.append(C.conform_plate(prof, C.st_rect(s_mid - 0.27, s_mid + 0.27, t0, t1, 0.04), -0.06, 0.07, "paint_charcoal", visible=-1,
                                 bevel=0.018, name="lamp_housing"))
        P.append(C.conform_plate(prof, C.st_rect(s_mid - 0.19, s_mid + 0.19, t0 + 0.07, t1 - 0.07, 0.04), -0.065, 0.01,
                                 "emissive_amber", visible=-1, bevel=0.0, name="lamp"))
    # --- floor: grating walkway with LED guide dots, tread plates at the sides, trims
    P += geo.panel_grid(1.1, 5.9, 0.59, (0, 0, -1.191), "floor_grating", thickness=0.022)
    for sx in (-1, 1):
        P += geo.panel_grid(0.86, 5.9, 0.59, (sx * 1.0, 0, -1.19), "floor_plate", thickness=0.02)
        P.append(geo.box((0.05, 5.9, 0.03), (sx * 0.575, 0, -1.19), mat="paint_charcoal", bevel=0.008, name="trim"))
        for k in range(8):
            P.append(geo.box((0.03, 0.08, 0.01), (sx * 0.575, -2.6 + k * 0.74, -1.172), mat="emissive_amber", name="led"))
    # --- back wall (z = -3): a full wall now (the hatch moved to the right side): storage rack, extinguisher,
    # vent, wall lamp, cyan strips. Nothing protrudes more than 0.23 m (z <= -2.74); the cargo bin corner
    # (left, near the floor, z ~ -2.55) stays free.
    P.append(C.cap_plate(out, -2.965, 0.05, 1, "paint_white", density=0.5, bevel=0.01, name="back_wall"))
    for sx in (-1, 1):
        P += C.light_strip(U(sx * 1.25, -0.6, -2.95), U(sx * 1.25, 0.5, -2.95), 0.04, 0.03, (0, 1, 0), "emissive_cyan")
    P.append(geo.box((1.0, 0.1, 0.06), U(0, 1.02, -2.93), mat="paint_charcoal", bevel=0.02, name="wall_lamp_housing"))
    P.append(geo.box((0.86, 0.02, 0.03), U(0, 1.0, -2.875), mat="emissive_amber", name="wall_lamp"))
    P += _back_rack(seed)
    # --- front wall (z = +3) with the window: deep charcoal trim, cyan strips
    win = [(x, y + 0.35) for x, y in geo.rounded_rect(2.2, 1.3, 0.16, 4)]
    P.append(C.cap_plate(out, 2.965, 0.05, -1, "paint_white", holes=[win], density=0.5, bevel=0.01, name="front_wall"))
    P.append(C.band(win, 2.88, 2.99, 0.0, 0.1, "paint_charcoal", bevel=0.02, name="win_trim"))
    for sx in (-1, 1):
        P += C.light_strip(U(sx * 1.32, -0.15, 2.95), U(sx * 1.32, 0.95, 2.95), 0.04, 0.03, (0, -1, 0), "emissive_cyan")
    # --- right wall, aft bay: life support (two O2 tanks, regulator between the tanks and the hatch, pipes)
    w = 1.6
    t_z = (-2.56, -2.14)
    for k, (z, mat) in enumerate(((t_z[0], "paint_blue"), (t_z[1], "paint_white"))):
        xc = w - 0.2
        tank = [(0.0, -0.78), (0.13, -0.78), (0.16, -0.72), (0.16, 0.12), (0.12, 0.22), (0.05, 0.26), (0.0, 0.26)]
        P.append(geo.lathe(tank, (xc, z, 0), (0, 0, 0), mat, 24, "o2_tank"))
        for yy in (-0.6, 0.0):
            P.append(geo.ring(0.168, 0.155, 0.05, (xc, z, yy), mat="paint_charcoal", sides=24, name="tank_strap"))
            P.append(geo.box((0.1, 0.06, 0.05), (w - 0.04, z, yy), mat="paint_yellow", bevel=0.012, name="cradle"))
        P.append(geo.cyl(0.035, 0.08, (xc, z, 0.3), mat="steel", sides=10, name="valve"))
        P.append(geo.cyl(0.05, 0.015, (xc, z, 0.35), mat="paint_red", sides=12, name="valve_knob"))
        P.append(geo.box((0.08, 0.3, 0.04), (xc, z, -0.4), mat="marking_chevrons", name="tank_label", uv="fit_yz"))
    rz = -1.76      # regulator: between the white tank (z -2.14) and the rib at z -1.46 (hatch bay starts at -1.39)
    P.append(geo.box((0.22, 0.34, 0.52), (w - 0.13, rz, 0.02), mat="paint_charcoal", bevel=0.035, seg=2, name="regulator"))
    P.append(geo.box((0.02, 0.24, 0.2), (w - 0.245, rz, 0.11), mat="screen_cyan", name="o2_screen", uv="fit_yz"))
    P.append(geo.box((0.02, 0.24, 0.05), (w - 0.245, rz, -0.07), mat="led_strip", name="o2_buttons", uv="fit_yz"))
    for zz in (rz - 0.08, rz + 0.08):
        P.append(geo.cyl(0.04, 0.03, (w - 0.25, zz, -0.165), (0, 90, 0), "dark_metal", sides=16, name="gauge"))
        P.append(geo.cyl(0.031, 0.01, (w - 0.267, zz, -0.165), (0, 90, 0), "emissive_cyan", sides=16, name="gauge_face"))
    for k, z0 in enumerate(t_z):
        P.append(geo.sweep([(w - 0.2, z0, 0.33), (w - 0.2, z0, 0.42), (w - 0.12, z0 + 0.16, 0.47 - k * 0.03), (w - 0.1, rz - 0.06 + k * 0.08, 0.42),
                            (w - 0.1, rz - 0.04 + k * 0.08, 0.28)], 0.018, "aluminum", sides=8, smooth=3))
    P.append(geo.sweep([(w - 0.1, rz + 0.1, -0.22), (w - 0.07, rz + 0.15, -0.4), (w - 0.06, rz + 0.16, -1.0), (w - 0.06, rz + 0.16, -1.1)],
                       0.022, "rubber", sides=8))
    for zz in (rz - 0.08, rz + 0.06):
        P.append(geo.cyl(0.06, 0.22, (w - 0.1, zz, -0.5), (0, 0, 0), "paint_white", sides=14, bevel=0.015, name="filter"))
        P.append(geo.ring(0.064, 0.055, 0.03, (w - 0.1, zz, -0.44), mat="paint_orange", sides=14, name="filter_band"))
    # --- right wall: open storage shelf unit (bay 3, starts forward of the hatch bay) with props, warm under-shelf strips
    z0, z1 = 0.52, 1.34
    for zz in (z0, z1):
        P.append(geo.box((0.36, 0.04, 1.7), (w - 0.2, zz, -0.33), mat="paint_charcoal", bevel=0.012, name="shelf_side"))
    for k, yy in enumerate((-1.02, -0.5, 0.0, 0.5)):
        P.append(geo.box((0.34, z1 - z0, 0.03), (w - 0.2, (z0 + z1) / 2, yy), mat="dark_metal", bevel=0.008, name="shelf"))
        P.append(geo.box((0.025, z1 - z0, 0.05), (w - 0.375, (z0 + z1) / 2, yy + 0.01), mat="paint_orange", bevel=0.006, name="shelf_lip"))
        if k > 0:
            P.append(geo.box((0.02, z1 - z0 - 0.1, 0.012), (w - 0.33, (z0 + z1) / 2, yy - 0.022), mat="emissive_amber", name="shelf_light"))
    rng = random.Random(seed)
    # bottom shelf: crate + case; middle: toolbox, canisters; top: jars and a small box
    P.append(geo.box((0.3, 0.36, 0.36), (w - 0.2, 0.76, -0.82), mat="paint_charcoal", bevel=0.03, seg=2, name="crate"))
    P.append(geo.box((0.31, 0.04, 0.04), (w - 0.2, 0.76, -0.66), mat="paint_yellow", bevel=0.008, name="crate_band"))
    P.append(geo.box((0.26, 0.34, 0.3), (w - 0.2, 1.13, -0.85), mat="paint_white", bevel=0.03, seg=2, name="case"))
    P.append(geo.box((0.27, 0.1, 0.05), (w - 0.2, 1.13, -0.72), mat="paint_charcoal", bevel=0.01, name="case_latch"))
    P.append(geo.box((0.26, 0.34, 0.2), (w - 0.2, 0.74, -0.38), mat="paint_orange", bevel=0.03, seg=2, name="toolbox"))
    P += C.handrail((w - 0.2, 0.64, -0.28), (w - 0.2, 0.84, -0.28), 0.06, 0.012, "paint_charcoal")
    for k, zz in enumerate((1.0, 1.13, 1.26)):
        P.append(geo.cyl(0.055, 0.24 - k * 0.03, (w - 0.2, zz, -0.37 - k * 0.015), mat=["paint_white", "paint_blue", "paint_white"][k], sides=14,
                         bevel=0.015, name="canister"))
        P.append(geo.cyl(0.04, 0.025, (w - 0.2, zz, -0.24 - k * 0.03), mat="paint_charcoal", sides=12, name="cap"))
    for k in range(3):
        zz = 0.62 + k * 0.13
        h = rng.uniform(0.14, 0.24)
        P.append(geo.cyl(0.05, h, (w - 0.2, zz, 0.015 + h / 2), mat=rng.choice(["plastic_white", "paint_yellow", "plastic_dark", "paint_orange"]),
                         sides=12, bevel=0.012, name="jar"))
    P.append(geo.box((0.24, 0.3, 0.16), (w - 0.2, 1.13, 0.1), mat="paint_charcoal", bevel=0.025, name="parts_box"))
    P.append(geo.box((0.2, 0.25, 0.012), (w - 0.2, 1.13, 0.185), mat="led_strip", name="parts_box_lid"))
    # tool board above the seat bay (right wall, bay 4): wrenches like the art board
    P.append(geo.box((0.03, 1.0, 0.62), (w - 0.06, 2.2, 0.18), mat="paint_charcoal", bevel=0.012, name="tool_board"))
    P.append(geo.box((0.012, 0.9, 0.5), (w - 0.078, 2.2, 0.18), mat="dark_metal", name="tool_board_face"))
    for k in range(5):
        zz = 1.85 + k * 0.18
        ln = 0.26 + 0.04 * (k % 3)
        P.append(geo.box((0.02, 0.035, ln), (w - 0.1, zz, 0.16), mat="steel", bevel=0.006, name="wrench"))
        P.append(geo.ring(0.04, 0.022, 0.02, (w - 0.1, zz, 0.16 + ln / 2 + 0.02), (0, 90, 0), "steel", sides=12, name="wrench_head"))
        P.append(geo.cyl(0.008, 0.04, (w - 0.09, zz, 0.16 + ln / 2 + 0.07), (0, 90, 0), "paint_yellow", sides=6, name="peg"))
    P.append(geo.box((0.05, 1.0, 0.04), (w - 0.07, 2.2, 0.53), mat="emissive_amber", name="board_light"))
    # --- left wall: incinerator hood (the unit itself is Capsule_Incinerator), EVA station, lockers
    P.append(geo.box((0.34, 1.3, 0.2), (-w + 0.17, -1.6, 0.42), mat="paint_charcoal", bevel=0.04, seg=2, name="hood"))
    P.append(geo.box((0.02, 1.1, 0.12), (-w + 0.345, -1.6, 0.42), mat="vent_grille", name="hood_vent"))
    P.append(geo.box((0.012, 0.5, 0.16), (-w + 0.05, -1.6, 0.66), mat="hazard_stripes", name="hood_stripe"))
    P.append(geo.cyl(0.08, 0.35, (-w + 0.12, -1.25, 0.6), mat="dark_metal", sides=14, bevel=0.015, name="duct"))
    # EVA station: yellow brackets and status light behind the spare jetpack (gear model at (-1.36, 0.3, 0.9))
    for zz in (0.68, 1.12):
        P.append(geo.box((0.12, 0.05, 0.05), (-w + 0.09, zz, 0.62), mat="paint_yellow", bevel=0.012, name="eva_hook"))
    P.append(geo.box((0.02, 0.6, 0.04), (-w + 0.035, 0.9, -0.62), mat="emissive_cyan", name="eva_status"))
    P.append(geo.box((0.012, 0.3, 0.12), (-w + 0.035, 0.42, 0.5), mat="marking_chevrons", name="eva_label", uv="fit_yz"))
    # lockers in bay 4: two doors with handles and vent slits
    s_l0, s_l1 = s_y(-1.1), s_y(0.55)
    for (t0, t1) in ((1.56, 2.2), (2.26, 2.84)):
        o = _mir(prof, C.st_rect(s_l0, s_l1, t0, t1, 0.04), -1)
        P.append(C.conform_plate(prof, o, -0.07, 0.05, "paint_white", visible=-1, bevel=0.015, name="locker_door"))
        tm = (t0 + t1) / 2
        P.append(geo.box((0.04, 0.05, 0.3), (-w + 0.09, t1 - 0.1, -0.15), mat="paint_charcoal", bevel=0.012, name="locker_handle"))
        P.append(geo.box((0.012, 0.4, 0.12), (-w + 0.075, tm, 0.38), mat="vent_grille", name="locker_vent"))
        P.append(geo.box((0.012, 0.16, 0.06), (-w + 0.075, tm - 0.12, 0.15), mat="paint_orange", name="locker_tag"))
    # --- right wall: hatch bay. Remove the lining, ribs, cove, tray etc. inside the bay (the cut faces end
    # 5 mm inside the new bulkhead / soffit / cheeks), then build the door bay.
    _cut_away(P[1:], geo.box((0.65, bz1 - bz0 - 0.01, by1 + 0.02 + 1.17), (1.425, (bz0 + bz1) / 2, (by1 + 0.02 - 1.17) / 2),
                         mat="paint_charcoal", name="bay_cutter"))
    P += _hatch_interior()
    return geo.join(P, "capsule_interior")


def _back_rack(seed):
    """Back wall (z = -2.965) storage rack, extinguisher and vent. Depth <= 0.225 m."""
    rng = random.Random(seed + 5)
    P = []
    zf = -2.965
    rx0, rx1, ry0, ry1 = -0.55, 1.0, -1.18, 0.62
    xc, yc, wd = (rx0 + rx1) / 2, (ry0 + ry1) / 2, rx1 - rx0
    P.append(geo.box((wd, 0.012, ry1 - ry0), U(xc, yc, zf + 0.006), mat="vent_grille", name="rack_back", uv="fit_xz"))
    for x in (rx0, rx1):
        P.append(geo.box((0.05, 0.22, ry1 - ry0), U(x, yc, zf + 0.11), mat="paint_charcoal", bevel=0.012, name="rack_post"))
    P.append(geo.box((wd + 0.08, 0.22, 0.04), U(xc, ry1 + 0.02, zf + 0.11), mat="paint_charcoal", bevel=0.012, name="rack_top"))
    for y in (-0.62, -0.06, 0.5):
        P.append(geo.box((wd - 0.05, 0.21, 0.03), U(xc, y, zf + 0.105), mat="dark_metal", bevel=0.006, name="rack_shelf"))
        P.append(geo.box((wd - 0.05, 0.02, 0.05), U(xc, y + 0.01, zf + 0.205), mat="paint_orange", bevel=0.006, name="rack_lip"))
        P.append(geo.box((wd - 0.2, 0.012, 0.012), U(xc, y - 0.022, zf + 0.17), mat="emissive_amber", name="rack_light"))
    for y in (-0.33, 0.24):      # yellow retaining straps
        P.append(geo.box((wd - 0.05, 0.012, 0.035), U(xc, y, zf + 0.215), mat="paint_yellow", bevel=0.004, name="rack_strap"))
    # floor level: crate + white case
    P.append(geo.box((0.55, 0.2, 0.42), U(-0.15, -0.97, zf + 0.11), mat="paint_charcoal", bevel=0.03, seg=2, name="rack_crate"))
    P.append(geo.box((0.56, 0.205, 0.04), U(-0.15, -0.84, zf + 0.11), mat="paint_yellow", bevel=0.008, name="rack_crate_band"))
    P.append(geo.box((0.48, 0.19, 0.34), U(0.55, -1.01, zf + 0.105), mat="paint_white", bevel=0.03, seg=2, name="rack_case"))
    P.append(geo.box((0.12, 0.2, 0.06), U(0.55, -0.9, zf + 0.105), mat="paint_charcoal", bevel=0.01, name="rack_case_latch"))
    # middle: first-aid kit, orange tool case, canister
    P.append(geo.box((0.36, 0.16, 0.26), U(-0.22, -0.47, zf + 0.09), mat="paint_white", bevel=0.025, seg=2, name="medkit"))
    P.append(geo.box((0.16, 0.006, 0.045), U(-0.22, -0.47, zf + 0.172), mat="paint_red", name="medkit_cross"))
    P.append(geo.box((0.045, 0.006, 0.16), U(-0.22, -0.47, zf + 0.172), mat="paint_red", name="medkit_cross"))
    P.append(geo.box((0.4, 0.18, 0.22), U(0.3, -0.49, zf + 0.1), mat="paint_orange", bevel=0.025, seg=2, name="tool_case"))
    P.append(geo.cyl(0.06, 0.3, U(0.78, -0.45, zf + 0.1), mat="paint_blue", sides=14, bevel=0.015, name="rack_canister"))
    P.append(geo.cyl(0.04, 0.03, U(0.78, -0.285, zf + 0.1), mat="paint_charcoal", sides=12, name="rack_canister_cap"))
    # top: rolled cargo net with straps, jars
    P.append(geo.cyl(0.09, 0.62, U(-0.15, 0.06, zf + 0.1), (0, 90, 0), "rubber", sides=16, bevel=0.02, name="cargo_net"))
    for dx in (-0.22, 0.0, 0.22):
        P.append(geo.ring(0.095, 0.085, 0.04, U(-0.15 + dx, 0.06, zf + 0.1), (0, 90, 0), "paint_yellow", sides=16, name="net_strap"))
    for k in range(3):
        h = rng.uniform(0.16, 0.26)
        P.append(geo.cyl(0.055, h, U(0.4 + k * 0.17, -0.045 + h / 2, zf + 0.1), mat=["plastic_white", "paint_yellow", "plastic_dark"][k],
                         sides=12, bevel=0.012, name="rack_jar"))
    # left of the rack (above the cargo bin): extinguisher on yellow brackets, wall vent
    ex = Vector(U(-1.02, 0.36, zf + 0.09))
    P.append(geo.cyl(0.07, 0.44, ex, mat="paint_red", sides=18, bevel=0.025, name="extinguisher"))
    P.append(geo.cyl(0.03, 0.06, ex + Vector((0, 0, 0.25)), mat="paint_charcoal", sides=12, name="ext_valve"))
    P.append(geo.box((0.12, 0.03, 0.03), ex + Vector((0.04, 0, 0.28)), mat="paint_charcoal", bevel=0.006, name="ext_lever"))
    for dy in (-0.12, 0.12):
        P.append(geo.box((0.18, 0.1, 0.04), ex + Vector((0, -0.045, dy)), mat="paint_yellow", bevel=0.01, name="ext_bracket"))
    P.append(geo.box((0.46, 0.02, 0.22), U(-0.95, 0.88, zf + 0.01), mat="paint_charcoal", bevel=0.008, name="back_vent_frame"))
    P.append(geo.box((0.4, 0.012, 0.16), U(-0.95, 0.88, zf + 0.02), mat="vent_grille", name="back_vent", uv="fit_xz"))
    return P


def _hatch_interior():
    """Interior side of the hatch: door bay bulkhead (x 1.50..1.62), dormer soffit + cheeks into the ceiling
    chamfer, charcoal frame, orange trim forming the tunnel, rubber seal, hazard stripes, threshold, inner
    control panel (aft of the door), lamp, indicator strip socket, emergency handle, grab rail."""
    P = []
    bz0, bz1, by1 = H_BAY
    fy = H_Y0
    # bulkhead (white) around the frame; its face is x = 1.50
    bulk = _u_frame_zy(0.17, bz0, bz1, by1, 0.02, fy)
    P.append(_sslab(bulk, 1.50, HX_WALL - 1.50, "paint_white", facing=-1, bevel=0.01, name="bay_bulkhead"))
    # charcoal frame (face 1.47) and orange trim (face 1.44) whose inner faces are the tunnel walls; rubber seal lip
    P.append(_sslab(_u_frame_zy(0.075, H_Z0 - 0.175, H_Z1 + 0.175, H_Y1 + 0.175, H_R + 0.175, fy), 1.47, HX_WALL - 1.47,
                    "paint_charcoal", facing=-1, bevel=0.016, name="in_frame"))
    P.append(_sband(_hatch_u_zy(0.0, fy), HX_IN, HX_WALL, 0.0, 0.08, "paint_orange", bevel=0.016, closed=False, name="in_trim"))
    P.append(_sband(_hatch_u_zy(0.0, fy), HX_IN - 0.015, HX_IN + 0.004, 0.0, 0.028, "rubber_seal", bevel=0.005, closed=False, name="in_seal"))
    for z in (H_Z0 - 0.125, H_Z1 + 0.125):
        P.append(geo.box((0.006, 0.07, 1.5), U(1.466, -0.42, z), mat="hazard_stripes", name="in_stripe", uv="fit_yz"))
    # dormer: soffit (lintel ledge) and side cheeks closing the cut ceiling chamfer
    P.append(geo.box((HX_WALL - 1.15, bz1 - bz0, 0.04), U((HX_WALL + 1.15) / 2, by1 + 0.02, (bz0 + bz1) / 2), mat="paint_charcoal",
                     bevel=0.01, name="soffit"))
    cheek = [(1.50, 0.70), (HX_WALL, 0.70), (HX_WALL, by1 + 0.005), (1.15, by1 + 0.005), (1.499, 0.7305 + 0.002)]
    for z in (bz0 + 0.02, bz1 - 0.02):
        P.append(geo.prism(cheek, 0.04, (0, z, 0), mat="paint_white", bevel=0.008, name="dormer_cheek", plane="XZ"))
    # lamp above the door (on the bulkhead between frame and soffit) and the soffit downlight
    P.append(geo.box((0.06, 0.62, 0.07), U(1.47, 1.08, H_ZC), mat="paint_charcoal", bevel=0.015, name="door_lamp_housing"))
    P.append(geo.box((0.012, 0.54, 0.035), U(1.438, 1.08, H_ZC), mat="emissive_amber", name="door_lamp"))
    P.append(geo.box((0.06, 0.9, 0.012), U(1.22, by1 - 0.006, H_ZC), mat="emissive_white", name="soffit_light"))
    P += _socket("inner_strip")
    # threshold (raised hazard plate on the cabin floor) and the sill inside the wall
    P.append(geo.box((1.50 - 1.28, H_Z1 - H_Z0, 0.02), U(1.39, -1.185, H_ZC), mat="hazard_stripes", bevel=0.005, name="threshold", uv="fit_xy"))
    P.append(geo.box((HX_WALL - 1.50, H_Z1 - H_Z0, 0.03), U((1.50 + HX_WALL) / 2, -1.215, H_ZC), mat="floor_plate", name="sill_in"))
    # kick strips either side of the doorway (also cap the cut cable tray)
    for z0_, z1_ in ((bz0, H_Z0 - 0.17), (H_Z1 + 0.17, bz1)):
        P.append(geo.box((0.09, z1_ - z0_, 0.18), U(1.465, -1.11, (z0_ + z1_) / 2), mat="paint_charcoal", bevel=0.012, name="bay_kick"))
    # inner control panel, aft of the door, facing the cabin (-x)
    pz, py = -1.26, 0.15
    P.append(geo.box((0.12, 0.2, 0.44), U(1.44, py, pz), mat="paint_charcoal", bevel=0.025, seg=3, name="in_panel"))
    P.append(geo.box((0.012, 0.15, 0.38), U(1.378, py, pz), mat="dark_metal", bevel=0.004, name="in_panel_face"))
    P.append(geo.box((0.012, 0.12, 0.09), U(1.372, 0.19, pz), mat="screen_cyan", name="in_panel_screen", uv="fit_yz"))
    P.append(geo.box((0.008, 0.12, 0.06), U(1.372, 0.05, pz), mat="led_strip", name="in_panel_keys", uv="fit_yz"))
    for dz, m in ((-0.04, "paint_yellow"), (0.04, "paint_red")):
        P.append(geo.cyl(0.02, 0.024, U(1.37, -0.03, pz + dz), (0, 90, 0), m, sides=16, bevel=0.005, name="in_panel_btn"))
    P += _socket("inner_panel")
    # emergency release below the panel: hazard-striped box with a red pull handle
    P.append(geo.box((0.04, 0.15, 0.28), U(1.48, -0.42, pz), mat="hazard_stripes", bevel=0.008, name="emergency_box", uv="fit_yz"))
    P.append(geo.box((0.05, 0.04, 0.2), U(1.44, -0.42, pz), mat="paint_red", bevel=0.012, name="emergency_handle"))
    # grab rail on the forward side of the doorway
    P += C.handrail(U(1.50, -0.55, 0.335), U(1.50, 0.45, 0.335), 0.07, 0.018, "paint_yellow", up=(-1, 0, 0))
    return P


@family("Capsule_Console", "Vessels", "capsule:console", variants=1, budget=(1500, 20000), pivot=None, lods=(1.0,),
        views=((20, 25), (160, 20)), render_res=(720, 520), notes="Pilot console: bounds of the gameplay box (2.2 x 1 x 0.5) at local (0, -0.7, 2.55).")
def capsule_console(v, seed):
    P = []
    f = CAB_F
    # side profile (Unity z, y) of the desk body: toe recess, knee lip, sloped control deck, rear shelf
    side = [(2.36, f), (2.36, f + 0.08), (2.3, f + 0.1), (2.3, f + 0.55), (2.24, f + 0.62), (2.26, f + 0.7),
            (2.72, f + 0.98), (2.86, f + 1.0), (2.86, f)]
    side = C.fillet_polygon(side, [0, 0.01, 0.02, 0.04, 0.03, 0.05, 0.06, 0.03, 0], 2, skip=(0, 8))
    P.append(_yz_prism(side, 1.9, 0.0, "paint_charcoal", "desk"))
    # white deck top skin and orange side cheeks
    deck_a, deck_b = Vector(U(0, f + 0.7, 2.26)), Vector(U(0, f + 0.98, 2.72))
    ang = math.degrees(math.atan2(deck_b.z - deck_a.z, deck_b.y - deck_a.y))
    mid = (deck_a + deck_b) / 2
    deck_len = (deck_b - deck_a).length
    P.append(geo.box((1.96, deck_len + 0.04, 0.04), mid + Vector((0, 0, 0.02)), (ang, 0, 0), "paint_white", bevel=0.015, name="deck"))
    nrm = Vector((0, -math.sin(math.radians(ang)), math.cos(math.radians(ang))))
    for sx in (-1, 1):
        cheek = [(2.28, f), (2.28, f + 0.62), (2.2, f + 0.74), (2.68, f + 1.05), (2.86, f + 1.05), (2.86, f)]
        cheek = C.fillet_polygon(cheek, [0, 0.03, 0.05, 0.08, 0.03, 0], 3, skip=(0, 5))
        P.append(_yz_prism(cheek, 0.1, sx * 1.0, "paint_orange", "cheek", bevel=0.025))
        P.append(geo.box((0.012, 0.5, 0.03), U(sx * 1.052, f + 0.9, 2.66), (0, 0, 0), "emissive_cyan", name="cheek_strip"))
    # three screens in bezels on the deck (centre one larger), button rows below them
    for k, (x, wd, mat) in enumerate(((-0.62, 0.5, "screen_cyan"), (0.0, 0.62, "screen_cyan"), (0.62, 0.5, "screen_amber"))):
        c = mid + nrm * 0.045 + Vector((x, 0.03, 0.015))
        P.append(geo.box((wd + 0.06, 0.36, 0.03), c, (ang, 0, 0), "plastic_dark", bevel=0.012, name="bezel"))
        P.append(geo.box((wd, 0.3, 0.012), c + nrm * 0.014, (ang, 0, 0), mat, name="screen", uv="fit_xy"))
    lo = deck_a.lerp(deck_b, 0.12) + nrm * 0.045
    P.append(geo.box((1.5, 0.08, 0.012), lo, (ang, 0, 0), "led_strip", name="buttons", uv="fit_xy"))
    for k in range(6):
        P.append(geo.cyl(0.022, 0.02, lo + Vector(((-0.85, -0.78, -0.71, 0.71, 0.78, 0.85)[k], 0, 0)),
                         (ang, 0, 0), ["paint_red", "paint_yellow", "emissive_cyan", "emissive_cyan", "paint_yellow", "paint_red"][k], sides=12, name="btn"))
    # stick and throttle on the knee lip
    base = Vector(U(0.42, f + 0.74, 2.33))
    P.append(geo.cyl(0.05, 0.03, base, mat="plastic_dark", sides=16, bevel=0.01, name="stick_base"))
    P.append(geo.cyl(0.016, 0.16, base + Vector((0, 0, 0.08)), mat="dark_metal", sides=10, name="stick"))
    P.append(geo.sphere(0.034, base + Vector((0, 0, 0.17)), mat="paint_red", seg_u=12, seg_v=8, name="stick_knob"))
    tb = Vector(U(-0.42, f + 0.74, 2.33))
    P.append(geo.box((0.12, 0.1, 0.03), tb, mat="plastic_dark", bevel=0.01, name="throttle_base"))
    P.append(geo.box((0.03, 0.03, 0.12), tb + Vector((0, 0, 0.07)), (-15, 0, 0), "dark_metal", bevel=0.008, name="throttle"))
    P.append(geo.box((0.09, 0.04, 0.04), tb + Vector((0, -0.015, 0.13)), mat="paint_yellow", bevel=0.012, name="throttle_grip"))
    # front kick plate with vents and a status strip
    P.append(geo.box((1.6, 0.012, 0.18), U(0, f + 0.3, 2.296), mat="vent_grille", name="console_vent"))
    P.append(geo.box((1.6, 0.012, 0.025), U(0, f + 0.5, 2.296), mat="emissive_amber", name="console_strip"))
    return geo.join(P, "console")


def _yz_prism(side_zy, width, x, mat, name, bevel=0.02):
    """Extrudes a side profile [(Unity z, Unity y)] across Unity x (width centred on x)."""
    # outline (z, y) -> Blender plane YZ = (Blender Y, Blender Z); orient CCW
    pts = [(z, y) for z, y in side_zy]
    area = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    if area < 0:
        pts = list(reversed(pts))
    return geo.prism(pts, width, (x, 0, 0), mat=mat, bevel=bevel, seg=2, name=name, plane="YZ")


@family("Capsule_Seat", "Vessels", "capsule:seat", variants=1, budget=(3000, 20000), pivot=None, lods=(1.0,),
        views=((40, 20), (200, 20)), render_res=(640, 520))
def capsule_seat(v, seed):
    P = []
    z = 1.55
    f = CAB_F
    # base: floor plate, swivel column with bellows, seat frame
    P.append(geo.cyl(0.32, 0.04, U(0, f + 0.02, z), mat="paint_charcoal", sides=28, bevel=0.012, name="base"))
    P.append(geo.cyl(0.24, 0.03, U(0, f + 0.05, z), mat="dark_metal", sides=28, bevel=0.01, name="base_ring"))
    col = [(0.0, f + 0.06), (0.09, f + 0.06), (0.09, f + 0.12)] + [(0.075 if k % 2 else 0.09, f + 0.12 + k * 0.03) for k in range(1, 7)] + [(0.07, f + 0.36), (0.0, f + 0.36)]
    P.append(geo.lathe([(r, y) for r, y in col], U(0, 0, z), (0, 0, 0), "rubber", 20, "column"))
    P.append(geo.box((0.5, 0.5, 0.06), U(0, f + 0.38, z), mat="paint_charcoal", bevel=0.02, name="pan_frame"))
    # seat cushion with side bolsters (orange fabric insert)
    P.append(geo.box((0.6, 0.56, 0.1), U(0, f + 0.45, z - 0.02), mat="rubber", bevel=0.045, seg=3, name="cushion"))
    P.append(geo.box((0.34, 0.46, 0.03), U(0, f + 0.505, z - 0.02), mat="fabric_orange", bevel=0.012, seg=2, name="cushion_insert"))
    for sx in (-1, 1):
        P.append(geo.box((0.1, 0.54, 0.1), U(sx * 0.27, f + 0.49, z - 0.02), (0, sx * 8, 0), "rubber", bevel=0.045, seg=3, name="bolster"))
    # backrest shell (charcoal), padded back with bolsters, headrest - reclined 12 degrees
    tilt = 12
    back_c = Vector(U(0, f + 0.92, z - 0.33))

    def on_back(dx, dy, dz):
        a = math.radians(tilt)
        # dy up the backrest, dz forward (towards +Unity z)
        return back_c + Vector((dx, -math.sin(a) * dy + math.cos(a) * dz, math.cos(a) * dy + math.sin(a) * dz))

    P.append(geo.box((0.6, 0.08, 0.86), on_back(0, 0, -0.05), (tilt, 0, 0), "paint_charcoal", bevel=0.035, seg=2, name="back_shell"))
    P.append(geo.box((0.5, 0.08, 0.72), on_back(0, -0.03, 0.02), (tilt, 0, 0), "rubber", bevel=0.04, seg=3, name="back_pad"))
    P.append(geo.box((0.3, 0.02, 0.6), on_back(0, -0.03, 0.065), (tilt, 0, 0), "fabric_orange", bevel=0.008, name="back_insert"))
    for sx in (-1, 1):
        P.append(geo.box((0.09, 0.12, 0.7), on_back(sx * 0.27, -0.02, 0.04), (tilt, 0, sx * -10), "rubber", bevel=0.04, seg=3, name="back_bolster"))
        # harness straps over the shoulders
        P.append(geo.box((0.06, 0.012, 0.6), on_back(sx * 0.12, 0.02, 0.085), (tilt, 0, 0), "paint_orange", bevel=0.004, name="strap"))
        P.append(geo.box((0.06, 0.02, 0.05), on_back(sx * 0.12, -0.3, 0.09), (tilt, 0, 0), "steel", bevel=0.006, name="buckle"))
        # armrests with a control pad on the right
        P.append(geo.box((0.08, 0.46, 0.05), U(sx * 0.36, f + 0.68, z - 0.04), mat="rubber", bevel=0.022, seg=2, name="armrest"))
        P.append(geo.box((0.05, 0.08, 0.26), U(sx * 0.36, f + 0.55, z - 0.22), mat="paint_charcoal", bevel=0.015, name="arm_post"))
    P.append(geo.box((0.07, 0.12, 0.012), U(0.36, f + 0.71, z + 0.1), mat="led_strip", name="arm_pad", uv="fit_xy"))
    P.append(geo.box((0.36, 0.12, 0.2), on_back(0, 0.53, 0.0), (tilt, 0, 0), "rubber", bevel=0.05, seg=3, name="headrest"))
    P.append(geo.box((0.4, 0.06, 0.22), on_back(0, 0.53, -0.07), (tilt, 0, 0), "paint_charcoal", bevel=0.025, name="headrest_shell"))
    P.append(geo.box((0.3, 0.012, 0.025), on_back(0, 0.2, -0.095), (tilt, 0, 0), "emissive_amber", name="seat_light"))
    return geo.join(P, "seat")


@family("Capsule_Incinerator", "Vessels", "capsule:incinerator", variants=1, budget=(1500, 20000), pivot=None, lods=(1.0,),
        views=((60, 15), (250, 15)), render_res=(640, 560), notes="Local space of the incinerator box (1.2 x 1.4 x 0.6, mouth towards local -Z).")
def capsule_incinerator(v, seed):
    """Authored in the INCINERATOR's local space: box 1.2 (x) x 1.4 (y) x 0.6 (z), mouth on local -Z (Blender -Y)."""
    P = []
    # body: side profile (local z, y) with a chamfered top front and a plinth
    side = [(-0.27, -0.7), (0.3, -0.7), (0.3, 0.7), (-0.05, 0.7), (-0.3, 0.45), (-0.3, -0.62)]
    side = C.fillet_polygon(side, [0.02, 0.02, 0.04, 0.06, 0.06, 0.03], 3)
    P.append(_yz_prism(side, 1.16, 0.0, "paint_charcoal", "body", bevel=0.02))
    P.append(geo.box((1.22, 0.62, 0.08), (0, 0.0, -0.66), mat="dark_metal", bevel=0.02, name="plinth"))
    # front face panel (white) with the mouth: thick orange frame, recessed chamber, glowing core, grate bars
    face = geo.outline_plate(geo.rounded_rect(1.0, 0.9, 0.06, 3), 0.03, None, mat="paint_white",
                             holes=[list(reversed([(x, y - 0.02) for x, y in geo.rounded_rect(0.7, 0.54, 0.1, 4)]))], density=0.3, name="face", bevel=0.01)
    geo.transform(face, rot=(90, 0, 0))
    geo.transform(face, loc=(0, -0.3, -0.08))
    P.append(face)
    outer = geo.rounded_rect(0.82, 0.66, 0.12, 4)
    inner = geo.rounded_rect(0.6, 0.46, 0.08, 4)
    mouth = geo.outline_plate(outer, 0.08, None, mat="paint_orange", holes=[list(reversed(inner))], density=0.3, name="mouth_frame", bevel=0.015)
    geo.transform(mouth, rot=(90, 0, 0))
    geo.transform(mouth, loc=(0, -0.34, -0.1))
    P.append(mouth)
    tunnel = [(x, y - 0.1) for x, y in inner]
    tl = C.loft([(-0.38, [(x, y) for x, y in tunnel]), (-0.1, [(x * 0.9, (y + 0.1) * 0.9 - 0.1) for x, y in tunnel])], "burnt_metal", inward=True, name="chamber")
    P.append(tl)
    P.append(geo.box((0.56, 0.02, 0.42), (0, -0.1, -0.1), mat="emissive_orange", name="core"))
    for k in range(5):
        P.append(geo.cyl(0.012, 0.42, (-0.2 + k * 0.1, -0.2, -0.1), mat="burnt_metal", sides=8, name="bar"))
    # control strip: status screen, warning light, hazard band
    P.append(geo.box((1.0, 0.05, 0.12), (0, -0.31, 0.43), mat="hazard_stripes", bevel=0.01, name="stripe"))
    P.append(geo.box((0.3, 0.02, 0.14), (0.32, -0.33, -0.5), mat="paint_charcoal", bevel=0.01, name="screen_bezel"))
    P.append(geo.box((0.26, 0.012, 0.1), (0.32, -0.342, -0.5), mat="screen_amber", name="status", uv="fit_xz"))
    P.append(geo.cyl(0.035, 0.03, (-0.36, -0.33, -0.5), (90, 0, 0), "emissive_red", sides=14, name="warn"))
    P.append(geo.box((0.18, 0.02, 0.05), (-0.12, -0.33, -0.5), mat="led_strip", name="buttons", uv="fit_xz"))
    # sides: vent grilles in frames; top: exhaust duct to the wall, heat fins
    for sx in (-1, 1):
        P.append(geo.box((0.03, 0.42, 0.8), (sx * 0.585, 0.02, -0.05), mat="paint_charcoal", bevel=0.01, name="vent_frame"))
        P.append(geo.box((0.02, 0.34, 0.7), (sx * 0.595, 0.02, -0.05), mat="vent_grille", name="side_vent"))
    for k in range(5):
        P.append(geo.box((0.9, 0.03, 0.06), (0, 0.05 + k * 0.05, 0.73), mat="dark_metal", bevel=0.006, name="fin"))
    P.append(geo.sweep([(0.3, 0.15, 0.7), (0.3, 0.2, 0.86), (0.3, 0.3, 0.92), (0.3, 0.42, 0.92)], 0.08, "dark_metal", sides=14, smooth=3))
    P.append(geo.ring(0.1, 0.08, 0.04, (0.3, 0.17, 0.76), mat="paint_orange", sides=14, name="duct_band"))
    return geo.join(P, "incinerator")


# =====================================================================================
# Mother ship: corridor + hall interior, terminal, crates, exterior
# =====================================================================================

HW, HH, HL = 8.0, 6.0, 16.0
CW, CH, CL = 1.5, 3.0, 8.0

# Hall cross-section (Unity x, y): straight walls, large chamfers into the ceiling (hangar look).
HALL_PTS = [(0.0, 0.0), (8.0, 0.0), (8.0, 4.8), (6.8, 6.0), (-6.8, 6.0), (-8.0, 4.8), (-8.0, 0.0)]
CORR_PTS = [(0.0, 0.0), (1.5, 0.0), (1.5, 2.3), (0.95, 3.0), (-0.95, 3.0), (-1.5, 2.3), (-1.5, 0.0)]
HALL_RIBS = (2.0, 6.0, 10.0, 14.0)
CORR_FRAMES = (-7.2, -5.6, -4.0, -2.4, -0.8)


def _hall_outline():
    return C.fillet_polygon(HALL_PTS, [0, 0.06, 0.45, 0.4, 0.4, 0.45, 0.06], 3, skip=(0,))


def _corr_outline():
    return C.fillet_polygon(CORR_PTS, [0, 0.04, 0.2, 0.16, 0.16, 0.2, 0.04], 3, skip=(0,))


def _arch(hw, top, r, y0=0.0, steps=4):
    """Door-like opening outline (CCW): flat at the floor y0, rounded top corners."""
    pts = [(0.0, y0), (hw, y0), (hw, top), (-hw, top), (-hw, y0)]
    return C.fillet_polygon(pts, [0, 0, r, r, 0], steps, skip=(0, 1, 4))


def _hall_window(sx):
    return [(sx * 4.75 + x, y + 2.85) for x, y in geo.rounded_rect(4.5, 3.3, 0.25, 4)]


def _cp(prof, outline, off, thickness, mat="paint_white", **kw):
    """conform_plate for the big ship interior: single-segment bevels and coarse boundary steps (creases still exact)."""
    kw.setdefault("seg", 1)
    kw["step"] = max(kw.get("step", 0.3), 1.2)
    return C.conform_plate(prof, outline, off, thickness, mat, **kw)


@family("Ship_Interior", "Vessels", "ship:interior", variants=1, budget=(20000, 66000), pivot=None, lods=(1.0,),
        views=((20, 30), (200, 35)), render_res=(800, 600),
        notes="Hall and corridor lining in ship local space. Emissive: hall ceiling lamps at (+-4, 5.88, 4 / 12), "
              "wall strips y = 3.05 along x = +-7.95, corridor lamp strip (0, 2.95, -8..0), shop sign (0, 3.35, 15.9).")
def ship_interior(v, seed):
    P = []
    hout = _hall_outline()
    hp = C.Profile(hout)
    L = hp.length
    k1, k2, k3, k4, k5, k6 = _cab_corner_s(hp)
    sy = lambda y: hp.project((HW, y))
    sx_ceil = lambda x: hp.project((x, HH))
    P.append(C.loft([(0.0, hout), (HL, hout)], "dark_metal", inward=True, name="hall_skin"))
    # --- structural ribs: I-beam frames (charcoal web, dark flange), orange gussets at the chamfer, foot plates
    for z in HALL_RIBS:
        P.append(_cp(hp, C.st_rect(k1 + 0.05, k6 - 0.05, z - 0.1, z + 0.1, 0.03), -0.3, 0.32, "paint_charcoal",
                                 visible=-1, bevel=0.02, step=1.0, name="rib_web"))
        P.append(_cp(hp, C.st_rect(k1 + 0.05, k6 - 0.05, z - 0.24, z + 0.24, 0.06), -0.36, 0.07, "dark_metal",
                                 visible=-1, bevel=0.022, step=1.0, name="rib_flange"))
        for side in (1, -1):
            o = _mir(hp, C.st_rect(k2 - 0.7, k2 + 0.5, z - 0.27, z + 0.27, 0.08), side)
            P.append(_cp(hp, o, -0.4, 0.05, "paint_orange", visible=-1, bevel=0.015, name="gusset"))
            P.append(geo.box((0.6, 0.6, 0.12), (side * (HW - 0.3), z, 0.06), mat="paint_charcoal", bevel=0.03, name="rib_foot"))
            for k in range(4):
                P += [C.bolt_head((side * (HW - 0.3) + (-0.2 if k % 2 else 0.2), z + (-0.2 if k < 2 else 0.2), 0.13), r=0.025)]
    # end frames against the back and front walls
    for z0, z1 in ((0.0, 0.42), (15.58, 16.0)):
        P.append(_cp(hp, C.st_rect(k1 + 0.05, k6 - 0.05, z0, z1, 0.03), -0.2, 0.22, "paint_charcoal", visible=-1,
                                 bevel=0.02, step=1.0, name="end_frame"))
    bays = [(0.5, 1.86), (2.3, 5.7), (6.3, 9.7), (10.3, 13.7), (14.14, 15.5)]
    s_k0, s_k1 = sy(0.04), sy(0.9)
    s_m0, s_m1 = sy(0.98), sy(2.85)
    s_b0, s_b1 = sy(2.93), sy(3.17)
    s_u0, s_u1 = sy(3.25), sy(4.55)
    for side in (1, -1):
        for bi, (t0, t1) in enumerate(bays):
            cols = [(t0, t1)] if t1 - t0 < 2.5 else [(t0, (t0 + t1) / 2 - 0.04), ((t0 + t1) / 2 + 0.04, t1)]
            P.append(_cp(hp, _mir(hp, C.st_rect(s_k0, s_k1, t0, t1, 0.05), side), -0.05, 0.06, "paint_charcoal",
                                     visible=-1, bevel=0.015, step=1.0, name="kick"))
            for ci, (a, b) in enumerate(cols):
                mat = "paint_white"
                P.append(_cp(hp, _mir(hp, C.st_rect(s_m0, s_m1, a, b, 0.1), side), -0.06, 0.07, mat,
                                         visible=-1, bevel=0.02, step=1.0, name="wall_panel"))
                # layered inset panel + a small service hatch (alternating)
                if (bi + ci + (side > 0)) % 2 == 0:
                    P.append(_cp(hp, _mir(hp, C.st_rect(s_m0 + 0.25, s_m1 - 0.35, a + 0.22, b - 0.22, 0.08), side), -0.075,
                                             0.02, "paint_white_worn", visible=-1, bevel=0.008, step=1.0, name="inset"))
                else:
                    P.append(_cp(hp, _mir(hp, C.st_rect(s_m0 + 0.15, s_m0 + 0.65, a + 0.3, b - 0.3, 0.05), side), -0.075,
                                             0.02, "vent_grille", visible=-1, bevel=0.006, step=1.0, name="low_vent"))
                    P.append(geo.box((0.03, 0.35, 0.22), (side * (HW - 0.075), (a + b) / 2 + 0.45, 2.3), mat="paint_charcoal", bevel=0.01, name="wall_box"))
                    P.append(geo.box((0.012, 0.26, 0.12), (side * (HW - 0.095), (a + b) / 2 + 0.45, 2.32), mat="screen_cyan", name="wall_screen", uv="fit_yz"))
                P.append(_cp(hp, _mir(hp, C.st_rect(s_u0, s_u1, a, b, 0.08), side), -0.05, 0.06,
                                         "paint_white_worn" if ci % 2 else "paint_white", visible=-1, bevel=0.018, step=1.0, name="upper"))
                # chamfer: radiator panels (rear half) / vents
                P.append(_cp(hp, _mir(hp, C.st_rect(k2 + 0.25, k3 - 0.25, a, b, 0.08), side), -0.05, 0.06,
                                         "radiator" if (bi % 2) else "paint_white", visible=-1, bevel=0.015, step=1.0, name="chamfer"))
            # light band (charcoal channel with a cyan strip) between the main panels and the catwalk
            P.append(_cp(hp, _mir(hp, C.st_rect(s_b0, s_b1, t0, t1, 0.03), side), -0.06, 0.07, "paint_charcoal",
                                     visible=-1, bevel=0.012, step=1.0, name="band"))
            P.append(_cp(hp, _mir(hp, C.st_rect(s_b0 + 0.06, s_b1 - 0.06, t0 + 0.08, t1 - 0.08, 0.02), side), -0.065,
                                     0.01, "emissive_cyan", visible=-1, bevel=0.0, step=1.0, name="band_light"))
        # --- maintenance catwalk along the side wall (visual only, above reach), yellow railing, brackets
        x_in, x_out, y_d = side * 6.98, side * 7.62, 3.5
        xc = (x_in + x_out) / 2
        P += geo.panel_grid(0.6, 15.0, 1.0, (xc, 8.0, y_d - 0.03), "floor_grating", thickness=0.05)
        P.append(geo.box((0.08, 15.1, 0.16), (x_in, 8.0, y_d - 0.08), mat="paint_charcoal", bevel=0.02, name="catwalk_edge"))
        P.append(geo.box((0.05, 15.1, 0.03), (x_in - side * 0.01, 8.0, y_d - 0.17), mat="emissive_amber", name="catwalk_glow"))
        for k in range(16):
            z = 0.6 + k * 0.987
            P.append(geo.cyl(0.025, 1.0, (x_in + side * 0.05, z, y_d + 0.5), mat="paint_yellow", sides=8, name="post"))
        for yy in (y_d + 0.55, y_d + 1.0):
            P.append(geo.cyl(0.025, 14.9, (x_in + side * 0.05, 8.0, yy), (90, 0, 0), "paint_yellow", sides=8, name="rail"))
        for z in (0.9, 4.0, 8.0, 12.0, 15.1):
            br = [(0.0, 0.0), (0.66, 0.0), (0.66, 0.08), (0.0, -0.66)]
            prism = geo.prism([(side * (HW - 0.02) - side * x, y) for x, y in br] if side > 0 else
                              [(side * (HW - 0.02) - side * x, y) for x, y in reversed(br)],
                              0.08, (0, z, y_d - 0.17), mat="paint_charcoal", bevel=0.012, name="bracket", plane="XZ")
            P.append(prism)
        # pipes along the chamfer with clamps at the ribs
        for k, (m, r) in enumerate((("paint_orange", 0.07), ("paint_yellow", 0.05), ("aluminum", 0.06))):
            p = Vector((side * (7.3 - k * 0.2), 0, 5.05 + k * 0.2))
            P.append(geo.cyl(r, HL - 0.6, (p.x, HL / 2, p.z), (90, 0, 0), m, sides=12, name="pipe"))
            for z in HALL_RIBS:
                P.append(geo.cyl(r + 0.02, 0.06, (p.x, z + 0.35, p.z), (90, 0, 0), "dark_metal", sides=12, name="clamp"))
        # cable tray at floor level
        P.append(geo.box((0.18, HL - 0.8, 0.1), (side * (HW - 0.14), HL / 2, 0.95), mat="paint_charcoal", bevel=0.02, name="tray"))
    # --- ceiling: panels between the ribs, four big lamps (prototype hall lights at (+-4, 5.4, 4 / 12)), centre spine
    cx_strips = [(6.6, 5.45), (5.35, 2.65), (2.55, -2.55), (-2.65, -5.35), (-5.45, -6.6)]
    for (t0, t1) in [(0.5, 1.86), (2.3, 5.7), (6.3, 9.7), (10.3, 13.7), (14.14, 15.5)]:
        for xa, xb in cx_strips:
            P.append(_cp(hp, C.st_rect(sx_ceil(xa), sx_ceil(xb), t0, t1, 0.06), -0.05, 0.06, "paint_white",
                                     visible=-1, bevel=0.018, step=2.0, name="ceil"))
    for x in (-4.0, 4.0):
        for z in (4.0, 12.0):
            P.append(_cp(hp, C.st_rect(sx_ceil(x + 1.35), sx_ceil(x - 1.35), z - 1.35, z + 1.35, 0.15), -0.14, 0.12,
                                     "paint_charcoal", visible=-1, bevel=0.03, step=2.0, name="lamp_frame"))
            P.append(_cp(hp, C.st_rect(sx_ceil(x + 1.15), sx_ceil(x - 1.15), z - 1.15, z + 1.15, 0.12), -0.145, 0.01,
                                     "emissive_white", visible=-1, bevel=0.0, step=2.0, name="lamp"))
            for d in (-0.4, 0.4):
                P.append(_cp(hp, C.st_rect(sx_ceil(x + 1.15), sx_ceil(x - 1.15), z + d - 0.03, z + d + 0.03, 0.01), -0.15,
                                         0.02, "paint_charcoal", visible=-1, bevel=0.0, step=2.0, name="lamp_bar"))
    P.append(_cp(hp, C.st_rect(sx_ceil(0.3), sx_ceil(-0.3), 0.42, 15.58, 0.05), -0.2, 0.2, "paint_charcoal", visible=-1,
                             bevel=0.025, step=4.0, name="spine"))
    P.append(_cp(hp, C.st_rect(sx_ceil(0.12), sx_ceil(-0.12), 0.6, 15.4, 0.03), -0.205, 0.01, "emissive_amber", visible=-1,
                             bevel=0.0, step=4.0, name="spine_light"))
    # --- floor: tread plates, grating walkway from the corridor to the shop, hazard edges, guide lights
    for sx in (-1, 1):
        P += geo.panel_grid(6.4, HL - 0.1, 1.0, (sx * 4.8, HL / 2, 0.0), "floor_plate", thickness=0.03)
        P.append(geo.box((0.08, HL - 1.6, 0.034), (sx * 1.6, HL / 2 - 0.5, 0.0), mat="hazard_stripes", name="walk_edge"))
        for k in range(10):
            P.append(geo.box((0.04, 0.16, 0.012), (sx * 1.6, 0.8 + k * 1.45, 0.018), mat="emissive_cyan", name="floor_led"))
    P += geo.panel_grid(3.1, HL - 0.1, 0.78, (0, HL / 2, 0.0), "floor_grating", thickness=0.032)
    P.append(geo.box((3.4, 0.2, 0.034), U(0, 0.0, HL - 1.3), mat="hazard_stripes", name="terminal_line"))
    # --- back wall (z = 0): corridor portal + two big windows with mullions, sills and glass
    corr_open = _arch(CW, CH, 0.3)
    wins = [_hall_window(-1), _hall_window(1)]
    back = hout[1:] + list(reversed(corr_open[1:]))
    P.append(C.cap_plate(back, 0.03, 0.08, 1, "paint_white", holes=wins, density=2.0, bevel=0.012, name="back_wall"))
    for sx in (-1, 1):
        w = _hall_window(sx)
        P.append(C.band(w, 0.0, 0.32, 0.0, 0.22, "paint_charcoal", bevel=0.03, name="win_frame"))
        P.append(C.band(w, 0.0, 0.2, 0.22, 0.34, "paint_orange", bevel=0.02, name="win_frame_outer"))
        for dx in (-0.75, 0.75):
            P.append(geo.box((0.12, 0.14, 3.3), (sx * 4.75 + dx, 0.12, 2.85), mat="paint_charcoal", bevel=0.025, name="mullion"))
        P.append(geo.box((4.5, 0.02, 3.3), (sx * 4.75, 0.04, 2.85), mat="glass_clear", name="glass"))
        P.append(geo.box((4.9, 0.36, 0.1), (sx * 4.75, 0.2, 1.08), mat="paint_charcoal", bevel=0.03, name="sill"))
        P.append(geo.box((4.4, 0.03, 0.04), (sx * 4.75, 0.385, 1.08), mat="emissive_cyan", name="sill_glow"))
        P += C.light_strip(U(sx * 2.18, 0.6, 0.06), U(sx * 2.18, 2.8, 0.06), 0.06, 0.05, (0, 1, 0), "emissive_cyan")
    P.append(C.band(corr_open, 0.0, 0.42, 0.0, 0.32, "paint_orange", bevel=0.03, name="portal"))
    P.append(C.band(corr_open, 0.0, 0.3, 0.32, 0.46, "hazard_stripes", bevel=0.015, name="portal_stripes"))
    P.append(geo.box((1.8, 0.12, 0.3), U(0, 3.75, 0.1), mat="paint_charcoal", bevel=0.03, name="airlock_sign"))
    P.append(geo.box((1.6, 0.02, 0.2), U(0, 3.75, 0.17), mat="emissive_amber", name="airlock_sign_glow"))
    # --- front wall (z = 16): shop alcove, sign, two sealed cargo doors
    P.append(C.cap_plate(hout, HL - 0.03, 0.08, -1, "paint_white", density=2.0, bevel=0.012, name="front_wall"))
    for sx in (-1, 1):
        P.append(geo.box((0.36, 0.4, 3.1), (sx * 1.55, HL - 0.2, 1.55), mat="paint_orange", bevel=0.05, seg=2, name="alcove_side"))
        P += C.light_strip(U(sx * 1.37, 0.3, HL - 0.25), U(sx * 1.37, 2.8, HL - 0.25), 0.04, 0.04, (-sx, 0, 0), "emissive_cyan")
        cx = sx * 5.0
        P.append(geo.box((3.4, 0.1, 3.8), (cx, HL - 0.08, 1.9), mat="paint_charcoal", bevel=0.04, name="door_frame"))
        for dx in (-0.8, 0.8):
            P.append(geo.box((1.55, 0.06, 3.55), (cx + dx, HL - 0.15, 1.85), mat="paint_white_worn", bevel=0.03, name="door_leaf"))
            for k in range(3):
                P.append(geo.box((1.3, 0.02, 0.06), (cx + dx, HL - 0.19, 0.8 + k * 1.0), mat="paint_charcoal", bevel=0.01, name="door_rib"))
        P.append(geo.box((3.4, 0.04, 0.2), (cx, HL - 0.13, 3.9), mat="hazard_stripes", name="door_stripe"))
        P.append(geo.box((0.3, 0.12, 0.12), (cx, HL - 0.15, 4.2), mat="emissive_red", bevel=0.02, name="door_light"))
    P.append(geo.box((3.4, 0.4, 0.4), (0, HL - 0.2, 3.3), mat="paint_orange", bevel=0.05, seg=2, name="alcove_top"))
    P.append(geo.box((2.8, 0.03, 0.26), (0, HL - 0.41, 3.32), mat="emissive_amber", name="shop_sign_glow"))
    P.append(geo.box((2.7, 0.04, 2.6), (0, HL - 0.06, 1.6), mat="dark_metal", bevel=0.02, name="alcove_back"))
    # --- corridor: lining, ring frames, cove strips, ceiling lamp, floor grating, airlock end frame
    cout = _corr_outline()
    cp = C.Profile(cout)
    q1, q2, q3, q4, q5, q6 = _cab_corner_s(cp)
    csy = lambda y: cp.project((CW, y))
    P.append(C.loft([(-CL, cout), (0.0, cout)], "dark_metal", inward=True, name="corr_skin"))
    for k, z in enumerate(CORR_FRAMES):
        P.append(_cp(cp, C.st_rect(q1 + 0.03, q6 - 0.03, z - 0.12, z + 0.12, 0.03), -0.13, 0.15,
                                 "paint_orange" if k % 2 == 0 else "paint_charcoal", visible=-1, bevel=0.025, step=0.5, name="corr_frame"))
    cbays = [(-7.96, -7.36)] + [(CORR_FRAMES[i] + 0.16, CORR_FRAMES[i + 1] - 0.16) for i in range(4)] + [(-0.64, -0.02)]
    for side in (1, -1):
        for (t0, t1) in cbays:
            P.append(_cp(cp, _mir(cp, C.st_rect(csy(0.03), csy(0.6), t0, t1, 0.03), side), -0.04, 0.05, "paint_charcoal",
                                     visible=-1, bevel=0.012, name="corr_kick"))
            P.append(_cp(cp, _mir(cp, C.st_rect(csy(0.66), csy(1.95), t0, t1, 0.08), side), -0.07, 0.07, "insulation_white",
                                     visible=-1, bevel=0.03, seg=2, name="corr_pad"))
            P.append(_cp(cp, _mir(cp, C.st_rect(csy(2.0), q2 + 0.05, t0, t1, 0.02), side), -0.04, 0.05, "paint_charcoal",
                                     visible=-1, bevel=0.01, name="corr_cove"))
            P.append(_cp(cp, _mir(cp, C.st_rect(csy(2.04), q2 - 0.02, t0 + 0.04, t1 - 0.04, 0.01), side), -0.045, 0.01,
                                     "emissive_cyan", visible=-1, bevel=0.0, name="corr_strip"))
            P.append(_cp(cp, _mir(cp, C.st_rect(q2 + 0.09, q3 - 0.05, t0, t1, 0.04), side), -0.035, 0.05, "paint_white",
                                     visible=-1, bevel=0.012, name="corr_upper"))
        P.append(geo.box((0.1, CL - 0.2, 0.06), (side * 1.44, -CL / 2, 0.06), mat="paint_charcoal", bevel=0.012, name="corr_tray"))
        # zero-g grab rails along both walls (one per bay) and small arrow markers towards the hall
        for (t0, t1) in cbays[1:-1]:
            P += C.handrail((side * 1.43, t0 + 0.15, 1.05), (side * 1.43, t1 - 0.15, 1.05), 0.08, 0.02, "paint_yellow", up=(-side, 0, 0))
            P.append(geo.box((0.012, 0.3, 0.1), (side * 1.425, (t0 + t1) / 2, 2.0), mat="marking_chevrons", name="arrow", uv="fit_yz"))
    s_c = (q3 + q4) / 2
    for (t0, t1) in cbays:
        for a, b in ((q3 + 0.04, s_c - 0.22), (s_c + 0.22, q4 - 0.04)):
            P.append(_cp(cp, C.st_rect(a, b, t0, t1, 0.03), -0.03, 0.04, "paint_white", visible=-1, bevel=0.01, name="corr_ceil"))
        P.append(_cp(cp, C.st_rect(s_c - 0.2, s_c + 0.2, t0, t1, 0.03), -0.05, 0.06, "paint_charcoal", visible=-1, bevel=0.012,
                                 name="corr_lamp_frame"))
        P.append(_cp(cp, C.st_rect(s_c - 0.14, s_c + 0.14, t0 + 0.04, t1 - 0.04, 0.02), -0.055, 0.01, "emissive_white",
                                 visible=-1, bevel=0.0, name="corr_lamp"))
    P += geo.panel_grid(CW * 2 - 0.04, CL - 0.04, 0.75, (0, -CL / 2, 0.0), "floor_grating", thickness=0.03)
    for sx in (-1, 1):
        for k in range(6):
            P.append(geo.box((0.04, 0.14, 0.012), (sx * 1.3, -7.4 + k * 1.4, 0.018), mat="emissive_amber", name="corr_led"))
    # airlock end: heavy hazard-striped frame around walls and ceiling (open at the floor), docking lights
    P.append(_cp(cp, C.st_rect(q1 + 0.02, q6 - 0.02, -CL, -CL + 0.32, 0.03), -0.16, 0.2, "hazard_stripes", visible=-1,
                             bevel=0.025, step=0.5, name="airlock_ring"))
    for sx in (-1, 1):
        P.append(geo.box((0.06, 0.1, 0.4), (sx * 1.41, -CL + 0.45, 1.6), mat="emissive_cyan", bevel=0.01, name="dock_light"))
    return geo.join(P, "ship_interior")


@family("Ship_Terminal", "Vessels", "ship:terminal", variants=1, budget=(1200, 20000), pivot=None, lods=(1.0,),
        views=((20, 15), (200, 15)), render_res=(640, 560), notes="Shop terminal in ship local space; gameplay box 2.2 x 2.2 x 0.5 at (0, 1.1, 15.65).")
def ship_terminal(v, seed):
    P = []
    zb = HL - 0.35       # box centre z; front face at z = 15.4
    # side profile (Unity z, y): plinth, recessed kick, desk overhang, upright screen housing, top header
    side = [(15.45, 0.0), (15.9, 0.0), (15.9, 2.2), (15.38, 2.2), (15.3, 2.08), (15.36, 1.95), (15.36, 1.0),
            (15.1, 0.92), (15.08, 0.82), (15.42, 0.74), (15.42, 0.12), (15.45, 0.08)]
    side = C.fillet_polygon(side, [0, 0, 0.05, 0.05, 0.04, 0.03, 0.04, 0.03, 0.03, 0.03, 0.02, 0], 2, skip=(0, 1))
    P.append(_yz_prism(side, 1.9, 0.0, "paint_charcoal", "body", bevel=0.02))
    # white desk skin and orange side pillars with cyan strips
    P.append(geo.box((1.96, 0.34, 0.04), U(0, 0.93, 15.25), (-6, 0, 0), "paint_white", bevel=0.015, name="desk"))
    P.append(geo.box((1.6, 0.18, 0.012), U(0, 0.955, 15.22), (-6, 0, 0), "led_strip", name="keys", uv="fit_xy"))
    P.append(geo.box((0.5, 0.14, 0.012), U(0.55, 0.958, 15.33), (-6, 0, 0), "screen_cyan", name="pad", uv="fit_xy"))
    for sx in (-1, 1):
        pil = [(15.4, 0.0), (15.92, 0.0), (15.92, 2.3), (15.3, 2.3), (15.24, 2.18), (15.3, 0.05)]
        pil = C.fillet_polygon(pil, [0, 0, 0.06, 0.06, 0.04, 0], 3, skip=(0, 1, 5))
        P.append(_yz_prism(pil, 0.14, sx * 1.04, "paint_orange", "pillar", bevel=0.03))
        P.append(geo.box((0.02, 0.04, 1.5), U(sx * 0.965, 1.3, 15.33), mat="emissive_cyan", name="pillar_strip"))
    # big screen in a bezel, header with the shop sign glow, top vents and a small antenna
    P.append(geo.box((1.84, 0.06, 1.0), U(0, 1.48, 15.34), mat="plastic_dark", bevel=0.03, name="bezel"))
    P.append(geo.box((1.68, 0.012, 0.86), U(0, 1.48, 15.305), mat="screen_cyan", name="screen", uv="fit_xz"))
    P.append(geo.box((1.9, 0.05, 0.14), U(0, 2.12, 15.31), mat="paint_charcoal", bevel=0.02, name="header"))
    P.append(geo.box((1.7, 0.012, 0.08), U(0, 2.12, 15.283), mat="emissive_amber", name="header_glow"))
    P.append(geo.box((2.24, 0.62, 0.06), U(0, 2.33, zb), mat="paint_charcoal", bevel=0.025, name="cap"))
    P.append(geo.box((1.6, 0.3, 0.012), U(0, 2.365, zb + 0.08), mat="vent_grille", name="cap_vent"))
    P += C.antenna_rod(U(0.85, 2.36, zb + 0.15), (0, 0, 1), 0.35, r=0.008, tip="emissive_cyan")
    P.append(geo.box((1.6, 0.012, 0.3), U(0, 0.45, 15.405), mat="vent_grille", name="kick_vent"))
    P.append(geo.box((1.6, 0.012, 0.03), U(0, 0.68, 15.405), mat="emissive_cyan", name="kick_glow"))
    return geo.join(P, "terminal")


@family("Ship_Crate", "Vessels", "ship:crate", variants=3, budget=(1000, 8000), pivot=None, lods=(1.0, 0.5),
        views=((35, 25),), render_res=(560, 480), notes="Unit cube (1 x 1 x 1) centred; the game scales it to each crate's collider.")
def ship_crate(v, seed):
    P = []
    mat = ["paint_orange", "paint_charcoal", "paint_white_worn"][v]
    trim = ["paint_charcoal", "paint_orange", "paint_charcoal"][v]
    # shell with recessed side panels: a slightly smaller core box + framed edges
    P.append(geo.box((0.9, 0.9, 0.9), mat="dark_metal", bevel=0.03, name="core"))
    for ax in range(3):
        for sg in (-1, 1):
            size = [0.78, 0.78, 0.78]
            size[ax] = 0.03
            loc = [0.0, 0.0, 0.0]
            loc[ax] = sg * 0.455
            P.append(geo.box(tuple(size), tuple(loc), mat=mat, bevel=0.012, name="panel"))
            if ax != 2:
                rib = [0.6, 0.6, 0.6]
                rib[ax] = 0.02
                rib[2] = 0.05
                for dz in (-0.18, 0.18):
                    l2 = list(loc)
                    l2[ax] = sg * 0.475
                    l2[2] = dz
                    P.append(geo.box(tuple(rib), tuple(l2), mat=mat, bevel=0.008, name="rib"))
    # edge frame: 12 bevelled bars + corner caps
    for ax in range(3):
        for a in (-1, 1):
            for b in (-1, 1):
                size = [0.1, 0.1, 0.1]
                size[ax] = 0.86
                loc = [0, 0, 0]
                o = [i for i in range(3) if i != ax]
                loc[o[0]] = a * 0.455
                loc[o[1]] = b * 0.455
                P.append(geo.box(tuple(size), tuple(loc), mat=trim, bevel=0.02, name="edge"))
    for a in (-1, 1):
        for b in (-1, 1):
            for c in (-1, 1):
                P.append(geo.box((0.13, 0.13, 0.13), (a * 0.44, b * 0.44, c * 0.44), mat="dark_metal", bevel=0.03, seg=2, name="corner"))
    # front: stencil label + hazard band; latches and recessed handles on two sides
    P.append(geo.box((0.34, 0.01, 0.16), (0.16, -0.476, -0.02), mat="marking_chevrons", name="label", uv="fit_xz"))
    P.append(geo.box((0.78, 0.012, 0.07), (0, -0.476, 0.3), mat="hazard_stripes" if v != 1 else "paint_yellow", name="stripe"))
    P.append(geo.box((0.1, 0.012, 0.06), (-0.25, -0.476, -0.02), mat="emissive_cyan" if v != 2 else "emissive_amber", name="status"))
    for sx in (-1, 1):
        P.append(geo.box((0.08, 0.04, 0.1), (sx * 0.3, -0.49, 0.45), mat="steel", bevel=0.01, name="latch"))
        P += C.handrail((sx * 0.49, -0.15, 0.1), (sx * 0.49, 0.15, 0.1), 0.05, 0.014, "paint_yellow" if v == 1 else "dark_metal", up=(sx, 0, 0))
    return geo.join(P, "crate")


# Ship hull cross-section (Unity x, y) around the hall (|x| < 8.2, y -0.2 .. 6.2).
SH_HW, SH_Y0, SH_Y1, SH_CT, SH_CB, SH_R = 9.4, -2.2, 8.6, 2.6, 1.8, 0.7
SH_BACK = -0.3
# Corridor tube around the airlock corridor (|x| < 1.7, y -0.2 .. 3.2), ending at the docking plane z = -8.
TB_HW, TB_Y0, TB_Y1, TB_C, TB_CB, TB_R = 2.15, -0.55, 3.7, 0.8, 0.5, 0.3
TB_END = -7.965
POD_X, POD_Y, POD_R = 13.6, 3.0, 2.8


def _sh(d=0.0):
    return C.rounded_octagon_offset(SH_HW, SH_Y0, SH_Y1, SH_CT, SH_CB, SH_R, d)


def _tb(d=0.0):
    return C.rounded_octagon_offset(TB_HW, TB_Y0, TB_Y1, TB_C, TB_CB, TB_R, d)


@family("Ship_Exterior", "Vessels", "ship:exterior", variants=1, budget=(30000, 100000), pivot=None, lods=(1.0, 0.35, 0.12),
        views=((215, 20), (35, 25), (150, -15)), render_res=(800, 560),
        notes="Industrial mother ship around the hall/corridor. Docking collar face at z = -7.965 (capsule hatch plane z = -8).")
def ship_exterior(v, seed):
    rng = random.Random(seed)
    P = []
    full = _sh()
    prof = C.Profile(full)
    L = prof.length
    c1, c2, c3, c4, c5, c6, c7, c8 = _corner_s(prof)
    # --- main hull: charcoal loft (seams), chamfered back edge, tapering into the engine section
    P.append(C.loft([(SH_BACK, _sh(-0.45)), (0.3, full), (17.3, full), (19.4, _sh(-1.1)), (20.4, _sh(-1.4))],
                    "paint_charcoal", name="hull", bevel=0.08, seg=2, angle=30))
    P.append(C.cap_plate(_sh(-1.4), 20.4, 0.2, 1, "paint_charcoal", density=4.0, bevel=0.02, name="hull_front_cap"))
    for t0, t1, d in ((0.2, 0.55, 0.32), (5.75, 6.05, 0.26), (11.35, 11.65, 0.26), (16.95, 17.3, 0.32)):
        P.append(C.band(full, t0, t1, -0.05, d, "paint_charcoal", bevel=0.04, name="hull_frame"))
    secs = [("rear", 0.62, 5.68), ("mid", 6.12, 11.28), ("front", 11.72, 16.88)]
    g = 0.09

    def plate(s0, s1, t0, t1, mat, off=0.17, thick=0.22, r=0.22, mirror=True, holes=(), bevel=0.04):
        res = []
        for side in ((1, -1) if mirror else (1,)):
            o = C.st_rect(s0, s1, t0, t1, r) if side == 1 else _mir(prof, C.st_rect(s0, s1, t0, t1, r), -1)
            res.append(C.conform_plate(prof, o, off, thick, mat, holes=holes, bevel=bevel, step=1.5, name="hull_plate"))
        return res

    s_side_lo, s_side_hi = prof.project((SH_HW, 2.3)), prof.project((SH_HW, 3.9))
    for key, t0, t1 in secs:
        P += plate(c4 + g, (c4 + c5) / 2 - g * 0.5, t0, t1, "paint_white")
        P += plate(c3 + g, c4 - g, t0, t1, "paint_orange" if key != "mid" else "paint_white")
        P += plate(c2 + g, s_side_lo - g * 0.5, t0, t1, "paint_white")
        P += plate(s_side_lo + g * 0.5, s_side_hi - g * 0.5, t0, t1, "paint_orange", off=0.22, thick=0.27, r=0.15)
        P += plate(s_side_hi + g * 0.5, c3 - g, t0, t1, "paint_white")
        P += plate(c1 + g, c2 - g, t0, t1, "paint_charcoal", off=0.12)
        P.append(C.conform_plate(prof, C.st_rect(c8 - L + g, c1 - g, t0, t1, 0.2), 0.12, 0.17, "paint_charcoal", bevel=0.03, step=1.5))
        # layered sub-panels on the roof and sides
        sm = (c4 + c5) / 2
        P += plate(c4 + 0.5, sm - 0.6, t0 + 0.5, t1 - 0.5, "paint_white_worn", off=0.2, thick=0.04, r=0.12, bevel=0.012)
        P += plate(c2 + 0.4, s_side_lo - 0.4, t0 + 0.6, t1 - 0.6, "paint_white_worn", off=0.2, thick=0.04, r=0.12, bevel=0.012)
    # radiator panels on the roof (mid section) and a vent row
    sm = (c4 + c5) / 2
    for dx in (-1, 1):
        o = C.st_rect(sm + dx * 0.6 - 0.9, sm + dx * 0.6 + 0.9, 6.6, 10.8, 0.08)
        P.append(C.conform_plate(prof, o, 0.26, 0.08, "radiator", bevel=0.02, step=1.5, name="radiator"))
    # --- back face (towards the debris field): white plate with the hall windows and the corridor tube
    hall_wins = [[(sx * 4.75 + x, y + 2.85) for x, y in geo.rounded_rect(4.7, 3.5, 0.3, 4)] for sx in (-1, 1)]
    tube = _tb()
    P.append(C.cap_plate(_sh(-0.45), SH_BACK, 0.25, -1, "paint_white", holes=hall_wins + [tube],
                         density=3.0, bevel=0.03, name="back_face"))
    for w in hall_wins:
        P.append(C.loft([(SH_BACK + 0.05, w), (-0.04, w)], "dark_metal", inward=True, name="win_tunnel"))
        P.append(C.band(w, SH_BACK - 0.42, SH_BACK + 0.05, 0.0, 0.3, "paint_charcoal", bevel=0.05, name="win_frame"))
        cx = sum(p[0] for p in w) / len(w)
        brow = [(cx - 2.9, 4.75), (cx + 2.9, 4.75), (cx + 3.2, 5.1), (cx + 2.7, 5.55), (cx - 2.7, 5.55), (cx - 3.2, 5.1)]
        P.append(geo.prism(C.fillet_polygon(brow, 0.1, 2), 0.5, U(0, 0, SH_BACK - 0.3), mat="paint_orange", bevel=0.05, seg=2, name="brow", plane="XZ"))
        P += C.light_strip(U(cx - 2.55, 0.95, SH_BACK - 0.06), U(cx + 2.55, 0.95, SH_BACK - 0.06), 0.08, 0.06, (0, -1, 0), "emissive_cyan")
    # big panel lines / armour on the back face: lower charcoal skirt, corner armour, name plate
    P.append(geo.box((12.0, 0.2, 1.1), U(0, -1.25, SH_BACK - 0.12), mat="paint_charcoal", bevel=0.06, name="skirt"))
    for sx in (-1, 1):
        cap = [(sx * 7.6, -1.5), (sx * 8.9, -1.5), (sx * 8.9, 6.6), (sx * 7.6, 7.6)]
        if sx < 0:
            cap = list(reversed(cap))
        P.append(geo.prism(C.fillet_polygon(cap, 0.25, 3), 0.3, U(0, 0, SH_BACK - 0.12), mat="paint_orange", bevel=0.05, seg=2, name="back_armour", plane="XZ"))
        P.append(geo.box((0.3, 0.12, 0.3), U(sx * 8.25, 7.0, SH_BACK - 0.3), mat="emissive_red" if sx < 0 else "emissive_cyan", bevel=0.03, name="back_marker"))
    # layered panels on the back face: upper band, lower band with vents, pillars beside the corridor tube
    def face_panel(x0, x1, y0, y1, mat, depth=0.1, z=SH_BACK - 0.05, r=0.12):
        pts = [(x + (x0 + x1) / 2, y + (y0 + y1) / 2) for x, y in geo.rounded_rect(x1 - x0, y1 - y0, r, 3)]
        return geo.prism(pts, depth, U(0, 0, z), mat=mat, bevel=0.025, seg=2, name="face_panel", plane="XZ")
    for sx in (-1, 1):
        a, b = sorted((sx * 2.45, sx * 7.45))
        P.append(face_panel(a, b, 5.75, 7.55, "paint_white_worn"))
        P.append(face_panel(a + 0.3, b - 0.3, 6.2, 7.1, "paint_white", depth=0.06, z=SH_BACK - 0.11, r=0.08))
        P.append(face_panel(a, b, -0.65, 0.78, "paint_white_worn"))
        wv = (b - a - 0.9) / 3
        for k in range(3):
            xa = a + 0.45 + k * wv
            P.append(face_panel(xa + 0.1, xa + wv - 0.1, -0.35, 0.45, "vent_grille", depth=0.05, z=SH_BACK - 0.11, r=0.05))
        P.append(face_panel(sx * 2.35 - 0.06, sx * 2.35 + 0.06, -1.4, 7.6, "paint_charcoal", depth=0.16, r=0.04))
    P.append(face_panel(-2.25, 2.25, 4.0, 7.55, "paint_white_worn"))
    P.append(geo.box((3.4, 0.12, 0.6), U(0, 6.9, SH_BACK - 0.16), mat="paint_charcoal", bevel=0.04, name="name_plate"))
    P.append(geo.box((3.0, 0.03, 0.36), U(0, 6.9, SH_BACK - 0.23), mat="marking_chevrons", name="name_mark", uv="fit_xz"))
    P += C.light_strip(U(-1.9, 4.45, SH_BACK - 0.12), U(1.9, 4.45, SH_BACK - 0.12), 0.08, 0.06, (0, -1, 0), "emissive_amber")
    # --- corridor tube to the docking collar
    P.append(C.loft([(TB_END + 0.2, tube), (SH_BACK + 0.05, tube)], "paint_charcoal", name="tube", bevel=0.0))
    tp = C.Profile(tube)
    d1, d2, d3, d4, d5, d6, d7, d8 = _corner_s(tp)
    tsecs = [(-7.4, -5.75), (-5.45, -3.8), (-3.5, -1.85), (-1.55, -0.45)]
    for t0, t1 in tsecs:
        for (a, b, m) in ((d4 + 0.05, d5 - 0.05, "paint_white"), (d3 + 0.05, d4 - 0.05, "paint_white"), (d2 + 0.05, d3 - 0.05, "paint_white"),
                          (d1 + 0.05, d2 - 0.05, "paint_charcoal")):
            for side in ((1,) if m == "paint_white" and a == d4 + 0.05 else (1, -1)):
                o = C.st_rect(a, b, t0, t1, 0.08)
                if side == -1:
                    o = _mir(tp, o, -1)
                P.append(C.conform_plate(tp, o, 0.08, 0.1, m, bevel=0.02, step=0.8, name="tube_plate"))
    for t0, t1 in ((-5.75, -5.45), (-3.8, -3.5), (-1.85, -1.55)):
        P.append(C.band(tube, t0, t1, -0.02, 0.13, "paint_charcoal", bevel=0.02, name="tube_ring"))
    P.append(C.band(tube, TB_END, -7.42, -0.02, 0.3, "paint_orange", bevel=0.04, name="dock_collar"))
    P.append(C.cap_plate(tube, TB_END + 0.01, 0.12, -1, "dark_metal", holes=[_corr_outline()], density=1.0, bevel=0.01, name="dock_face"))
    P.append(C.band(tube, TB_END + 0.06, -7.7, 0.3, 0.4, "hazard_stripes", bevel=0.02, name="collar_stripes"))
    for (x, y) in ((1.9, 3.5), (-1.9, 3.5), (2.25, -0.3), (-2.25, -0.3)):
        P.append(geo.box((0.28, 0.2, 0.28), U(x, y, -7.65), mat="paint_charcoal", bevel=0.04, name="dock_lamp"))
        P.append(geo.box((0.18, 0.04, 0.18), U(x, y, -7.77), mat="emissive_cyan", name="dock_lamp_glow"))
    for sx in (-1, 1):
        P.append(geo.sweep([U(sx * 1.1, 3.78, -4.6), U(sx * 1.6, 5.0, -2.2), U(sx * 2.0, 6.0, SH_BACK - 0.1)], 0.14, "paint_charcoal", sides=10, smooth=0))
        P.append(geo.sweep([U(sx * 1.6, -0.6, -4.6), U(sx * 1.9, -1.0, -2.2), U(sx * 2.0, -1.2, SH_BACK - 0.1)], 0.14, "paint_charcoal", sides=10, smooth=0))
    # --- side nacelles on pylons (engines + habitat), noses towards the debris field
    pod_prof = [(0.0, -3.6), (0.9, -3.48), (1.65, -3.12), (2.2, -2.6), (2.58, -1.9), (2.78, -1.1), (2.8, -0.4), (2.8, 17.6),
                (2.65, 18.8), (2.25, 19.9), (1.7, 20.6), (0.0, 20.6)]
    for sx in (-1, 1):
        c = Vector((sx * POD_X, 0.0, POD_Y))
        P.append(geo.lathe(pod_prof, c, (-90, 0, 0), "paint_white", 40, "pod"))
        for z, w, m in ((0.4, 1.4, "paint_orange"), (5.8, 0.4, "paint_charcoal"), (11.5, 0.4, "paint_charcoal"), (16.9, 0.6, "paint_charcoal")):
            P.append(geo.ring(2.92, 2.75, w, (c.x, z, c.z), (90, 0, 0), m, sides=40, bevel=0.04, seg=2, name="pod_ring"))
        P.append(geo.torus(2.6, 0.07, (c.x, -1.75, c.z), (90, 0, 0), "emissive_cyan", sides=40, ring_sides=6, name="pod_nose_glow"))
        # armour plates on the pod (circle profile, conformal)
        circ = [(c.x + math.cos(2 * math.pi * k / 40) * 2.8, c.z + math.sin(2 * math.pi * k / 40) * 2.8) for k in range(40)]
        cpf = C.Profile(circ)
        a_top = cpf.project((c.x, c.z + 2.8))
        a_out = cpf.project((c.x + sx * 2.8, c.z))
        for t0, t1 in ((1.3, 5.6), (6.2, 11.3), (11.9, 16.7)):
            for (s_mid, w, m) in ((a_top, 2.4, "paint_white_worn"), (a_out, 1.6, "paint_orange")):
                o = C.st_rect(s_mid - w / 2, s_mid + w / 2, t0, t1, 0.15)
                P.append(C.conform_plate(cpf, o, 0.12, 0.15, m, bevel=0.03, step=1.0, name="pod_plate"))
        # habitat windows (warm) and nav light
        for k in range(6):
            z = 1.6 + k * 2.4
            p = Vector((c.x - sx * 0.0, z, c.z)) + Vector((sx * 2.0, 0, 1.96))
            P.append(geo.box((0.5, 0.9, 0.3), p, (0, sx * 45, 0), "paint_charcoal", bevel=0.05, name="pod_window_frame"))
            P.append(geo.box((0.38, 0.72, 0.3), p + Vector((sx * 0.03, 0, 0.03)), (0, sx * 45, 0), "emissive_amber", name="pod_window"))
        P.append(geo.box((0.3, 1.2, 0.3), (sx * (POD_X + 2.86), -0.9, POD_Y), mat="emissive_red" if sx < 0 else "emissive_cyan", bevel=0.05, name="nav_light"))
        # engine bell at the stern
        P += C.nozzle((c.x, 20.6, c.z), (0, 1, 0), 1.0, 1.9, 2.6, mat="titanium", sides=32)
        P.append(geo.torus(1.86, 0.1, (c.x, 23.15, c.z), (90, 0, 0), "emissive_cyan", sides=32, ring_sides=6, name="pod_engine_glow"))
        # RCS blocks on the pod
        for z in (-0.8, 15.8):
            for dz in (1, -1):
                p = Vector((c.x, z, c.z + dz * 2.9))
                P.append(geo.box((0.6, 0.6, 0.35), p, mat="paint_charcoal", bevel=0.08, name="pod_rcs"))
                P += C.nozzle(p + Vector((0, 0, dz * 0.18)), (0, 0, dz), 0.06, 0.14, 0.2, mat="titanium", sides=12)
        # pylon: tapered wing (side profile in z, y) from the hull side into the pod, with struts
        pyl = [(3.2, 2.2), (15.4, 2.2), (14.6, 4.0), (4.4, 4.0)]
        pyl = C.fillet_polygon(pyl, 0.3, 3)
        P.append(_yz_prism(pyl, 2.3, sx * 10.3, "paint_white", "pylon", bevel=0.08))
        P.append(_yz_prism([(5.0, 2.95), (13.0, 2.95), (13.0, 3.25), (5.0, 3.25)], 2.36, sx * 10.3, "paint_orange", "pylon_stripe", bevel=0.02))
        for z in (5.5, 9.5, 13.5):
            P.append(geo.sweep([(sx * 9.55, z, 0.5), (sx * 11.6, z - 0.8, 1.1)], 0.14, "dark_metal", sides=10, smooth=0))
    # --- engine section: block + two main bells, glow rings
    eng = C.rounded_octagon(6.8, -0.6, 6.6, 1.8, 1.4, 0.5, 3)
    P.append(C.loft([(20.3, eng), (23.4, eng), (24.0, C.offset_pts(eng, -0.4))], "paint_charcoal", name="engine_block", bevel=0.06, angle=30))
    P.append(C.cap_plate(C.offset_pts(eng, -0.4), 24.0, 0.1, 1, "dark_metal", density=4.0, name="engine_plate"))
    P.append(C.band(eng, 21.2, 22.0, -0.05, 0.18, "paint_orange", bevel=0.04, name="engine_band"))
    for sx in (-1, 1):
        P += C.nozzle((sx * 3.6, 24.0, 3.0), (0, 1, 0), 1.2, 2.5, 3.6, mat="titanium", sides=40)
        P.append(geo.torus(2.45, 0.13, (sx * 3.6, 27.55, 3.0), (90, 0, 0), "emissive_cyan", sides=40, ring_sides=6, name="engine_glow"))
        P.append(geo.cyl(1.25, 0.2, (sx * 3.6, 24.02, 3.0), (90, 0, 0), "emissive_cyan", sides=32, name="engine_core"))
    # --- roof: bridge/comms block, beacon (prototype beacon light at (0, 9.2, 1)), dish, antennas
    top = SH_Y1 + 0.17
    bridge = C.fillet_polygon([(-2.6, 0.0), (2.6, 0.0), (2.1, 1.4), (-2.1, 1.4)], [0.05, 0.05, 0.25, 0.25], 3)
    P.append(geo.prism(bridge, 4.2, U(0, top, 4.3), mat="paint_white", bevel=0.06, seg=2, name="bridge", plane="XZ"))
    P.append(geo.box((4.4, 0.12, 0.38), U(0, top + 0.85, 2.18), mat="emissive_amber", name="bridge_windows"))
    P.append(geo.box((4.7, 0.18, 0.1), U(0, top + 1.08, 2.2), mat="paint_charcoal", bevel=0.03, name="bridge_visor"))
    P.append(geo.box((3.6, 3.2, 0.12), U(0, top + 1.45, 4.4), mat="paint_charcoal", bevel=0.04, name="bridge_roof"))
    P.append(geo.cyl(0.3, 0.12, U(0, top + 0.04, 1.0), mat="paint_charcoal", sides=16, bevel=0.03, name="beacon_base"))
    P.append(geo.cyl(0.09, 0.32, U(0, top + 0.2, 1.0), mat="aluminum", sides=12, name="beacon_mast"))
    P.append(geo.sphere(0.32, U(0, 9.2, 1.0), mat="emissive_red", seg_u=20, seg_v=10, name="beacon"))
    P.append(geo.torus(0.33, 0.035, U(0, 9.2, 1.0), mat="dark_metal", sides=20, ring_sides=5, name="beacon_cage"))
    P.append(geo.cyl(0.5, 0.3, U(4.6, top + 0.15, 9.5), mat="paint_charcoal", sides=20, bevel=0.04, name="dish_base"))
    P.append(geo.cyl(0.2, 1.3, U(4.6, top + 0.8, 9.5), mat="aluminum", sides=14, name="dish_mast"))
    P += C.dish(Vector(U(4.6, top + 1.45, 9.5)), Vector((0.3, -0.5, 1)).normalized(), 1.9, 0.55)
    P += C.antenna_rod(U(-4.4, top, 7.5), (0, 0, 1), 4.0, r=0.06, tip="emissive_red")
    P += C.antenna_rod(U(-3.6, top, 8.2), (0, 0, 1), 2.4, r=0.045, tip="emissive_cyan")
    P += C.antenna_rod(U(-3.0, top, 14.5), (0, 0, 1), 2.0, r=0.045)
    for sx in (-1, 1):
        for t0, t1 in ((1.0, 5.4), (12.0, 16.5)):
            P += C.handrail(U(sx * 2.8, top, t0), U(sx * 2.8, top, t1), 0.35, 0.05, "paint_yellow")
    # --- belly: two long propellant tanks with orange bands, cargo hatch frames
    for sx in (-1, 1):
        tank = [(0.0, 1.0), (0.8, 1.15), (1.15, 1.7), (1.2, 2.4), (1.2, 15.0), (1.15, 15.7), (0.8, 16.25), (0.0, 16.4)]
        P.append(geo.lathe(tank, (sx * 4.2, 0, SH_Y0 - 1.25), (-90, 0, 0), "paint_white", 28, "tank"))
        for z in (4.0, 9.0, 13.5):
            P.append(geo.ring(1.26, 1.19, 0.5, (sx * 4.2, z, SH_Y0 - 1.25), (90, 0, 0), "paint_orange" if z == 9.0 else "paint_charcoal",
                              sides=28, bevel=0.02, name="tank_band"))
        for z in (3.0, 14.0):
            P.append(geo.box((0.4, 0.6, 0.5), (sx * 4.2, z, SH_Y0 - 0.15), mat="dark_metal", bevel=0.06, name="tank_saddle"))
    for z in (3.5, 9.0, 14.0):
        P.append(geo.box((3.2, 3.0, 0.08), (0, z, SH_Y0 - 0.16), mat="hazard_stripes", bevel=0.02, name="cargo_hatch_frame"))
        P.append(geo.box((2.9, 2.7, 0.1), (0, z, SH_Y0 - 0.18), mat="paint_charcoal", bevel=0.03, name="cargo_hatch"))
    ob = geo.join(P, "ship_exterior")
    geo.wear_swap(ob, seed, 0.3)
    return ob

