# Selected External Assets — волна A2 (модели Sketchfab), 18.12.2026

Ветка `claude/selected-assets-wave-a2` (от `claude/selected-assets-v1`). Черновой PR, без merge и без публикации. **OWNER_ACCEPTED: 0** — всё ниже гипотеза до вашей приёмки.

## Загрузка

- Токен владельца (DPAPI, `sketchfab_token_setup.ps1`) → официальный Download API Sketchfab, `ea_ingest.py sketchfab WAVE`.
- Скачано **51 из 51** источников списка (S01–S74 без S09; ≈2,2 ГБ). Отказов нет. Хранятся вне Git: `%LOCALAPPDATA%\SpaceCleaner\ExternalAssets\raw\manual\Sxx`.
- Лицензии проверены по `license.txt` каждого архива: **все 51 — CC-BY-4.0** (коммерческое использование разрешено, нужна атрибуция). NC/ND нет.
- Атрибуции: `docs/art/THIRD_PARTY_CREDITS_SKETCHFAB.md`.

## Разбор на детали

`ea_inspect.py` по всем 51 файлу: 1680 мешей. Для мусора (волна A, 64 позиции) выбраны только реально существующие отдельные детали (правило PACK), точные имена объектов (`=` в `wave_a2_items.json`). Новой геометрии нет.

## Результат (рендер в игре, `-sc-scenario selwa`, слева прежняя модель, справа новая)

| Семейство | Источник | Решение после рендера | Кадр |
|---|---|---|---|
| Debris_HullPlateWhite | S01 Panel01a/b/c | оставлено | `selected_wave_a2/sel_a_11_*` |
| Debris_HwPropTank | S02 Tank01v2, S01 Tank01 | оставлено | `sel_a_15_*` |
| Debris_ElecBattery | S65, S64 | оставлено | `sel_a_06_*` |
| Debris_ElecModule | S01 Techbox01/02 | оставлено | `sel_a_08_*` |
| Debris_HwOxygenBottle | S37 | оставлено | `sel_a_14_*` |
| Debris_CrewCup | S69 | оставлено | `sel_a_01_*` |
| Debris_CrewWrench | S72 | оставлено | `sel_a_05_*` |
| Debris_FastenerNut | S30 Nut | оставлено | `sel_a_10_*` |
| Debris_MechGear | S31 (3), S59 Gear1 | оставлено (после упрощения зубья грубоваты) | `sel_a_17_*` |
| Debris_CrewFoodPack | S71 | **отклонено:** 121k треуг., упрощение рвёт меш | — |
| Debris_CrewGlove | S21 | **отклонено:** вариант 2 сломан, вариант 1 тёмный и плоский | — |
| Debris_CrewNotebook | S70 | **отклонено:** артефакты колец после упрощения | — |
| Debris_ElecChip | S27 | **отклонено:** плоские коробки без текстур, хуже прежних | — |
| Debris_FastenerHexBolt | S30, S29 | **отклонено:** шумная резьба после упрощения; S29 читается как комок | — |
| Debris_HwAntennaDish | S02 U_Antenna | **отклонено:** тёмная плоская форма | — |
| Debris_HwNozzle | S02 Engine/Enginesmodule | **отклонено:** тёмные, не читаются | — |
| Debris_HwSensorHead | S02 U_Headmodule | **отклонено:** крошечный корпус, тонкие стержни | — |

Итог overlay: 14 семейств (5 волны A + 9 волны A2). Отклонённые записаны в `wave_a2_items.json` (`_rejected_after_render_check_2026_12_18`) и остаются GAP для второго раунда поиска.

Остальные позиции мусора (обшивка: изоляция, MLI, стекло, изогрид и т. п.; электроника: разъём, предохранитель, накопитель, экран, блок питания; механика: подшипник, муфта, поршень, шланг; крепёж: шайба, заклёпка, винт, пружина, кронштейн, хомут) — в скачанных паках нет точной отдельной детали этого типа → GAP, без подмены.

## Производительность (сборка Windows, GTX 1660 SUPER / Ryzen 7 2700, 1080p, M14 stress, 6 сценариев × 12 с, по 3 прогона, строго последовательно)

| Обломков | Overlay выкл. (`-sc-ext 0`) FPS avg / 1% low | Overlay вкл. (`-sc-ext 1`) FPS avg / 1% low |
|---|---|---|
| 50 000 | 55,7 / 32,9 | 55,8 / 34,2 |
| 100 000 | 41,1 / 29,1 | 40,7 / 28,9 |

Разница в пределах шума. Цель 60 FPS при 100k не достигнута — как и до волны (известное ограничение M14).

## Проверки

- Blender: `ea_family.py` — 17 семейств собраны, 3 пересобраны после снижения нижнего предела Decimate (0,02 → 0,001; на прежние семейства не влияет: их коэффициенты выше 0,02).
- Unity: `ExternalAssetBuilder.BuildOverlay` — 14 семейств; сборка Windows — Succeeded; съёмка selwa — 0 исключений.
- Ручного плейтеста не было. Визуальную приёмку не выполнял: это решение владельца.

## Перед любой публикацией

- **Атрибуция CC BY обязательна.** Экран «Титры» добавлен 18.12.2026 (ветка `claude/credits-screen`): главное меню и пауза; сборка не собирается, если у модели нет строки в титрах.
- Известная проблема: `ExternalArtOverlayTests.LocalPayload_WhenBuilt_KeepsFootprintBudgetAndMaterials` падает — у второго аккумулятора (S64) материалы `lambert2SG`, `lambert7SG`, `lambert8SG` в исходнике без текстур, только цвет; тест требует карту. Решение (убрать вариант S64 или принять материалы без текстур) — за владельцем; тест не менялся.
- Публикация и merge — только с разрешения владельца.

## Изменённые файлы

- `Tools/ExternalAssets/wave_a2_items.json` — спецификация волны (9 + отклонённые).
- `Tools/ExternalAssets/ea_family.py` — точное совпадение имени детали (`=Name`), нижний предел Decimate 0,001.
- `docs/art/THIRD_PARTY_CREDITS_SKETCHFAB.md`, этот отчёт, кадры `docs/art/selected_wave_a2/`.
- Полезная нагрузка (`Assets/SpaceCleaner/Art/External/`) в `.gitignore`, как и в волне A; пересоздаётся командами выше.
