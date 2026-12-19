# Мастер-план M15–M26: статус на конец прохода D

Дата: 19.12.2026. Ветка `claude/full-pass-b` (PR №20, черновой). Исходный SHA прохода D — `1b0b644`; итоговый — в `FULL_PASS_D_REPORT.md`.

## Как читать таблицу

Статусы те же, что в `IMPLEMENTATION_STATUS.md`:
- **NOT_STARTED**;
- **IN_PROGRESS**;
- **BLOCKED**;
- **TECHNICALLY_VERIFIED** — проверено автотестами и сборкой;
- **NEEDS_OWNER_PLAYTEST**;
- **ACCEPTED** — только после приёмки владельцем.

Приёмок владельца не было, поэтому ACCEPTED не стоит ни у одного этапа (OWNER_ACCEPTED = 0).

Источник доказательства указан у каждого результата:
- **авто** — автотест;
- **сборка** — Windows-сборка;
- **runtime** — прогон собранной игры (кадры, логи);
- **профиль** — стресс-замер;
- **статика** — чтение кода.

Ручного плейтеста в проходе D не было.

Тесты на итоговом коде — в `FULL_PASS_D_REPORT.md` §5. Наличие кода не считается доказательством.

| ID | Требование (кратко) | Статус | Связанные файлы | Коммиты | Автотесты | Результат | Визуальные доказательства | Ограничения | Ручная приёмка | Осталось |
|---|---|---|---|---|---|---|---|---|---|---|
| M15.1 | Стабилизация и UX: компас, подсказки, флажки, уведомления, почта | TECHNICALLY_VERIFIED · NEEDS_OWNER_PLAYTEST | `UI/HudCanvas*.cs`, `UI/OrbitalCompass*` | 09a2011, 10e2f78 | `CompassTests`, `M15HudIndicatorTests`, `M15SmokeTests` | авто: зелёные | `art/full_pass_d/` (кадры compass), `art/screenshots/m15_m16/` | — | да: компас и подсказки на вид | приёмка |
| M15.2 | Стабилизация и производительность | TECHNICALLY_VERIFIED | `World/SectorStreamer.cs`, `Game/GameRoot.cs` | f23d1ce | `M15_2RegressionTests`, `M15_2SmokeTests` | авто: зелёные | — | 60 FPS только на 10 тыс. объектов (`FULL_PASS_D_PERFORMANCE.md`) | нет | см. M15.3 |
| M15.3 | Адаптивный рендер мира (кольца, LOD, impostors) | IN_PROGRESS | `World/SectorStreamer.cs`, `World/DebrisPiece.cs` | 2f14a8d | `M14Tests`, стресс-зонд | профиль: см. `FULL_PASS_D_PERFORMANCE.md` | — | цели 60 FPS на 50 и 100 тыс. не достигнуты: главный поток (скрипты LateUpdate, отправка инстансов) | нет | impostors крупных объектов; перенос кольца на BatchRendererGroup — варианты в отчёте о производительности |
| M16 | КПК | IN_PROGRESS (функционально TECHNICALLY_VERIFIED) | `UI/HudView.Pda*.cs`, `Tools/ToolViewModel.cs` | b68f5a5, 1e9dd24 | `M16PdaTests`, `M16PdaSmokeTests`, `Owner16PdaTests` | авто: зелёные | `art/full_pass_d/` (кадры m16) | IMGUI-разметка | да: читаемость на запястье | перенос на uGUI после утверждения вида |
| M17 | Звук | IN_PROGRESS | `Audio/*.cs`, `Resources/Sfx/*` | f428400, da90df9 | `Owner16AudioTests`, `RecordedSfxTests`, `FootstepsAndAcousticsTests` | авто: зелёные | — | на слух не проверено | да: прослушивание `-sc-sfx-ab` | материалы поверхностей, демомаршрут |
| M18 | Промышленные модули переработки | TECHNICALLY_VERIFIED · NEEDS_OWNER_PLAYTEST | `Core/Processing*`, `World/ProcessingBayView.cs` | f23d1ce, 9617509, 7ea0f6f | `M18ModuleTests`, `Owner16ProcessingTests`, `ProcessingBayTests` (D) | авто: зелёные; D: отсек = установленные модули, без дублей, QA-флаги не действуют в игре | `art/full_pass_d/fpd_*bay*` | баланс модулей — гипотеза | да: отсек на вид | — |
| M19 | Капсула: стадии, корпус, кабина | IN_PROGRESS (D: новый корпус по умолчанию) | `Art/ArtDressing.cs`, `Interaction/CapsuleHatch.cs`, `Tools/ExternalAssets/wave_pd_hulls.json` | f428400, da90df9, D-коммиты | `M19M20StageTests`, `ArtV1CapsuleStageTests`, `PassDHullTests`, `M2SmokeTests`, `A12SmokeTests` | авто: см. отчёт; корпус охватывает кабину, открыт только в окне и люке | `art/full_pass_d/fpd_01..06` | интерьер кабины — прежний (Asset Factory) | да | приёмка корпуса и стадий |
| M20 | Корабль-база: корпус, зал, коридор, стадии | IN_PROGRESS (D: новый корпус по умолчанию) | те же + `World/PrototypeWorldBuilder.cs` | те же | `M19M20StageTests`, `PassDHullTests`, `StageArtCullingTests` | авто: корпус, стадии и отсек не заходят в зал и коридор | `art/full_pass_d/fpd_07..11, 20..26` | двигателей нет (готовой модели нет — GAP); 15 комнат из плана не построены | да | двигатели, комнаты после выбора владельца |
| M21 | Задания и связь | IN_PROGRESS (ядро TECHNICALLY_VERIFIED) | `Core/Quests/*`, `UI/HudView.Pda*` | f23d1ce, 10e2f78 | `M21QuestTests`, `Owner16QuestTests`, `Owner16MailTests` | авто: зелёные | — | тексты — черновик (`QUESTS_SIGNALS_PROPOSAL_C.md`) | да: тексты | согласование текстов |
| M22 | Исследование объектов («Пустельга-4») | IN_PROGRESS (вертикальный срез TECHNICALLY_VERIFIED) | `World/ExplorationPodBuilder.cs`, `World/ExplorationSiteView.cs`, `Core/Quests/Exploration.cs` | da90df9, 7ea0f6f | `M22ExplorationTests`, `ExplorationPodTests` (D: 14 находок без пересечений) | авто: находки берутся один раз и после загрузки | `art/full_pass_d/fpd_12..16` | один объект из 19 по плану | да: сценарий 4 в `FULL_PASS_D_MANUAL_QA.md` | остальные объекты |
| M23 | Сюжет и озвучка | BLOCKED (канон) | `docs/M23_NARRATIVE_MAP.md` | — | — | — | — | ждёт решений владельца | — | решения по линиям, голоса |
| M24 | Эндгейм «миллиард единиц» | IN_PROGRESS (за флагом) | `Core/Endgame*`, `World/EndgameView.cs` | f23d1ce | `M24HarvesterTests`, `EndgameTests` | авто: зелёные | — | харвестеры Mk I–III без моделей (GAP) | — | интерфейс терминала, модели |
| M25 | Финальный баланс | NOT_STARTED | — | — | `EconomyValidationTests` (модель) | — | — | после M18–M24 | — | — |
| M26 | Подготовка к Steam | IN_PROGRESS (документы) | `docs/M26_STEAM_RELEASE_PREP.md`, `Platform/*` | — | `PlatformBridge` в ядре | — | — | нет SDK и аккаунта | — | Steamworks владельца |

## Сквозные требования проходов B–D

| Требование | Статус | Доказательство |
|---|---|---|
| Руки Robo Hand (утверждённая модель) | TECHNICALLY_VERIFIED · NEEDS_OWNER_PLAYTEST | `ea_robohand.py`, кадры `hands_*` (runtime), FOV 60/100 и 21:9 |
| Готовые ассеты, лицензии, титры | TECHNICALLY_VERIFIED | `CreditsCatalogTests`, `SelectedAssetMapTests`, проверка титров в сборке |
| Тест бюджета внешних моделей | BLOCKED (решение владельца) | `docs/qa/overlay_contract_audit.md`: контракт написан для мусора, 12/12 записей мусора проходят, техника — нет |
| DX11 / DX12 | TECHNICALLY_VERIFIED (замеры), API по умолчанию не менялся | `FULL_PASS_D_PERFORMANCE.md` §DX |
