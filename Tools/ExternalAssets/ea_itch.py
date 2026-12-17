#!/usr/bin/env python3
"""Free (no-minimum, "Name your own price") itch.io downloads through itch.io's own anonymous route
("No thanks, just take me to the downloads"): page -> /download_url (CSRF from the page) -> download page -> /file/<upload>.
Only uploads that the page offers WITHOUT a price requirement are fetched (e.g. "[Standard].zip"); paid tiers are never touched.
No login, no payment, nothing bypassed. Files land in <cache>/raw/manual/<Sxx>/ through ea_ingest (safe extraction, ledger).

  python.exe -I Tools/ExternalAssets/ea_itch.py <Sxx> <https://author.itch.io/project> [--only "Standard"]
"""
import http.cookiejar
import json
import os
import re
import sys
import time
import urllib.parse
import urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ea_ingest as I  # noqa: E402

UA = "SpaceCleanerAssetPipeline/1.0"


def opener():
    cj = http.cookiejar.CookieJar()
    op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(cj))
    op.addheaders = [("User-Agent", UA)]
    return op


def post(op, url, data, referer):
    req = urllib.request.Request(url, data=urllib.parse.urlencode(data).encode(), headers={"Referer": referer, "X-Requested-With": "XMLHttpRequest"})
    with op.open(req, timeout=60) as r:
        return json.loads(r.read().decode("utf-8"))


def free_uploads(html):
    """(upload_id, name) of uploads with no 'if you pay' requirement."""
    out = []
    for block in html.split('<div class="upload">')[1:]:
        idm = re.search(r'data-upload_id="(\d+)"', block)
        nm = re.search(r'class="name"[^>]*>([^<]+)<', block)
        if idm and nm and "if you pay" not in block:
            out.append((idm.group(1), nm.group(1).strip()))
    return out


def main():
    sid, page = sys.argv[1], sys.argv[2].rstrip("/")
    only = sys.argv[sys.argv.index("--only") + 1] if "--only" in sys.argv else None
    op = opener()
    html = op.open(page, timeout=60).read().decode("utf-8", "replace")
    csrf = re.search(r'name="csrf_token" value="([^"]+)"', html).group(1)
    j = post(op, page + "/download_url", {"csrf_token": csrf}, page)
    dl_page = j.get("url")
    if not dl_page:
        print(json.dumps({"source": sid, "error": "no download page offered", "answer": j}))
        sys.exit(4)
    dhtml = op.open(dl_page, timeout=60).read().decode("utf-8", "replace")
    csrf2 = re.search(r'name="csrf_token" value="([^"]+)"', dhtml)
    csrf2 = csrf2.group(1) if csrf2 else csrf
    key = re.search(r"/download/([A-Za-z0-9_-]+)", dl_page).group(1)
    ups = free_uploads(dhtml)
    if only:
        ups = [u for u in ups if only.lower() in u[1].lower()]
    got = []
    for uid, name in ups:
        f = post(op, "%s/file/%s?source=game_download&key=%s" % (page, uid, key), {"csrf_token": csrf2}, dl_page)
        url = f.get("url")
        if not url or not url.startswith("https://"):
            print(sid, name, "no file url")
            continue
        os.makedirs(I.MANUAL, exist_ok=True)
        dst = os.path.join(os.path.dirname(I.MANUAL), "itch", sid + "_" + re.sub(r"[^A-Za-z0-9._\[\]-]+", "_", name))
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": UA}), timeout=900) as r, open(dst, "wb") as out:
            while True:
                chunk = r.read(1 << 20)
                if not chunk:
                    break
                out.write(chunk)
        models = I.ingest_file(dst, sid)
        got.append(dict(file=name, bytes=os.path.getsize(dst), models=len(models or [])))
        time.sleep(1.0)
    print(json.dumps(dict(source=sid, page=page, free_uploads=[u[1] for u in ups], downloaded=got), ensure_ascii=False))


if __name__ == "__main__":
    main()
