# Инструменты V2.2: версии, проверки, применение

Проверено 21.12.2026 на ПК владельца: Windows 11, GTX 1660 SUPER, Ryzen 7 2700. Claude Code 2.1.317.

| Инструмент | Версия / источник | Решение | Что сделано на практике |
|---|---|---|---|
| Unity Editor | 6000.3.30f1 (LTS 6.3), URP, DX12 | без изменений | Batchmode через `heavy.ps1`: на машине одновременно работает только один Editor. Компиляция, тесты EditMode и PlayMode, сборка Windows x64 |
| Unity Test Framework | пакет проекта | обязателен | V2 PlayMode (11 тестов), Core через .NET (559+) и через Unity EditMode |
| .NET SDK | 8 (с откатом на новую версию через `DOTNET_ROLL_FORWARD=Major`) | обязателен | Тесты Core (`Tools/DotNet/Tests`) и Economy Lab (`Tools/DotNet/EconomySim`) |
| **Unity Agent Plugin** | `Unity-Technologies/unity-agent-plugin` 0.1.12-beta | **установлен** | См. раздел ниже |
| **Unity MCP** (`CoplayDev/unity-mcp`) | MIT, обновлён 15.12.2026 | **не подключён** (обоснование ниже) | Проверены README, лицензия и требования |
| **Gamedev Agent Skills** (`gamedev-skills/awesome-gamedev-agent-skills`) | Apache-2.0, обновлён 20.12.2026; в проекте `.claude/skills` — 80 навыков | уже установлены | См. раздел ниже |
| Blender | установлен локально (Python для Economy Lab) | используется | Python Blender с `openpyxl` и `matplotlib` собирает `docs/V22_ECONOMY_MODEL.xlsx`. Ручной работы владельца в Blender не требуется |
| Blockbench, Tripo, Meshy, Hunyuan3D | — | не нужны в V2.2 | Новые модели не понадобились: восстановлены ассеты V1 (руки, инструменты, дроны, контейнер, печь) |
| Mirror, Yarn Spinner | — | не использовать (решение владельца) | — |

## Unity Agent Plugin

**Установка** — команды проверены по README репозитория (21.12.2026):

```
claude plugin marketplace add Unity-Technologies/unity-agent-plugin   → Successfully added marketplace
claude plugin install unity@unity-agent-plugin                         → Successfully installed (scope: user), 0.1.12-beta, enabled
```

**Что это.** Плагин состоит только из навыков: индекс `using-unity` и 38 руководств (UI, URP post-processing, профилирование, физика, тесты, unity-cli и т. п.). Своего runtime у плагина нет, в сборку игры он не попадает. Сетевых сервисов не запускает: при установке был только клон репозитория с GitHub.

**Ограничение.** Навыки подхватываются в следующей сессии Claude Code. В текущей сессии они читались напрямую из кэша плагина.

**Практическое применение:**
- `using-unity` → `urp-postprocessing`. По предварительным проверкам из этого навыка написан тест `V2PlayTests.PostProcessing_TheV1VolumeAndCameraStack_AreActive`:
  - базовая камера стоит в стеке, и overlay-камера рук V1 последняя;
  - post-processing включён на стеке;
  - глобальный Volume с override'ами входит в маску слоёв камеры.
  Это защищает визуал V1 от регресса, одна из причин которого — пост-обработка.
- `unity-pipeline` и `unity-cli` (управление запущенным Editor) не применялись: работа идёт в batchmode без открытого Editor. Unity CLI в этой среде не установлен.

## Unity MCP — почему не подключён

- Нужен Unity-пакет внутри проекта (изменение `Packages/manifest.json`) и локальный Python-сервер через `uv`, который выполняет команды в открытом Editor, включая произвольный код. Это расширение поверхности риска в репозитории владельца.
- Наш процесс построен на batchmode и правиле «один Editor на машине» (`heavy.ps1`). MCP требует постоянно открытого Editor, что конфликтует с этим правилом.
- Поведение телеметрии по умолчанию по README однозначно подтвердить не удалось. Требование «не включать неподтверждённую телеметрию» не выполнено бы.
- Всё, что MCP дал бы для V2.2, уже покрыто воспроизводимыми средствами:

| Задача MCP | Чем закрыта сейчас |
|---|---|
| Инспекция сцены и объектов | PlayMode-тесты над `V2WorldBuilder` |
| Визуальная проверка | `V2CaptureDriver` (27 кадров 1920×1080 из сборки) |
| Ошибки редактора | Логи batchmode |
| Тесты | Unity Test Framework |

- Вывод: Unity Batchmode, Test Framework и Profiler остаются основными средствами. Подключать MCP предлагается отдельным решением владельца — в отдельной ветке, без попадания в runtime.

## Gamedev Agent Skills

В проекте установлены 80 навыков (`.claude/skills`: router, unity-*, game-ui-ux, game-feel, save-systems, performance-optimization, game-docs и др.).

**Применены в этом и предыдущих этапах V2:**
- `game-ui-ux` — правила HUD: якоря и масштаб 1920×1080, события вместо опроса каждый кадр, текст ≥ 18 px. Применены при восстановлении HUD V1 в `V2HudCanvas`: CanvasScaler 1920×1080, полоса не шире 21:9, кэшированные строки;
- `save-systems` — атомарная запись через временный файл и `.bak`, версия схемы (2003), отказ от новых и старых схем без перезаписи (новый профиль V2.2, файл V2.1 не трогается);
- `performance-optimization` — замер до и после, 3 прогона, P95/P99, кадры > 50 мс; живой индекс чанков вместо полного перебора поля;
- `unity-csharp-scripting` — `.meta` для новых файлов, `FindAnyObjectByType`, проверка компиляции в batchmode;
- `game-docs` — статусы решений («Утверждено / Реализовано / Проверено / Гипотеза») в документах V22.

Навыки RPG и survival-crafting не использовались: боя и крафта нет. Godot и Steam-навыки не нужны.

## CivCity и генераторы 3D

Не изучались: в V2.2 нет задачи, где они дали бы пользу, а ограничение «не устанавливать лишние инструменты» действует.
