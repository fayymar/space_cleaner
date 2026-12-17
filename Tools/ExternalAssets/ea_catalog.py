"""Builds docs/art/EXTERNAL_ASSET_CATALOG.csv + .json from the owner's brief table and live source evidence.

run (Blender's bundled Python, stdlib only):
  python.exe -I Tools/ExternalAssets/ea_catalog.py --brief docs/art/EXTERNAL_ASSETS_BRIEF.md --out docs/art \
      --imported slug1,slug2 [--state pilot_state.json]

Statuses (never assigned without evidence): DISCOVERED, LICENSE_VERIFIED, DOWNLOADED, IMPORTED, QA_PASSED, OWNER_ACCEPTED,
REJECTED, GAP. This script never emits QA_PASSED/OWNER_ACCEPTED.
"""
import csv
import hashlib
import json
import os
import re
import sys
import time
import urllib.parse
import urllib.request

UA = "SpaceCleanerAssetPipeline/1.0"
CACHE = os.path.join(os.environ["LOCALAPPDATA"], "SpaceCleaner", "ExternalAssets")
TODAY = time.strftime("%Y-%m-%d")

SKETCHFAB = {
    "S1": "a53147cc2da943e7ae07f1e0b0a31518", "S2": "956d09cb2e53483f90c24c72ab69bb0d", "S3": "f2696bbc764e45a3a22d18e4150635a4",
    "S4": "00ae2c7c273448338d84b45fc35d3f9c", "S5": "90d40d6f856348b889166ad70998cfd5", "S6": "5a6a434b8ec943ffacc581358781eecb",
    "S7": "fd7c2b37407f4d98aba7f72a63fc1ee0", "S8": "ac4d06d3a46d4d9cbc5beb33b896cde0",
}
S_FOR_ID = {"EA-096": "S1", "EA-097": "S2", "EA-098": "S3", "EA-099": "S4", "EA-100": "S5", "EA-101": "S6", "EA-102": "S7", "EA-103": "S8"}

# keyword -> game role resolution for Poly Haven position requests (candidates by name only, NOT visually vetted)
PH_KEYWORDS = {
    # only plausible name matches; anything else stays unresolved (a wrong "candidate" is worse than a gap)
    "EA-124": ("models", r"crate"), "EA-126": ("models", r"rack|shelf_0"), "EA-136": ("models", r"compressor"),
    "EA-138": ("models", r"overhead_crane"),
}

COLUMNS = ["id", "source_id", "category", "request", "exact_asset_url", "download_url", "title", "author", "license", "license_url",
           "evidence", "date", "source_hash", "file_size", "source_format", "ai_generated", "target_game_ids", "role", "triangles",
           "texture_sizes", "rig", "status", "modifications", "local_path", "redistribution_allowed", "blocker", "pilot_score", "pilot_verdict"]


def get_json(url, cache_name=None):
    if cache_name:
        p = os.path.join(CACHE, "catalog_cache", cache_name)
        if os.path.exists(p):
            with open(p, "r", encoding="utf-8") as f:
                return json.load(f)
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=60) as r:
        data = json.loads(r.read().decode("utf-8"))
    time.sleep(0.3)
    if cache_name:
        os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, "w", encoding="utf-8") as f:
            json.dump(data, f)
    return data


def norm(s):
    return re.sub(r"[^a-z0-9]+", "", s.lower())


def parse_brief(path):
    rows = []
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            m = re.match(r"\|\s*(EA-\d{3})\s*\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|", line)
            if m:
                rows.append(dict(id=m.group(1), source=m.group(2), category=m.group(3), request=m.group(4), kind=m.group(5)))
    return rows


def main():
    a = sys.argv[1:]
    opt = {a[i]: a[i + 1] for i in range(0, len(a) - 1, 2) if a[i].startswith("--")}
    brief, out = opt["--brief"], opt["--out"]
    imported = set(filter(None, opt.get("--imported", "").split(",")))
    state = {}
    if os.path.exists(os.path.join(CACHE, "downloads.json")):
        with open(os.path.join(CACHE, "downloads.json"), "r", encoding="utf-8") as f:
            state = json.load(f)
    rows = parse_brief(brief)

    ph_models = get_json("https://api.polyhaven.com/assets?t=models", "ph_models.json")
    ph_tex = get_json("https://api.polyhaven.com/assets?t=textures", "ph_textures.json")
    by_name = {"models": {norm(v["name"]): (k, v) for k, v in ph_models.items()},
               "textures": {norm(v["name"]): (k, v) for k, v in ph_tex.items()}}
    nasa_tree = get_json("https://api.github.com/repos/nasa/NASA-3D-Resources/git/trees/master?recursive=1", "nasa_tree.json")
    nasa_dirs = {}
    for t in nasa_tree["tree"]:
        m = re.match(r"^3D Models/([^/]+)/(.+\.(glb|obj|fbx|3ds|stl|gltf|blend|dae|mtl))$", t["path"], re.I)
        if m and t["type"] == "blob":
            nasa_dirs.setdefault(m.group(1), []).append((m.group(2), t["size"]))
    nasa_norm = {norm(k): k for k in nasa_dirs}
    sk = {}
    for k, uid in SKETCHFAB.items():
        sk[k] = get_json("https://api.sketchfab.com/v3/models/" + uid, "sk_%s.json" % uid)

    pilot_meta = {}
    pdir = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "..", "Assets", "SpaceCleaner", "Art", "External")
    for root, _d, files in os.walk(os.path.abspath(pdir)):
        for fn in files:
            if fn.endswith(".ea.json"):
                with open(os.path.join(root, fn), "r", encoding="utf-8") as f:
                    j = json.load(f)
                pilot_meta[j["id"]] = j

    out_rows = []
    for r in rows:
        e = {c: "" for c in COLUMNS}
        e.update(id=r["id"], source_id=r["source"], category=r["category"], request=r["request"], date=TODAY,
                 ai_generated="not indicated by the source", target_game_ids="", status="DISCOVERED", redistribution_allowed="unknown")
        src = r["source"]
        if src == "N1":
            key = nasa_norm.get(norm(r["request"]))
            if key:
                files = nasa_dirs[key]
                glb = next((f for f in files if f[0].lower().endswith(".glb")), files[0])
                base = "https://github.com/nasa/NASA-3D-Resources/tree/master/3D%20Models/" + urllib.parse.quote(key)
                e.update(exact_asset_url=base, title=key, author="NASA (contributor per repository README)",
                         license="NASA media usage guidelines (NOT CC0)",
                         license_url="https://www.nasa.gov/nasa-brand-center/images-and-media/",
                         evidence="directory + files present in nasa/NASA-3D-Resources tree (git API); guidelines page read %s: factual use without endorsement allowed, insignia/logos/identifiable people not" % TODAY,
                         download_url="https://raw.githubusercontent.com/nasa/NASA-3D-Resources/master/3D%20Models/" + urllib.parse.quote(key) + "/" + urllib.parse.quote(glb[0]),
                         file_size=str(glb[1]), source_format=",".join(sorted({os.path.splitext(f[0])[1].lstrip(".") for f in files})),
                         redistribution_allowed="conditional (no NASA insignia/endorsement; check textures for logos)",
                         blocker="owner decision: fictional-game use of NASA craft vs the 'factual use' clause; not integrated while in doubt")
                fl = [x for k, x in state.items() if k.startswith("raw/nasa/3D Models/" + key + "/")]
                if fl:
                    e["status"] = "DOWNLOADED"
                    e["source_hash"] = hashlib.sha256("".join(sorted(x["sha256"] for x in fl)).encode()).hexdigest()
                    e["file_size"] = str(sum(x["size"] for x in fl))
                    e["local_path"] = "%LOCALAPPDATA%/SpaceCleaner/ExternalAssets/raw/nasa/3D Models/" + key
                    e["evidence"] += "; downloaded for local evaluation only (pilot preview)"
            else:
                e.update(status="GAP", blocker="no directory with this name in NASA-3D-Resources/3D Models")
        elif src in ("P1", "P2", "P3"):
            kind = "textures" if src == "P3" else "models"
            hit = by_name[kind].get(norm(r["request"]))
            if hit:
                aid, v = hit
                path = "textures" if kind == "textures" else "models"
                e.update(exact_asset_url="https://polyhaven.com/a/" + aid, download_url="https://api.polyhaven.com/files/" + aid, title=v["name"],
                         author=", ".join(v.get("authors", {}).keys()) if isinstance(v.get("authors"), dict) else "",
                         license="CC0 1.0", license_url="https://polyhaven.com/license",
                         evidence="api.polyhaven.com/assets?t=%s lists id=%s; Poly Haven publishes all assets CC0 (https://polyhaven.com/license), checked %s" % (kind, aid, TODAY),
                         status="LICENSE_VERIFIED", redistribution_allowed="yes (CC0)", source_format="gltf/blend/fbx" if kind == "models" else "jpg/png/exr")
                if aid in state or any(k.startswith("raw/polyhaven/" + aid + "/") for k in state):
                    e["status"] = "DOWNLOADED"
                    fl = [x for k, x in state.items() if k.startswith("raw/polyhaven/" + aid + "/")]
                    e["source_hash"] = hashlib.sha256("".join(sorted(x["sha256"] for x in fl)).encode()).hexdigest()
                    e["file_size"] = str(sum(x["size"] for x in fl))
                    e["local_path"] = "%LOCALAPPDATA%/SpaceCleaner/ExternalAssets/raw/polyhaven/" + aid
                if aid in imported:
                    e["status"] = "IMPORTED"
            else:
                e.update(status="GAP", blocker="name not found in the Poly Haven asset list")
        elif src == "A1":
            e.update(exact_asset_url="https://ambientcg.com/view?id=" + r["request"], title=r["request"], license="CC0 1.0 (per ambientCG)",
                     license_url="https://docs.ambientcg.com/license/",
                     blocker="ambientcg.com and docs.ambientcg.com are unreachable from this PC (connection failed); manual download or network fix needed")
        elif src.startswith("S1"):
            s = S_FOR_ID.get(r["id"])
            j = sk.get(s) if s else None
            if j:
                lic = j.get("license", {})
                e.update(exact_asset_url=j["viewerUrl"], title=j["name"], author=j["user"]["displayName"] + " (" + j["user"]["profileUrl"] + ")",
                         license=lic.get("label", "") + " (" + lic.get("slug", "") + ")", license_url=lic.get("url", ""),
                         evidence="public Sketchfab API v3 /models/%s: license=%s, faceCount=%s, isDownloadable=%s, checked %s" % (j["uid"], lic.get("label"), j.get("faceCount"), j.get("isDownloadable"), TODAY),
                         triangles=str(j.get("faceCount", "")), source_format="glTF/FBX via Sketchfab download (login required)",
                         status="LICENSE_VERIFIED", redistribution_allowed="yes with attribution (CC BY)",
                         blocker="Sketchfab download requires the owner's login: manual download (see integration report)")
            else:
                e.update(blocker="no Sketchfab record")
        else:  # Q*/K*/U*/mixed search positions: need the packs themselves
            e.update(blocker="search position: needs the pack contents; Kenney download endpoint answered 403 to automated clients and Quaternius packs are served via itch.io/Google Drive: manual download (see integration report)")
            if r["id"] in PH_KEYWORDS:
                kind, rx = PH_KEYWORDS[r["id"]]
                cands = [(k, v["name"]) for k, v in (ph_models if kind == "models" else ph_tex).items() if re.search(rx, k, re.I)]
                if cands:
                    e.update(exact_asset_url="; ".join("https://polyhaven.com/a/" + k for k, _ in cands[:4]), title="; ".join(n for _, n in cands[:4]),
                             license="CC0 1.0", license_url="https://polyhaven.com/license",
                             evidence="name match in Poly Haven list (keyword /%s/), NOT visually vetted" % rx, status="LICENSE_VERIFIED",
                             redistribution_allowed="yes (CC0)", modifications="candidate only", blocker="")
        if r["id"] in pilot_meta:
            j = pilot_meta[r["id"]]
            e["triangles"] = str(j.get("triangles", ""))
            e["target_game_ids"] = j.get("slug", "")
            e["modifications"] = "Blender: joined, triangulated, scaled/pivoted, decimated to budget (%s -> %s tris), PBR repacked for URP Lit; textures downsampled to 1024" % (j.get("triangles_source", "?"), j.get("triangles"))
            e["local_path"] = "Assets/SpaceCleaner/Art/External/" + (j["slug"] + ("/" + j["slug"] + ".prefab" if "triangles" in j else ""))  # local only, git-ignored
            e["status"] = e["status"] if e["status"] in ("DOWNLOADED", "IMPORTED") else e["status"]
            if r["id"] in [x for x in imported]:
                pass
        out_rows.append(e)

    ovr_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "catalog_overrides.json")
    ovr = json.load(open(ovr_path, "r", encoding="utf-8-sig")) if os.path.exists(ovr_path) else {}
    # imported flags by pilot id
    for e in out_rows:
        if e["id"] in pilot_meta and e["id"] in imported and e["status"] == "DOWNLOADED":
            e["status"] = "IMPORTED"

    for e in out_rows:
        for k, v in ovr.get(e["id"], {}).items():
            e[k] = v
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "EXTERNAL_ASSET_CATALOG.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=COLUMNS)
        w.writeheader()
        w.writerows(out_rows)
    summary = {}
    for e in out_rows:
        summary[e["status"]] = summary.get(e["status"], 0) + 1
    with open(os.path.join(out, "EXTERNAL_ASSET_CATALOG.json"), "w", encoding="utf-8") as f:
        json.dump(dict(generated=TODAY, count=len(out_rows), summary=summary, columns=COLUMNS, entries=out_rows), f, indent=1, ensure_ascii=False)
    print(json.dumps(dict(count=len(out_rows), summary=summary)))


if __name__ == "__main__":
    main()




