#!/usr/bin/env python3
"""Approved V2.4 interior textures -> game textures (reproducible, runs without Unity).

1. Checks every source map in ThirdParty/ApprovedAssets/V24/Textures against manifest.json (SHA-256, size). Any mismatch stops it.
2. Checks numerically that each NormalGL map really is OpenGL oriented (+Y up, what Unity expects), against its height map.
3. Writes Assets/SpaceCleaner/Art/Textures/V24/SC_V24_<Surface>_{BaseColor,Normal,Occlusion}: byte-for-byte copies (git stores
   them once), and _MetallicSmoothness.png: metallic in RGB, 1 - roughness in alpha (the URP Lit packing).
   Not used: height maps. Not invented: AO for the wall, opacity for the grille (the sources have none).
Import settings come from ArtImportSettings (by file name suffix), .meta files from gen_meta.py.

Usage: python3 Tools/V2/build_v24_textures.py [--check]    (--check: verify only, write nothing; exit 1 when outputs are stale)
"""
import hashlib
import io
import json
import os
import sys

import numpy as np
from PIL import Image

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(REPO, "ThirdParty", "ApprovedAssets", "V24", "Textures")
DST = os.path.join(REPO, "Assets", "SpaceCleaner", "Art", "Textures", "V24")
SURFACES = {"FLOOR-01-B": "Floor", "WALL-01-A": "Wall", "CEILING-01-A": "Ceiling", "CEILING-01-C": "Grille"}


def verified_maps():
    with open(os.path.join(SRC, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    out = {}
    count = 0
    for m in manifest["materials"]:
        for t in m["maps"]:
            path = os.path.join(SRC, *t["path"].split("/"))
            with open(path, "rb") as f:
                data = f.read()
            if len(data) != t["size_bytes"] or hashlib.sha256(data).hexdigest() != t["sha256"]:
                sys.exit("checksum mismatch: " + t["path"])
            out[(m["id"], t["map"])] = (path, data)
            count += 1
    print("manifest: %d maps verified" % count)
    return out


def gray(data):
    a = np.asarray(Image.open(io.BytesIO(data)))
    return a[..., 0] if a.ndim == 3 else a


def normal_is_opengl(normal, height):
    """The surface rises towards image-up exactly where an OpenGL normal leans down (green < 0.5), and rises to the right where red < 0.5."""
    n = np.asarray(Image.open(io.BytesIO(normal)).convert("RGB")).astype(np.float32) / 127.5 - 1.0
    h = gray(height).astype(np.float32)
    dy = np.roll(h, 1, 0) - np.roll(h, -1, 0)  # height(row above) - height(row below): slope towards image-up
    dx = np.roll(h, -1, 1) - np.roll(h, 1, 1)
    cy = float(np.corrcoef(dy.ravel(), n[..., 1].ravel())[0, 1])
    cx = float(np.corrcoef(dx.ravel(), n[..., 0].ravel())[0, 1])
    return cx, cy


def build():
    maps = verified_maps()
    files = {}
    for sid, name in SURFACES.items():
        for src, suffix in (("BaseColor", "BaseColor"), ("NormalGL", "Normal"), ("AO", "Occlusion")):
            if (sid, src) in maps:
                path, data = maps[(sid, src)]
                files["SC_V24_%s_%s%s" % (name, suffix, os.path.splitext(path)[1])] = data
        metal, rough = gray(maps[(sid, "Metallic")][1]), gray(maps[(sid, "Roughness")][1])
        packed = np.dstack([metal, metal, metal, 255 - rough]).astype(np.uint8)
        buf = io.BytesIO()
        Image.fromarray(packed, "RGBA").save(buf, "PNG")
        files["SC_V24_%s_MetallicSmoothness.png" % name] = buf.getvalue()
        cx, cy = normal_is_opengl(maps[(sid, "NormalGL")][1], maps[(sid, "Height")][1])
        print("%-8s normal vs height: x %.2f, y %.2f -> %s" % (name, cx, cy, "OpenGL" if cy < 0 and cx < 0 else "CHECK BY EYE"))
        if cy > 0.1:
            sys.exit(name + ": the green channel looks like DirectX, not OpenGL")
    return files


def main(argv):
    files = build()
    check = "--check" in argv
    stale = 0
    if not check:
        os.makedirs(DST, exist_ok=True)
    for name, data in sorted(files.items()):
        path = os.path.join(DST, name)
        same = False
        if os.path.exists(path):
            with open(path, "rb") as f:
                old = f.read()
            # a different zlib may pack the same pixels differently
            same = old == data or (name.endswith("_MetallicSmoothness.png")
                                   and np.array_equal(np.asarray(Image.open(io.BytesIO(old))), np.asarray(Image.open(io.BytesIO(data)))))
        if same:
            continue
        stale += 1
        if not check:
            with open(path, "wb") as f:
                f.write(data)
    print("%d files, %d %s" % (len(files), stale, "stale" if check else "written"))
    return 1 if check and stale else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
