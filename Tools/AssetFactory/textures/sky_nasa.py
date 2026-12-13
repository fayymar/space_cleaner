"""A11: sky panorama from NASA SVS "Deep Star Maps 2020" (Ernie Wright, NASA Goddard SVS, svs.gsfc.nasa.gov/4851),
galactic-coordinate 8K EXR (public domain NASA visualization; credit NASA/Goddard SVS). Built from Gaia DR2,
Hipparcos-2, Tycho-2 star catalogues; the Milky Way runs along the equator.

The HDR map is tone-mapped to an 8-bit sRGB PNG with a gentle stylised grade (slightly cooler space, a touch of
violet/teal in the galactic band to match the approved concept art) and written over SC_Sky_Equirect.png
(same file name = same Unity GUID).

Usage:
  blender -b --factory-startup --python Tools/AssetFactory/textures/sky_nasa.py -- <starmap.exr> <out_dir>
"""
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
from textures.pngio import write_png  # noqa: E402


def load_exr(path):
    img = bpy.data.images.load(path)
    img.colorspace_settings.name = "Linear Rec.709"
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)[::-1, :, :3]
    bpy.data.images.remove(img)
    return a


def main(src, out):
    hdr = np.nan_to_num(load_exr(src), nan=0.0, posinf=0.0)
    lum = hdr[..., 0] * 0.2126 + hdr[..., 1] * 0.7152 + hdr[..., 2] * 0.0722
    p50, p99, p9999 = np.percentile(lum, [50, 99, 99.99])
    print("lum percentiles 50/99/99.99:", p50, p99, p9999)
    # Exposure so that the diffuse galactic band sits in the lower-mid range and bright stars clip softly.
    k = 0.36 / max(p99, 1e-6)
    floor = p50 * k * 4.5                                  # black point: deep space must read black
    x = np.maximum(hdr * k - floor, 0.0)
    mapped = 1.0 - np.exp(-x * 1.4)                       # soft shoulder
    # Deep-space floor stays near black; lift the band's colour a little (stylised, concept-art palette).
    l2 = mapped[..., 0] * 0.2126 + mapped[..., 1] * 0.7152 + mapped[..., 2] * 0.0722
    band = np.clip((l2 - 0.02) / 0.25, 0, 1)[..., None]
    tint = np.array([0.92, 0.95, 1.08], np.float32) * (1 - band) + np.array([1.02, 0.94, 1.10], np.float32) * band
    mapped = mapped * tint
    gray = l2[..., None]
    mapped = gray + (mapped - gray) * 1.25                  # a bit more colour in the Milky Way
    mapped = np.clip(mapped, 0, 1) ** (1 / 2.2)
    os.makedirs(out, exist_ok=True)
    write_png(os.path.join(out, "SC_Sky_Equirect.png"), mapped)
    print("sky ok", mapped.shape)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    main(args[0], args[1])
