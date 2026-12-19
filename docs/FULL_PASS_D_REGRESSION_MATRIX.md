# Полный проход D — матрица регрессионного аудита

Аудит проведён на ветке `claude/full-pass-b` с исходного SHA `1b0b644`. Итоговый SHA и общие результаты тестов — в `FULL_PASS_D_REPORT.md`.

Источники доказательств:
- **авто** — EditMode / PlayMode / Core-тест, имя указано;
- **runtime** — прогон собранной игры (кадры, лог плеера);
- **профиль** — стресс-зонд;
- **статика** — чтение кода, файл и строки;
- **ручной** — плейтест, в проходе D не проводился.

Статусы проверки:
- **проверено** — есть доказательство, дефектов нет;
- **исправлено** — найден подтверждённый дефект, исправлен, есть тест;
- **риск** — дефект не подтверждён, но возможен, нужен ручной сценарий;
- **не проверено** — так и записано.

## 1. Игровой процесс

| Подсистема | Статус | Доказательство | Замечания |
|---|---|---|---|
| Сбор мусора (руки, загрузка в трюм) | проверено | авто: `M2Tests`, `M3Tests`, `MagnetLockTests`, `MagnetLockPlayTests`; runtime: стресс MassCollect (40 подборов/с) | — |
| Инструменты: магнит, резак, лебёдка (гарпун), гравитационный сборщик, сеть, сканер | проверено | авто: `M13Tests`, `M13PlayTests`, `M13RegressionTests`, `M14Tests`; runtime: кадры `hands_*`, `m13_*` | ручной гарпун отдельно не моделирован — используется лебёдка M13 (GAP из прохода C) |
| Физика объектов | проверено | авто: `WorldAndMovementTests`, `M13RegressionTests` | — |
| Перемещение игрока (невесомость / гравитация) | проверено | авто: `M2SmokeTests`, `PrototypeSmokeTests` | — |
| Управление капсулой, автопилот, рычаг | проверено | авто: `M2SmokeTests.PilotConsole_*`, `A12SmokeTests` | — |
| Стыковка с новым корпусом | исправлено / проверено | авто: `PassDHullTests.HatchAndDocking_FollowTheHull`, `GeneratorTests`, `A12SmokeTests`; runtime: `fpd_20/21` | плоскость стыковки следует за корпусом: 3,0 м вместо 2,22 м |
| Люк капсулы (выход и вход через портал) | исправлено | авто: `M2SmokeTests.CapsuleCabin_WallsHold_AndTheHatchLetsYouOut` поймал первый вариант портала; `PassDHullTests` проверяет проход тела 0,7 × 1,8 м | — |
| Взаимодействие с кораблём (терминалы, лаборатория, стол) | исправлено | статика + авто `ColliderMeshImportTests`: у лаборатории, станции и судна в сборке не было коллизии (меш без Read/Write) | найдено по логу плеера |
| Грузовые контейнеры | проверено | авто: `M13Tests` (контейнер, буксир); runtime: `m13_50/51` | — |
| Переработка (капсула: сжигатель; корабль: модули) | проверено | авто: `M18ModuleTests`, `Owner16ProcessingTests`, `ProcessingBayTests` | — |
| Автоматизация, дроны | проверено | авто: `M13Tests`, `M14Tests`; профиль: ToolsAndDrones (5/5 дронов заняты) | — |
| Магнитные буи | проверено | авто: `M13Tests`; runtime: `m13_10_beacon_gathering` | в логе стресс-зонда «beacon could not be restored» — ожидаемо: песочница без секторов прошлой сессии |
| Измельчители | проверено | авто: `M13Tests`; runtime: `m13_90_shredder` | — |
| Улучшения оборудования | проверено | авто: `M5Tests`, `M13ProgressionTests` (модель достижимости) | — |
| Задания | проверено | авто: `M21QuestTests`, `Owner16QuestTests` | тексты — черновик |
| Радиосигналы | проверено | авто: `M22ExplorationTests.Sos_IsHeardOnce_*` | — |
| Исследовательские объекты («Пустельга-4») | исправлено | авто: `ExplorationPodTests` (14 находок без пересечений), `M22ExplorationTests.Finds_AreTakenOnce_EvenAcrossSaveAndLoad` | ошибка с одинаковыми координатами в коде подтверждена; в текущем контенте не проявлялась (1 сюжетная + 1 обычная находка) |

## 2. Экономика

| Подсистема | Статус | Доказательство | Замечания |
|---|---|---|---|
| Начисление и продажа ресурсов | проверено | авто: `GameSessionTests`, `M3Tests`, `EconomyValidationTests` | численный баланс не менялся |
| Покупка оборудования, улучшения | проверено | авто: `M5Tests`, `M13Tests`, `M18ModuleTests.Install_FollowsPrerequisites_AndCostsExactlyOnce` | — |
| Награды заданий и находок | проверено | авто: `M21QuestTests`, `M22ExplorationTests` (один раз, после загрузки тоже) | — |
| Отрицательные значения, переполнение | проверено | авто: `M12Tests`, `M24HarvesterTests`, `EndgameTests` (long-счётчики) | — |
| UI = runtime | проверено | авто: `M15HudIndicatorTests`, `M16PdaSmokeTests` | — |

## 3. Сохранения

| Подсистема | Статус | Доказательство | Замечания |
|---|---|---|---|
| Совместимость и миграции | проверено | авто: `SaveTests`, `M11Tests.OldConfig_*`, `M13Tests.OldConfig_Migrates_WithEquipmentAndTechnologies`, `M14Tests` (раскладка секторов и id), `M16PdaTests.OldSave_WithoutThePdaKey_*`, `A12SmokeTests` (старая поза стыковки) | — |
| Повреждённое сохранение, резервная копия | проверено | авто: `SaveTests.DamagedText_IsDetectedByChecksum`, `FileStore_WritesAtomically_AndFallsBackToBackup`, `NewerSchema_IsRejected` | — |
| Оборудование, модули, стадии | проверено | авто: `M18ModuleTests.Modules_SurviveSaveAndLoad_*`, `M19M20StageTests.Stages_AreDerived_*` | — |
| Секторы и мусор | проверено | авто: `SaveTests.RecycledDebris_IsStoredAsCompactRanges_*`, `M12Tests` | — |
| Исследовательские объекты | проверено | авто: `M22ExplorationTests.Finds_AreTakenOnce_EvenAcrossSaveAndLoad` | — |
| Новая игра после загрузки | проверено | авто: `ProcessingBayTests` (новый источник состояния), `GameSessionTests`; статика: `GameRoot.StartSession` сбрасывает подписки и окна | — |
| Пристыкованная капсула из старого сохранения | проверено / риск | статика: `GameRoot.StartSession` ставит капсулу по `CapsulePlace` (`DockPose`) после `EnsureRuntimeHelpers`, то есть уже в новую точку стыковки | игрок, сохранившийся вплотную к люку, после загрузки окажется на 0,78 м глубже в портале. При перекрытии со стеной срабатывает `PoseNeedsRescue`. Нужен ручной сценарий 8 |

## 4. Интерфейс и управление

| Подсистема | Статус | Доказательство | Замечания |
|---|---|---|---|
| HUD, горизонтальный компас | проверено | авто: `CompassTests`, `Owner16CompassTargetTests`, `M15SmokeTests`; runtime: кадры `c0*` | — |
| Мини-карта / стратегическая карта | проверено | авто: `M12UnityTests`, `M12SmokeTests` | — |
| КПК | проверено | авто: `M16PdaTests`, `M16PdaSmokeTests`, `Owner16PdaTests`; runtime: кадры `m16_*` | читаемость оценивает владелец |
| Инвентарь, терминалы, меню, настройки | проверено | авто: `M4SmokeTests`, `DisplaySettingsTests`, `Owner16SettingsPersistenceTests` | — |
| Горячие клавиши, переназначение | проверено | авто: `InputBindingTests` | — |
| Блокировка управления при открытых окнах | проверено | авто: `M15_2SmokeTests`, `InputBindingTests` | — |
| Локализация RU/EN | проверено | авто: `UiTextAuditTests`, `Owner16IntroTextTests`; runtime: кадры RU и EN | — |
| Разрешения и соотношения сторон | проверено | авто: `DisplayRulesTests`; runtime: кадры рук 21:9 и FOV 60/100 | — |

## 5. Архитектура

| Подсистема | Статус | Доказательство | Замечания |
|---|---|---|---|
| Статическое состояние | исправлено | статика: полный список изменяемых static в `Scripts/Runtime` просмотрен; QA-переключатели (`ForcedCount`, `ForcedStage`) изолированы в `QaOverrides`; авто: `ProcessingBayTests.QaOverrides_AreIgnoredInNormalPlay`, `ProductionCode_DoesNotSwitchQaModeOn` | остальное — кэши темы UI и ресурсов, они не зависят от игры |
| QA-код в production | проверено | статика: `ArtCaptureDriver`, `M14StressProbe`, `DisplayQaDriver` запускаются только по аргументам командной строки; панель QA — только в сборке `SC_QA` | — |
| Подписки и отписки событий | проверено | статика: `GameRoot.StartSession` → `Unsubscribe()` перед новыми подписками | — |
| Порядок инициализации | проверено | статика: `EnsureRuntimeHelpers` (одевание, люк, точка стыковки) до установки позы капсулы | — |
| Поиск объектов в рантайме | проверено | статика: `Find*ObjectsByType` только в QA-драйверах и одноразовой настройке света | — |
| LINQ в горячих участках | проверено | статика: в `Scripts/Runtime` нет `using System.Linq` | — |
| Старый Input Manager | проверено | статика: вызовов `Input.Get*` нет (только Input System) | — |
| Повторная установка компонентов | проверено | авто: `ProcessingBayTests`, `ArtV1CapsuleStageTests`, `StageArtCullingTests` (идемпотентность) | — |
| Импорт ассетов (Read/Write для коллайдеров) | исправлено | авто: `ColliderMeshImportTests` | — |
| Инструменты ассетов (Blender) | исправлено | runtime: кадры d3 → d4 | потеря масштаба у многообъектных пакетов; белые детали при повторном импорте пакета; пропуск файла `.bin` |

## 6. Производительность и стабильность

См. `FULL_PASS_D_PERFORMANCE.md`.

## 7. Не проверено

- Ручной плейтест: все сценарии `FULL_PASS_D_MANUAL_QA.md`.
- Звук на слух.
- Сессия дольше 6 сценариев стресс-зонда (длительная игра — только ручной сценарий 7).
- Steam-сборка: SDK не подключён.
