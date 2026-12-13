# Реестр арт-ассетов

Все ассеты созданы процедурно скриптами `Tools/AssetFactory` в этом проекте (лицензия проекта). Сторонних моделей,
текстур, шрифтов и звуков в art pass нет, если в таблице не указано иное. Источник правды по размерам и треугольникам —
`Assets/SpaceCleaner/Art/art_manifest.json` (пишется генератором); превью — `docs/art/renders/<Имя>.jpg`.

## Материалы и текстуры
| Ассет | Файлы | Примечание |
|---|---|---|
| Атлас PBR | `Art/Textures/SC_Atlas_BaseColor.png`, `_Normal.png`, `_MetallicSmoothness.png`, `_Emission.png` (2048², 8×8 по 256 px) | 54 материала: краски (белая/оранжевая/угольная/жёлтая/синяя/красная, изношенные, закопчённые), алюминий, сталь, титан, тёмный и обгоревший металл, медь, хром, резина, рифлёная резина, композит, пластик, ткань скафандра, фольга (золото/серебро), солнечные ячейки (целые/битые), платы, радиатор, решётки, полосы опасности, шевроны, панели, рифлёный пол, решётчатый пол, тёмное и прозрачное стекло, изоляция, эмиссия (циан, янтарь, красный, белый, оранжевый), экраны, светодиоды |
| `SC_Atlas.mat` | `Art/Materials/` | URP Lit, GPU instancing, общий для всех моделей |
| `SC_Glass.mat` | `Art/Materials/` | URP Lit transparent, окна |

## Модели (FBX в `Assets/SpaceCleaner/Art/Models/`, LOD0–LOD2)
| Семейство | Роль в игре | Варианты | LOD0, треуг. |
|---|---|---|---|
| Wreck_Satellite | тело обломка «Спутник» | 2 | 7.9k–9.8k |
| Wreck_FuelTank | тело обломка «Топливный бак» | 2 | 8.4k–12.0k |
| Wreck_RocketStage | тело обломка «Ступень ракеты» | 2 | 6.8k–7.0k |
| Debris_SolarPanel | мусор: солнечная панель (деталь спутника) | 4 | 1.3k–2.2k |
| Debris_HullSection | мусор: секция корпуса | 4 | 2.3k–3.1k |
| Debris_EngineBlock | мусор: блок двигателя | 3 | 2.3k–2.4k |
| Debris_Bolt | мусор: болт (болты, гайки, шайбы, кронштейны, клёпаные пластины) | 6 | 0.7k–1.7k |
| Debris_Wire | мусор: провод (кабели, жгуты, трубы, шланги, разъёмы) | 5 | 0.5k–1.5k |
| Debris_Board | мусор: плата (платы, модули, аккумуляторы, антенны) | 5 | 0.7k–2.1k |
| Debris_Panel | мусор: обшивка (листы, изоляция, радиатор, ферма) | 5 | 0.4k–1.7k |
| Debris_Tank | мусор: обломок бака (оболочки, баллоны, сопла) | 4 | 0.8k–2.6k |
| Tool_Magnet | магнит в руке, 3 уровня (только вид) | 3 | 5.3k–5.6k |
| Decor_StationModule | декор секторов | 2 | 6.4k |
| Decor_DockingRing | декор секторов | 1 | 1.4k |
| Decor_AntennaArray | декор секторов | 1 | 2.3k |

## A3–A10
| Семейство | Роль | Варианты | LOD0, треуг. |
|---|---|---|---|
| Capsule_Exterior / Interior / Console / Seat / Incinerator | капсула | по 1 | 21.8k / 8.0k / 0.7k / 1.5k / 0.8k |
| Ship_Exterior / Interior / Terminal | корабль | по 1 | 14.8k / 18.1k / 0.6k |
| Ship_Crate | ящики зала | 3 | 0.8k |
| Tool_Cutter | резак в руке, 3 уровня (вид) | 3 | 2.9k–3.3k |
| Gear_HandRight | перчатка + рукав | 1 | 3.8k |
| Gear_Jetpack, Gear_CargoContainer | декор кабины | 1+1 | 2.2k / 1.0k |
| Drone_Collector | дроны, 3 уровня (вид) | 3 | 4.1k–4.5k |

**Итого:** 29 семейств, 69 уникальных вариантов моделей, 179 мешей с LOD, 238k треугольников во всех LOD0 вместе.

## Окружение, эффекты, UI
| Ассет | Файлы | Источник/лицензия |
|---|---|---|
| Небо | `Art/Textures/Environment/SC_Sky_Equirect.png` 4096×2048 | процедурно (`textures/env.py`) |
| Земля | `SC_Earth_Day.png` 4096×2048 (RGB + маска океана), `SC_Earth_Night.png`, `SC_Earth_Clouds.png` 2048×1024 | процедурно |
| Спрайты FX | `SC_FX_Glow/Sun/Streak/Beam/Ring/Puff.png` | процедурно |
| Шейдеры | `Art/Shaders/SC_Earth`, `SC_Atmosphere`, `SC_AdditiveFX` | написаны в проекте |
| Материалы | `SC_Atlas`, `SC_Glass`, `SC_Sky`, `SC_Earth`, `SC_Atmosphere`, `SC_SunGlow`, 6 × `SC_FX_*` | генерируются `ArtLibraryBuilder` |
| Профили постобработки | `Art/Settings/SC_Post_Global`, `SC_Post_Sector0..2` | генерируются |
| Шрифт | `Art/Fonts/Play-Regular.ttf`, `Play-Bold.ttf` | Play © Jonas Hecksher, **SIL OFL 1.1** (`OFL.txt`), github.com/google/fonts/ofl/play |
| Текстуры UI | генерируются в коде (`UiTheme`) | проект |

## A11
| Ассет | Файлы | Источник / лицензия |
|---|---|---|
| Земля (день, океан-маска) | `Environment/SC_Earth_Day.png` 4096×2048 | NASA Earth Observatory, Blue Marble Next Generation w/ Topography, June 2004 (R. Stöckli). NASA imagery — не защищено авторским правом, коммерческое использование разрешено, указать «NASA Earth Observatory» |
| Ночные огни | `SC_Earth_Night.png` | NASA Earth Observatory, Black Marble 2016 (Suomi NPP VIIRS) |
| Облака | `SC_Earth_Clouds.png` | выделены из NASA GIBS (EOSDIS) Corrected Reflectance 2024-03-20, VIIRS SNPP/NOAA-20, MODIS Terra/Aqua; данные EOSDIS открыты без ограничений |
| Небо | `SC_Sky_Equirect.png` 8192×4096 | NASA Goddard Scientific Visualization Studio, «Deep Star Maps 2020» (E. Wright), svs.gsfc.nasa.gov/4851 |
| Отдельные PBR-текстуры | `Textures/Hero/<Family>[_v<i>]_*.png` | бейк Asset Factory (`textures/hero_bake.py`), проект |
| Detail-карты | `Textures/Detail/SC_Detail_*.png` | процедурно (`textures/detail.py`), проект |
| Перчатки со скелетом | `Models/Rigged/Gear_HandRight.fbx`, `Gear_HandLeft.fbx` | `Tools/AssetFactory/build_hands.py`, проект; описание `Tools/AssetFactory/HANDS.md` |
| Материалы | `Materials/Hero/SC_Hero_<Family>_<v>.mat` (21 шт.), профиль `Settings/SC_Post_Interior.asset` | генерируются `ArtLibraryBuilder` |

Hero-семейства: Capsule_Exterior 4096; Tool_Magnet ×3, Tool_Cutter ×3, Wreck_Satellite ×2, Wreck_FuelTank ×2, Wreck_RocketStage ×2 — 2048; Capsule_Console, Drone_Collector ×3, Gear_Jetpack, Gear_CargoContainer — 1024.
Итого после A11: 29 семейств + 2 перчатки со скелетом, 69 вариантов, 179 мешей с LOD.