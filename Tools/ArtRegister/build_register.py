"""Builds docs/art/COMPLETE_ASSET_REGISTER.{json,md} from the project itself (read-only on Assets/).

Every visual element of M0-M26 gets one row: what exists (Asset Factory FBX, textures, materials, shaders, UI and the
Reference Kit blockouts) is scanned from disk; what the master plan needs but does not exist yet is listed from the
PLANNED table below. Art statuses are never raised above EXISTING / PLACEHOLDER / NEEDS_REVIEW by this script:
CONCEPT_APPROVED, PRODUCTION_READY, INTEGRATED and OWNER_ACCEPTED are set by hand after the owner's decision
(docs/art/ASSET_APPROVAL_STATUS.md), and the script keeps them (it merges with the previous JSON by id).

Usage: python -I Tools/ArtRegister/build_register.py   (from the repository root)
"""
import json
import os
import re
import struct
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
ART = os.path.join(ROOT, "Assets", "SpaceCleaner", "Art")
KIT = os.path.join(ROOT, "Assets", "SpaceCleanerReferenceKit")
OUT_JSON = os.path.join(ROOT, "docs", "art", "COMPLETE_ASSET_REGISTER.json")
OUT_MD = os.path.join(ROOT, "docs", "art", "COMPLETE_ASSET_REGISTER.md")
KIT_MANIFEST = os.path.join(ROOT, "docs", "art", "refkit_asset_manifest.json")

MANUAL_STATUSES = {"CONCEPT_APPROVED", "PRODUCTION_READY", "INTEGRATED", "OWNER_ACCEPTED"}

# Asset Factory folder -> (category, purpose, animations, colliders)
MODEL_FOLDERS = {
    "Components": ("research_components", "Research component (scanner cache find)", "none", "runtime sphere trigger"),
    "Debris": ("debris_base", "Debris family base mesh", "none", "runtime convex/sphere by size"),
    "DebrisVariants": ("debris_variants", "Debris family variant", "none", "runtime convex/sphere by size"),
    "Decor": ("environment", "Space environment decor", "none", "none (decor)"),
    "Drones": ("drones", "Automation drone", "code-driven (hover, rotors)", "none (logical)"),
    "Equipment": ("industrial_automation", "Deployable equipment", "code-driven", "trigger for interaction"),
    "Rigged": ("hands_suit", "First-person EVA glove (rigged)", "finger poses via EvaHandRig", "none"),
    "Stations": ("stations", "Processing station", "code-driven ring spin", "interaction trigger"),
    "Tools": ("tools", "Hand tool / suit gear", "code-driven view-model motion", "none (view model)"),
    "Vessels": ("capsule_ship", "Capsule / mother-ship part", "hatch, seat, console (code)", "mesh colliders built by scene generator"),
    "Wrecks": ("large_wrecks", "Large wreck (cut into parts)", "none", "compound colliders per part"),
}

# The master plan's visual needs that have no production asset yet (status PLACEHOLDER: code stand-in or kit blockout).
PLANNED = [
    ("pda_wrist_device", "pda", "M16 wrist PDA device on the left glove", "Gear_HandLeft wrist screen (code canvas)"),
    ("pda_holo_panel", "hud_menus_pda", "M16 holographic PDA panel", "IMGUI panel (UiTheme.HoloPanel)"),
    ("pda_icons_equipment", "icons", "M16 catalogue icons per upgrade/module", "none (text rows)"),
    ("capsule_stage_1", "capsule_ship", "M19 capsule stage I hull", "Capsule_Exterior.fbx (current)"),
    ("capsule_stage_2", "capsule_ship", "M19 capsule stage II hull", "Reference Kit capsule_stage_02 (blockout)"),
    ("capsule_stage_3", "capsule_ship", "M19 capsule stage III hull", "Reference Kit capsule_stage_03 (blockout)"),
    ("capsule_stage_4", "capsule_ship", "M19 capsule stage IV hull", "Reference Kit capsule_stage_04 (blockout)"),
    ("capsule_departure_lever", "capsule_ship", "M19 physical departure lever", "console button (Capsule_Console)"),
    ("mothership_stage_1_4", "capsule_ship", "M20 mother-ship stages I-IV (core + modules)", "current mother ship + kit blockouts"),
    ("ship_room_modules", "interiors", "M20 rooms: hangar, lab, workshop, industrial terminal, bridge, cabin, archive, observatory, drone bay", "Reference Kit interior set (blockout)"),
    ("processing_modules", "industrial_automation", "M18 separator, plasma furnace, condenser, reactor, sorter, chamber", "Reference Kit industry blockouts"),
    ("harvester_rigs_mk1_3", "endgame", "M24 harvester rigs Mk I-III", "Reference Kit harvester blockouts / M15 prototype boxes"),
    ("derelict_escape_pod", "derelicts", "M22 escape pod Kestrel-4 (vertical slice)", "none yet (site is data + marker)"),
    ("derelict_freighters_ships_stations", "derelicts", "M22 small freighters, large ships, stations, labs, story site", "Reference Kit derelict blockouts"),
    ("site_interactables", "interiors", "M22 power panels, terminals, lockers, black boxes, audio logs", "none"),
    ("hazard_markers", "vfx", "M22 electric arcs, hot vents, rotating machinery, radiation signs", "none"),
    ("signal_search_area", "hud_menus_pda", "M21 SOS search area / signal strength UI", "none (data only)"),
    ("quest_markers", "hud_menus_pda", "M21 quest marker on the compass", "none"),
    ("orbitex_branding", "branding", "Orbitex corporate marks, VEGA avatar", "text only"),
    ("intro_cinematic", "branding", "M23 corporate ad + wake-up intro", "none"),
    ("store_capsule_art", "branding", "M26 Steam capsule/header/library art", "none"),
]


def rel(path):
    return os.path.relpath(path, ROOT).replace("\\", "/")


def fbx_triangles_hint(path):
    """Size on disk as a cheap complexity hint (parsing FBX geometry needs an SDK)."""
    try:
        return os.path.getsize(path)
    except OSError:
        return 0


def scan_models():
    rows = []
    base = os.path.join(ART, "Models")
    for folder, (cat, purpose, anim, coll) in sorted(MODEL_FOLDERS.items()):
        d = os.path.join(base, folder)
        if not os.path.isdir(d):
            continue
        for name in sorted(os.listdir(d)):
            if not name.lower().endswith(".fbx"):
                continue
            stem = os.path.splitext(name)[0]
            lod = "LOD0 only" if not re.search(r"_LOD\d", stem) else stem.split("_LOD")[-1]
            rows.append({
                "id": "af_" + stem.lower(),
                "category": cat,
                "path": rel(os.path.join(d, name)),
                "purpose": purpose,
                "dependencies": "Atlas material (ArtLibrary.Atlas) + Hero textures",
                "variants": "",
                "lod": lod,
                "materials": "SC_Atlas / per-role (see ArtLibrary)",
                "textures": "Art/Textures/Hero/*",
                "size": "file " + str(fbx_triangles_hint(os.path.join(d, name)) // 1024) + " KB",
                "animations": anim,
                "colliders": coll,
                "source": "Asset Factory (Blender, Tools/AssetFactory)",
                "status": "EXISTING",
            })
    return rows


def scan_files(folder, exts, category, purpose, prefix):
    rows = []
    if not os.path.isdir(folder):
        return rows
    for dirpath, _, files in os.walk(folder):
        for name in sorted(files):
            if os.path.splitext(name)[1].lower() not in exts:
                continue
            path = os.path.join(dirpath, name)
            rows.append({
                "id": prefix + os.path.splitext(name)[0].lower(),
                "category": category,
                "path": rel(path),
                "purpose": purpose,
                "dependencies": "",
                "variants": "",
                "lod": "n/a",
                "materials": "",
                "textures": "",
                "size": str(os.path.getsize(path) // 1024) + " KB",
                "animations": "none",
                "colliders": "n/a",
                "source": "Asset Factory / generated",
                "status": "EXISTING",
            })
    return rows


def scan_kit():
    rows = []
    try:
        with open(KIT_MANIFEST, encoding="utf-8") as f:
            manifest = json.load(f)
    except (OSError, ValueError):
        return rows
    for item in manifest:
        size = item.get("size_m") or []
        rows.append({
            "id": "kit_" + item["id"],
            "category": "refkit_" + item.get("category", "misc").lower(),
            "path": item.get("path", ""),
            "purpose": item.get("description", ""),
            "dependencies": "Reference Kit materials",
            "variants": "",
            "lod": "LOD0 only",
            "materials": "kit placeholder",
            "textures": "kit",
            "size": " x ".join(str(v) for v in size) + " m" if size else "",
            "animations": "none",
            "colliders": "none (blockout)",
            "source": "SPACE_CLEANER_UNITY_ASSET_PACK v0.1 (owner)",
            "status": "PLACEHOLDER",
        })
    return rows


def planned_rows():
    return [{
        "id": pid, "category": cat, "path": "", "purpose": purpose, "dependencies": "", "variants": "", "lod": "",
        "materials": "", "textures": "", "size": "", "animations": "", "colliders": "",
        "source": "stand-in: " + standin, "status": "PLACEHOLDER",
    } for pid, cat, purpose, standin in PLANNED]


def main():
    rows = []
    rows += scan_models()
    rows += scan_files(os.path.join(ART, "Textures"), {".png", ".tga", ".jpg", ".exr"}, "textures", "Texture", "tex_")
    rows += scan_files(os.path.join(ART, "Materials"), {".mat"}, "materials", "Material", "mat_")
    rows += scan_files(os.path.join(ART, "Shaders"), {".shader", ".shadergraph", ".hlsl"}, "shaders_vfx", "Shader / VFX", "shd_")
    rows += scan_files(os.path.join(KIT, "UI"), {".png"}, "refkit_ui", "Reference Kit UI element (placeholder)", "kitui_")
    for r in rows:
        if r["id"].startswith("kitui_"):
            r["status"] = "PLACEHOLDER"
    rows += scan_kit()
    rows += planned_rows()

    # keep statuses the owner set by hand
    previous = {}
    if os.path.exists(OUT_JSON):
        try:
            with open(OUT_JSON, encoding="utf-8") as f:
                previous = {r["id"]: r for r in json.load(f).get("assets", [])}
        except (OSError, ValueError, KeyError):
            previous = {}
    for r in rows:
        old = previous.get(r["id"])
        if old and old.get("status") in MANUAL_STATUSES:
            r["status"] = old["status"]

    seen = set()
    for r in rows:
        if r["id"] in seen:
            r["id"] = r["id"] + "_" + str(abs(hash(r["path"])) % 10000)
        seen.add(r["id"])

    os.makedirs(os.path.dirname(OUT_JSON), exist_ok=True)
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump({"generated_by": "Tools/ArtRegister/build_register.py", "count": len(rows), "assets": rows}, f, ensure_ascii=False, indent=1)

    by_cat = {}
    for r in rows:
        by_cat.setdefault(r["category"], []).append(r)
    lines = [
        "# Полный реестр визуальных ассетов (M0–M26)",
        "",
        "Сгенерирован `Tools/ArtRegister/build_register.py` из файлов проекта; машиночитаемая версия — `COMPLETE_ASSET_REGISTER.json`.",
        "Статусы CONCEPT_APPROVED / PRODUCTION_READY / INTEGRATED / OWNER_ACCEPTED ставит только владелец (`ASSET_APPROVAL_STATUS.md`), скрипт их сохраняет.",
        "",
        "| Категория | Всего | EXISTING | PLACEHOLDER | NEEDS_REVIEW | прочие |",
        "|---|---|---|---|---|---|",
    ]
    for cat in sorted(by_cat):
        items = by_cat[cat]
        count = lambda s: sum(1 for i in items if i["status"] == s)
        other = len(items) - count("EXISTING") - count("PLACEHOLDER") - count("NEEDS_REVIEW")
        lines.append("| {} | {} | {} | {} | {} | {} |".format(cat, len(items), count("EXISTING"), count("PLACEHOLDER"), count("NEEDS_REVIEW"), other))
    lines.append("")
    for cat in sorted(by_cat):
        if cat in ("textures", "materials"):
            lines.append("## {} ({}) — полный список в JSON".format(cat, len(by_cat[cat])))
            lines.append("")
            continue
        lines.append("## " + cat)
        lines.append("")
        lines.append("| ID | Путь / заглушка | Назначение | LOD | Анимации | Коллайдеры | Размер | Статус |")
        lines.append("|---|---|---|---|---|---|---|---|")
        for r in by_cat[cat]:
            lines.append("| {} | {} | {} | {} | {} | {} | {} | {} |".format(
                r["id"], r["path"] or r["source"], r["purpose"], r["lod"], r["animations"], r["colliders"], r["size"], r["status"]))
        lines.append("")
    with open(OUT_MD, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print("register: {} assets in {} categories".format(len(rows), len(by_cat)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
