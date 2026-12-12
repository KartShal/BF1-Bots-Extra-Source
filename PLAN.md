# План: гранаты, дым, дробовики, зенитки, орудия и возрождение в окне «Поведение ботов»

Что выяснено (12 декабря, подробнее в `docs/BOTS.md`): все шесть настроек уже есть в `bf1bot_tweaks.ini` ИИ-патча v0.5.21, меню их только не показывает.
Сейчас окно высотой 1021 точку, ещё одна строка карточек не влезет на экран 1080. Поэтому окно становится шире: три колонки вместо двух.

## [x] 1. Карточки «В бою» и «Орудия и возрождение»
- Файл: `BF1-Bots-Extra/files/Behaviour.cs` (изменить), класс `BehaviourWindow`
- Шаги:
  1) Поля: рядом с `Spinner eliteCount, eliteCooldown;` добавить `Spinner grenades, shotgunDelay, flak, guns, botRespawn;`, к `CheckBox shotguns, flares, mortar, wires, names;` добавить `smoke`.
  2) Две функции рядом с `Line`:
     ```csharp
     // The patch counts the ticks of silence in every 32; the window shows how much of the time the gun may fire.
     static int FlakPercent(int pause) { return (int)Math.Round((32 - Math.Max(0, Math.Min(31, pause))) * 100 / 32.0); }
     static int FlakPause(int percent) { return Math.Max(0, Math.Min(31, 32 - (int)Math.Round(percent * 32 / 100.0))); }
     ```
  3) В конструкторе после карточки «Элитные боты», до `Grid cards`:
     - `grenades = new Spinner(25, 200, 5, ini.Number("grenades", "base_cooldown_pct", 55));`
     - `shotgunDelay = new Spinner(0, 800, 100, ini.Number("rules", "shotgun_reaction_ms", 0));`
     - `smoke = Ui.Toggle(Say("дым мешает ботам целиться", "smoke spoils their aim", "el humo les estropea la puntería"), ini.Number("rules", "smoke_sight", 0) == 1);`
     - `Border fightCard = Ui.Card(Say("В бою", "In battle", "En combate"), Ui.Stack(...))`: 
       `Line(Say("Перерыв между гранатами, % (меньше = чаще)", "Pause between grenades, % (less = more often)", "Pausa entre granadas, % (menos = más seguido)"), grenades)`,
       `Line(Say("Задержка выстрела из дробовика по вам, мс", "Shotgun delay before firing at you, ms", "Retraso de la escopeta contra ti, ms"), shotgunDelay)`,
       `smoke`.
     - `flak = new Spinner(5, 100, 5, FlakPercent(ini.Number("aircraft", "fixed_aa_pause_ticks", 24)));`
     - `guns = new Spinner(0, 200, 25, ini.Number("fixed_weapons", "use_frequency_pct", 150));`
     - `botRespawn = new Spinner(0, 120, 5, ini.Number("respawn", "bot_extra_seconds", 0));`
     - `Border gunsCard = Ui.Card(Say("Орудия и возрождение", "Guns and respawn", "Cañones y reaparición"), Ui.Stack(...))`:
       `Line(Say("Сила зениток у ботов, % (100 = без пауз)", "Bot anti-air fire, % (100 = no pauses)", "Fuego antiaéreo de los bots, % (100 = sin pausas)"), flak)`,
       `Line(Say("Как часто садятся за орудия, %", "How often they man fixed guns, %", "Frecuencia con que usan cañones fijos, %"), guns)`,
       `Line(Say("Боты возрождаются позже на, с", "Bots respawn later by, s", "Los bots reaparecen más tarde, s"), botRespawn)`.
  4) Сетка `cards`: `Ui.Columns(1, 1, 1)`, строк 4 (цикл `i < 4`). Места (колонка, строка, ширина): `damageCard` 0,0; `bansCard` 1,0; `fightCard` 2,0; `classesCard` 0,1; `vehiclesCard` 1,1; `gunsCard` 2,1; `sidesCard` 0,2,2; `namesCard` 2,2; `eliteCard` 0,3,3. Ширина `body`: 1190 вместо 800.
  5) Массив, который заполняет `loaded`: добавить `grenades, shotgunDelay, smoke, flak, guns, botRespawn`.
  6) `ResetDefaults`: `grenades.Value = 55; shotgunDelay.Value = 0; flak.Value = 25; guns.Value = 150; botRespawn.Value = 0;`, `smoke` снять вместе с другими галочками.
  7) `Save`, перед `ini.Save()`:
     `Value(grenades, "grenades", "base_cooldown_pct"); Value(shotgunDelay, "rules", "shotgun_reaction_ms"); Value(guns, "fixed_weapons", "use_frequency_pct"); Value(botRespawn, "respawn", "bot_extra_seconds");`
     `if (Changed(smoke)) ini.Set("rules", "smoke_sight", State(smoke));`
     `if (Changed(flak)) ini.Set("aircraft", "fixed_aa_pause_ticks", FlakPause(flak.Value).ToString());`
- Не трогать: класс `IniFile`, `Menu.cs`, `Ui.cs`, остальные карточки и их тексты, ключи `respawn.enabled`, `respawn.seconds`, `respawn.apply_to_bots`.
- Проверка: сборка той же строкой `csc`, что в `BF1-Bots-Extra/START.bat` (стр. 8), с `/out:` во временную папку. Ожидается пустой вывод, без `error`. Программу не запускать: снимок и проверку сохранения делает архитектор.
- Готово, когда: сборка чистая, `git diff --stat` показывает из кода только `Behaviour.cs`.
