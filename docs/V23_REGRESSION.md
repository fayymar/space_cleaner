# V2.3 — регрессионный аудит

**ПК владельца:** GTX 1660 SUPER, Ryzen 7 2700, Unity 6000.3.30f1, DX12.

**Легенда:**
- **PASS** — запущено мной, прошло;
- **FAIL** — запущено, упало (причина указана);
- **NOT RUN** — не запускалось;
- **AUTO-RUN** — прогон бота в сборке через ввод игрока;
- **OWNER** — нужна ручная приёмка.

Автоматические проверки ≠ ручной плейтест.

## 1. Наборы тестов

| Набор | Исходная точка V2.3 (`194b3eb`) | Финальный HEAD | Команда |
|---|---|---|---|
| Core (.NET 8) | 559 / 559 | **576 / 576 PASS** | `dotnet test Tools/DotNet/Tests -c Release` |
| Unity EditMode | 695 / 696 (1 FAIL: `LocalPayload`) | **712 / 713**, 1 FAIL: `LocalPayload` (4 корпуса с ручной подгонкой, раздел 3) | `u.ps1 edit` |
| Unity PlayMode | 132 / 133 (1 SKIPPED: съёмка по запросу) | **140 / 141 PASS, 0 FAIL, 1 SKIPPED** (`CaptureFixedViews` — съёмка по запросу) | `u.ps1 play` |
| Unity Console (ошибки компиляции, исключения в тестовых прогонах) | — | **0 ошибок компиляции, 0 строк исключений** в логах сборки, EditMode и PlayMode | логи |
| Windows x64 | собирается | **PASS**, `Builds/Windows64/SpaceCleaner.exe` | `u.ps1 build` |

**Все Unity-наборы и сборка запускались на коммите `03b4f0a` (финальный код).** Core-тесты — на том же коде. После этого коммиты меняли только документы и кадры.

**Регрессии, найденные финальными прогонами и исправленные до этого HEAD:**
- `Destroy` в режиме редактора при генерации сцены (7 тестов генератора);
- новые ассеты не внесены в реестр `THIRD_PARTY_CREDITS_SKETCHFAB.md`;
- тяжёлый дрон простаивал на слоистом поле (`Drones_AllThreeTypes…`);
- список титров заполнялся только при отрисовке;
- тест сканера не ждал обновления ближнего пула;
- лучевые проверки окон и шлюза в `PassDHullTests` применялись к корпусу, который изнутри скрывается.

## 2. Новые тесты V2.3

| Требование ТЗ (раздел 18) | Тест | Где |
|---|---|---|
| в стартовом слое только мелкий мусор | `StartLayer_HoldsOnlySmallDebris` | Core |
| следующие слои включают предыдущие классы | `EveryLayer_HoldsOnlyItsAllowedSizes_AndEachNextLayerIncludesThePreviousClasses` | Core |
| ровно 100 000 объектов; мусор не дублируется | `World_KeepsExactly100kIds_TheSameComposition_AndEveryRare` (уникальные позиции, 0 пересечений) | Core |
| одинаковый seed — одинаково, разные — разные | `Layers_AreDeterministicPerSeed_AndDifferAcrossSeeds` | Core |
| нет мусора в запрещённых объёмах | `NoDebris_InsideTheShip_TheFurnace_OrTheAirlock` | Core |
| стартовая зона даёт достаточный экономический ресурс | `StartLayer_PaysForTheFirstPurchases_AndTheFirstMassTool` | Core |
| нет блокировки покупки следующего инструмента | `NoSoftlock_ReasonablePlayersReachTheMassTools_OnTheLayeredField`, `Sim_IsDeterministic_HasNoDeadEnd…` | Core |
| магнит учитывает материал | `Magnet_TakesOnlyMetal_EvenWhenTheSizeFits`; PlayMode `Scanner_Highlights…` (магнит: только металл) | Core, PlayMode |
| сканер учитывает текущий инструмент | `Scanner_HighlightsOnlyWhatTheToolInHandTakes_RaresKeepTheirOwnMark_AndClearsWithTheScan` | PlayMode |
| недоступные не подсвечиваются как доступные | `Hover_TintsAnObjectOnlyWhenTheToolInHandCanTakeIt`, `OnlyFreeObjects_AreTakeable_NotReservedHeldOrBurned` | PlayMode, Core |
| редкие сохраняют свою индикацию | там же (`IsLit(rare) == false`, `ScanMarks` — только редкие) | PlayMode |
| подсветка отключается корректно | там же (`LitCount == 0` после сканера) | PlayMode |
| инструменты не берут сквозь препятствия | `LineOfSight_IsBlockedByTheHullAndTheHall_AndClearFromTheAirlock` + проверка видимости у магнита и гравитационного сборщика | PlayMode |
| дроны не конфликтуют с игроком | `OnlyFreeObjects…` (зарезервированное дроном не берётся и не подсвечивается); прежние тесты флота V2.2 (`Fleet_…NeverSharesAPiece`) | Core |
| сохранение восстанавливает состояние свалки | `Save_V22Schema2003_LoadsWithLayout1_AndKeepsItWhenSavedAgain`, `V22Run_ContinuesWithItsOwnLayout_ItsFileIsNeverWritten_AndNewGameUsesTheLayers`, `SaveStore_NeverWritesTheProfilesOfEarlierVersions`, `Save_UnknownLayoutVersion_IsRefused` | Core, PlayMode |
| все объекты доступны для очистки | `Layout_EveryIdIsReachableWithinTheOxygenBudget` (обе раскладки), `Fleet_ClearsTheWholeField…` | Core |
| финал достижим | `Endgame_*`, `Victory_NeedsEveryIdAndAFullTank…`; модель: 1 120 прогонов до 100 % без тупиков | Core |
| состояния Robo Hand (не замена визуальной оценки) | `RoboHand_OneClickPerObject_GrabAnimationNeverBlocksTheNextPickup`, `RoboHand_RestingPose_IsRelaxed_WristsNotRolledEdgeUp` | PlayMode |
| драгоценные компоненты не у старта | `PreciousComponents_AreNeverInTheStartOrSecondLayer` | Core |
| корпус и зал: скрытие в обе стороны; титры | `ApprovedHull_IsCulledFromInside_AndTheHallFromOutside`, `Credits_ListEveryShippedApprovedAsset_AndOpenFromThePauseMenu` | PlayMode |
| контракт внешних моделей: негативные случаи | `Contract_Equipment_…` (200 001 треуг. у «героя» отклоняется, интерьер — «герой», терминал остаётся 10 000) | EditMode |

## 3. LocalPayload (контракт внешних моделей)

**Что нарушалось на исходной точке (8 записей):**
- 3 корпуса, подогнанных вручную: корабль V2.2 и корабль S10 (`af_ship_exterior`), капсула V1 и её ступень;
- 5 моделей техники: дрон-сборщик 47 %, грузовой контейнер 77 %, ранец 46 %, ящик 90 %, терминал 47 % от заменяемой модели.

**Почему не помогло исправление V2.2 R6:**
- оно меняло `ModelImporter.globalScale`, а этот множитель масштабирует корневой Transform, а не меш;
- оверлей рисует меш, тест измеряет меш — ничего не менялось, и в игре эти модели были вдвое меньше.

**Исправлено:**
- размер задаётся при изготовлении меша (`size_factor` в `Tools/ExternalAssets/wave_b_items.json`);
- сборщик оверлея больше не трогает `globalScale` и только сообщает о расхождении.

**Новые модели V2.3:**
- корпус: 187 949 треугольников в LOD0;
- интерьер: 42 172.

Владелец запретил упрощать геометрию без необходимости, а замер показал, что полный корпус стоит ~1 FPS (V23_PERFORMANCE). Поэтому контракт изменён:
- бюджет одиночной модели («героя») 40 000 → 200 000;
- интерьер корабля теперь тоже «герой»;
- **это изменение контракта вынесено на утверждение владельцу**;
- строгость сохранена: 200 001 отклоняется, повторяемое оборудование остаётся с бюджетом 10 000 (негативные тесты).

**Остаются** (финальный прогон на `03b4f0a`):
- корпус V2.2 `Ship_Hull_PD` (69 %) и корпус S10 (122 %). Оба теперь не используются по умолчанию, это альтернативы `@V22`/`@S10` для сравнения;
- капсула V1 (273 %) и её ступень (117 %) — сцена прототипа V1 (`M4_Prototype`).

Это ручная подгонка к дверям и стыковкам; решение владельца из V2.2 пока не принято. Тест не ослаблялся и проблемные модели из проверки не исключались.

**Варианты для владельца:**
1. Удалить неиспользуемые альтернативные корпуса из оверлея.
2. Признать ручную подгонку корпусов допустимой отдельным правилом.

## 4. Аудит систем (ТЗ, раздел 16)

| Система | Чем проверено | Статус |
|---|---|---|
| Генерация 100 000, seed, ID, размерные классы, слои, редкие | Core-тесты раздела 2; исследование 3 × 10 seed | PASS |
| Ledger, резервирование, сбор, хранение, переработка, кредиты, топливо | прежние Core-тесты V2.2 (без изменений логики) | PASS |
| Покупки, улучшения, каталог из одного источника | `Catalog_*`, `ExportedCatalogTable_MatchesTheCoreCatalog`, `Purchase_IsAtomic…` | PASS |
| Контейнеры, буи, 3 типа дронов | прежние Core и PlayMode тесты V2.2; бенчмарк полного флота | PASS |
| Сохранения (схема 2004, раскладка, профили версий) | раздел 2 | PASS |
| Завершение игры | `Endgame_*`, `LastObjects_MarkersAfter95…` | PASS |
| Передвижение, ускорение, кислород, смерть и восстановление | прежние PlayMode-тесты; код V1 не менялся | PASS |
| Ручной сбор, 5 инструментов, подсветка, сканер, магазин, печь | PlayMode V2.2 + V2.3 | PASS |
| HUD, компас, пауза, настройки, локализация RU/EN | PlayMode `NewGame_…TheV1Hud…`; съёмка `26_hud_compass_en` | PASS / OWNER |
| Прогон через ввод игрока: 15/30/60/90 мин | прогоны x1 (V23_ECONOMY, V23_DEBRIS_DISTRIBUTION) | AUTO-RUN |
| Визуал: руки, корабль, интерьер, печь, подсветка, HUD | реальные кадры `docs/art/v23` | AUTO-RUN + OWNER |
