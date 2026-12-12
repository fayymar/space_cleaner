"""
Environment textures (numpy, deterministic): equirectangular star sky, Earth day/night/clouds maps and
glow sprites for the sun and effects. Earth continents are procedural (stylised, not a real map).
"""
import math
import os

import numpy as np

from textures.pngio import write_png


# ---------------------------------------------------------------- 3D value noise on directions

def _hash3(ix, iy, iz, seed):
    h = (ix * 374761393 + iy * 668265263 + iz * 1442695041 + seed * 2654435761) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    h ^= h >> 16
    return (h & 0xFFFFFF).astype(np.float32) / float(0xFFFFFF)


def noise3(p, seed=0):
    x, y, z = p[..., 0], p[..., 1], p[..., 2]
    xi, yi, zi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64), np.floor(z).astype(np.int64)
    xf, yf, zf = (x - xi).astype(np.float32), (y - yi).astype(np.float32), (z - zi).astype(np.float32)
    u, v, w = xf * xf * (3 - 2 * xf), yf * yf * (3 - 2 * yf), zf * zf * (3 - 2 * zf)

    def L(a, b, t):
        return a + (b - a) * t
    c = [[[_hash3(xi + i, yi + j, zi + k, seed) for k in (0, 1)] for j in (0, 1)] for i in (0, 1)]
    x00 = L(c[0][0][0], c[1][0][0], u); x10 = L(c[0][1][0], c[1][1][0], u)
    x01 = L(c[0][0][1], c[1][0][1], u); x11 = L(c[0][1][1], c[1][1][1], u)
    return L(L(x00, x10, v), L(x01, x11, v), w)


def fbm3(p, octaves=5, seed=0, lac=2.03, gain=0.5):
    s, a, norm = 0.0, 0.5, 0.0
    for o in range(octaves):
        s = s + noise3(p, seed + o * 17) * a
        norm += a
        p = p * lac
        a *= gain
    return s / norm


def equirect_dirs(w, h):
    u = (np.arange(w, dtype=np.float32) + 0.5) / w
    v = (np.arange(h, dtype=np.float32) + 0.5) / h
    lon = (u - 0.5) * 2 * math.pi
    lat = (0.5 - v) * math.pi
    lon, lat = np.meshgrid(lon, lat)
    d = np.stack([np.cos(lat) * np.sin(lon), np.sin(lat), np.cos(lat) * np.cos(lon)], -1)
    return d.astype(np.float32), lat


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- sky

def sky(out, w=4096, h=2048, seed=7, log=print):
    rng = np.random.default_rng(seed)
    d, lat = equirect_dirs(w, h)
    img = np.zeros((h, w, 3), np.float32)
    img[:] = (0.006, 0.008, 0.016)
    # Milky Way band around a tilted great circle
    axis = np.array([0.35, 0.82, -0.45], np.float32)
    axis /= np.linalg.norm(axis)
    band_d = np.abs(d @ axis)
    n1 = fbm3(d * 3.0, 6, seed)
    n2 = fbm3(d * 9.0, 4, seed + 5)
    band = np.exp(-(band_d / 0.16) ** 2) * (0.45 + 0.75 * n1) + np.exp(-(band_d / 0.4) ** 2) * 0.12
    dust = smooth(0.48, 0.66, fbm3(d * 6.0 + 3.1, 5, seed + 9)) * np.exp(-(band_d / 0.1) ** 2)
    band = np.clip(band * (1 - dust * 0.85), 0, None) * (0.7 + 0.5 * n2)
    core_dir = np.array([0.6, -0.1, 0.79], np.float32)
    core_dir /= np.linalg.norm(core_dir)
    core = np.clip(d @ core_dir, 0, 1) ** 6
    warm = np.array([1.0, 0.82, 0.62], np.float32)
    cool = np.array([0.6, 0.7, 1.0], np.float32)
    col = cool[None, None, :] * (1 - core[..., None]) + warm[None, None, :] * core[..., None]
    img += col * band[..., None] * 0.09
    # faint nebulae (blue / violet / teal)
    for k, (c, s) in enumerate((((0.25, 0.3, 0.9), 0.05), ((0.55, 0.25, 0.8), 0.04), ((0.15, 0.6, 0.65), 0.03))):
        cen = rng.normal(size=3).astype(np.float32)
        cen /= np.linalg.norm(cen)
        neb = np.clip(d @ cen, 0, 1) ** 12 * smooth(0.4, 0.8, fbm3(d * 4 + k, 5, seed + 30 + k))
        img += np.array(c, np.float32)[None, None, :] * neb[..., None] * s * 3
    # stars: many faint, few bright, colour temperature varies
    n = 26000
    sd = rng.normal(size=(n, 3)).astype(np.float32)
    sd /= np.linalg.norm(sd, axis=1, keepdims=True)
    # density boost along the band
    keep = rng.random(n) < (0.45 + 0.55 * np.exp(-(np.abs(sd @ axis) / 0.25) ** 2))
    sd = sd[keep]
    mag = rng.pareto(2.2, len(sd)).astype(np.float32) * 0.35 + 0.08
    temp = rng.random(len(sd))
    tint = np.where(temp[:, None] < 0.15, np.array([1.0, 0.75, 0.55]), np.where(temp[:, None] > 0.8, np.array([0.7, 0.82, 1.0]), np.array([1.0, 0.97, 0.92])))
    lon = np.arctan2(sd[:, 0], sd[:, 2])
    slat = np.arcsin(np.clip(sd[:, 1], -1, 1))
    px = ((lon / (2 * math.pi) + 0.5) * w).astype(np.int64) % w
    py = ((0.5 - slat / math.pi) * h).astype(np.int64).clip(0, h - 1)
    for (ox, oy, wgt) in ((0, 0, 1.0), (1, 0, 0.25), (-1, 0, 0.25), (0, 1, 0.25), (0, -1, 0.25)):
        np.add.at(img, ((py + oy).clip(0, h - 1), (px + ox) % w), (tint * (mag[:, None] * wgt)).astype(np.float32))
    bright = mag > 1.2
    for (ox, oy) in ((2, 0), (-2, 0), (0, 2), (0, -2)):
        np.add.at(img, ((py[bright] + oy).clip(0, h - 1), (px[bright] + ox) % w), (tint[bright] * 0.12 * mag[bright][:, None]).astype(np.float32))
    img = 1 - np.exp(-img * 1.6)  # soft tonemap into 8 bit
    write_png(os.path.join(out, "SC_Sky_Equirect.png"), img ** (1 / 1.15))
    log("sky: %dx%d, %d stars" % (w, h, len(sd)))


# ---------------------------------------------------------------- Earth

def earth(out, w=4096, h=2048, seed=11, log=print):
    d, lat = equirect_dirs(w, h)
    alat = np.abs(lat) / (math.pi / 2)
    warp = np.stack([fbm3(d * 2.0 + 5.2, 4, seed + 1), fbm3(d * 2.0 + 1.7, 4, seed + 2), fbm3(d * 2.0 + 9.4, 4, seed + 3)], -1)
    cont = fbm3(d * 1.6 + (warp - 0.5) * 0.9, 7, seed)
    land = smooth(0.535, 0.55, cont)
    coast = smooth(0.49, 0.535, cont) * (1 - land)
    detail = fbm3(d * 14.0, 5, seed + 7)
    mountains = smooth(0.62, 0.75, cont) * smooth(0.4, 0.7, detail)
    moist = fbm3(d * 3.5 + 2.0, 5, seed + 4)
    desert = smooth(0.62, 0.78, 1 - np.abs(alat - 0.3) * 2.2) * smooth(0.45, 0.3, moist)
    ice = smooth(0.78, 0.88, alat + (detail - 0.5) * 0.12)
    deep = np.array([0.03, 0.12, 0.30], np.float32)
    shallow = np.array([0.07, 0.30, 0.48], np.float32)
    forest = np.array([0.13, 0.27, 0.10], np.float32)
    grass = np.array([0.30, 0.38, 0.16], np.float32)
    sand = np.array([0.62, 0.50, 0.30], np.float32)
    rock = np.array([0.36, 0.31, 0.26], np.float32)
    snow = np.array([0.88, 0.92, 0.96], np.float32)
    ocean = deep[None, None] * (1 - coast[..., None]) + shallow[None, None] * coast[..., None]
    veg = forest[None, None] * (1 - moist[..., None]) + grass[None, None] * moist[..., None]
    veg = veg * (1 - desert[..., None]) + sand[None, None] * desert[..., None]
    veg = veg * (1 - mountains[..., None] * 0.7) + rock[None, None] * mountains[..., None] * 0.7
    veg *= (0.85 + 0.3 * detail[..., None])
    col = ocean * (1 - land[..., None]) + veg * land[..., None]
    col = col * (1 - ice[..., None]) + snow[None, None] * ice[..., None]
    ocean_mask = (1 - land) * (1 - ice)
    write_png(os.path.join(out, "SC_Earth_Day.png"), np.concatenate([col, ocean_mask[..., None]], -1))
    # night lights: clustered on land, denser near coasts and in temperate latitudes
    cities = smooth(0.62, 0.8, fbm3(d * 40.0, 3, seed + 20)) * smooth(0.5, 0.7, fbm3(d * 6.0, 4, seed + 21))
    habitable = land * (1 - ice) * (1 - desert * 0.8) * smooth(0.9, 0.5, alat) * (0.5 + 0.8 * smooth(0.6, 0.9, 1 - land + coast + 0.3))
    lights = np.clip(cities * habitable * 1.6, 0, 1)
    nh, nw = h // 2, w // 2
    lights_s = lights.reshape(nh, 2, nw, 2).mean((1, 3))
    lc = np.array([1.0, 0.68, 0.32], np.float32)
    write_png(os.path.join(out, "SC_Earth_Night.png"), lc[None, None] * lights_s[..., None])
    # clouds: swirled fbm, bands of weather, thinner at the poles
    d2, lat2 = equirect_dirs(nw, nh)
    sw = np.stack([fbm3(d2 * 3 + 1, 4, seed + 31), fbm3(d2 * 3 + 2, 4, seed + 32), fbm3(d2 * 3 + 3, 4, seed + 33)], -1)
    cl = fbm3(d2 * 4.0 + (sw - 0.5) * 1.6, 7, seed + 30)
    bands = 0.75 + 0.25 * np.cos(lat2 * 6.0)
    clouds = smooth(0.5, 0.72, cl * bands)
    write_png(os.path.join(out, "SC_Earth_Clouds.png"), clouds)
    log("earth: %dx%d day/ocean, %dx%d night & clouds" % (w, h, nw, nh))


# ---------------------------------------------------------------- sprites

def sprites(out, log=print):
    n = 256
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = (x + 0.5) / n * 2 - 1
    cy = (y + 0.5) / n * 2 - 1
    r = np.sqrt(cx * cx + cy * cy)
    a = np.arctan2(cy, cx)
    # soft round glow (particles, sparks, flares)
    glow = np.clip(np.exp(-(r / 0.35) ** 2) + np.exp(-(r / 0.12) ** 2) * 0.6, 0, 1) * smooth(1.0, 0.85, r)
    write_png(os.path.join(out, "SC_FX_Glow.png"), glow)
    # sun: hot core, halo and soft 6-ray star
    rays = (np.abs(np.cos(a * 3)) ** 40 * 0.5 + np.abs(np.cos(a * 3 + 0.52)) ** 60 * 0.25) * np.exp(-r * 2.8)
    sun = np.clip(np.exp(-(r / 0.06) ** 2) * 1.0 + np.exp(-(r / 0.22) ** 2) * 0.45 + np.exp(-(r / 0.6) ** 2) * 0.12 + rays, 0, 1) * smooth(1.0, 0.9, r)
    write_png(os.path.join(out, "SC_FX_Sun.png"), sun)
    # spark streak (stretched along x)
    st = np.exp(-(cy / 0.12) ** 2) * np.exp(-(np.abs(cx) / 0.6) ** 2)
    write_png(os.path.join(out, "SC_FX_Streak.png"), np.clip(st, 0, 1))
    # magnet field beam: soft core with flowing bands along u (repeat in u)
    u = (x + 0.5) / n
    beam = np.exp(-(cy / 0.35) ** 2) * (0.55 + 0.45 * np.sin(u * 2 * math.pi * 4) ** 2) + np.exp(-(cy / 0.08) ** 2) * 0.6
    write_png(os.path.join(out, "SC_FX_Beam.png"), np.clip(beam, 0, 1))
    # ring (capture / confirm pulses)
    ring = np.exp(-((r - 0.75) / 0.06) ** 2) + np.exp(-((r - 0.75) / 0.2) ** 2) * 0.3
    write_png(os.path.join(out, "SC_FX_Ring.png"), np.clip(ring, 0, 1))
    # smoke puff (thruster exhaust, incinerator)
    from textures.synth import fbm
    puff = smooth(1.0, 0.3, r) * (0.5 + 0.5 * fbm(n, 3, 2.0, lo=2))
    write_png(os.path.join(out, "SC_FX_Puff.png"), np.clip(puff, 0, 1))
    log("fx sprites written")


def build(out, log=print):
    os.makedirs(out, exist_ok=True)
    sprites(out, log)
    sky(out, log=log)
    earth(out, log=log)
