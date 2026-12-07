# Техническая архитектура

Unity 6.3 LTS, URP, C#. Windows x64. Подтвердить точный патч и совместимые пакеты. Input System предпочтителен. Сохранить Assets, Packages и ProjectSettings, .meta и GUID. Не коммитить Library/Temp/Build. Начать обычным Unity GameObject workflow, не вводить ECS/DOTS до профилирования.

Предлагаемые модули: Core (игровые состояния и события), Player (EVA input/motor, кислород, фонарь), Debris (описания, реестр, взаимодействие), Inventory (ёмкость), Recycling (транзакции), Economy (credits, fuel, components), Upgrades (конфигурации), World (секторы/чанки), Automation, Story, Save, UI, Editor, Tests. Минимум глобальных singleton, тестируемая чистая C# логика. Runtime не зависит от UnityEditor.

Масштабирование: детерминированный seed, стабильные идентификаторы сектора/чанка и скоплений, логические long-количества, агрегированные массы, конечный общий объём, активный пул близких объектов. Вдали инстансинг, LOD, отключённая физика, представление скоплений; чанки подгружаются по близости с лимитами. Не хранить запись на каждый болт. Автоматизация применяет транзакции к тем же источникам; исключить двойной учёт и отрицательные количества. Разделять world, carried, recycled; их сумма постоянна. При смерти carried возвращается в мир. При утилизации атомарно меняются inventory/recycled/rewards. Для демонтажа сохраняется эквивалент количества. Использовать long и checked/валидированные операции; прогресс double с защитой от переполнения/NaN. Тестировать границы 1 млрд и выше.

Сохранения: версия схемы, seed, очищенные/изменённые чанки и агрегаты, инвентарь, ресурсы, улучшения, сюжет, позиции; атомарная запись с резервной копией; не перегенерировать удалённый мусор после загрузки. Локальное сохранение, Steam Cloud позднее. Финальный выбор не затирает предфинальный сейв.

Editor: идемпотентный Bootstrap создаёт тестовые ассеты и сцену только в выделенной Generated-папке, настраивает URP, input и build scene list; явное меню и batchmode entry point. Сначала 300 объектов, нагрузочные сценарии отдельно. Профилировать CPU/GPU/память и allocations на реальном ПК перед оптимизацией. Не обещать FPS без измерений.

## Реализовано в M0/M1 (факт, 2026-12-07)
- `SpaceCleaner.Core` (Assets/SpaceCleaner/Scripts/Core): чистый C# без ссылок на UnityEngine (`noEngineReferences`). Тестируется обычным .NET (Tools/DotNet).
  - `DebrisLedger`: каждая единица мусора лежит ровно в одном месте — World, Carried или Recycled; World + Carried + Recycled = Total.
  - `DebrisFieldGenerator`: детерминированное поле мусора от seed (SplitMix64).
  - `Wallet`/`SafeMath`: long и checked-арифметика, отрицательные суммы и NaN отвергаются.
  - `Inventory`, `OxygenTank`, `UpgradeState`.
  - `FlightModel`: гибридная невесомость.
  - `GameSession`: транзакции сбора и атомарной сдачи, гибель, покупка.
  - `SaveSerializer`/`SaveFileStore`: текстовый формат со схемой и контрольной суммой; сожжённый мусор хранится диапазонами id; атомарная запись через tmp → replace плюс .bak.
- `SpaceCleaner.Runtime` (namespace `SpaceCleaner.Gameplay`): представление и связь с Unity.
  - `GameRoot`: единственная точка входа сцены, без глобальных singleton.
  - Игрок: `PlayerController`, `Flashlight`, `PlayerInteractor`.
  - Ввод: `InputSystemPlayerInput`, Input System; actions собираются в коде.
  - Объекты мира: `DebrisField` (GameObject только для 300 тестовых единиц M1), `IncineratorStation`, `UpgradeTerminal`, `OxygenZone`.
  - `HudView` (временный IMGUI), `ProceduralSfx`.
  - `PrototypeWorldBuilder` — один код сборки мира для генератора сцены и для PlayMode-тестов.
- `SpaceCleaner.Editor` (namespace `SpaceCleaner.EditorTools`):
  - `PrototypeSceneGenerator`: идемпотентный, работает только в `Assets/SpaceCleaner/Generated`. Существующие ассеты не перезаписывает; меши обновляет с сохранением GUID; сцену перезаписывает только по явному запросу.
  - `BuildScript`: сборка из командной строки.
  - Меню «Space Cleaner».
- Баланс: `GameBalance` (Core), обёрнутый в ScriptableObject `SpaceCleanerConfig`.
- Масштабирование до миллиарда единиц (агрегаты, чанки) — M4. Сейчас сознательно 300 отдельных объектов.
