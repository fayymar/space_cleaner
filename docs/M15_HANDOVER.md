# M15 — передача работы (handover)

Состояние на 2026-12-15, ветка `claude/m14-junkyards`, версия **0.3.0-alpha**.

## Что готово

См. `M14_STABILIZATION_REPORT.md` — сводка со статусами. Ниже — документы по темам.

| Тема | Документ |
|---|---|
| Исправления P1 ревью, регрессионные тесты | `M14_REGRESSION_TESTS.md` |
| Компас и HUD по SVG-макету | `ORBITAL_COMPASS.md` |
| Производительность, до и после | `PERFORMANCE_OPTIMIZATION_V2.md` |
| Плотность стартовой зоны A–D | `START_ZONE_DENSITY_TEST.md` |
| Аудит инструментов и автоматизации | `EQUIPMENT_PLAYTEST.md` |
| Экономика: 8 стратегий, наценка, калибровка | `ECONOMY_VALIDATION.md` |
| Миллиард единиц | `BILLION_UNITS_FEASIBILITY.md`, `M15_ENDGAME_PROTOTYPE.md` |
| QA-сборка и ручная проверка | `QA_PLAYTEST_GUIDE.md` |
| 22 снимка | `docs/art/screenshots/m14_1/` |

## Решения, которые ждут владельца

1. **Плотность стартовой зоны.** Сейчас A, рекомендация — B. Проверить в QA-сборке (F9).
2. **Компас.** Совпадает ли вид с SVG-макетом: размеры, прозрачность, шрифт.
3. **Корабль-сборщик** даёт 12–16 % номинала. Переделать на сбор скоплениями?
4. **Наценка магазина.** Оставить ≈ 2,5× (рекомендация) или растягивать игру ценами?
5. **Эндгейм.** Делать ли «Великую свалку» частью игры. Если да — магазин установок, исследования этапов, занятия игрока поверх ожидания.

## Точная следующая задача

После решений 1–5:
1. Если владелец выбрал плотность — перенести пресет в дефолт данных версии 11 с миграцией (как v9 → v10). Обновить закреплённые отпечатки дефолтов в `M11Tests` (сейчас V10 = `07f304a58c19397a`).
2. Корабль: сбор целым скоплением (`DebrisClusterInfo`) вместо поштучного. Цель — ≥ 60 % номинала в `EconomyValidationTests.VesselChain_*`; поднять порог в тесте.
3. Эндгейм:
   - покупка установок в магазине корабля (`UpgradeEffectKind.RigTier/RigCount`);
   - этапы через исследования;
   - вкладка на стратегическом столе;
   - `EndgameState` уже готов и сохраняется.

## Как проверять

- **.NET:** `DOTNET_ROLL_FORWARD=Major dotnet test tools/DotNet/Tests/SpaceCleaner.Core.Tests.csproj`.
- **Unity:** EditMode и PlayMode в batchmode (`-runTests`, без `-quit`).
- **Снимки:** `SpaceCleaner.exe -sc-capture <папка> -sc-scenario compass|m14|m15 -sc-lang ru`.
- **Стресс:** `SpaceCleaner.exe -sc-stress <папка> -sc-stress-targets 1000,10000,25000,50000,100000 -sc-stress-seconds 60 -sc-stress-compass both -sc-stress-late 300`.
