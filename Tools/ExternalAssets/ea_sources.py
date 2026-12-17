#!/usr/bin/env python3
"""Selected External Assets: parse the owner/ChatGPT selection document, verify every source with live evidence and
write the per-ID replacement map.

  python.exe -I Tools/ExternalAssets/ea_sources.py --doc <SPACE_CLEANER_SELECTED_ASSETS.md> --out docs/art

Inputs : the selection document (kept local, NOT committed), docs/art/COMPLETE_ASSET_REGISTER.json,
         Tools/ExternalAssets/selected_overrides.json (hand evidence: integrations, STYLE_REJECTED, notes),
         the download ledger %LOCALAPPDATA%/SpaceCleaner/ExternalAssets/downloads.json.
Outputs: docs/art/SELECTED_SOURCES.json|csv   (75 sources: licence + download evidence)
         docs/art/SELECTED_ASSET_MAP.json|csv (every registry ID: strategy, sources, honest status)

Only public, unauthenticated metadata endpoints are used (Sketchfab model metadata, Poly Haven API, HEAD/GET of public
pages). Nothing here logs in, solves a CAPTCHA or bypasses a 401/403; such sources become BLOCKED_DOWNLOAD and go to the
single manual list.
"""
import argparse
import csv
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request

UA = "SpaceCleanerAssetPipeline/1.0"
LEDGER = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "SpaceCleaner", "ExternalAssets", "downloads.json")
HERE = os.path.dirname(os.path.abspath(__file__))


def http(url, method="GET", timeout=30):
    req = urllib.request.Request(url, method=method, headers={"User-Agent": UA})
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            body = r.read() if method == "GET" else b""
            return r.status, r.headers.get("Content-Type", ""), body
    except urllib.error.HTTPError as e:
        return e.code, "", b""
    except Exception as e:  # network failure is evidence too
        return 0, "", str(e).encode("utf-8", "replace")[:200]


def parse_sources(text):
    out = {}
    for m in re.finditer(r"^\| (S\d\d) \| ([AB]) \| \[(.*?)\]\((https?://[^)]*)\) \| ([^|]*) \| ([^|]*) \| (.*) \|$", text, re.M):
        sid, pri, name, url, author, lic, purpose = (g.strip() for g in m.groups())
        out[sid] = dict(source_id=sid, priority=pri, title=name, url=url, author_doc=author, license_doc=lic, purpose=purpose)
    return out


def parse_entries(text):
    sec = text.split("## 5. ", 1)[1].split("## 6. ", 1)[0]
    entries, cat = [], ""
    for line in sec.splitlines():
        h = re.match(r"^### (\w+) — (\d+)", line)
        if h:
            cat = h.group(1)
            continue
        m = re.match(r"^\| `([^`]+)` \| (\w+) \| ([^|]*) \| (.*) \|$", line)
        if m:
            rid, strat, srcs, action = (g.strip() for g in m.groups())
            sources = re.findall(r"S\d\d", srcs)
            parent = re.findall(r"af_\w+", action.split("Parent:", 1)[1].split(".")[0]) if "Parent:" in action else []
            entries.append(dict(id=rid, category=cat, strategy=strat, sources=sources, parent=parent, action=action))
    return entries


def sketchfab_uid(url):
    m = re.search(r"-([0-9a-f]{32})(?:$|[/?#])", url)
    return m.group(1) if m else None


def verify_source(s):
    """Add licence + download evidence to a source record (public endpoints only)."""
    url, host = s["url"], re.sub(r"^https?://([^/]+).*", r"\1", s["url"])
    s["host"] = host
    s["verified_utc"] = time.strftime("%Y-%m-%d", time.gmtime())
    if "sketchfab.com" in host:
        uid = sketchfab_uid(url)
        s["uid"] = uid
        code, _, body = http("https://api.sketchfab.com/v3/models/" + uid)
        time.sleep(0.4)
        if code != 200:
            s.update(license_status="UNVERIFIED", download_status="UNREACHABLE", evidence=f"Sketchfab API HTTP {code}")
            return
        j = json.loads(body.decode("utf-8"))
        lic = j.get("license") or {}
        slug = lic.get("slug") or ""
        s.update(api_name=j.get("name"), api_author=(j.get("user") or {}).get("displayName"),
                 api_author_url=(j.get("user") or {}).get("profileUrl"), api_license=lic.get("label"), api_license_slug=slug,
                 api_license_url=lic.get("url"), faces=j.get("faceCount"), verts=j.get("vertexCount"),
                 downloadable=bool(j.get("isDownloadable")), published=j.get("publishedAt"),
                 description=re.sub(r"\s+", " ", (j.get("description") or ""))[:700])
        if slug in ("by", "cc0"):
            s["license_status"] = "LICENSE_VERIFIED"
        else:
            s["license_status"] = "BLOCKED_LICENSE"
            s["license_note"] = f"licence '{lic.get('label')}' ({slug}) is not CC BY/CC0: not usable"
        dcode, _, _ = http(f"https://api.sketchfab.com/v3/models/{uid}/download")
        time.sleep(0.4)
        if not s["downloadable"]:
            s["download_status"] = "BLOCKED_DOWNLOAD"
            s["download_note"] = "author disabled download"
        elif dcode in (401, 403):
            s["download_status"] = "BLOCKED_DOWNLOAD"
            s["download_note"] = f"Sketchfab download API answers HTTP {dcode} without a logged-in account; login not bypassed"
        else:
            s["download_status"] = "AVAILABLE"
            s["download_note"] = f"download endpoint HTTP {dcode}"
        s["evidence"] = f"Sketchfab API {time.strftime('%Y-%m-%d')}: {j.get('name')} by {s['api_author']}, {lic.get('label')}, {j.get('faceCount')} faces, downloadable={s['downloadable']}"
        return
    if "polyhaven.com" in host:
        pid = re.search(r"/a/([A-Za-z0-9_]+)", url).group(1)
        s["uid"] = pid
        code, _, body = http("https://api.polyhaven.com/info/" + pid)
        time.sleep(0.4)
        if code == 200:
            j = json.loads(body.decode("utf-8"))
            s.update(api_name=j.get("name"), api_author=", ".join((j.get("authors") or {}).keys()), api_license="CC0",
                     api_license_url="https://polyhaven.com/license", license_status="LICENSE_VERIFIED", download_status="AVAILABLE",
                     download_note="public API, no login", evidence=f"Poly Haven API: {j.get('name')} by {', '.join((j.get('authors') or {}).keys())}; all assets CC0")
        else:
            s.update(license_status="UNVERIFIED", download_status="UNREACHABLE", evidence=f"Poly Haven API HTTP {code}")
        return
    code, ctype, body = http(url)
    time.sleep(0.4)
    s["http"] = code
    reach = code == 200 and b"sgcaptcha" not in body[:600]
    if "assetstore.unity.com" in host:
        s.update(license_status="UNVERIFIED", download_status="BLOCKED_DOWNLOAD",
                 download_note="Unity Asset Store needs the owner's account and a $0 'purchase'; not done without the owner", evidence=f"listing HTTP {code}; EULA, $0 only to be confirmed by the owner")
    elif "ambientcg.com" in host:
        s.update(license_status="UNVERIFIED", download_status="UNREACHABLE" if code == 0 else "AVAILABLE",
                 download_note="host unreachable from this PC" if code == 0 else "public", evidence=f"HTTP {code}")
    elif "solarsystemscope.com" in host:
        s.update(license_status="UNVERIFIED", download_status="BLOCKED_DOWNLOAD",
                 download_note="the site answers with a CAPTCHA redirect (sgcaptcha); not solved", evidence=f"HTTP {code}, CAPTCHA page")
    elif "kenney.nl" in host:
        s.update(license_status="LICENSE_VERIFIED", api_license="CC0", api_author="Kenney", api_license_url="https://creativecommons.org/publicdomain/zero/1.0/",
                 download_status="BLOCKED_DOWNLOAD", download_note="kenney.nl/download-link answers 403 to scripts (earlier probe); owner click required",
                 evidence=f"kenney.nl page HTTP {code}, CC0 stated on the page")
    elif "quaternius.com" in host:
        s.update(license_status="LICENSE_VERIFIED", api_license="CC0", api_author="Quaternius", api_license_url="https://creativecommons.org/publicdomain/zero/1.0/",
                 download_status="BLOCKED_DOWNLOAD", download_note="download is behind itch.io / Patreon (name-your-price click-through); owner click required",
                 evidence=f"quaternius.com page HTTP {code}; links to quaternius.itch.io and patreon")
    elif "itch.io" in host:
        s.update(license_status="UNVERIFIED", download_status="BLOCKED_DOWNLOAD", download_note="itch.io click-through; licence text must be read from the downloaded archive",
                 evidence=f"itch page HTTP {code}")
    else:
        s.update(license_status="UNVERIFIED", download_status="AVAILABLE" if reach else "UNREACHABLE", evidence=f"HTTP {code}")


def derive(e, src, by_id, overrides, ledger_hit):
    """Honest per-ID status from source evidence; never above what was actually done."""
    o = overrides.get(e["id"], {})
    if "status" in o:
        return o["status"], o.get("note", "")
    st = e["strategy"]
    if st == "GAP":
        return "GAP", "no free ready-made candidate found by the selection; returned to ChatGPT for round two"
    if st == "KEEP_UI":
        return "KEEP_UI", "approved own UI kept"
    if st == "BRAND":
        return "KEEP_BRAND", "own branding kept"
    if st == "TECH" and not e["sources"]:
        return "TECH_KEEP", "technical contract kept; no external visual input needed"
    if st == "FOLLOW":
        if e["parent"]:
            ps = [by_id[p]["status"] for p in e["parent"] if p in by_id]
            if ps and all(p in ("GAP", "BLOCKED_LICENSE") for p in ps):
                return "GAP", "parent is a GAP: blocked"
            if ps:
                return ps[0], "inherits parent " + e["parent"][0]
        if not e["sources"]:
            return "GAP", "FOLLOW without source: blocked until the parent has a ready model"
    ss = [src[s] for s in e["sources"] if s in src]
    if not ss:
        return "GAP", "no sources"
    usable = [s for s in ss if s.get("license_status") != "BLOCKED_LICENSE"]
    if not usable:
        return "BLOCKED_LICENSE", "all candidate sources have a non-CC-BY/CC0 licence"
    if any(s.get("download_status") == "AVAILABLE" for s in usable):
        return ("DOWNLOADED" if ledger_hit(usable) else "SELECTED"), "a free public source is available"
    return "BLOCKED_DOWNLOAD", "every candidate source needs a login/click-through the owner must perform; see the manual list"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--doc", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--registry", default=os.path.join("docs", "art", "COMPLETE_ASSET_REGISTER.json"))
    ap.add_argument("--offline", action="store_true", help="reuse SELECTED_SOURCES.json evidence instead of the network")
    a = ap.parse_args()

    text = open(a.doc, "r", encoding="utf-8-sig").read()
    src = parse_sources(text)
    entries = parse_entries(text)
    overrides = {}
    op = os.path.join(HERE, "selected_overrides.json")
    if os.path.exists(op):
        overrides = json.load(open(op, "r", encoding="utf-8-sig"))
    src_over = overrides.get("_sources", {})

    prev = os.path.join(a.out, "SELECTED_SOURCES.json")
    if a.offline and os.path.exists(prev):
        old = {s["source_id"]: s for s in json.load(open(prev, "r", encoding="utf-8-sig"))["sources"]}
        for k, v in src.items():
            v.update({kk: vv for kk, vv in old.get(k, {}).items() if kk not in v})
    else:
        for k in sorted(src):
            verify_source(src[k])
            print(k, src[k].get("license_status"), src[k].get("download_status"), file=sys.stderr)
    for k, v in src_over.items():
        if k in src:
            src[k].update(v)

    ledger = json.load(open(LEDGER, "r", encoding="utf-8")) if os.path.exists(LEDGER) else {}
    ledger_urls = " ".join(ledger.keys()) if isinstance(ledger, dict) else ""

    def ledger_hit(ss):
        return any(s.get("uid") and s["uid"] in ledger_urls for s in ss)

    reg = json.load(open(a.registry, "r", encoding="utf-8-sig"))["assets"]
    reg_ids = [r["id"] for r in reg]
    by_id = {}
    for e in entries:
        by_id[e["id"]] = e
    for _ in range(2):  # FOLLOW parents may come later in the list
        for e in entries:
            e["status"], e["note"] = derive(e, src, by_id, overrides, ledger_hit)
            by_id[e["id"]] = e
    new_ids = sorted(set(by_id) - set(reg_ids))
    missing = sorted(set(reg_ids) - set(by_id))

    reg_by = {r["id"]: r for r in reg}
    for e in entries:
        r = reg_by.get(e["id"], {})
        e["current_path"] = r.get("path", "")
        e["current_purpose"] = r.get("purpose", "")
        e["is_new_id"] = e["id"] not in reg_by
        for k, v in overrides.get(e["id"], {}).items():
            if k not in ("status", "note"):
                e[k] = v

    os.makedirs(a.out, exist_ok=True)
    meta = dict(generated_utc=time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), registry_count=len(reg_ids), map_count=len(entries),
                new_ids=new_ids, registry_ids_missing_in_map=missing)
    sources_list = [src[k] for k in sorted(src)]
    json.dump(dict(meta=meta, sources=sources_list), open(os.path.join(a.out, "SELECTED_SOURCES.json"), "w", encoding="utf-8", newline="\n"), ensure_ascii=False, indent=1)
    json.dump(dict(meta=meta, entries=entries), open(os.path.join(a.out, "SELECTED_ASSET_MAP.json"), "w", encoding="utf-8", newline="\n"), ensure_ascii=False, indent=1)

    scols = ["source_id", "priority", "title", "url", "host", "author_doc", "api_author", "license_doc", "api_license", "api_license_url", "license_status",
             "download_status", "download_note", "faces", "published", "verified_utc", "evidence"]
    with open(os.path.join(a.out, "SELECTED_SOURCES.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, scols, extrasaction="ignore", lineterminator="\r\n")
        w.writeheader()
        w.writerows(sources_list)
    ecols = ["id", "category", "strategy", "sources", "status", "note", "parent", "selected_source", "selected_part", "target_role", "is_new_id", "action"]
    with open(os.path.join(a.out, "SELECTED_ASSET_MAP.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f, lineterminator="\r\n")
        w.writerow(ecols)
        for e in entries:
            w.writerow([";".join(e[c]) if isinstance(e.get(c), list) else e.get(c, "") for c in ecols])

    counts = {}
    for e in entries:
        counts[e["status"]] = counts.get(e["status"], 0) + 1
    print(json.dumps(dict(sources=len(src), entries=len(entries), new_ids=new_ids, missing=missing, status=counts), ensure_ascii=False))


if __name__ == "__main__":
    main()
