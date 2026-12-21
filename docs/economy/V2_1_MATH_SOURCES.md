# V2.1 — реестр математических источников экономики

Проверено 21.12.2026 (чтение страниц, без интерактивных симуляторов). Чужие таблицы не копировались; формулы — общая математика.

| Источник | Прочитан | Лицензия / условия | Что взяли |
|---|---|---|---|
| A. Pecorella, «The Math of Idle Games» I–III — https://www.sirpinski.com/the-math-of-idle-games-part-i/ | да, все три части | лицензия не указана (© Gasket Case); таблицы автора «можно дублировать и расширять»; берём только идеи | `cost_n = base·r^n`; сумма уровней `base·(r^N−1)/(r−1)`; выбор покупки по лучшему Δдохода/цена; пороговые множители создают «всплески» покупок; экспоненциальная цена обгоняет линейный/полиномиальный доход → естественное замедление; чередование быстрых и медленных фаз |
| B1. Machinations «Tiered Mining Economy» — https://machinations.io/community/diagrams/9ea5152eecff11f189880abc5ce0dcc9 | только заголовок и описание (схема интерактивная) | не указана | структура уровней оборудования: более высокие ступени со временем обгоняют стартовый доход |
| B2. Machinations (Fokaia Studio, «incremental digging») — https://machinations.io/community/diagrams/b0a39abc997a11f189880abc5ce0dcc9 | описание | не указана | конечная карта, «сила копания», радиус бура как улучшаемые параметры → у нас радиус/скорость инструментов по конечному полю |
| B3. Machinations «Idle Game Economy» — https://machinations.io/community/diagrams/28e44caa6e6a11ee8ff60a893d14f349 | описание | не указана | реинвестирование: уровень поднимает и доход, и цену следующего уровня |
| B4. Machinations (страница называется «Cookie Clicker idle game — Interactive», а не «Manual + Automatic Production») — https://machinations.io/community/diagrams/0ed278bdbb6326c766b3ad9533bb039ea | описание | не указана | ручной и автоматический источники в одном пуле → у нас вклад игрока и дронов в одну печь |
| C. Tallyforge «Game Economy & Balancing Spreadsheet» — https://tallyforge.itch.io/game-economy-balancing-sheet | страница прочитана; файлы не скачивались (браузерная загрузка) | CC BY 4.0 (атрибуция нужна только при распространении самой таблицы) | идея листов «источники/стоки», «цена в сессиях дохода» → у нас лист `SinkSource` и столбец «минут дохода на покупку» |
| D. seybyte/idle-balance — https://github.com/seybyte/idle-balance | README, `src/economy.ts` | MIT | `timeToNext = max(0, cost − gold) / income` — столбец «время накопления» в каталоге |
| E. Lost Garden «Value chains» — https://lostgarden.com/2021/12/12/value-chains/ | да | не указана; только идеи | стоки «чуть больше» источников; не делать истинно экспоненциальный источник; поломка узла цепочки обесценивает всё после него (бесполезный уровень — дефект) |
| F. LudForge Incremental Economy Simulator — https://www.ludforge.com/tools/incremental-economy-simulator | текст страницы (сам симулятор — JS) | © LudForge, условия не изучались | не использовался; данные проекта туда не загружались |
| G. Kirk McDonald Factorio calc — https://kirkmcdonald.github.io/calc.html | да | Apache-2.0 | идея: считать требуемый поток в каждом узле цепочки (сбор → транспорт → печь) |

Конкретное применение — в `docs/V2_ECONOMY.md`, раздел «V2.1: три модели (A/B/C)».
