"""
Exports the four tools of our own split into the parts they are built from, for the "take apart" view of the shop hologram.

The game models are single meshes; their generators (generators/m13_equipment.py, v24_tools.py) still know every part. The
shape is the same: only the grouping is added. The hologram needs no textures, so a file holds positions, normals and
triangles. The quantum relay is somebody else's single mesh and stays whole.

    python export_tool_parts.py            (Python with bpy 4.3, as for the other generators)

Output: Assets/SpaceCleaner/Resources/V2/<Tool>Parts.bytes, little endian:
    int32 parts; per part: int32 vertices, int32 indices, vertices * (int16 x, y, z, int8 nx, ny, nz, int8 0),
    indices * uint16. Position = value * 0.5 / 32767 metres, Unity axes. Order of the parts: TOOLS below = V2ShopHologram.
"""
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import bpy  # noqa: E402

from core import geo  # noqa: E402
from generators import m13_equipment, v24_tools  # noqa: E402

OUT = os.path.join(HERE, "..", "..", "Assets", "SpaceCleaner", "Resources", "V2")

# file, generator, name of its final mesh, vertices of the game model (LOD0: a different number means that the generator
# and the FBX no longer match), parts in file order: name -> beginnings of the generator's part names; "body" is the rest
TOOLS = (
    ("Gravity", m13_equipment.gravity_collector, "gravity", 10822, (
        ("body", ()),
        ("emitter", ("funnel", "lip", "emitter_ring", "lens", "graviton_core")),
        ("chamber", ("chamber", "field_", "caught")),
        ("coils", ("coil_", "winding", "sweep")),
        ("battery", ("spine", "screen", "led")),
        ("grips", ()))),
    ("Net", m13_equipment.net_launcher, "net_launcher", 11384, (
        ("body", ()),
        ("barrel", ("barrel", "edge_bumper", "b_", "bezel", "pod_tube", "tube_lip", "rangefinder", "rf_", "readout", "ready_led",
                    "handle", "neck")),
        ("canister", ("canister", "net_")),
        ("pods", ("pod_", "clip_loop")),
        ("bottle", ("gas_bottle", "bottle_", "valve")),
        ("grips", ()))),
    ("Graviton", v24_tools.graviton, "graviton", 9702, (
        ("body", ()),
        ("emitter", ("throat", "bell", "mouth_ring", "field_ring", "core", "collar", "shoe")),
        ("coils", ("block_", "cell", "lead")),
        ("battery", ("compactor", "rear_", "ready_led", "pressure_")),
        ("grips", ("fg_", "foregrip")))),
    ("Phase", v24_tools.phase_net, "phase_net", 9933, (
        ("body", ()),
        ("emitter", ("tube", "gas_cart", "cart_cap", "reg", "collar", "mouth_ring", "ready_ring", "bore_end", "emitter_core")),
        ("petals", ("hinge", "arm", "knee", "petal", "field_plate", "node", "actuator")),
        ("reactor", ("reactor_", "cage", "coil", "saddle", "lead")),
        ("grips", ()))),
)


def part_of(obj, parts):
    name = obj.name.split(".")[0]
    if name in v24_tools.HANDLE:
        # the net launcher also has a gas hose, in front of the grip
        front = max((obj.matrix_world @ v.co).y for v in obj.data.vertices)
        return "bottle" if name.startswith("hose") and front > 0.0 and any(p == "bottle" for p, _ in parts) else "grips"
    best, longest = "body", 0
    for part, beginnings in parts:
        for b in beginnings:
            if name.startswith(b) and len(b) > longest:
                best, longest = part, len(b)
    return best


def built_parts(generator, mesh_name):
    got, real = [], geo.join

    def join(parts, name):
        if name == mesh_name:
            got.extend(parts)
            return parts[0]
        return real(parts, name)

    geo.join = join
    try:
        generator(0, 0)
    finally:
        geo.join = real
    return got


def export(file, generator, mesh_name, expected, parts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    groups = {p: ({}, []) for p, _ in parts}
    total = 0
    for obj in built_parts(generator, mesh_name):
        total += len(obj.data.vertices)
        vertices, indices = groups[part_of(obj, parts)]
        mesh, matrix = obj.data, obj.matrix_world
        turn = matrix.to_3x3().inverted().transposed()
        mesh.calc_loop_triangles()
        for tri in mesh.loop_triangles:
            corner = []
            for loop, vertex in zip(tri.loops, tri.vertices):
                p = matrix @ mesh.vertices[vertex].co
                n = (turn @ mesh.corner_normals[loop].vector).normalized()
                key = tuple(round(c * 32767 / 0.5) for c in (p.x, p.z, p.y)) + tuple(round(c * 127) for c in (n.x, n.z, n.y))
                corner.append(vertices.setdefault(key, len(vertices)))
            indices.extend((corner[0], corner[2], corner[1]))  # Blender is right-handed, Unity left-handed

    if total != expected:
        raise SystemExit("%s: %d vertices, the game model has %d" % (file, total, expected))

    with open(os.path.join(OUT, file + "Parts.bytes"), "wb") as f:
        f.write(struct.pack("<i", len(parts)))
        for p, _ in parts:
            vertices, indices = groups[p]
            f.write(struct.pack("<ii", len(vertices), len(indices)))
            for v in vertices:
                f.write(struct.pack("<3h4b", *v, 0))
            f.write(struct.pack("<%dH" % len(indices), *indices))
            print(file, p, len(vertices), len(indices) // 3)


for tool in TOOLS:
    export(*tool)
