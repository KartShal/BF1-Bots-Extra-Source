# План: режим огня в меню оружия

Что выяснено (11 декабря, см. `docs/NOTES.md`):
- Режим огня: `FiringFunctionData.FireLogic.FireLogicType` (перечисление: 0 одиночный, 1 одиночный с затвором, 2 автомат, 3 очередь, 4 зажать и отпустить). Второй режим (переключение) — список `FireLogic.FireLogicTypeArray`, есть только у части стволов. Добавить второй режим туда, где списка нет, нельзя.
- Проба главной сессии: копия `Weapons.cs` с двумя изменениями (перечисления в `Walk` читаются как `int`; ключи `fire`/`fire2` в `Translate`) собрала мод на BAR (`fire=0 fire2=3`) и Gewehr 98 (`fire=2`) за 36 с: `BARM1918: 2 values`, `Gewehr98: 8 values`, проверка внутри прошла, StructDiff `files: 2` без расхождений.
- Таблица режимов в игре по стволам: `tools/weapons/fire.txt` (уже сделана главной сессией): `актив<TAB>основной<TAB>второй`, второй пустой, если переключения нет. Гранатомёта инфильтратора в ней нет.

Формат `weapons.txt` (новые ключи в строке `W`):
- `fire=N` — основной режим всех функций стрельбы ствола: 0, 2 или 3.
- `fire2=N` — второй режим (все элементы `FireLogicTypeArray`): 0, 2 или 3. Только у стволов, где список есть.
- Если `fire` или `fire2` равен 3, у всех `Shot.NumberOfBulletsPerBurst` меньше 2 ставится 3 (иначе «очередь» из одного патрона).

## [x] 1. Инструмент: ключи fire и fire2
- Файлы: `tools/src/Weapons.cs` (изменить), затем скопировать его поверх `BF1-Bots-Extra/files/Weapons.cs` (файлы должны совпасть байт в байт).
- Шаги:
  1) Строка 4, комментарий `keys: mag rof ... blast radius`: дописать ` fire fire2`. Строкой ниже (после строки про blast и radius) добавить строку комментария:
     `//                        (fire and fire2: fire mode 0 single, 2 automatic, 3 burst; fire2 is the second mode, only where the gun can switch)`
  2) В `Walk` сразу после строки `if (o is float || o is int || o is uint) { found[path] = o; return; }` и строки `Type t = o.GetType();` вставить:
     `        if (t.IsEnum) { found[path] = Convert.ToInt32(o); return; }      // enums (FireLogicType) are 4-byte numbers in the file`
  3) В `Translate`, в `switch (key)` перед `case "pellets":` вставить:
     ```csharp
                            // fire, fire2: 0 single, 2 automatic, 3 burst. A burst of fewer than 2 rounds becomes 3.
                            case "fire":
                            case "fire2":
                                if (v != 0 && v != 2 && v != 3) break;
                                Add(rules, asset, Fire + (key == "fire" ? @"FireLogic\.FireLogicType$" : @"FireLogic\.FireLogicTypeArray\[\d+\]$"), "set", v);
                                if (v == 3) Add(rules, asset, Fire + @"Shot\.NumberOfBulletsPerBurst$", "atleast", 3);
                                break;
     ```
  4) В `Wanted`, в `switch (rule.How)` после строки `case "mulpos": ...` добавить:
     `                case "atleast": if (now >= rule.Number) continue; want = rule.Number; break;`
- Не трогать: остальную логику, `Offsets`, `Replace`, проверки в `Run`.
- Проверка (из корня репозитория):
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 -Run "$env:USERPROFILE\Downloads\BF1-tools\run"
  ```
  ожидается `compiled N, failed:` с пустым списком. Затем `fc.exe /b tools\src\Weapons.cs BF1-Bots-Extra\files\Weapons.cs` → `FC: различия не найдены` (или `no differences encountered`).
- Готово, когда: сборка без ошибок, два файла совпадают.

## [x] 2. Меню: колонка «Режим огня»
- Файл: `BF1-Bots-Extra/files/WeaponsMenu.cs` (изменить)
- Шаги:
  1) `WeaponInfo`: новое поле `public readonly string Fire;` (формат `"основной|второй"`, например `"2|0"`, `"1|"`; `""` = нет данных). В конструктор добавить последний необязательный параметр `string fire = ""` и присвоение `Fire = fire;`.
  2) Каталог `WeaponCatalog.Weapons`: каждой строке `new WeaponInfo(...)`, чей актив (3-й аргумент) есть в `tools/weapons/fire.txt`, дописать последним аргументом `, fire: "<основной>|<второй>"` из этой таблицы (второй может быть пустым: `fire: "0|"`). Делать скриптом Python (`python -I -X utf8`), не руками; гранатомёт инфильтратора оставить без `fire`. Проверить: `fire:` встречается 89 раз.
  3) Комментарий над `WeaponSettings` (строка `keys: mag rof ... radius`): дописать ` fire fire2`.
  4) Колонки таблицы: `ColFire = 12`; в `ColKeys` добавить `"fire"`; в `ColWidths` добавить `150`; ширину `root` в конструкторе `WeaponsWindow` поднять с 1132 до 1282; в `BuildHeader` добавить заголовок `Say("Режим огня", "Fire mode", "Modo de fuego")`.
  5) Названия режимов — метод `string ModeName(int code)`: 0 `Say("одиночный", "single", "tiro a tiro")`, 1 `Say("одиночный, затвор", "single, bolt", "tiro a tiro, cerrojo")`, 2 `Say("автомат", "automatic", "automático")`, 3 `Say("очередь", "burst", "ráfaga")`, иначе `"?"`.
  6) Метод `ComboBox FireBox(WeaponInfo w)`: если `w.Fire == ""` — выключенный `ComboBox` (как выключенная клетка: `IsEnabled = false`, `Background = Ui.Disabled`). Иначе список вариантов, у каждого пара значений (`fire`, `fire2`):
     - `Say("как в игре", "as in the game", "como el juego") + ": " + <режимы игры>` → (нет, нет); режимы игры: `ModeName(основной)`, а если второй есть, то ` ⇄ ` и `ModeName(второй)`;
     - «одиночный» → (0, 0 если второй есть, иначе нет); «автомат» → (2, 2/нет); «очередь» → (3, 3/нет);
     - только если второй есть: «одиночный ⇄ автомат» → (0, 2), «одиночный ⇄ очередь» → (0, 3), «автомат ⇄ одиночный» → (2, 0), «очередь ⇄ одиночный» → (3, 0).
     Выбранный пункт при открытии: тот, чьи (`fire`, `fire2`) совпадают с сохранёнными (`Stored(w.Asset, "fire")`, `Stored(w.Asset, "fire2")`); если ничего не совпало — 0. При смене пункта: `SetStored(w.Asset, "fire", ...)` и `SetStored(w.Asset, "fire2", ...)` (null для «нет»), только если `!loading`. Фокус на списке вызывает `ShowStatus(w)`. Подсказка (`ToolTip`): `Say("Затвор и звук остаются от прежнего режима. Боты: не проверено.", "Bolt animation and sound stay from the old mode. Bots: not tested.", "La animación del cerrojo y el sonido siguen siendo los del modo anterior. Bots: sin probar.")`.
     Combo делать через `Ui.Combo(список строк, индекс)`, как в `FillZooms`.
  7) В `BuildRow` после строк взрыва добавить `g.Children.Add(Ui.At(FireBox(w), ColFire));`.
  8) В `ResetAll` ничего не менять (`settings.Weapons.Clear()` уже стирает `fire`).
- Не трогать: `CheckValue`, `Typed`, вкладку прицелов, порядок и данные остальных колонок.
- Проверка: собрать меню той же строкой `csc`, что в `BF1-Bots-Extra/START.bat` (строка 8), но с `/out:` во временную папку (`$env:TEMP\menu-test\Menu.exe`) и с путями файлов из `BF1-Bots-Extra\files\`; ожидается код выхода 0 и нет `error CS`. Меню не запускать.
- Готово, когда: меню собирается, `fire:` в каталоге 89 раз.

## [x] 3. Проверка целиком (главная сессия)
- Собрать мод оружия из тестового `weapons.txt` (BAR: `fire=0 fire2=3`; Gewehr 98: `fire=2`; MP 18: `fire=3`) новым `Weapons.exe`, затем `StructDiff.exe` и `ModList.exe`.
- Скриншот окна оружия не делать (меню не запускаем); просмотреть diff глазами.

## [x] 4. README и заметки, коммит
- `README_RU.txt`: в пункт «Настроить оружие…» добавить режим огня и оговорку, что добавить переключение туда, где его нет, нельзя.
- `docs/NOTES.md`: строка о режиме огня — «есть в меню (ключи fire/fire2), в игре не проверено».
