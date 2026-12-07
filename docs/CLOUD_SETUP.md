# Claude Code Web / GameCI / Remote Control

## Сейчас
Открой https://claude.ai/code, подключи GitHub и выдай Claude доступ только к fayymar/space_cleaner. Выбери main и START_PROMPT.md. При необходимости настрой разрешённый сетевой доступ к официальным ресурсам Unity/GameCI. Не передавай пароли в чат. Claude работает в облаке, не видит локальный Unity. Документация: https://code.claude.com/docs/en/claude-code-on-the-web

## Реальная компиляция
После появления Assets, Packages, ProjectSettings и точного ProjectVersion.txt настрой GitHub Actions/GameCI. Сначала проверь наличие нужного Unity Editor image для выбранного патча и Windows build target. Используй официальные инструкции https://game.ci/docs/github/getting-started/ и https://game.ci/docs/github/activation/ для лицензии. GitHub Settings → Secrets and variables → Actions → New repository secret. Для Personal GameCI документирует UNITY_LICENSE, UNITY_EMAIL, UNITY_PASSWORD; проверь актуальный способ активации для своего типа лицензии. Вводить значения только в защищённые настройки, не в файлы и не в чаты. Не используй секреты в PR из форков.

Подготовь workflow с workflow_dispatch (только ручной запуск), permissions contents: read, проверкой структуры проекта, официальным GameCI unity-test-runner и unity-builder (совместимые версии из документации), targetPlatform StandaloneWindows64, upload-artifact с полным каталогом билда, тестами и логами. Если нужен генератор сцены до сборки, используй custom build method с идемпотентным Bootstrap; убедись, что тесты тоже получают нужные fixtures. Зафиксируй версии actions/контейнеров после проверки. Не включай триггер на каждый push до оценки стоимости и лимитов. Настоящий workflow добавляется на M0 вместе с проектом, чтобы не запускать заведомо нерабочую сборку.
После успеха: Actions → нужный run → Artifacts → скачать ZIP, распаковать целиком, запустить .exe рядом с Data и DLL. EXE сам по себе недостаточен.

## Дома
Установи Unity Hub, нужный патч Unity 6.3 LTS с Windows Build Support и Claude Code. Клонируй/обнови репозиторий, выбери ветку с кодом, открой проект в Unity Hub; следуй README и фактическому отчёту Claude. Для Remote Control используй официальную инструкцию https://code.claude.com/docs/en/remote-control ; локальный процесс должен работать, права доступа настраивай минимально. Не одновременно меняй те же файлы в облаке и локально.
