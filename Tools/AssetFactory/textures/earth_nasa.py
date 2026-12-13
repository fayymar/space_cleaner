"""A11: Earth textures from NASA public-domain imagery (Blender headless; Blender decodes the JPEGs).

Sources (downloaded once into a local folder, NOT committed):
  * Blue Marble Next Generation w/ Topography, June 2004 (NASA Earth Observatory, Reto Stockli):
    assets.science.nasa.gov/content/dam/science/esd/eo/images/bmng/bmng-topography/june/world.topo.200406.3x5400x2700.jpg
  * Black Marble 2016 night lights (NASA Earth Observatory / Suomi NPP VIIRS):
    assets.science.nasa.gov/content/dam/science/esd/eo/images/imagerecords/144000/144898/BlackMarble_2016_3km.jpg
  * Clouds: NASA GIBS daily corrected-reflectance mosaics 2024-06-15 (VIIRS SNPP, VIIRS NOAA-20, MODIS Terra),
    gibs.earthdata.nasa.gov WMS, EPSG:4326 4096x2048. Clouds are extracted as "bright, unsaturated pixels that are
    brighter than the cloud-free Blue Marble at the same place".
NASA imagery is not copyrighted (NASA media usage guidelines); credit "NASA Earth Observatory / NASA GIBS".

Usage:
  blender -b --factory-startup --python Tools/AssetFactory/textures/earth_nasa.py -- <src_dir> <out_dir>
"""
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
from textures.pngio import write_png  # noqa: E402

W, H = 4096, 2048


def load(path, w=W, h=H):
    img = bpy.data.images.load(path)
    img.colorspace_settings.name = "Non-Color"   # keep sRGB-encoded values as stored
    if img.size[0] != w or img.size[1] != h:
        img.scale(w, h)
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)[::-1]                  # Blender stores bottom-up
    bpy.data.images.remove(img)
    return a[..., :3]


def blur(x, r):
    """Cheap separable box blur (3 passes ~ gaussian), wraps horizontally."""
    for _ in range(3):
        k = 2 * r + 1
        c = np.cumsum(np.concatenate([x[:, -r - 1:], x, x[:, :r]], 1), 1)
        x = (c[:, k:] - c[:, :-k]) / k if x.ndim == 2 else x
        c = np.cumsum(np.concatenate([np.repeat(x[:1], r + 1, 0), x, np.repeat(x[-1:], r, 0)], 0), 0)
        x = (c[k:] - c[:-k]) / k
    return x


def lum(c):
    return c[..., 0] * 0.2126 + c[..., 1] * 0.7152 + c[..., 2] * 0.0722


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def main(src, out):
    os.makedirs(out, exist_ok=True)
    day = load(os.path.join(src, "topo_june.jpg"))
    # Ocean mask: BMNG oceans are a flat deep blue.
    r, g, b = day[..., 0], day[..., 1], day[..., 2]
    ocean = smooth(0.02, 0.10, b - np.maximum(r, g) * 1.05) * smooth(0.42, 0.30, lum(day))
    ocean = np.clip(blur(ocean, 1), 0, 1)
    # Grade: slightly richer ocean, keep land natural (stylised-realistic, matches the hero art's saturated blues).
    lin = day ** 2.2
    deep = np.array([0.010, 0.045, 0.16], np.float32)
    lin = lin * (1 - ocean[..., None] * 0.35) + deep * ocean[..., None] * 0.35
    landsat = 1.12
    gray = lum(lin)[..., None]
    lin = gray + (lin - gray) * (1 + (landsat - 1) * (1 - ocean[..., None]))
    day_out = np.clip(lin, 0, 1) ** (1 / 2.2)
    write_png(os.path.join(out, "SC_Earth_Day.png"), np.concatenate([day_out, ocean[..., None]], -1))
    print("day ok")

    night = load(os.path.join(src, "night.jpg"))
    nl = lum(night)
    # Black Marble includes faint land/ocean albedo; keep only the city lights, warm-tinted.
    lights = smooth(0.16, 0.75, nl) ** 1.3
    warm = np.array([1.0, 0.72, 0.38], np.float32)
    write_png(os.path.join(out, "SC_Earth_Night.png"), np.clip(lights[..., None] * warm, 0, 1))
    print("night ok")

    # Equinox mosaics (both poles lit), compared against the cloud-free March Blue Marble.
    base_l = lum(load(os.path.join(src, "topo_march.jpg")))
    acc = np.zeros((H, W), np.float32)
    cnt = np.zeros((H, W), np.float32)
    for name in ("VIIRS_SNPP", "VIIRS_NOAA20", "MODIS_Terra", "MODIS_Aqua"):
        p = os.path.join(src, f"eq_{name}_CorrectedReflectance_TrueColor.jpg")
        if not os.path.exists(p):
            continue
        c = load(p)
        l = lum(c)
        valid = (c.max(-1) > 0.03).astype(np.float32)          # swath gaps are black
        sat = (c.max(-1) - c.min(-1)) / np.maximum(c.max(-1), 1e-3)
        cl = smooth(0.10, 0.50, l - base_l) * smooth(0.40, 0.12, sat) * smooth(0.38, 0.85, l)
        acc += cl * valid
        cnt += valid
        print("clouds from", name)
    clouds = np.where(cnt > 0, acc / np.maximum(cnt, 1), 0)
    # Fill swath gaps with blurred neighbourhood so there are no straight empty stripes.
    filled = blur(clouds, 24) / np.maximum(blur((cnt > 0).astype(np.float32), 24), 1e-3)
    clouds = np.where(cnt > 0, clouds, np.clip(filled, 0, 1) * 0.85)
    lat = np.abs(np.linspace(90, -90, H, dtype=np.float32))[:, None]
    clouds = clouds * (1 - 0.45 * smooth(58, 72, lat))      # sea ice reads as cloud near the poles
    clouds = np.clip(clouds, 0, 1) ** 1.1
    write_png(os.path.join(out, "SC_Earth_Clouds.png"), clouds)
    print("clouds ok")


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    main(args[0], args[1])
