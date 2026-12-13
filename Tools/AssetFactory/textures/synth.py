"""
Procedural, tileable PBR swatches (numpy only, deterministic per seed).

Every painter returns a Swatch with arrays of shape (N, N[,3]) in image order (row 0 = top):
  albedo  sRGB colour 0..1        height  0..1 (converted to a normal map later)
  metal   0..1                    smooth  0..1           emit  RGB 0..1 (emission colour)
All noise is generated in the frequency domain or with wrapped distances, so swatches tile.

Quality rules (art pass 2, owner feedback "too rough / repetitive"):
  * painters are resolution independent: the same material can be painted at 256 px (atlas swatch)
    or 1024 px (hero-bake source, textures/hero_bake.py); frequencies are given in cycles per tile
    and pixel-scale details are expressed through `px = n / 256`.
  * large-scale albedo variation is kept at 1-2 % so a swatch stretched over a big part never reads
    as blotches; micro detail lives in roughness and the normal map (fine grain, hairline scratches).
  * paint is uniform and edge-free; edge wear and cavity grime come from baking (hero_bake.py), the
    "_worn" swatches only carry small, sparse chips and scuffs.
"""
import math
import numpy as np

from materials import library as lib


class Swatch:
    def __init__(self, n):
        self.albedo = np.zeros((n, n, 3), np.float32)
        self.height = np.full((n, n), 0.5, np.float32)
        self.metal = np.zeros((n, n), np.float32)
        self.smooth = np.full((n, n), 0.5, np.float32)
        self.emit = np.zeros((n, n, 3), np.float32)


# ---------------------------------------------------------------- noise primitives

def _norm(a):
    lo, hi = float(a.min()), float(a.max())
    return (a - lo) / (hi - lo) if hi - lo > 1e-9 else np.zeros_like(a)


def fbm(n, seed, beta=2.0, lo=1.0, hi=None, aniso=(1.0, 1.0)):
    """Tileable 1/f^beta noise in 0..1. lo/hi limit the band in cycles per tile."""
    rng = np.random.default_rng(seed)
    spec = np.fft.fft2(rng.standard_normal((n, n)))
    fy = np.fft.fftfreq(n)[:, None] * n * aniso[1]
    fx = np.fft.fftfreq(n)[None, :] * n * aniso[0]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    gain = 1.0 / np.power(f, beta * 0.5)
    gain[f < lo] = 0.0
    if hi is not None:
        gain[f > hi] = 0.0
    out = np.real(np.fft.ifft2(spec * gain))
    return _norm(out).astype(np.float32)


def gauss(n, seed, lo=1.0, hi=None, beta=2.0, aniso=(1.0, 1.0)):
    """Like fbm but standardised (mean 0, std 1) instead of min-max normalised: amplitudes stay
    comparable between resolutions and single outliers do not squash the whole field."""
    a = fbm(n, seed, beta, lo, hi, aniso)
    return ((a - a.mean()) / max(float(a.std()), 1e-6)).astype(np.float32)


def worley(n, seed, count):
    """Tileable distance to the nearest of `count` random points (0..1, small near points)."""
    rng = np.random.default_rng(seed)
    pts = rng.random((count, 2)) * n
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    best = np.full((n, n), 1e9, np.float32)
    second = np.full((n, n), 1e9, np.float32)
    for px, py in pts:
        dx = np.abs(x - px); dx = np.minimum(dx, n - dx)
        dy = np.abs(y - py); dy = np.minimum(dy, n - dy)
        d = np.sqrt(dx * dx + dy * dy)
        second = np.where(d < best, best, np.minimum(second, d))
        best = np.minimum(best, d)
    return best / n, second / n


def scratches(n, seed, count, length=(0.05, 0.35), angle_spread=math.pi, base_angle=0.0, width=1.0):
    """Thin wrapped line segments with tapered ends (strength 0..1). Count is per 256 px tile area,
    so the density stays the same at higher resolutions."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((n, n), np.float32)
    for _ in range(count):
        x0, y0 = rng.random(2) * n
        ang = base_angle + (rng.random() - 0.5) * angle_spread
        ln = rng.uniform(*length) * n
        steps = max(2, int(ln * 2))
        t = np.linspace(0.0, 1.0, steps)
        xs = (x0 + np.cos(ang) * ln * t).astype(np.int64) % n
        ys = (y0 + np.sin(ang) * ln * t).astype(np.int64) % n
        strength = rng.uniform(0.3, 1.0) * np.sin(np.pi * t) ** 0.5  # tapered ends
        np.maximum.at(acc, (ys, xs), strength.astype(np.float32))
        if width > 1.0:
            np.maximum.at(acc, ((ys + 1) % n, xs), (strength * 0.5).astype(np.float32))
    return acc


def hairlines(n, seed, count, length=(0.03, 0.18), soft=True, **kw):
    """Fine scratches, anti-aliased by a 1 px blur. Density independent of n."""
    sc = scratches(n, seed, count, length, **kw)
    return blur(sc, 1) * 1.6 if soft else sc


def blur(a, radius=1):
    """Cheap wrapped box blur."""
    out = a.copy()
    for _ in range(radius):
        out = (out + np.roll(out, 1, 0) + np.roll(out, -1, 0) + np.roll(out, 1, 1) + np.roll(out, -1, 1)) / 5.0
    return out


def gblur(a, sigma):
    """Wrapped gaussian blur in the frequency domain (any channel count on the last axis)."""
    if sigma <= 0:
        return a
    n0, n1 = a.shape[:2]
    fy = np.fft.fftfreq(n0)[:, None]
    fx = np.fft.fftfreq(n1)[None, :]
    g = np.exp(-2.0 * (math.pi ** 2) * (sigma ** 2) * (fx * fx + fy * fy))
    if a.ndim == 3:
        g = g[..., None]
        return np.real(np.fft.ifft2(np.fft.fft2(a, axes=(0, 1)) * g, axes=(0, 1))).astype(np.float32)
    return np.real(np.fft.ifft2(np.fft.fft2(a) * g)).astype(np.float32)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def coords(n):
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    return x / n, y / n


def rgb(key):
    return np.array(lib.hex_to_rgb(key), np.float32)


def tint(base, amount, noise):
    """Value variation around base colour: amount is +-fraction (noise 0..1)."""
    return base[None, None, :] * (1.0 + (noise[..., None] - 0.5) * 2.0 * amount)


def vary(base, amount, g):
    """Value variation around base colour for a standardised field g (std 1)."""
    return base[None, None, :] * (1.0 + np.clip(g, -3, 3)[..., None] * amount)


def lerp3(a, col, w):
    """Blend an (n, n, 3) image towards colour/image col by weight w (n, n)."""
    w = w[..., None]
    return a * (1.0 - w) + col * w


def micro_grain(n, seed, lo_frac=0.25):
    """Very fine isotropic grain (sand-blast / pigment), std 1."""
    return gauss(n, seed, lo=n * lo_frac, beta=0.2)


# ---------------------------------------------------------------- painters

def paint(n, m, seed):
    """Factory paint on metal: uniform colour, faint orange peel, hairline clear-coat scratches."""
    s = Swatch(n)
    base = rgb(m["base"])
    broad = gauss(n, seed, lo=1, hi=6, beta=2.6)          # very soft value drift
    pigment = micro_grain(n, seed + 1, 0.3)
    peel = gauss(n, seed + 2, lo=n / 14.0, hi=n / 4.0, beta=1.0)  # orange peel
    s.albedo[:] = vary(base, 0.012, broad) * (1.0 + pigment[..., None] * 0.006)
    rough = gauss(n, seed + 3, lo=3, hi=24, beta=1.6)
    hl = hairlines(n, seed + 4, 26, (0.02, 0.12))
    s.smooth[:] = m["smooth"] + rough * 0.018 - hl * 0.07
    s.height[:] = 0.5 + peel * 0.004 - hl * 0.01

    wear = m.get("wear", 0.0)
    metal_col = rgb("aluminum") * 0.95
    if wear >= 0.15:  # "_worn" swatches: sparse, small, crisp chips + scuffed zones
        field = fbm(n, seed + 5, 2.2, lo=3) * 0.55 + fbm(n, seed + 6, 1.0, lo=n / 10.0) * 0.45
        thr = 1.0 - wear * 0.4
        chips = smoothstep(thr, thr + 0.012, field)
        primer = smoothstep(thr - 0.03, thr - 0.012, field) * (1.0 - chips)
        primer_col = np.array([0.60, 0.61, 0.60], np.float32)
        s.albedo = lerp3(s.albedo, primer_col, primer * 0.6)
        s.albedo = lerp3(s.albedo, metal_col * (1.0 + pigment[..., None] * 0.03), chips)
        s.metal = np.maximum(s.metal, chips)
        s.smooth = s.smooth * (1 - chips) + 0.58 * chips
        s.height -= chips * 0.06 + primer * 0.02
        zone = smoothstep(0.55, 0.8, fbm(n, seed + 7, 2.4, lo=2))
        sc = np.clip(hairlines(n, seed + 8, int(40 + wear * 160), (0.02, 0.1)) * zone, 0, 1)
        s.albedo = lerp3(s.albedo, metal_col, sc * 0.35)
        s.smooth -= sc * 0.08
        s.height -= sc * 0.02
    soot = m.get("soot", 0.0)
    if soot > 0:
        sf = fbm(n, seed + 9, 2.5, lo=1) * 0.8 + fbm(n, seed + 10, 1.0, lo=12) * 0.2
        cover = smoothstep(0.58 - soot * 0.35, 0.86, sf)
        heat = smoothstep(0.82, 0.96, sf)
        s.albedo = lerp3(s.albedo, np.array([0.07, 0.06, 0.055], np.float32), cover * 0.82)
        s.albedo = lerp3(s.albedo, np.array([0.20, 0.13, 0.08], np.float32), heat * 0.45)
        s.smooth = s.smooth * (1 - cover * 0.65)
        bubbles = smoothstep(0.6, 0.8, fbm(n, seed + 11, 0.5, lo=n / 8.0)) * cover
        s.height += bubbles * 0.05
    grime = m.get("grime", 0.0)
    if grime > 0:
        g = smoothstep(0.45, 0.95, fbm(n, seed + 12, 2.8, lo=1, hi=8)) * grime * 0.25
        s.albedo *= (1.0 - g[..., None] * np.array([0.38, 0.40, 0.44], np.float32))
        s.smooth -= g * 0.12
    return s


def metal(n, m, seed):
    """Bare (bead-blasted) metal: fine isotropic grain, faint hairline scratches, gentle sheen drift."""
    s = Swatch(n)
    base = rgb(m["base"])
    broad = gauss(n, seed, lo=1, hi=6, beta=2.4)
    grain = micro_grain(n, seed + 1, 0.25)
    hl = hairlines(n, seed + 2, 45, (0.02, 0.14))
    s.albedo[:] = vary(base, 0.018, broad) * (1.0 + grain[..., None] * 0.02)
    s.albedo = lerp3(s.albedo, base * 1.12, hl * 0.35)
    s.metal[:] = m["metal"]
    s.smooth[:] = m["smooth"] + broad * 0.025 + grain * 0.02 - hl * 0.1
    s.height[:] = 0.5 + grain * 0.01 - hl * 0.015
    return s


def anodized(n, m, seed):
    """Anodised aluminium: very even colour, fine satin grain, few scratches that show bright metal."""
    s = Swatch(n)
    base = rgb(m["base"])
    broad = gauss(n, seed, lo=1, hi=5, beta=2.4)
    grain = micro_grain(n, seed + 1, 0.3)
    hl = hairlines(n, seed + 2, 14, (0.02, 0.1))
    s.albedo[:] = vary(base, 0.01, broad) * (1.0 + grain[..., None] * 0.012)
    s.albedo = lerp3(s.albedo, rgb("aluminum") * 0.8, np.clip(hl, 0, 1) * 0.2)
    s.metal[:] = m["metal"]
    s.smooth[:] = m["smooth"] + grain * 0.015 - hl * 0.06
    s.height[:] = 0.5 + grain * 0.006 - hl * 0.01
    return s


def brushed(n, m, seed):
    """Brushed metal: long fine streaks along u, a few cross scratches."""
    s = Swatch(n)
    base = rgb(m["base"])
    streak = gauss(n, seed, lo=n / 16.0, beta=0.9, aniso=(0.015, 1.0))
    streak2 = gauss(n, seed + 3, lo=4, hi=n / 10.0, beta=1.4, aniso=(0.03, 1.0))
    broad = gauss(n, seed + 1, lo=1, hi=5, beta=2.4)
    hl = hairlines(n, seed + 2, 18, (0.03, 0.12))
    s.albedo[:] = vary(base, 0.01, broad) * (1.0 + (streak * 0.035 + streak2 * 0.02)[..., None])
    s.albedo = lerp3(s.albedo, base * 1.1, hl * 0.3)
    s.metal[:] = m["metal"]
    s.smooth[:] = m["smooth"] + streak * 0.03 + streak2 * 0.02 - hl * 0.08
    s.height[:] = 0.5 + streak * 0.012 - hl * 0.01
    return s


def titanium(n, m, seed):
    """Brushed titanium with a soft, low-saturation heat tint."""
    s = brushed(n, m, seed)
    heat = fbm(n, seed + 7, 2.8, lo=1, hi=6)
    bronze = np.array([0.60, 0.50, 0.36], np.float32)
    blue = np.array([0.40, 0.45, 0.60], np.float32)
    s.albedo = lerp3(s.albedo, bronze, smoothstep(0.55, 0.85, heat) * 0.12)
    s.albedo = lerp3(s.albedo, blue, smoothstep(0.8, 0.97, heat) * 0.12)
    return s


def burnt(n, m, seed):
    """Heat-blasted metal: soot gradient, blued patches, fine pitting (no salt-and-pepper noise)."""
    s = metal(n, m, seed)
    soot = fbm(n, seed + 3, 2.6, lo=1)
    pits = smoothstep(0.62, 0.8, fbm(n, seed + 4, 0.6, lo=n / 8.0))
    bluing = smoothstep(0.62, 0.86, fbm(n, seed + 5, 2.6, lo=2))
    rust = smoothstep(0.72, 0.95, soot)
    s.albedo = s.albedo * (0.7 + 0.4 * soot[..., None])
    s.albedo = lerp3(s.albedo, np.array([0.22, 0.24, 0.36], np.float32), bluing * 0.45)
    s.albedo = lerp3(s.albedo, np.array([0.30, 0.17, 0.09], np.float32), rust * 0.35)
    s.albedo *= (1.0 - pits[..., None] * 0.25)
    s.smooth = 0.16 + soot * 0.16 + bluing * 0.16 - pits * 0.06
    s.metal = m["metal"] * (0.45 + 0.55 * (1 - soot)) + bluing * 0.25
    s.height = 0.5 - pits * 0.05 - rust * 0.03
    return s


def rubber(n, m, seed):
    """Moulded rubber: even colour, fine grain in normal/roughness, faint dusty bloom."""
    s = Swatch(n)
    base = rgb(m["base"])
    grain = micro_grain(n, seed, 0.3)
    broad = gauss(n, seed + 1, lo=1, hi=6, beta=2.4)
    bloom = smoothstep(0.55, 0.9, fbm(n, seed + 2, 2.4, lo=2))
    s.albedo[:] = vary(base, 0.02, broad) * (1.0 + grain[..., None] * 0.02)
    s.albedo = lerp3(s.albedo, base * 1.35 + 0.02, bloom * 0.18)
    s.smooth[:] = m["smooth"] + grain * 0.02 - bloom * 0.05
    s.height[:] = 0.5 + grain * 0.03
    return s


def grip(n, m, seed):
    """Rubber with a hexagonal pebble grip (period divides the tile, so it tiles)."""
    s = rubber(n, m, seed)
    x, y = coords(n)
    k = 12.0
    a = np.cos(2 * math.pi * k * x) + np.cos(2 * math.pi * (k / 2) * x + 2 * math.pi * 10 * y) \
        + np.cos(-2 * math.pi * (k / 2) * x + 2 * math.pi * 10 * y)
    bumps = smoothstep(0.4, 2.4, a)
    s.height = s.height * 0.3 + 0.3 + bumps * 0.45
    s.smooth = s.smooth + bumps * 0.06
    s.albedo *= (0.94 + 0.1 * bumps[..., None])
    return s


def weave(n, m, seed):
    """Twill carbon-fibre weave under clear coat."""
    s = Swatch(n)
    base = rgb(m["base"])
    x, y = coords(n)
    k = 16
    cx = np.floor(x * k).astype(int)
    cy = np.floor(y * k).astype(int)
    over = ((cx + cy) // 2) % 2 == 0
    fx = (x * k) % 1.0
    fy = (y * k) % 1.0
    along = np.where(over, np.sin(math.pi * fy), np.sin(math.pi * fx))
    sheen = np.where(over, 0.55 + 0.45 * np.sin(math.pi * fx), 0.55 + 0.45 * np.sin(math.pi * fy))
    s.albedo[:] = base[None, None, :] * (0.8 + 0.4 * sheen[..., None])
    s.height = 0.45 + along * 0.12
    s.smooth[:] = m["smooth"] + (sheen - 0.5) * 0.1
    return s


def plastic(n, m, seed):
    """Moulded plastic: uniform, very fine stipple (mould texture)."""
    s = Swatch(n)
    base = rgb(m["base"])
    broad = gauss(n, seed, lo=1, hi=5, beta=2.4)
    stipple = micro_grain(n, seed + 1, 0.2)
    hl = hairlines(n, seed + 2, 10, (0.02, 0.08))
    s.albedo[:] = vary(base, 0.01, broad)
    s.smooth[:] = m["smooth"] + stipple * 0.02 - hl * 0.06
    s.height[:] = 0.5 + stipple * 0.004
    return s


def fabric(n, m, seed):
    """Suit fabric: tight plain weave with a ripstop grid of heavier threads, per-thread tone variation."""
    rng = np.random.default_rng(seed)
    s = Swatch(n)
    base = rgb(m["base"])
    x, y = coords(n)
    k = max(32, n // 6)          # threads per tile (period ~6 px at any resolution)
    k -= k % 8
    rip = k // 8                  # ripstop reinforcement every 8 threads
    tx, ty = x * k, y * k
    ix, iy = np.floor(tx).astype(int) % k, np.floor(ty).astype(int) % k
    over = (ix + iy) % 2 == 0
    fx, fy = tx % 1.0, ty % 1.0
    warp = np.sin(math.pi * fx) ** 0.8          # thread cross-section across u
    weft = np.sin(math.pi * fy) ** 0.8
    h = np.where(over, warp * (0.6 + 0.4 * np.sin(math.pi * fy)), weft * (0.6 + 0.4 * np.sin(math.pi * fx)))
    tone_x = rng.normal(0, 1, k).astype(np.float32)[ix]
    tone_y = rng.normal(0, 1, k).astype(np.float32)[iy]
    tone = np.where(over, tone_x, tone_y)
    rx = np.abs(((x * rip) % 1.0) - 0.5) > 0.5 - 1.0 / 8
    ry = np.abs(((y * rip) % 1.0) - 0.5) > 0.5 - 1.0 / 8
    ripm = (rx | ry).astype(np.float32)
    broad = gauss(n, seed + 1, lo=1, hi=5, beta=2.4)
    s.albedo[:] = vary(base, 0.015, broad) * (0.93 + 0.07 * h[..., None] + tone[..., None] * 0.012)
    s.albedo *= (1.0 + ripm[..., None] * 0.025)
    s.height = 0.4 + h * 0.1 + ripm * 0.06
    s.smooth[:] = m["smooth"] + h * 0.05 + ripm * 0.03
    return s


def foil(n, m, seed):
    """Crinkled multi-layer insulation: faceted cells with sharp highlights, kept fine and calm."""
    s = Swatch(n)
    base = rgb(m["base"])
    d1, d2 = worley(n, seed, 110)
    facet = _norm(d2 - d1)
    crumple = fbm(n, seed + 1, 1.8, lo=3)
    h = facet * 0.55 + crumple * 0.45
    s.height = h
    s.albedo[:] = base[None, None, :] * (0.82 + 0.3 * _norm(h)[..., None])
    s.metal[:] = m["metal"]
    s.smooth = m["smooth"] - (1 - facet) * 0.1
    return s


def solar(n, m, seed):
    s = Swatch(n)
    base = rgb("solar_blue") * 0.75
    x, y = coords(n)
    cells = 4
    fx, fy = (x * cells) % 1.0, (y * cells) % 1.0
    gap = (np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy)) < 0.03)
    finger = (np.abs(((x * cells * 12) % 1.0) - 0.5) < 0.06) & ~gap
    busbar = (np.abs(fx - 0.33) < 0.012) | (np.abs(fx - 0.66) < 0.012)
    crystal = fbm(n, seed, 1.5, lo=6)
    s.albedo[:] = tint(base, 0.07, crystal)
    s.albedo[gap] = rgb("#D8DBE0") * 0.8
    s.albedo[finger] = s.albedo[finger] * 0.75 + rgb("#9AA3B4") * 0.25
    s.albedo[busbar & ~gap] = rgb("#C9CDD3")
    s.metal[:] = m["metal"]
    s.metal[busbar | gap] = 1.0
    s.smooth[:] = m["smooth"]
    s.height = np.where(gap, 0.3, 0.55).astype(np.float32)
    if m.get("cracks"):
        d1, d2 = worley(n, seed + 9, 14)
        crack = smoothstep(0.01, 0.0, d2 - d1)
        shatter = smoothstep(0.6, 0.82, fbm(n, seed + 10, 2.4, lo=2))
        s.albedo = lerp3(s.albedo, rgb("#C2C6CC"), crack)
        s.albedo = lerp3(s.albedo, rgb("#232833"), shatter * 0.5)
        s.smooth = s.smooth - crack * 0.4 - shatter * 0.25
        s.height -= crack * 0.2
    return s


def pcb(n, m, seed):
    rng = np.random.default_rng(seed)
    s = Swatch(n)
    base = rgb(m["base"])
    px = n / 256.0
    s.albedo[:] = tint(base, 0.03, fbm(n, seed, 2.2, lo=2))
    s.smooth[:] = m["smooth"]
    trace = np.zeros((n, n), bool)
    tw = max(2, int(round(2 * px)))
    for _ in range(60):  # manhattan traces, wrapped
        x, y = rng.integers(0, n, 2)
        for _seg in range(rng.integers(2, 5)):
            ln = int(rng.integers(10, 70) * px)
            if rng.random() < 0.5:
                xs = (x + np.arange(ln)) % n
                for d in range(tw):
                    trace[(y + d) % n, xs] = True
                x = xs[-1]
            else:
                ys = (y + np.arange(ln)) % n
                for d in range(tw):
                    trace[ys, (x + d) % n] = True
                y = ys[-1]
    pads = np.zeros((n, n), bool)
    chips = np.zeros((n, n), bool)
    for _ in range(40):
        x, y = rng.integers(0, n, 2)
        k = int(4 * px)
        pads[np.ix_((y + np.arange(k)) % n, (x + np.arange(k)) % n)] = True
    for _ in range(5):
        x, y = rng.integers(0, n, 2)
        w, h = (rng.integers(18, 46, 2) * px).astype(int)
        chips[np.ix_((y + np.arange(h)) % n, (x + np.arange(w)) % n)] = True
    s.albedo[trace] = s.albedo[trace] * 0.5 + rgb("#3F8F5F") * 0.5
    s.albedo[pads] = rgb("#C8A15A")
    s.metal[pads] = 1.0
    s.smooth[pads] = 0.7
    s.albedo[chips] = rgb("#16171A")
    s.smooth[chips] = 0.55
    s.height = 0.45 + trace * 0.05 + pads * 0.08 + chips * 0.35
    return s


def radiator(n, m, seed):
    s = plastic(n, m, seed)
    x, y = coords(n)
    k = 10
    fins = 0.5 + 0.5 * np.cos(2 * math.pi * k * x)
    s.height = 0.3 + fins * 0.5
    s.albedo *= (0.93 + 0.08 * fins[..., None])
    return s


def grille(n, m, seed):
    s = anodized(n, m, seed)
    x, y = coords(n)
    k = 8
    slot_y = (y * k) % 1.0
    slot_x = (x * 2) % 1.0
    dy = np.abs(slot_y - 0.5) / 0.22
    dx = np.abs(slot_x - 0.5) / 0.42
    slot = (dy < 1) & (dx < 1)
    lip = smoothstep(1.25, 1.0, np.maximum(dx, dy)) * (1 - slot)
    s.albedo[slot] = rgb("#0B0C0E")
    s.height = np.where(slot, 0.1, 0.6 + lip * 0.05).astype(np.float32)
    s.smooth[slot] = 0.2
    return s


def stripes(n, m, seed):
    s = paint(n, m, seed)
    x, y = coords(n)
    k = 4  # diagonal period divides the tile -> tiles
    t = ((x + y) * k) % 1.0
    aa = 1.5 / n * k
    band = smoothstep(-aa, aa, 0.5 - t) * smoothstep(-aa, aa, t)  # anti-aliased band
    black = rgb("#22242A")
    shade = (s.albedo / rgb(m["base"])[None, None, :]).mean(-1, keepdims=True).clip(0.75, 1.1)
    s.albedo = lerp3(s.albedo, black * shade, band)
    return s


def chevrons(n, m, seed):
    s = paint(n, m, seed)
    x, y = coords(n)
    k = 4
    t = ((x + np.abs(y - 0.5)) * k) % 1.0
    aa = 1.5 * k / n
    band = smoothstep(-aa, aa, 0.32 - t) * smoothstep(-aa, aa, t) * smoothstep(1.5 / n, -1.5 / n, np.abs(y - 0.5) - 0.22)
    s.albedo = lerp3(s.albedo, rgb("safety_orange"), band)
    return s


def panel_lines(n, m, seed):
    s = paint(n, m, seed)
    x, y = coords(n)
    px = 1.0 / n
    d = np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y))
    d = np.minimum(d, np.abs(x - 0.5))
    line = smoothstep(2.2 * px, 0.6 * px, d)
    rivet_x = (np.abs(((x * 16) % 1.0) - 0.5) < 0.09) & (np.minimum(y, 1 - y) < 0.03) & (np.minimum(y, 1 - y) > 0.012)
    s.albedo *= (1.0 - line[..., None] * 0.4)
    s.height = s.height - line * 0.2 + rivet_x * 0.1
    return s


def tread(n, m, seed):
    s = anodized(n, m, seed)
    x, y = coords(n)
    k = 8
    cx, cy = (x * k) % 1.0 - 0.5, (y * k) % 1.0 - 0.5
    alt = ((np.floor(x * k) + np.floor(y * k)) % 2 == 0)
    u = np.where(alt, cx + cy, cx - cy)
    v = np.where(alt, cx - cy, cx + cy)
    bar = smoothstep(0.1, 0.06, np.abs(v)) * smoothstep(0.34, 0.3, np.abs(u))
    wear = hairlines(n, seed + 20, 60, (0.02, 0.1))
    s.height = 0.4 + bar * 0.4
    s.albedo *= (0.95 + 0.1 * bar[..., None])
    s.albedo = lerp3(s.albedo, rgb("aluminum") * 0.8, np.clip(bar * 0.25 + wear * bar * 0.5, 0, 1))
    s.smooth = s.smooth + bar * 0.12
    return s


def grating(n, m, seed):
    s = metal(n, m, seed)
    x, y = coords(n)
    k = 10
    bars = (np.abs(((x * k) % 1.0) - 0.5) > 0.36) | (np.abs(((y * k / 2) % 1.0) - 0.5) > 0.45)
    s.albedo[~bars] = rgb("#0A0B0D")
    s.height = np.where(bars, 0.7, 0.05).astype(np.float32)
    s.smooth[~bars] = 0.1
    s.metal[~bars] = 0.0
    return s


def glass(n, m, seed):
    """Clean glass/visor: flat tint, only faint smudges in roughness."""
    s = Swatch(n)
    base = rgb(m["base"])
    s.albedo[:] = vary(base, 0.01, gauss(n, seed, lo=1, hi=4, beta=2.4))
    smudge = smoothstep(0.7, 0.95, fbm(n, seed + 1, 2.2, lo=2))
    s.smooth[:] = m["smooth"] - smudge * 0.08
    return s


def quilt(n, m, seed):
    """Stitched beta-cloth insulation: fine fabric with soft diagonal (diamond) quilting stitches.
    Low relief and almost no albedo change, so large wall panels do not read as a checkerboard."""
    s = fabric(n, m, seed)
    x, y = coords(n)
    k = 4
    d1 = np.abs(((x + y) * k / 2.0) % 1.0 - 0.5)
    d2 = np.abs(((x - y) * k / 2.0) % 1.0 - 0.5)
    stitch = np.maximum(smoothstep(0.03, 0.0, 0.5 - d1), smoothstep(0.03, 0.0, 0.5 - d2))
    puff = np.minimum(0.5 - d1, 0.5 - d2)  # 0 on stitches, 0.5 in diamond centres
    puff = np.sqrt(np.clip(puff * 2.0, 0, 1))
    s.height = s.height * 0.5 + 0.25 + puff * 0.25 - stitch * 0.08
    s.albedo *= (0.97 + 0.03 * puff[..., None])
    s.albedo *= (1.0 - stitch[..., None] * 0.08)
    return s


def emissive(n, m, seed):
    """Diffuser panel: bright centre line with a soft falloff towards the swatch edges (never dark)."""
    s = Swatch(n)
    base = rgb(m["base"])
    x, y = coords(n)
    prof = np.sin(math.pi * np.clip(y, 0, 1)) ** 0.7
    prof_u = 0.9 + 0.1 * np.sin(math.pi * np.clip(x, 0, 1)) ** 0.5
    glow = (0.72 + 0.28 * prof) * prof_u
    s.albedo[:] = base[None, None, :] * 0.75 + 0.1
    s.emit[:] = base[None, None, :] * glow[..., None]
    s.smooth[:] = m["smooth"]
    return s


def screen(n, m, seed, accent="emissive_cyan"):
    rng = np.random.default_rng(seed)
    s = Swatch(n)
    base = rgb(m["base"])
    acc = rgb(accent)
    x, y = coords(n)
    s.albedo[:] = base
    glow = np.zeros((n, n), np.float32)
    rows = (np.abs(((y * 14) % 1.0) - 0.5) < 0.12)
    for r in range(14):  # text-like bars of random lengths
        ln = rng.uniform(0.15, 0.8)
        x0 = rng.uniform(0.05, 0.15)
        sel = rows & (np.floor(y * 14) == r) & (x > x0) & (x < x0 + ln)
        glow[sel] = rng.uniform(0.35, 0.8)
    frame = (np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) < 0.03)
    glow[frame] = 0.9
    graph = np.abs(y - (0.25 + 0.08 * np.sin(x * 12 * math.pi / 2) * (x > 0.55))) < 0.008
    glow[graph & (x > 0.55)] = 1.0
    halo = gblur(glow, n / 90.0)                         # phosphor bloom
    scan = 0.94 + 0.06 * np.cos(2 * math.pi * y * n / 4.0) ** 2
    vign = 1.0 - 0.25 * smoothstep(0.25, 0.75, np.sqrt((x - 0.5) ** 2 + (y - 0.5) ** 2))
    glow = np.maximum(np.maximum(glow, halo * 0.6), 0.1) * scan * vign
    s.emit = acc[None, None, :] * glow[..., None]
    s.albedo = lerp3(s.albedo, acc, glow * 0.25)
    s.smooth[:] = m["smooth"]
    return s


def leds(n, m, seed):
    s = anodized(n, m, seed)
    x, y = coords(n)
    k = 8
    cx, cy = (x * k) % 1.0 - 0.5, (y * 2) % 1.0 - 0.5
    r = np.sqrt(cx * cx + cy * cy * 4)
    dot = smoothstep(0.27, 0.22, r)
    halo = smoothstep(0.45, 0.2, r) * 0.35
    cols = [rgb("emissive_cyan"), rgb("#56E07A"), rgb("warm_amber"), rgb("warning_red")]
    idx = (np.floor(x * k).astype(int) + np.floor(y * 2).astype(int)) % 4
    for i, c in enumerate(cols):
        sel = (idx == i)
        w = np.where(sel, np.maximum(dot, halo), 0.0)
        s.emit += c[None, None, :] * w[..., None]
        s.albedo = lerp3(s.albedo, c * 0.6, np.where(sel, dot, 0.0))
    s.height = 0.45 + dot * 0.25
    s.smooth[:] = m["smooth"]
    s.metal[:] = m["metal"] * (1 - dot)
    return s


PAINTERS = {
    "paint": paint, "metal": metal, "anodized": anodized, "brushed": brushed, "titanium": titanium,
    "burnt": burnt, "rubber": rubber, "grip": grip, "weave": weave, "plastic": plastic, "fabric": fabric,
    "foil": foil, "solar": solar, "pcb": pcb, "radiator": radiator, "grille": grille,
    "stripes": stripes, "chevrons": chevrons, "panel_lines": panel_lines, "tread": tread,
    "grating": grating, "glass": glass, "quilt": quilt, "emissive": emissive,
    "screen": screen, "screen_amber": lambda n, m, s: screen(n, m, s, "warm_amber"), "leds": leds,
}


def paint_swatch(m, n, seed):
    sw = PAINTERS[m["kind"]](n, m, seed)
    sw.albedo = np.clip(sw.albedo, 0, 1)
    sw.height = np.clip(sw.height, 0, 1)
    sw.metal = np.clip(sw.metal, 0, 1)
    sw.smooth = np.clip(sw.smooth, 0, 1)
    sw.emit = np.clip(sw.emit, 0, 1)
    return sw


def height_to_normal(h, strength):
    """Tangent-space normal (OpenGL / Unity convention: +G = up in UV), wrapped. Returns RGB 0..1.
    `strength` is defined for a 256 px swatch; the gradient is scaled with resolution so a
    material looks the same when painted at 512/1024 px."""
    k = h.shape[0] / 256.0
    dhdu = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * k
    dhdv = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.5 * k  # row 0 is the top: +v is up
    nx, ny = -dhdu * strength, -dhdv * strength
    nz = np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5
