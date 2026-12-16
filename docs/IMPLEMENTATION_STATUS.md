# Статус реализации M15–M26

Ветка `claude/m15-ux-and-beyond`, начата от `claude/m14-junkyards` @ 522cb47 (PR #10). PR #7–#11 открыты, ни один не слит.

## Статусы этапов

- **NOT_STARTED** — не начат;
- **IN_PROGRESS** — в работе;
- **BLOCKED** — заблокирован;
- **TECHNICALLY_VERIFIED** — проверен тестами и сборкой;
- **NEEDS_OWNER_PLAYTEST** — ждёт плейтеста владельца;
- **ACCEPTED** — принят владельцем.

ACCEPTED ставится только после подтверждения владельца. Подробности сессии 16.12.2026 — в `M15_2_REPORT.md`.

| Этап | Статус | Доказательства | Что ещё ждёт |
|---|---|---|---|
| M15.1 Stabilization & UX | TECHNICALLY_VERIFIED · NEEDS_OWNER_PLAYTEST | `M15_1_REPORT.md`, снимки `art/screenshots/m15_m16/` | Визуальная приёмка компаса и подсказки, стартовая плотность A–D |
| M15.2 Stabilization & Performance | TECHNICALLY_VERIFIED | `M15_2_REPORT.md` §M15.2, `perf/stress_ab_m14_m15.md`, `M15_2RegressionTests` | Повторный замер 1 % low на 10k Static; тяжёлые объекты и покрытие миграции грузов |
| M15.3 Adaptive World Rendering | IN_PROGRESS | `ADAPTIVE_WORLD_RENDERING.md`, `perf/M15_3_PERFORMANCE_REPORT.md` (шаг 1: 50k свежий вид 50,3 → 58,3 FPS) | Скриншоты ближней зоны; профилирование колец на 100k; impostors для крупных объектов (`IMPOSTOR_SYSTEM.md`); стенд на 250k–1M |
| M16 PDA (КПК) | IN_PROGRESS (функционально TECHNICALLY_VERIFIED) | `PDA_SYSTEM.md`, `M16PdaTests`, `M16PdaSmokeTests`, `M15_2SmokeTests` (рука, переназначение клавиш) | Перенос на uGUI после утверждения внешнего вида; иконки |
| M17 Audio | IN_PROGRESS | `AudioMix`, `MusicDirector`, `M15_2SmokeTests.RadioDucksTheMusic_*` | Звук каждого инструмента по фазам; акустика помещений; шаги; материалы; демомаршрут; плейтест на слух |
| M18 Industrial Progression | TECHNICALLY_VERIFIED · NEEDS_OWNER_PLAYTEST | `M18ModuleTests`, `EconomyValidationTests.VesselChain_*` | Цифры модулей — гипотеза; рекомендация по топливу (`M15_2_REPORT.md` §M18); модели модулей ждут арта |
| M19 Capsule Redesign (функционально) | IN_PROGRESS | `M19M20StageTests`, рычаг: `M2SmokeTests.PilotConsole_*` | Выбор варианта арта владельцем; модели стадий и сокеты в сцене |
| M20 Mothership Redesign (функционально) | IN_PROGRESS | `M19M20StageTests` (стадии, 15 комнат, требования) | Проходимые интерьеры комнат после выбора арта |
| M21 Quests & Communication | IN_PROGRESS (ядро TECHNICALLY_VERIFIED) | `M21QuestTests`, `M22ExplorationTests` (сигналы), вкладки КПК «Задания» и «Сигналы» | Маркеры на компасе, стратегическая карта, больше заданий, тексты ВЕГА от владельца |
| M22 Space Exploration | IN_PROGRESS (вертикальный срез ядра) | `M22ExplorationTests`, `ExplorationSiteView` (заглушка) | Проходимый интерьер с невесомостью, опасности, фонарь, остальные объекты |
| M23 Story & Narrative | BLOCKED (канон) | `M23_NARRATIVE_MAP.md` | Решение владельца по новым линиям, тексты вступления, голоса |
| M24 Billion Units Endgame | IN_PROGRESS (за флагом) | `M24HarvesterTests`, `EndgameTests` | Интерфейс терминала, решение о семантике глобального счёта |
| M25 Final Balance & Polish | NOT_STARTED | — | После M18–M24 |
| M26 Steam Release Prep | IN_PROGRESS (документы) | `M26_STEAM_RELEASE_PREP.md`, достижения в ядре | Steamworks SDK и аккаунт владельца |

## Отчёты прошлых сессий и их проверка

| Утверждение | Источник | Как проверено |
|---|---|---|
| Исправления P1 из PR #9/#10 | `M14_REGRESSION_TESTS.md` | Независимый просмотр в M15.1; оставшийся бэклог закрыт в M15.2 (кроме тяжёлых объектов и покрытия миграции) |
| Кеш отпечатка устранил фризы автосохранения | `PERFORMANCE_OPTIMIZATION_V2.md` §3 | Подтверждено в M15.1 и в A/B M15.2 |
| 64 FPS на 50k Static (M14.1) | `art/screenshots/m14/stress_after2` | **Опровергнуто как сравнение**: замер сделан на виде, разреженном предыдущими сценариями сбора; A/B не показывает регрессии (`M15_2_REPORT.md`) |

## Автоматизация ревью

Цикл AI-ревью v4: одна недельная задача `SpaceCleanerReviewWeekly` (вс 03:00), см. `AI_COLLABORATION.md`. Первый реальный недельный прогон — 20.12.2026; до него проверены только dry run, блокировки и остановка.

## Ассеты

- **Реестр:** `art/COMPLETE_ASSET_REGISTER.{md,json}`.
- **Статусы:** `art/ASSET_APPROVAL_STATUS.md`.
- **Порядок замены заглушек:** `art/ASSET_INTEGRATION_GUIDE.md`.
- **Решения владельца:** не принималось ни одного.
