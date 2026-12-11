# План: выбор погоды в меню

Что выяснено (11 декабря, разбор `Gameplay/WorldSequencer/WS_WeatherController`, см. `docs/NOTES.md`):
- Настройка `SyncedBFSettings.WeatherSequencerState` (целое). Если она не равна −1, контроллер в начале раунда сразу ставит погоду с этим номером и закрывает случайную смену погоды. Номера: 0 солнце, 1 пасмурно, 2 дождь, 3 средний туман, 4 близкий туман, 5 буря. Других нет.
- Значит, мод не нужен: как и очки (`-SyncedBFSettings.TicketCountScale`), погода передаётся аргументом запуска `-SyncedBFSettings.WeatherSequencerState N`. Переустановка не нужна.
- В игре проверено только `-BFServer.EnableAlwaysFog true` (тип 4, близкий туман). Сама `WeatherSequencerState` в игре не проверена.

Хранение: значение `"-1"` (как в игре) или `"0"`…`"5"`. В `menu.ini` ключ `weather`. В сохранённых серверах это 11-е поле строки `Options.Store()`.

## [x] 1. Меню: выбор погоды (Menu.cs и Servers.cs)
- Файлы: `BF1-Bots-Extra/files/Menu.cs`, `BF1-Bots-Extra/files/Servers.cs` (изменить)
- Шаги в `Menu.cs`, класс `Options` (около строки 554):
  1) После `public static readonly string[] Scores = { "1", "2", "3", "5" };` добавить:
     ```csharp
         // SyncedBFSettings.WeatherSequencerState: -1 as in the game (random weather late in the round), 0 sun, 1 overcast, 2 rain, 3 fog, 4 thick fog, 5 storm.
         public static readonly string[] Weathers = { "-1", "0", "1", "2", "3", "4", "5" };
     ```
  2) Строку `public string Sinai = "0", Score = "1";` заменить на `public string Sinai = "0", Score = "1", Weather = "-1";`
  3) Комментарий `// What has to be built into the game folder. Respawn and score are not part of it: they are passed at start.` заменить на `// What has to be built into the game folder. Respawn, score and weather are not part of it: they are passed at start.`
  4) В `InstallFlags` в конец строки, после `+ " -Score " + Score`, дописать `+ " -Weather " + Weather`.
  5) В `LaunchArguments` после строки `if (Score != "1") ...` добавить:
     `        if (Weather != "-1") arguments += " -SyncedBFSettings.WeatherSequencerState " + Weather;`
  6) В `Store()` в конец массива после `YN(Custom)` дописать `, Weather`.
  7) В `Parse`: комментарий `// Reads the current 10 fields (with the custom C96), the older 9 (with elite bots), ...` заменить началом `// Reads the current 11 fields (with the weather), the older 10 (with the custom C96), 9 (with elite bots), ...` (остальное как было). Условие `p.Length >= 6 && p.Length <= 10 && !oldNine` заменить на `p.Length >= 6 && p.Length <= 11 && !oldNine`. В том же `new Options { ... }` после `Custom = p.Length >= 10 && p[9] == "y"` дописать `, Weather = p.Length >= 11 && Weathers.Contains(p[10]) ? p[10] : "-1"`.
- Шаги в `Menu.cs`, окно меню:
  8) Объявление `ComboBox languages, score, sinai;` (строка 53) заменить на `ComboBox languages, score, sinai, weather;`
  9) После вызова `Tip(scoreRow, ...);` (он заканчивается строкой `"Puntos o tiques para ganar. Vale para todos los modos y se aplica al pulsar JUGAR."));`) вставить блок:
     ```csharp
             weather = Ui.Combo(new string[0], 0);
             int weatherStart = Math.Max(0, Array.IndexOf(Options.Weathers, Read("weather", "-1")));
             translate.Add(() => {
                 int chosen = weather.Items.Count > 0 ? weather.SelectedIndex : weatherStart;
                 bool before = loading;
                 loading = true;
                 Ui.Fill(weather, new[] {
                     Say(T("как в игре", "as in the game", "como el juego")), Say(T("солнце", "sun", "sol")), Say(T("пасмурно", "overcast", "nublado")),
                     Say(T("дождь", "rain", "lluvia")), Say(T("туман", "fog", "niebla")), Say(T("густой туман", "thick fog", "niebla densa")), Say(T("буря", "storm", "tormenta")) }, chosen);
                 loading = before;
             });
             weather.SelectionChanged += (s, e) => Changed();
             TextBlock sky = Caption(Ui.Label(""), T("Погода", "Weather", "Clima"));
             sky.Width = 130;
             DockPanel weatherRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
             weatherRow.Children.Add(sky);
             weatherRow.Children.Add(weather);
             // The game's own weather sequencer setting, passed at start: the chosen weather is on from the start and stays all round.
             Tip(weatherRow, T("Погода на весь бой с самого начала. «Как в игре» — обычная случайная смена погоды в середине боя. Применяется при нажатии «ИГРАТЬ».",
                 "Weather for the whole match from the start. 'As in the game' is the usual random change in mid-match. Takes effect when you press PLAY.",
                 "Clima para toda la partida desde el inicio. 'Como el juego' es el cambio aleatorio habitual a mitad de partida. Se aplica al pulsar JUGAR."));
     ```
  10) Строку `Border match = Card(T("Матч", "Match", "Partida"), Ui.Stack(respawn, scoreRow));` заменить на ту же с `Ui.Stack(respawn, scoreRow, weatherRow)`.
  11) В `Everything`: в строке `if (!on) { ...; score.SelectedIndex = 0; }` после `score.SelectedIndex = 0;` дописать ` weather.SelectedIndex = 0;`
  12) После строки `string Score { get { return Options.Scores[Math.Max(0, score.SelectedIndex)]; } }` добавить:
      `    string Weather { get { return Options.Weathers[Math.Max(0, weather.SelectedIndex)]; } }`
  13) В `CurrentOptions()` после `Score = Score,` дописать ` Weather = Weather,`.
  14) В `Save()` после строки `saved["score"] = Score;` добавить `        saved["weather"] = Weather;`
- Шаги в `Servers.cs`:
  15) `ComboBox sinai, score;` заменить на `ComboBox sinai, score, weather;`
  16) После строки `scoreRow.Children.Add(score);` (около 139) добавить:
      ```csharp

              TextBlock weatherLabel = Ui.Label(Say("Погода:", "Weather:", "Clima:"));
              weatherLabel.Width = 200;
              weather = Ui.Combo(new[] { Say("как в игре", "as in the game", "como el juego"), Say("солнце", "sun", "sol"), Say("пасмурно", "overcast", "nublado"),
                  Say("дождь", "rain", "lluvia"), Say("туман", "fog", "niebla"), Say("густой туман", "thick fog", "niebla densa"), Say("буря", "storm", "tormenta") }, 0);
              weather.SelectionChanged += (s, e) => Edited();
              DockPanel weatherRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
              DockPanel.SetDock(weatherLabel, Dock.Left);
              weatherRow.Children.Add(weatherLabel);
              weatherRow.Children.Add(weather);
      ```
  17) В `Ui.Stack(ammo, cooldown, custom, sinaiLabel, sinai, eliteDeploy, eliteArmor, eliteBots, kits, respawn, scoreRow)` дописать `, weatherRow` последним.
  18) В `Current()` после `Score = Options.Scores[Math.Max(0, score.SelectedIndex)],` дописать ` Weather = Options.Weathers[Math.Max(0, weather.SelectedIndex)],`
  19) После строки `score.SelectedIndex = Math.Max(0, Array.IndexOf(Options.Scores, options.Score));` добавить
      `        weather.SelectedIndex = Math.Max(0, Array.IndexOf(Options.Weathers, options.Weather));`
- Не трогать: `Wanted`, `Code`, `NeedsMods` (погода не требует переустановки), остальные файлы.
- Проверка: сборка меню той же строкой, что в `START.bat` (строка 8), но с выводом во временную папку. Из папки `BF1-Bots-Extra\files` в Git Bash:
  ```
  FW=/c/Windows/Microsoft.NET/Framework64/v4.0.30319; OUT=$(mktemp -d); "$FW/csc.exe" /nologo /codepage:65001 /target:winexe "/out:$(cygpath -w $OUT)\\Menu.exe" "/reference:$(cygpath -w $FW)\\WPF\\PresentationFramework.dll" "/reference:$(cygpath -w $FW)\\WPF\\PresentationCore.dll" "/reference:$(cygpath -w $FW)\\WPF\\WindowsBase.dll" "/reference:$(cygpath -w $FW)\\System.Xaml.dll" /reference:System.Core.dll /reference:System.Windows.Forms.dll Ui.cs Menu.cs Servers.cs Behaviour.cs WeaponsMenu.cs; echo EXIT=$?
  ```
  (если в `START.bat` строкой выше `FW` задан иначе, взять оттуда). Ожидается `EXIT=0` без строк `error`. Предупреждения привести. Menu.exe не запускать.
- Готово, когда: сборка `EXIT=0`, `git diff --stat` показывает только `Menu.cs` и `Servers.cs`.

## [x] 2. Установщик и проба: аргумент погоды
- Файлы: `BF1-Bots-Extra/files/install.ps1`, `tools/scripts/test-trial.ps1` (изменить). Кодировку и BOM сохранить.
- Шаги в `install.ps1`:
  1) В `param(...)` в строке 1 после `[string]$Score = '1',` вставить ` [string]$Weather = '-1',`.
  2) После строки 2 (`if ($Sinai -notin '0', '565', '898') { $Sinai = '0' }`) добавить строку:
     `if ($Weather -notin '-1', '0', '1', '2', '3', '4', '5') { $Weather = '-1' }`
  3) После строки `if ($Score -in '2', '3', '5') { $arguments += " -SyncedBFSettings.TicketCountScale $Score.0" }` добавить:
     `if ($Weather -ne '-1') { $arguments += " -SyncedBFSettings.WeatherSequencerState $Weather" }`
- Шаги в `test-trial.ps1`:
  4) После строки `$score = $ini['score']` добавить `$weather = $ini['weather']`.
  5) В массив `$arguments` после `'-Score', $score,` дописать ` '-Weather', $(if ($weather) { $weather } else { '-1' }),`.
  6) После строки `if ($score -in '2', '3', '5') { $run += " -SyncedBFSettings.TicketCountScale $score.0" }` добавить:
     `if ($weather -in '0', '1', '2', '3', '4', '5') { $run += " -SyncedBFSettings.WeatherSequencerState $weather" }`
- Не трогать: остальное в обоих файлах, `menu.ini`.
- Проверка (из корня репозитория):
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial behemoth -DryRun` — ожидается `check ok`.
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial fog -DryRun` — ожидается `check ok (fog: nothing to build)`.
  `powershell -NoProfile -Command "Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1 -Severity Error,Warning; Invoke-ScriptAnalyzer -Path tools\scripts\test-trial.ps1 -Severity Error,Warning"` — ошибок нет, вывод привести целиком.
- Готово, когда: все проверки дают ожидаемое, игра не запускалась.
