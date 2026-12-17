#!/usr/bin/env python3
"""Local HTML catalogue of everything only the owner can download: D:/sc_art/manual_assets/index.html (not committed).
python.exe -I Tools/ExternalAssets/ea_manual_html.py [--out D:/sc_art/manual_assets/index.html]"""
import html
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.join(HERE, "..", "..", "docs", "art")
PRIO = {s: 1 for s in ["S01", "S02", "S06", "S07", "S08", "S13", "S14", "S19", "S20", "S21", "S22", "S24", "S25", "S26"]}
EXTRA = [  # non-Sketchfab routes checked on 2026-12-17
    ("S49", "Quaternius Modular Sci-Fi MegaKit — только [Standard].zip (бесплатно)", "https://quaternius.itch.io/modular-sci-fi-megakit",
     "itch.io: «Download Now» → «No thanks, just take me to the downloads» → «Modular SciFi MegaKit[Standard].zip». Платные Pro/Source НЕ брать.", "S49_MegaKit_Standard.zip", 3),
    ("S50", "Quaternius Sci-Fi Essentials Kit — только [Standard].zip (бесплатно)", "https://quaternius.itch.io/sci-fi-essentials-kit",
     "itch.io: «Download Now» → «No thanks, just take me to the downloads» → «Sci-Fi Essentials Kit[Standard].zip» (159 MB).", "S50_EssentialsKit_Standard.zip", 3),
    ("S51", "Kenney Particle Pack (CC0)", "https://kenney.nl/assets/particle-pack", "kenney.nl: «Download» → «Continue without donating».", "S51_kenney_particle-pack.zip", 2),
    ("S52", "Kenney Smoke Particles (CC0)", "https://kenney.nl/assets/smoke-particles", "kenney.nl: «Download» → «Continue without donating».", "S52_kenney_smoke-particles.zip", 2),
    ("S53", "Solar System Scope — карты Земли (CC BY 4.0)", "https://www.solarsystemscope.com/textures/", "Скачать 2k/8k Earth Day Map, Earth Clouds, Earth Night (JPG). Сайт показывает CAPTCHA скриптам.", "S53_earth_daymap.jpg и т.п.", 2),
    ("S47", "ambientCG PaintedMetal001 (CC0)", "https://ambientcg.com/view?id=PaintedMetal001", "Только если S42/S43 не хватит. Скачать 2K-JPG ZIP. С этого ПК сайт недоступен (TCP).", "S47_PaintedMetal001_2K-JPG.zip", 3),
    ("S48", "ambientCG PaintedMetal002 (CC0)", "https://ambientcg.com/view?id=PaintedMetal002", "Как S47.", "S48_PaintedMetal002_2K-JPG.zip", 3),
    ("S75", "ambientCG Fabric030 (CC0)", "https://ambientcg.com/view?id=Fabric030", "Как S47 (ткань).", "S75_Fabric030_2K-JPG.zip", 3),
]
OWNER_ONLY = ["S54", "S55", "S62", "S68"]


def main():
    out = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else "D:/sc_art/manual_assets/index.html"
    src = {s["source_id"]: s for s in json.load(open(os.path.join(ART, "SELECTED_SOURCES.json"), encoding="utf-8-sig"))["sources"]}
    ents = json.load(open(os.path.join(ART, "SELECTED_ASSET_MAP.json"), encoding="utf-8-sig"))["entries"]
    uses = {}
    for e in ents:
        if e["strategy"] in ("FOLLOW",):
            continue
        for s in e["sources"]:
            uses.setdefault(s, []).append(e["id"])
    rows = []
    for sid, s in src.items():
        if "sketchfab.com" not in s.get("host", "") or sid == "S09":
            continue
        slug = re.sub(r"[^A-Za-z0-9]+", "_", s["title"]).strip("_")[:40]
        rows.append((PRIO.get(sid, 2), sid, s["title"], s["url"], s.get("api_author", ""), "CC BY (Sketchfab API)", s.get("faces", ""),
                     "Sketchfab: войти → «Download 3D Model» → «glTF» (Autoconverted format) → ZIP.", "%s_%s.zip" % (sid, slug)))
    for sid, title, url, how, fname, pr in EXTRA:
        rows.append((pr, sid, title, url, "", "", "", how, fname))
    rows.sort(key=lambda r: (r[0], r[1]))
    H = ["<!doctype html><meta charset='utf-8'><title>Space Cleaner — ручные загрузки</title>",
         "<style>body{font-family:Segoe UI,Arial;margin:16px;background:#14161a;color:#e8e8e8}a{color:#5ec8ff}table{border-collapse:collapse;width:100%}"
         "td,th{border:1px solid #333;padding:6px;vertical-align:top;font-size:14px}th{background:#222}.p1{color:#ff9a3c;font-weight:700}code{background:#222;padding:1px 4px}</style>",
         "<h1>Space Cleaner — единый каталог ручных загрузок</h1>",
         "<p><b>Куда класть:</b> <code>D:\\sc_art\\manual_assets\\</code> (эта же папка). Имя файла начинайте с номера источника, как в столбце «Сохранить как». Распаковывать не нужно.</p>",
         "<h2>Способ 1 (лучший): один раз авторизовать Sketchfab — всё скачается само</h2><ol>"
         "<li>Откройте PowerShell и выполните:<br><code>powershell -NoProfile -ExecutionPolicy Bypass -File \"D:\\games\\space cleaner\\space_cleaner\\Tools\\ExternalAssets\\sketchfab_token_setup.ps1\"</code></li>"
         "<li>Откроется страница Sketchfab → войдите в браузере → скопируйте «API token» → вставьте в окно (ввод скрыт).</li>"
         "<li>Токен сохранится зашифрованным (Windows DPAPI, только ваша учётная запись). Пароль никуда не вводится, кроме сайта Sketchfab.</li>"
         "<li>Напишите Claude: «токен Sketchfab сохранён». Удалить локально: тот же скрипт с <code>-Remove</code>.</li></ol>",
         "<h2>Способ 2: вручную</h2><table><tr><th>Приоритет</th><th>ID</th><th>Модель</th><th>Автор / лицензия</th><th>Tris</th><th>Как скачать</th><th>Сохранить как</th><th>Для каких ID игры</th></tr>"]
    for pr, sid, title, url, author, lic, faces, how, fname in rows:
        ids = ", ".join(uses.get(sid, [])[:8]) + (" …" if len(uses.get(sid, [])) > 8 else "")
        H.append("<tr><td class='p%d'>%s</td><td>%s</td><td><a href='%s' target='_blank'>%s</a></td><td>%s<br>%s</td><td>%s</td><td>%s</td><td><code>%s</code></td><td>%s</td></tr>" % (
            pr, {1: "1 — сначала", 2: "2", 3: "3 — резерв"}[pr], sid, html.escape(url), html.escape(title), html.escape(author or ""), html.escape(lic), faces, html.escape(how), html.escape(fname), html.escape(ids)))
    H.append("</table><h2>Только с вашим решением</h2><ul>")
    for sid in OWNER_ONLY:
        s = src[sid]
        H.append("<li><b>%s</b> <a href='%s' target='_blank'>%s</a> — Unity Asset Store (EULA). Только ваша «покупка» за $0 и подтверждение цены.</li>" % (sid, html.escape(s["url"]), html.escape(s["title"])))
    H.append("<li><b>S09</b> <a href='%s' target='_blank'>Mining Spaceship</a> — CC BY, но автор пишет «personal business projects». Не скачивать без решения.</li></ul>" % html.escape(src["S09"]["url"]))
    H.append("<p>После загрузки Claude запускает <code>Tools/ExternalAssets/ea_ingest.py scan</code>: безопасная распаковка, SHA-256, список реальных частей, затем интеграция по плану волн.</p>")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    open(out, "w", encoding="utf-8").write("\n".join(H))
    print("written", out, len(rows), "rows")


if __name__ == "__main__":
    main()
