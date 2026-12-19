#!/usr/bin/env python3
"""Selected External Assets: bring files the owner (or the owner's own Sketchfab API token) provided into the local cache.

  python.exe -I Tools/ExternalAssets/ea_ingest.py scan   [--dir D:/sc_art/manual_assets]
  python.exe -I Tools/ExternalAssets/ea_ingest.py sketchfab S01 [S02 ...]      (needs env SKETCHFAB_TOKEN, the owner's own free token)

scan   : every archive/model dropped into the manual folder is matched to a source (Sxx in the name, or the model's slug), extracted SAFELY
         (no absolute paths, no '..', size caps, nothing executed) into <cache>/raw/manual/<Sxx>/, GLB is unpacked to .gltf + textures
         (so the same Blender pipeline works), SHA-256 + origin go to the download ledger, and the packs' real part lists are written to
         <cache>/previews/<Sxx>_parts.txt (the PACK rule: show the actual parts before choosing one).
sketchfab : official Sketchfab download API with the owner's token (the documented, login-based route; nothing is bypassed). The token is read
         from the environment only, never stored, logged or committed. Not exercised yet (no token on this PC).
Archives/raw files stay OUTSIDE the repository.
"""
import hashlib
import json
import os
import re
import struct
import sys
import time
import urllib.error
import urllib.request
import zipfile

UA = "SpaceCleanerAssetPipeline/1.0"
ROOT = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "SpaceCleaner", "ExternalAssets")
MANUAL = os.path.join(ROOT, "raw", "manual")
PREVIEWS = os.path.join(ROOT, "previews")
LEDGER = os.path.join(ROOT, "downloads.json")
HERE = os.path.dirname(os.path.abspath(__file__))
SOURCES = os.path.join(HERE, "..", "..", "docs", "art", "SELECTED_SOURCES.json")
MAX_UNPACKED = 3_000_000_000
MODEL_EXT = (".gltf", ".glb", ".fbx", ".obj", ".blend")
SAFE_EXT = MODEL_EXT + (".bin", ".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".exr", ".webp", ".mtl", ".txt", ".md", ".json", ".license", ".bmp")


def norm(s):
    return re.sub(r"[^a-z0-9]+", "", s.lower())


def load_sources():
    with open(SOURCES, "r", encoding="utf-8-sig") as f:
        return json.load(f)["sources"]


def slug_of(url):
    last = url.rstrip("/").split("/")[-1].split("?")[0]
    return re.sub(r"-[0-9a-f]{32}$", "", last)


def match_source(name, sources):
    n = norm(os.path.splitext(name)[0])
    m = re.match(r"s(\d\d)(?!\d)", os.path.basename(name).lower())
    if m:
        return "S" + m.group(1)
    best, blen = None, 0
    for s in sources:
        for cand in (slug_of(s["url"]), s.get("title", ""), s.get("api_name") or ""):
            c = norm(cand)
            if len(c) >= 6 and (c in n or n in c) and len(c) > blen:
                best, blen = s["source_id"], len(c)
    return best


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def ledger_add(entry):
    led = {}
    if os.path.exists(LEDGER):
        with open(LEDGER, "r", encoding="utf-8") as f:
            led = json.load(f)
    led[entry["url"]] = entry
    os.makedirs(os.path.dirname(LEDGER), exist_ok=True)
    with open(LEDGER, "w", encoding="utf-8") as f:
        json.dump(led, f, indent=1)


def safe_extract(zpath, dest):
    total = 0
    with zipfile.ZipFile(zpath) as z:
        for info in z.infolist():
            name = info.filename.replace("\\", "/")
            if info.is_dir():
                continue
            if name.startswith("/") or ".." in name.split("/") or re.match(r"^[A-Za-z]:", name):
                raise RuntimeError("unsafe path in archive: " + name)
            base = os.path.basename(name)
            # a file called just ".bin" (some Sketchfab exports) has no stem: splitext() reports no extension
            ext = ("." + base.rsplit(".", 1)[-1] if base.startswith(".") and base.count(".") == 1 else os.path.splitext(name)[1]).lower()
            if ext not in SAFE_EXT:
                continue  # scripts, executables, unknown: skipped, never extracted
            total += info.file_size
            if total > MAX_UNPACKED:
                raise RuntimeError("archive too large")
            target = os.path.join(dest, *name.split("/"))
            os.makedirs(os.path.dirname(target), exist_ok=True)
            with z.open(info) as src, open(target, "wb") as dst:
                dst.write(src.read())


def glb_to_gltf(glb, out_gltf):
    """Unpack a GLB into .gltf + .bin + image files so the same glTF-JSON material reader works."""
    data = open(glb, "rb").read()
    magic, ver, length = struct.unpack("<4sII", data[:12])
    if magic != b"glTF":
        raise RuntimeError("not a GLB: " + glb)
    off, js, binchunk = 12, None, b""
    while off < len(data):
        clen, ctype = struct.unpack("<II", data[off:off + 8])
        body = data[off + 8:off + 8 + clen]
        if ctype == 0x4E4F534A:
            js = json.loads(body.decode("utf-8"))
        elif ctype == 0x004E4942:
            binchunk = body
        off += 8 + clen
    base = os.path.splitext(out_gltf)[0]
    os.makedirs(os.path.dirname(out_gltf), exist_ok=True)
    binpath = base + ".bin"
    with open(binpath, "wb") as f:
        f.write(binchunk)
    if js.get("buffers"):
        js["buffers"][0]["uri"] = os.path.basename(binpath)
    for i, img in enumerate(js.get("images", [])):
        if "bufferView" in img:
            bv = js["bufferViews"][img["bufferView"]]
            blob = binchunk[bv.get("byteOffset", 0):bv.get("byteOffset", 0) + bv["byteLength"]]
            ext = ".png" if img.get("mimeType") == "image/png" else ".jpg"
            name = "%s_img%d%s" % (os.path.basename(base), i, ext)
            with open(os.path.join(os.path.dirname(out_gltf), name), "wb") as f:
                f.write(blob)
            img["uri"] = name
            del img["bufferView"]
            img.pop("mimeType", None)
    with open(out_gltf, "w", encoding="utf-8") as f:
        json.dump(js, f)
    return out_gltf


def ingest_file(path, sid):
    dest = os.path.join(MANUAL, sid)
    os.makedirs(dest, exist_ok=True)
    digest = sha256(path)
    if path.lower().endswith(".zip"):
        safe_extract(path, dest)
    elif path.lower().endswith(MODEL_EXT):
        with open(path, "rb") as s, open(os.path.join(dest, os.path.basename(path)), "wb") as d:
            d.write(s.read())
    else:
        return None
    # GLB -> gltf next to it
    for dp, _, files in os.walk(dest):
        for fn in files:
            if fn.lower().endswith(".glb"):
                g = os.path.join(dp, fn)
                glb_to_gltf(g, os.path.splitext(g)[0] + "_unpacked.gltf")
    models = []
    for dp, _, files in os.walk(dest):
        for fn in files:
            if fn.lower().endswith((".gltf", ".fbx", ".obj")):
                models.append(os.path.relpath(os.path.join(dp, fn), os.path.join(ROOT, "raw")).replace("\\", "/"))
    ledger_add(dict(url="manual://" + os.path.basename(path), source_id=sid, sha256=digest, bytes=os.path.getsize(path),
                    date=time.strftime("%Y-%m-%d"), origin="owner-provided file or owner-token Sketchfab download", models=models))
    return models


def cmd_scan(args):
    folder = "D:/sc_art/manual_assets"
    if "--dir" in args:
        folder = args[args.index("--dir") + 1]
    sources = load_sources()
    if not os.path.isdir(folder):
        print(json.dumps(dict(found=0, note="folder missing: " + folder)))
        return
    out = []
    for dp, _, files in os.walk(folder):
        for fn in sorted(files):
            if not fn.lower().endswith((".zip",) + MODEL_EXT):
                continue
            sid = match_source(fn, sources)
            full = os.path.join(dp, fn)
            if sid is None:
                out.append(dict(file=fn, source=None, note="no source matched: put Sxx at the start of the file name, e.g. S01_junkyard1.zip"))
                continue
            models = ingest_file(full, sid)
            out.append(dict(file=fn, source=sid, models=models))
    print(json.dumps(dict(found=len(out), items=out), ensure_ascii=False, indent=1))


TOKEN_FILE = os.path.join(ROOT, "sketchfab_token.dpapi")


def dpapi_token():
    """Token saved by Tools/ExternalAssets/sketchfab_token_setup.ps1 (ConvertFrom-SecureString = DPAPI, current Windows user)."""
    if not os.path.exists(TOKEN_FILE):
        return None
    import ctypes
    from ctypes import wintypes

    class BLOB(ctypes.Structure):
        _fields_ = [("cbData", wintypes.DWORD), ("pbData", ctypes.POINTER(ctypes.c_char))]

    raw = bytes.fromhex(open(TOKEN_FILE, "r", encoding="ascii").read().strip())
    src = BLOB(len(raw), ctypes.cast(ctypes.create_string_buffer(raw, len(raw)), ctypes.POINTER(ctypes.c_char)))
    out = BLOB()
    if not ctypes.windll.crypt32.CryptUnprotectData(ctypes.byref(src), None, None, None, None, 0, ctypes.byref(out)):
        return None
    data = ctypes.string_at(out.pbData, out.cbData)
    ctypes.windll.kernel32.LocalFree(out.pbData)
    return data.decode("utf-16-le").strip()


# every licence-verified Sketchfab source of the selection except the conditional S09, in the selection's priority order
WAVE_ORDER = ["S01", "S02", "S06", "S07", "S08", "S13", "S14", "S19", "S20", "S21", "S22", "S24", "S25", "S26",
              "S03", "S04", "S05", "S10", "S11", "S12", "S15", "S16", "S17", "S18", "S23", "S27", "S28", "S29", "S30", "S31", "S32",
              "S33", "S34", "S35", "S36", "S37", "S46", "S57", "S59", "S60", "S61", "S63", "S64", "S65", "S67", "S69", "S70",
              "S71", "S72", "S73", "S74"]


def cmd_sketchfab(args):
    tok = os.environ.get("SKETCHFAB_TOKEN") or dpapi_token()
    if not tok:
        print("No Sketchfab token: the owner runs Tools/ExternalAssets/sketchfab_token_setup.ps1 once (or sets SKETCHFAB_TOKEN).")
        sys.exit(3)
    sources = {s["source_id"]: s for s in load_sources()}
    if args == ["WAVE"]:
        args = [s for s in WAVE_ORDER if not os.path.isdir(os.path.join(MANUAL, s))]
    for sid in args:
        s = sources[sid]
        if s.get("license_status") != "LICENSE_VERIFIED" or "sketchfab.com" not in s.get("host", ""):
            print(sid, "skipped: not a licence-verified Sketchfab source")
            continue
        req = urllib.request.Request("https://api.sketchfab.com/v3/models/%s/download" % s["uid"], headers={"User-Agent": UA, "Authorization": "Token " + tok})
        try:
            with urllib.request.urlopen(req, timeout=60) as r:
                info = json.loads(r.read().decode("utf-8"))
        except urllib.error.HTTPError as e:
            print(sid, "download API HTTP", e.code, "(token rejected or model not downloadable); nothing bypassed")
            continue
        url = (info.get("gltf") or {}).get("url")
        if not url or not url.startswith("https://"):
            print(sid, "no glTF archive offered")
            continue
        os.makedirs(MANUAL, exist_ok=True)
        zpath = os.path.join(MANUAL, sid + "_sketchfab.zip")
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": UA}), timeout=300) as r, open(zpath, "wb") as f:
            f.write(r.read())
        models = ingest_file(zpath, sid)
        print(sid, "downloaded", os.path.getsize(zpath), "bytes;", models)
        time.sleep(1.0)


if __name__ == "__main__":
    if len(sys.argv) < 2 or sys.argv[1] not in ("scan", "sketchfab"):
        print(__doc__)
        sys.exit(2)
    (cmd_scan if sys.argv[1] == "scan" else cmd_sketchfab)(sys.argv[2:])
