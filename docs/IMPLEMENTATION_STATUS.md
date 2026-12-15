# Статус реализации M15–M26

Ветка `claude/m15-ux-and-beyond` от `claude/m14-junkyards` @ 522cb47 (вершина PR #10; PR #7–#10 открыты, не слиты).

Статусы этапов:
- **NOT_STARTED** — не начат;
- **IN_PROGRESS** — в работе;
- **BLOCKED** — заблокирован;
- **TECHNICALLY_VERIFIED** — проверен тестами и сборкой;
- **NEEDS_OWNER_PLAYTEST** — ждёт плейтеста владельца;
- **ACCEPTED** — принят владельцем.

ACCEPTED ставится только после подтверждения владельца.

| Этап | Статус | Доказательства | Блокеры / что ждёт |
|---|---|---|---|
| M15.1 Stabilization & UX | TECHNICALLY_VERIFIED · NEEDS_OWNER_PLAYTEST | `M15_1_REPORT.md`, тесты `M15SmokeTests`, `M15HudIndicatorTests`, `M2SmokeTests.PilotConsole_*`, `M13RegressionTests.Beacon_OnAnUncutWreck_*`, снимки `art/screenshots/m15_m16/`, стресс `perf/stress_m15_1920x1080.md` | Визуальная приёмка компаса и подсказки; выбор стартовой плотности A–D; расхождение FPS на 50k (A/B-прогон) |
| M16 PDA (КПК) | IN_PROGRESS (срез TECHNICALLY_VERIFIED) | `PDA_SYSTEM.md`, `M16PdaTests`, `M16PdaSmokeTests`, `M7SmokeTests` (J → почта) | Анимация руки и звук проектора; переназначение клавиш; перенос на uGUI после художественной приёмки |
| M17 Audio | NOT_STARTED | — | Лицензированные звуки и голос: нужны источники без оплаты или согласие владельца |
| M18 Industrial Progression | IN_PROGRESS | Корабль-сборщик: переход между скоплениями, 65–76 % номинала (`EconomyValidationTests.VesselChain_*` держит ≥ 60 %) | Модули переработки — формулы согласовать с экономикой; модели — Asset Factory (заглушки из Reference Kit) |
| M19 Capsule Redesign | NOT_STARTED | — | Художественный выбор владельца из 2–3 вариантов |
| M20 Mothership Redesign | NOT_STARTED | — | Художественный выбор владельца из 2–3 вариантов |
| M21 Quests & Communication | NOT_STARTED | — | Зависит от M16 (PDA) |
| M22 Space Exploration | NOT_STARTED | — | Зависит от M21; вертикальный срез первым |
| M23 Story & Narrative | NOT_STARTED | — | Сверка канона; лицензия синтетического голоса |
| M24 Billion Units Endgame | NOT_STARTED (прототип M15 за флагом) | `M15_ENDGAME_PROTOTYPE.md` | Семантика глобального счёта — решение владельца |
| M25 Final Balance & Polish | NOT_STARTED | — | После M18–M24 |
| M26 Steam Release Prep | NOT_STARTED | — | Доступ к Steamworks; публикация запрещена без владельца |

## Отчёты прошлых сессий, не перепроверенные независимо

| Утверждение | Источник | Перепроверка |
|---|---|---|
| Исправления P1 PR #9/#10 | `M14_REGRESSION_TESTS.md` | M15.1: независимый просмотр кода, результат в `M15_1_REPORT.md` |
| Кеш отпечатка сектора убрал фризы автосохранения | `PERFORMANCE_OPTIMIZATION_V2.md` §3 | Подтверждено прогоном на 0.4.0: периодических фризов нет, сохранение 18 мс (`perf/stress_m15_1920x1080.md`) |

## Пакет ассетов

Reference Kit v0.1 импортирован (`Assets/SpaceCleanerReferenceKit`), QA-сцена вне сборки, сопоставление `REFERENCE_KIT_INTAKE.md`. Статус: TECHNICALLY_VERIFIED (импорт); художественная оценка — владелец.
