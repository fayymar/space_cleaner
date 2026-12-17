# SELECTED_MANUAL_DOWNLOADS — единый список ручных загрузок

Сгенерировано `Tools/ExternalAssets/ea_handoff.py` из `SELECTED_SOURCES.json` (проверка по публичным метаданным).

## Самый короткий путь: один токен вместо 50 скачиваний

Все модели Sketchfab из подбора — CC BY и `downloadable=true`, но официальное скачивание требует входа в аккаунт (HTTP 401 без него).
Я вход не обхожу. Если вы дадите **свой бесплатный Sketchfab API-токен** (Sketchfab → Settings → Password & API → API token), я скачаю все нужные
модели официальным API сам: `setx SKETCHFAB_TOKEN <токен>` в вашей учётной записи Windows (токен остаётся только в переменной окружения, не в Git и не в логах),
затем `python Tools/ExternalAssets/ea_ingest.py sketchfab S01 S02 ...`. Этот маршрут я ещё не запускал (токена на ПК нет).

## Либо вручную: куда класть

Папка `D:\sc_art\manual_assets\`. Имя файла начинайте с номера источника (`S01_...zip`) — тогда я распознаю его сразу; иначе по названию модели.
Формат: **glTF** (Sketchfab → «Download 3D Model» → «glTF» или «Original format» → ZIP). Распаковывать не нужно. После копирования я запускаю
`python Tools/ExternalAssets/ea_ingest.py scan` — он сам проверит архив, посчитает SHA-256 и покажет реальный список частей.

## 1. Самые ценные (порядок из подбора)

| ID | Модель | Автор | Лицензия | Треугольники | Почему вручную |
|---|---|---|---|---|---|
| S01 | [SpaceShips Junk Yard Part 1](https://sketchfab.com/3d-models/spaceships-junk-yard-asset-part1-c962c07f89c34e2a9d6714b3d408b878) | SebastianSosnowski | CC Attribution | 31348 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S02 | [SpaceShips Junk Yard Part 2](https://sketchfab.com/3d-models/spaceships-junk-yard-asset-part2-f8fc1c20073448ccb4803335703c9129) | SebastianSosnowski | CC Attribution | 53734 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S06 | [Cargo Spaceship](https://sketchfab.com/3d-models/cargo-spaceship-a53147cc2da943e7ae07f1e0b0a31518) | blaice | CC Attribution | 183594 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S07 | [Space Cargo Transporter](https://sketchfab.com/3d-models/space-cargo-transporter-1a6e7bdc47a347749b424835dca3745d) | kunyong_Chen | CC Attribution | 192202 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S08 | [Sci-fi Space Transport Shuttle](https://sketchfab.com/3d-models/sci-fi-space-transport-shuttle-e59fa8e5af4b4661a8f893ea0f612952) | Jungle Jim | CC Attribution | 85000 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S13 | [Scifi Corridor Modular Set](https://sketchfab.com/3d-models/scifi-corridor-modular-set-ef5fa0d7033a426c96cf308a5b83da61) | DennisGray | CC Attribution | 34051 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S14 | [Sci Fi Hallway FREE](https://sketchfab.com/3d-models/sci-fi-hallway-free-44fd25310d2240908027390a078368e1) | Seesha | CC Attribution | 687079 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S19 | [Astronaut](https://sketchfab.com/3d-models/astronaut-90d40d6f856348b889166ad70998cfd5) | Milos Baskic | CC Attribution | 108858 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S20 | [Hand With Gloves](https://sketchfab.com/3d-models/hand-with-gloves-5a6a434b8ec943ffacc581358781eecb) | JUST | CC Attribution | 20538 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S21 | [SciFi Hand Glove](https://sketchfab.com/3d-models/scifi-hand-glove-1e6d35d2e287449d866cacc00e3c30a1) | neshallads | CC Attribution | 563232 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S22 | [Technical Sci-Fi Scanner](https://sketchfab.com/3d-models/technical-sci-fi-scanner-fd7c2b37407f4d98aba7f72a63fc1ee0) | igor.tesV | CC Attribution | 8474 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S24 | [Sci-Fi Camera Drone](https://sketchfab.com/3d-models/sci-fi-camera-drone-3dbf07385d1b471a96dce6de6cba97d6) | 3dsofsan | CC Attribution | 5370 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S25 | [Scifi Drone](https://sketchfab.com/3d-models/scifi-drone-290de0f82e9e4e4b9a8ae6524311a8db) | Doverlock | CC Attribution | 28100 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S26 | [Futuristic Cargo Drone](https://sketchfab.com/3d-models/futuristic-cargo-drone-00ae2c7c273448338d84b45fc35d3f9c) | Sheneigan | CC Attribution | 40054 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |

## 2. Остальное: волна A (мусор)

| ID | Модель | Автор | Лицензия | Треугольники | Почему вручную |
|---|---|---|---|---|---|
| S03 | [Scrap Metal](https://sketchfab.com/3d-models/scrap-metal-ce3d5dd852bf404085720fd9f885573a) | Skipperino | CC Attribution | 5332 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S04 | [Low-poly 3D satellite model FREE](https://sketchfab.com/3d-models/low-poly-3d-satellite-model-free-f19c32762a094448bd9e810d1c41114d) | DOM | CC Attribution | 3236 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S05 | [Simple 72 Cell Solar Panel](https://sketchfab.com/3d-models/simple-72-cell-solar-panel-a969548b7e3643f59bad10c7dd18199c) | MechanicalOnion | CC Attribution | 44 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S27 | [MotherBoard + Components](https://sketchfab.com/3d-models/motherboard-components-3bc94057328243d4b341a55f59160f8a) | Daniel Cardona | CC Attribution | 82090 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S28 | [Radio Components Asset Pack](https://sketchfab.com/3d-models/radio-components-asset-pack-3403267a9a98469b9fd551da7545863f) | Denis Electro | CC Attribution | 4702 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S29 | [Bolts & Screws FREE Super Low Poly](https://sketchfab.com/3d-models/bolts-screws-free-super-low-poly-feb7053e1f9644efb8c57c09ef4639c6) | Lady Lion Studios | CC Attribution | 1770 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S30 | [BOLT & NUT](https://sketchfab.com/3d-models/bolt-nut-33b7c89624114b8ea8adf6d194e98525) | Davide Specchi | CC Attribution | 12854 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S31 | [Gears](https://sketchfab.com/3d-models/gears-2426c5d9478142789e08f0c0e170dc53) | Cécile Amstad | CC Attribution | 27454 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S32 | [Detailed Engine Components Pack](https://sketchfab.com/3d-models/detailed-engine-components-pack-957cd4e295614071bfe3d861f2fde8aa) | mujtaba.abbasi.pk | CC Attribution | 1883522 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S37 | [Simple Oxygen Tank](https://sketchfab.com/3d-models/simple-oxygen-tank-b549fd81fdae40948cfb4c36df8c230e) | Blender3D | CC Attribution | 2070 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S69 | [An Old Metal Cup](https://sketchfab.com/3d-models/an-old-metal-cup-880d9ae0c16b4b59a3af97c93e0627a2) | Netiks | CC Attribution | 1524 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S70 | [Notebook](https://sketchfab.com/3d-models/notebook-b58d334fb340449589e1efb9dc3e6119) | demagdev | CC Attribution | 75127 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S71 | [Sealed Food Pouch](https://sketchfab.com/3d-models/sealed-food-pouch-1e639d03d97045f6a3b6ca1954e762bf) | firstprospect | CC Attribution | 165888 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S72 | [Weathered Wrench (Game Model)](https://sketchfab.com/3d-models/weathered-wrench-game-model-66b29c557ce04bb0b14bdde2cc204a2f) | Michael Makivic | CC Attribution | 2642 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S17 | [Sci-Fi Container](https://sketchfab.com/3d-models/sci-fi-container-96fb7ded0eb44cd18dd5c1e7bb3eb74f) | EdwinCGStudio | CC Attribution | 25852 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S60 | [Sci-Fi Container (alternative)](https://sketchfab.com/3d-models/futuristic-container-2ba65a4719864c9eaf30deb8fe0bbc32) | AonoZan | CC Attribution | 16462 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |

## 3. Остальное: волна B (корабли, капсула, интерьеры)

| ID | Модель | Автор | Лицензия | Треугольники | Почему вручную |
|---|---|---|---|---|---|
| S09 | [Mining Spaceship](https://sketchfab.com/3d-models/mining-spaceship-6b6bf62c1bce48c6b584d6372992424c) | Gunnar Correa | CC Attribution | 27212 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S10 | [Ancient Colony Ship](https://sketchfab.com/3d-models/ancient-colony-ship-956d09cb2e53483f90c24c72ab69bb0d) | Vaportrash | CC Attribution | 31328 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S11 | [Crashed Spaceship](https://sketchfab.com/3d-models/crashed-spaceship-f2696bbc764e45a3a22d18e4150635a4) | osmosikum | CC Attribution | 24928 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S12 | [Space Station](https://sketchfab.com/3d-models/space-station-edf17c3d57584cf2acefc72ecccb8058) | FPSunreal | CC Attribution | 3302 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S15 | [Industrial Asset Pack (Free)](https://sketchfab.com/3d-models/industrial-asset-pack-free-94c5011772a84e8791779b342467f245) | ForevereQ | CC Attribution | 64179 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S16 | [Generic Sci-Fi Model Pack - Free](https://sketchfab.com/3d-models/generic-sci-fi-model-pack-free-f57110515f224c658b03e16caa0a4cca) | skald98 | CC Attribution | 15778 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S33 | [Sci-Fi Chair](https://sketchfab.com/3d-models/sci-fi-chair-9baa114707d9443cbcc7e165c6081c78) | Darren McNerney 3D | CC Attribution | 5784 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S34 | [Abandoned Sci-Fi Control Console](https://sketchfab.com/3d-models/abandoned-sci-fi-control-console-689b4d970c1c4a099c7c3c2238310255) | x4vier28 | CC Attribution | 7619 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S35 | [Sci-fi lab](https://sketchfab.com/3d-models/sci-fi-lab-a676e149e343403bb5e57686f3d31da5) | Agata Wilczek | CC Attribution | 179657 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S36 | [Sci-Fi Reactor Core](https://sketchfab.com/3d-models/sci-fi-reactor-core-a996292bc068406590b4ddd045f7bd19) | Yewon Kim | CC Attribution | 30576 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S49 | [Modular Sci-Fi Megakit](https://quaternius.com/packs/modularscifimegakit.html) | Quaternius | CC0 |  | download is behind itch.io / Patreon (name-your-price click-through); owner click required |
| S50 | [Sci-Fi Essentials Kit](https://quaternius.com/packs/scifiessentialskit.html) | Quaternius | CC0 |  | download is behind itch.io / Patreon (name-your-price click-through); owner click required |
| S56 | [Quaternius Ultimate Modular Sci-Fi Pack](https://quaternius.com/packs/ultimatemodularscifi.html) | Quaternius | CC0 |  | download is behind itch.io / Patreon (name-your-price click-through); owner click required |
| S61 | [Sci-Fi Interior Pack LowPoly](https://sketchfab.com/3d-models/sci-fi-interior-pack-lowpoly-a56f351b52c345e988f4bba7004262f0) | noahm1216 | CC Attribution | 2559 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S73 | [Hand lever switch with Armature/Rigged Free](https://sketchfab.com/3d-models/hand-lever-switch-with-armaturerigged-free-46aab0d50f574a629ef2d4886d71f55c) | AMMediaGames | CC Attribution | 10378 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S74 | [Switch](https://sketchfab.com/3d-models/switch-d7a2e1953f6a4e4eb9addc0d8cd95d6c) | FerniPlayer | CC Attribution | 12780 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |

## 4. Остальное: волна C (скафандр, инструменты, дроны, компоненты)

| ID | Модель | Автор | Лицензия | Треугольники | Почему вручную |
|---|---|---|---|---|---|
| S18 | [Sci-FI Mechanical Arm Ik Rigged](https://sketchfab.com/3d-models/sci-fi-mechanical-arm-ik-rigged-d4f8b4e9688741bea95c1096f1420237) | The 3rd Dimension | CC Attribution | 213240 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S23 | [Hydraulic Winch](https://sketchfab.com/3d-models/hydraulic-winch-6299ae80c0a044e59d3877427572e2cc) | flow3d | CC Attribution | 152680 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S57 | [Sci-fi Handheld Controller FREE DOWNLOAD](https://sketchfab.com/3d-models/sci-fi-handheld-controller-free-download-6cea28766968414cb86a03ac70370259) | DOM | CC Attribution | 424 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S63 | [Scifi Jetpack](https://sketchfab.com/3d-models/scifi-jetpack-504eea572c214d9b92bc7d890a9a82ef) | iZnoGouD | CC Attribution | 3052 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S64 | [Sci-fi Battery](https://sketchfab.com/3d-models/sci-fi-battery-0f239c137e2f4af9ba7e3efed603b671) | jorgenix | CC Attribution | 3464 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S65 | [Sci-fi Battery](https://sketchfab.com/3d-models/sci-fi-battery-3057f7bfa48e42d2aa1bf213db6ee4e0) | andreas9343 | CC Attribution | 7020 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S67 | [Sc-fi Reactor [Shaders Included]](https://sketchfab.com/3d-models/sc-fi-reactor-shaders-included-bf612d6080644e46ba4c3d349082a33d) | TheStallion | CC Attribution | 76182 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |

## 5. Остальное: волна D (материалы, космос, VFX)

| ID | Модель | Автор | Лицензия | Треугольники | Почему вручную |
|---|---|---|---|---|---|
| S46 | [10 2K Space PBR Textures - FREE](https://sketchfab.com/3d-models/10-2k-space-pbr-textures-free-e99f98d0ce2a4e248c195d66642367df) | Pedro B. Goulart | CC Attribution | 192000 | Sketchfab download API answers HTTP 401 without a logged-in account; login not bypassed |
| S47 | [Painted Metal 001](https://ambientcg.com/view?id=PaintedMetal001) | ambientCG | CC0 (перепроверить) |  | host unreachable from this PC |
| S48 | [Painted Metal 002](https://ambientcg.com/view?id=PaintedMetal002) | ambientCG | CC0 (перепроверить) |  | host unreachable from this PC |
| S51 | [Particle Pack](https://kenney.nl/assets/particle-pack) | Kenney | CC0 |  | kenney.nl/download-link answers 403 to scripts (earlier probe); owner click required |
| S52 | [Smoke Particles](https://kenney.nl/assets/smoke-particles) | Kenney | CC0 |  | kenney.nl/download-link answers 403 to scripts (earlier probe); owner click required |
| S53 | [Solar Textures](https://edu.solarsystemscope.com/textures/) | Solar System Scope | CC BY 4.0 |  | the site answers with a CAPTCHA redirect (sgcaptcha); not solved |
| S54 | [Starfield Space Skybox](https://assetstore.unity.com/packages/2d/textures-materials/sky/starfield-space-skybox-16549) | Unity Asset Store | Standard EULA, $0 по листингу |  | Unity Asset Store needs the owner's account and a $0 'purchase'; not done without the owner |
| S55 | [Cinematic Explosions FREE](https://assetstore.unity.com/packages/vfx/particles/fire-explosions/cinematic-explosions-free-257086) | Unity Asset Store | Standard EULA, проверить $0 |  | Unity Asset Store needs the owner's account and a $0 'purchase'; not done without the owner |
| S58 | [Space Skyboxes Lite (4 Free Skies)](https://willosuna.itch.io/space-skyboxes-lite) | Willosuna | Авторская лицензия (коммерческое использование заявлено, проверить redistribution) |  | itch.io click-through; licence text must be read from the downloaded archive |
| S62 | [Sci-fi Old Rusty Props PBR](https://assetstore.unity.com/packages/3d/environments/sci-fi/sci-fi-old-rusty-props-pbr-200267) | KMProd / Unity Asset Store | Standard EULA, проверить $0 |  | Unity Asset Store needs the owner's account and a $0 'purchase'; not done without the owner |
| S68 | [Cinematic VFX: Free Game VFX Collection (URP)](https://assetstore.unity.com/packages/vfx/particles/free-game-vfx-collection-urp-345212) | Unity Asset Store (точный издатель по карточке) | Standard EULA, проверить $0 |  | Unity Asset Store needs the owner's account and a $0 'purchase'; not done without the owner |
| S75 | [Fabric 030](https://ambientcg.com/view?id=Fabric030) | ambientCG | CC0 |  | host unreachable from this PC |

## Особые условия

- **S09** (Mining Spaceship): лицензия CC BY, но текст автора разрешает «personal business projects». Без вашего решения не скачиваю и не использую.
- **S35** (Sci-fi lab): только оригинальные модели автора; UI с Pinterest исключаю.
- **S54, S55, S62, S68** (Unity Asset Store): только ваша локальная «покупка» за $0 и ваше подтверждение цены; сырые файлы не распространяются.
- **S53** (Solar System Scope): сайт отвечает CAPTCHA; нужна ручная загрузка карт Земли и проверка лицензии каждой карты (CC BY 4.0 заявлено).
- **S47, S48, S75** (ambientCG): сайт недоступен с этого ПК; нужны только если S42/S43 (уже скачаны, Poly Haven) окажутся недостаточны.
- **S49, S50, S56** (Quaternius) и **S51, S52** (Kenney): CC0, но выдача через itch.io/форму скачивания; низкополигональный стиль — только резерв.
