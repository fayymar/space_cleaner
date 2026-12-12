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
