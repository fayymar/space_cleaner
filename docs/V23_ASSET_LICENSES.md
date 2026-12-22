# V2.3 — правила лицензий для внешних ассетов

Проверено 22.12.2026. **Импортированы три ассета, утверждённых владельцем** (раздел 0). Ниже — правила и лицензионные факты кандидатов из `docs/V23_ASSET_SHORTLIST.md`.

## 0. Используются в игре (V2.3, решение владельца 22.12.2026)

Скачаны 22.12.2026 через официальный Download API Sketchfab сохранённым токеном владельца (`Tools/ExternalAssets/ea_fetch_sketchfab.py`). Перед загрузкой скрипт проверяет у каждой модели `isDownloadable` и лицензию `by`; токен в документы и логи не выводится.

Исходники лежат локально в `%LOCALAPPDATA%\SpaceCleaner\ExternalAssets\raw\manual\V23*`, игровые файлы — в `Assets/SpaceCleaner/Art/External/V23/`. Обе папки не коммитятся (правило проекта).

| ID | Ассет | Автор | Лицензия | Где в игре | Изменения (CC BY: указываются) |
|---|---|---|---|---|---|
| V23S | [Cargo Spaceship](https://sketchfab.com/3d-models/cargo-spaceship-a53147cc2da943e7ae07f1e0b0a31518) | blaice | CC BY 4.0 | корпус корабля (`ship:exterior`, семейство `Ship_Hull_V23`) | масштаб 32 м; LOD1/LOD2 (60k/18k) построены децимацией; LOD0 — исходная модель (183 594 треуг.); текстуры уменьшены до 2048²; карты упакованы для URP Lit |
| V23I | [Space Colony Modular Kit Bash](https://sketchfab.com/3d-models/space-colony-modular-kit-bash-1ac694729ad04977ba93dafa66914aff) | Rakshaan (профиль R-LAB) | CC BY 4.0 | интерьер зала и коридора (`ship:interior`, 175 расставленных частей); секция-труба шлюза снаружи | части расставлены по планировке; отдельные плиты вписаны в прямоугольник (`box`); атлас 4096² уменьшен до 2048² |
| V23F | [SCIFI GENERATOR](https://sketchfab.com/3d-models/scifi-generator-bf2e1a087adb4628a376ffbed17c41ff) | Cinnamine3D (профиль LordCinn) | CC BY 4.0 | внешняя печь (`v23:furnace`) | масштаб 8 м; LOD1/LOD2; текстуры 2048²; светящийся диск приёмника в кольце — игровой эффект, а не часть модели |

**Атрибуция:**
- строки V23S/V23I/V23F добавлены в `Assets/SpaceCleaner/Resources/Credits.txt` и в `docs/art/THIRD_PARTY_CREDITS_SKETCHFAB.md` дословно по `license.txt` архивов (там авторы указаны как Rakshaan и Cinnamine3D — это владельцы профилей R-LAB и LordCinn);
- сборка не проходит без атрибуции (проверка `BuildScript.CheckCredits`);
- в игре строки показывает панель «Титры» в титульном экране и в меню паузы V2. Её добавили в V2.3: до этого экран титров был только в интерфейсе V1, а сборка V2 атрибуцию в игре не показывала. Тест — в V23_REGRESSION.

**Лицензия CC BY 4.0** разрешает:
- коммерческое использование;
- изменения;
- распространение исходников при атрибуции.

Дополнительных условий в описаниях этих трёх моделей нет (проверено по странице модели 22.12.2026).

Предыдущие реестры остаются в силе: `docs/V22_ASSET_LICENSES.md`, `docs/V2_ASSET_LICENSES.md`, `docs/art/`.

## 1. Разрешённые и запрещённые лицензии

| Лицензия | Статус | Коммерция | Изменения | Атрибуция | Исходники в публичном GitHub |
|---|---|---|---|---|---|
| CC0 1.0 | разрешена | да | да | не требуется (указываем из вежливости) | да |
| CC-BY 4.0 (и 3.0) | разрешена | да | да | **обязательна** (в титрах и в этом реестре) | да, с атрибуцией и указанием изменений |
| Unity Asset Store EULA (бесплатные пакеты) | разрешена только для сборки | да | да | не требуется | **нет** — исходники не распространять |
| Fab Standard License (бесплатные) | только после проверки конкретного листинга | обычно да | да | зависит от листинга | **нет** без явного разрешения в листинге |
| Quaternius Asset License v1.0 | разрешена с ограничением | да | да | не требуется | **нет** (запрещено распространять сами ассеты) |
| CC-BY-NC, CC-BY-ND, CC-BY-SA* | **запрещена** (NC/ND); SA — только по решению владельца | — | — | — | — |
| Sketchfab Standard / Editorial / платные / магазинные | **запрещена** | — | — | — | — |
| Модели из чужих игр, фильмов, франшиз; модели по чужому концепт-арту без подтверждённых прав; неясное происхождение | **запрещена** | — | — | — | — |

\* CC-BY-SA требует распространять производные под той же лицензией — несовместимо с закрытой сборкой без отдельного решения.

Дополнительные условия автора в описании модели, противоречащие лицензии (например «не распространять без изменений»), — основание для отказа.

## 2. Правило хранения в Git

Независимо от лицензии внешние модели и текстуры хранятся в `Assets/SpaceCleaner/Art/External/` и **не коммитятся** (папка исключена из Git), как и раньше. В репозиторий попадают только: этот реестр, превью кандидатов (`docs/art/v23/candidates/`), Editor-скрипты импорта и `.meta`-независимые настройки. Хранение исходников CC0/CC-BY в публичном репозитории юридически допустимо, но не делается по правилу проекта.

## 3. Формат атрибуции (CC-BY)

```
«<Название модели>» by <Автор> (<ссылка на модель>), лицензия CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Изменения: <масштаб, децимация, перекраска, удалены части…>.
```

Пример: «Cargo Spaceship» by blaice (https://sketchfab.com/3d-models/cargo-spaceship-a53147cc2da943e7ae07f1e0b0a31518), лицензия CC BY 4.0. Изменения: уменьшено число треугольников, перекрашены надписи.

**До любой публикации сборки (itch.io и др.) для каждого импортированного CC-BY-ассета должна быть строка атрибуции в экране титров игры (credits) и в этом реестре.** Без экрана титров с атрибуцией публиковать сборку с CC-BY-ассетами нельзя.

## 4. Кандидаты V2.3 (лицензионные факты)

Источник: публичный API Sketchfab (`/v3/models/<uid>`), 22.12.2026. У всех: `license.slug = by`, `isDownloadable = true`, цена не указана (бесплатно).

| # | Категория | Название | Автор (профиль) | Ссылка | Лицензия | Коммерция | Изменения | Исходники в GitHub | Статус |
|---|---|---|---|---|---|---|---|---|---|
| 1 | корабль | Cargo Spaceship | blaice (sketchfab.com/blaice) | https://sketchfab.com/3d-models/cargo-spaceship-a53147cc2da943e7ae07f1e0b0a31518 | CC-BY 4.0 | да | да | да, с атрибуцией | **выбран, используется (V23S)** |
| 2 | корабль | Corinth Cargo Transporter | Yvo Pors (sketchfab.com/yvopors14) | https://sketchfab.com/3d-models/corinth-cargo-transporter-7614d85856f6477ba2a603970dcbb0dd | CC-BY 4.0 | да | да | да, с атрибуцией | кандидат, не импортирован |
| 3 | корабль | Intersystem Cargo Vessel | nickheitzman (sketchfab.com/nickheitzman) | https://sketchfab.com/3d-models/intersystem-cargo-vessel-fc5b9e3922124fccbba9a4f6fbf784de | CC-BY 4.0 | да | да | да, с атрибуцией | кандидат, не импортирован |
| 4 | интерьер | Space Colony Modular Kit Bash | R-LAB (sketchfab.com/rakshaan) | https://sketchfab.com/3d-models/space-colony-modular-kit-bash-1ac694729ad04977ba93dafa66914aff | CC-BY 4.0 | да | да | да, с атрибуцией | **выбран, используется (V23I)** |
| 5 | интерьер | Space Station Modular Assets (Student Work) | Josh (sketchfab.com/JoshSoutter) | https://sketchfab.com/3d-models/space-station-modular-assets-student-work-538f1b2403da4074ad7424f29974bae3 | CC-BY 4.0 | да | да | да, с атрибуцией | кандидат, не импортирован |
| 6 | интерьер | Sci-fi Ship interior — Modular asset pack | Rejala (sketchfab.com/Rejala) | https://sketchfab.com/3d-models/sci-fi-ship-interior-modular-asset-pack-50e2af8800cc4ab79add375f817b2d76 | CC-BY 4.0 | да | да | да, с атрибуцией | кандидат, не импортирован |
| 7 | печь | SCIFI GENERATOR | LordCinn (sketchfab.com/LordCinn) | https://sketchfab.com/3d-models/scifi-generator-bf2e1a087adb4628a376ffbed17c41ff | CC-BY 4.0 | да | да | да, с атрибуцией | **выбран, используется (V23F)** |
| 8 | печь | SciFi Reactor Core | iedalton (sketchfab.com/iedalton) | https://sketchfab.com/3d-models/scifi-reactor-core-b3fe00d6b73841a0b6b3a288efc03668 | CC-BY 4.0 | да | да | да, с атрибуцией | кандидат, не импортирован |
| 9 | печь | ARC Pulse Core | TooManyDemons (sketchfab.com/toomanydemons) | https://sketchfab.com/3d-models/arc-pulse-core-22e55de3be0c46caad827774109572f5 | CC-BY 4.0 | да | да | да, с атрибуцией | кандидат, не импортирован |

Дополнения к рекомендуемой комбинации (тоже CC-BY 4.0, кандидаты, не импортированы): Sci-Fi Modular Terminal Toolkit — Inditrion Dradnon (sketchfab.com/dradnon); Free Airlock Door — michael_grodkowski (автор в описании отдельно просит указывать авторство); Sci-Fi Machinery: Pipes Modular Asset Pack — somni (sketchfab.com/3d.somni).

Превью кандидатов в `docs/art/v23/candidates/` — уменьшенные изображения CC-BY-работ с Sketchfab; авторство указано в таблице выше.

## 5. Порядок перед импортом (после решения владельца)

1. Владелец выбирает ассеты и сам скачивает архивы (нужен вход в аккаунт Sketchfab) либо выдаёт токен API.
2. Перед импортом проверить в архиве: файл лицензии/readme, отсутствие дополнительных условий, формат, масштаб, пивот, число материалов.
3. Записать в этот реестр: автор, URL, дата загрузки, лицензия, список изменений, где используется в игре.
4. Добавить строку атрибуции в экран титров до любой публикации.
