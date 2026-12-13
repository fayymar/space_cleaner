"""Minimal deterministic PNG writer/reader (zlib only), so texture output never depends on Blender colour management."""
import struct
import zlib

import numpy as np


def write_png(path, data, level=9):
    """data: float 0..1 or uint8 array (H, W), (H, W, 3) or (H, W, 4); row 0 is the top of the image.
    level: zlib level (hero textures use 6: 4K maps compress several times faster, ~3 % larger)."""
    a = np.asarray(data)
    if a.dtype != np.uint8:
        a = (np.clip(a, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    if a.ndim == 2:
        a = a[..., None]
    h, w, c = a.shape
    color_type = {1: 0, 3: 2, 4: 6}[c]
    raw = b"".join(b"\x00" + a[y].tobytes() for y in range(h))

    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0)) \
        + chunk(b"IDAT", zlib.compress(raw, level)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def read_png(path):
    """Reads 8-bit non-interlaced PNGs written by write_png (and most simple PNGs). Returns uint8 (H, W, C)."""
    with open(path, "rb") as f:
        data = f.read()
    pos = 8
    idat = b""
    w = h = c = 0
    while pos < len(data):
        ln = struct.unpack(">I", data[pos:pos + 4])[0]
        tag = data[pos + 4:pos + 8]
        body = data[pos + 8:pos + 8 + ln]
        if tag == b"IHDR":
            w, h, depth, ctype = struct.unpack(">IIBB", body[:10])
            c = {0: 1, 2: 3, 6: 4, 4: 2}[ctype]
        elif tag == b"IDAT":
            idat += body
        pos += 12 + ln
    raw = zlib.decompress(idat)
    stride = w * c
    out = np.zeros((h, stride), np.uint8)
    prev = np.zeros(stride, np.int32)
    i = 0
    for y in range(h):
        ft = raw[i]; i += 1
        line = np.frombuffer(raw[i:i + stride], np.uint8).astype(np.int32); i += stride
        if ft == 1:
            for x in range(c, stride):
                line[x] = (line[x] + line[x - c]) & 255
        elif ft == 2:
            line = (line + prev) & 255
        elif ft == 3:
            for x in range(stride):
                left = line[x - c] if x >= c else 0
                line[x] = (line[x] + ((left + prev[x]) >> 1)) & 255
        elif ft == 4:
            for x in range(stride):
                a = line[x - c] if x >= c else 0
                b = prev[x]
                cc = prev[x - c] if x >= c else 0
                p = a + b - cc
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - cc)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else cc)
                line[x] = (line[x] + pr) & 255
        out[y] = line
        prev = line
    return out.reshape(h, w, c)
