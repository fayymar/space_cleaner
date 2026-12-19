#!/usr/bin/env python3
"""Full pass D: download additional free Sketchfab models by uid through the official Download API with the owner's
saved token (Tools/ExternalAssets/sketchfab_token_setup.ps1). Only models that the public model API reports as
downloadable under CC Attribution or CC0 are fetched; nothing bypasses a login, CAPTCHA or rate limit.

Each model goes to %LOCALAPPDATA%/SpaceCleaner/ExternalAssets/raw/manual/<ID>/ (safe extraction via ea_ingest) with a
meta.json (name, author, licence, url, faces) used for the credits and the registry.

usage: ea_fetch_sketchfab.py <ID>=<uid> [<ID>=<uid> ...]      e.g.  D01=671ccfbf33ad422f85ba382af3238c47
"""
import json
import os
import sys
import time
import urllib.error
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ea_ingest  # noqa: E402  (token, MANUAL dir, safe extraction)

UA = "SpaceCleanerAssetPipeline/1.0"
ALLOWED = {"by", "cc0"}


def get_json(url, tok=None):
    h = {"User-Agent": UA}
    if tok:
        h["Authorization"] = "Token " + tok
    with urllib.request.urlopen(urllib.request.Request(url, headers=h), timeout=60) as r:
        return json.loads(r.read().decode("utf-8"))


def main(argv):
    if not argv:
        print(__doc__)
        return 2
    tok = os.environ.get("SKETCHFAB_TOKEN") or ea_ingest.dpapi_token()
    if not tok:
        print("No Sketchfab token saved (owner: sketchfab_token_setup.ps1)")
        return 3
    for pair in argv:
        sid, uid = pair.split("=", 1)
        m = get_json("https://api.sketchfab.com/v3/models/" + uid)
        lic = (m.get("license") or {}).get("slug")
        if not m.get("isDownloadable") or lic not in ALLOWED:
            print(sid, "skipped: downloadable=%s licence=%s" % (m.get("isDownloadable"), lic))
            continue
        dest = os.path.join(ea_ingest.MANUAL, sid)
        meta = dict(source_id=sid, uid=uid, name=m.get("name"), author=(m.get("user") or {}).get("username"),
                    author_display=(m.get("user") or {}).get("displayName"), licence_slug=lic,
                    licence=(m.get("license") or {}).get("label"), url=m.get("viewerUrl"), faces=m.get("faceCount"),
                    verts=m.get("vertexCount"), fetched_utc=time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()))
        if os.path.isdir(dest) and os.path.exists(os.path.join(dest, "meta.json")):
            print(sid, "already downloaded")
            continue
        try:
            info = get_json("https://api.sketchfab.com/v3/models/%s/download" % uid, tok)
        except urllib.error.HTTPError as e:
            print(sid, "download API HTTP", e.code, "- nothing bypassed")
            continue
        url = (info.get("gltf") or {}).get("url")
        if not url or not url.startswith("https://"):
            print(sid, "no glTF archive offered")
            continue
        os.makedirs(ea_ingest.MANUAL, exist_ok=True)
        zpath = os.path.join(ea_ingest.MANUAL, sid + "_sketchfab.zip")
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": UA}), timeout=300) as r, open(zpath, "wb") as f:
            f.write(r.read())
        models = ea_ingest.ingest_file(zpath, sid)
        os.makedirs(dest, exist_ok=True)
        with open(os.path.join(dest, "meta.json"), "w", encoding="utf-8") as f:
            json.dump(meta, f, ensure_ascii=False, indent=1)
        print(sid, meta["name"], "by", meta["author"], meta["licence"], os.path.getsize(zpath), "bytes", models)
        time.sleep(1.0)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
