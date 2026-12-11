# План: «C96 Особый» в обычном меню (галочка)

Что выяснено (11 декабря):
- Проба `BF1-Custom-C96.fbmod` проверена в игре, но собрана поверх `BF1-Campaign-Variants.fbmod` (его в меню нет). Для меню мод пересобран без базы: `ExportCustomWeapon.exe . "<игра>" ..\out-custom-alone\BF1-Custom-C96.fbmod` (без 4-го аргумента). Вывод: `registries: 2`, `kits: 12`, `verified BF1-Custom-C96.fbmod: 17 files, text, 464699 bytes`; StructDiff `files: 18`. Готовый файл: `%USERPROFILE%\Downloads\BF1-tools\out-custom-alone\BF1-Custom-C96.fbmod`.
- Наборы санитара, сетевые реестры и `UI/Metadata/UIWeaponMetaData` другие моды меню не трогают, поэтому место мода в списке установки любое до модов-проб и Синая.
- Галочка хранится в `menu.ini` ключом `c96` (y/n), выключена по умолчанию. В `Options` новое поле `Custom`; сохранённые настройки карт (`Store`/`Parse`) получают 10-е поле, старые строки из 6–9 полей читаются как раньше (Custom = false).

## [x] 1. Мод без базы
- Сделано главной сессией (см. выше).

## [x] 2. Установщик и проба
- Файлы: `BF1-Bots-Extra/files/install.ps1`, `tools/scripts/test-trial.ps1` (изменить); `BF1-Bots-Extra/files/mods/BF1-Custom-C96.fbmod` (заменить)
- Шаги:
  1) Скопировать `%USERPROFILE%\Downloads\BF1-tools\out-custom-alone\BF1-Custom-C96.fbmod` поверх `BF1-Bots-Extra\files\mods\BF1-Custom-C96.fbmod` (размер должен стать 464699).
  2) `install.ps1`, строка 1 `param(...)`: после `[string]$EliteBots = 'n', ` вставить `[string]$Custom = 'n', `.
  3) `install.ps1`: сразу перед комментарием `# Mods under trial (comma separated)` вставить:
     ```powershell
     # Own weapon: a copy of the C96 ("C96 Особый", 20 rounds, 600 rpm) in the Medic's sidearms of every side. It adds two files and
     # changes the Medic kits, the two network registries and the weapon menu data, which no other mod of the menu changes.
     if ($Custom -eq 'y') { $mods += 'BF1-Custom-C96.fbmod' }
     ```
  4) `install.ps1`, в цикле `foreach ($trial in ...)`: первой строкой тела вставить `    if ($mods -contains $trial) { continue }`.
  5) `test-trial.ps1`: в `$mods` заменить `custom = @('BF1-Campaign-Variants.fbmod', 'BF1-Custom-C96.fbmod')` на `custom = @('BF1-Custom-C96.fbmod')`.
  6) `test-trial.ps1`: в `$arguments` после `'-EliteBots', (Flag 'ebots'),` вставить ` '-Custom', (Flag 'c96'),`.
- Не трогать: остальной код этих файлов.
- Проверка (из корня репозитория): `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial custom -DryRun` → строки `mod: BF1 Custom C96` и `check ok`. Затем `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1,tools\scripts\test-trial.ps1 -Severity Error,Warning` → без новых замечаний (старое `PSAvoidUsingWriteHost` допустимо).
- Готово, когда: обе проверки прошли.

## [ ] 3. Галочка в главном окне
- Файл: `BF1-Bots-Extra/files/Menu.cs` (изменить)
- Шаги:
  1) Класс `Options`: в `public bool Ammo, Cooldown, Kits, Respawn, Elite, Armor, EliteBots;` добавить `, Custom`.
  2) `Wanted`: перед `+ (Weapons.Length > 0 ...` вставить `+ (Custom ? ",c96" : "")`.
  3) `InstallFlags`: перед `+ " -Score " + Score` вставить `+ " -Custom " + YN(Custom)`.
  4) `Store()`: в конец массива добавить `YN(Custom)` (станет 10 полей).
  5) `Parse`: условие `p.Length <= 9` → `p.Length <= 10`; в первую ветку после `EliteBots = ...` добавить `, Custom = p.Length >= 10 && p[9] == "y"`. Комментарий над `Parse`: «the current 10 fields (with the custom C96), the older 9 (with elite bots), 8, 7 and 6, …».
  6) Поле окна: в `CheckBox ammo, cooldown, kits, respawn, eliteDeploy, eliteArmor, eliteBots;` добавить `, custom`.
  7) После строки `weaponsNote = Ui.Note("");` вставить:
     ```csharp
     custom = Check("c96", false, T("«C96 Особый» у санитара", "\"C96 Особый\" for the Medic", "«C96 Особый» para el Médico"));
     Tip(custom, T("Новый пистолет в выборе санитара рядом с обычным C96: магазин 20, 600 выстрелов в минуту. Вид и звук как у C96. Бесконечные патроны и настройки оружия на него не действуют. Название видно только в русской игре.",
         "A new pistol in the Medic's choice next to the usual C96: 20 rounds, 600 rounds a minute. Looks and sounds like the C96. Unlimited ammo and the weapon settings do not apply to it. Its name shows only in the Russian game.",
         "Una pistola nueva en la elección del Médico junto a la C96 normal: cargador de 20, 600 disparos por minuto. Se ve y suena como la C96. La munición ilimitada y los ajustes de armas no se aplican a ella. Su nombre solo se ve con el juego en ruso."));
     ```
  8) Карточка «Оружие»: `Ui.Stack(ammo, cooldown, weaponSettings, weaponsNote)` → `Ui.Stack(ammo, cooldown, custom, weaponSettings, weaponsNote)`.
  9) `Everything(bool on)`: в строке `if (!on) { cooldown.IsChecked = ... = false; ...` добавить `custom.IsChecked = ` в цепочку присваиваний `false`.
  10) `CurrentOptions()`: после `EliteBots = Ui.On(eliteBots)` добавить `, Custom = Ui.On(custom)`.
  11) `Save()`: после `saved["ebots"] = YN(eliteBots);` добавить ` saved["c96"] = YN(custom);`.
- Не трогать: `Servers.cs` (задача 4), остальное.
- Проверка: сборка меню строкой `csc` из `START.bat` (строка 8) с `/out:` во временную папку scratchpad, `%FW%` = `C:\Windows\Microsoft.NET\Framework64\v4.0.30319`, `%DIR%` = `BF1-Bots-Extra\files`, все файлы `.cs` из той строки → без ошибок (exit 0, нет строк `error CS`).
- Готово, когда: собирается без ошибок и предупреждений сверх прежних.

## [ ] 4. Галочка в окне карт
- Файл: `BF1-Bots-Extra/files/Servers.cs` (изменить)
- Шаги:
  1) Поле: в `CheckBox ammo, cooldown, eliteDeploy, eliteArmor, eliteBots, kits, respawn;` добавить `, custom`.
  2) После строки `cooldown = Ui.Toggle(...)` вставить `custom = Ui.Toggle(Say("«C96 Особый» у санитара", "\"C96 Особый\" for the Medic", "«C96 Особый» para el Médico"), false);`.
  3) В `foreach (CheckBox box in new[] { ammo, cooldown, ... })` и в `Ui.Stack(ammo, cooldown, sinaiLabel, ...)` вставить `custom` сразу после `cooldown`.
  4) `Current()`: после `EliteBots = Ui.On(eliteBots)` добавить `, Custom = Ui.On(custom)`.
  5) `Display()`: после `eliteBots.IsChecked = options.EliteBots;` добавить `custom.IsChecked = options.Custom;`.
- Проверка: та же сборка меню, что в задаче 3 → без ошибок.
- Готово, когда: собирается.

## [ ] 5. Описание для пользователя
- Файл: `README_RU.txt` (изменить)
- Шаги: в разделе «ЧТО ДЕЛАЮТ ГАЛОЧКИ» после пункта «Кулдаун гранат и гаджетов …» (до пункта «Синай, Захват») вставить пункт с отступом строк как у соседних (2 пробела, строки не длиннее 100 знаков):
  «- «C96 Особый» у санитара (по желанию, изначально выключено): новый пистолет в выборе санитара у всех сторон, рядом с обычным C96. Магазин 20, 600 выстрелов в минуту, вид и звук как у C96. Бесконечные патроны и настройки оружия на него не действуют. Название видно, только если игра на русском. Проверено в игре.»
- Проверка: `git diff README_RU.txt` показывает только этот пункт.
