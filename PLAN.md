# План: проба постоянной бури (BFServer.EnableAlwaysFog)

Что выяснено (11 декабря, см. `docs/NOTES.md`, раздел «Погода и события карт»):
- Настройка частного сервера `BFServer.EnableAlwaysFog` (в `Gameplay/MiscPrefabs/Custom_Game_Prefab`) включает в контроллере погоды «свою погоду» с типом 4 (буря/сильный туман) на весь раунд.
- Соседние настройки того же файла (`Server.VehicleRespawnTimeScale`) уже работают как аргументы запуска, поэтому проба: запустить игру с `-BFServer.EnableAlwaysFog true`. Мод данных не нужен.
- Проба идёт на обычном профиле меню `ModData/BF1_Extra` (он уже собран меню), без пересборки. Если профиля нет, игра запускается без `-dataPath`.

## [x] 1. Проба `-Trial fog` в test-trial.ps1
- Файл: `tools/scripts/test-trial.ps1` (изменить)
- Шаги:
  1) В шапке после строки про `-Trial custom` добавить строку комментария:
     `#   -Trial fog        weather type 4 (storm or thick fog) all round: launch argument -BFServer.EnableAlwaysFog true, the menu's profile BF1_Extra as it is, nothing built (BF1_test_fog.bat)`
  2) В `param(...)` в `ValidateSet` добавить `'fog'` последним: `'behemoth', 'supertank', 'variants', 'custom', 'fog'`.
  3) В хеш-таблице `$mods` добавить последним элементом `fog = @()`.
  4) Сразу после строки `$pack = "BF1_Extra_$Trial"` добавить:
     ```powershell
     # The fog trial builds nothing: it starts the menu's own profile with one more launch argument.
     $fog = $Trial -eq 'fog'
     if ($fog) { $pack = 'BF1_Extra' }
     ```
  5) Строку `$built = "$game\ModData\$pack\patch\mods.json"` и следующий за ней блок `$stale = ...` (2 строки) и весь блок `if ($DryRun -or $Reinstall -or $stale ...) { ... }` обернуть в `if (-not $fog) { ... }` (с отступом 4 пробела внутри). Для `fog` при `-DryRun` вывести строку `Write-Host 'check ok (fog: nothing to build)'` и выйти (`return`) — это поставить до строки `if ($DryRun) { return }`, внутри ветки `else` нового `if`.
  6) Строку `if (-not (Test-Path -LiteralPath "$game\ModData\$pack\Patch\layout.toc")) { throw 'Пробный профиль не создан.' }` заменить на:
     ```powershell
     $hasProfile = Test-Path -LiteralPath "$game\ModData\$pack\Patch\layout.toc"
     if (-not $hasProfile -and -not $fog) { throw 'Пробный профиль не создан.' }
     ```
  7) Строку `$run = "-dataPath `"ModData/$pack`""` заменить на:
     ```powershell
     $run = ''
     if ($hasProfile) { $run = "-dataPath `"ModData/$pack`"" }
     ```
  8) После строки `if ($score -in '2', '3', '5') { ... }` добавить:
     `if ($fog) { $run += ' -BFServer.EnableAlwaysFog true' }`
- Не трогать: остальные пробы, `install.ps1`, меню, `ModData`.
- Проверка (обе команды из корня репозитория):
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial fog -DryRun` — ожидается строка `check ok (fog: nothing to build)`.
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial behemoth -DryRun` — как раньше, ожидается `check ok`.
  `powershell -NoProfile -Command "Invoke-ScriptAnalyzer -Path tools\scripts\test-trial.ps1 -Severity Error,Warning"` — ошибок нет, новых предупреждений нет (сравнить с `git stash` версией не нужно: просто привести вывод).
- Готово, когда: обе проверки дают ожидаемые строки, игра не запускалась.
