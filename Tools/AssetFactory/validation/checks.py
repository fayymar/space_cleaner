"""Automatic model checks. Errors fail the family; warnings are reported in the manifest."""
import math

from materials import library as lib


def check(ob, budget=None, expect_max_dim=None):
    me = ob.data
    errors, warnings = [], []
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    if tris == 0:
        errors.append("no faces")
    if budget and tris > budget[1]:
        warnings.append("triangles %d above budget %d" % (tris, budget[1]))
    if budget and tris < budget[0]:
        warnings.append("triangles %d below budget %d" % (tris, budget[0]))
    if not me.uv_layers:
        errors.append("no UVs")
    else:
        bad = sum(1 for d in me.uv_layers.active.data if not (-1e-4 <= d.uv[0] <= 1.0001 and -1e-4 <= d.uv[1] <= 1.0001))
        if bad:
            errors.append("%d UVs outside 0..1" % bad)
    if "sc_mat" not in me.attributes:
        errors.append("faces have no material attribute")
    nan = any(any(math.isnan(c) for c in v.co) for v in me.vertices)
    if nan:
        errors.append("NaN vertex")
    degenerate = sum(1 for p in me.polygons if p.area < 1e-9)
    if degenerate:
        warnings.append("%d degenerate faces" % degenerate)
    xs = [v.co.x for v in me.vertices] or [0]
    ys = [v.co.y for v in me.vertices] or [0]
    zs = [v.co.z for v in me.vertices] or [0]
    size = (max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs))
    if expect_max_dim and abs(max(size) - expect_max_dim) > expect_max_dim * 0.08:
        warnings.append("max dimension %.2f, expected %.2f" % (max(size), expect_max_dim))
    if len(me.materials) == 0:
        errors.append("no material slot")
    used = sorted({lib.MATERIALS[d.value]["key"] for d in me.attributes["sc_mat"].data}) if "sc_mat" in me.attributes else []
    return {
        "name": ob.name, "tris": tris, "verts": len(me.vertices),
        "size_unity": [round(size[0], 3), round(size[2], 3), round(size[1], 3)],  # Unity x, y(up), z
        "materials": used, "errors": errors, "warnings": warnings,
    }
