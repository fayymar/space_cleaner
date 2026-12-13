"""
UVs: every part is projected into its own 0..1 "swatch space" right after it is built; when the model
is complete, `to_atlas` maps each face into the atlas rectangle of the face's material. Because the
swatches are tileable and low-contrast, simple projections read well and stay deterministic.

Modes (part custom property sc_uv):
  box     - per-face dominant-axis projection in metres; swatch = sc_uv_m metres; shrunk to fit if larger
  fit_xy  - planar XY projection stretched over the whole swatch (solar cells, screens, decals)
  fit_xz / fit_yz - the same on the other planes
  cyl     - cylindrical around Z (u = angle, v = height), stretched to the swatch
"""
import math

from materials import library as lib


def project_part(ob):
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    uvl = me.uv_layers.active.data
    mode = ob.get("sc_uv", "box")
    meters = max(1e-3, float(ob.get("sc_uv_m", 0.6)))
    verts = me.vertices
    raw = [None] * len(me.loops)

    if mode.startswith("fit_") or mode == "cyl":
        axes = {"fit_xy": (0, 1), "fit_xz": (0, 2), "fit_yz": (1, 2)}
        for p in me.polygons:
            for li in p.loop_indices:
                co = verts[me.loops[li].vertex_index].co
                if mode == "cyl":
                    raw[li] = ((math.atan2(co.y, co.x) / (2 * math.pi)) % 1.0, co.z)
                else:
                    a, b = axes[mode]
                    raw[li] = (co[a], co[b])
            if mode == "cyl":  # fix the seam: keep a face's u values on the same side
                us = [raw[li][0] for li in p.loop_indices]
                if max(us) - min(us) > 0.5:
                    for li in p.loop_indices:
                        if raw[li][0] < 0.5:
                            raw[li] = (raw[li][0] + 1.0, raw[li][1])
        us = [r[0] for r in raw]
        vs = [r[1] for r in raw]
        u0, u1, v0, v1 = min(us), max(us), min(vs), max(vs)
        du, dv = max(u1 - u0, 1e-6), max(v1 - v0, 1e-6)
        for li, (u, v) in enumerate(raw):
            uvl[li].uv = ((u - u0) / du, (v - v0) / dv)
        return ob

    groups = {0: [], 1: [], 2: []}
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = [(1, 2), (0, 2), (0, 1)][ax]
        sign = 1.0 if n[ax] >= 0 else -1.0
        for li in p.loop_indices:
            co = verts[me.loops[li].vertex_index].co
            # mirror u on back faces so textures are not reversed
            u = co[a] * (sign if ax != 2 else 1.0)
            raw[li] = (u / meters, co[b] / meters)
            groups[ax].append(li)
    span = 1e-6
    offsets = {}
    for ax, lis in groups.items():
        if not lis:
            continue
        us = [raw[li][0] for li in lis]
        vs = [raw[li][1] for li in lis]
        offsets[ax] = (min(us), min(vs))
        span = max(span, max(us) - min(us), max(vs) - min(vs))
    k = 1.0 / span if span > 1.0 else 1.0
    for ax, lis in groups.items():
        ou, ov = offsets.get(ax, (0.0, 0.0))
        for li in lis:
            uvl[li].uv = ((raw[li][0] - ou) * k, (raw[li][1] - ov) * k)
    return ob


def to_atlas(ob):
    """Maps every face's swatch-space UVs into the atlas rectangle of its material."""
    me = ob.data
    uvl = me.uv_layers.active.data
    mats = me.attributes["sc_mat"].data
    rects = [lib.tile_rect(m["key"]) for m in lib.MATERIALS]
    for p in me.polygons:
        u0, v0, u1, v1 = rects[mats[p.index].value]
        for li in p.loop_indices:
            u, v = uvl[li].uv
            u = min(max(u, 0.0), 1.0)
            v = min(max(v, 0.0), 1.0)
            uvl[li].uv = (u0 + u * (u1 - u0), v0 + v * (v1 - v0))
    return ob
