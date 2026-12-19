"""Fits a ready-made hull AROUND a fixed interior box (the capsule cabin / a ship hall) without changing either:
the smallest uniform size and a position for which every sample point of the box (plus a clearance margin) lies inside
the hull's closed surface. Prints the kit-piece values (size = longest edge in metres, pos = bbox centre in the vessel's
space, Blender axes: X = Unity X, Y = Unity Z (forward), Z = Unity Y (up)) for wave spec JSON files.

blender -b --factory-startup --python Tools/ExternalAssets/ea_fit_hull.py -- --src <scene.gltf> [--parts "!=A,!=B"]
        --rot 0,0,-90 --box xmin,xmax,ymin,ymax,zmin,zmax [--margin 0.08] [--prefer +y] [--sizes 6:18:0.1]

Inside test: ray parity along 3 axes (majority), so small gaps in a pack's shell do not break it. Nothing is modelled.
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ea_family as F  # noqa: E402
import ea_prepare as P  # noqa: E402


def cli():
    a = sys.argv[sys.argv.index("--") + 1:]
    d = {"src": None, "parts": "", "rot": "0,0,0", "box": None, "margin": "0.08", "prefer": "+y", "sizes": "4:20:0.1", "step": "0.25", "debug": None}
    for i, v in enumerate(a):
        if v.startswith("--") and v[2:] in d and i + 1 < len(a):
            d[v[2:]] = a[i + 1]
    return d


def box_points(b, margin, step):
    x0, x1, y0, y1, z0, z1 = b
    x0, y0, z0 = x0 - margin, y0 - margin, z0 - margin
    x1, y1, z1 = x1 + margin, y1 + margin, z1 + margin
    pts = []
    xs = np.linspace(x0, x1, max(2, int((x1 - x0) / step) + 1))
    ys = np.linspace(y0, y1, max(2, int((y1 - y0) / step) + 1))
    zs = np.linspace(z0, z1, max(2, int((z1 - z0) / step) + 1))
    for x in xs:
        for y in ys:
            for z in zs:
                if x in (xs[0], xs[-1]) or y in (ys[0], ys[-1]) or z in (zs[0], zs[-1]):
                    pts.append((x, y, z))
    return np.array(pts)


def inside(bvh, p):
    votes = 0
    for d in (Vector((1, 0, 0)), Vector((0, 1, 0.013)), Vector((0.011, 0, 1))):
        n, o = 0, Vector(p)
        for _ in range(64):
            hit = bvh.ray_cast(o, d)
            if hit[0] is None:
                break
            n += 1
            o = hit[0] + d * 1e-4
        votes += n % 2
    return votes >= 2


def main():
    a = cli()
    P.reset()
    parts = [p for p in a["parts"].split(",") if p]
    ob = F.join(F.import_parts(a["src"], parts), "hull")
    F.rotate(ob, [float(x) for x in a["rot"].split(",")])
    mn, mx = F.world_box(ob)
    c = (mn + mx) / 2
    ob.data.transform(Matrix.Translation(-c))   # bbox centre at the origin
    ob.data.update()
    bpy.context.view_layer.update()
    mn, mx = F.world_box(ob)
    dims = mx - mn
    native = max(dims)
    verts = [v.co.copy() for v in ob.data.vertices]
    polys = [tuple(p.vertices) for p in ob.data.polygons]
    bvh = BVHTree.FromPolygons(verts, polys)
    box = [float(x) for x in a["box"].split(",")]
    pts = box_points(box, float(a["margin"]), float(a["step"]))
    bc = np.array([(box[0] + box[1]) / 2, (box[2] + box[3]) / 2, (box[4] + box[5]) / 2])
    s0, s1, ds = [float(x) for x in a["sizes"].split(":")]
    axis = {"x": 0, "y": 1, "z": 2}[a["prefer"][1]]
    sign = 1 if a["prefer"][0] == "+" else -1
    print("FH_NATIVE longest %.3f dims %.3f %.3f %.3f, %d sample points" % (native, dims.x, dims.y, dims.z, len(pts)))
    need = max((box[1] - box[0]) / dims.x, (box[3] - box[2]) / dims.y, (box[5] - box[4]) / dims.z) * native
    s0 = max(s0, math.floor(need / ds) * ds)
    if a.get("debug"):
        # where does the box poke out at a given size? best offset by count of inside points, failures per face
        size = float(a["debug"])
        k = size / native
        span = np.array([dims.x, dims.y, dims.z]) * k * 0.5
        best = None
        for oy in np.linspace(-span[1], span[1], 41):
            for oz in np.linspace(-span[2] * 0.6, span[2] * 0.6, 13):
                hull_c = bc + np.array([0.0, oy, oz])
                ins = np.array([inside(bvh, p) for p in (pts - hull_c) / k])
                if best is None or ins.sum() > best[0]:
                    best = (ins.sum(), hull_c, ins)
        n, hc, ins = best
        bad = pts[~ins]
        print("FH_DEBUG size %.1f best inside %d/%d at pos %s" % (size, n, len(pts), np.round(hc, 2)))
        for lab, m in (("x-", bad[:, 0] < box[0]), ("x+", bad[:, 0] > box[1]), ("y-", bad[:, 1] < box[2]), ("y+", bad[:, 1] > box[3]),
                       ("z-", bad[:, 2] < box[4]), ("z+", bad[:, 2] > box[5])):
            print("FH_DEBUG face %s outside %d" % (lab, int(m.sum())))
        return
    for size in np.arange(s0, s1 + 1e-9, ds):
        k = size / native
        # hull centre offsets relative to the box centre, in metres (vessel space); search a coarse grid
        best = None
        span = np.array([dims.x, dims.y, dims.z]) * k * 0.5
        for oy in np.linspace(-span[1], span[1], 41):
            for oz in np.linspace(-span[2] * 0.6, span[2] * 0.6, 13):
                off = np.array([0.0, oy, oz])
                hull_c = bc + off
                local = (pts - hull_c) / k
                ok = all(inside(bvh, p) for p in local)
                if ok:
                    score = sign * (-off[axis])   # prefer: the box as far toward +y (the hull's centre behind it)
                    if best is None or score > best[0]:
                        best = (score, hull_c.copy())
        if best is not None:
            hc = best[1]
            print("FH_FIT size %.2f (scale %.4f) pos %.3f,%.3f,%.3f  hull dims %.2f x %.2f x %.2f m" % (
                size, k, hc[0], hc[1], hc[2], dims.x * k, dims.y * k, dims.z * k))
            return
    print("FH_NONE no size in range fits the box")


if __name__ == "__main__":
    main()
