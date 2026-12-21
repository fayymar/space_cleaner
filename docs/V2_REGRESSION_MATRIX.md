# V2.1 — матрица регрессий

> **Заменено V2.2 (22.12.2026).** Документ сохранён как история V2.0/V2.1. Где он расходится с V2.2 (литры, резак, корабль на краю, старые цены и состав дронов), действует: V22_REGRESSION_MATRIX.md.

Код проверки: коммит **`4029ef5`** (ветка `claude/gameplay-rework-v2`), ПК владельца: GTX 1660 SUPER, Ryzen 7 2700, Unity 6000.3.30f1, DX12.
Легенда: **PASS** — запущено мной, прошло; **FAIL** — запущено, упало (причина указана); **NOT RUN** — не запускалось;
**OWNER** — нужна ручная приёмка. Автоматические прогоны ≠ ручной плейтест.

## Итоги наборов
| Набор | Команда | Результат |
|---|---|---|
| Core (.NET 8, roll-forward) | `dotnet test Tools/DotNet/Tests -c Release` | **550 / 550 PASS** (база V2.0 — 538) |
| Unity EditMode | `u.ps1 edit` | **686 / 687**: 1 FAIL — `ExternalArtOverlayTests.LocalPayload` (8 дефектов масштаба моделей техники в локальном наборе, см. ниже) |
| Unity PlayMode (весь) | `u.ps1 play` | **131 / 132**, 0 FAIL, 1 SKIPPED (`ArtScreenshotCapture.CaptureFixedViews` — съёмка по запросу) |
| PlayMode V2 (10 тестов) | `u.ps1 playf=V2PlayTests` | **10 / 10 PASS** |
| Windows x64 сборка | `u.ps1 build` | PASS (см. отчёт) |
| Экономика (модель) | `EconomySim v21 / upgrade-impact / lab-eval / drone-bench` | 4 × 315 прогонов + калибровка; 100 % доходят до финала |
| Автоигрок в сборке, бенчмарки | `u.ps1 v2auto=… / v2bench=…` | см. `V2_STABILIZATION_REPORT.md` §5–6 |

## Модули
| Модуль | Контракт V2.1 | Тесты | Статус |
|---|---|---|---|
| Печь | мгновенная атомарная переработка; нет очереди/скорости/вместимости; отказ только для чужого/невзятого куска, без побочных эффектов | `V2LedgerTests.Delivery_PaysCreditsAndFuel_Instantly_ExactlyOnce`, `…DoesNotDependOnBatchSize_HugeBatchIsAcceptedInOneCall` (5 000 шт.), `…RefusesPiecesTheCallerDoesNotHold…`, `WalletOverflow_RefusesTheWholeTransaction…`, PlayMode `Unload_IsProcessedInTheSameFrame…` | PASS |
| Каталог печи | единственная ветка — доходность (10 уровней), нет `furnace_fuel/speed/capacity`, нет других Furnace-статов | `V2ShopTests.Furnace_HasExactlyOneBranch_TheYield…` | PASS |
| Доходность | множит обычные кредиты и редкий бонус, не топливо | `Yield_ScalesCredits_NeverFuel`, `RareBonus_IsFixedPerType_PaidOnce_AndMultipliedByCreditYield` | PASS |
| Топливо | бак 123 000 ≤ гарантированных 123 840 (Validate), резка сохраняет топливо, бак всегда полон после 100 % | `World_HasExactly750Rares…AndTheTankIsReachableForAnySeed` (12 сидов), `BurningEveryOriginal_PaysBasePlusRaresPlusOverflow_AndFillsTheTank`, `SplitRewards…` (300 проб) | PASS |
| Излишки топлива → кредиты | фиксированный курс, без доходности, ровно один раз, без переполнения | `FullTank_OverflowIsConvertedAtTheFixedRate_WithoutYield…`, `Overflow_WithZeroRate…`, PlayMode финал (`OverflowCreditsCents > 0`) | PASS |
| Редкие | ровно 750 = 480/195/67/8, бонус один раз (с последним фрагментом), 4 своих модели | `World_HasExactly750Rares…`, `Cutting_…RareBonusIsPaidOnlyWithTheLastPart`, PlayMode финал (`RareCount == 750`) | PASS; вид моделей — OWNER |
| Резка / фрагменты | сумма кредитов/топлива/объёма сохраняется; оригинал засчитывается после всех частей | `Cutting_ConservesBase…`, `HandSlowPath…` (Core и PlayMode) | PASS |
| Финал | 100 % И полный бак; 99 999 + бак ≠ победа; бак без 100 % ≠ победа; запуск один раз; новая игра — новый seed | `Endgame_…`, `Victory_NeedsEveryIdAndAFullTank_InBothOrders`, PlayMode `Ending_…` | PASS |
| Сохранения | схема 2002 (бонус редких, вклад игрока/автоматики, буи); «в полёте» → InWorld; повторной переработки нет; V2.0 (2001) отклоняется и копируется; V1 не трогается | `Save_*` (Core), PlayMode `Save_UsesTheV2ProfileOnly…`, `OldV20Save_IsRefused_KeptAsACopy…` | PASS |
| Буи | покупка, установка инструментом (слот 5), притяжение в трюм в радиусе, не сжигают, [E] забрать, транспортёры опустошают, позиции сохраняются | `Buoys_PullDebris…`, `Buoys_PlayerTakesUpToFreeVolume…`, PlayMode `Buoys_PlaceWithTheTool…` | PASS |
| Дроны | 3 типа, полный цикл в сборке, не ждут у печи, нет двойного захвата, отступ при пустом поиске, радиус ≤ 330 м покрывает поле | `Fleet_ClearsTheWholeField…`, `Drones_NeverWaitAtTheFurnace…`, `IdleDrones_BackOff…`, PlayMode `Drones_AllThreeTypes_RunTheFullCycle…` | PASS |
| Каталог | цены растут, каждый уровень улучшает, нет требований по типу мусора, кислород 3 уровня | `EveryStatLevel_IsAnImprovement`, `Catalog_*`, `Oxygen_HasThreeLevels…` | PASS |
| Экономические цели (модель) | медианы 9 сидов: 4–6 ч, 1-я покупка 3–5, 1-й дрон 45–60, автоматизация 80–90 %, последняя покупка ≥ 90 % | `Sim_IsDeterministic_AndFinishesInTargetBand` | PASS (модель, не плейтест) |
| Контракт искусства | мусор — строгий; техника — бюджеты по роли, нормали необязательны, но не поддельные; отрицательные тесты | `Contract_Debris_KeepsTheStrictRules`, `Contract_Equipment_…` PASS; `LocalPayload` **FAIL** (масштаб 8 моделей техники: корпус корабля 69 % и 122 %, капсула 273 %, ступень 4 — 117 %, дрон-сборщик 47 %, контейнер 77 %, рюкзак 46 %, терминал 47 %) | частично; решение — пересобрать набор с заданным размером |
| Старое V1 | капсула/квесты/сектора/гарпун/лебёдка не активны в V2 | `World_IsOneField…WithoutCapsuleOrLegacyRoot`, `V2SceneTests` | PASS |
| Кислород, полёт, управление | без изменений | старые EditMode/PlayMode | PASS (наборы целиком) |
| QA-функции в обычной игре | автоигрок/бенчмарк/съёмка включаются только аргументами командной строки | код `Boot()` каждого драйвера | PASS (проверка кода); OWNER — обычный запуск |
| RU/EN | новые строки V2.1 в `V2Text` на двух языках | — | NOT RUN автоматически; OWNER |
| Полный прогон новой игры до финала в сборке (автоигрок, без начислений) | 100 % И бак, кат-сцена, итоги | `docs/qa/v21/auto_f2_full` | **PASS** за 229,7 игровых мин (×10); темп 4–6 ч и автоматизация 80–90 % для бота **не выполнены** (3,8 ч, ≈ 49 %) |
| Эквивалентность ×10 и ×1 для бота | — | `auto_f1_eqx1/eqx10` | **FAIL**: при ×1 бот застревает у геометрии; правила от ×10 не зависят |
| Ручной плейтест 4–6 ч | — | `V2_MANUAL_QA.md` | **NOT RUN — OWNER** |
