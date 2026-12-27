"""V2.3: writes the interior kit family of wave_v23.json from the approved Space Colony Modular Kit Bash (R-LAB, CC BY 4.0, V23I).

The current layout stays exactly as it is (hall |x| < 8, 0 < z < 16, floor at 0; corridor |x| < 1.5, -8 < z < 0, 3 m high);
only ready-made kit parts are placed on it at their own scale (walls 4 x 4.28 m, plates 2 x 2 m). Blender axes:
x = Unity x, y = Unity z (forward), z = Unity y (up). The visible ceiling is the kit's (4.3 m); the hall's play volume is unchanged.
usage: python gen_v23_interior.py  (rewrites the "Ship_Interior_V23" family in wave_v23.json)
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = "manual/V23I/scene.gltf"
H = 4.28  # kit wall height
P = {
    "wall2": ["=Cube.1925_Texture_Atlas1_0"],                                  # plain wall, orange band, 2 m
    "port4": ["=Cube.1924_Texture_Atlas1_0"],                                  # wall with a round hatch, 4 m
    "win4": ["=Cube.1920_Texture_Atlas1_0", "=Cube.1920_Glass_0"],             # wall with a window, 4 m
    "pillar": ["=Cube.1992_Texture_Atlas1_0"],                                 # corner pillar
    "plain": ["=Cube.062_Texture_Atlas1_0"],                                   # floor / ceiling plate 2 x 2
    "marked": ["=Cube.326_Texture_Atlas1_0"],                                  # plate with orange marking and light strips
    "grate": ["=Cube.334_Texture_Atlas1_0"],                                   # plate with stripes (walkway)
    "console": ["=Cube.1930_Texture_Atlas1_0"],                                # console desk
    "locker": ["=Cube.3569_Texture_Atlas1_0"],                                 # locker
}


def pc(kind, pos, box, rot=None, what=None):
    d = {"src": SRC, "parts": P[kind], "box": box, "pos": pos}
    if rot:
        d["rot"] = rot
    if what:
        d["_what"] = what
    return d


def interior():
    out = []
    # floor 8 x 8 plates: a striped walkway from the corridor to the terminal, marked plates at the corners
    for i in range(8):
        for j in range(8):
            x, y = -7 + 2 * i, 1 + 2 * j
            kind = "grate" if abs(x) < 2 else ("marked" if (i in (0, 7) and j in (0, 7)) else "plain")
            out.append(pc(kind, [x, y, 0.012], [2.0, 2.0, 0.024]))
    # ceiling at the kit height, plates facing down; light plates in two rows
    for i in range(8):
        for j in range(8):
            x, y = -7 + 2 * i, 1 + 2 * j
            kind = "marked" if (i in (2, 5) and j % 2 == 1) else "plain"
            out.append(pc(kind, [x, y, H + 0.01], [2.0, 2.0, 0.02], rot=[180, 0, 0]))
    # side walls (x = -8 / +8, inner face on the line), 4 m modules along y: hatch, plain pair, hatch, plain pair
    for side in (-1, 1):
        rot = [0, 0, 0] if side < 0 else [0, 0, 180]
        for y0, kind in ((0, "port4"), (4, "wall2"), (8, "port4"), (12, "wall2")):
            if kind == "wall2":
                for k in (1, 3):
                    out.append(pc("wall2", [side * 8.31, y0 + k, H / 2], [0.62, 2.0, H], rot))
            else:
                out.append(pc(kind, [side * 8.42, y0 + 2, H / 2], [0.85, 4.0, H], rot))
    # far wall behind the terminal (y = 16): eight plain 2 m modules facing the hall
    for i in range(8):
        out.append(pc("wall2", [-7 + 2 * i, 16.31, H / 2], [2.0, 0.62, H], rot=[0, 0, 90]))
    # field-side wall (y = 0): windows to the junk field, pillars around the airlock corridor opening (|x| < 1.5, 3 m high)
    for side in (-1, 1):
        out.append(pc("win4", [side * 6.0, -0.32, H / 2], [4.0, 0.64, H], rot=[0, 0, 90 if side < 0 else -90]))
        out.append(pc("wall2", [side * 3.15, -0.31, H / 2], [1.7, 0.62, H], rot=[0, 0, 90]))
        out.append(pc("pillar", [side * 1.92, -0.2, H / 2], [0.84, 0.84, H]))
    out.append(pc("wall2", [0.0, -0.31, 3.0 + (H - 3.0) / 2], [3.0, 0.62, H - 3.0], rot=[0, 0, 90], what="lintel over the corridor"))
    # the terminal corner: a console desk and lockers beside the shop terminal (decor, no colliders)
    out.append(pc("console", [-4.5, 15.2, 0.85], [3.06, 1.13, 1.69], rot=[0, 0, 90]))
    for x in (5.2, 6.0, 6.8):
        out.append(pc("locker", [x, 15.55, 1.07], [0.79, 0.81, 2.14]))
    # airlock corridor: walkway grates, plain walls 3 m high, ceiling plates
    for k in range(4):
        y = -1 - 2 * k
        out.append(pc("grate", [0.0, y, 0.012], [3.0, 2.0, 0.024]))
        out.append(pc("plain", [0.0, y, 3.01], [3.0, 2.0, 0.02], rot=[180, 0, 0]))
        for side in (-1, 1):
            out.append(pc("wall2", [side * 1.81, y, 1.5], [0.62, 2.0, 3.0], [0, 0, 0] if side < 0 else [0, 0, 180]))
    return out


def main():
    path = os.path.join(HERE, "wave_v23.json")
    spec = json.load(open(path, "r", encoding="utf-8"))
    fam = {
        "id": "v23_ship_interior",
        "family": "Ship_Interior_V23",
        "label": "Ship_Interior_V23",
        "role": "ship:interior",
        "source_id": "V23I",
        "source_title": "Space Colony Modular Kit Bash (R-LAB), CC BY 4.0",
        "ref_fbx": "Assets/SpaceCleaner/Art/Models/Vessels/Ship_Interior.fbx",
        "fit": "kit",
        "tex_size": 2048,
        "lod_tris": [400000],
        "variants": [{"pieces": interior()}],
    }
    spec["families"] = [f for f in spec["families"] if f.get("family") != fam["family"]] + [fam]
    json.dump(spec, open(path, "w", encoding="utf-8"), indent=1)
    print("Ship_Interior_V23:", len(fam["variants"][0]["pieces"]), "pieces")


if __name__ == "__main__":
    main()
