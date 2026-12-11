# План: артобстрел инфильтратора в настройках оружия

Что выяснено (11 декабря, см. `docs/NOTES.md`, раздел «Пехота и оружие»):
- Ракетница инфильтратора: файл `Gameplay/Gadgets/Scout/FlareGun/FlareGun`, режим `FiringFunctionData`, чей снаряд `Runner_Flare_Unlit`. В нём `Ammo.NumberOfMagazines=1` (ракет в запасе) и `Ammo.AutoReplenishDelay=60` (секунд до новой ракеты).
- Число снарядов залпа: файл `Gameplay/Gadgets/Scout/FlareGun/Flare_Projectile_Signal`, единственный `IntEntityData.DefaultValue=18`.
- Урон снаряда (55) не трогаем.
- Моды `BF1-Cooldown`, `BF1-Unlimited-*` уже меняют `FlareGun`; `Weapons.cs` берёт файл из базового мода, это уже работает.

Решение: в `files/weapons.txt` новая строка `A<таб>снаряды<таб>перезарядка<таб>ракеты`, каждое число целое 1..5 (множитель, 1 = как в игре). Мод собирается тем же `Weapons.exe` в `BF1-Bots-Extra-Weapons.fbmod`. Боты-инфильтраторы получают то же.

## [x] 1. Weapons.cs: строка A
- Файл: `BF1-Bots-Extra/files/Weapons.cs` (изменить)
- Шаги:
  1) В класс `Rule` добавить поле `public double Only = double.NaN;` (если задано, правило действует только на значения, равные ему).
  2) В `Add(...)` ничего не менять; для правила с `Only` создавать `Rule` прямо и класть в список.
  3) В `Wanted(...)`: в начале цикла `foreach (var x in chosen)` добавить `if (!double.IsNaN(rule.Only) && x.Value != rule.Only) continue;`.
  4) Новая функция `static List<int> FiringOf(AssetManager am, string asset, string projectile)`: как `Projectiles`, обходит `Parse(data).Objects` со счётчиком индекса (счётчик растёт на каждом объекте, как в `Floats`), возвращает индексы `FiringFunctionData`, у которых `Shot.ProjectileData` внешняя ссылка на файл, чьё имя кончается на `/` + `projectile`. Если ничего нет — `Need(false, "no firing mode with " + projectile)`.
  5) В `Translate` ветка `else if (p[0] == "A")`: `p[1]` снаряды, `p[2]` перезарядка, `p[3]` ракеты (пусто или 1 = пропустить). Константы `Flare = "Gameplay/Gadgets/Scout/FlareGun/FlareGun"`, `Signal = "Gameplay/Gadgets/Scout/FlareGun/Flare_Projectile_Signal"`.
     - снаряды v: правило `Asset=Signal, Path=^IntEntityData#\d+\.DefaultValue$, How="mul", Number=v, Only=18`.
     - для каждого индекса i из `FiringOf(am, Flare, "Runner_Flare_Unlit")`:
       - перезарядка v: `Add(rules, Flare, "^FiringFunctionData#" + i + @"\.Ammo\.AutoReplenishDelay$", "mulpos", 1 / v)`;
       - ракеты v: `Add(rules, Flare, "^FiringFunctionData#" + i + @"\.Ammo\.NumberOfMagazines$", "mulpos", v)`.
  6) В комментарий-описание формата (если он есть в шапке файла) дописать строку `A`.
- Не трогать: `Replace`, `Offsets`, `Run`, остальные ветки.
- Проверка: см. задачу 4.
- Готово, когда: сборка `tools\build.ps1` без ошибок.

## [x] 2. Меню: три списка ×1..×5
- Файлы: `BF1-Bots-Extra/files/WeaponsMenu.cs`, `BF1-Bots-Extra/files/Menu.cs` (изменить)
- Шаги:
  1) `WeaponSettings`: поле `public string[] Artillery = { "", "", "" };` (снаряды, перезарядка, ракеты; "" = как в игре). `Load`: `else if (p[0] == "A" && p.Length >= 4)` заполнить три значения. `Save`: если хоть одно не пусто, строка `"A\t" + string.Join("\t", Artillery)`. `Empty`: учесть `Artillery.All(a => a.Length == 0)`. `Signature`: брать и строки с `'A'`. Комментарий формата над классом дополнить строкой `A`.
  2) В `BuildWeapons` под строкой огнемёта ряд: подпись `Say("Артобстрел инфильтратора: снарядов", "Infiltrator artillery: shells", "Artillería del infiltrado: proyectiles")`, список, подпись `Say("перезарядка", "replenish", "recarga")`, список, подпись `Say("ракет", "flares", "bengalas")`, список. Каждый список `Ui.Combo(new[]{"×1","×2","×3","×4","×5"}, индекс)`, индекс = значение−1 (пусто → 0), `Width = 70`. При `SelectionChanged`: индекс 0 → "", иначе `(индекс+1).ToString()`. Поля окна `ComboBox[] artilleryBoxes`.
  3) Подсказка под рядом (`Ui.Note`): `Say("×2: вдвое больше снарядов в залпе (18 → 36), ракета восстанавливается вдвое быстрее (60 → 30 с), вдвое больше ракет. Боты тоже.", "×2: twice the shells per strike (18 → 36), the flare comes back twice as fast (60 → 30 s), twice the flares. Bots too.", "×2: el doble de proyectiles (18 → 36), la bengala vuelve el doble de rápido (60 → 30 s), el doble de bengalas. También los bots.")`.
  4) `ResetAll`: обнулить `Artillery` и поставить спискам индекс 0.
  5) `Menu.cs` в `Changed()` после огнемёта: `+ (chosen.Artillery.Any(a => a.Length > 0) ? Say(T(", артобстрел", ", artillery", ", artillería")) : "")`.
- Не трогать: таблицу оружия, вкладку прицелов.
- Проверка: сборка меню строкой `csc` из `START.bat` во временную папку, без ошибок.

## [x] 3. Установщик видит строку A
- Файл: `BF1-Bots-Extra/files/install.ps1` (изменить)
- Шаги: в строке `$customWeapons` заменить `'^[WZF]\t'` на `'^[WZFA]\t'`.
- Проверка: `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1 -Severity Error,Warning` без новых предупреждений.

## [x] 4. Проверка мода (делает архитектор)
- Временный `weapons.txt` со строкой `A	2	2	2`, собрать `Weapons.exe` (как в install.ps1), запустить с базой `BF1-Cooldown.fbmod` и без неё. Ожидается `FlareGun: 2 values`, `Flare_Projectile_Signal: 1 values`, `weapon mod: 2 files`.
- `StructDiff.exe` и `ModList.exe` по полученному моду.

# Дополнение: сколько обстрелов одновременно

Что выяснено: в `Flare_Projectile_Signal` объект `FlareEntityData` (единственный) держит `MaxCount=2` (третья вспышка гасит первую вместе с её обстрелом) и `TimeToLive=30` (на обстреле держится логика залпа; при ×2 снарядах залп может не уложиться в 30 с).

Формат строки: `A<таб>снаряды<таб>перезарядка<таб>ракет<таб>одновременно`. Пятое поле — число вспышек одновременно (пусто = как в игре, 2). Старые строки из 4 полей остаются верными.

## [x] 5. Пятое поле: одновременно, и время жизни вспышки
- Файлы: `BF1-Bots-Extra/files/Weapons.cs`, `BF1-Bots-Extra/files/WeaponsMenu.cs` (изменить)
- Шаги:
  1) `Weapons.cs`, ветка `A`: `double active = p.Length > 4 && p[4].Length > 0 ? Num(p[4]) : 0;`. Если `active > 0`: `Add(rules, Signal, @"^FlareEntityData#\d+\.MaxCount$", "set", active);`. Если `rounds != 1` (рядом с правилом снарядов): `Add(rules, Signal, @"^FlareEntityData#\d+\.TimeToLive$", "mulpos", rounds);`. Строку-описание формата в шапке дополнить `<active flares>`.
  2) `WeaponsMenu.cs`: `Artillery` из 4 элементов `{ "", "", "", "" }`. `Load`: при `p[0] == "A" && p.Length >= 4` брать `p[1..3]`, четвёртый = `p.Length > 4 ? p[4] : ""`. Комментарий формата дополнить. `Save` и `ResetAll` уже работают по длине массива — проверить.
  3) В ряду артобстрела четвёртый список с подписью `Say("одновременно", "at once", "a la vez")`, элементы `"2","3","4","5","6","8","10"`; индекс 0 ("2") = "" (как в игре), иначе сохраняется само число. При загрузке выбрать элемент, равный сохранённому значению, иначе 0. Сейчас цикл `for (int i = 0; i < 3; i++)` строит списки ×1..×5 — сделать так, чтобы у i==3 были свои элементы и своё правило сохранения; `artilleryBoxes` длины 4.
  4) Подсказку дополнить: `Say(" «Одновременно» — сколько обстрелов идут сразу (в игре 2, лишний гасит самый старый).", " 'At once': how many strikes run together (2 in the game; one more cancels the oldest).", " «A la vez»: cuántos bombardeos a la vez (2 en el juego; uno más cancela el más antiguo).")` — приписать к каждому из трёх текстов.
- Не трогать: остальное.
- Проверка: сборка меню строкой `csc` из `START.bat` во временную папку и `Weapons.cs` как в install.ps1, обе без ошибок.
