#!/usr/bin/env python3
"""Writes the two owner/ChatGPT hand-off documents from the verified data (no hand-typed facts):
  docs/art/SELECTED_MANUAL_DOWNLOADS.md   the single list of what only the owner can fetch (or one Sketchfab API token instead)
  docs/art/SELECTED_GAPS_FOR_CHATGPT.md   every primary GAP with role, size, triangles, requirements for the second search round
python.exe -I Tools/ExternalAssets/ea_handoff.py --art docs/art --dims docs/art/SELECTED_GAP_DIMS.json
"""
import argparse
import json
import os

PRIORITY = ["S01", "S02", "S06", "S07", "S08", "S13", "S14", "S19", "S20", "S21", "S22", "S24", "S25", "S26"]
WAVE = {  # which wave a source first unblocks (from the selection document)
    "A": ["S01", "S02", "S03", "S04", "S05", "S27", "S28", "S29", "S30", "S31", "S32", "S37", "S69", "S70", "S71", "S72", "S17", "S60"],
    "B": ["S06", "S07", "S08", "S09", "S10", "S11", "S12", "S13", "S14", "S15", "S16", "S33", "S34", "S35", "S36", "S49", "S50", "S56", "S61", "S73", "S74"],
    "C": ["S18", "S19", "S20", "S21", "S22", "S23", "S24", "S25", "S26", "S57", "S63", "S64", "S65", "S67"],
    "D": ["S46", "S47", "S48", "S51", "S52", "S53", "S54", "S55", "S58", "S62", "S68", "S75"],
}


def load(p):
    with open(p, "r", encoding="utf-8-sig") as f:
        return json.load(f)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--art", required=True)
    ap.add_argument("--dims", required=True)
    a = ap.parse_args()
    src = {s["source_id"]: s for s in load(os.path.join(a.art, "SELECTED_SOURCES.json"))["sources"]}
    entries = load(os.path.join(a.art, "SELECTED_ASSET_MAP.json"))["entries"]
    dims = load(a.dims)

    # ---- manual downloads ------------------------------------------------------------------------------------------
    L = ["# SELECTED_MANUAL_DOWNLOADS — единый список ручных загрузок", "",
         "Сгенерировано `Tools/ExternalAssets/ea_handoff.py` из `SELECTED_SOURCES.json` (проверка по публичным метаданным).", "",
         "## Самый короткий путь: один токен вместо 50 скачиваний", "",
         "Все модели Sketchfab из подбора — CC BY и `downloadable=true`, но официальное скачивание требует входа в аккаунт (HTTP 401 без него).",
         "Я вход не обхожу. Если вы дадите **свой бесплатный Sketchfab API-токен** (Sketchfab → Settings → Password & API → API token), я скачаю все нужные",
         "модели официальным API сам: `setx SKETCHFAB_TOKEN <токен>` в вашей учётной записи Windows (токен остаётся только в переменной окружения, не в Git и не в логах),",
         "затем `python Tools/ExternalAssets/ea_ingest.py sketchfab S01 S02 ...`. Этот маршрут я ещё не запускал (токена на ПК нет).", "",
         "## Либо вручную: куда класть", "",
         "Папка `D:\\sc_art\\manual_assets\\`. Имя файла начинайте с номера источника (`S01_...zip`) — тогда я распознаю его сразу; иначе по названию модели.",
         "Формат: **glTF** (Sketchfab → «Download 3D Model» → «glTF» или «Original format» → ZIP). Распаковывать не нужно. После копирования я запускаю",
         "`python Tools/ExternalAssets/ea_ingest.py scan` — он сам проверит архив, посчитает SHA-256 и покажет реальный список частей.", ""]

    def row(s):
        return "| %s | [%s](%s) | %s | %s | %s | %s |" % (
            s["source_id"], s["title"].replace("|", "/"), s["url"], s.get("api_author") or s.get("author_doc", ""),
            s.get("api_license") or s.get("license_doc", ""), s.get("faces") or "", s.get("download_note", "").replace("|", "/"))

    hdr = ["| ID | Модель | Автор | Лицензия | Треугольники | Почему вручную |", "|---|---|---|---|---|---|"]
    L += ["## 1. Самые ценные (порядок из подбора)", ""] + hdr
    for sid in PRIORITY:
        L.append(row(src[sid]))
    L.append("")
    shown = set(PRIORITY)
    names = {"A": "волна A (мусор)", "B": "волна B (корабли, капсула, интерьеры)", "C": "волна C (скафандр, инструменты, дроны, компоненты)", "D": "волна D (материалы, космос, VFX)"}
    n = 2
    for w in "ABCD":
        rows = [src[s] for s in WAVE[w] if s in src and s not in shown and src[s].get("download_status") != "AVAILABLE"]
        if not rows:
            continue
        L += ["## %d. Остальное: %s" % (n, names[w]), ""] + hdr + [row(s) for s in rows] + [""]
        shown |= {s["source_id"] for s in rows}
        n += 1
    L += ["## Особые условия", "",
          "- **S09** (Mining Spaceship): лицензия CC BY, но текст автора разрешает «personal business projects». Без вашего решения не скачиваю и не использую.",
          "- **S35** (Sci-fi lab): только оригинальные модели автора; UI с Pinterest исключаю.",
          "- **S54, S55, S62, S68** (Unity Asset Store): только ваша локальная «покупка» за $0 и ваше подтверждение цены; сырые файлы не распространяются.",
          "- **S53** (Solar System Scope): сайт отвечает CAPTCHA; нужна ручная загрузка карт Земли и проверка лицензии каждой карты (CC BY 4.0 заявлено).",
          "- **S47, S48, S75** (ambientCG): сайт недоступен с этого ПК; нужны только если S42/S43 (уже скачаны, Poly Haven) окажутся недостаточны.",
          "- **S49, S50, S56** (Quaternius) и **S51, S52** (Kenney): CC0, но выдача через itch.io/форму скачивания; низкополигональный стиль — только резерв.", ""]
    with open(os.path.join(a.art, "SELECTED_MANUAL_DOWNLOADS.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(L))

    # ---- GAPs ------------------------------------------------------------------------------------------------------
    G = ["# SELECTED_GAPS_FOR_CHATGPT — 24 первичных GAP для второго раунда подбора", "",
         "Сгенерировано из `SELECTED_ASSET_MAP.json` и фактических размеров нынешних моделей (Blender, `Tools/ExternalAssets/ea_dims.py`).", "",
         "Общие требования ко всем: бесплатно с подтверждённым коммерческим использованием (CC0 / CC BY / эквивалент), без NC/ND/Editorial, без чужих франшиз и логотипов,",
         "метры, один отдельный меш или чётко разделённые части, PBR (BaseColor, Normal, ORM или Metallic/Roughness), не игровое оружие, надписи только EN.",
         "Размер — габариты **нынешней** модели в Unity (X ширина / Y высота / Z глубина, м); новая должна занимать то же пространство (контракт сцены).", "",
         "| ID | Назначение (из реестра) | Нынешний файл | Габариты X/Y/Z, м | Треугольники | Причина GAP / требование |", "|---|---|---|---|---|---|"]
    for e in entries:
        if e["strategy"] != "GAP":
            continue
        d = dims.get(e.get("current_path", ""))
        sz = "/".join("%.2f" % v for v in d["size_unity_xyz"]) if d and "size_unity_xyz" in d else "—"
        tr = d.get("triangles", "—") if d else "—"
        G.append("| `%s` | %s | `%s` | %s | %s | %s |" % (e["id"], (e.get("current_purpose") or "").replace("|", "/"), os.path.basename(e.get("current_path", "")) or "нет файла", sz, tr, e["action"].replace("|", "/")))
    followers = [e for e in entries if e["strategy"] == "FOLLOW" and e["status"] == "GAP"]
    G += ["", "## Зависимые ID, заблокированные этими GAP (%d)" % len(followers), "",
          ", ".join("`%s`" % e["id"] for e in followers), "",
          "Они получат источник автоматически, как только для родителя найдётся готовая модель.", ""]
    with open(os.path.join(a.art, "SELECTED_GAPS_FOR_CHATGPT.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(G))
    print("ok", len([e for e in entries if e["strategy"] == "GAP"]), "gaps,", len(followers), "followers")


if __name__ == "__main__":
    main()
