# Следующая сессия — точка возобновления

Обновлено: 15.12.2026, ночь. Ветка `claude/m15-ux-and-beyond`; база `claude/m14-junkyards` @ 522cb47 (PR #10, не слит).

## Где остановились

| Этап | Состояние |
|---|---|
| M15.1 | Сделано и проверено тестами и снимками. Ждёт визуальной оценки владельца: размер компаса, подсказка, полосы уведомлений |
| M16 КПК | Срез: вкладки, замедление ×0,2, каталог через `CheckPurchase`, отслеживание с сохранением. **Осталось:** анимация руки `Gear_HandLeft` с подъёмом прибора, звук проектора, перенос экрана на uGUI с проекцией от запястья, экран переназначения клавиш (в проекте его нет вообще), J → вкладка «Почта» (сейчас J открывает старый журнал с остановкой времени) |
| Пакет Reference Kit | Импортирован, QA-сцена `Assets/SpaceCleanerReferenceKit/QA/ReferenceKit_QA.unity`, снимки `docs/art/screenshots/refkit/`, сопоставление `REFERENCE_KIT_INTAKE.md`. Ждёт решения владельца: строить финальные модели в Asset Factory на базе существующих, пакет — схема |
| M17–M26 | Не начаты. См. `IMPLEMENTATION_STATUS.md` |

## Порядок дальше

1. Закрыть M16:
   - анимация руки и звук;
   - J → вкладка «Почта»;
   - экран переназначения клавиш (Input System `PerformInteractiveRebinding`, сохранение в `GameSettings`).
2. M18 — независим от арта:
   - сбор скоплениями для корабля-сборщика, цель ≥ 60 % номинала (сейчас 12–16 %, `ECONOMY_VALIDATION.md` §1);
   - модули переработки в ядре: единая формула выплат и тесты без двойного множителя. Модели модулей сначала берутся из Reference Kit как заглушки.
3. M19/M20 — 2–3 варианта блокинга капсулы и корабля для выбора владельца, в Blender Asset Factory (`Tools/AssetFactory`). Пакет — один из вариантов силуэта.
4. M17 — инвентаризация звуков и `AudioMixer`; лицензированные материалы — только бесплатные с записью лицензии.

## Бэклог из независимой проверки (M15.1)

- `ReturnHaulerCargo` нигде не вызывается — мёртвый код. Груз транспортировщика из сохранения, не влезший в станцию, остаётся в мире.
- Кусок, не сумевший прибыть к сборщику, не ставится в повтор.
- Резервы раздельны по типу владельца: два дрона могут целиться в один кусок (дубликатов нет, тратятся рейсы).
- Тест выгрузки корабля не проверяет условие «тяжелее двух секунд»: нет `Assume`.
- Миграция: тестом не покрыты груз транспортировщиков, сжатые объёмы, части обломков в хранилищах.

## Команды

- `.NET`: `$env:DOTNET_ROLL_FORWARD='Major'; dotnet test Tools/DotNet/Tests/SpaceCleaner.Core.Tests.csproj`
- Unity: `Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode|PlayMode -testResults <xml>`, без `-quit`.
- Сборки: `-executeMethod SpaceCleaner.EditorTools.BuildScript.BuildWindows64` / `BuildWindows64QA`.
- Снимки M15.1/M16: `SpaceCleaner.exe -sc-capture <dir> -sc-scenario m16 -sc-lang ru|en`.
- QA пакета ассетов: `-executeMethod SpaceCleaner.ReferenceKit.Editor.ReferenceKitQa.RunBatch`.
- Стресс: `-sc-stress <dir> -sc-stress-targets 10000,25000,50000,100000 -sc-stress-seconds 30 -sc-stress-compass on -sc-stress-late 180`.
