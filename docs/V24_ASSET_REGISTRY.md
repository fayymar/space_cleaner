# V2.4: реестр ассетов

Статусы: **импортирован** — файлы лежат в проекте; **временный** — в игре стоит замена; **нет файла** — есть только ссылка или запись о выборе. Ссылка или картинка здесь никогда не считается импортированной моделью.

## 1. Импортировано в V2.4: текстуры интерьера

Версия всех карт: 1K, 1024×1024. Исходники: `ThirdParty/ApprovedAssets/V24/Textures/`. Игровые файлы: `Assets/SpaceCleaner/Art/Textures/V24/`.

| Выбор | Материал | Автор | Карты | Лицензия | Размер | Назначение |
|---|---|---|---|---|---:|---|
| FLOOR-01-B | [Metal Plate](https://polyhaven.com/a/metal_plate) | Poly Haven | AO, BaseColor, Height, Metallic, NormalGL, Roughness | CC0 1.0 | 8.7 МБ | пол зала и коридора, `SC_V24_Floor` |
| WALL-01-A | [Metal Plates 001](https://ambientcg.com/view?id=MetalPlates001) | ambientCG | BaseColor, Height, Metallic, NormalGL, Roughness | CC0 1.0 | 7.4 МБ | стены и рёбра, `SC_V24_Wall` |
| CEILING-01-A | [Metal Plates 015 B](https://ambientcg.com/view?id=MetalPlates015B) | ambientCG | AO, BaseColor, Height, Metallic, NormalGL, Roughness | CC0 1.0 | 6.9 МБ | потолок и балки, `SC_V24_Ceiling` |
| CEILING-01-C | [Hexagonal Black Perforated Metal Grille Mesh](https://www.texturecan.com/details/609/) | TextureCan | AO, BaseColor, Height, Metallic, NormalGL, Roughness | лицензия TextureCan по README пакета; в manifest.json общим полем стоит CC0-1.0. Страница лицензии из облака не открылась, **сверить** | 3.2 МБ | вентиляционные вставки потолка, `SC_V24_Grille` |

Как подготовлено (`python3 Tools/V2/build_v24_textures.py`, повторяемо, проверка — `--check`):

- 23 файла из 23 совпали с `manifest.json` по SHA-256 и размеру до импорта.
- Base Color, нормали и AO скопированы байт в байт, git хранит их один раз.
- Metallic и `1 − Roughness` упакованы в `_MetallicSmoothness` для URP Lit.
- Направление NormalGL проверено численно по картам высот: у всех четырёх наборов OpenGL (+Y вверх), как ждёт Unity. На кадре в Unity ещё не проверено.
- Height не используется. AO для стен и прозрачность для решётки не выдуманы: в исходниках их нет.

Материалы `Resources/V24/SC_V24_*.mat` создаёт Editor-скрипт `V24InteriorMaterials` при генерации сцены V2 и при сборке. **В облаке он не запускался**, поэтому файлов `.mat` в ветке ещё нет. Пока их нет, игра оставляет прежний интерьер и пишет предупреждение в лог.

## 2. Временные замены

| Элемент | Утверждено | Что стоит сейчас | Чего не хватает |
|---|---|---|---|
| Гравитон | GRAVITON-01 B: корпус измельчителя V1 с гравитационным соплом, усиленным энергоблоком и двумя рукоятками. Эскиз одобрен владельцем 25.12.2026 | модель проекта `Tool_Graviton.fbx`, генератор `Tools/AssetFactory/generators/v24_tools.py` | добавить в библиотеку арта (делает генерация сцены V2 или сборка), проверить вид и позу рук в Unity. До этого виден корпус V1 |
| Фазовая сеть | PHASE-01 B: корпус лебёдки V1, реактор вместо барабана, четыре раскрытых излучателя вместо гарпуна. Эскиз одобрен владельцем 25.12.2026 | модель проекта `Tool_PhaseNet.fbx`, тот же генератор | то же. Излучатели пока неподвижны, анимации раскрытия нет |
| Квантовый ретранслятор | QUANTUM-01 A, [Sci-Fi Energy Blaster Pistol, Mint](https://mint.gg/free-3d-models/sci-fi-energy-blaster-pistol), CC0. Выбор владельца от 25.12.2026 вместо Sci-Fi Energy Portal Gun (Meshy): её скачивание платное | гравитационный сборщик V1, вариант 3 | исходник в Git, нужен импорт в Unity |
| Перчатки скафандра | Перчатки скафандра V1, собственная модель проекта (`Gear_HandRight/Left`, `Tools/AssetFactory/build_hands.py`). Выбор владельца от 25.12.2026. Отклонены: HANDS-01 A (Space Glove) и Hand With Gloves (сомнительная лицензия) | эти же перчатки подключены вместо Robo Hand | проверить позу и вид в Unity: поза покоя V2.3 настраивалась под Robo Hand |
| Дрон-сборщик | DRONE-01 B, [Mech Drone, Willy Decarpentrie](https://sketchfab.com/3d-models/mech-drone-8d06874aac5246c59edb4adbe3606e0e), CC BY | модель проекта | исходник в Git, есть скелет и 1 анимация; нужен импорт в Unity, проверить материалы (specular/glossiness) |
| Дрон-транспортировщик | **убран из игры** решением владельца от 25.12.2026; модель DRONE-02 A больше не нужна | — | — |
| Буксируемый контейнер | EQUIPMENT-01 A, Sci-Fi Shipping Crate (David W CG, CC BY 4.0) | модель проекта | исходник в Git, нужен импорт в Unity |
| Зал | INTERIOR-01 B, Sci-fi Corridor | процедурная геометрия с одобренными текстурами | исходник в Git, нужен импорт в Unity |
| Трубы и кабели | INT-04 A+B | процедурные цилиндры | исходники в Git, нужен импорт в Unity |
| Светильники | LIGHT-01 A+C | световые полосы проекта | исходники в Git, нужен импорт в Unity |
| Станция O₂ | OXYGEN-01 A | процедурные баллоны на стене у шлюза | исходник в Git, нужен импорт в Unity |
| Дверь шлюза | AIRLOCK-01 B | открытый проём V1 | исходник в Git, 1 анимация; нужен импорт в Unity |
| Переработчик | RECYCLE-01 A+B+C+E | печь V2.3 с синим свечением | исходники A, B, C и E в Git, нужен импорт в Unity |
| Станция модернизации | A: [Large Wall-Mounted Computer Console](https://sketchfab.com/3d-models/large-wall-mounted-computer-console-298b7d9b68064618a3819d1a8fae4baf), C: [Spacecraft Control Terminal Console Red](https://sketchfab.com/3d-models/spacecraft-control-terminal-console-red-dd4adacf376f472aa19b8f5d2966bfcf) | процедурная геометрия | исходники в Git, нужен импорт в Unity |
| Мусор | DEBRIS-01 A+B: SpaceShips Junk Yard Part 1 и 2 (S01, S02), CC BY | модели V2.3 | исходники в Git, нужны импорт в Unity и разбиение на отдельные объекты |
| Редкие: RARE-01 A+B, RARE-02 A | Sci-Fi Cargo Crate, Sci-Fi container, Flight Data Recorder, все CC0 | модели V2.3 | исходники в Git, нужен импорт в Unity |
| Редкие: RARE-02 B, RARE-03 B, RARE-04 B | `Component_DataBlock.fbx`, `Component_QuantumModule.fbx`, Energy Core | модели V1 | ничего: DataBlock и Quantum Module созданы генератором проекта (`Tools/AssetFactory/generators/m12_research.py`), сторонней лицензии у них нет |

Поиск по всем 21 веткам репозитория (25.12.2026): файлов утверждённых новых моделей нет ни в одной. В репозитории лежат собственные модели проекта V1 (`Assets/SpaceCleaner/Art/Models`) и Reference Kit. Сторонние модели по правилу проекта не коммитятся (`.gitignore`, `Assets/SpaceCleaner/Art/External/`), их исходники лежат на ПК владельца в `%LOCALAPPDATA%\SpaceCleaner\ExternalAssets\raw\manual`.

Обновление 25.12.2026: в `ThirdParty/ApprovedAssets/V24/Models` лежат 22 комплекта (10 CC0 и 12 CC BY), среди них 10 моделей Sketchfab. Суммы SHA-256 записаны в `manifest.json`, лицензии и авторы — в `license.txt` рядом с моделями. **В Unity ничего не импортировалось**, в игре пока стоят временные модели.

## 3. Без изменений

Cargo Spaceship (blaice, CC BY 4.0), гравитационный сборщик и импульсная сеть V1. Их реестр: `docs/V23_ASSET_LICENSES.md`, `docs/art/ART_ASSET_REGISTER.md`.

## 4. SHA-256 исходных текстур

| Файл | Байт | SHA-256 |
|---|---:|---|
| `FLOOR-01-B/AO.jpg` | 565996 | `715f90d663af5366ff7839369161b6ad42786aed5f3fc1409ba20fa635aaeacd` |
| `FLOOR-01-B/BaseColor.jpg` | 692234 | `c6b6739eac2c75ccc898e753d7833df24eafbdb9aa92fb6eabfb92abd1a680a5` |
| `FLOOR-01-B/Height.jpg` | 377563 | `8f5fc87e847016525f46f607044604e3bae1b69eb7d6ac801f739a1ebcb78f80` |
| `FLOOR-01-B/Metallic.jpg` | 884738 | `ad13cd09b12dd7b14efd3796f17d9be969644497620d9351cb7cafb450979b19` |
| `FLOOR-01-B/NormalGL.png` | 5359071 | `d858021ebc0a2a01ec13e574bc47ed58795e129904cda2868b3fb2dfd02d6741` |
| `FLOOR-01-B/Roughness.jpg` | 775206 | `756308485ce742a52831453c296452f48cf0adead7d85adfffd34c08dce23ec1` |
| `WALL-01-A/BaseColor.png` | 601919 | `59aaf2c7beebbea9e30fb12b41331ca51edd8b7f078d85b6ab2e740264de4943` |
| `WALL-01-A/Height.png` | 1504853 | `4d7eb64626820a5475c048aec9144c4f99f5635c3e9e226d672b6ed43f0baa1b` |
| `WALL-01-A/Metallic.png` | 339581 | `dd3ecf4b3f9ce083b107b06c6c95dfa7bb54be6273b294156ea7c32388d8e376` |
| `WALL-01-A/NormalGL.png` | 4514744 | `f6d17e59ada004220d2b7847a2b2b6e89a7b838dc7f475ad5b62bc81e84416c8` |
| `WALL-01-A/Roughness.png` | 438177 | `1d0fa849aa7f04b334e5e2519add485a417c65361ef45edddcd5b41578370908` |
| `CEILING-01-A/AO.png` | 233134 | `423002254165a26d5827e26ed7216fff8c85eabad67e7275bb51cbd578c8d0a7` |
| `CEILING-01-A/BaseColor.png` | 893840 | `646af795b98f4d0dbbff80eb5de1eca5064176827c2743b36b3907d3922df4fb` |
| `CEILING-01-A/Height.png` | 1164154 | `b0842621a7ce906e3ae133de89ec55073e48cb1a7f91f83ab251c15b6f9af1a1` |
| `CEILING-01-A/Metallic.png` | 242263 | `0356ebcd6f438bb3407c7d52d40f5c3b7830bc6b8866b8d1e31e8eb1d3dc2736` |
| `CEILING-01-A/NormalGL.png` | 3880372 | `9f7572b0c7d468d8a1e3c947a1873c6b7299a909ee521b2c07d1c9d6f6544613` |
| `CEILING-01-A/Roughness.png` | 452615 | `2dd9c5d434cbe69171fbbe126802cba56faf53d2be93f6791a564167a5ad1a1c` |
| `CEILING-01-C/AO.jpg` | 357269 | `f29d523b6b5ba7880b4f1b8a05865bc9897b6412b5e3d37b440ae7c2adf73a9a` |
| `CEILING-01-C/BaseColor.jpg` | 246150 | `7481b95debed258998758456966a5d4eaa067d9e7cf3fc1642628d96a1765146` |
| `CEILING-01-C/Height.png` | 372608 | `d68b18c8eddcc1e94aa8fc1dfd7530e39e3c3eb518bc2272819ddec92eed0991` |
| `CEILING-01-C/Metallic.jpg` | 5218 | `dc855f7e0a5da088d7378fbc3c124ce0731e4993b6252154bf5d6d0eefdf1d25` |
| `CEILING-01-C/NormalGL.png` | 1797270 | `3dde164c16a699674c2b75ce6bae22f6b3c298c22cb2c614314e0d4aa2fed19d` |
| `CEILING-01-C/Roughness.jpg` | 442681 | `353a5368c573616edd18c2ae5263c6f00aff6cf47ec4ee475c5378ae411965f0` |
