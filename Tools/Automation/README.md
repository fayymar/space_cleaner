# Цикл AI-ревью (локально, Windows), v4: только еженедельно

Сейчас действует один плановый прогон в неделю: воскресенье, 03:00. Описание v4 — в `docs/AI_COLLABORATION.md`, раздел «Расписание (v4)». Разделы ниже о 30-минутном цикле описывают историю.

Правила совместной работы — в `docs/AI_COLLABORATION.md`.

## Команды

Запускать из корня репозитория.

| Действие | Команда |
|---|---|
| Включить (одна недельная задача, вс 03:00) | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Automation\start-review-loop.ps1` |
| Остановить | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Automation\stop-review-loop.ps1` |
| Аварийно остановить (убить текущий цикл и агента) | `... stop-review-loop.ps1 -Emergency` |
| Статус | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Automation\status.ps1` |
| AI-прогон вне расписания (только по основаниям из AI_COLLABORATION.md) | `... review-loop.ps1 -Mode now` |
| Проверка без изменений | `... review-loop.ps1 -DryRun` |
| Проверка фильтра | `... review-loop.ps1 -DryRun -FakeCommentsFile <json>` |

**Логи и состояние** (вне репозитория): `%LOCALAPPDATA%\SpaceCleanerReviewLoop\`. Там лежат:
- `logs\*.log`;
- `processed.json`;
- `responses\<run>\` — промпт, вывод агента, ответы;
- `loop.lock`, `STOP`, `paused-until.txt`.

## Рабочее дерево ревью

Создаётся один раз (уже создано 16.12.2026):

```
git worktree add --detach D:\sc_review origin/claude/m15-ux-and-beyond
robocopy Library D:\sc_review\Library /E
```

Удалить:

```
git worktree remove D:\sc_review
```

**Тяжёлая операция под общей блокировкой:**

```
heavy.ps1 -Project <путь> -UnityArgs '-runTests','-testPlatform','EditMode' -Label <имя>
```

## Что делает один цикл (v2)

Задачи цикла — замечания `[AI-REVIEW]` и самоаудит новых коммитов PR. Агент работает в `D:\sc_review` на ветке `claude/review/pr<N>-<sha7>`. Его исправления уходят черновым PR в ветку исходного PR.

Ниже — исходное описание; пропуск цикла при грязном основном дереве и открытом Unity отменён в v2.

**Проверка хелперов цикла** (лимит попыток, продолжение ветки ревью):

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Automation\Tests\loop-helpers.tests.ps1
```

## Что делает один цикл

1. Проверяет STOP, паузу после лимита и блокировку.
2. Читает открытые PR (`gh`) и в них комментарии трёх видов: обсуждение, построчные, ревью. Выбирает `[AI-REVIEW]` от авторов из `reviewer_logins`, кроме уже закрытых.
3. Нет новых — заканчивает работу без отчёта.
4. Пропускает цикл, если рабочее дерево грязное или открыт Unity.
5. Запускает `claude -p` с ограниченным списком инструментов и тайм-аутом 90 минут. Каждый раз обрабатывается не больше трёх замечаний, на одно замечание — не больше трёх попыток.
6. Публикует ответы `[CLAUDE-RESPONSE]` и записывает статусы.

## Ограничения

- Проверить автора ChatGPT отдельно от владельца нельзя: оба пишут как `fayymar`. См. `docs/AI_COLLABORATION.md`.
- Задача Планировщика выполняется, только пока пользователь вошёл в систему, а ПК включён.
- Расход идёт из подписки Claude Code: каждый цикл с агентом тратит лимит. Циклы без новых замечаний агента не запускают.
- Агент работает в том же рабочем дереве, поэтому на время цикла интерактивную работу лучше не начинать (см. `status.ps1`).
