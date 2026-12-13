"""
Tiling detail maps for URP Lit "Detail Inputs" (close-up micro detail on hero materials). numpy only.

  SC_Detail_Scratches_Normal.png  1024, tangent-space normal: hairline scratches + fine grain (metal/paint)
  SC_Detail_Fabric_Normal.png     1024, tangent-space normal: fine plain weave (suit, gloves, padding)
  SC_Detail_Grain_Albedo.png      1024, grey around sRGB 0.5 (URP "Detail Albedo x2": 0.5 = no change),
                                  very fine mottling + scratches slightly lighter

All maps tile seamlessly (frequency-domain noise and wrapped drawing).
"""
import os

import numpy as np

from textures import synth
from textures.pngio import write_png

SIZE = 1024


def build(out_dir, n=SIZE, log=print):
    os.makedirs(out_dir, exist_ok=True)
    k = n / 256.0
    # scratches + grain
    sc = synth.hairlines(n, 501, 220, (0.01, 0.08)) + synth.hairlines(n, 502, 60, (0.04, 0.2)) * 0.6
    sc = np.clip(sc, 0, 1)
    grain = synth.gauss(n, 503, lo=n / 6.0, beta=0.3)
    dents = synth.gauss(n, 504, lo=n / 40.0, hi=n / 10.0, beta=1.5)
    h = 0.5 - sc * 0.08 + grain * 0.004 + dents * 0.006
    write_png(os.path.join(out_dir, "SC_Detail_Scratches_Normal.png"), synth.height_to_normal(h, 4.0 / k), level=6)
    # albedo modulation (grey around 0.5)
    mott = synth.gauss(n, 505, lo=4, hi=n / 8.0, beta=1.6)
    alb = 0.5 + mott * 0.018 + grain * 0.01 + sc * 0.06
    write_png(os.path.join(out_dir, "SC_Detail_Grain_Albedo.png"), np.repeat(np.clip(alb, 0, 1)[..., None], 3, -1), level=6)
    # fabric weave
    fab = synth.fabric(n, {"base": "#808080", "smooth": 0.2}, 506)
    write_png(os.path.join(out_dir, "SC_Detail_Fabric_Normal.png"), synth.height_to_normal(fab.height, 5.0), level=6)
    log("detail maps -> %s" % out_dir)
