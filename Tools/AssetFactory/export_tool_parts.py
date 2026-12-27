"""
Exports the Graviton split into the parts it is built from, for the "take apart" view of the shop hologram.

The game model is one mesh; its generator (generators/v24_tools.py) still knows every part. The shape is the same: only
the grouping is added. The hologram needs no textures, so the file holds positions, normals and triangles.

    python export_tool_parts.py            (Python with bpy 4.3, as for the other generators)

Output: Assets/SpaceCleaner/Resources/V2/GravitonParts.bytes, little endian:
    int32 parts; per part: int32 vertices, int32 indices, vertices * (int16 x, y, z, int8 nx, ny, nz, int8 0),
    indices * uint16. Position = value * 0.5 / 32767 metres, Unity axes. Order of the parts: PARTS below = V2ShopHologram.
"""
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import bpy  # noqa: E402

from core import geo  # noqa: E402
from generators import v24_tools  # noqa: E402

OUT = os.path.join(HERE, "..", "..", "Assets", "SpaceCleaner", "Resources", "V2", "GravitonParts.bytes")
PARTS = ("body", "emitter", "coils", "battery", "grips")
EMITTER = {"throat", "bell", "bell_in", "mouth_ring", "field_ring", "core", "collar", "shoe", "shoe_tip", "shoe_glow", "shoe_rod"}
BATTERY = {"compactor", "rear_bezel", "rear_screen", "ready_led"}
VERTICES = 9702  # the game model, LOD0: a different number means the generator and the FBX no longer match


def part_of(name):
    if name in EMITTER:
        return "emitter"
    if name.startswith(("block_", "cell")) or name == "lead":
        return "coils"
    if name in BATTERY or name.startswith("pressure_"):
        return "battery"
    if name in v24_tools.HANDLE or name.startswith(("fg_", "foregrip")):
        return "grips"
    return "body"


def built_parts():
    got, real = [], geo.join

    def join(parts, name):
        if name == "graviton":
            got.extend(parts)
            return parts[0]
        return real(parts, name)

    geo.join = join
    try:
        v24_tools.graviton(0, 0)
    finally:
        geo.join = real
    return got


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    groups = {p: ({}, []) for p in PARTS}
    total = 0
    for obj in built_parts():
        total += len(obj.data.vertices)
        vertices, indices = groups[part_of(obj.name.split(".")[0])]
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

    if total != VERTICES:
        raise SystemExit("%d vertices, the game model has %d" % (total, VERTICES))

    with open(OUT, "wb") as f:
        f.write(struct.pack("<i", len(PARTS)))
        for p in PARTS:
            vertices, indices = groups[p]
            f.write(struct.pack("<ii", len(vertices), len(indices)))
            for v in vertices:
                f.write(struct.pack("<3h4b", *v, 0))
            f.write(struct.pack("<%dH" % len(indices), *indices))
            print(p, len(vertices), len(indices) // 3)


main()
