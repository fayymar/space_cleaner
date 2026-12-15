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
| M15.1 Stabilization & UX | IN_PROGRESS → см. PROGRESS | `M15_1_REPORT.md`, тесты `M15SmokeTests`, `M15HudIndicatorTests`, `M2SmokeTests.PilotConsole_*` | Визуальная приёмка компаса и подсказки; выбор стартовой плотности A–D |
| M16 PDA | NOT_STARTED | — | Клавиша: предложение Q (свободна) |
| M17 Audio | NOT_STARTED | — | Лицензированные звуки и голос: нужны источники без оплаты или согласие владельца |
| M18 Industrial Progression | NOT_STARTED | — | Формулы модулей согласовать с экономикой |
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
| Кеш отпечатка сектора убрал фризы автосохранения | `PERFORMANCE_OPTIMIZATION_V2.md` §3 | M15.1: повторный стресс-прогон на сборке 0.3.1 |
