"""
Procedural, tileable PBR swatches (numpy only, deterministic per seed).

Every painter returns a Swatch with arrays of shape (N, N[,3]) in image order (row 0 = top):
  albedo  sRGB colour 0..1        height  0..1 (converted to a normal map later)
  metal   0..1                    smooth  0..1           emit  RGB 0..1 (emission colour)
All noise is generated in the frequency domain or with wrapped distances, so swatches tile.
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
    """Thin wrapped line segments. Returns intensity 0..1."""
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
        strength = rng.uniform(0.3, 1.0)
        np.maximum.at(acc, (ys, xs), strength)
        if width > 1.0:
            np.maximum.at(acc, ((ys + 1) % n, xs), strength * 0.5)
    return acc


def blur(a, radius=1):
    """Cheap wrapped box blur."""
    out = a.copy()
    for _ in range(radius):
        out = (out + np.roll(out, 1, 0) + np.roll(out, -1, 0) + np.roll(out, 1, 1) + np.roll(out, -1, 1)) / 5.0
    return out


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def coords(n):
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    return x / n, y / n


def rgb(key):
    return np.array(lib.hex_to_rgb(key), np.float32)


def tint(base, amount, noise):
    """Value variation around base colour: amount is +-fraction."""
    return base[None, None, :] * (1.0 + (noise[..., None] - 0.5) * 2.0 * amount)


# ---------------------------------------------------------------- painters

def paint(n, m, seed):
    s = Swatch(n)
    base = rgb(m["base"])
    var = fbm(n, seed, 2.2, lo=2)
    grain = fbm(n, seed + 1, 0.6, lo=40)
    s.albedo[:] = tint(base, 0.035, var)
    s.smooth[:] = m["smooth"] + (grain - 0.5) * 0.06
    s.height[:] = 0.5 + (grain - 0.5) * 0.08  # orange-peel micro texture

    wear = m.get("wear", 0.0)
    if wear > 0:
        chip_field = fbm(n, seed + 2, 2.6, lo=3) * 0.7 + fbm(n, seed + 3, 1.2, lo=24) * 0.3
        thr = 1.0 - wear
        chips = smoothstep(thr, thr + 0.03, chip_field)
        primer = smoothstep(thr - 0.04, thr, chip_field) * (1.0 - chips)
        metal_col = rgb("aluminum") * (0.85 + 0.15 * grain[..., None])
        primer_col = np.array([0.55, 0.56, 0.55], np.float32)
        s.albedo = s.albedo * (1 - primer[..., None] * 0.5) + primer_col * primer[..., None] * 0.5
        s.albedo = s.albedo * (1 - chips[..., None]) + metal_col * chips[..., None]
        s.metal = np.maximum(s.metal, chips)
        s.smooth = s.smooth * (1 - chips) + 0.5 * chips
        s.height -= chips * 0.25 + primer * 0.08
        sc = blur(scratches(n, seed + 4, int(30 + wear * 300), (0.02, 0.2)), 0)
        sc = np.clip(sc * (wear * 2.5), 0, 1)
        s.albedo = s.albedo * (1 - sc[..., None] * 0.5) + metal_col * sc[..., None] * 0.5
        s.height -= sc * 0.12
        s.metal = np.maximum(s.metal, sc * 0.6)
    soot = m.get("soot", 0.0)
    if soot > 0:
        sf = fbm(n, seed + 8, 2.3, lo=2) * 0.75 + fbm(n, seed + 9, 1.0, lo=16) * 0.25
        cover = smoothstep(0.62 - soot * 0.45, 0.85, sf)
        heat = smoothstep(0.8, 0.95, sf)
        s.albedo = s.albedo * (1 - cover[..., None] * 0.85) + np.array([0.06, 0.05, 0.045], np.float32) * cover[..., None] * 0.85
        s.albedo = s.albedo * (1 - heat[..., None] * 0.5) + np.array([0.18, 0.12, 0.08], np.float32) * heat[..., None] * 0.5
        s.smooth = s.smooth * (1 - cover * 0.7)
        bubbles = smoothstep(0.55, 0.75, fbm(n, seed + 10, 0.5, lo=30)) * cover
        s.height += bubbles * 0.15
    grime = m.get("grime", 0.0)
    if grime > 0:
        g = smoothstep(0.45, 0.9, fbm(n, seed + 5, 2.4, lo=2)) * grime
        s.albedo *= (1.0 - g[..., None] * np.array([0.45, 0.47, 0.5], np.float32))
        s.smooth -= g * 0.15
    return s


def metal(n, m, seed):
    s = Swatch(n)
    base = rgb(m["base"])
    var = fbm(n, seed, 2.0, lo=2)
    micro = fbm(n, seed + 1, 0.8, lo=30)
    sc = scratches(n, seed + 2, 120, (0.02, 0.25))
    s.albedo[:] = tint(base, 0.06, var)
    s.albedo *= (1.0 + sc[..., None] * 0.12)
    s.metal[:] = m["metal"]
    s.smooth[:] = m["smooth"] + (var - 0.5) * 0.18 - sc * 0.1 + (micro - 0.5) * 0.05
    s.height[:] = 0.5 + (micro - 0.5) * 0.06 - sc * 0.08
    return s


def brushed(n, m, seed):
    s = Swatch(n)
    base = rgb(m["base"])
    streak = fbm(n, seed, 1.0, lo=2, aniso=(0.04, 1.0))  # long along x
    var = fbm(n, seed + 1, 2.0, lo=2)
    s.albedo[:] = tint(base, 0.05, streak * 0.6 + var * 0.4)
    s.metal[:] = m["metal"]
    s.smooth[:] = m["smooth"] + (streak - 0.5) * 0.12
    s.height[:] = 0.5 + (streak - 0.5) * 0.12
    return s


def titanium(n, m, seed):
    s = metal(n, m, seed)
    heat = fbm(n, seed + 7, 2.6, lo=1)
    bronze = np.array([0.62, 0.48, 0.30], np.float32)
    blue = np.array([0.32, 0.38, 0.55], np.float32)
    w1 = smoothstep(0.55, 0.75, heat)[..., None] * 0.45
    w2 = smoothstep(0.75, 0.92, heat)[..., None] * 0.5
    s.albedo = s.albedo * (1 - w1) + bronze * w1
    s.albedo = s.albedo * (1 - w2) + blue * w2
    return s


def burnt(n, m, seed):
    s = metal(n, m, seed)
    soot = fbm(n, seed + 3, 2.2, lo=1)
    pits = fbm(n, seed + 4, 0.4, lo=50)
    bluing = smoothstep(0.6, 0.85, fbm(n, seed + 5, 2.5, lo=2))
    rust = smoothstep(0.65, 0.95, soot)
    s.albedo = s.albedo * (0.6 + 0.5 * soot[..., None])
    s.albedo = s.albedo * (1 - bluing[..., None] * 0.6) + np.array([0.22, 0.24, 0.38], np.float32) * bluing[..., None] * 0.6
    s.albedo = s.albedo * (1 - rust[..., None] * 0.5) + np.array([0.33, 0.17, 0.08], np.float32) * rust[..., None] * 0.5
    s.smooth = 0.12 + soot * 0.2 + bluing * 0.2
    s.metal = m["metal"] * (0.4 + 0.6 * (1 - soot)) + bluing * 0.3
    s.height = 0.5 + (pits - 0.5) * 0.3 - rust * 0.1
    return s


def rubber(n, m, seed):
    s = Swatch(n)
    base = rgb(m["base"])
    g = fbm(n, seed, 0.5, lo=40)
    v = fbm(n, seed + 1, 2.0, lo=2)
    s.albedo[:] = tint(base, 0.08, v * 0.5 + g * 0.5)
    s.smooth[:] = m["smooth"] + (g - 0.5) * 0.08
    s.height[:] = 0.5 + (g - 0.5) * 0.15
    return s


def grip(n, m, seed):
    """Rubber with a hexagonal pebble grip (period divides the tile, so it tiles)."""
    s = rubber(n, m, seed)
    x, y = coords(n)
    k = 12.0
    # three plane waves at ~60 degrees; frequencies snapped to integers along x and y so it tiles
    a = np.cos(2 * math.pi * k * x) + np.cos(2 * math.pi * (k / 2) * x + 2 * math.pi * 10 * y) \
        + np.cos(-2 * math.pi * (k / 2) * x + 2 * math.pi * 10 * y)
    bumps = smoothstep(0.6, 2.2, a)
    s.height = 0.35 + bumps * 0.5
    s.smooth = s.smooth + bumps * 0.08
    s.albedo *= (0.85 + 0.25 * bumps[..., None])
    return s


def weave(n, m, seed):
    """Twill carbon-fibre weave."""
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
    s.albedo[:] = base[None, None, :] * (0.7 + 0.6 * sheen[..., None])
    s.height = 0.4 + along * 0.3
    s.smooth[:] = m["smooth"] + (sheen - 0.5) * 0.15
    return s


def plastic(n, m, seed):
    s = Swatch(n)
    base = rgb(m["base"])
    v = fbm(n, seed, 2.0, lo=2)
    g = fbm(n, seed + 1, 0.4, lo=60)
    s.albedo[:] = tint(base, 0.03, v)
    s.smooth[:] = m["smooth"] + (g - 0.5) * 0.05
    s.height[:] = 0.5 + (g - 0.5) * 0.05
    return s


def fabric(n, m, seed):
    """Plain-weave suit fabric with seams."""
    s = Swatch(n)
    base = rgb(m["base"])
    x, y = coords(n)
    k = 48
    wx = np.sin(2 * math.pi * k * x) * np.sin(math.pi * k * y * 2) * 0.5
    wv = np.abs(np.sin(math.pi * k * x)) * 0.5 + np.abs(np.sin(math.pi * k * y)) * 0.5
    v = fbm(n, seed, 2.0, lo=2)
    seam = smoothstep(0.012, 0.0, np.minimum(np.abs(y - 0.5), np.minimum(y, 1 - y)))
    stitch = seam * (np.sin(2 * math.pi * 32 * x) > 0.3)
    s.albedo[:] = tint(base, 0.05, v) * (0.88 + 0.16 * wv[..., None])
    s.albedo *= (1.0 - seam[..., None] * 0.25)
    s.height = 0.45 + wv * 0.15 + wx * 0.05 - seam * 0.3 + stitch * 0.15
    s.smooth[:] = m["smooth"]
    return s


def foil(n, m, seed):
    """Crinkled multi-layer insulation: faceted cells with sharp highlights."""
    s = Swatch(n)
    base = rgb(m["base"])
    d1, d2 = worley(n, seed, 70)
    facet = _norm(d2 - d1)
    crumple = fbm(n, seed + 1, 1.6, lo=3)
    h = facet * 0.6 + crumple * 0.4
    s.height = h
    s.albedo[:] = base[None, None, :] * (0.7 + 0.55 * _norm(h)[..., None])
    s.metal[:] = m["metal"]
    s.smooth = m["smooth"] - (1 - facet) * 0.15
    seams = smoothstep(0.02, 0.0, np.abs(coords(n)[1] - 0.5))
    s.albedo *= (1.0 - seams[..., None] * 0.3)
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
    s.albedo[:] = tint(base, 0.18, crystal)
    s.albedo[gap] = rgb("#D8DBE0") * 0.8
    s.albedo[finger] = s.albedo[finger] * 0.7 + rgb("#9AA3B4") * 0.3
    s.albedo[busbar & ~gap] = rgb("#C9CDD3")
    s.metal[:] = m["metal"]
    s.metal[busbar | gap] = 1.0
    s.smooth[:] = m["smooth"]
    s.height = np.where(gap, 0.3, 0.55).astype(np.float32)
    if m.get("cracks"):
        d1, d2 = worley(n, seed + 9, 14)
        crack = smoothstep(0.012, 0.0, d2 - d1)
        shatter = smoothstep(0.55, 0.8, fbm(n, seed + 10, 2.2, lo=2))
        s.albedo = s.albedo * (1 - crack[..., None]) + rgb("#C2C6CC") * crack[..., None]
        s.albedo = s.albedo * (1 - shatter[..., None] * 0.6) + rgb("#232833") * shatter[..., None] * 0.6
        s.smooth = s.smooth - crack * 0.4 - shatter * 0.3
        s.height -= crack * 0.2
    return s


def pcb(n, m, seed):
    rng = np.random.default_rng(seed)
    s = Swatch(n)
    base = rgb(m["base"])
    s.albedo[:] = tint(base, 0.06, fbm(n, seed, 2.0, lo=2))
    s.smooth[:] = m["smooth"]
    trace = np.zeros((n, n), bool)
    for _ in range(60):  # manhattan traces, wrapped
        x, y = rng.integers(0, n, 2)
        for _seg in range(rng.integers(2, 5)):
            ln = int(rng.integers(10, 70))
            if rng.random() < 0.5:
                xs = (x + np.arange(ln)) % n; trace[y % n, xs] = True; trace[(y + 1) % n, xs] = True; x = xs[-1]
            else:
                ys = (y + np.arange(ln)) % n; trace[ys, x % n] = True; trace[ys, (x + 1) % n] = True; y = ys[-1]
    pads = np.zeros((n, n), bool)
    chips = np.zeros((n, n), bool)
    for _ in range(40):
        x, y = rng.integers(0, n, 2)
        pads[np.ix_((y + np.arange(4)) % n, (x + np.arange(4)) % n)] = True
    for _ in range(5):
        x, y = rng.integers(0, n, 2)
        w, h = rng.integers(18, 46, 2)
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
    s.albedo *= (0.85 + 0.2 * fins[..., None])
    return s


def grille(n, m, seed):
    s = metal(n, m, seed)
    x, y = coords(n)
    k = 8
    slot_y = (y * k) % 1.0
    slot_x = (x * 2) % 1.0
    slot = (np.abs(slot_y - 0.5) < 0.22) & (np.abs(slot_x - 0.5) < 0.42)
    s.albedo[slot] = rgb("#0B0C0E")
    s.height = np.where(slot, 0.1, 0.6).astype(np.float32)
    s.smooth[slot] = 0.2
    return s


def stripes(n, m, seed):
    s = paint(n, m, seed)
    x, y = coords(n)
    k = 4  # diagonal period divides the tile -> tiles
    band = ((x + y) * k) % 1.0 < 0.5
    black = rgb("#22242A")
    shade = (s.albedo[band].mean(-1, keepdims=True) / float(rgb(m["base"]).mean())).clip(0.75, 1.1)
    s.albedo[band] = black * shade
    return s


def chevrons(n, m, seed):
    s = paint(n, m, seed)
    x, y = coords(n)
    k = 4
    t = ((x + np.abs(y - 0.5)) * k) % 1.0
    band = (t < 0.32) & (np.abs(y - 0.5) < 0.22)
    orange = rgb("safety_orange")
    s.albedo[band] = orange * (0.95 + 0.1 * s.albedo[band].mean(-1, keepdims=True))
    return s


def panel_lines(n, m, seed):
    s = paint(n, m, seed)
    x, y = coords(n)
    line = (np.minimum(x, 1 - x) < 0.006) | (np.minimum(y, 1 - y) < 0.006) | (np.abs(x - 0.5) < 0.004)
    rivet_x = (np.abs(((x * 16) % 1.0) - 0.5) < 0.09) & (np.minimum(y, 1 - y) < 0.03) & (np.minimum(y, 1 - y) > 0.012)
    s.albedo[line] *= 0.55
    s.height = s.height - line * 0.25 + rivet_x * 0.15
    return s


def tread(n, m, seed):
    s = metal(n, m, seed)
    x, y = coords(n)
    k = 8
    cx, cy = (x * k) % 1.0 - 0.5, (y * k) % 1.0 - 0.5
    alt = ((np.floor(x * k) + np.floor(y * k)) % 2 == 0)
    u = np.where(alt, cx + cy, cx - cy)
    v = np.where(alt, cx - cy, cx + cy)
    bar = (np.abs(u) < 0.32) & (np.abs(v) < 0.08)
    s.height = 0.4 + bar * 0.4
    s.albedo *= (0.9 + 0.2 * bar[..., None])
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
    s = Swatch(n)
    base = rgb(m["base"])
    v = fbm(n, seed, 2.0, lo=1)
    s.albedo[:] = tint(base, 0.2, v)
    s.smooth[:] = m["smooth"] - smoothstep(0.7, 0.95, fbm(n, seed + 1, 1.2, lo=8)) * 0.3
    return s


def quilt(n, m, seed):
    """Stitched white beta-cloth insulation blanket."""
    s = fabric(n, m, seed)
    x, y = coords(n)
    k = 3
    q = np.sin(math.pi * ((x * k) % 1.0)) * np.sin(math.pi * ((y * k) % 1.0))
    s.height = 0.25 + q * 0.6
    s.albedo *= (0.85 + 0.18 * q[..., None])
    return s


def emissive(n, m, seed):
    s = Swatch(n)
    base = rgb(m["base"])
    x, y = coords(n)
    v = fbm(n, seed, 2.0, lo=1)
    s.albedo[:] = base[None, None, :] * 0.8
    s.emit[:] = base[None, None, :] * (0.92 + 0.08 * v[..., None])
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
    glow = np.maximum(glow, 0.12)
    s.emit = acc[None, None, :] * glow[..., None]
    s.albedo = s.albedo * (1 - glow[..., None] * 0.3) + acc * glow[..., None] * 0.3
    s.smooth[:] = m["smooth"]
    return s


def leds(n, m, seed):
    s = Swatch(n)
    x, y = coords(n)
    base = rgb(m["base"])
    s.albedo[:] = base
    k = 8
    cx, cy = (x * k) % 1.0 - 0.5, (y * 2) % 1.0 - 0.5
    dot = np.sqrt(cx * cx + cy * cy * 4) < 0.25
    cols = [rgb("emissive_cyan"), rgb("#56E07A"), rgb("warm_amber"), rgb("warning_red")]
    idx = (np.floor(x * k).astype(int) + np.floor(y * 2).astype(int)) % 4
    for i, c in enumerate(cols):
        sel = dot & (idx == i)
        s.emit[sel] = c
        s.albedo[sel] = c * 0.6
    s.height = np.where(dot, 0.7, 0.45).astype(np.float32)
    s.smooth[:] = m["smooth"]
    s.metal[:] = m["metal"]
    return s


PAINTERS = {
    "paint": paint, "metal": metal, "brushed": brushed, "titanium": titanium, "burnt": burnt,
    "rubber": rubber, "grip": grip, "weave": weave, "plastic": plastic, "fabric": fabric,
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
    """Tangent-space normal (OpenGL / Unity convention: +G = up in UV), wrapped. Returns RGB 0..1."""
    dhdu = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    dhdv = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.5  # row 0 is the top: +v is up
    nx, ny = -dhdu * strength, -dhdv * strength
    nz = np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5
