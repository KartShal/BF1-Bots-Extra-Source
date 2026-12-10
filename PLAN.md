# План: автозакрытие игры при зависании на «выходе в меню» и README

Открытая задача 4 из `docs/NOTES.md`. С ИИ-патчем примерно половина выходов в меню виснет на чёрном экране.

Что выяснено по журналам `reports\runtime_<pid>.log` (их пишет бот-мод, `<pid>` это id процесса игры):
- выход в меню начинается строкой `frontend_local_leave_queued`;
- в живом главном меню журнал пополняется постоянно (`server_tick_rate` раз в секунду), самая длинная пауза после выхода 4,3 с;
- при зависании журнал после `frontend_local_leave_queued` (и `local_native_files_saved`, то есть прогресс уже сохранён) просто замолкает, а процесс остаётся;
- загрузка новой карты начинается строкой `frontend_local_load_queued`.

Решение: маленький скрипт-сторож. Меню запускает его скрыто вместе с игрой. Он читает только журнал (в память игры не лезет) и, если после выхода в меню журнал молчит 60 с, а процесс жив, закрывает процесс (то же, что Alt+F4 / снять задачу).

## [x] 1. Скрипт-сторож watchdog.ps1
- Файл: `BF1-Bots-Extra/files/watchdog.ps1` (создать). Windows PowerShell 5.1, без внешних модулей. Кодировка UTF-8 с BOM, комментарии по-английски (как в `install.ps1`).
- Параметры:
  ```powershell
  param(
      [Parameter(Mandatory)][string]$Reports,      # папка reports игры
      [int]$Seconds = 60,                          # сколько секунд тишины журнала после выхода в меню считать зависанием
      [int]$Poll = 2,                              # как часто проверять, секунд
      [int]$WaitLog = 300,                         # сколько ждать появления журнала, секунд
      [string[]]$Names = @('BF1OFFLINE', 'bf1'),   # какие имена процесса можно закрывать
      [string]$LogFile = (Join-Path $PSScriptRoot 'work\watchdog.log')
  )
  ```
- Шаги:
  1) `$started = Get-Date`. Функция `Note([string]$text)`: создаёт папку `$LogFile`, если её нет, и дописывает строку `"{0:yyyy-MM-dd HH:mm:ss} {1}"` (UTF-8) в `$LogFile`, и пишет её же через `Write-Output`.
  2) Ждать журнал: каждые `$Poll` с искать в `$Reports` файлы `runtime_*.log` с `CreationTime -ge $started.AddSeconds(-10)`; взять самый новый по `CreationTime`. Если за `$WaitLog` с не нашёлся: `Note 'no log'`, `exit 0`. Если папки `$Reports` нет, тоже ждать (бот-мод создаёт её сам).
  3) Из имени файла `runtime_(\d+)\.log` взять `$gamePid`. `Get-Process -Id $gamePid -ErrorAction SilentlyContinue`; если процесса нет: `Note "game closed pid=$gamePid"`, `exit 0`. Если его `ProcessName` не входит в `$Names` (без учёта регистра): `Note "not a game process: <имя>"`, `exit 0`. Запомнить объект процесса в `$game`.
  4) Цикл раз в `$Poll` с:
     - если `$game.HasExited` (перед этим `$game.Refresh()`): `Note "game closed pid=$gamePid"`, `exit 0`;
     - прочитать новые байты журнала с позиции `$pos` (начально 0): `[IO.File]::Open($path, 'Open', 'Read', 'ReadWrite, Delete')`, `Seek($pos)`, `StreamReader` в UTF-8, `ReadToEnd()`, `$pos = $stream.Position` после чтения (или длина потока), закрыть. Если файл не открылся, пропустить этот шаг.
     - если прочитано что-то (длина > 0): `$lastGrowth = Get-Date`; к тексту спереди приклеить `$tail` (последние 200 символов прошлого куска, чтобы не потерять строку на стыке), затем `$tail` = последние 200 символов нового текста.
     - в тексте найти **последнее** вхождение `frontend_local_leave_queued` и последнее вхождение `frontend_local_load_queued` (`LastIndexOf`). Если есть leave и (нет load или leave стоит позже load): `$armed = $true`. Если есть load и он позже leave (или leave нет): `$armed = $false`.
     - если `$armed` и `((Get-Date) - $lastGrowth).TotalSeconds -ge $Seconds` и процесс жив: `Note "frozen at exit to menu: no log for $Seconds s, closing pid=$gamePid"`, `Stop-Process -Id $gamePid -Force`, `Note 'closed'`, `exit 0`.
  5) Весь скрипт в `try { ... } catch { Note ("error: " + $_.Exception.Message); exit 1 }`.
- Не трогать: остальные файлы. Не читать `config.txt`. В журнале сторожа не писать ничего, кроме строк выше.
- Проверка: `powershell -NoProfile -Command "$e = $null; $null = [System.Management.Automation.Language.Parser]::ParseFile('BF1-Bots-Extra\files\watchdog.ps1', [ref]$null, [ref]$e); $e.Count"` из корня репозитория выводит `0`.
- Готово, когда: файл есть, разбор без ошибок. Работу проверяет задача 2.

## [x] 2. Проверка сторожа без игры
- Файл: `tools/scripts/test-watchdog.ps1` (создать). UTF-8 с BOM.
- Что делает: вместо игры запускает пустой процесс `Start-Process powershell -ArgumentList '-NoProfile','-Command','Start-Sleep 300' -WindowStyle Hidden -PassThru` и пишет поддельный журнал во временную папку `Join-Path $env:TEMP ("bf1-watchdog-test-" + [guid]::NewGuid())`. Сторож запускать так: `Start-Process powershell -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',"`"$watchdog`"",'-Reports',"`"$dir`"",'-Seconds','6','-Poll','1','-WaitLog',<n>,'-Names','powershell','-LogFile',"`"$dir\watchdog.log`"" -WindowStyle Hidden -PassThru`, где `$watchdog` = `BF1-Bots-Extra\files\watchdog.ps1` относительно корня репозитория (`$PSScriptRoot\..\..`). Строки журнала дописывать `Add-Content -Encoding UTF8`, формат `ms=1000 thread=1 server_tick_rate native_frames=60`.
- Три случая, у каждого своя папка и свой пустой процесс; сторож запускается **до** создания журнала, затем `Start-Sleep 1`, затем создаётся `runtime_<pid пустого процесса>.log`:
  - A (зависание), `-WaitLog 30`: 3 обычные строки, строка `ms=2000 thread=1 frontend_local_leave_queued level=Levels/Frontend/Frontend native_owned_message=1`, дальше ничего. Ждать до 25 с, пока пустой процесс не завершится. Ожидается: процесс завершён, сторож завершился, в `watchdog.log` есть `closed`.
  - B (меню живо, потом загрузка карты), `-WaitLog 30`: строка leave, затем 12 с каждую секунду обычная строка; потом строка `ms=9000 thread=1 frontend_local_load_queued level=Levels/MP/MP_Desert/MP_Desert`; потом 10 с ничего. Ожидается: пустой процесс жив. Затем тест сам `Stop-Process` пустой процесс, ждёт до 10 с завершения сторожа; в `watchdog.log` есть `game closed` и нет слова `frozen`.
  - C (журнала нет), `-WaitLog 4`: журнал не создавать. Ожидается: сторож завершился за 15 с, в `watchdog.log` есть `no log`, пустой процесс жив (тест его потом закрывает).
- В конце удалить временные папки и закрыть все свои оставшиеся процессы (только те, что запустил тест, по их `Id`). Вывод: на каждый случай строка `A ok` / `A FAIL: <почему>` и т. д., последней строкой `watchdog test ok` или `watchdog test FAILED`; код выхода 0 или 1.
- Не трогать: `watchdog.ps1` (если тест не проходит из-за сторожа, остановиться и описать, что видно в `watchdog.log`). Папку игры не трогать.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-watchdog.ps1` — последняя строка `watchdog test ok`.
- Готово, когда: все три случая ok.

## [x] 3. Меню запускает сторожа вместе с игрой
- Файл: `BF1-Bots-Extra/files/Menu.cs` (изменить).
- Функция: метод `void Start(string arguments)` (около строки 447). Через него идут оба запуска: «ИГРАТЬ» и «ИГРАТЬ ЭТОТ РЕЖИМ».
- Шаги: 1) после строки `Process.Start(...BF1OFFLINE.exe...)` вызвать новый метод `StartWatchdog();` 2) добавить под `Start` метод:
  ```csharp
  // Closes the game when it freezes on the way to the main menu (see watchdog.ps1). It only reads the bot mod's log.
  void StartWatchdog() {
      string script = Path.Combine(files, "watchdog.ps1");
      if (!File.Exists(script)) return;
      try {
          Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + Quote(script)
              + " -Reports " + Quote(Path.Combine(game.Text, "reports"))) { UseShellExecute = false, CreateNoWindow = true });
      }
      catch (Win32Exception) { }
  }
  ```
- Не трогать: остальное в `Menu.cs`, другие `.cs`.
- Проверка: собрать меню строкой `csc` из `BF1-Bots-Extra/START.bat`, но с выводом во временную папку, без запуска:
  ```powershell
  $FW="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $D="BF1-Bots-Extra\files"; $O="$env:TEMP\bf1-menu-check"; New-Item -ItemType Directory -Force $O | Out-Null
  & "$FW\csc.exe" /nologo /codepage:65001 /target:winexe "/out:$O\Menu.exe" "/reference:$FW\WPF\PresentationFramework.dll" "/reference:$FW\WPF\PresentationCore.dll" "/reference:$FW\WPF\WindowsBase.dll" "/reference:$FW\System.Xaml.dll" /reference:System.Core.dll /reference:System.Windows.Forms.dll "$D\Ui.cs" "$D\Menu.cs" "$D\Servers.cs" "$D\Behaviour.cs" "$D\WeaponsMenu.cs"; "exit=$LASTEXITCODE"
  ```
  Ожидается `exit=0` и ни одной строки `error`. `Menu.exe` не запускать.
- Готово, когда: сборка без ошибок, diff только в `Start` и новом методе.

## [x] 4. Сторож в 2-play.bat и в архиве
- Файлы: `BF1-Bots-Extra/files/install.ps1`, `tools/scripts/makezip.py` (изменить).
- Шаги:
  1) `install.ps1`, строка с `$lines += "start `"`" /D `"%GAME%`" ...$arguments", 'exit /b 0', ...`: между строкой запуска игры и `'exit /b 0'` вставить строку
     `"start `"`" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$files\watchdog.ps1`" -Reports `"%GAME%\reports`""`
     (`$files` в скрипте уже есть: папка `files`). Если `$files` в этом месте не определена, остановиться и написать об этом.
  2) `makezip.py`: в список `names` после `'files/uninstall.ps1'` добавить `'files/watchdog.ps1'`.
- Не трогать: остальную логику установщика.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial behemoth -DryRun` — ожидается `check ok`; затем показать содержимое `BF1-Bots-Extra\files\work\2-play.bat`, если сухой прогон его создал (в нём должна быть строка со `watchdog.ps1`). Если `test-trial.ps1` не создаёт `2-play.bat`, просто приложить вывод.
- Готово, когда: `check ok`, строка добавлена в обоих файлах.

## [x] 5. README: догнать меню и описать сторожа
- Файлы: `README_RU.txt` (корень репозитория), `BF1-Bots-Extra/README_EN.txt`, `BF1-Bots-Extra/README_ES.txt` (изменить). Кодировка как сейчас (UTF-8 с BOM), строки до ~95 символов.
- Шаги:
  1) `README_RU.txt` привести в соответствие с `README_EN.txt` (EN сейчас полнее): добавить то, чего в RU нет — второе оружие элитных классов, «Броня элитных классов ×2», «Элитные боты (нужен ИИ-патч)», абзац про отключённую разминку, раздел «БОТЫ» (`!setbot 64`, «Настроить ботов», лимит экипажей 14 → 24-32), обновлённое «ЧТО ПРОВЕРЕНО» и «ЕСЛИ ЧТО-ТО НЕ ТАК», последний абзац про `ModData\BF1_Extra` и `CryptBase.dll`. Устаревшую фразу «ИИ-патч ... НЕ советуем» заменить переводом соответствующего абзаца EN. Писать просто, по-русски, без канцелярита. Названия кнопок брать из `Menu.cs` (русские строки `T("…"`).
  2) Во всех трёх файлах в разделе об ошибках (RU «ЕСЛИ ЧТО-ТО НЕ ТАК», EN «IF SOMETHING GOES WRONG», ES — соответствующий раздел) добавить пункт:
     - RU: `- Зависание на чёрном экране при выходе в меню: если игру запустили кнопкой "ИГРАТЬ", она сама закроется примерно через минуту (прогресс к этому времени уже сохранён). Если нет, закройте её Alt+F4.`
     - EN: `- Black screen at "exit to menu": when the game was started with "PLAY", it closes by itself after about a minute (your progress is already saved by then). Otherwise close it with Alt+F4.`
     - ES: тот же смысл по-испански.
  3) Во всех трёх файлах в разделе об оружии/кнопках добавить по короткому абзацу о двух окнах из шапки меню: «Поведение ботов…» (настройки ИИ-патча bf1_bot-Optimize: урон, запреты, классы ботов, техника; меняет только изменённые строки `bf1bot_tweaks.ini`) и «Настроить серверы…» (свои настройки для каждой карты и режима; запуск кнопкой «ИГРАТЬ ЭТОТ РЕЖИМ», потом в игре выбрать ту же карту и режим). Английские и испанские названия кнопок брать из `Menu.cs` / `Servers.cs`.
- Не трогать: смысл существующих абзацев EN/ES, кроме добавлений.
- Проверка: `python -I -X utf8 -c "import sys; [print(p, open(p,'rb').read(3)==b'\xef\xbb\xbf', max(len(l) for l in open(p,encoding='utf-8-sig'))) for p in sys.argv[1:]]" README_RU.txt BF1-Bots-Extra/README_EN.txt BF1-Bots-Extra/README_ES.txt` — у каждого `True` и длина не больше ~110; плюс `git diff --stat`.
- Готово, когда: три файла обновлены, личных путей в них нет.

## После задач (делает архитектор)
- Записать итог в `docs/NOTES.md` (задачи 4 и 5 → сделано, «не проверено в игре»).
- Проверять в игре: пользователь. Ожидаем: при зависании на выходе в меню игра закрывается примерно через минуту, в `BF1-Bots-Extra\files\work\watchdog.log` строка `closed`.
