# V2 — инвентаризация компонентов (M0)

База: `46443fc` (Full Pass D, ветка `claude/full-pass-b`). Это **не** продолжение архивного плана M15–M26.
V2 — отдельная сцена `Generated/Scenes/V2_Game.unity` (первая в сборке) с корнем `V2Root`; старый `GameRoot`/`GameSession`
в V2 не создаются и не изменены. Старая сцена `M4_Prototype` осталась в сборке второй (её тесты грузят её по имени).

| Компонент | Решение | Где | Что в V2 (Unity) | Проверка |
|---|---|---|---|---|
| Игрок: полёт/ходьба, камера, ввод | **Keep** | `PlayerController`, `PlayerInputHub` | тот же риг через `PrototypeWorldBuilder.BuildPlayerRig` | PlayMode V2 |
| Кислород | **Keep** (контракт не менялся) | `OxygenTank`, `OxygenZone` | ёмкость = стат магазина (старт 120 с), расход/пополнение/пороги из `GameBalance`; пополнение в воздухе корабля (капсулы нет); при нуле груз возвращается в поле | PlayMode V2 |
| Robo Hand | **Keep / Adapt** | модель рук не менялась | медленный универсальный путь: любой размер, откалывание частей по объёму скафандра | PlayMode V2, Core |
| Магнит | **Adapt** | `V2Root.Tools` | тянет до `MagnetPull` кусков ≤ `MagnetMaxLiters` в конусе | вручную NOT RUN |
| Резак | **Adapt**: один клик | `V2Root.Tools` | мгновенный разрез ≤ предела, перезарядка, части сохраняют ценность/топливо | Core (разрез), вручную NOT RUN |
| Гравитационный сборщик | **Adapt** | `V2Root.Tools` | группа вокруг точки прицела в свой контейнер, выгрузка в печи | вручную NOT RUN |
| Буксируемый контейнер + компрессор | **Adapt** (без лебёдки) | `V2Container` | следует за скафандром, принимает то, что не влезло, паркуется у печи; ёмкость × сжатие | вручную NOT RUN |
| Гарпун + лебёдка, сеть, шредер | **Retire** в V2 | старый `ToolController` | в V2 не создаются, в магазине V2 их нет | тест сцены V2 |
| Магнитные буи | **Keep — НЕ СДЕЛАНО** | старый `IndustryView` | в каталоге V2 нет позиции; нужна экономика буёв (M1) | открыто |
| Капсула, стыковка, автопилот, карта секторов | **Retire** | старые `CapsuleVessel`, `PilotConsole`, `StrategicMapScreen` | не создаются; док корабля удаляется при сборке V2 | PlayMode V2 |
| Квесты, сюжет о дочери, исследования, таланты | **Retire** | `StoryDirector`, `Quests`, `Research` | не создаются | PlayMode V2 |
| Корабль (корпус прохода D) | **Keep**, корпус неизменен | `BuildMotherShip`, `ArtDressing.DressShip` | на краю поля; шлюз открыт в космос; снаружи — модуль печи и контейнер | кадры `docs/art/v2` |
| Стадии корпуса I–IV, отсек переработки | **Disable** в V2 | `ShipStageArt`, `ProcessingBayView` | не ставятся (корпус неизменный) | — |
| Небо, Земля, освещение, музыка, шаги, акустика | **Keep** | `EnvironmentArt`, `GraphicsPresets`, `AmbientMusic`, `Footsteps`, `RoomAcoustics` | подключены без `GameRoot` | кадры |
| Мусор: модели и LOD | **Keep** | `ArtLibrary`, `DebrisField.MeshFor` | 8 типов старой библиотеки по категориям V2; дальний слой — упрощённые формы | кадры |
| Стример секторов | **Retire / Adapt** | `SectorStreamer` | заменён `V2FieldView` (ближний пул + кэш ячеек 40 м) | замеры `docs/V2_PERFORMANCE.md` |
| Сканер | **Adapt** | `V2Hud.Scan` (T) | метки редких рядом; в последнем 1 % — ближайшие остатки | вручную NOT RUN |
| HUD/PDA | **Adapt** (стиль сохранён) | `UiTheme`, `UiText` | новый `V2Hud` в голографической теме; PDA в V2 не используется (решение владельца) | кадры |
| Магазин | **Replace** | `V2Hud.DrawShop` + `V2ShopTerminal` | 4 категории, карточки, атомарные покупки (Core) | PlayMode V2 |
| Дроны | **Adapt** | `V2DroneFleet` (Core) + `V2DroneView` | модели старой фабрики, позиции из Core | Core; вид NOT RUN |
| Сохранения | **Separate** | `V2SaveStore` | `persistentDataPath/V2/space_cleaner_v2_slot0.sav`, схема 2001; старый файл не читается и не пишется | Core + PlayMode V2 |
| Финал | **New** | `V2Cutscene`, `V2Hud.DrawResult` | ≈14 с, пропуск, запись результата, новый сид | PlayMode V2 |
| `ExternalArtOverlayTests.LocalPayload` | красный на базе | EditMode | не менялся; решение владельца | EditMode |
