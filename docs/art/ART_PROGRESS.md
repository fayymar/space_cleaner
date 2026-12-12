# Art pass A1–A10 — журнал прогресса

Ветка: `claude/art-a1-a10` (от `art/visual-slice-a1`). Окружение: Windows 11, Ryzen 7 2700, GTX 1660 SUPER 6 GB,
16 GB RAM; Unity 6000.3.30f1 (URP 17.3), Blender 5.3.1. Все команды запускались локально через Claude Code.

| Этап | Статус | Коммит |
|---|---|---|
| A1 Asset Factory + 5 эталонов + библиотека материалов | ✅ сделано, проверено в Unity | см. ниже |
| A2 Космический мусор | ✅ сделано, проверено в Unity | |
| A3 Капсула и корабль | ⏳ | |
| A4 Космонавт и инструменты | ⏳ | |
| A5 Дроны | ⏳ | |
| A6 Космос и освещение | ⏳ | |
| A7 Анимации и VFX | ⏳ | |
| A8 UI/UX | ⏳ | |
| A9 Оптимизация | ⏳ | |
| A10 Финальная полировка и сборка | ⏳ | |

## A1 — Asset Factory (сделано)
* `Tools/AssetFactory/` — генерация геометрии (фаски, weighted normals), UV, PBR-атлас (48→54 материала),
  повреждения (вмятины, рваные контуры, булевы пробоины, копоть/обгорание, износ краски), варианты по seed,
  LOD (collapse), экспорт FBX, превью Cycles, автоматическая валидация. Запуск — см. `Tools/AssetFactory/README.md`.
* Эталоны: `Wreck_Satellite` (2 варианта), `Debris_SolarPanel` (4), `Wreck_FuelTank` (2, один с пробоиной),
  `Debris_HullSection` (4), `Tool_Magnet` (3 уровня: только внешний вид).
* Unity: `ArtImportSettings` (импорт FBX/текстур), `ArtLibraryBuilder` (меню **Space Cleaner → Art → Rebuild Art Library**),
  `ArtLibrary` (Resources/SpaceCleanerArt.asset), общий материал `SC_Atlas` (URP Lit, instancing) и `SC_Glass`.
* Интеграция без изменения механик: варианты мусора по id, LOD1 в дальнем инстансинге, LODGroup у обломков,
  модель магнита в руке (`ToolViewModel`), точки эмиттера лучей берутся из модели.
* Скриншоты «до»: `docs/art/screenshots/before_*.png` (реальная игровая сцена, тест `ArtScreenshotCapture`).

## A2 — мусор (сделано)
* `Debris_Bolt` 6, `Debris_Wire` 5, `Debris_Board` 5, `Debris_Panel` 5, `Debris_Tank` 4, `Debris_EngineBlock` 3,
  `Wreck_RocketStage` 2 + декор `Decor_StationModule` 2, `Decor_DockingRing`, `Decor_AntennaArray`.
* Все 8 игровых типов мусора и все 3 типа крупных обломков имеют новые модели; новых игровых типов нет.

## Проверки A1–A2 (фактические результаты)
* Blender: `generate_all.py` — 15 семейств, 0 ошибок валидации (предупреждения: вырожденные грани в HullSection ≤41).
* Unity: `ArtLibraryBuilder.BuildFromCommandLine` — exit 0, 15 семейств, 144 меша.
* EditMode: 271, прошло 270, упал 1 — `TyposInStoryIds_AreReported` (не связан с артом: CRLF в файле сюжета
  на Windows-клоне; тест исправлен нормализацией переводов строк, перепроверка — в следующем прогоне).
* PlayMode: 65, прошло 64, пропущен 1 (ручной тест скриншотов `ArtScreenshotCapture`, Explicit).

## Технические исправления по ходу (не арт)
* `M11Tests.TyposInStoryIds_AreReported`: тест зависел от LF-переводов строк; на Windows (CRLF) подстановка опечатки
  не срабатывала. Исправлено в тесте (`Replace("\r\n", "\n")`), логика проверки прежняя.
