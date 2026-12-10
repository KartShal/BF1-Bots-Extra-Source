# План: бронепоезд у обеих команд (проба бегемотов v0.3)

Открытая задача 2 из `docs/NOTES.md`. Мод `BF1-Behemoth-Start.fbmod` v0.2 (`tools/src/ExportBehemoth.cs`) в «Завоевании» вызывает бегемота команде 1 на старте, а команде 2 сразу после появления первого. Но второй поезд, скорее всего, не появляется.

Что выяснено по данным игры (Explore, 10 декабря):
- поезд вызывается из файла стоянки `Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_ArmoredTrain_<карта>`; на Синае таких стоянок в уровне две (по одной на команду);
- в каждом из шести файлов (`Desert`, `Amiens`, `Forest`, `Suez`, `Giant`, `Giant_Snow`) ровно один объект `VehicleSpawnReferenceObjectData` с `MaxCountSimultaneously=1`, `TotalCountSimultaneouslyOfType=1`, `...Team1=-1`, `...Team2=-1`; значение записано прямо в поле, ничем не подключается;
- `TotalCountSimultaneouslyOfType=1` значит «такой машины на всей карте не больше одной», поэтому вторая стоянка не может выпустить поезд.

Решение: в тех же шести файлах поменять `TotalCountSimultaneouslyOfType` 1 → 2 (один байт в исходных байтах). `MaxCountSimultaneously` (по одному на стоянку) не трогать. Дирижабли и линкоры вызываются иначе, в эту версию не входят.

Пересечение: проба `supertank` ставит `BF1-SuperTank.fbmod` после этого мода, и он целиком заменяет `SpawnerPrefab_ArmoredTrain_Desert` (там лимит уже 2). Это нормально.

## [x] 1. ExportBehemoth: лимит поездов 1 → 2
- Файл: `tools/src/ExportBehemoth.cs` (изменить).
- Шаги:
  1) В шапку файла (комментарии вверху) после пункта про «spawn message no longer removes…» добавить пункт:
     `//  - the armored trains' spawners allow two trains on the map instead of one (TotalCountSimultaneouslyOfType 1 -> 2),`
     `//    so the second team's spot can fill too.`
  2) В класс `Tool` добавить константу:
     ```csharp
     static readonly string[] Trains = { "Desert", "Amiens", "Forest", "Suez", "Giant", "Giant_Snow" };
     ```
  3) Добавить два метода (после метода `Check`):
     ```csharp
     // The limits of the one vehicle spot of a spawner file: map-wide, per spot, per team 1, per team 2.
     static string Limits(EbxAsset asset) {
         List<object> spots = asset.Objects.Where(o => o.GetType().Name == "VehicleSpawnReferenceObjectData").ToList();
         Need(spots.Count == 1, "expected one vehicle spot, got " + spots.Count);
         object s = spots[0];
         return Get(s, "TotalCountSimultaneouslyOfType") + "/" + Get(s, "MaxCountSimultaneously") + "/"
             + Get(s, "TotalCountSimultaneouslyOfTypeTeam1") + "/" + Get(s, "TotalCountSimultaneouslyOfTypeTeam2");
     }

     // Two trains of this kind on the map instead of one: the stored 1 of TotalCountSimultaneouslyOfType becomes 2.
     static Change PatchTrainLimit(string name) {
         Change file = Open(name);
         Need(Limits(Parse(file.Original)) == "1/1/-1/-1", name + ": unexpected limits " + Limits(Parse(file.Original)));
         var hits = new List<int>();
         for (int p = 0; p + 4 <= file.Original.Length; p += 4) {
             if (BitConverter.ToInt32(file.Original, p) != 1) continue;
             byte[] test = (byte[])file.Original.Clone();
             BitConverter.GetBytes(2).CopyTo(test, p);
             string now;
             try { now = Limits(Parse(test)); } catch (Exception) { continue; }
             if (now == "2/1/-1/-1") hits.Add(p);
         }
         Need(hits.Count == 1, name + ": the limit is stored at " + hits.Count + " places");
         BitConverter.GetBytes(2).CopyTo(file.Patched, hits[0]);
         Need(Changed(Links(file.Original), Links(file.Patched)).Count == 0, name + ": connections changed");
         int differs = Enumerable.Range(0, file.Original.Length).Count(i => file.Original[i] != file.Patched[i]);
         Need(file.Original.Length == file.Patched.Length && differs == 1, name + ": " + differs + " bytes changed");
         Console.WriteLine("{0}\r\n  TotalCountSimultaneouslyOfType 1 -> 2", name);
         return file;
     }
     ```
  4) В `Run`: строку `var changes = new List<Change> { rules, request };` заменить на
     ```csharp
     var changes = new List<Change> { rules, request };
     foreach (string map in Trains) changes.Add(PatchTrainLimit("Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_ArmoredTrain_" + map));
     ```
  5) В `ModSettings`: `Version = "0.3"`, `Description = "Conquest: both teams get their behemoth at the start of the match; two armored trains allowed on the map. Trial."`.
- Не трогать: остальной код `ExportBehemoth.cs` (`Rewire`, `Replace`, проверку после записи), другие файлы.
- Проверка (из корня репозитория):
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 -Run "$env:USERPROFILE\Downloads\BF1-tools\run"
  ```
  Ожидается строка `compiled N, failed:` с пустым списком после двоеточия.
- Готово, когда: сборка без ошибок. Мод не запускать и не копировать: это задача 2.

## [x] 1б. Перебор только по месту поля (исправление задачи 1)
Первый запуск задачи 2 упал с `StackOverflowException` (его нельзя поймать `catch`): перебор подставлял 2 вместо любой единицы, в том числе в таблицу описания типов в начале файла, и чтение уходило в бесконечную рекурсию. По байтам `Desert` и `Amiens`: поля пятна идут подряд `MaxCount=-1, MaxCountSimultaneously=1, TotalCountSimultaneouslyOfType=1, ...Team1=-1, ...Team2=-1`, и сочетание `1, 1, -1, -1` в каждом файле встречается один раз (смещение 24000 и 22544).
- Файл: `tools/src/ExportBehemoth.cs` (изменить), метод `PatchTrainLimit`.
- Шаги: в цикле `for` заменить строку
  `if (BitConverter.ToInt32(file.Original, p) != 1) continue;`
  на
  ```csharp
  // Only where the spot's fields lie in a row: MaxCountSimultaneously=1, this field=1, Team1=-1, Team2=-1.
  // Trying other places can wreck the type tables in front, and the reader then overflows the stack.
  if (p < 4 || p + 12 > file.Original.Length || BitConverter.ToInt32(file.Original, p - 4) != 1 || BitConverter.ToInt32(file.Original, p) != 1
      || BitConverter.ToInt32(file.Original, p + 4) != -1 || BitConverter.ToInt32(file.Original, p + 8) != -1) continue;
  ```
- Не трогать: остальное.
- Проверка: сборка `tools\build.ps1` как в задаче 1 (`compiled N, failed:` с пустым списком).

## [x] 2. Сделать мод v0.3 и проверить
- Файлы: `BF1-Bots-Extra/files/mods/BF1-Behemoth-Start.fbmod` (заменить).
- Шаги (PowerShell, `$R="$env:USERPROFILE\Downloads\BF1-tools\run"`, `$G=<папка игры из CLAUDE.local.md>`, `$O="$env:USERPROFILE\Downloads\BF1-tools\out-behemoth3"`):
  1) Из папки `$R`: `.\ExportBehemoth.exe $R $G $O`. Ожидается: два файла правил, затем шесть блоков `Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_ArmoredTrain_...` с `TotalCountSimultaneouslyOfType 1 -> 2` и последняя строка `verified BF1-Behemoth-Start.fbmod: 8 files, ...`.
  2) Из папки `$R`: `.\StructDiff.exe $R $G "$O\BF1-Behemoth-Start.fbmod"` и `.\ModList.exe $R "$O\BF1-Behemoth-Start.fbmod"`. Вывод сохранить в `$O\structdiff.txt` и `$O\modlist.txt`, в отчёт дать только последние 30 строк каждого.
  3) Скопировать `$O\BF1-Behemoth-Start.fbmod` поверх `BF1-Bots-Extra\files\mods\BF1-Behemoth-Start.fbmod`.
  4) Из корня репозитория: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial behemoth -DryRun`.
- Не трогать: папку игры (`-DryRun` в неё не пишет), `.cs` файлы. Игру не запускать.
- Проверка: шаг 1 кончается `verified ... 8 files`, шаг 4 выводит `check ok`.
- Готово, когда: оба вывода как ожидается, в репозитории изменился только `.fbmod`.

## [x] 3. Сторож и в пробном запуске
Зачем: пробные ярлыки запускают игру через `test-trial.ps1`, а сторож (`watchdog.ps1`, закрывает игру, зависшую на выходе в меню) стартует только из меню и `2-play.bat`. 10 декабря в 16:21 проба зависла на выходе и сторожа не было.
- Файл: `tools/scripts/test-trial.ps1` (изменить). Больше ничего не трогать.
- Шаги:
  1) Сразу после последней строки `Start-Process -FilePath "$game\BF1OFFLINE.exe" ...` добавить запуск сторожа так же, как в `Menu.cs` (`StartWatchdog`): скрытый `powershell.exe` со скриптом `$files\watchdog.ps1` и параметром `-Reports "$game\reports"`.
  2) Готовая строка (вставить как есть):
     ```powershell
     # The same watchdog as the menu's: closes the game if it freezes on the way to the main menu.
     $watchdog = Join-Path $files 'watchdog.ps1'
     if (Test-Path -LiteralPath $watchdog) {
         Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$watchdog`"", '-Reports', "`"$game\reports`"")
     }
     ```
  3) В шапке файла (строки 1–4) ничего не менять, кроме: после строки `# The normal profile and the menu are not touched. ...` добавить строку `# The menu's watchdog starts with the game, as with the menu's Play.`
- Не трогать: `watchdog.ps1`, `Menu.cs`, `install.ps1`, ярлыки `.bat`.
- Проверка (из корня репозитория, PowerShell):
  - `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial behemoth -DryRun` — ожидается `check ok` в конце.
  - `Invoke-ScriptAnalyzer -Path tools\scripts\test-trial.ps1 -Severity Error,Warning` — показать вывод целиком; новых замечаний на добавленных строках быть не должно.
  - `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-watchdog.ps1` — ожидается `watchdog test ok`.
- Игру не запускать (без `-DryRun` скрипт запустит игру).
- Готово, когда: все три проверки как ожидается, `git diff` показывает изменения только в `tools/scripts/test-trial.ps1`.

## После задач (делает архитектор)
- Посмотреть diff и вывод StructDiff/ModList, отметить задачи, записать в `docs/NOTES.md`, закоммитить.
- Пользователь проверяет в игре ярлыком `BF1_test_behemoth.bat` (Синай, «Завоевание»): появились ли поезда у обеих команд и не мешают ли они друг другу на рельсах. До этого — «не проверено в игре».
