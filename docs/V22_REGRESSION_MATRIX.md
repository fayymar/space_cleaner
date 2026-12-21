# V2.2 — матрица регрессий (43 сценария)

ПК владельца: GTX 1660 SUPER, Ryzen 7 2700, Unity 6000.3.30f1, DX12. Коммит и итоговые числа наборов — в V22_FINAL_REPORT.

**Легенда:**
- **PASS** — запущено мной, прошло;
- **FAIL** — запущено, упало (причина указана);
- **NOT RUN** — не запускалось;
- **OWNER** — нужна ручная приёмка;
- **AUTO-RUN** — проверено прогоном автоигрока в сборке (только ввод игрока, x1, если не помечено иначе).

Автоматические проверки ≠ ручной плейтест.

## Итоги наборов (21–22.12.2026)

| Набор | Команда | Результат |
|---|---|---|
| Core (.NET 8) | `dotnet test Tools/DotNet/Tests -c Release` | 559 / 559 PASS |
| Unity EditMode | `u.ps1 edit` | на коммите `0d7ec37`: 695 / 696, 1 FAIL — `LocalPayload` (сценарий 41). На итоговом коммите **NOT RUN**: прогон остановлен из-за нехватки памяти |
| Unity PlayMode | `u.ps1 play` | на коммите `0d7ec37`: 132 / 133 PASS, 0 FAIL, 1 SKIPPED (`CaptureFixedViews` — съёмка по запросу). На итоговом коммите **NOT RUN** |
| Core на итоговом коде | `dotnet test` (22.12, 03:3x) | 559 / 559 PASS |
| Windows x64 сборка | `u.ps1 build` | PASS, `Builds/Windows64/SpaceCleaner.exe` |
| Экономика (модель) | `EconomySim v22 56`, `studies 24` | 1008 + 336 прогонов, 0 тупиков |

## Сценарии

| # | Сценарий | Проверка | Статус |
|---|---|---|---|
| 1 | Новая игра начинается в корабле в центре поля, руки Robo Hand, HUD V1, компас, нигде нет литров | PlayMode `NewGame_StartsInTheShipInTheCentre_WithRoboHands_TheV1Hud_TheCompass_AndNoLitres` | PASS |
| 2 | Вокруг корабля маленькая чистая зона (30 м), за ней плотное поле, мусор близко к печи | `Ship_IsInTheCentre_WithASmallClearZone_AndDebrisCloseToTheFurnace` | PASS |
| 3 | Поле: 100 000 объектов без пересечений, детерминированно по seed, равномерно плотное | `Layout_PlacesAll100kIds…`, `Layout_IsDeterministic…`, `Layout_IsUniformlyDense…` | PASS |
| 4 | Каждый объект достижим в пределах кислорода | `Layout_EveryIdIsReachableWithinTheOxygenBudget` | PASS |
| 5 | Один клик — один объект, мгновенно; крупное — подсказка; полный рюкзак отказывает | PlayMode `Hand_OneClickTakesASmallObjectInstantly…` | PASS |
| 6 | Магнит, сеть, гравитационный сборщик и захват берут каждый своё | PlayMode `Tools_Magnet_Net_Gravity_Grabber_EachTakesWhatItCan` | PASS |
| 7 | Пять инструментов, три типа дронов, буи, контейнеры; нет резака, гарпуна, лебёдки, демонтажника | `FiveTools_ThreeDroneTypes_BuoysAndContainers_NoCutterHarpoonWinchOrDismantler` | PASS |
| 8 | Вместимости в штуках, литров нет ни в одном названии | `Capacities_AreInPieces_NoLitresInAnyName` | PASS |
| 9 | Печь работает из своей зоны, с мусором вокруг; платит кредиты и топливо один раз; не сквозь корпус | PlayMode `Furnace_FromItsZone_WithDebrisAround…` (аудит P1) | PASS |
| 10 | Переработка мгновенная, не зависит от размера партии | `Delivery_PaysCreditsAndFuel_Instantly_ExactlyOnce`, `Delivery_DoesNotDependOnBatchSize…` | PASS |
| 11 | Печь отказывает в чужих или невзятых объектах без побочных эффектов | `Delivery_RefusesPiecesTheCallerDoesNotHold…` | PASS |
| 12 | Единственная ветка печи — доходность ×1–×6 | `Furnace_HasExactlyOneBranch_TheYield…` | PASS |
| 13 | Доходность множит кредиты, не топливо | `Yield_ScalesCredits_NeverFuel` | PASS |
| 14 | Бак 123 000 достижим для любого seed; излишек — 10 кр за единицу, без доходности | `World_HasExactly750Rares…AndTheTankIsReachable…`, `FullTank_OverflowIsConvertedAtTheFixedRate…` | PASS |
| 15 | Ровно 750 редких (480/195/67/8), бонус один раз | `World_HasExactly750Rares_480_195_67_8…`, `RareBonus_IsFixedPerType_PaidOnce…` | PASS |
| 16 | Переполнение кошелька отклоняет транзакцию целиком | `WalletOverflow_RefusesTheWholeTransaction…` | PASS |
| 17 | Каталог: цены строго растут, каждый уровень улучшает, нет требований по типу мусора | `Catalog_PricesAreStrictlyIncreasing…`, `EveryStatLevel_IsAnImprovement`, `Catalog_NoItemRequiresADebrisCategory` | PASS |
| 18 | Покупка атомарна, отказ без денег или без предпосылки | `Purchase_IsAtomic_AndRefusesWithoutFundsOrPrerequisite` | PASS |
| 19 | Экспортированные таблицы = Core (цены и эффекты трёх вариантов) | `ExportedCatalogTable_MatchesTheCoreCatalog…`; формула XLSX = Core (Python, 0 расхождений на 185 уровнях) | PASS |
| 20 | Экономические цели обычного игрока (модель) | `Sim_IsDeterministic_HasNoDeadEnd_AndTheNormalPlayerMeetsTheTargets` | PASS (модель, не плейтест) |
| 21 | Три типа дронов проходят полный цикл в сборке и отрисовываются | PlayMode `Drones_AllThreeTypes_RunTheFullCycle_AndAreDrawn` | PASS |
| 22 | Парк очищает всё поле, платит ровно один раз, без общего захвата | `Fleet_ClearsTheWholeField_PaysExactlyOnce_AndNeverSharesAPiece` | PASS |
| 23 | Сборщики не берут крупное; крупное никогда не режется | `WithoutHeavyDrones_CollectorsLeaveLargeObjects_TheyAreNeverCut` | PASS |
| 24 | Дроны не ждут у печи | `Drones_NeverWaitAtTheFurnace…` | PASS |
| 25 | Дроны облетают корпус и не проходят сквозь него | `Drones_FlyAroundTheHull_NeverThroughIt` | PASS |
| 26 | Дроны не выходят за радиус; без целей отступают | `Collectors_NeverTakeAnythingBeyondTheirSearchRadius`, `IdleDrones_BackOffWhenNothingIsInRange` | PASS |
| 27 | Максимальный радиус каждого типа покрывает всё поле | `MaxDroneRadius_CoversTheWholeField_ForEveryType` | PASS |
| 28 | Улучшения применяются ко всем дронам типа | `Upgrades_ApplyToEveryDroneOfTheType…` | PASS |
| 29 | Контейнер: сборщики разгружаются в него, транспортировщики опустошают в печь, циклов нет | `Collectors_UseAnAnchoredContainer…NoCycles` | PASS |
| 30 | Буй: ставится [B], тянет только металл (мелкий и средний), [E] опустошает; контейнер буксируется и ставится [E] | PlayMode `Buoy_PlacedWithB_PullsMetal…`, `Buoys_PullOnlyMetalSmallAndMedium…`, `Buoys_PlayerTakesUpToFreePieces…` | PASS |
| 31 | Сохранение: груз в рюкзаке восстанавливается там же, ничего не дублируется | PlayMode `Save_WithCargoInTheBackpack_RestoresItWhereItWas…` (аудит P1) | PASS |
| 32 | Сохранение: груз дронов, контейнеров и буёв у держателей, ничего не возвращается в поле | `Save_KeepsDroneCargoContainerAndBuoyHolds…`, `Save_HeldPiecesKeepTheirHolder…` | PASS |
| 33 | Сохранение V2.2 — свой файл (схема 2003); V2.1 и V1 не трогаются | PlayMode `OldV21Save_IsNeverTouched…`, `Save_V21FileIsNeverTheV22Slot…`, `SaveStore_UsesItsOwnFile…` | PASS |
| 34 | Повреждённые и чужие сохранения отклоняются без исключений | `Save_CorruptTruncatedAndForeignData…`, `Ledger_RestoreRefusesInconsistentSnapshots` | PASS |
| 35 | Продолжение после загрузки даёт идентичные итоги | `Save_RoundTrip_ThenContinuing_GivesIdenticalTotals` | PASS |
| 36 | Режим QA выключен без явного флага и отказывается от реального профиля | PlayMode `QaMode_IsOffWithoutTheExplicitFlag…` (аудит P1) | PASS |
| 37 | После 95 % — маркеры последних объектов; финал со статистикой; новая игра — новый seed | PlayMode `LastObjects_MarkersAfter95_Ending_Statistics_AndANewSeed`, `Endgame_*` | PASS |
| 38 | Победа требует все объекты и полный бак, в любом порядке; запуск один раз | `Victory_NeedsEveryIdAndAFullTank_InBothOrders`, `Endgame_RequiresAllIdsAndFullTank_AndIsIdempotent` | PASS |
| 39 | Пост-обработка V1 и стек камер (руки в overlay) активны | PlayMode `PostProcessing_TheV1VolumeAndCameraStack_AreActive` | PASS |
| 40 | Реалистичный прогон только через ввод игрока: x1, 60–90 мин | `v2auto=x1long` (90 мин, x1), 2 прогона | AUTO-RUN: стабильно 90 мин, без падений. Прогон 1 выявил дефект автоигрока (застревал после 60 мин), исправлен; прогон 2 работал всё время. Первый дрон за 90 мин не куплен (V22_FINAL_REPORT, раздел 3) |
| 41 | Контракт внешнего искусства (масштаб ±12 %) | `LocalPayload_WhenBuilt_KeepsFootprintBudgetAndMaterials` | FAIL до исправления (8 дефектов). Исправлены при импорте 5 моделей техники; корпуса — решение владельца. **Повтор после исправления NOT RUN** (прогон остановлен из-за нехватки памяти) |
| 42 | Производительность 10k / 50k / 100k, максимум дронов, ≥ 3 прогона | `v2bench`, по 3 прогона | PASS маршрута (100k: средний 96,3, 1 % low 68,7). Полный флот: 2 из 3 прогонов PASS, 1 прогон — 1 % low 58,0 (ниже порога на 2 FPS). V22_PERFORMANCE |
| 43 | Визуал V1: HUD, руки, компас, плотное поле (кадры) | `V2CaptureDriver`, 27 кадров; сравнение — V22_VISUAL_COMPARISON | AUTO-RUN (кадры) + OWNER |

Ручная приёмка владельца — V22_MANUAL_QA.
