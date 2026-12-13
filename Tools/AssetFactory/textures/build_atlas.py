"""Builds the shared material atlas (BaseColor, Normal, MetallicSmoothness, Emission) and a swatch sheet."""
import json
import os

import numpy as np

from materials import library as lib
from textures import synth
from textures.pngio import write_png

NORMAL_STRENGTH = {"foil": 5.0, "grip": 10.0, "weave": 6.0, "tread": 10.0, "grating": 12.0, "grille": 10.0,
                   "fabric": 5.0, "quilt": 8.0, "radiator": 8.0, "pcb": 8.0, "solar": 6.0}


ATLAS_SEED = 1000


def swatch_maps(key, n, seed=ATLAS_SEED):
    """The same material as its atlas swatch, painted at n px (hero-bake source).
    Returns (Swatch, normal_strength); arrays are float32, row 0 = top."""
    i = lib.INDEX[key]
    m = lib.MATERIALS[i]
    return synth.paint_swatch(m, n, seed + i * 17), NORMAL_STRENGTH.get(m["kind"], 5.0)


def build(out_dir, seed=ATLAS_SEED, log=print):
    os.makedirs(out_dir, exist_ok=True)
    n, size = lib.TILE, lib.ATLAS_SIZE
    albedo = np.zeros((size, size, 3), np.float32)
    normal = np.zeros((size, size, 3), np.float32)
    normal[..., 2] = 1.0
    ms = np.zeros((size, size, 4), np.float32)
    emit = np.zeros((size, size, 3), np.float32)
    for i, m in enumerate(lib.MATERIALS):
        sw = synth.paint_swatch(m, n, seed + i * 17)
        r, c = i // lib.GRID, i % lib.GRID
        ys, xs = slice(r * n, (r + 1) * n), slice(c * n, (c + 1) * n)
        albedo[ys, xs] = sw.albedo
        normal[ys, xs] = synth.height_to_normal(sw.height, NORMAL_STRENGTH.get(m["kind"], 5.0))
        ms[ys, xs, 0] = sw.metal
        ms[ys, xs, 1] = 1.0
        ms[ys, xs, 3] = sw.smooth
        emit[ys, xs] = sw.emit
    # unused slots: neutral grey so mistakes are visible but not pink
    for i in range(len(lib.MATERIALS), lib.GRID * lib.GRID):
        r, c = i // lib.GRID, i % lib.GRID
        albedo[r * n:(r + 1) * n, c * n:(c + 1) * n] = 0.5
        normal[r * n:(r + 1) * n, c * n:(c + 1) * n] = (0.5, 0.5, 1.0)
        ms[r * n:(r + 1) * n, c * n:(c + 1) * n] = (0, 1, 0, 0.3)

    paths = {
        "base": os.path.join(out_dir, "SC_Atlas_BaseColor.png"),
        "normal": os.path.join(out_dir, "SC_Atlas_Normal.png"),
        "metal": os.path.join(out_dir, "SC_Atlas_MetallicSmoothness.png"),
        "emit": os.path.join(out_dir, "SC_Atlas_Emission.png"),
    }
    write_png(paths["base"], albedo)
    write_png(paths["normal"], normal)
    write_png(paths["metal"], ms)
    write_png(paths["emit"], emit)
    layout = {m["key"]: {"index": i, "rect": lib.tile_rect(m["key"]), "kind": m["kind"]} for i, m in enumerate(lib.MATERIALS)}
    with open(os.path.join(out_dir, "SC_Atlas_Layout.json"), "w") as f:
        json.dump({"size": size, "grid": lib.GRID, "inset": lib.INSET, "materials": layout}, f, indent=1)
    log("atlas: %d materials -> %s" % (len(lib.MATERIALS), out_dir))
    return paths
