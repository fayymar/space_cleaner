# Art pass — состояние для следующей сессии

**Ветка:** `claude/art-a1-a10` (PR → `art/visual-slice-a1`). Все этапы A1–A10 закоммичены.

## Как воспроизвести арт с нуля
1. `blender -b --factory-startup --python Tools/AssetFactory/generate_all.py -- --textures` (≈6 мин, модели + атлас + превью).
2. Окружение: `"<Blender>/5.3/python/bin/python.exe" -c "import sys; sys.path.insert(0,'Tools/AssetFactory'); from textures import env; env.build('Assets/SpaceCleaner/Art/Textures/Environment')"` (≈4 мин).
3. Unity: **Space Cleaner → Art → Rebuild Art Library** (или batch `ArtLibraryBuilder.BuildFromCommandLine`, `-forceMaterials` сбрасывает материалы/профили).
4. Тесты и сборка — как раньше (`BuildScript.BuildWindows64`).

## Инструменты QA
* `ArtScreenshotCapture` (PlayMode, explicit; env `SC_CAPTURE_DIR`, `SC_CAPTURE_TAG`) — кадры мира из реальной сцены.
* `SpaceCleaner.exe -sc-capture <dir> [-sc-lang en] -screen-width W -screen-height H -screen-fullscreen 0` — все экраны UI.
* `SpaceCleaner.exe -sc-perf <dir> ...` — замеры по пресетам.
Оба режима используют песочницу сохранений и не трогают настоящий сейв/настройки.

## Известные недостатки / ограничения
* **UI остаётся на IMGUI** (тематизирован). Полная миграция на uGUI/UI Toolkit не делалась: 970 строк поведения
  экранов + тесты, риск регрессий выше пользы в этом проходе. Следующий шаг — перенос HUD на UI Toolkit.
* **Руки/перчатка без скелетной анимации** — «анимации» сделаны процедурно (подъём, sway, отдача, вибрация).
  Анимация пальцев/хвата не делалась.
* Капсула — гранёный «восьмигранник», не полностью скруглённый корпус как на концепте; интерьер корабля проверен
  по рендеру и коду, отдельного скриншота зала из игры нет.
* Земля — стилизованные процедурные материки, не реальная карта.
* Модель магнита в кадре видна, рука частично уходит за нижний край — пропорции можно подстроить (`ToolViewModel.RestPosition`).
* Скриншот «вид от первого лица» в `ArtScreenshotCapture` снимается в кабине (игрок не телепортируется наружу корректно
  в тесте) — для вида снаружи смотрите игру.
* CPU/GPU frame time и GC/кадр не измерены (см. ART_PERFORMANCE.md).
* `Debris_HullSection` содержит ≤41 вырожденную грань (невидимы).
* Превью (`docs/art/renders`) — рендеры Blender (Cycles), не игровые кадры; игровые кадры — `docs/art/screenshots`.

## Следующая задача (если продолжать)
Оценка владельцем → правки по замечаниям → (опционально) uGUI/UI Toolkit для HUD, скелетные руки, скругление капсулы,
включить «Frame Timing Stats» для CPU/GPU-замеров.
