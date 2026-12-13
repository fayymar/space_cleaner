"""
SPACE CLEANER ASSET FACTORY - entry point (run inside Blender, headless):

  blender -b --factory-startup --python Tools/AssetFactory/generate_all.py -- [options]

Options:
  --only A,B        build only these families (names or prefixes, e.g. Debris_Bolt or Debris_)
  --list            print the families and exit
  --no-render       skip preview renders
  --textures        rebuild the material atlas (automatic when it is missing)
  --seed N          global seed offset (default 0 = the committed assets)
  --no-hero         export hero families with the shared atlas (fast iteration on geometry)
  --hero-max N      cap hero texture sizes at N px (quick look-dev bakes; do not commit those)

Outputs (all deterministic for a given seed):
  Assets/SpaceCleaner/Art/Textures/SC_Atlas_*.png      shared PBR atlas
  Assets/SpaceCleaner/Art/Textures/Hero/*.png          unique baked texture sets of hero families (core/registry.HERO)
  Assets/SpaceCleaner/Art/Textures/Detail/*.png        tiling URP detail maps
  Assets/SpaceCleaner/Art/Models/<Category>/<Name>.fbx LOD0..2 of every variant
  Assets/SpaceCleaner/Art/art_manifest.json            what was built (sizes, triangles, checks)
  docs/art/renders/<Name>.jpg                          preview renders (review images, not game screenshots)

Unity never needs Blender: the FBX/PNG outputs are committed and imported by
Assets/SpaceCleaner/Scripts/Editor/Art/ArtImportSettings.cs and ArtLibraryBuilder.cs.
"""
import json
import os
import sys
import time
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy  # noqa: E402

from core import geo, registry  # noqa: E402
from export import fbx  # noqa: E402
from rendering import preview  # noqa: E402
from textures import build_atlas, detail, hero_bake  # noqa: E402
from validation import checks  # noqa: E402

import generators  # noqa: E402,F401  (registers all families)

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ART = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art")
TEX = os.path.join(ART, "Textures")
MODELS = os.path.join(ART, "Models")
HERO_TEX = os.path.join(TEX, "Hero")
DETAIL_TEX = os.path.join(TEX, "Detail")
RENDERS = os.path.join(ROOT, "docs", "art", "renders")
MANIFEST = os.path.join(ART, "art_manifest.json")


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {"only": None, "render": True, "textures": False, "seed": 0, "list": False, "hero": True, "hero_max": None}
    i = 0
    while i < len(argv):
        a = argv[i]
        if a == "--only":
            opts["only"] = argv[i + 1].split(","); i += 1
        elif a == "--no-render":
            opts["render"] = False
        elif a == "--textures":
            opts["textures"] = True
        elif a == "--seed":
            opts["seed"] = int(argv[i + 1]); i += 1
        elif a == "--no-hero":
            opts["hero"] = False
        elif a == "--hero-max":
            opts["hero_max"] = int(argv[i + 1]); i += 1
        elif a == "--list":
            opts["list"] = True
        i += 1
    return opts


def selected(name, only):
    return only is None or any(name == o or (o.endswith("_") and name.startswith(o)) or name.startswith(o) for o in only)


def build_family(fam, seed_offset, render, hero_size=None):
    geo.reset_scene()
    name = fam["name"]
    report = {"name": name, "category": fam["category"], "role": fam["role"], "variants": [], "notes": fam["notes"]}
    exported = []
    lod0s = []
    for v in range(fam["variants"]):
        seed = (hash_name(name) + v * 7919 + seed_offset) & 0x7FFFFFFF
        ob = fam["build"](v, seed)
        if fam["pivot"]:
            geo.center_and_fit(ob, fam["max_dim"], fam["pivot"])
        vname = "%s_V%d" % (name, v)
        hero = None
        if hero_size:
            def hero(o, v=v):
                info = hero_bake.bake_variant(o, name, v, fam["variants"], hero_size, HERO_TEX, TEX)
                report.setdefault("hero", []).append(info)
                return fbx.hero_slot_name(name, v)
        chain = fbx.finish_model(ob, vname, fam["lods"], hero=hero)
        res = [checks.check(o, fam["budget"] if i == 0 else None) for i, o in enumerate(chain)]
        report["variants"].append({"name": vname, "lods": res})
        exported += chain
        lod0s.append(chain[0])
    errors = [e for v in report["variants"] for l in v["lods"] for e in l["errors"]]
    path = os.path.join(MODELS, fam["category"], name + ".fbx")
    fbx.export(exported, path)
    report["fbx"] = os.path.relpath(path, ROOT).replace("\\", "/")
    if render:
        for o in exported:
            o.hide_render = o not in lod0s
        out = os.path.join(RENDERS, name + ".jpg")
        os.makedirs(RENDERS, exist_ok=True)
        res = fam["render_res"]
        scale = min(1.0, 1920.0 / (res[0] * len(fam["views"])))
        res = (int(res[0] * scale) // 2 * 2, int(res[1] * scale) // 2 * 2)
        preview.render_sheet(lod0s, out, TEX, views=fam["views"], res=res)
        report["preview"] = os.path.relpath(out, ROOT).replace("\\", "/")
        if hero_size:  # large single view of variant 0 to judge the baked materials
            for o in exported:
                o.hide_render = o is not lod0s[0]
            big = os.path.join(RENDERS, name + "_Hero.jpg")
            preview.render_objects([lod0s[0]], big, TEX, views=fam["views"][:1], res=(1600, 1200), samples=64)
            report["preview_hero"] = os.path.relpath(big, ROOT).replace("\\", "/")
    report["errors"] = errors
    return report


def hash_name(s):
    h = 2166136261
    for ch in s.encode():
        h = ((h ^ ch) * 16777619) & 0xFFFFFFFF
    return h


def main():
    opts = parse_args()
    if opts["list"]:
        for n, f in registry.FAMILIES.items():
            print("%-28s %-12s %-16s variants=%d" % (n, f["category"], f["role"], f["variants"]))
        return 0
    if opts["textures"] or not os.path.exists(os.path.join(TEX, "SC_Atlas_BaseColor.png")):
        build_atlas.build(TEX)
        detail.build(DETAIL_TEX)
    built = {}
    failed = []
    t0 = time.time()
    for name, fam in registry.FAMILIES.items():
        if not selected(name, opts["only"]):
            continue
        t = time.time()
        try:
            hs = registry.HERO.get(name) if opts["hero"] else None
            if hs and opts["hero_max"]:
                hs = min(hs, opts["hero_max"])
            rep = build_family(fam, opts["seed"], opts["render"], hs)
            built[name] = rep
            lod0 = [v["lods"][0] for v in rep["variants"]]
            print("FAMILY %-26s ok  variants=%d tris(LOD0)=%s  %.1fs %s" % (
                name, len(lod0), "/".join(str(l["tris"]) for l in lod0), time.time() - t,
                ("ERRORS: " + "; ".join(rep["errors"])) if rep["errors"] else ""))
            for v in rep["variants"]:
                for w in v["lods"][0]["warnings"]:
                    print("   warn %s: %s" % (v["name"], w))
            if rep["errors"]:
                failed.append(name)
        except Exception:
            traceback.print_exc()
            print("FAMILY %-26s FAILED" % name)
            failed.append(name)
    # Merge into the manifest as it is on disk NOW (a partial --only run, or another run that finished meanwhile,
    # must not drop the other families' entries).
    manifest = {"families": {}}
    if os.path.exists(MANIFEST):
        with open(MANIFEST) as f:
            manifest = json.load(f)
    manifest.setdefault("families", {}).update(built)
    manifest["generator"] = {"blender": bpy.app.version_string, "atlas": "SC_Atlas 2048 / 8x8"}
    with open(MANIFEST, "w") as f:
        json.dump(manifest, f, indent=1, sort_keys=True)
    # Simple line format for the Unity ArtLibraryBuilder (no JSON dictionaries in JsonUtility).
    with open(os.path.join(ART, "art_roles.txt"), "w") as f:
        f.write("# family|role|fbx  (generated by Tools/AssetFactory/generate_all.py)\n")
        for name in sorted(manifest["families"]):
            rep = manifest["families"][name]
            f.write("%s|%s|%s\n" % (name, rep["role"], rep.get("fbx", "")))
    print("DONE in %.0fs, failed: %s" % (time.time() - t0, ", ".join(failed) or "none"))
    return 1 if failed else 0


if __name__ == "__main__":
    code = main()
    sys.stdout.flush()
    if code:
        sys.exit(code)
