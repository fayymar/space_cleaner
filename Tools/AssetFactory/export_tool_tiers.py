"""
Builds the details that bought upgrades add to the tool in the player's hands (three stages per tool, approved by the owner
on 27 Dec 2026 from the sheet of all fifteen). The tool models themselves are not touched: the details are placed on their
surface by ray casts against the game's own FBX files.

    speed     running lights along the left edge: 3, 5, 8        capacity  no, one, two canisters on the left side
    range     no, one, two lenses in front of the emitter        power     no, small, large radiator and a cable
    stage     one, two, three lit orange marks

    python export_tool_tiers.py            (Python with bpy 4.3, as for the other generators)

Output: Assets/SpaceCleaner/Resources/V2/ToolTiers.bytes, little endian, read by ToolTierKit.cs. For each tool (order: TOOLS)
and each stage 1..3 five meshes: solid, glass, and the lights in three groups (every third light, so that they can run).
    mesh: int32 vertices, int32 indices, vertices * (int16 x, y, z, int8 nx, ny, nz, int8 0, uint16 u, v), indices * uint16
Position = value * 0.5 / 32767 metres, Unity axes, tool model space. UV = value / 65535, shared atlas.
"""
import math
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

from core import geo, uv  # noqa: E402

ROOT = os.path.join(HERE, "..", "..", "Assets", "SpaceCleaner")
MODELS = os.path.join(ROOT, "Art", "Models", "Tools")
OUT = os.path.join(ROOT, "Resources", "V2", "ToolTiers.bytes")

# Blender axes: x side (left is negative), y forward, z up.
# front: the emitter (y, z, radius); body: the straight stretch of the left side for the lights (y from, to); lights: height
# above the emitter axis, or on_top: on the upper side at this x; canister, marks, radiator: y; canister_heights: at
# stage 2, at stage 3 upper and lower (free of the gas bottles both nets carry there); scale: size of the details
TOOLS = (
    ("GravityCollector", dict(front=(0.258, 0.0855, 0.118), body=(-0.17, 0.03), canister=-0.085, marks=-0.165)),
    ("NetLauncher", dict(front=(0.274, 0.115, 0.05), body=(-0.165, 0.0), canister=-0.068, marks=-0.15,
                         canister_size=0.68, canister_heights=(0.116, 0.131, 0.108),
                         marks_up=0.0, on_top=-0.028, four=True)),
    ("Graviton", dict(front=(0.330, 0.112, 0.108), body=(-0.10, 0.13), canister=-0.055, marks=-0.195, rear=-0.215,
                      lights=0.075, radiator=-0.262, marks_up=0.0)),
    ("PhaseNet", dict(front=(0.275, 0.080, 0.045), body=(-0.09, 0.17), canister=-0.10, marks=-0.15, lights=0.02,
                      radiator=0.13,
                      canister_size=0.72, canister_heights=(0.075, 0.087, 0.062))),
    ("QuantumRelay", dict(front=(0.4065, 0.105, 0.036), body=(0.02, 0.36), canister=0.10, marks=0.05, scale=0.62)),
)
LIGHT_GROUPS = 3


def load(name):
    """The LOD0 model of the first variant as a ray cast target."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(MODELS, "Tool_%s.fbx" % name))
    model = bpy.data.objects["Tool_%s_V0_LOD0" % name]
    points = [model.matrix_world @ v.co for v in model.data.vertices]
    tree = BVHTree.FromPolygons(points, [tuple(p.vertices) for p in model.data.polygons])
    geo.delete(list(bpy.data.objects))
    return tree


def build(tree, p, stage):
    """The parts of one stage: (solid, glass, light groups)."""
    s = p.get("scale", 1.0)
    front, axis, radius = p["front"]
    rear = p.get("rear", p["marks"])
    solid, glass, lights = [], [], [[] for _ in range(LIGHT_GROUPS)]

    def hit(origin, direction):
        return tree.ray_cast(Vector(origin), Vector(direction))[0]

    def left(y, z):
        return hit((-1, y, z), (1, 0, 0))

    def box(size, at, mat, into=solid, bevel=0.0):
        into.append(geo.box(size, at, mat=mat, bevel=bevel, seg=1))

    def ring(x, y, z, r, thick, mat):
        solid.append(geo.torus(r, thick, (x, y, z), (90, 0, 0), mat, sides=32, ring_sides=8))

    def pane(x, y, z, r):
        # the glass material shows one side only: two discs back to back
        for turn in (90, -90):
            glass.append(geo.lathe([(0.0, 0.0), (r, 0.0)], (x, y, z), (turn, 0, 0), "glass_clear", 32, close_end=False))

    # speed: running lights along the upper left edge, from the rear to the front
    count = (3, 5, 8)[stage - 1]
    y0, y1 = p["body"]
    length = y1 - y0
    for i in range(count):
        y, z = y0 + length * (0.05 + 0.9 * i / (count - 1)), axis + p.get("lights", 0.036) * s
        size = min(0.018, length / count * 0.6)
        h = hit((p["on_top"], y, 1), (0, 0, -1)) if "on_top" in p else left(y, z)
        if h is None:
            raise SystemExit("light %d of %d hangs in the air" % (i + 1, count))
        if "on_top" in p:
            box((0.007, size, 0.004), (h.x, y, h.z + 0.001), "emissive_cyan", lights[i % LIGHT_GROUPS])
        else:
            box((0.004 * s, size, 0.007 * s), (h.x - 0.001, y, z), "emissive_cyan", lights[i % LIGHT_GROUPS])

    # stage: one, two, three marks at the rear of the left side
    for i in range(3):
        y, z = p["marks"] + i * 0.017 * s, axis + p.get("marks_up", 0.022) * s
        h = left(y, z)
        if h is None:
            raise SystemExit("a stage mark hangs in the air")
        if stage > 1 or i == 0:
            box((0.004 * s, 0.009 * s, 0.022 * s), (h.x - 0.001, y, z), "emissive_orange" if i < stage else "dark_metal")

    if stage == 1:
        return solid, glass, lights

    # range: a lens in front of the emitter, inside its outline; fully upgraded, a second, smaller one before it
    if p.get("four"):
        for x in (-0.053, 0.053):
            for dz in (-0.054, 0.054):
                for i in range(stage - 1):
                    ring(x, front + 0.012 + 0.02 * i, axis + dz, 0.024 - 0.003 * i, 0.0045, "paint_orange" if i else "dark_metal")
                pane(x, front + 0.014 + 0.02 * (stage - 2), axis + dz, 0.02)
                for a in (0.0, 2.1, 4.2):
                    box((0.003, 0.04, 0.003), (x + math.cos(a) * 0.023, front, axis + dz + math.sin(a) * 0.023), "dark_metal")
    else:
        for i in range(stage - 1):
            r, y = radius * (0.55 if i else 0.78), front + (0.022 + 0.026 * i) * s
            ring(0, y, axis, r, 0.0055 * s, "paint_orange" if i else "dark_metal")
            pane(0, y, axis, r)
            for a in (0.5, 2.6, 4.7):
                box((0.004 * s, (0.05 + 0.026 * i) * s, 0.004 * s), (math.cos(a) * r, y - 0.025 * s, axis + math.sin(a) * r), "dark_metal")

    # capacity: one, then two canisters lying along the left side
    c = s * p.get("canister_size", 1.0)
    heights = p.get("canister_heights", (axis - 0.014 * s, axis + 0.004 * s, axis - 0.034 * s))
    r, half = 0.0165 * c, 0.031 * c
    cap = [(r * math.sin(a), half + r * math.cos(a)) for a in (i * math.pi / 12 for i in range(7))]
    shell = [(q, -z) for q, z in cap] + cap[::-1]
    for i in range(stage - 1):
        z = heights[i + 1] if stage == 3 else heights[0]
        y = p["canister"]
        hits = [h for h in (left(y + d * c, z) for d in (-0.03, 0.0, 0.03)) if h]
        if not hits:
            raise SystemExit("a canister hangs in the air")
        x = min(h.x for h in hits) - 0.014 * c
        solid.append(geo.lathe(shell, (x, y, z), (90, 0, 0), "paint_white", 20))
        for e in (-1, 1):
            solid.append(geo.cyl(0.0182 * c, 0.009 * c, (x, y + e * 0.024 * c, z), (90, 0, 0), "paint_orange", 20))
        box((0.004 * c, 0.026 * c, 0.006 * c), (x - r, y, z), "emissive_cyan")
        box((0.02 * c, 0.05 * c, 0.012 * c), (x + 0.012 * c, y, z), "dark_metal")

    # power: a radiator on the highest point under it; fully upgraded, taller, longer and hot
    fins, step, width = (7 if stage == 3 else 4), 0.0105 * s, 0.04 * s
    centre = p.get("radiator", rear + 0.02 * s)
    ys = [centre + (i - (fins - 1) / 2) * step for i in range(fins)]
    tops = [h.z for h in (hit((q * width, y, 1), (0, 0, -1)) for y in ys for q in (-0.4, 0.0, 0.4)) if h]
    top = max(tops)
    box((width * 0.8, fins * step + 0.004 * s, 0.005 * s), (0, centre, top + 0.0025 * s), "dark_metal")
    height = (0.024 if stage == 3 else 0.016) * s
    for y in ys:
        box((width, 0.0038 * s, height), (0, y, top + 0.004 * s + height / 2), "dark_metal")
        if stage == 3:
            box((width, 0.0048 * s, 0.0035 * s), (0, y, top + 0.004 * s + height), "emissive_orange")

    # and a cable along the right side; fully upgraded, thicker, with orange clamps
    path, z = [], axis + 0.03 * s
    y0, y1 = rear + 0.02 * s, front - 0.075 * s
    for i in range(7):
        y = y0 + (y1 - y0) * i / 6
        h = hit((1, y, z), (-1, 0, 0))
        if h:
            path.append((min(h.x, 0.10) + (0.012 if i % 2 else 0.006) * s, y, z))
    if len(path) > 2:
        solid.append(geo.sweep(path, (0.0085 if stage == 3 else 0.0055) * s, "rubber", 8, smooth=5))
        if stage == 3:
            for x, y, _ in path[1:-1]:
                ring(x, y, z, 0.0095 * s, 0.0028 * s, "paint_orange")
    return solid, glass, lights


def write(f, parts, label):
    vertices, indices = {}, []
    for obj in parts:
        uv.to_atlas(obj)
        mesh, matrix = obj.data, obj.matrix_world
        turn = matrix.to_3x3().inverted().transposed()
        layer = mesh.uv_layers.active.data
        mesh.calc_loop_triangles()
        for tri in mesh.loop_triangles:
            corner = []
            for loop, vertex in zip(tri.loops, tri.vertices):
                p = matrix @ mesh.vertices[vertex].co
                n = (turn @ mesh.corner_normals[loop].vector).normalized()
                if max(abs(c) for c in p) >= 0.5:
                    raise SystemExit(label + ": outside the half metre")
                key = (tuple(round(c * 32767 / 0.5) for c in (p.x, p.z, p.y)) + tuple(round(c * 127) for c in (n.x, n.z, n.y))
                       + tuple(round(min(max(c, 0.0), 1.0) * 65535) for c in layer[loop].uv))
                corner.append(vertices.setdefault(key, len(vertices)))
            indices.extend((corner[0], corner[2], corner[1]))  # Blender is right-handed, Unity left-handed
    f.write(struct.pack("<ii", len(vertices), len(indices)))
    for v in vertices:
        f.write(struct.pack("<3h4b2H", *v[:6], 0, *v[6:]))
    f.write(struct.pack("<%dH" % len(indices), *indices))
    return len(vertices), len(indices) // 3


with open(OUT, "wb") as out:
    for tool, places in TOOLS:
        target = load(tool)
        for number in (1, 2, 3):
            solid_parts, glass_parts, light_groups = build(target, places, number)
            sizes = [write(out, group, tool) for group in [solid_parts, glass_parts] + light_groups]
            print("##", tool, number, "vertices, triangles:", sizes)
