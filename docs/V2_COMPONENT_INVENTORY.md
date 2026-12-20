# V2 — инвентаризация компонентов (M0)

Источник: обследование репозитория в начале сессии (база `46443fc`, ветка `claude/full-pass-b`). Это **не** продолжение старого roadmap.
Статус «Unity» = изменено ли в Unity-слое. В этой сессии Unity Editor недоступен, поэтому старый Runtime **не менялся** (кроме охраняемого заготовкой `V2RuntimeBootstrap`).

| Компонент | Решение плана | Где живёт сейчас | Что сделано в V2 | Unity-слой |
|---|---|---|---|---|
| Robo Hand | Keep | `Scripts/Runtime` (инструменты), `EquipmentDefaults` | Статы руки — в `V2Stat.Hand*` (каталог) | не менялся |
| Магнит | Keep / Adapt (радиус, мощность) | Runtime/Core equipment | `V2Stat.Magnet*`, ветки `magnet`, `magnet_power` | не менялся |
| Буксируемый контейнер + компрессор | Keep / Adapt | Core `DebrisLedger`, Runtime `ContainerTool` | `container`, `compressor`; в леджере состояние `InContainer` | не менялся; **зависит от `winch_1`** (`EquipmentDefaults.cs:62,70`) — нужно перепривязать |
| Магнитные буи | Keep | Runtime | не затронуты | не менялся |
| Гравитационный сборщик (пакет в контейнер) | Keep / Adapt | Runtime | `gravity*` ветки, `GravityCapacityL` | не менялся |
| Резак (`cutter`) | Adapt: один мгновенный клик | Core/Runtime | `V2Ledger.TryCut` (сохранение кредитов/топлива/объёма, ≥1 ед.) | **не реализовано** в Unity |
| Гарпун + лебёдка (`ToolKind.Winch = 3`, `WinchTool.cs`) | Retire | Runtime | — | **не удалено** (единый инструмент; удалять нельзя без перенумерации — запрещено, см. сохранения) |
| Капсула (кислородная зона/спавн) | Retire → корабль | Runtime | — | **не перенесено** |
| Карта секторов, `SectorStreamer`/`SectorLayout` | Retire / Adapt под одно поле | Core+Runtime | `V2FieldLayout` (одно поле, чанки 20 м) | не менялся |
| Квесты, сюжет «дочери», таланты, исследования | Retire | Core/Runtime | не используются V2 (`V2Game` их не знает) | **не удалены** |
| Сканер / подсветка | Keep (поиск остатков) | Runtime | не затронуты | не менялся |
| Кислород и движение | **Не менять** | Core/Runtime | `V2Stat.OxygenSec = 120` (контракт), проверка достижимости в тесте плотности | не менялся |
| Сохранения (legacy v7, `space_cleaner_slot0.sav`) | Не трогать | Core `SaveGame*` | V2: `space_cleaner_v2_slot0.sav`, схема 2001, отказ на legacy-имя | не менялся |
| `ProgressionModel.cs` (старый симулятор) | Retire (допущения о секторах/исследованиях) | Core | заменён `V2EconomySim` | не менялся |
| `GameSession` (god object, 17 partial, ~8.8k строк) | Не расширять | Core | V2 — отдельный `V2Game`, не наследует | не менялся |
| `ExternalArtOverlayTests.LocalPayload` (красный на базе) | Не ослаблять без решения владельца | EditMode | не трогал | NOT RUN |

## Новые модули V2 (все — чистый C#, `Core/V2`, проверяются dotnet-харнессом)

`V2Units`, `V2DebrisTypes`, `V2WorldGenerator`, `V2Ledger`, `V2Furnace`, `V2Shop`, `V2EconomySim`, `V2FieldLayout`, `V2Game` (+ эндгейм, метр), `V2Save`, `V2Drones`.
Тесты: `Assets/SpaceCleaner/Tests/EditMode/Core/V2/*`. Подробно — `docs/V2_ARCHITECTURE.md`, `docs/V2_REGRESSION_MATRIX.md`.
