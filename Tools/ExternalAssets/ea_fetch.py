#!/usr/bin/env python3
"""External Assets First: reproducible downloader (stdlib only, no secrets, no scripts executed).

Cache lives OUTSIDE the repository: %LOCALAPPDATA%/SpaceCleaner/ExternalAssets/{raw,staging,previews}.
Every download records source URL, size and SHA-256 into <cache>/downloads.json. Archives are extracted safely
(no absolute paths, no '..', size cap). Only public, free, official endpoints are used:
  * Poly Haven  https://api.polyhaven.com  (CC0, unique User-Agent)
  * Kenney      https://kenney.nl/download-link/<id>  (the public "Continue without donating" flow, CC0)
  * NASA        raw.githubusercontent.com/nasa/NASA-3D-Resources
Nothing here bypasses a login, CAPTCHA or rate limit; sources that need them go to the owner's manual list.

usage: ea_fetch.py polyhaven-model <id> [res]   | polyhaven-texture <id> [res] | kenney <slug> | nasa <path-in-repo>
"""
import hashlib
import json
import os
import sys
import time
import urllib.parse
import urllib.request
import zipfile

UA = "SpaceCleanerAssetPipeline/1.0"
ROOT = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "SpaceCleaner", "ExternalAssets")
RAW, STAGING, PREVIEWS = (os.path.join(ROOT, d) for d in ("raw", "staging", "previews"))
LEDGER = os.path.join(ROOT, "downloads.json")
MAX_ZIP_UNPACKED = 1_500_000_000
ALLOWED_HOSTS = ("api.polyhaven.com", "dl.polyhaven.org", "kenney.nl", "raw.githubusercontent.com", "api.github.com",
                 "github.com", "media.githubusercontent.com")


def _mk():
    for d in (RAW, STAGING, PREVIEWS):
        os.makedirs(d, exist_ok=True)


def _get(url, binary=True):
    host = urllib.parse.urlparse(url).netloc
    if not any(host == h or host.endswith("." + h) for h in ALLOWED_HOSTS):
        raise RuntimeError("host not allowed: " + host)
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=120) as r:
        data = r.read()
        ctype = r.headers.get("Content-Type", "")
    time.sleep(0.4)  # polite, serial
    return (data, ctype) if binary else json.loads(data.decode("utf-8"))


def _ledger():
    if os.path.exists(LEDGER):
        with open(LEDGER, "r", encoding="utf-8") as f:
            return json.load(f)
    return {}


def _save(path, url, data, ctype, extra=None):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)
    led = _ledger()
    led[os.path.relpath(path, ROOT).replace("\\", "/")] = dict(
        url=url, sha256=hashlib.sha256(data).hexdigest(), size=len(data), mime=ctype,
        date=time.strftime("%Y-%m-%d"), **(extra or {}))
    with open(LEDGER, "w", encoding="utf-8") as f:
        json.dump(led, f, indent=1)
    return led[os.path.relpath(path, ROOT).replace("\\", "/")]


def safe_extract(zip_path, dest):
    total = 0
    with zipfile.ZipFile(zip_path) as z:
        for i in z.infolist():
            total += i.file_size
            n = i.filename.replace("\\", "/")
            if n.startswith("/") or ".." in n.split("/") or ":" in n:
                raise RuntimeError("unsafe zip entry: " + n)
        if total > MAX_ZIP_UNPACKED:
            raise RuntimeError("zip too large when unpacked: %d" % total)
        z.extractall(dest)
    return total


def polyhaven_model(aid, res="1k"):
    info = _get("https://api.polyhaven.com/info/" + aid, False)
    files = _get("https://api.polyhaven.com/files/" + aid, False)
    g = files["gltf"][res]["gltf"]
    out = os.path.join(RAW, "polyhaven", aid)
    metas = []
    main = _get(g["url"])
    metas.append(_save(os.path.join(out, os.path.basename(g["url"])), g["url"], main[0], main[1]))
    for rel, inc in g.get("include", {}).items():
        d = _get(inc["url"])
        metas.append(_save(os.path.join(out, rel.replace("/", os.sep)), inc["url"], d[0], d[1]))
    with open(os.path.join(out, "info.json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=1)
    return dict(id=aid, name=info.get("name"), authors=info.get("authors"), license="CC0 1.0",
                files=len(metas), bytes=sum(m["size"] for m in metas), path=out)


def polyhaven_texture(aid, res="2k"):
    info = _get("https://api.polyhaven.com/info/" + aid, False)
    files = _get("https://api.polyhaven.com/files/" + aid, False)
    out = os.path.join(RAW, "polyhaven", aid)
    got = []
    for key in ("Diffuse", "nor_gl", "Rough", "AO", "Metal", "arm"):
        if key in files and res in files[key]:
            fmt = "jpg" if "jpg" in files[key][res] else sorted(files[key][res])[0]
            u = files[key][res][fmt]["url"]
            d = _get(u)
            got.append(_save(os.path.join(out, os.path.basename(u)), u, d[0], d[1], dict(map=key)))
    with open(os.path.join(out, "info.json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=1)
    return dict(id=aid, name=info.get("name"), authors=info.get("authors"), license="CC0 1.0",
                maps=[g["url"].rsplit("/", 1)[-1] for g in got], bytes=sum(g["size"] for g in got), path=out)


def kenney(slug):
    hexid = ("assets/" + slug).encode("utf-8").hex()
    link = _get("https://kenney.nl/download-link/" + hexid, False)
    url = link["url"]
    data, ctype = _get(url)
    zp = os.path.join(RAW, "kenney", slug + ".zip")
    meta = _save(zp, url.split("?")[0], data, ctype)
    dest = os.path.join(STAGING, "kenney", slug)
    unpacked = safe_extract(zp, dest)
    return dict(slug=slug, license="CC0 1.0", zip_sha256=meta["sha256"], zip_bytes=meta["size"], unpacked=unpacked, path=dest)


def nasa(path):
    url = "https://raw.githubusercontent.com/nasa/NASA-3D-Resources/master/" + urllib.parse.quote(path)
    data, ctype = _get(url)
    p = os.path.join(RAW, "nasa", path.replace("/", os.sep))
    meta = _save(p, url, data, ctype)
    return dict(path=p, **{k: meta[k] for k in ("sha256", "size")})


def main(argv):
    _mk()
    if len(argv) < 3:
        print(__doc__)
        return 2
    cmd, arg = argv[1], argv[2]
    if cmd == "polyhaven-model":
        r = polyhaven_model(arg, *(argv[3:4] or ["1k"]))
    elif cmd == "polyhaven-texture":
        r = polyhaven_texture(arg, *(argv[3:4] or ["2k"]))
    elif cmd == "kenney":
        r = kenney(arg)
    elif cmd == "nasa":
        r = nasa(arg)
    else:
        print(__doc__)
        return 2
    print(json.dumps(r, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
