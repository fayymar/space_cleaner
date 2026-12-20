# V2 — матрица регрессий

Легенда статуса: **PASS (dotnet)** — выполнено мной в облаке на Core-харнессе; **NOT RUN** — не запускалось (нет Unity Editor/лицензии/GPU); **NOT IMPLEMENTED** — не сделано.
База: `46443fc`. Core-харнесс при моём запуске: на базе 481/481, сейчас **532/532** (+51 тест V2). Остальные базовые числа (EditMode 613/614 с красным `LocalPayload`, PlayMode 121/122, FPS 10k/50k/100k = 110.7/65/40.7 на GTX 1660 SUPER) взяты **из отчётов прежней сессии, мной не перепроверялись**.

| Модуль | Файлы | Контракт | Тест | Статус | Следующий шаг |
|---|---|---|---|---|---|
| Единицы и округление | `V2Units.cs` | центы/милли/bp, floor, наибольший остаток | `V2WorldTests` (Apportion, bp) | PASS (dotnet) | — |
| Мир 100 000 ID | `V2DebrisTypes.cs`, `V2WorldGenerator.cs` | ровно 100k, смешение, детерминизм, диапазоны | `V2WorldTests` (17) | PASS (dotnet) | — |
| Топливо: нижняя граница и бак | `V2DebrisTypes.cs` | бак 123 000 ед. наполняется при нуле улучшений, любой сид | `V2WorldTests` (25 сидов), `V2LedgerTests` | PASS (dotnet) | — |
| Леджер, ровно одна выплата, резка | `V2Ledger.cs` | поглощающие состояния, сохранение суммы при резке, бонус редкого один раз | `V2LedgerTests` (11) | PASS (dotnet) | — |
| Печь (очередь, снапшот множителей) | `V2Furnace.cs` | FIFO, полная очередь отказывает без потерь | `V2LedgerTests` | PASS (dotnet) | UI внешнего отсека — NOT IMPLEMENTED |
| Магазин/каталог | `V2Shop.cs` | атомарная покупка, цены растут, 4 ветки печи 5–10 ур. | `V2ShopTests` (5) | PASS (dotnet) | цены — предложение владельцу |
| Экономическая модель | `V2EconomySim.cs`, `Tools/DotNet/EconomySim` | вехи плана | `V2ShopTests.Sim_…`, CSV в `docs/economy` | PASS (модель) | **ручной плейтест — NOT RUN** |
| Размещение/плотность | `V2FieldLayout.cs` | в коробке, 0 перекрытий, равномерность, кислородная достижимость | `V2FieldLayoutTests` (6) | PASS (dotnet) | реальные кадры, FPS — NOT RUN |
| Сохранения V2 | `V2Save.cs`, `V2Ledger.cs` | своя схема 2001/файл, legacy не трогается, «в полёте» → InWorld | `V2GameTests` | PASS (dotnet) | Unity-интеграция — NOT RUN |
| Финал (100% и полный бак), новый сид | `V2Game.cs` | идемпотентный запуск, без prestige | `V2GameTests` | PASS (dotnet) | кат-сцена — NOT IMPLEMENTED |
| HUD-метрики | `V2Game.cs` (`V2RateMeter`) | кредиты/мин, ID/мин (окно 60 с) | `V2GameTests.RateMeter` | PASS (dotnet) | отрисовка — только заготовка |
| Дроны | `V2Drones.cs` | один владелец куска, радиус поиска, апгрейды типа, без топлива | `V2DroneTests` (4) | PASS (dotnet, масштабированный мир) | поведение на 100k — NOT RUN |
| Unity-слой V2 | `Runtime/V2/V2RuntimeBootstrap.cs` | не ломает сборку (#if) | — | **NOT COMPILED / NOT RUN** | открыть в Editor, включить define |
| Legacy: Robo Hand, магнит, контейнер, буи, гравитация | старый Runtime | не менялся | старые EditMode/PlayMode | **NOT RUN** (код не менялся) | прогнать в Editor |
| Legacy: кислород 120 с / −1/с / +30/с, полёт 6 м/с ×2.2 | старый Runtime | **не менять** | старые тесты | не менялось; **NOT RUN** | — |
| Старые сохранения (v7) | Core save | не трогать | `V2GameTests.SaveStore_…` (рядом лежащий legacy-файл неизменён) | PASS (dotnet) | — |
| Резак одним кликом, удаление гарпуна/лебёдки, перенос зоны кислорода и спавна на корабль, удаление капсулы/секторов/квестов/сюжета/талантов/исследований | Runtime | требования плана | — | **NOT IMPLEMENTED** (нужен Editor) | см. `V2_PROGRESS.md` |
| `ExternalArtOverlayTests.LocalPayload` | EditMode | контракт не ослаблять | — | **NOT RUN**, не менял | решение владельца |
| Windows x64 сборка и смоук | — | — | — | **NOT RUN** | — |
| Unity-free статическая компиляция | `Tools/UnityCompileCheck` | нужен распакованный Editor | — | **NOT RUN** (нет `unityci/editor`) | — |
