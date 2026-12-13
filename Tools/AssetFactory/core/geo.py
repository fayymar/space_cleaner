"""
Geometry toolkit of the Asset Factory (runs inside Blender).

Coordinates: Blender Z is up (= Unity +Y) and Blender +Y is forward (= Unity +Z); X is shared.
The FBX export + Unity's "Bake Axis Conversion" map Blender (x, y, z) to Unity (x, z, y) with no
rotation or scale on the imported objects (verified by an import probe, see docs/art/ART_DECISIONS.md).

A model is built from *parts*: each part is a mesh object whose faces carry two integer face
attributes, `sc_mat` (index into materials/library.py) and `sc_part`, plus a UV map that is first
normalised to the part ("0..1 of its swatch") and only mapped into the atlas rectangle at the end
(core/uv.py), after damage passes may have changed face materials. Bevel + weighted normals are
applied per part, so silhouettes get real rounded edges and flat faces shade cleanly.
"""
import math
import random

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector, noise

from core import uv
from materials import library as lib

_part_counter = [0]


# ------------------------------------------------------------------ scene

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _part_counter[0] = 0


def link(ob):
    bpy.context.scene.collection.objects.link(ob)
    return ob


def delete(obs):
    for ob in obs if isinstance(obs, (list, tuple)) else [obs]:
        me = ob.data if ob.type == "MESH" else None
        bpy.data.objects.remove(ob, do_unlink=True)
        if me is not None and me.users == 0:
            bpy.data.meshes.remove(me)


def xform(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    """Matrix from location, Euler rotation in DEGREES (XYZ) and scale."""
    r = Euler([math.radians(a) for a in rot], "XYZ").to_matrix().to_4x4()
    s = Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    return Matrix.Translation(Vector(loc)) @ r @ s


# ------------------------------------------------------------------ part creation

def _finish_bm(name, bm, mat, uv="box", uv_meters=None, flip=False, recalc=True):
    _part_counter[0] += 1
    pid = _part_counter[0]
    ml = bm.faces.layers.int.get("sc_mat") or bm.faces.layers.int.new("sc_mat")
    pl = bm.faces.layers.int.get("sc_part") or bm.faces.layers.int.new("sc_part")
    mi = lib.INDEX[mat]
    for f in bm.faces:
        f[ml] = mi
        f[pl] = pid
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    if flip:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = link(bpy.data.objects.new(name, me))
    ob["sc_mat"] = mat
    ob["sc_uv"] = uv
    ob["sc_uv_m"] = uv_meters or lib.material(mat).get("meters", 0.6)
    return ob


def box(size, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", bevel=0.0, seg=2, name="box", uv="box", **kw):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0, matrix=xform(loc, rot, size))
    ob = _finish_bm(name, bm, mat, uv)
    return finalize(ob, bevel, seg, **kw)


def cyl(r, depth, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", sides=24, r2=None, bevel=0.0, seg=2,
        name="cyl", caps=True, uv="box", **kw):
    """Cylinder / cone along local Z, centred on loc."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=sides, radius1=r,
                          radius2=r if r2 is None else r2, depth=depth, matrix=xform(loc, rot))
    ob = _finish_bm(name, bm, mat, uv)
    return finalize(ob, bevel, seg, **kw)


def sphere(r, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", seg_u=24, seg_v=12, scale=(1, 1, 1), name="sphere", **kw):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg_u, v_segments=seg_v, radius=r, matrix=xform(loc, rot, scale))
    ob = _finish_bm(name, bm, mat)
    return finalize(ob, 0.0, 1, **kw)


def lathe(profile, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", sides=32, name="lathe", bevel=0.0, seg=2,
          arc=360.0, close_start=True, close_end=True, uv="box", flip=False, arc_start=0.0, **kw):
    """Revolves a profile [(radius, z), ...] around local Z. Ends with radius 0 close to a point;
    otherwise they are capped with an n-gon when close_start/close_end."""
    bm = bmesh.new()
    m = xform(loc, rot)
    full = abs(arc - 360.0) < 1e-3
    steps = sides if full else sides + 1
    rings = []
    for (r, z) in profile:
        ring = []
        for i in range(steps):
            a = math.radians(arc_start) + math.radians(arc) * i / sides
            if r <= 1e-6:
                if ring:
                    ring.append(ring[0])
                    continue
            ring.append(bm.verts.new(m @ Vector((math.cos(a) * r, math.sin(a) * r, z))))
        rings.append(ring)
    seg_count = sides if full else sides
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(seg_count):
            j = (i + 1) % steps if full else i + 1
            quad = [a[i], a[j], b[j], b[i]]
            uniq = []
            for v in quad:
                if v not in uniq:
                    uniq.append(v)
            if len(uniq) >= 3:
                try:
                    bm.faces.new(uniq)
                except ValueError:
                    pass
    if full:
        if close_start and profile[0][0] > 1e-6:
            bm.faces.new(list(reversed(rings[0])))
        if close_end and profile[-1][0] > 1e-6:
            bm.faces.new(rings[-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
    # Open surfaces: orient faces outward from the axis explicitly (recalc is unreliable when not closed).
    closed = full and all(e.is_manifold for e in bm.edges)
    if not closed:
        bm.normal_update()
        inv = m.inverted()
        inv3 = inv.to_3x3()
        for f in bm.faces:
            ln = (inv3 @ f.normal).normalized()
            lc = inv @ f.calc_center_median()
            if Vector((lc.x, lc.y, 0.0)).dot(ln) < 0:
                f.normal_flip()
    ob = _finish_bm(name, bm, mat, uv, flip=flip, recalc=closed)
    return finalize(ob, bevel, seg, **kw)


def torus(R, r, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", sides=32, ring_sides=10, name="torus", **kw):
    prof = [(R + r * math.cos(2 * math.pi * i / ring_sides), r * math.sin(2 * math.pi * i / ring_sides)) for i in range(ring_sides + 1)]
    return lathe(prof, loc, rot, mat, sides, name, close_start=False, close_end=False, **kw)


def ring(r_out, r_in, depth, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", sides=32, bevel=0.0, seg=2, name="ring", **kw):
    """Flat washer/collar: a closed annulus extruded along local Z."""
    h = depth * 0.5
    prof = [(r_in, -h), (r_out, -h), (r_out, h), (r_in, h), (r_in, -h)]
    return lathe(prof, loc, rot, mat, sides, name, bevel=bevel, seg=seg, close_start=False, close_end=False, **kw)


_PLANES = {
    "XY": lambda u, v, w: (u, v, w),
    "YZ": lambda u, v, w: (w, u, v),   # outline in (Y, Z), extruded along X
    "XZ": lambda u, v, w: (u, w, v),   # outline in (X, Z), extruded along Y
}


def prism(points2d, depth, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", bevel=0.0, seg=2, name="prism", uv="box",
          plane="XY", **kw):
    """Extrudes a 2D outline (any winding, may be concave) by depth (centred). plane picks the outline plane."""
    bm = bmesh.new()
    m = xform(loc, rot)
    h = depth * 0.5
    P = _PLANES[plane]
    bot = [bm.verts.new(m @ Vector(P(x, y, -h))) for x, y in points2d]
    top = [bm.verts.new(m @ Vector(P(x, y, h))) for x, y in points2d]
    n = len(points2d)
    bm.faces.new(bot)
    bm.faces.new(top)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new([bot[i], bot[j], top[j], top[i]])
    ob = _finish_bm(name, bm, mat, uv)
    return finalize(ob, bevel, seg, **kw)


def curved_plate(width, length, thickness, radius=None, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white",
                 inner_mat=None, keep=None, seg=(16, 16), jitter=0.0, seed=0, bevel=0.004, name="plate", uv="box", **kw):
    """
    Sheet-metal plate in the XY plane (width along X, length along Y), optionally rolled around the Y
    axis with `radius` (edges bend down, -Z), given thickness by Solidify. keep(u, v) -> bool removes grid
    cells (holes, torn edges); jitter breaks up the stair-stepped outline of removed cells.
    inner_mat paints the underside (unpainted metal inside hulls and tanks).
    """
    rng = random.Random(seed)
    bm = bmesh.new()
    sx, sy = seg
    grid = {}
    for i in range(sx + 1):
        for j in range(sy + 1):
            grid[i, j] = bm.verts.new((-width / 2 + width * i / sx, -length / 2 + length * j / sy, 0.0))
    for i in range(sx):
        for j in range(sy):
            u = -width / 2 + width * (i + 0.5) / sx
            v = -length / 2 + length * (j + 0.5) / sy
            if keep is None or keep(u, v):
                bm.faces.new([grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1]])
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    if jitter > 0:
        for v in bm.verts:
            if v.is_boundary:
                v.co.x += (rng.random() - 0.5) * jitter
                v.co.y += (rng.random() - 0.5) * jitter
    return _plate_finish(bm, thickness, radius, loc, rot, mat, inner_mat, bevel, name, uv, **kw)


def outline_plate(outline, thickness, radius=None, loc=(0, 0, 0), rot=(0, 0, 0), mat="paint_white", inner_mat=None,
                  holes=(), density=0.06, bevel=0.004, name="plate", uv="box", seed=0, **kw):
    """
    Sheet from an arbitrary 2D outline (e.g. geo.jagged(...) torn edges) with optional hole outlines.
    Constrained Delaunay triangulation with interior points every `density` metres, so the sheet can
    be rolled (radius), dented and warped like the grid plate, but with clean irregular edges.
    """
    from mathutils import geometry as mg
    rng = random.Random(seed)
    pts = [Vector((x, y)) for x, y in outline]
    edges, faces = [], []
    loops = [list(outline)] + [list(h) for h in holes]
    coords = []
    for lp in loops:
        start = len(coords)
        coords += [Vector((x, y)) for x, y in lp]
        idx = list(range(start, len(coords)))
        faces.append(idx)
        edges += [(idx[i], idx[(i + 1) % len(idx)]) for i in range(len(idx))]
    xs = [p.x for p in pts]
    ys = [p.y for p in pts]
    y = min(ys) + density * 0.5
    row = 0
    while y < max(ys):
        x = min(xs) + density * (0.5 + 0.5 * (row % 2))
        while x < max(xs):
            coords.append(Vector((x + (rng.random() - 0.5) * density * 0.3, y + (rng.random() - 0.5) * density * 0.3)))
            x += density
        y += density * 0.87
        row += 1
    out = mg.delaunay_2d_cdt(coords, edges, faces, 2, 1e-6)  # 2 = inside, holes removed
    vco, _e, ofaces = out[0], out[1], out[2]
    bm = bmesh.new()
    vs = [bm.verts.new((c.x, c.y, 0.0)) for c in vco]
    for f in ofaces:
        if len(f) >= 3:
            try:
                bm.faces.new([vs[i] for i in f])
            except ValueError:
                pass
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    return _plate_finish(bm, thickness, radius, loc, rot, mat, inner_mat, bevel, name, uv, **kw)


def _plate_finish(bm, thickness, radius, loc, rot, mat, inner_mat, bevel, name, uv, **kw):
    if radius:
        for v in bm.verts:
            a = v.co.x / radius
            v.co.x = math.sin(a) * radius
            v.co.z = math.cos(a) * radius - radius
    m = xform(loc, rot)
    bm.transform(m)
    for f in bm.faces:  # face the outside (+Z of the plate) consistently
        if (m.to_3x3().inverted() @ f.normal).z < 0:
            f.normal_flip()
    ob = _finish_bm(name, bm, mat, uv, recalc=False)
    s = ob.modifiers.new("Solid", "SOLIDIFY")
    s.thickness = thickness
    s.offset = -1.0
    s.use_even_offset = True
    s.use_rim = True
    ob = finalize(ob, bevel, 1, **kw)
    if inner_mat:
        up = (m.to_3x3() @ Vector((0, 0, 1))).normalized()
        me = ob.data
        attr = me.attributes["sc_mat"]
        mi = lib.INDEX[inner_mat]
        for p in me.polygons:
            if p.normal.dot(up) < -0.35 or (radius and _inner_rolled(p, m, radius)):
                attr.data[p.index].value = mi
    return ob


def _inner_rolled(p, m, radius):
    lc = m.inverted() @ p.center
    ln = (m.to_3x3().inverted() @ p.normal).normalized()
    axis_pt = Vector((0.0, lc.y, -radius))
    return (lc - axis_pt).normalized().dot(ln) < -0.35


def sweep(points, radius, mat="rubber", sides=8, name="sweep", smooth=3, caps=True, radius_end=None, **kw):
    """Tube along a polyline (Catmull-Rom smoothed). Cables, hoses, pipes, handrails."""
    pts = [Vector(p) for p in points]
    if smooth and len(pts) > 2:
        dense = []
        ext = [pts[0] * 2 - pts[1]] + pts + [pts[-1] * 2 - pts[-2]]
        for i in range(1, len(ext) - 2):
            p0, p1, p2, p3 = ext[i - 1], ext[i], ext[i + 1], ext[i + 2]
            for s in range(smooth):
                t = s / smooth
                t2, t3 = t * t, t * t * t
                dense.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
        dense.append(pts[-1])
        pts = dense
    bm = bmesh.new()
    rings = []
    tangent = (pts[1] - pts[0]).normalized()
    normal = tangent.orthogonal().normalized()
    for i, p in enumerate(pts):
        if i < len(pts) - 1:
            nt = (pts[i + 1] - p).normalized()
        else:
            nt = tangent
        t_avg = (tangent + nt).normalized() if i > 0 else nt
        # parallel transport
        normal = (normal - t_avg * normal.dot(t_avg)).normalized()
        binormal = t_avg.cross(normal)
        rr = radius if radius_end is None else radius + (radius_end - radius) * i / (len(pts) - 1)
        ring_v = [bm.verts.new(p + (normal * math.cos(2 * math.pi * k / sides) + binormal * math.sin(2 * math.pi * k / sides)) * rr)
                  for k in range(sides)]
        rings.append(ring_v)
        tangent = nt
    for a, b in zip(rings[:-1], rings[1:]):
        for k in range(sides):
            bm.faces.new([a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k]])
    if caps:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    ob = _finish_bm(name, bm, mat)
    return finalize(ob, 0.0, 1, **kw)


def panel_grid(width, length, tile, center=(0, 0, 0), mat="floor_plate", gap=0.012, thickness=0.02, name="tiles", bevel=0.0):
    """
    Large flat surface (XY plane, normal +Z) made of tile-sized plates. Keeps texel density constant
    (one swatch per plate), so high-frequency materials (tread plate, grating) are not stretched, and
    the seams read as real floor/wall panels.
    """
    nx = max(1, int(round(width / tile)))
    ny = max(1, int(round(length / tile)))
    tw, tl = width / nx, length / ny
    parts = []
    for i in range(nx):
        for j in range(ny):
            x = center[0] - width / 2 + tw * (i + 0.5)
            y = center[1] - length / 2 + tl * (j + 0.5)
            parts.append(box((tw - gap, tl - gap, thickness), (x, y, center[2]), mat=mat, bevel=bevel, seg=1, name=name))
    return parts


def hex_prism(r, depth, loc=(0, 0, 0), rot=(0, 0, 0), mat="steel", bevel=0.0, name="hex", **kw):
    return cyl(r, depth, loc, rot, mat, sides=6, bevel=bevel, name=name, **kw)


def rounded_rect(w, h, radius, steps=4):
    """2D outline of a rectangle with rounded corners, centred on the origin."""
    pts = []
    radius = min(radius, w * 0.5 - 1e-4, h * 0.5 - 1e-4)
    for cx, cy, a0 in ((w / 2 - radius, h / 2 - radius, 0), (-w / 2 + radius, h / 2 - radius, 90),
                       (-w / 2 + radius, -h / 2 + radius, 180), (w / 2 - radius, -h / 2 + radius, 270)):
        for i in range(steps + 1):
            a = math.radians(a0 + 90.0 * i / steps)
            pts.append((cx + math.cos(a) * radius, cy + math.sin(a) * radius))
    return pts


def chamfer_rect(w, h, c):
    """Octagonal 2D outline (rectangle with 45-degree chamfered corners)."""
    c = min(c, w * 0.49, h * 0.49)
    x, y = w / 2, h / 2
    return [(x - c, y), (-x + c, y), (-x, y - c), (-x, -y + c), (-x + c, -y), (x - c, -y), (x, -y + c), (x, y - c)]


def jagged(points2d, amount, seed, keep=None, subdiv=3):
    """Torn-edge outline: subdivides edges and jitters them inward. keep(i) -> True keeps an edge straight."""
    rng = random.Random(seed)
    out = []
    n = len(points2d)
    cx = sum(p[0] for p in points2d) / n
    cy = sum(p[1] for p in points2d) / n
    for i in range(n):
        a, b = points2d[i], points2d[(i + 1) % n]
        out.append(a)
        if keep is not None and keep(i):
            continue
        for s in range(1, subdiv + 1):
            t = s / (subdiv + 1)
            x, y = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t
            dx, dy = cx - x, cy - y
            ln = math.hypot(dx, dy) or 1.0
            j = amount * (0.3 + rng.random()) * (1 if s % 2 else 0.35)
            out.append((x + dx / ln * j, y + dy / ln * j))
    return out


# ------------------------------------------------------------------ modifiers & finishing

def finalize(ob, bevel=0.0, seg=2, angle=40.0, smooth_angle=35.0, weighted=True, bend=None, harden=True):
    """Applies bevel (rounded edges), optional bend and weighted normals, then bakes them into the mesh."""
    me = ob.data
    if bevel > 0:
        b = ob.modifiers.new("Bevel", "BEVEL")
        b.width = bevel
        b.segments = seg
        b.limit_method = "ANGLE"
        b.angle_limit = math.radians(angle)
        b.harden_normals = harden
        b.miter_outer = "MITER_ARC"
        b.profile = 0.6 if seg > 1 else 0.5
    if bend:
        d = ob.modifiers.new("Bend", "SIMPLE_DEFORM")
        d.deform_method = "BEND"
        d.angle = math.radians(bend[0])
        d.deform_axis = bend[1] if len(bend) > 1 else "Z"
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(smooth_angle))
    if weighted:
        w = ob.modifiers.new("WN", "WEIGHTED_NORMAL")
        w.keep_sharp = True
        w.weight = 50
    apply_modifiers(ob)
    return uv.project_part(ob)


def apply_modifiers(ob):
    if not ob.modifiers:
        return ob
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    new_me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data
    ob.modifiers.clear()
    ob.data = new_me
    new_me.name = old.name
    if old.users == 0:
        bpy.data.meshes.remove(old)
    return ob


def join(parts, name):
    parts = [p for p in parts if p is not None]
    if not parts:
        raise ValueError("join: no parts for " + name)
    target = parts[0]
    if len(parts) > 1:
        with bpy.context.temp_override(active_object=target, object=target, selected_objects=parts,
                                       selected_editable_objects=parts):
            bpy.ops.object.join()
    target.name = name
    target.data.name = name
    return target


def duplicate(ob, name):
    new = ob.copy()
    new.data = ob.data.copy()
    new.name = name
    new.data.name = name
    return link(new)


def transform(ob, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    ob.data.transform(xform(loc, rot, scale))
    if scale[0] * scale[1] * scale[2] < 0:
        ob.data.flip_normals()
    ob.data.update()
    return ob


def mirror_copy(ob, axis=0, name=None):
    """Copy mirrored across a local axis (0=X). Custom normals are mirrored by mesh.transform."""
    c = duplicate(ob, name or ob.name + "_m")
    s = [1, 1, 1]
    s[axis] = -1
    return transform(c, scale=s)


# ------------------------------------------------------------------ vertex-level damage

def dent(ob, center, radius, depth, seed=0):
    """Pushes vertices near `center` inward along their normal (smooth falloff + noise)."""
    me = ob.data
    c = Vector(center)
    for v in me.vertices:
        d = (v.co - c).length
        if d < radius:
            f = (1.0 - d / radius) ** 2 * (0.75 + 0.5 * noise.noise(v.co * 6.0 + Vector((seed, 0, 0))))
            v.co -= v.normal * depth * f
    me.update()
    return ob


def warp(ob, amp, freq=1.5, seed=0):
    """Low-frequency noise displacement: bent, battered sheet metal."""
    off = Vector((seed * 13.1, seed * 7.7, seed * 3.3))
    for v in ob.data.vertices:
        v.co += noise.noise_vector(v.co * freq + off) * amp
    ob.data.update()
    return ob


def set_material_where(ob, mat, predicate, only_from=None):
    """Reassigns face materials (e.g. scorch marks) where predicate(face_center) is true."""
    me = ob.data
    attr = me.attributes["sc_mat"]
    mi = lib.INDEX[mat]
    allowed = None if only_from is None else {lib.INDEX[k] for k in only_from}
    for p in me.polygons:
        if allowed is not None and attr.data[p.index].value not in allowed:
            continue
        if predicate(p.center):
            attr.data[p.index].value = mi
    return ob


def scorch(ob, center, radius, seed=0, core=0.45):
    """
    Burn mark with a noisy edge: an outer ring of sooty paint (organic soot is in the texture itself)
    and a core of burnt metal. Uses library.SCORCH transitions, so each surface burns plausibly.
    """
    c = Vector(center)
    off = Vector((seed, seed * 0.5, 0))
    me = ob.data
    attr = me.attributes["sc_mat"]
    trans = {lib.INDEX[k]: (lib.INDEX[a], lib.INDEX[b]) for k, (a, b) in lib.SCORCH.items()}
    for p in me.polygons:
        mi = attr.data[p.index].value
        if mi not in trans:
            continue
        d = (p.center - c).length / (radius * (0.7 + 0.6 * noise.noise(p.center * 3.5 + off)))
        if d < core:
            attr.data[p.index].value = trans[mi][1]
        elif d < 1.0:
            attr.data[p.index].value = trans[mi][0]
    return ob


def boolean_cut(ob, cutter):
    """Exact boolean difference (ruptures, torn openings). The cutter is deleted."""
    mod = ob.modifiers.new("Cut", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.solver = "EXACT"
    mod.object = cutter
    cutter.hide_render = True
    apply_modifiers(ob)
    delete(cutter)
    return ob


def wear_swap(ob, seed, chance, pairs=(("paint_white", "paint_white_worn"), ("paint_orange", "paint_orange_worn"),
                                       ("hazard_stripes", "hazard_stripes_worn"))):
    """Per-part wear: swaps clean paints for their worn variants on a random subset of parts."""
    rng = random.Random(seed)
    me = ob.data
    mats = me.attributes["sc_mat"]
    parts = me.attributes["sc_part"]
    swap = {lib.INDEX[a]: lib.INDEX[b] for a, b in pairs}
    chosen = {}
    for p in me.polygons:
        pid = parts.data[p.index].value
        if pid not in chosen:
            chosen[pid] = rng.random() < chance
        mi = mats.data[p.index].value
        if chosen[pid] and mi in swap:
            mats.data[p.index].value = swap[mi]
    return ob


def delete_faces_where(ob, predicate):
    """Removes faces (holes, missing parts) whose centre satisfies predicate."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    kill = [f for f in bm.faces if predicate(f.calc_center_median())]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()
    return ob


def bounds(ob):
    xs = [v.co.x for v in ob.data.vertices]
    ys = [v.co.y for v in ob.data.vertices]
    zs = [v.co.z for v in ob.data.vertices]
    return Vector((min(xs), min(ys), min(zs))), Vector((max(xs), max(ys), max(zs)))


def center_and_fit(ob, max_dim=None, pivot="center"):
    """Moves the mesh so its bounds centre is the origin (or the base centre) and optionally scales it."""
    lo, hi = bounds(ob)
    c = (lo + hi) * 0.5
    if pivot == "base":
        c.z = lo.z
    transform(ob, loc=(-c.x, -c.y, -c.z))
    if max_dim:
        size = max(hi - lo)
        if size > 1e-6:
            k = max_dim / size
            transform(ob, scale=(k, k, k))
    return ob
