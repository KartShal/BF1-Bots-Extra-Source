# План: боты против вас, туман, отход раненых

Три новые возможности в нашей сборке патча (`bf1-bot-humanizer` + русская речь). Исходники и компилятор на месте, контрольная сборка прошла (12 декабря); дальше задача 2. Разбор ИИ-патча: `docs/BOTS.md`.

Решения:
- Новый код целиком в своём файле `tools/humanizer-ru/bot_traits.inc`; в чужие файлы только вызовы, через `code.patch`. `apply.py` копирует его так же, как `lang_mix.inc`.
- Настройки в новом разделе `[bots_extra]` файла `bf1bot_tweaks.ini`. Нет раздела или значение по умолчанию = поведение ровно как сейчас.
- Расчёты отдельными функциями без обращения к игре: их проверяет тест на ПК. Игру запускает только пользователь.
- Из `siilm/battlefield-director` (MIT, `Downloads\BF1-ai-patch-src`) берём приёмы; если переносим куски кода, в начале `bot_traits.inc` оставить текст их лицензии.

## Что выяснено (12 декабря, без запуска)

| Место в бот-моде | Что там | v0.5.21 |
|---|---|---|
| `0xBA6D5`, вызов `0x13B0E0` | ошибка прицела; на выходе поворот, наклон и флаг «можно стрелять» | **занято**: в DLL есть и адрес, и ожидаемые байты `E8 06 0A 08 00` (вероятно, дробовик и дым) |
| `0xE44C7`, вызов `0xD47B0` | куда боту идти | в DLL не найдено, похоже, свободно |
| `0x133FC8`, вызов `0xF7DC0` | команды боту: ход, прицел, огонь, прицеливание, бег | в DLL не найдено, похоже, свободно |

- Humanizer: прицел уже в `sight_aim` (`proxy/combat_sight.inc`), там же `local_identity(target)` отвечает, вы ли цель. Маршруты висят на `0xe48bc`, человеческие движения на `0x134144`; `0xE44C7` и `0x133FC8` в исходниках не встречаются, то есть свободны.
- Раненые: `enable_cover_snap` уже прячет бота рядом при перезарядке и ранении; наш отход не должен с ним спорить.
- Прицел получает игрока-цель. Вы ли это: метка `player+0x38` равна `MOD_LOCAL_ID` (`0xe7a308`), у ботов метка вида `0x42463144000000xx`.
- Здоровье: `soldier+0x210` → `+0x20` (сверить таблицу методов `SOLDIER_HP_VT`). Боты: `MOD_ROSTER_PTRS` `0xbb1c00`, команда `+0x1c34`, солдат `+0x1d18`, пешком, если `+0x1d58` равно солдату. Класс: `MOD_KIT_CLASSES` `0xebf810`, медик = 1.
- Бой бота: `MOD_COMBAT` `0x629f50` + бот × `0x1f8`: видит врага `+0x5c`, когда видел `+0x50`, где видел `+0x180`.
- Все адреса из `battlefield-director`; перед использованием сверить с humanizer.

## [x] 0. Исходники и компилятор
- `Downloads\BF1-ai-patch-src\bf1-bot-humanizer`, ветка `bf1-extra-base` от `afc80dff`. Переход на новую версию — отдельная задача: русскую речь придётся подгонять.
- MSYS2 в `C:\msys64`, gcc 16.2.0 (ucrt64).

## [x] 1. Контрольная сборка и разведка
- Собраны чистая версия (437 826 байт) и с русской речью (448 229): `Downloads\BF1-ai-patch-src\out\stock` и `out\ru`. `apply.py`: 808 фраз, 255 имён, без замечаний.
- Тесты humanizer, которым не нужен распакованный бот-мод (`core_scheduling`, `defender_relief_load`, `player_priority`, `repair_scenarios`, `vehicle_routes`): 5 из 5 на обеих версиях. Остальные требуют снимка памяти бот-мода, его нет и делать не будем. **В игре не проверено.**
- Сборка (русская): `python -I tools\humanizer-ru\apply.py <fork> <out>`, затем `<fork>\proxy\build.ps1 -Out <out>\dinput8.dll`.
- Тест: `gcc -O2 -Iproxy proxy/tests/X.c proxy/repair.S -o X.exe` из папки fork, `C:\msys64\ucrt64\bin` в PATH.
- Раненый бот сейчас: 1,6 с после попадания (`human_bot_hurt_ms`) ищет укрытие рядом, затем воюет дальше. Здоровье при этом не смотрит. Наш отход начинать через 1,6 с после попадания или при здоровье ниже предела и отсутствии укрытия (`cover_until` в прошлом).
- Маршруты (`0xe48bc`, `tactical_routing_resolve_goal`) меняют цель по карте, а не точку ближнего шага: отход через `0xE44C7` их на время перекрывает.
- Без раздела `[humanizer]` в ini все его возможности **включены** (умолчания в коде). В ini из репозитория часть имён не совпадает с кодом и не действует: код читает `enable_chat_director`, `enable_flag_emote`, `flag_emote_safe_radius_m`, `enable_last_point_aggro`, `nemesis_threshold`, `enable_nemesis_tbag`.

## [x] 1а. Элитный танкобой ложится перед выстрелом
**Проверено по журналу боя 12 декабря (13:20–13:51): ложится 72 раза из 72, но не стреляет.** Сборка 450 027 байт, SHA-256 `625dd7d1…`; прежняя рабочая рядом: `dinput8.dll.ru1.bak`. Счётчик `shots` в ней неверный (считал такты), исправлен на `fire_asked`, новая сборка в игру не ставилась.

**Причина:** ружьё без опоры не стреляет вообще: `SoldierWeaponData.SupportIsRequiredForShooting = True` и `SupportIsRequiredForZooming = True` в `Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr` (у гранатомёта `MartiniGrenadeLauncher` оба `False`, им боты стреляют). Выстрелов (`infantry_native_round`) у танкобоя 0 и до правки, и после; у «Часового» 1408 за бой. Бот-мод сообщает игре об опоре только для ПТ-ружья штурмовика (`bipod_input_support requested=1` → `native_supported=1` → через 0,4 с `armor_native_discharge`). Значит, и стоя вблизи танкобой стрелять не может.

Выбор за пользователем:
- **А. Данные:** снять оба требования опоры. Надёжно, стреляет и лёжа, и стоя, но правило меняется и для игрока. Правка должна идти через `ExportWeapon.cs` (новый ключ в `weapons.txt`): отдельный мод и мод оружия правят один файл, победит последний.
- **Б. Код:** давать опору только элитному боту. Перехват `0x133FC8` (вызов `0xF7DC0`, четвёртый параметр, похоже, запрос опоры: **догадка**, проверять в игре). Тогда стоя не стреляет, ближний бой (12 м) переделать.

Выяснено по журналу боя 12 декабря: обычный штурмовик с ПТ-ружьём ложится сам (`bipod_input_support requested=1 native_pose=2`). Элитный танкобой (`U_TankGewehr`) для бот-мода не противотанковый: 210 из 210 `armor_response` с `anti_armor=0 fire=0`, он только прячется от танков; по пехоте стреляет стоя. Ружьё имеет сошки (`WeaponAnimType_Bipod`, `CanBeInSupportedShooting`).

- Файлы: создать `tools/humanizer-ru/bot_traits.inc` и `tools/humanizer-ru/test_bot_traits.c`; изменить `code.patch`, `apply.py`.
- `apply.py`: копировать `bot_traits.inc` в `proxy` вместе с `lang_mix.inc` и `events_mix.inc`, а `test_bot_traits.c` в `proxy/tests/bot_traits.c`.
- `code.patch` получить так: в исходниках `git checkout -- proxy`, `git apply` старого `code.patch`, внести правки ниже, `git diff -- proxy` в `code.patch` (LF, без `\r`). Прежние куски обязаны остаться без изменений. Правки:
  1. `proxy.c`: после `#include "llm_chat.inc"` строка `#include "bot_traits.inc"`; после `configure_combat_humanizer((Addr)m,g_tweakpath);` строка `configure_bot_traits(g_tweakpath);`.
  2. `human_emote.inc`: рядом с предварительным объявлением `combat_humanizer_infantry_tick` добавить `static bool traits_infantry_tick(unsigned bot, Addr soldier, Addr entry_input, BYTE firing, BYTE reloading, ULONGLONG now);`.
  3. `human_emote.inc`, `humanizer_infantry_tick_body`: перед комментарием `/* 1. Phase 3 Nemesis priority` вставить `if (traits_infantry_tick(bot, soldier, entry_input, firing, reloading, now)) return;`.
- `bot_traits.inc`, расчёт без обращения к игре:
  - `typedef struct { Addr body; uint8_t phase; bool fired; ULONGLONG since, last_want, stand_until; } TraitsProne;` фазы: 0 стоит, 1 ложится, 2 лежит.
  - `enum { TRAITS_LIE = 1, TRAITS_HOLD = 2, TRAITS_RISE = 4 };`
  - `static unsigned traits_prone_step(TraitsProne *s, bool want_fire, bool can_prone, bool reloading, int pose, ULONGLONG now)`:
    - Фаза 0: если `!want_fire || !can_prone || now < stand_until`, вернуть 0. Иначе фаза 1, `since = last_want = now`, `fired = false`, вернуть `LIE|HOLD`.
    - Дальше: `want_fire` или (`phase == 2 && reloading`) обновляет `last_want`.
    - `!can_prone`: фаза 0, `stand_until = now + 2000`, вернуть `RISE`.
    - Фаза 1: `pose == 2` → фаза 2, `since = now`, вернуть `LIE|HOLD`; прошло 1500 мс → фаза 0, `stand_until = now + 6000`, вернуть `RISE`; иначе `LIE|HOLD`.
    - Фаза 2: первые 350 мс `LIE|HOLD`. Затем `want_fire` ставит `fired = true`. Если `now - last_want >= 3500` или `now - since >= 12000`: фаза 0, `stand_until = now + (fired ? 1500 : 8000)`, вернуть `RISE`. Иначе `LIE`.
    - 8000 нужны, чтобы бот, который лёжа не видит врага, встал и стрелял стоя, а не ложился по кругу.
- `bot_traits.inc`, связь с игрой:
  - `static bool traits_elite_prone = true; static TraitsProne traits_prone[256];` и счётчики `started, lay, failed, shots`.
  - `static bool traits_infantry_tick(...)`: выключено или `bot >= 254` → `false`. Запись `const EliteAttempt *a = elite_pending + bot;` нужна подтверждённая: `a->verified && !a->expired && a->kind == 2 && a->body == soldier`, иначе обнулить состояние бота и вернуть `false`. Другое тело в состоянии → обнулить и записать тело.
  - `can_prone`: цель из `combat_bots[bot]` свежее 2200 мс и ближе 12 м → `false`, иначе `true`. Поза: `human_read_soldier_pose(soldier)` только при `phase != 0`, иначе −1.
  - 0 → вернуть `false`. `RISE` → `human_set_pose(soldier, bot, 0)`, `combat_bots[bot].want_pose = 0`, `pose_owned = false`, вернуть `false`.
  - `LIE` → `human_set_pose(soldier, bot, 2)`, `want_pose = 2`, `pose_owned = false`, `cover_mode = COVER_NONE`; `THROTTLE` и `STRAFE` в 0 (`human_set_analog`), `SPRINT` и `JUMP` в 0 (`human_set_action`), `human_jump_release_pending[bot] = false`; при `HOLD` ещё `HUMAN_EIA_FIRE` в 0. Вернуть `true`.
  - Раз в 60 с, если `started` вырос: `plog("elite_at_prone started=%u lay=%u failed=%u shots=%u", …)`. Счётчики общие, `shots` считает приходы в `fired = true`.
  - `static void configure_bot_traits(const WCHAR *ini)`: `[bots_extra] elite_at_prone`, по умолчанию 1; обнулить состояния; `plog("bots_extra elite_at_prone=%u", …)`.
- Тест `test_bot_traits.c`: `#include "../proxy.c"`, проверяет только `traits_prone_step`: не хочет стрелять → 0; обычный ход 0→1→2 с запретом огня до 350 мс и разрешением после; не лёг за 1500 мс → встаёт и 6 с не пробует; враг вплотную → встаёт; лежал и не стрелял → пауза 8 с, стрелял → 1,5 с; перезарядка не поднимает; предел 12 с. В конце печатает `bot traits test ok`. `assert` должен работать (не собирать с `NDEBUG`).
- Не трогать: `elite_kits.inc`, файлы других элитных классов, папку игры.
- Проверка: `apply.py` без замечаний, `proxy\build.ps1` выход 0 без новых предупреждений, тест, 5 прежних тестов.
- Готово, когда тест печатает `bot traits test ok`, а DLL собрана в `out\ru`.

## [x] 1в. Ружьё танкобоя стреляет без опоры (решение пользователя: путь А)
**Сделано и проверено в игре 12 декабря: танкобой стреляет (61 выстрел, 23 убийства за 12 минут).** `ModDiff`: в моде оружия изменились только два соседних флажка ружья (1 → 0), остальные 49 файлов те же; пробная установка с галочками пользователя: `check ok`. Что смотреть после боя: у танкобоев в журнале бот-мода должны появиться `infantry_native_round`, а `clip` уменьшаться с 10. Если нет, следующая догадка: бот держит огонь нажатым, а ружью с одиночным огнём нужны отдельные нажатия.

Правило снимается вместе с галочкой «Элитные боты». Отдельный мод нельзя: файл ружья уже есть в моде оружия и в модах патронов, побеждает последний. Поэтому правка идёт через `BF1-Bots-Extra/files/Weapons.cs`, который берёт файлы из мода патронов и накладывает настройки меню.

- Файлы: `BF1-Bots-Extra/files/Weapons.cs`, `BF1-Bots-Extra/files/install.ps1`, `BF1-Bots-Extra/files/Menu.cs`, `README_RU.txt`, `BF1-Bots-Extra/README_EN.txt`, `BF1-Bots-Extra/README_ES.txt`. `tools/src/Weapons.cs` старый, не трогать.
- `Weapons.cs`:
  1. Аргумент `--free-tank-rifle` в любом месте после `weapons.txt`; перед разбором убрать его из `args`, чтобы `args[4]` остался базовым модом. Описать в шапке файла.
  2. `Translate`: если файла `weapons.txt` нет, вернуть пустой список.
  3. `Walk`: значения `bool` тоже записывать в `found` (сейчас пропускаются).
  4. `Run`: с аргументом добавить правило `Add(rules, "Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr", @"^SoldierWeaponData#\d+\.SupportIsRequiredFor(Shooting|Zooming)$", "set", 0)`.
  5. `Run`: новое значение для старого `bool` это `(object)(want != 0)`. Изменения делить: числа через `Offsets`, как раньше, `bool` через новую `static Dictionary<string, int> FlagOffsets(byte[] original, Dictionary<string, object> values, HashSet<string> wanted)`.
  6. `FlagOffsets`: с начала данных (`BitConverter.ToInt32(original, 4)`) по одному байту; брать только байты, равные 0 или 1, совпадающие с нынешним значением хотя бы одного искомого; перевернуть в копии, разобрать `Parse`, сравнить `Floats` с исходными; место подходит, если число значений то же и отличается ровно одно, и оно из искомых. Исключение при разборе = не подходит. Одно значение на два места = ошибка. Остановиться, когда найдены все.
  7. Запись: для `bool` один байт 0 или 1. Остальная проверка (`before`/`after`) остаётся и теперь охватывает `bool`.
- `install.ps1`: мод оружия собирать, если есть настройки меню **или** `$EliteBots -eq 'y'`; во втором случае передать `--free-tank-rifle`. Пустой базовый мод не передавать пустой строкой (PowerShell 5.1 её теряет): собрать список аргументов массивом и добавлять базу, только если она есть. Комментарий по-английски.
- `Menu.cs`: в `Wanted` `,ebots` → `,ebots2`, в `Code` `.Replace(",ebots2", "b")`, чтобы меню попросило установить заново. Подсказку галочки «Элитные боты» на трёх языках дополнить: ружьё танкобоя стреляет без сошек, у игрока тоже.
- README: в пункт об элитных ботах одна фраза о том же, на языке файла.
- Не трогать: `weapons.txt`, `menu.ini`, готовые моды в `files/mods`, папку игры, `Elite-Classes` и другие моды. Переводы строк и BOM каждого файла сохранить (`Weapons.cs` и `Menu.cs` CRLF, `install.ps1` как есть).
- Проверка (без записи в игру):
  а) собрать `Weapons.cs` той же строкой `csc`, что в `install.ps1`, во временную папку рядом с копией `files/work`;
  б) запустить с настоящим `weapons.txt` и базой `BF1-Unlimited-Reserve-Ammo.fbmod`, выход во временную папку, с аргументом и без: с аргументом у `TankGewehr` на 2 значения больше, остальные строки те же;
  в) запустить без `weapons.txt` (несуществующий путь) с аргументом: мод из одного файла;
  г) `StructDiff.exe` на моде из «б»; д) меню собирается строкой `csc` из `START.bat`; е) PSScriptAnalyzer на `install.ps1`: ошибок нет, новых предупреждений нет.
- Готово, когда все шесть проверок прошли.

## [x] 1г. Ружьё танкобоя считать снайперским
**Собрано 12 декабря: `out\ru`, 449 003 байта, SHA-256 `5e4fb25b…`; тесты 6 из 6. Поставлено в игру 12 декабря, прежняя сборка рядом: `dinput8.dll.ru2.bak`.** **Бой 14:49–14:56: 55 выстрелов, 12 убийств на 3 танкобоев за 7 минут, один набрал 11 за одну жизнь; пользователь доволен.** Что смотрели: выстрелы танкобоев дальше 48 м у ботов с любым прежним оружием; до правки 61 выстрел и 23 убийства за 12 минут, середина 46 м.

`combat_get_bot_wclass` смотрит в таблицу `0xeb5540`, где лежит обычное оружие бота, поэтому танкобой получает предел стрельбы и кривую меткости прежнего класса (ПП 48 м, дробовик 24 м). Решение пользователя 12 декабря: исправить только танкобою.

- Файлы: `tools/humanizer-ru/code.patch` (добавить кусок), `tools/humanizer-ru/test_bot_traits.c` (добавить проверку). `bot_traits.inc` и `apply.py` не трогать.
- Правка `proxy/combat_humanizer.inc`, функция `combat_get_bot_wclass`, сразу после строки `if (bot >= 254 || !p1_mod) return WCLASS_OTHER;`:
  ```c
  /* The table below keeps the bot's ordinary gun; the elite AntiTank kit holds the TankGewehr. */
  const EliteAttempt *elite = elite_pending + bot;
  if (elite->verified && !elite->expired && elite->kind == 2) return WCLASS_SCOUT_SNIPER;
  ```
  `cb->wclass` и `cached_asset` при этом не менять: после смерти бот снова обычный, его класс берётся из таблицы.
- `code.patch` получить так: в исходниках `git checkout -- proxy`, `git apply --whitespace=nowarn` старого `code.patch`, внести правку, `git diff -- proxy` в `code.patch` (UTF-8 без BOM, LF). Прежние куски обязаны остаться без изменений: `git diff` нашего репозитория показывает в `code.patch` только добавленные строки.
- Тест `case_rifle_class` в `test_bot_traits.c`: `p1_mod` указать на обнулённую память (`calloc`, не меньше `0xeb5540 + 0x80 * 256 + 0x100`), бот 5:
  обычный → не `WCLASS_SCOUT_SNIPER`; `verified`, `kind = 2` → `WCLASS_SCOUT_SNIPER` и `combat_max_range_for_class` = 180; с `expired` → не снайпер; `kind = 0` → не снайпер; запись обнулена → не снайпер. В конце вернуть `p1_mod = 0` и обнулить запись. Печать `PASS elite rifle is a sniper class`.
- Не трогать: `elite_kits.inc`, классы других элитных ботов, папку игры.
- Проверка: `apply.py` без замечаний; `proxy\build.ps1` выход 0 без новых предупреждений; тест печатает `bot traits test ok`; 5 прежних тестов проходят.
- Готово, когда DLL собрана в `out\ru` и все проверки прошли.

### Предел 80 м (отдельно, ждёт решения пользователя)
Задан внутри бот-мода: выбор цели пешим ботом, `0x0776F6`, проверка кандидатов на 80 м (`docs/逆向与验证-v3.3.md` humanizer, строка 18). `bf1bot.dll` на диске упакован Themida: байты этого места по файлу не узнать, а патч без сверки байтов ставить нельзя. Снимков памяти не делаем. Возможный путь: наша DLL, которая и так живёт внутри бот-мода и сверяет его байты, один раз при запуске пишет в журнал код вокруг `0x0776F6`.

## [x] 1б. Элитный танкобой охотится на танки до 200 м (решение пользователя 12 декабря)
**Собрано 12 декабря: `out\ru`, 457 615 байт, SHA-256 `dbacea15…`; тесты 6 из 6. Поставлено в игру 12 декабря, прежняя сборка рядом: `dinput8.dll.ru3.bak`. Проверено в игре 12 декабря (23:39–23:51):** 14 целей на 45–173 м, 34 нажатия, 18 попаданий, уничтожены 2 A7V, Mark V и Romfell. Урон около 200 за попадание по танку (5–6 попаданий) и около 500 по броневику (2); прежняя оценка «110, 9–13 попаданий» неверна. Стоя взято 9 целей из 14. После боя смотреть: `elite_at_vehicle` в `bf1bot_patch.log` (цели, расстояния, нажатия) и `native_vehicle_damage` с `attacker_vehicle=0` от танкобоя (попадания, по ~110). Нажатия есть, а урона нет → искать в прицеле или лучах.

Бот-мод сам по технике его не наводит (`armor_response … anti_armor=0 fire=0`, бот прячется). Ружьё танк пробивает: одно случайное попадание сняло 110 из 1000 у `GBR_MarkV`, то есть нужно 9–10 попаданий, с 200 м около 13. Наводим сами в своём такте, предел 80 м тут не мешает: он стоит в выборе пехоты.

- Файлы: `tools/humanizer-ru/bot_traits.inc`, `tools/humanizer-ru/test_bot_traits.c`. `code.patch` и `apply.py` не трогать: такт уже подключён.
- Настройка `[bots_extra] elite_at_vehicle_m`, читать в `configure_bot_traits`: по умолчанию 200, 0 = выключено, иначе 50–300, вне пределов = 200. `static unsigned traits_vehicle_m = 200;`. Записать в ту же строку журнала: `bots_extra elite_at_prone=%u elite_at_vehicle_m=%u`. Охота работает только при `elite_at_prone=1`.

**Состояние** `static TraitsHunt traits_hunt[256];`: `Addr entity; SpotVec pos, vel; ULONGLONG pos_ms, seen_ms, ray_ms, search_ms, settle_ms, press_ms, next_shot_ms, empty_ms; bool prone_ok, pressed, acting; float err_yaw, err_pitch;`. Обнулять там же, где обнуляется `traits_prone[bot]` (не элитный, другое тело), и в `configure_bot_traits`.

**Расчёты без обращения к игре (их проверяет тест):**
- `static void traits_hunt_angles(SpotVec eye, SpotVec at, SpotVec vel, float age_s, float *yaw, float *pitch)`: расстояние `d` от глаз до `at`; `lead = age_s + d / 1000`; точка `at + vel * lead`; `*yaw = -atan2f(dx, dz)`, `*pitch = atan2f(dy, max(hypotf(dx, dz), 1))`.
- `static bool traits_hunt_trigger(TraitsHunt *h, bool can_fire, ULONGLONG now, unsigned pause_ms)`: нужно ли держать огонь в этом такте. Нажат и прошло ≥ 120 мс → отпустить (`pressed = false`, `next_shot_ms = now + pause_ms`), вернуть `false`. Нажат → `true`. Не нажат: если `!can_fire`, или `!settle_ms`, или `now - settle_ms < 600`, или `now < next_shot_ms` → `false`; иначе `pressed = true`, `press_ms = now` → `true`. Если нажат, а `!can_fire`, тоже отпустить.

**Помощники с игрой:**
- `static int traits_ray(const SpotVec *a, const SpotVec *b, Addr from, Addr to)`: 1 чисто, 0 закрыто, −1 неизвестно. −1, если `!combat_raycast_ready`, бюджет (`COMBAT_RAYCAST_BUDGET_RVA`, как в `combat_ray_clear`) ≤ 40 или после луча `*(volatile BYTE *)(p1_mod + MOD_SIGHT_DEFERRED)` не ноль. Луч: `CombatRaycastFn` по `COMBAT_RAYCAST_RVA`, допуск `0.25f`.
- `static bool traits_vehicle_read(Addr entity, unsigned team, CrewSnapshot *out)`: снимок через `((BYTE (*)(Addr, void *))(p1_mod + MOD_VEHICLE))(entity, &live)` в `union { CrewSnapshot crew; BYTE native[0x160]; } live = {0}`. Проверки: `crew.entity == entity`, `seats`, `count` 1–64, `crew.team == 3 - team`, `spot_ptr(entity) == spot_game + VEHICLE_VT`, прочность > 0 (так же, как в `spot_vehicle_kind`: `VEHICLE_HP_VT`, `vt + 0xf0`, `VEHICLE_HP`), водитель `seat_occupant(&crew, 0)` не ноль, координаты конечны. Последний байт `model` обнулить до строковых проверок.
- `static bool traits_vehicle_model(const char *m)`: `chat_model_is_tank(m)` и не `antitank`, не `train` (`chat_str_has_ci`). Тест: да `Gameplay/Vehicles/GBR_MarkV/GBR_MarkV`, `GER_A7V`, `GBR_RollsRoyce_ArmoredCar`, `GER_Romfell`; нет `Horse`, `GBR_Bristol_F2B`, `GER_NSU_1914`, `GER_FK_96`, `GBR_VickersHMG_Trench`.
- `static int traits_clip(Addr soldier)`: `elite_live_weapon(soldier)` → `+0x288` → `+0x2f0`, таблица методов `spot_game + 0x2dfe890`, `int` по `+0x220`; не прочиталось → −1.

**`static bool traits_hunt_update(unsigned bot, unsigned team, Addr soldier, ULONGLONG now, SpotVec *foot)`**, есть ли цель:
1. `traits_vehicle_m == 0` или `team` не 1 и не 2 → нет. Место бота: `SightPosition` (`p1_mod + 0xf3220`), не прочиталось → нет.
2. Пехота важнее вблизи: `combat_bots[bot].target_ms` свежее 1200 мс и `target_dist < 35` → цель бросить (`entity = 0`), нет. В руках не ружьё (`((Addr (*)(Addr))(p1_mod + 0xaabd0))(soldier) != elite_live_weapon(soldier)`) → нет.
3. Есть цель: раз в 100 мс `traits_vehicle_read`; не вышло → бросить. Скорость: `(новое − старое) / dt`, сглаживание 0,5; длина больше 30 м/с → ноль. Расстояние < 12 или > `traits_vehicle_m + 15` → бросить. Раз в 400 мс луч от глаз в нынешней позе (лёжа +0,4 м, стоя +1,5 м) в точку `pos.y + 1.3`: чисто → `seen_ms = now`. `now - seen_ms > 1800` → бросить. Бросая: `entity = 0`, `search_ms = now + 1000`.
4. Нет цели и `now >= search_ms`: `search_ms = now + 500 + (bot % 7) * 30`. Обойти таблицу машин бот-мода как в `nearby_gun` (`fixed_takeover.inc`): число `spot_int(p1_mod + 0xb80498)` (> 512 → нет), строки `CrewSnapshot` по `p1_mod + 0xb85060 + i * 0x140`. Отбор: команда `3 - team`, `entity`, расстояние 12…`traits_vehicle_m`, модель (строку скопировать в свой буфер с нулём в конце), `MOD_FIXED_KIND(model)` не 1–3 (это пушки). Оставить три ближайших. По порядку: `traits_vehicle_read`, луч лёжа; чисто → `prone_ok = true`; закрыто → луч стоя; чисто → `prone_ok = false`. Первая видимая машина становится целью: `pos`, `pos_ms`, `seen_ms`, `ray_ms` = сейчас, `vel = 0`, `settle_ms = press_ms = next_shot_ms = empty_ms = 0`, `pressed = false`; записать `elite_at_vehicle bot=%u model=%s distance=%.0f prone=%u` (имя после последней `/`).

**`static void traits_hunt_shoot(unsigned bot, Addr soldier, Addr entry_input, BYTE reloading, bool prone, bool hold, SpotVec foot, ULONGLONG now)`:** прицел по `traits_hunt_angles` (глаза как в п. 3, цель `pos.y + 1.3`, `age_s` от `pos_ms`) плюс `err_yaw`, `err_pitch`; `human_set_aim`. `human_set_action(bot, HUMAN_EIA_ZOOM, 1)`. `hold` → огонь 0, `pressed = false`, `settle_ms = 0`, выход. Иначе `settle_ms`, если ноль, = `now`. Магазин: `traits_clip`; 0 → `can_fire = false`, запомнить `empty_ms`; пусто дольше 8 с → бросить цель и `search_ms = now + 15000`; не 0 → `empty_ms = 0`. `can_fire` = не перезаряжает и магазин не 0. `traits_hunt_trigger` с паузой `human_rand_range(1600, 2600)` → `human_set_action(bot, HUMAN_EIA_FIRE, …)`. После каждого нового нажатия счётчик `traits_vehicle_shots++`; после отпускания новая ошибка прицела: каждая `±0.006` рад (`human_rand_range(0, 1200)`).

**`traits_infantry_tick`:** `hunting = traits_hunt_update(…, a->team, …)`. В `traits_prone_step` передавать `want_fire = firing || hunting`, `can_prone = hunting ? h->prone_ok : !close`.
- `LIE` и `hunting`: после обычных действий `traits_hunt_shoot(…, prone = true, hold = (r & TRAITS_HOLD) != 0, …)`, `acting = true`, вернуть `true`. Строку, которая гасит огонь при `HOLD`, оставить.
- `hunting`, `!prone_ok` и `phase == 0` (в том числе в такте с `RISE`): ход, стрейф, бег, прыжок в ноль, поза 0, `traits_hunt_shoot(…, prone = false, hold = false, …)`, `acting = true`, вернуть `true`.
- Во всех остальных случаях, если `acting`: один раз `FIRE` 0 и `ZOOM` 0, `pressed = false`, `settle_ms = 0`, `acting = false`; дальше как раньше.
- Без цели поведение по пехоте ровно прежнее.
- Журнал раз в 60 с вместе с `elite_at_prone`: `elite_at_vehicle targets=%u shots=%u lost=%u`, если что-то изменилось.

- Тест: `case_hunt_angles` (прямо вперёд по +z: 0 и 0; цель по +x: yaw −π/2; выше на 10 м на 100 м: pitch ≈ 0,0997; едет 10 м/с вбок на 200 м: упреждение 2 м); `case_hunt_trigger` (до 600 мс нет; нажатие 120 мс, затем пауза; `can_fire = false` отпускает); `case_vehicle_model`. Прежние проверки не менять.
- Не трогать: `elite_kits.inc`, другие элитные классы, стрельбу по пехоте, папку игры.
- Проверка: `apply.py` без замечаний; `proxy\build.ps1` выход 0 без предупреждений; `bot traits test ok`; 5 прежних тестов.
- Готово, когда DLL собрана в `out\ru` и все проверки прошли.

## [ ] 2. Основа: `bot_traits.inc`, настройки, журнал, тест
- Файлы: `tools/humanizer-ru/bot_traits.inc`, `test_bot_traits.c`, `code.patch` (дополнить; созданы в задаче 1а).
- Настройки, чтение один раз при запуске, вне пределов = по умолчанию:

| Ключ `[bots_extra]` | По умолчанию | Пределы | Смысл |
|---|---|---|---|
| `player_aim_error_pct` | 100 | 25–400 | ошибка прицела, когда цель вы; больше = чаще мажут |
| `fog_sight_m` | 0 | 0, 20–300 | предел стрельбы в густом тумане, м; 0 = выключено |
| `wounded_retreat_pct` | 0 | 0–100 | какая доля раненых отходит |
| `wounded_hp` | 35 | 10–60 | ниже какого здоровья |

- Строка журнала при запуске: `bots_extra player_aim=%u fog_m=%u weather=%d retreat_pct=%u retreat_hp=%u`.
- Проверка: тест собирается тем же gcc и печатает `bot traits test ok`.

## [ ] 3. Меткость против вас и туман
- Место: `sight_aim` в `proxy/combat_sight.inc`, в самом конце, после `combat_humanizer_on_aim`. В начале функции есть ранние выходы: добавить в их условие наши настройки. Новый перехват **не** ставить.
- `static float traits_player_error(bool target_is_local, unsigned pct)` — 1.0, если цель не вы, иначе `pct / 100`. Умножить на неё `aim->yaw` и `aim->pitch`; вы ли цель, решает `local_identity(target)`.
- `static unsigned traits_sight_limit(int weather, unsigned fog_m)` — 4 (густой туман): `fog_m`; 3 (средний): `fog_m * 2`; остальное: 0.
- `static bool traits_hold_fire(float dist, unsigned limit_m)` — истина, если предел не 0 и `dist` больше него. Тогда `aim->ready = 0`.
- Погоду взять из командной строки игры: число после `-SyncedBFSettings.WeatherSequencerState` (`GetCommandLineW`), нет параметра = −1. Так работает и меню, и `2-play.bat`, и настройки карт. Доходит ли параметр до процесса игры, покажет `weather=` в журнале.
- Порядок: сначала правила патча (дробовик, дым), потом наше; разрешать запрещённую ими стрельбу нельзя.
- Не входит: стрелки в технике и у орудий (считаются в другом месте); случайный туман посреди боя, когда погода «как в игре».
- Тест: вы/не вы при 25, 100, 400; погода −1, 0, 3, 4; граница расстояния.

## [ ] 4. Отход раненых
- `static bool retreat_should_start(float hp, unsigned limit, bool recent_contact, bool busy, uint64_t now, uint64_t ready_at, unsigned roll, unsigned pct)` — здоровье выше 0 и ниже предела, враг был виден за последние 3 с, бот не занят, перерыв прошёл, `roll < pct`. Бросок один на ранение, а не каждый такт.
- «Занят»: в технике, у орудия, поднимает товарища, элитный класс, выполняет приказ.
- Куда: живой медик своей команды до 40 м, если он дальше от врага, чем бот; иначе точка в 25–35 м от врага, до 3 направлений. Каждую проверить `MOD_FN_REACHABLE`. Нет подходящей — не отходить.
- Движение: точка через `0xE44C7` раньше обычной цели бота; бег через `0x133FC8`, только если врага не видно. Огонь и прицел не трогать.
- Конец: дошёл (4 м), здоровье выше 60, прошло 12 с, сел в технику или погиб. Перерыв 30 с. Новый матч (`MOD_GENERATION`) сбрасывает всё.
- Предел: одновременно отходит не больше четверти команды, чтобы точки не пустели.
- Журнал раз в минуту: `retreat started=%u medic=%u away=%u healed=%u timeout=%u no_route=%u`.
- Тест: начало, отказ по каждой причине, все виды конца, предел четверти, сброс матча.

## [ ] 5. Меню
- Файл: `BF1-Bots-Extra/files/Behaviour.cs`. «Элитные боты» сузить до двух колонок (`0, 3, 2`), рядом карточка «Особенности ботов» (`2, 3`):
  «Промахи по вам, % (больше = мажут чаще)» 25–400 шаг 25; «В густом тумане стреляют до, м (0 = как раньше)» 0–300 шаг 10; «Сколько раненых отходит, %» 0–100 шаг 10.
- Число тумана от 1 до 19 сохранять как 20. Карточку показывать, только если рядом с ini лежит DLL нашей сборки (по какой метке узнавать, решить в задаче 1): в обычном патче эти ключи ничего не делают.
- «Значения патча»: 100, 0, 0. README на трёх языках, `docs/NOTES.md`.
- Проверка: сборка `csc`, снимки на трёх языках, сохранение на копии ini.

## [ ] 6. Проба в игре (только с согласия пользователя)
- контрольная сборка из задачи 1 проверена пользователем 12 декабря, всё работает; дальше наши настройки.
- Сохранить рядом текущий `dinput8.dll` патча, поставить новый. `bf1bot.dll` не трогать. Если Защитник сработает, исключений не добавлять, остановиться.
- Запуск 1, всё по умолчанию: игра идёт как раньше, в журнале есть строка `bots_extra`.
- Запуск 2: промахи 400. Боты заметно чаще мажут по вам, друг с другом воюют как раньше.
- Запуск 3: погода «густой туман», предел 40. В журнале `weather=4`, издалека не стреляют.
- Запуск 4: раненые 100 %. Смотреть, не застревают ли и не пустеют ли точки; в журнале растёт `started`, `no_route` мало.
- Откат: вернуть сохранённый `dinput8.dll`.

# Отдельно: меню не помещается на маленький экран

Обращение № 1 в репозитории для скачивания (11 декабря): на небольшом экране кнопки «Установить» и «ИГРАТЬ» уходят за нижний край, уменьшить окно нельзя. Причина: `DarkWindow` берёт размер по содержимому и не сверяется с экраном.

## [x] М1. Окна меню уменьшаются под экран
- Файлы: `BF1-Bots-Extra/files/Ui.cs`, `BF1-Bots-Extra/files/Menu.cs` (изменить). Компилятор Windows понимает только C# 5: без `$""`, `?.`, `=>` у методов и свойств.
- Шаги в `Ui.cs`, класс `DarkWindow`:
  1. Поле `public static Size TestArea;` (комментарий: размер экрана для проверок, пусто = настоящий экран) и `readonly Rect area;`.
  2. `static Rect ScreenArea()` — место под окно на мониторе, где курсор, в единицах WPF. Если `TestArea.Width > 0` — `new Rect(TestArea)`. Иначе `System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea`, все четыре числа умножить на `SystemParameters.PrimaryScreenWidth / System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width`. Имена писать полностью, `using System.Windows.Forms` не добавлять.
  3. В начале конструктора `area = ScreenArea();`.
  4. Рамку, которая сейчас присваивается в `Content`, положить в `Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = area.Width - 16, MaxHeight = area.Height - 16, Child = рамка }`, а `Viewbox` — в `Content`.
  5. В `SizeChanged` окна: если `IsLoaded`, `WindowStartupLocation != WindowStartupLocation.Manual`, `area.Contains(new Point(Left + ActualWidth / 2, Top + 20))` и `Top + ActualHeight > area.Bottom`, то `Top = Math.Max(area.Top, area.Bottom - ActualHeight);` (окно подросло после открытия — не уводить низ за экран).
- Шаги в `Menu.cs`, `Program.Main`: в самом начале, до `SettingsWindow.NoSave`, найти аргумент вида `--area=1366x728`, записать его в `DarkWindow.TestArea` и убрать из `args` (остальные аргументы по местам не сдвигать). Дополнить комментарий про `--screenshot` словом `[--area=WxH]`.
- Не трогать: размеры карточек и окон, стили, `Ui.Snapshot`, другие файлы. Не коммитить. `Menu.exe` без `--screenshot` не запускать.
- Проверка: сборка строкой `csc` из `START.bat` с выводом во временную папку, выход 0, без новых предупреждений.
- Готово, когда: снимки всех окон с `--area=1366x728` не больше 1350×712 и показывают окно целиком, а с `--area=3840x2100` совпадают по размеру со снимками до правки.
- Итог (13 декабря): при 1366×728 все пять окон высотой 712 точек и видны целиком, при 3840×2100 размеры как до правки. Живое окно открывается и закрывается. На настоящем маленьком экране не проверено.

## [x] М2. Окна меню можно растягивать (решение пользователя 13 декабря)
- Файлы: `BF1-Bots-Extra/files/` `Ui.cs`, `Menu.cs`, `Servers.cs`, `Behaviour.cs`, `WeaponsMenu.cs`. Разведка и правка сделаны главной сессией на временной копии, в проект перенесён проверенный результат.
- Правило одно (`FitBox`): содержимое увеличивается, насколько позволяют обе стороны окна; по стороне, где осталось место, раскладка длиннее. Шире = шире карточки и столбцы, выше = больше строк в списках, меньше = мельче всё. Прокрутки всего окна нет, кнопки видны всегда.
- `GrowStack` — столбец, в котором лишняя высота достаётся помеченным элементам. Ширина тела окна (`Body.Width`) теперь расчётная, а не жёсткая.
- Края и углы тянутся через `WindowChrome`; кнопка «на весь экран» и двойной щелчок по шапке; `KeepTaskbar` не даёт закрыть панель задач. Окна сообщений (`Dialog`) не растягиваются.
- Пока человек не тронул размер, окно само следует за содержимым и помещается на экран (как в М1).
- Не связывать ширину заголовка таблицы оружия с шириной строк привязкой: окно уходит в бесконечный пересчёт.
- Проверка: `Menu.exe --screenshot… <png> --area=WxH --size=WxH` (`--size` = будто размер задал человек).
- Итог (13 декабря): пять окон в 8 размерах от 700×400 до 2560×1392, без зависаний; стартовые размеры как раньше (окно оружия на 10 точек ниже). Живое главное окно: тянется, разворачивается и возвращается. Мышью и на настоящем маленьком экране не проверено.

# Отдельно: короткий матч и следующий матч без ожидания (14 декабря)

Просьба пользователя: очки ×0.5 и настройка «не ждать следующий матч». Разведка сделана, см. `docs/NOTES.md`.

## [x] К1. Очки ×0.5 в меню
- Файлы: `BF1-Bots-Extra/files/Menu.cs`, `Servers.cs`, `install.ps1`, `tools/scripts/test-trial.ps1`, `README_RU.txt`, `BF1-Bots-Extra/README_EN.txt`, `BF1-Bots-Extra/README_ES.txt` (изменить). C# только 5-й версии: без `$""`, `?.`, `=>` у методов. Окончания строк и BOM каждого файла сохранить.
- Шаги:
  1. `Menu.cs`, класс `Options`: `Scores = { "1", "0.5", "2", "3", "5" }` («как в игре» остаётся первым: на него ставит кнопка «Как в игре»).
  2. Там же новые `public static string ScoreName(string score)`: `"×" + score + " (TDM " + N + ")"`, где N = 50 для `"0.5"` и `score + "00"` для остальных; и `public static string Scale(string score)`: `score.Contains(".") ? score : score + ".0"`.
  3. Список очков в главном окне: вместо лямбды `f => "×" + f + …` вызывать `Options.ScoreName`.
  4. `LaunchArguments`: `" -SyncedBFSettings.TicketCountScale " + Scale(Score)`.
  5. `Servers.cs`: список `score` строить из `Options.Scores`, первым «как в игре», дальше `"×" + f`.
  6. `install.ps1`: `$Score -in '0.5', '2', '3', '5'`; число в аргументе: `0.5` как есть, целым дописать `.0`.
  7. Три README: строка про очки `x0.5 / x2 / x3 / x5`; одной фразой: x0.5 — матч вдвое короче, командный бой до 50. В README_ES строку «100 pasa a 200, 300 o 500» дополнить числом 50.
- Не трогать: сохранение (`Store`, `Parse`), порядок остальных полей, другие файлы. Не коммитить, меню без `--screenshot` не запускать.
- Проверка: сборка строкой `csc` из `START.bat` с выводом во временную папку, выход 0.

## [x] К2. Пробный запуск «следующий матч без ожидания»
- Файлы: `tools/scripts/test-trial.ps1` (изменить), `tools/scripts/test-next.bat` (создать), `tools/scripts/makezip.py` (изменить).
- Шаги:
  1. `test-trial.ps1`: новое имя `next` в `ValidateSet`; в `$mods` — `next = @('BF1-Next-Match.fbmod')`; строка в шапке: `-Trial next  the next match starts sooner, score ×0.1 so that a match ends in a minute or two (tools\scripts\test-next.bat)`.
  2. Там же при запуске игры: для `next` очки всегда `0.1`, то есть `-SyncedBFSettings.TicketCountScale 0.1`, и ещё ` -BFServer.AlternateEORTimeout 1`. Для остальных проб очки из меню, с `0.5` (как в К1, шаг 6).
  3. `test-next.bat`: ASCII, CRLF, без путей компьютера. Если нет прав администратора, перезапускает себя через `powershell Start-Process -Verb RunAs`; потом запускает `"%~dp0test-trial.ps1" -Trial next` с `-NoProfile -ExecutionPolicy Bypass`.
  4. `makezip.py`: `BF1-Next-Match.fbmod` добавить в список проб, которых нет в архиве.
- Не трогать: мод `BF1-Next-Match.fbmod` (уже собран), `install.ps1`. Не коммитить, игру не запускать.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial next -DryRun` → последняя строка `check ok`.

## [x] К2а. Вторая проба (сделана главной сессией, ждёт игры пользователя)
- Проба 1: сцена 33 → 26 с, экран итогов бот-мод держит 44 с при любом числе. Проба 2: сцена 8 с, итоги 6 с, `RestartLevel` вместо `LoadLevel`, очки ×0.5. Подробно: `docs/NOTES.md`.
- Удача: в журнале между `sparta_round_ui_presented` и загрузкой карты около 6–10 с, второй матч идёт дольше минуты без перезапуска.

## [x] К4. Своё число очков в меню
- Файлы: `BF1-Bots-Extra/files/Menu.cs` (CRLF), `Servers.cs` (LF), `install.ps1` (LF, BOM), `tools/scripts/test-trial.ps1` (CRLF, BOM), `README_RU.txt` (CRLF, BOM), `BF1-Bots-Extra/README_EN.txt` (LF, BOM), `README_ES.txt` (CRLF, BOM). Только C# 5: без `$""`, `?.`, `=>` у методов и свойств, `out var`.
- Человек пишет очки командного боя (100 = как в игре), хранится множитель: 75 → `"0.75"`, 250 → `"2.5"`, 100 → `"1"`. Допустимо 5–1000 очков, то есть 0.05–10.
- `Menu.cs`, класс `Options`:
  1. `public const int MinPoints = 5, MaxPoints = 1000;`
  2. `public static string FromPoints(int points)` — `(points / 100m).ToString("0.##", CultureInfo.InvariantCulture)`.
  3. `public static int Points(string score)` — множитель × 100, округлить; непонятное или вне 5–1000 → 100. Разбор `decimal.TryParse` с `NumberStyles.AllowDecimalPoint` и `InvariantCulture`.
  4. `public static string Known(string score)` — `FromPoints(Points(score))`: всегда годное значение, мусор превращается в `"1"`.
  5. В `Parse` обе проверки `Scores.Contains(…) ? … : "1"` заменить на `Known(…)`. Число полей и остальное в `Parse` и `Store` не менять.
  6. `Scale`: оставить. `ScoreName`: число TDM брать из `Points(score)`.
- `Menu.cs`, новый класс `internal sealed class ScorePicker : StackPanel` (общий для двух окон):
  1. `ScorePicker(double labelWidth)`; внутри строка `DockPanel`: подпись `TextBlock Label` (ширина `labelWidth`, `readonly`, доступна снаружи) и `ComboBox`; ниже вторая строка, отступ сверху 8: справа `Spinner(Options.MinPoints, Options.MaxPoints, 5, 100)`, слева текст с переносом.
  2. Пункты списка: «как в игре / as in the game / como el juego», затем `Options.ScoreName` для `Scores` без первого, последним «своё число… / own number… / número propio…».
  3. `void SetLanguage(int language)` — перезаполняет список, сохранив выбранный пункт, без события `Changed`, и обновляет текст второй строки.
  4. Вторая строка видна только при выбранном последнем пункте. Текст: «Очки командного боя (×0.75) / Team Deathmatch points (×0.75) / Puntos de Duelo por equipos (×0.75)», множитель всегда от текущего числа в `Spinner`.
  5. `string Value { get; set; }`: get — `Scores[индекс]` или `Options.FromPoints(spinner.Value)`; set — через `Options.Known`: если значение есть в `Scores`, выбрать этот пункт, иначе последний и число в `Spinner`. При выборе последнего пункта рукой в `Spinner` стоят очки прежнего пункта.
  6. `event Action Changed` — при смене пункта или числа человеком; при `Value = …` и `SetLanguage` не срабатывает.
- `Menu.cs`, главное окно: список `score` и его строку заменить на `ScorePicker(130)`; начальное `Value = Read("score", "1")`; подпись через `Caption(picker.Label, …)` как была; `translate.Add(() => score.SetLanguage(language))`; подсказка `Tip` на весь `ScorePicker`, дополнить фразой «Своё число: 5–1000 очков командного боя, остальные режимы меняются во столько же раз.» (и en, es). Свойство `Score` возвращает `score.Value`; в `Everything(false)` вместо `SelectedIndex = 0` — `score.Value = "1"`.
- `Servers.cs`: то же, `ScorePicker(200)`, `SetLanguage(language)` один раз при создании, подпись `Label.Text` прежняя, `Current()` и `Display()` через `Value`, событие → `Edited()`.
- `install.ps1` и `test-trial.ps1` (ветка не `next`): вместо списка `-in '0.5', '2', '3', '5'` условие `-match '^\d{1,2}(\.\d{1,2})?$' -and $Score -ne '1'`. Число в аргументе как сейчас.
- README: после перечня множителей дописать «своё число» (5–1000 очков командного боя; остальные режимы меняются во столько же раз), на языке файла.
- Не трогать: `Ui.cs`, порядок карточек, `PLAN.md`, `docs/NOTES.md`. Не коммитить. `Menu.exe` без `--screenshot` не запускать.
- Проверка: сборка `csc` строкой из `START.bat` во временную папку, выход 0.

## [x] К3. Галочка «Короткая сцена победы»
- Проба 2 показала: сцена 8 с работает, `RestartLevel` бот-мод тоже удерживает (45 с). В меню пошла только короткая сцена, мод ставится установщиком (`-Quick`). Пробный запуск `next` убран.

# План: второй режим огня стволам, у которых он один

**Вывод разведки (14 декабря): можно.** Ствол с переключением (BAR) и без него (Automatico) отличаются в логике стрельбы только списком `FireLogic.FireLogicTypeArray`: у BAR `[одиночный]`, у Automatico он пуст. Кнопка переключения прописана у обоих одинаково (`CycleFireModeInputAction`). Значит, достаточно дописать в пустой список один элемент.

- Почему раньше было нельзя: пустой список занимает место, расти ему некуда, а пересохранение через Frosty роняет игру. Обход: новая запись в таблице массивов, данные в конец файла, в поле ствола номер новой записи. Прочие байты не двигаются. Тем же способом сделаны «C96 Особый» и варианты стволов, они в игре работают.
- Проба на файлах, 89 стволов из 89: после добавления перечитано всё, изменились только новые элементы списка.
- У ствола несколько `FiringFunctionData` (варианты). Дописывать надо **каждой** с пустым списком, иначе у части вариантов переключения не будет.
- Класс новой записи брать у поля (`ClassRef` поля `FireLogicTypeArray`), а не у записи 0: пустые списки ссылаются на общую запись чужого класса.
- Кнопка: `ConceptCycleFireMode` в настройках управления игры, на этом ПК V.
- Не проверено в игре: само переключение у таких стволов, звук, анимация, винтовки с затвором, боты.

## [x] О1. Установщик дописывает второй режим
- Файл: `BF1-Bots-Extra/files/Weapons.cs` (изменить; CRLF, UTF-8 с BOM; только C# 5: без `$""`, `?.`, `=>` у методов). `tools/src/Weapons.cs` отстала, не трогать.
- Шаги:
  1. Перенести из `tools/src/ExportCustomWeapon.cs` класс `Ebx`, только нужное: поля, `Part`, `Up`, `Join`, `ClassName`, конструктор, `Save`, `Replace`, `ObjectStarts`, `ClassOfObject`, `ReadU32`, `WriteBytes`. Добавить `public IList FieldTypes` (закрытое поле `fieldTypes` у `EbxReader`, берётся там же, где `classTypes`) и `public dynamic Field(int cls, string name)`: перебор `FieldTypes[FieldIndex + i]`, `i < FieldCount`, сравнение `Name`; не нашлось — `InvalidDataException`.
  2. `static byte[] GrowFireModes(byte[] original, int second)` в том же классе, где `Run`. Создать `Ebx f`, проверить `f.Save().SequenceEqual(original)`. Для каждого объекта класса `FiringFunctionData` (номер `n`, класс `c`): `logic = f.Field(c, "FireLogic")`, `arr = f.Field((int)logic.ClassRef, "FireLogicTypeArray")`; место поля `at = starts[n] + (Alignment класса == 4 ? -8 : 0) + (int)logic.DataOffset + (int)arr.DataOffset`. Если `f.Arrays[(int)f.ReadU32(at)][1] == 0`: добавить `new uint[] { 0, 0, (uint)(int)arr.ClassRef }` в `f.Arrays`, `f.Replace(f.Arrays.Count - 1, …)` с одним элементом `BitConverter.GetBytes(second)`, записать в `at` номер новой записи (4 байта). Непустые списки пропустить. Ничего не добавлено — вернуть `original`.
  3. В конце `GrowFireModes` сверка через `Floats(Parse(…))` до и после: все прежние пути с прежними значениями, новых путей ровно столько, сколько добавлено списков, каждый кончается на `FireLogic.FireLogicTypeArray[0]` и равен `second`. Иначе `Need(false, …)`.
  4. `Translate`: после разбора всех пар строки `W`, если есть и `fire`, и `fire2`, оба из 0, 2, 3 и **не равны**, добавить правило `How = "grow"`, число = `fire2`. Прежние правила `fire` и `fire2` не менять. Без ключа `fire` или при равных числах ничего не растить.
  5. `Run`: сразу после получения `original` (из игры или из базового мода) взять правило `grow` этого файла и заменить `original` результатом `GrowFireModes`; запомнить `bool grown`. В цикле правил `grow` пропускать. `if (target.Count == 0) continue;` → `if (target.Count == 0 && !grown) continue;`. Проверка `after.Count == before.Count` остаётся: `before` уже считается по выращенному файлу.
  6. Комментарий в шапке про `fire2`: второй режим теперь добавляется и стволам без него.
- Не трогать: `Replace(path, files)`, `Offsets`, остальные ключи, `files/weapons.txt`. Не коммитить, в папку игры не писать.
- Проверка: собрать строкой `csc` из `install.ps1` (список `$refs` там же) во временную папку; свой `weapons.txt` там же: BerettaM1918 `fire=2 fire2=0`, MP18 `fire=3 fire2=2`, Gewehr98 `fire=0 fire2=2`, BAR `fire=2 fire2=0`, WinchesterM1907 `fire=2 fire2=0`. Запустить `Weapons.exe`, затем `StructDiff.exe` и `ModList.exe` на вывод.
- Готово, когда: нет строк `skipped`, есть `weapon mod: N files`, у BerettaM1918 во всех `FiringFunctionData` список `[0]`. Отдельно: мод из текущего `files/weapons.txt` до и после правки совпадает по значениям (там `fire2` нет).

## [x] О2. Меню предлагает пары всем стволам
- Файл: `BF1-Bots-Extra/files/WeaponsMenu.cs`, `FireBox`.
- Шаги:
  1. Четыре пары (0⇄2, 0⇄3, 2⇄0, 3⇄0) добавлять всегда, без `if (dual)`. Простые режимы не менять: у стволов с одним режимом `fire2` остаётся -1.
  2. Подсказку дополнить, через `Say`: «Пара ⇄ переключается кнопкой режима огня из настроек управления игры. У стволов, где в игре один режим, это новое и в игре не проверено.» (ru, en, es).
- Не трогать: `SetStored`, формат `weapons.txt`, каталог.
- Проверка: сборка строкой `csc` из `START.bat` во временную папку, выход 0; `Menu.exe` без `--screenshot` не запускать.

## [x] О3. Тексты
- `README_RU.txt` (CRLF, BOM): фразу «Переключение режимов можно задать только тем стволам, у которых оно уже есть…» заменить: можно задать любому стволу, кнопка та же, что у BAR, в игре не проверено. То же по смыслу в `BF1-Bots-Extra/README_EN.txt` (LF, BOM) и `README_ES.txt` (CRLF, BOM), в абзаце о настройке оружия.
- Проверка: `git diff --stat` показывает только три файла, переводы строк прежние.

## [x] О4. Проба в игре (делает пользователь, после его согласия на установку)
- Меню → «Настроить оружие»: колонка «2-й режим огня»: Automatico «одиночный», MP 18 «одиночный», Gewehr 98 «автомат» → «Сохранить» → «Установить».
- Смотреть: не вылетает ли; меняется ли значок режима и стрельба по кнопке; звук и затвор; стреляют ли боты как раньше.
- Если не переключается Automatico, а BAR переключается: разбирает главная сессия, Haiku не поручать.

# Доработка: два списка вместо пар (просьба пользователя, 14 декабря)

В таблице оружия вместо колонки «Режим огня» две: «1-й режим» и «2-й режим». Формат `weapons.txt` прежний: `fire` и `fire2`, но теперь `fire2` может стоять **без** `fire`: первый режим остаётся своим. Это даёт и «одиночный, затвор ⇄ автомат» винтовкам.

## [x] О5. Установщик понимает `fire2` без `fire`
- Файл: `BF1-Bots-Extra/files/Weapons.cs` (CRLF, BOM, C# 5).
- Шаги:
  1. Классу `Rule` добавить `public bool OwnFirst;` с комментарием: the gun keeps its own first fire mode; functions whose first mode equals Number are left alone.
  2. `Translate`, строка `W`: до цикла по парам узнать, есть ли годный ключ `fire` (0, 2 или 3): `bool hasFire`. Правилу ключа `fire2` (замена `FireLogicTypeArray[..]`) и правилу `grow` ставить `OwnFirst = !hasFire`.
  3. Условие `grow`: `fire2` из 0, 2, 3 и (нет годного `fire` или `fire != fire2`).
  4. `GrowFireModes(byte[] original, int second, bool ownFirst)`: при `ownFirst` пропускать функции, у которых свой `FireLogicType` (поле читать из байт рядом с `FireLogicTypeArray`) равен `second`.
  5. `Run`: для правила с `OwnFirst` (не `grow`) из найденных мест убрать те `…FireLogic.FireLogicTypeArray[..]`, у которых `before["…FireLogic.FireLogicType"]` равен `Number`.
- Проверка: сборка; `weapons.txt` из строк: Gewehr98 `fire2=2`; WinchesterM1907 `fire2=2`; BARM1918 `fire2=3`; BerettaM1918 `fire=2 fire2=0`; MP18 `fire2=2` (меняется только вариант с очередью, у двух других автомат уже первый). Ожидается `weapon mod: 5 files`, без `skipped`. Мод из списка О1 до и после правки совпадает байт в байт.

## [x] О6. Две колонки в меню
- Файлы: `BF1-Bots-Extra/files/WeaponsMenu.cs` (LF, BOM, C# 5) и описания `README_RU.txt` (CRLF, BOM), `BF1-Bots-Extra/README_EN.txt` (LF, BOM), `BF1-Bots-Extra/README_ES.txt` (CRLF, BOM).
- Шаги, `WeaponsMenu.cs`:
  1. Колонки: `ColFire = 12`, новая `ColFire2 = 13`; в `ColKeys` в конец `"fire2"`; `ColWidths = { 190, 64, 76, 80, 64, 72, 72, 80, 64, 76, 84, 84, 126, 126 }`. Заголовки: `1-й режим огня / Fire mode 1 / Modo de fuego 1` и `2-й режим огня / Fire mode 2 / Modo de fuego 2`.
  2. `ModeName(1)`: `затвор / bolt / cerrojo` (длинное имя не помещается).
  3. Вместо `FireBox` метод `AddFireBoxes(Grid g, WeaponInfo w)`, он кладёт в строку два списка. Если `w.Fire` пуст, оба выключены, как сейчас.
  4. Обозначения: `main`, `second` (-1, если нет) — режимы игры; `f`, `f2` — сохранённые `fire`, `fire2` (-1, если ключа нет).
     - Первый список (коды): `main`, затем те из 0, 2, 3, что не равны `main`.
     - Второй список: `second` (при -1 это «нет»), затем те из 0, 2, 3, что не равны `second`; если `second` не -1, последним «нет» (код -1). Подпись «нет»: `нет / none / ninguno`.
  5. Показ: первый = `f < 0 ? main : f`. Второй = `f2 < 0 ? second : f2`; если `f2 >= 0` или `f >= 0`, и второй равен первому, то «нет».
  6. Сохранение, один общий метод от двух показанных кодов `a` (первый) и `b` (второй, -1 = «нет»): если `b == a`, то `b = -1`. Затем: `b == -1` и `second >= 0` → `fire = a`, `fire2 = a`; иначе `fire` = нет ключа, если `a == main`, иначе `a`; `fire2` = нет ключа, если `b == second`, иначе `b`. Исключение: у ствола, где в игре `main == second`, выбор первой строки в обоих списках — ни одного ключа.
  7. Если второй стал «нет» из-за совпадения, второй список сразу показывает «нет» (переставить `SelectedIndex`, от повторного входа закрыться флагом).
  8. Цвет текста списка: `Ui.Accent`, если выбран не режим игры, иначе `Ui.Text` (как у клеток с числами, см. `Paint`).
  9. Подсказка: у обоих списков в начале «В игре: …» с режимами игры, дальше прежний текст без слова «пара ⇄»: второй режим включается кнопкой режима огня из настроек управления игры (обычно V); затвор и звук остаются прежними; боты и новый второй режим в игре не проверены. На трёх языках.
- Описания: вместо «пара вроде …» сказать, что у ствола два списка, «1-й режим огня» и «2-й режим огня»; «нет» во втором — один режим. Про кнопку V и «не проверено» оставить.
- Не трогать: формат `weapons.txt`, другие клетки, `Ui.cs`.
- Проверка: сборка строкой `csc` из `START.bat` во временную папку, выход 0. Окно и выбор в списках проверяет главная сессия.

# Предупреждение о кнопке V (просьба пользователя, 14 декабря)

Проба О4 прошла: режим огня в игре переключается. Но у 15 стволов V уже меняет дальность прицела (75, 150, 300 м): Tankgewehr M1918 и 14 винтовок с затвором, все кроме «Russian 1895 (кавалерия)». Проверено в данных игры: у этих 15 есть `WeaponZeroingModifier`, у остальных 74 нет (у кавалерийской только пустой `WeaponZeroingComponentData`).

## [x] О7. Предупреждение в меню
- Файлы: `BF1-Bots-Extra/files/WeaponsMenu.cs` (LF, BOM, C# 5), `README_RU.txt` (CRLF, BOM), `BF1-Bots-Extra/README_EN.txt` (LF, BOM), `BF1-Bots-Extra/README_ES.txt` (CRLF, BOM).
- Шаги:
  1. `WeaponInfo`: поле `public readonly bool Zeroing;` с комментарием `The fire mode key (V) already changes the sight distance of this gun in the game (WeaponZeroingModifier).`; последний необязательный параметр конструктора `bool zeroing = false`.
  2. В каталоге добавить `, zeroing: true` после `fire: "…"` у Tankgewehr M1918 и у всех `"bolt"`, кроме `WinchesterM1895_Horse`. Всего 15 строк.
  3. `AddFireBoxes`: у ствола с `Zeroing` во втором списке перед каждым режимом, кроме «нет», ставить `⚠ `. Первый список не менять.
  4. Новый метод `private string ZeroingNote()`, через `Say`: «⚠ Кнопка V у этого ствола уже меняет дальность прицела (75, 150, 300 м). Второй режим огня будет на той же кнопке.» / «⚠ The V key already changes this gun's sight distance (75, 150, 300 m). The second fire mode will share that key.» / «⚠ La tecla V ya cambia la distancia de la mira de esta arma (75, 150, 300 m). El segundo modo de fuego usará la misma tecla.»
  5. Подсказка обоих списков у такого ствола: в конец с новой строки `ZeroingNote()`.
  6. `ShowStatus`: у такого ствола после обычного текста с новой строки `ZeroingNote()` цветом `Ui.Accent` (через `statusText.Inlines`: `Run`, `LineBreak`, `Run`). У других всё как было.
  7. `AddFireBoxes`, `pick`: после сохранения вызвать `ShowStatus(w)`.
  8. Подсказка и описания: второй режим в игре проверен, переключается. Убрать «новый второй режим не проверен», оставить «боты не проверены».
  9. `ColWidths`: две последние 126, 126 → 118, 134.
- Описания: одно предложение, что у винтовок с затвором и Tankgewehr кнопка V ещё и меняет дальность прицела, меню помечает такие стволы знаком ⚠.
- Не трогать: `FireToStore`, `FireShown`, `Weapons.cs`, `weapons.txt`.
- Проверка: сборка строкой `csc` из `START.bat` во временную папку, выход 0; `grep -c 'zeroing: true'` = 15.

# Класс «Джаггернаут» (просьба пользователя, 14 декабря)

Отдельный класс на экране высадки: вид и оружие Часового, плюс медицинский ящик, ящик патронов и сигнальная ракета для артобстрела. Почти полная неуязвимость: отдельный этап (Д5), решаем вместе с пользователем.

Что выяснено в данных игры (без запуска):
- Часовой каждой стороны это один файл `Gameplay/Kits/<сторона>Sentry` (12 штук). На файл ссылаются только список классов стороны (`Gameplay/Teams/BFTeamData_*`, поле `SoldierCustomization`, у проверенной Германии 12 записей) и сетевые списки (`NetworkRegistryAsset`, поле `Objects`) тех уровней, где он лежит. Значит, новый класс = копия файла + по одной записи в конец этих списков.
- Все три гаджета есть на каждой карте: `U_MedicBag` и `U_AmmoCrate` в общем наборе оружия, `U_FlareGun_Elite` на каждом уровне (её носит Лазутчик всех 12 сторон).
- У Часового три пустых места: гаджет 1, гаджет 2, второе оружие. Туда: ящик медика, ящик патронов, ракетница. Чужое элитное оружие во втором месте уже проверено в игре (`BF1-Elite-Swap`).
- Бот-мод выбирает ботам только первые 4 класса списка, запись в конце ботам не достанется.
- `.fbmod` заменяет файл целиком. Списки уровней меняет ещё `BF1-Bot-Elite-Deploy` (он свой на каждом ПК), список главного меню меняет `BF1-Custom-C96`. Поэтому мод Джаггернаута собирается **поверх включённых модов**: инструмент принимает их последними параметрами. Готовый файл одинаковым для всех быть не может.

Решения:
- Править исходные байты, как в `ExportCustomWeapon.cs`; через Frosty файлы не пересохранять.
- `UIKitIconId=kit.sentry` оставить: от него значок. `KitId` сначала оставили `sentry`, это было ошибкой, см. Д3а.
- Файлы Часового не менять.

## [x] Д1. Инструмент: 12 новых файлов класса
- Файл: `tools/src/ExportJuggernaut.cs` (создать; UTF-8 с BOM, CRLF, C# 5). Образец: `tools/src/ExportCustomWeapon.cs`. Пространство имён `ExportJuggernaut`.
- Запуск: `ExportJuggernaut.exe <frosty> <игра> <out.fbmod> [ранний.fbmod ...]`.
- Перенести из образца без изменений: `Program`, `Logger`, `Same`, `Ebx`, `Built`, в `Tool` методы `Need`, `Load`, `Get`, `Id`, `Current`, `Read`, `Values`, `Walk`, `Parse`, `FieldAt` и то, что им нужно. Код про C96, `UIWeaponMetaData` и `PatchPart` не переносить.
- Функции:
  - `static Guid NewGuid(string text)`: MD5 от UTF-8 строки `"BF1-Bots-Extra|" + text`, 16 байт в `new Guid(bytes)`. Так GUID одинаковы при каждой сборке.
  - `static int FieldPlace(Ebx file, List<int> starts, int index, IList classes, IList fields, object o, string name)`: место поля в данных. `X` = `FieldAt` для типа объекта. `FieldAt` уже возвращает смещение минус 8, поэтому у типа с `Alignment == 4` это `starts[index] + X`, иначе `starts[index] + X + 8`.
  - `static List<Built> Kits(AssetManager am)`: 12 копий, порядок сторон `AHU BOL FRA GER ITA OTM OTT RUS UK UKG UKM USA`. В `Built` добавить поля `public string Name; public Guid Root;`.
- Шаги для каждой стороны `F`, источник `Gameplay/Kits/<F>Sentry`, новое имя `Gameplay/Kits/<F>Juggernaut`:
  1. Нового имени и нового GUID в игре нет. Исходные байты: `Current` с пустыми списками.
  2. Корень (`before.RootObject`): строки `Name` → новое имя, `ShortName` и `LabelSid` → `ID_M_JUGGERNAUT`, `LongName` → `JUGGERNAUT SOLDIER`. Каждая через `AddString` и `WriteBytes` нового смещения в место поля. До записи проверить, что `StringAt(ReadU32(место))` равно тому, что прочитал Frosty.
  3. `Category` (uint32) 1 → 0. `AllowedAsClientAuthorative` (один байт) 0 → 1. Старые значения проверить.
  4. Три части `CustomizationUnlockParts`, искать по первому предмету списка `SelectableUnlocks` (имя файла через `am.GetEbxEntry(FileGuid).Name`):
     `Gameplay/Weapons/Common/NoGadget1` → добавить `Gameplay/Gadgets/Medic/Medicbag/U_MedicBag`;
     `Gameplay/Weapons/Common/NoGadget2` → добавить `Gameplay/Gadgets/Support/AmmoCrate/U_AmmoCrate`;
     `Gameplay/Weapons/Common/NoSecondaryWeapon` → добавить `Gameplay/Gadgets/Scout/FlareGun/U_FlareGun_Elite`.
     Каждая часть ровно одна, в списке ровно один предмет. Номер массива читать из места поля `SelectableUnlocks` (`ReadU32`) и сверить `Elements(номер, 4)` с ожидаемой ссылкой. Затем `Replace(номер, старая ссылка + новая)`. GUID корня предмета: `Id(am.GetEbx(entry).RootObject)`.
     Если один номер массива у двух частей общий, остановиться и сообщить.
  5. `DefaultSelectionIndex` этих трёх частей 0 → 1 (`WriteBytes`, сначала проверить старое значение 0). `UICategorySid` не менять, даже пустой (у Лазутчика так же).
  6. GUID корня: `ReplaceInData(старый, NewGuid("root|" + новое имя))`. GUID файла: `NewGuid("file|" + новое имя)`.
  7. `Save()`, перечитать, сравнить `Values` до и после. Разрешены только: `Name`, `ShortName`, `LabelSid`, `LongName`, `Category`, `AllowedAsClientAuthorative` корня и у трёх частей `DefaultSelectionIndex`, `SelectableUnlocks[1]`. Все они должны иметь новое значение, число объектов и номер корня прежние. Иначе `Need` с именем поля.
  8. Печать: `  <F>Juggernaut: ok (N changes)`; после всех `kits: 12`.
- `Run`: пока `Load`, `Kits`, печать. Мод ещё не писать.
- Не трогать: другие файлы `tools/src`.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 -Run "$env:USERPROFILE\Downloads\BF1-tools\run"` → `compiled 53, failed:` с пустым списком; затем из папки `run` запустить инструмент.
- Готово, когда: 12 строк `ok (12 changes)` и `kits: 12`.

## [x] Д2. Инструмент: списки, имя класса, запись мода
- Файл: `tools/src/ExportJuggernaut.cs` (изменить).
- Функции:
  - `static Built Append(EbxAssetEntry entry, string field, List<Built> added, List<FrostyMod> bases, List<string> names)`: байты через `Current(entry, bases, names)`; в конец списка `field` корня добавить внешние ссылки на `added` (`File`, `Root`). Поиск сохранённого массива и проверка как в `Registries` и `CheckAppended` образца, но добавиться может несколько записей. Прежние записи и остальные значения не меняются.
  - `static List<Built> Teams(...)`: все `BFTeamData`, в чьём `SoldierCustomization` есть ссылка на файл `<F>Sentry`; добавить `<F>Juggernaut`. Каждый из 12 классов должен попасть хотя бы в одну сторону. Печать: `  <имя стороны>: 12 -> 13`.
  - `static List<Built> Registries(...)`: все `NetworkRegistryAsset`, в чьём `Objects` есть ссылка на `<F>Sentry`. На каждый найденный `<F>Sentry` добавить `<F>Juggernaut`, порядок сторон как в Д1. Список целей искать в файлах игры, менять версию из `Current`. Проверка: сколько раз `<F>Sentry` встречается в списках, столько раз и `<F>Juggernaut`, и это число равно числу `Bundles` файла `<F>Sentry`. Печать: имя списка и что добавлено.
  - `static void Text(string frosty, string game)`: из образца; `ID_M_JUGGERNAUT` = `ДЖАГГЕРНАУТ`. До добавления проверить, что `GetString("ID_M_SENTRY")` непустая, и напечатать её.
- `Built` из `Kits` сейчас без `Entry`: запоминать в нём файл-источник `<F>Sentry` (`Entry = entry`), он нужен для ссылок и `Bundles`; после `AddEbx` заменить на новый.
- `Run`: как в образце: `AddEbx` для 12 новых файлов с `Bundles` их источника, `ModifyEbx` для списков, `WriteToMod`, `Replace`, перечитывание. `Title = "BF1 Juggernaut"`, `Version = "0.1"`. В конце `verified <файл>: N files, text, M bytes`.
- Не трогать: другие файлы.
- Проверка: сборка как в Д1, затем два запуска из папки `run`: без базовых модов и с базой `BF1-Bot-Elite-Deploy.fbmod` (вывод в `Downloads\BF1-tools\out-juggernaut\`). Оба кончаются `verified`. Для обоих `StructDiff.exe` и `ModList.exe`.
- Готово, когда: оба мода `verified`, в `ModList` 12 новых файлов, 12 сторон, списки уровней и текст; в моде с базой сохранились записи `BF1-Bot-Elite-Deploy`.

## [x] Д3. Пробный профиль
- Файлы: `tools/scripts/test-trial.ps1` (изменить; BOM, CRLF), `.gitignore` (LF).
- Шаги:
  1. `juggernaut` в `ValidateSet` и в таблицу `$mods`: `@('BF1-Juggernaut.fbmod')`; строка в описании вверху: `#   -Trial juggernaut a new class: Sentry with medical crate, ammo crate and flare gun (no .bat yet: run this script as administrator)`.
  2. В `.gitignore` после `BF1-Bot-Elite-Deploy.fbmod` добавить `BF1-Bots-Extra/files/mods/BF1-Juggernaut.fbmod`: он собирается на каждом ПК.
- Мод с базой `BF1-Bot-Elite-Deploy` кладёт в `files\mods` главная сессия.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial juggernaut -DryRun` → `check ok`; `Invoke-ScriptAnalyzer` без новых предупреждений.

## [x] Д3а. Свой `KitId`
Первая проба (14 декабря, пользователь): класс появился, высадка не зависла. Но обе вкладки подписаны «ЧАСОВОЙ», подсвечены обе и мерцают, арсенал показан от Часового. Вероятная причина: меню ищет класс по `KitId`, а он у обоих `sentry`. В `BF1OFFLINE.exe` слова `sentry` нет, значит, закрытого списка имён в программе нет. Ящик Часового на карте выдаёт класс по `KitOverride=sentry`, со своим `KitId` путаницы не будет и там.
- Файл: `tools/src/ExportJuggernaut.cs` (изменить; BOM, CRLF, C# 5).
- Функция: `Kit`. Шаги: 1) в `texts` добавить `{ "KitId", "juggernaut" }`; 2) в `expected` добавить `"o" + rootIndex + ".KitId"` → `juggernaut`; 3) до записи проверить `Need`, что старое значение `KitId` равно `sentry`; 4) в тексте мода `Version` `0.1` → `0.2`.
- Не трогать: `UIKitIconId`, остальные поля и файлы.
- Проверка: сборка `compiled 53, failed:` с пустым списком; запуск с базой `BF1-Bot-Elite-Deploy.fbmod`.
- Готово, когда: 12 строк `ok (13 changes)`, `kits: 12`, `registries: 33`, `teams: 13`, `verified BF1-Juggernaut.fbmod: 58 files, text, …`.

## [x] Д4. Проба в игре (делает пользователь, после его согласия на установку)
- Есть ли в выборе класса «Джаггернаут», значок, вид Часового, пулемёт.
- Все ли три вещи в руках, лечит ли ящик, даёт ли патроны, приходит ли артобстрел.
- Нет ли зависания на экране высадки и вылета; не превращается ли ящик Часового на карте в Джаггернаута (у них общий `KitId`).
- Две карты: Синай и любая другая.

## [x] Д5. Урон по Джаггернауту в 20 раз меньше, чем по Часовому
Просьба пользователя 14 декабря: «чтобы принимаемый урон был ещё меньше, чем у обычного часового». Обычного Часового не менять.

Как устроено: у здоровья солдата (`BFSoldierHealthComponentData`) есть вход `DamageMultiplier`; в `MpSoldier` на него подана постоянная 1 (из `Bayonet_Charge`). Подаём туда число из `MPSoldier_GameplayPrefab`: 0.05, если у солдата в руках **оба** ящика (медика и патронов; ни у одного обычного класса такого нет), иначе 1. Броня Часового остаётся и действует сверх этого.

- Файл: `tools/src/ExportJuggernaut.cs` (изменить; UTF-8 с BOM, CRLF, C# 5). Комментарии в коде по-английски, в стиле файла.
- Новые методы класса `Ebx`:
  - `public int AppendCopy(int index)`: копия любого **неэкспортированного** объекта после последнего, отдельной новой группой; возвращает номер нового объекта. `alignment`, `size` из `ClassTypes[ClassOfObject(index)]`; `starts = ObjectStarts()`; `total` = сумма счётчиков групп; если `index >= total` или объект лежит в экспортированных группах (первые `exportedGroups`), исключение. Длина тела: `alignment == 4 ? size - 8 : size`. Начало: `Up(dataStart + starts[total], alignment) - dataStart`, где `dataStart = BitConverter.ToInt32(header, 4) + strings.Length` (как в `ObjectStarts`). `data` растёт шагами по 16, как в `CopyLastGroupObject`. `groups.Add(new ushort[] { класс, 1 })`, `exportedGroups` не менять. Номера старых объектов не сдвигаются.
  - `public void SetElement(int array, int index, byte[] element)`: записать элемент массива на его старое место (`Arrays[array][0] + index * element.Length`), проверив, что `index` меньше числа элементов.
- Новые константы `Tool`: `DamageFactor = 0.05f`; имена `Gameplay/Characters/Soldiers/MPSoldier_GameplayPrefab`, `Gameplay/Characters/Soldiers/MpSoldier`; номера полей: выход Unlock `-1001694132`, событие перепроверки `223744783`, вход `Condition` = `0x6b535a76`, выход ConditionalFloat `-1399230854`, `DamageMultiplier` = `-1358903451`.
- `static Built Prefab(AssetManager am, List<FrostyMod> bases, List<string> names)`: байты через `Current`, `Parse`, `Ebx`, `ObjectStarts`, как в `Kit`. Указатель на свой объект хранится как «номер + 1» (u32). Искать всё по смыслу, не по номерам:
  1. Образец Unlock: единственный `UnlockEntityData`, у которого `UnlockGuids` = ровно два id корней `Gameplay/Weapons/FieldKits/ArmoredLMG/U_MaximMG0815` и `Gameplay/Weapons/FieldKits/VillarPerosa/U_VillarPerosa` (ожидается №105). Образец ConditionalFloat: первый `ConditionalFloatEntityData`. `InterfaceDescriptorData`: единственный.
  2. `unlock = AppendCopy(образец)`, `factor = AppendCopy(образец)`; затем заново взять `ObjectStarts()` и писать поля через `FieldPlace` (объект-образец из `before.Objects` годится как описание типа).
  3. Поля нового Unlock: `UnlockGuids` = новый массив `AddArray(номер массива образца, {id корня Gameplay/Gadgets/Medic/Medicbag/U_MedicBag, id корня U_AmmoCrate})`, элементы по 16 байт (`Guid.ToByteArray`), в поле пишется номер массива; `Logic` = `UnlockEntityLogic_AND` (число через `Enum.Parse` типа поля); `Flags` = `0x06000000 | (младшие 25 бит первых 4 байт NewGuid("flags|juggernaut unlock"))`. Остальное как у образца (`Realm_ClientAndServer`, `AllWeaponUnlocks`, `ContextPlayer=True`): проверить `Need`. Полный путь `U_AmmoCrate` уже есть в `Free`.
  4. Поля нового ConditionalFloat: `ValueIfTrue` = `DamageFactor`, `ValueIfFalse` = `1f`, `Realm` = то же число, что у образца Unlock (`Realm_ClientAndServer`), `Flags` = `0x18000000 | (25 бит от NewGuid("flags|juggernaut factor"))`.
  5. Корень: в конец `Objects` (элемент 4 байта) два указателя.
  6. `EventConnections`: копия записи, у которой `Target` = образец Unlock (она одна); меняется только `Target` на новый Unlock.
  7. `PropertyConnections`, две копии в конец: (а) копия записи «образец Unlock → `CompareBoolEntityData`» (`Flags` = 1): `Source` = новый Unlock, `Target` = новый ConditionalFloat, `TargetFieldId` = `Condition`; (б) копия записи «`OrEntityData` → `InterfaceDescriptorData`» (`Flags` = 17): `Source` = новый ConditionalFloat, `SourceFieldId` = `-1399230854`, `TargetFieldId` = `DamageMultiplier`.
  8. `InterfaceDescriptorData.Fields`: копия последней записи с `AccessType` = `FieldAccessType_Source` и пустым `Value` в конец, `Id` = `DamageMultiplier`. До правки убедиться, что такого `Id` в списке нет.
  - Размер элемента массива = `Size` типа этого элемента из списка классов (`Array.ClassRef`/имя типа элемента: `PropertyConnection`, `EventConnection`, `DataField`), место поля внутри элемента = `DataOffset` из описания типа элемента. Перед заменой сверить прочитанное из байтов с тем, что показывает Frosty (номер источника, номер цели, id поля), иначе `Need` с понятным текстом. Число элементов массива = числу элементов у Frosty.
- `static Built Soldier(AssetManager am, List<FrostyMod> bases, List<string> names, Guid prefab)`: `MpSoldier` из `Current` (основа у нас `BF1-Bot-Elite-Deploy`, она его меняет). Найти единственный `LogicPrefabReferenceObjectData` с `Blueprint` = файл `prefab` и единственную запись `PropertyConnections` с целью `BFSoldierHealthComponentData` и `TargetFieldId` = `DamageMultiplier`; проверить, что её источник сейчас `LogicPrefabReferenceObjectData` и `SourceFieldId` тоже `DamageMultiplier`; через `SetElement` заменить только `Source`. Больше ничего.
- Проверка значений в обоих методах: `Values(before)` против `Values(after)`. Старые значения все на месте (в `MpSoldier` ровно одно изменение: `Source` этой записи); новые ключи только у двух новых объектов и у новых хвостов `Objects`, `EventConnections`, `PropertyConnections`, `Interface.Fields`; у новых записей и объектов сверить каждое из перечисленных выше значений поимённо. Корень на том же месте, объектов в префабе +2, в `MpSoldier` столько же. `FileGuid` прежний.
- `Run`: после `teams` вызвать оба, напечатать `protection: MPSoldier_GameplayPrefab +2 objects, MpSoldier 1 change, factor 0.05`, добавить их в `changed` (дальше они идут общим путём `ModifyEbx` и `Replace`). Версия мода `0.3`, в описание добавить `and takes 20 times less damage than the Sentry`.
- Не трогать: наборы, списки, текст, другие файлы, папку игры, `files/mods`, git.
- Проверка:
  1. сборка `tools\build.ps1` → `compiled 53, failed:` пусто;
  2. из `%USERPROFILE%\Downloads\BF1-tools\run`: `.\ExportJuggernaut.exe . "<игра>" ..\out-juggernaut\check\BF1-Juggernaut.fbmod <репозиторий>\BF1-Bots-Extra\files\mods\BF1-Bot-Elite-Deploy.fbmod`.
- Готово, когда: 12 строк `ok (13 changes)`, строка `protection: …`, `verified BF1-Juggernaut.fbmod: 60 files, text, …`.

Итог 14 декабря: мод v0.3 собран, пробная установка `check ok`; в `MpSoldier` против `BF1-Bot-Elite-Deploy` отличаются ровно 2 байта. Пользователь подтвердил в игре: «всё работает».

Чего это не обещает (проверить в игре): огонь, газ, штык, таран техникой и падение могут идти мимо множителя. Если игрок сам уберёт один из ящиков в арсенале, останется только броня Часового.

## [x] Д6а. Установщик сам собирает Джаггернаута
Проверено вручную: исходник собирается ссылками установщика и работает с папкой Frosty Mod Manager (6 секунд). Сохранять у каждого файла его BOM и переводы строк.

- Файлы: `tools/src/ExportJuggernaut.cs` → `BF1-Bots-Extra/files/Juggernaut.cs` (`git mv`, второй копии не оставлять), `BF1-Bots-Extra/files/install.ps1`, `tools/scripts/test-trial.ps1`, `tools/scripts/makezip.py` (изменить).
- Шаги:
  1. `Juggernaut.cs`: `namespace ExportJuggernaut` → `namespace BotsExtraJuggernaut`; в шапке `Trial of a new class, the Juggernaut:` → `Builds the Juggernaut mod of the BF1 Bots Extra menu on the player's PC: a new class,`, в строке Usage `ExportJuggernaut.exe <frostyEditorDir>` → `Juggernaut.exe <frostyDir>`; в `ModSettings` `Version` → `1.0`, из `Description` убрать начало `Trial: a new class` → `A new class`. Логику не трогать.
  2. `install.ps1`, параметры: после `$Custom` добавить `[string]$Juggernaut = 'n'`.
  3. `install.ps1`, тексты рядом с `weapons`/`weaponsFailed` на трёх языках: `juggernaut` = `Собираю класс «Джаггернаут»...` / `Building the Juggernaut class...` / `Preparando la clase Juggernaut...`; `juggernautFailed` = `не удалось собрать класс «Джаггернаут» (см. строки выше)` / `could not build the Juggernaut class (see the lines above)` / `no se pudo preparar la clase Juggernaut (mira las líneas de arriba)`.
  4. `install.ps1`, список модов: сразу **после** цикла `foreach ($trial in …)` и **до** строки Sinai: `$juggernautMod = 'BF1-Juggernaut.fbmod'`; если `$Juggernaut -eq 'y'` и в `$mods` его нет, добавить в конец. Комментарий по-английски: мод собирается ниже поверх модов, стоящих до него (у него общие файлы с elite bots и C96), поэтому идёт после них.
  5. `install.ps1`, сборка: после блока `if ($customWeapons -or $freeTankRifle) {…}` и до `Write-Host $t.working` блок `if ($Juggernaut -eq 'y')` по образцу `Weapons.exe`: `csc` в `$work\Juggernaut.exe` из `Juggernaut.cs` (ошибка → `noBuild`); строка `$t.juggernaut`; удалить старый `mods\BF1-Juggernaut.fbmod` (`-ErrorAction SilentlyContinue`); аргументы `$Frosty, $Game, <files>\mods\$juggernautMod` и затем полные пути всех модов из `$mods`, стоящих **до** `$juggernautMod`, в том же порядке; `Push-Location $work`, запуск, код, `Pop-Location`; код не 0 → `juggernautFailed`.
  6. `test-trial.ps1`: у `juggernaut` в таблице `$mods` пустой список `@()`; в аргументы после `-Custom` добавить `'-Juggernaut', $(if ($Trial -eq 'juggernaut') { 'y' } else { Flag 'jugg' })`; `'-Extra', (…)` передавать, только если `$mods` не пуст (PowerShell 5.1 теряет пустую строку в аргументах). В `$stale` для пробы `juggernaut` сравнивать время `files\Juggernaut.cs` вместо времени мода.
  7. `makezip.py`: `files/Juggernaut.cs` в `names` после `files/Weapons.cs`; `BF1-Juggernaut.fbmod` в список «built on each PC».
- Не трогать: логику `Juggernaut.cs`, меню, `files/mods` руками, папку игры, `docs/`, git-коммиты.
- Проверка:
  1. `test-trial.ps1 -Trial juggernaut -DryRun` и `-Trial custom -DryRun` → `verified BF1-Juggernaut.fbmod: 60 files, text, …` (в первом) и `check ok` в обоих;
  2. `tools\build.ps1 -Run …` → `compiled 52, failed:` пусто;
  3. `Invoke-ScriptAnalyzer` на `install.ps1` и `test-trial.ps1`: новых предупреждений нет.
- Готово, когда: всё выше сошлось, `git status` показывает переименование и три изменённых файла.
- Итог: пробные установки (один Джаггернаут; с элитными ботами, C96 и Синаем; без Джаггернаута) → `check ok`; `compiled 52, failed:` пусто; анализатор: два новых `PSAvoidUsingWriteHost`, как в блоке оружия, оставлены.

## [x] Д6б. Галочка «Джаггернаут» в меню
Всё по образцу галочки `custom` (`c96`): где есть она, там появляется `juggernaut`.

- Файлы: `BF1-Bots-Extra/files/Menu.cs` (UTF-8 без BOM, CRLF), `BF1-Bots-Extra/files/Servers.cs` (LF), `README_EN.txt` (BOM, LF), `README_ES.txt` (BOM, CRLF). Переводы строк и BOM не менять.
- Шаги, `Menu.cs`:
  1. Поле `juggernaut` в списке `CheckBox`.
  2. После `eliteDeploy` и его подсказки: `juggernaut = Check("jugg", false, T("Класс «Джаггернаут»", "Juggernaut class", "Clase Juggernaut"));` и `Tip`:
     - ru: `Новый класс в выборе класса, рядом с остальными: вид и пулемёт Часового, медицинский ящик, ящик патронов и сигнальная ракета для артобстрела. Урона получает в 20 раз меньше, чем Часовой, пока при нём оба ящика. Обычный Часовой не меняется. Название видно только в русской игре.`
     - en: `A new class in the class choice, next to the others: the look and machine gun of the Sentry, a medical crate, an ammo crate and a flare gun that calls artillery. Takes 20 times less damage than the Sentry while it carries both crates. The usual Sentry does not change. Its name shows only in the Russian game.`
     - es: `Una clase nueva al elegir clase, junto a las demás: el aspecto y la ametralladora del Centinela, caja médica, caja de munición y pistola de bengalas que pide artillería. Recibe 20 veces menos daño que el Centinela mientras lleva las dos cajas. El Centinela normal no cambia. Su nombre solo se ve con el juego en ruso.`
  3. В карточке `elite`: `Ui.Stack(kits, eliteDeploy, juggernaut, eliteArmor, eliteBots, …)`.
  4. `Everything`: в сброс при `!on`. `CurrentOptions`: `Juggernaut = Ui.On(juggernaut)`. `Save`: `saved["jugg"] = YN(juggernaut)`.
  5. `Options`: поле `Juggernaut`; `Wanted`: `(Juggernaut ? ",jugg" : "")` сразу после `,c96`; `Code`: `.Replace(",jugg", "j")`; `InstallFlags`: `" -Juggernaut " + YN(Juggernaut)` после `-Custom`.
  6. `Store`: `YN(Juggernaut)` тринадцатым, в самый конец. `Parse`: предел длины 12 → 13, `Juggernaut = p.Length >= 13 && p[12] == "y"`; поправить комментарий над `Parse`.
- Шаги, `Servers.cs`: поле, `Ui.Toggle` с теми же тремя названиями, список подписок, `Ui.Stack` (после `eliteDeploy`), `Current`, `Display`.
- README: раздел «Juggernaut class (optional, off at first)» / «Clase Juggernaut (opcional, desactivado al principio)» сразу после раздела об элитных классах в выборе; 5–6 строк тем же смыслом, что подсказка, ширина строк как у соседей; последняя фраза: класс и защита проверены в игре / `Tested in game.` / `Probado en el juego.`
- Не трогать: `install.ps1`, `Juggernaut.cs`, `menu.ini`, папку игры, меню не запускать, git-коммиты.
- Проверка: сборка меню строкой `csc` из `START.bat`, но `/out:` во временную папку → код 0 без новых предупреждений; `git diff --stat` показывает только эти 4 файла и десятки, а не сотни строк.
- Итог: меню собирается (`csc` 0), `Parse`/`Store`/`Wanted`/`InstallFlags` проверены на 12 и 13 полях. Пользователь подтвердил в игре 14 декабря: после установки через меню класс появился.

# Переход на бот-мод v0.4 (решение пользователя, 14 декабря)

Что выяснено: `docs/NOTES.md`, раздел «Бот-мод v0.4». Общее правило для меню и скриптов:
- **Программа игры** = `bf1_no_drm.exe`, если он есть в папке игры, иначе `BF1OFFLINE.exe`. Старый файл после перехода остаётся рядом, поэтому порядок важен.
- **ИИ-патч есть**, только если нет `bf1_no_drm.exe` и есть `bf1bot.dll`. Файлы `bf1bot.dll` и `bf1bot_tweaks.ini` тоже остаются от v0.3, по ним одним судить нельзя.

## [x] П1. Копия v0.3
- `C:\Games\BF1_backup_v0.3` на ПК пользователя: программы, настройки ИИ-патча, `Patch`, `Core`, `Support`, `Data` без `*.cas` (65 ГБ), список размеров `data-files.tsv`, `hashes.tsv`. Файлы с данными EA и `license_cache.txt` не копировались.
- Проверено: 886 файлов, размеры совпали; у 8 главных совпали хеши. Сделана до загрузки обновления.

## [x] П2. Обновление и чистая v0.4 (пользователь)
- Сделано 14 декабря: игра обновлена до 5161504; `bf1_no_drm.exe`, `dinput8.dll`, `navigation.bf1pack`, `2042LSX.dll` скопированы в папку игры, хеши совпали; `CryptBase.dll` переименован в `CryptBase.dll.off` (вернуть имя перед пробой модов).
- Файл настроек бот-мода пользователь заменил сам; чистая v0.4 проверена в игре: «все работает отлично».
- Steam обновляет игру; файлы v0.4 копируются поверх; `CryptBase.dll` (загрузчик Frosty) на время пробы убрать, чтобы проба была чистой.
- Готово, когда: меню игры открылось, бой с ботами (`!setbot`) сыгран без вылета.

## [x] П3. Сверить данные игры (главная сессия)
- Итог: `Data` прежняя, кроме `initfs_Win32` (у `.cas` сверены размер и дата, не содержимое). В `Patch` файлов столько же (611), содержимое другое у 252: `layout.toc`, `globals`, `mpvehicles`, `persistence`, `ui`, файлы карт и их `.cas`. Значит, профили `ModData`, собранные на старой игре, не годятся: пересобрать все, кэши Frosty и `run` тоже. Откат на v0.3 по копии возможен: старые `Patch` и `Data\initfs_Win32` в ней есть.
- Сравнить `Data`, `Patch` с `data-files.tsv` и копией; узнать, изменились ли файлы данных.
- Frosty кэширует список файлов: кэш в `run\Caches` и у Frosty пересоздать, если данные изменились.
- Готово, когда: есть список изменённых файлов игры или вывод «данные те же».

## [x] П4. Второе имя программы
- Проверено: сборка меню, снимки окон, `test-watchdog`, PSScriptAnalyzer, `test-trial -DryRun` (`check ok`). Установка и запуск подтверждены в игре.
Проба 14 декабря: чистая v0.4 работает (подтвердил пользователь). `reports\runtime_*.log` она **не пишет**, поэтому сторож на ней не запускается.

- Файл `BF1-Bots-Extra/files/Menu.cs` (изменить):
  1) Рядом с `GameRunning` добавить:
     - `internal static bool NewBotMod(string game)` — `File.Exists(Path.Combine(game, "bf1_no_drm.exe"))`;
     - `internal static string GameExe(string game)` — `"bf1_no_drm.exe"`, если `NewBotMod(game)`, иначе `"BF1OFFLINE.exe"`;
     - `internal static bool HasBotMod(string game)` — есть любой из двух файлов;
     - `internal static bool HasAiPatch(string game)` — `!NewBotMod(game) && File.Exists(Path.Combine(game, "bf1bot.dll"))`.
  2) `FindGame`, `GameOk`: проверка через `HasBotMod`. Текст в `GameOk`: «где лежит bf1_no_drm.exe или BF1OFFLINE.exe» на трёх языках.
  3) `GameRunning`: добавить процесс `bf1_no_drm`.
  4) `Start`: запускать `GameExe(game.Text)`. `StartWatchdog`: сразу `return`, если `NewBotMod(game.Text)`; в комментарии сказать почему (v0.4 не пишет runtime-журнал).
  5) `FolderRow(… "BF1OFFLINE.exe")` и `Pick`: `need` может быть списком через `|`: для игры `"bf1_no_drm.exe|BF1OFFLINE.exe"`, папка годится, если есть хоть один файл из списка. В сообщениях и описании окна выводить `need.Replace("|", " / ")`. Строка папки Frosty работает как раньше.
  6) `EliteBotsReady`, видимость `behaviour` и `Options.ApplyPatch`: вместо проверки `bf1bot.dll` использовать `HasAiPatch` (класс меню назвать полностью; `TweaksPath` проверять как раньше).
  7) Если `NewBotMod(game.Text)`: галочка `eliteBots` скрыта (`Visibility.Collapsed`), иначе `Visible`. `CurrentOptions()`: `EliteBots = Ui.On(eliteBots) && !NewBotMod(game.Text)`. Сохранённое в `menu.ini` значение `ebots` не менять. В `PlayServer` сразу после проверок: `if (NewBotMod(game.Text)) options.EliteBots = false;`.
  8) Сборки модов, сделанные на другой версии игры, считать несделанными. `string GameBuild()` — значение `"build":"…"` из `<игра>\version.json` (Regex; нет файла или ошибка чтения — пустая строка). `void ForgetOldBuilds()`: если `GameBuild()` не пустая и не равна `Read("build", "")` — `saved["installed"] = ""`, удалить ключи `built.*` (как в `Uninstall`), `saved["build"] = GameBuild()`. Вызывать в `Changed()` сразу после `if (loading) return;` и в начале `PlayServer`.
- Файл `BF1-Bots-Extra/files/Servers.cs`: на v0.4 скрыть `eliteBots` так же, как в главном окне.
- Файл `BF1-Bots-Extra/files/install.ps1` (изменить):
  1) `Find-Game` и проверка папки: годится любой из двух файлов. Тексты `pickGame`, `noBotMod` на трёх языках: «bf1_no_drm.exe или BF1OFFLINE.exe».
  2) Запущенная игра: `Get-Process -Name bf1, BF1OFFLINE, bf1_no_drm`.
  3) `-EliteBots y`: `Stop-Install $t.noEliteBots` ещё и при наличии `bf1_no_drm.exe`.
  4) `2-play.bat`: сам выбирает программу при запуске. Строки: `set "EXE=BF1OFFLINE.exe"`, `if exist "%GAME%\bf1_no_drm.exe" set "EXE=bf1_no_drm.exe"`, `if not exist "%GAME%\%EXE%" goto missing`, запуск `"%GAME%\%EXE%"`; строка сторожа начинается с `if "%EXE%"=="BF1OFFLINE.exe" `.
- Файл `BF1-Bots-Extra/files/uninstall.ps1`: проверка папки и запущенной игры так же.
- Файл `tools/scripts/test-trial.ps1`: запущенная игра; выбор программы; сторож только для `BF1OFFLINE.exe`; профиль устарел (`$stale`) ещё и тогда, когда `$game\Patch\layout.toc` новее `$built`; на v0.4 передавать `-EliteBots n`.
- Не трогать: `BF1_*.bat` и `README_RU.txt` в корне, `README_*.txt`, `watchdog.ps1`, `files/mods`, `menu.ini`, `settings.json`, папку игры. Меню и игру не запускать. Не коммитить. Кодировку файлов и концы строк сохранить (в `.ps1` есть BOM).
- Проверка: 1) меню собирается строкой `csc` из `START.bat` с `/out:` во временную папку, вывод пустой; 2) `test-watchdog.ps1` → `watchdog test ok`; 3) `Invoke-ScriptAnalyzer -Severity Error,Warning` по трём `.ps1`: новых предупреждений нет (сравнить с `git stash` нельзя, сравнивать с `git show HEAD:<файл>` во временной папке); 4) `grep -rn "BF1OFFLINE" BF1-Bots-Extra/files tools/scripts` — каждое оставшееся место стоит рядом с `bf1_no_drm`.
- Пробную установку (`test-trial.ps1 -DryRun`) и вид окна проверяет главная сессия.

## [x] П5. Моды заново
- `GameDiff`: исходники всех файлов, которые меняют 22 мода, в новой игре те же (совпали SHA-1). Пересборка `.fbmod` не нужна, нужна только новая установка профиля.
- Осталось для пробы: `BF1-Elite-Armor` (автор v0.4 сам чинил броню элит: не удвоится ли защита).

## [ ] П6. Пробы в игре по одному моду (пользователь)
- [x] 14 декабря пользователь подтвердил «все моды работают». Установлены были: бесконечные патроны, Синай 8/9/8, больше наборов, элитные классы в выборе, броня элит ×2, настройка оружия, возрождение втрое, очки ×2. Вылетов (дампов) нет. README обновлены.
- [ ] На v0.4 ещё не пробовали: «Джаггернаут», кулдаун, «C96 Особый», погода, короткая сцена победы, свои настройки серверов.
- Журнал `reports\runtime_<pid>.log` v0.4 не пишет, сторож на ней выключен.

# Быстрая установка (просьба пользователя, 14 декабря)

Замер на ПК пользователя (Ryzen 7 7800X3D, SSD): установка 85 с, из них 68 с `Weapons.exe`, 5 с `Juggernaut.exe`, 12 с Frosty. `Offsets` в `Weapons.cs` ищет место числа перебором и на каждую попытку заново разбирает файл (Springfield: 31 с). Места можно взять из таблиц полей самого файла: на 53 файлах они совпали с перебором. Поле `$` (базовый класс) читается с того же начала объекта, его `DataOffset` не прибавлять. Не находятся только `Translate/Rotation/Scale`: в файле их нет, их считает Frosty.

## [x] У1. Место числа без перебора
- Файл: `BF1-Bots-Extra/files/Weapons.cs` (изменить)
- Шаги:
  1) В класс `Ebx` перед `public uint ReadU32(int at)` вставить готовые методы `Places`, `PlacesOf`, `Place` (текст в файле, названном в поручении, без изменений).
  2) В класс `Tool` после `FlagOffsets` добавить `static Dictionary<string, int> QuickPlaces(byte[] original, Dictionary<string, object> before, ICollection<string> wanted)`: берёт `new Ebx(original).Places()`, возвращает места только для `wanted`. Возвращает `null`, если: какого-то пути нет; байты файла по этому месту не равны `Bytes(before[путь])` (или место выходит за конец файла); два пути дали одно место; внутри было любое исключение.
  3) Туда же `static byte[] Patched(byte[] original, Dictionary<string, object> before, Dictionary<string, object> target, Dictionary<string, int> places, out EbxAsset result)`: перенести из `Run` проверку `places.Count == target.Count`, запись значений в копию, повторный разбор и обе проверки (`value count changed`, `wrong value of`); вернуть изменённые байты.
  4) В `Run`: сначала `QuickPlaces(original, before, target.Keys)`; если не `null`, вызвать `Patched` в `try`. Если `QuickPlaces` дал `null` или `Patched` бросил исключение, идти старым путём (`Offsets` + `FlagOffsets`, потом `Patched` без `try`) и напечатать `slow search: <имя файла>`. Остальное в `Run` и вывод `<имя>: N values` не менять.
- Не трогать: `Offsets`, `FlagOffsets`, `GrowFireModes`, правила, запись мода. Версия C# 5 (старый `csc`): без `out var`, `$""`, `?.`.
- Проверка: собрать строкой `csc` как в `install.ps1` с `/out:` во временную папку; вывод пустой.
- Готово, когда: собирается без ошибок. Сравнение модов и время проверяет главная сессия.

## [x] У2. Не собирать заново то, что не менялось
- Файл: `BF1-Bots-Extra/files/install.ps1` (изменить)
- Шаги:
  1) Текст `reused` на трёх языках: `Не менялось, беру готовое:` / `Not changed, using the ready one:` / `Sin cambios, se usa el ya preparado:`.
  2) `function Get-Sum($path)`: SHA256 файла (`Get-FileHash -LiteralPath`), пустая строка, если файла нет.
  3) `function Get-Ready($keyFile, $mod, [string[]]$inputs)`: `$keyFile` это текст: первая строка сумма готового мода или `none`, дальше строки `$inputs`. Вернуть `'none'`, если первая строка `none`, а остальные равны `$inputs`; `'ready'`, если остальные равны `$inputs` и первая равна `Get-Sum $mod` (мод есть); иначе `''`. Сравнивать строками, склеенными через перевод строки, с учётом регистра (`-ceq`).
  4) `function Save-Ready($keyFile, $mod, [string[]]$inputs)`: записать такой файл в UTF-8 (`[IO.File]::WriteAllLines`); нет мода — первая строка `none`.
  5) Общие строки: `$common = @("game $Game", "layout $(Get-Sum "$Game\Patch\layout.toc")", "frosty $(Get-Sum "$Frosty\FrostySdk.dll")")`, считать после проверки Frosty.
  6) Оружие. Строку 157 (удаление `$weaponsMod` в начале) заменить: удалять, только если мод не нужен (`-not ($customWeapons -or $freeTankRifle)`), после вычисления этих двух переменных. В блоке сборки: входные строки = `$common` + `source <сумма Weapons.cs>`, `settings <сумма weapons.txt>`, `base <имя $weaponsBase> <сумма>` (без базы `base`), `rifle $freeTankRifle`; файл ключа `$work\Weapons.key`. Если `Get-Ready` вернул не пусто: не компилировать и не запускать, напечатать `$t.reused` и имя мода. Иначе: удалить ключ и старый мод, собрать как сейчас, после успеха `Save-Ready`. Строку «Nothing differed…» оставить общей для обоих случаев.
  7) «Джаггернаут» так же: входные строки = `$common` + `source <сумма Juggernaut.cs>` + по строке `base <имя> <сумма>` на каждый мод до него, в том же порядке; ключ `$work\Juggernaut.key`.
  8) Вывод обеих программ пропускать через `Tee-Object -Variable` и не сохранять ключ, если в нём есть строка, начинающаяся со `skipped` или `error`: такая сборка неполная, в следующий раз её надо повторить. `$LASTEXITCODE` запоминать сразу после конвейера, как сейчас.
- Не трогать: список и порядок модов, `Apply.exe`, удаление профиля, `settings.json`, другие файлы. Сохранить BOM и концы строк. PowerShell 5.1.
- Проверка: `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1 -Severity Error,Warning`: ошибок нет, новых видов предупреждений по сравнению с `git show HEAD:BF1-Bots-Extra/files/install.ps1` нет. Установщик не запускать: это делает главная сессия.
- Готово, когда: разбор чистый.

## [ ] У3. Проверка (главная сессия)
- Мод оружия от старой и новой программы одинаков по содержимому: на настройках пользователя и на всех 89 стволах.
- Пробная установка (`-DryRun`) дважды: второй раз «беру готовое»; после правки настроек оружия собирается заново.
- Итог 14 декабря: содержимое модов старой и новой программы одинаково (настройки пользователя 67 файлов, весь каталог стволов 200 файлов, прицелы 13), `slow search` ни разу. `-DryRun`: 15 с со сборкой, 2 с без изменений, после правки настроек собирает заново.
- [ ] Настоящая установка: только пользователь, через меню.

# Выбор скорости возрождения (просьба пользователя, 14 декабря)

Галочка «Быстрое возрождение (втрое)» действует и на ботов (замер в `docs/NOTES.md`). Вместо неё список: как в игре, ×3, ×5, ×10. Множитель общий для игроков и ботов. Техника при любом ускорении остаётся ×3: чаще не пробовали, на Синае 8/9/8 она бы завалила карту. Значения: `n`, `y` (это ×3, чтобы старые настройки читались как раньше), `5`, `10`.

## [x] Р1. Список скоростей
Аргументы запуска по значению (одинаковы во всех трёх местах):
- `n`: ничего;
- `y`: ` -Server.SoldierRespawnTimeScale 0.33 -SyncedGame.ManDownTimeModifier 0.17 -Server.VehicleRespawnTimeScale 0.33` (ровно как сейчас);
- `5`: то же с `0.2` и `0.1`, техника `0.33`;
- `10`: то же с `0.1` и `0.05`, техника `0.33`.

1) `BF1-Bots-Extra/files/Menu.cs`, класс `Options`:
   - `Respawn` больше не `bool`, а `string Respawn = "n"`. Рядом `public static readonly string[] Respawns = { "n", "y", "5", "10" };` с комментарием, что `y` это ×3 и что действует и на ботов. `static string RespawnLevel(string value)`: само значение, если оно есть в `Respawns`, иначе `"n"`.
   - `InstallFlags`: `" -Respawn " + Respawn`. `Store()`: `Respawn` вместо `YN(Respawn)`. `Parse`: `RespawnLevel(p[4])`, в ветке старых 9 полей `RespawnLevel(p[7])`.
   - `LaunchArguments`: аргументы из таблицы выше; число солдат и `ManDownTimeModifier` выбираются по значению, техника `0.33`.
2) `Menu.cs`, главное окно: вместо `CheckBox respawn` поле `ComboBox respawn`, сделанное точно как `weather` (такой же `translate.Add` с `Ui.Fill`, `loading`, `SelectionChanged`, подпись шириной 130, `DockPanel respawnRow`, отступ сверху 8). Пункты: «как в игре» / "as in the game" / "como el juego"; «×3»; «×5»; «×10». Начальное значение `Read("respawn", "y")`. Подпись: «Возрождение» / "Respawn" / "Reaparición". Подсказка (`Tip`): «Во сколько раз быстрее возрождаются солдаты: вы и боты одинаково. В «Завоевании» обычно 15 секунд, при ×3 около 5. Техника при любом ускорении возвращается втрое быстрее. Применяется при нажатии «ИГРАТЬ».» и то же по-английски и по-испански. В `match` порядок: `quick, respawnRow, score, weatherRow`.
   - Свойство `string Respawn`, как `Weather`. `CurrentOptions()`, `Save()` используют его.
   - `Everything(true)`: если выбрано «как в игре», поставить ×3, более высокую скорость не менять; `Everything(false)`: «как в игре».
3) `BF1-Bots-Extra/files/Servers.cs`: так же список вместо галочки, как там сделан `weather` (подпись «Возрождение:» / "Respawn:" / "Reaparición:" шириной 200, строка после `quick`, перед `score`); убрать `respawn` из цикла галочек; `Current()` и `Display()` как у погоды.
4) `BF1-Bots-Extra/files/install.ps1`: `$Respawn` не из `n, y, 5, 10` считать `n` (как сделано для `$Sinai`); вместо `$fast` выбрать аргументы по таблице.
5) `tools/scripts/test-trial.ps1`: передавать установщику само значение `$ini['respawn']` (пустое — `n`), аргументы запуска по той же таблице.
- Не трогать: `menu.ini`, `settings.json`, README, другие файлы, `BF1_*.bat`. C# 5. Сохранить BOM и концы строк каждого файла. Меню, установщик и игру не запускать, не коммитить.
- Проверка: 1) меню собирается командой `csc` из `START.bat` с `/out:` во временную папку, вывод пустой; 2) `Invoke-ScriptAnalyzer -Severity Error,Warning` по двум `.ps1`: новых видов предупреждений нет; 3) `grep -n "Ui.On(respawn)\|YN(respawn)\|respawn.IsChecked\|\$fast"` по изменённым файлам пуст.
- Проверено: снимки окон, старые настройки (`y` читается как ×3), `2-play.bat`, `-DryRun`. ×5 и ×10 в игре не проверены.

# Понятная ошибка, когда Frosty не может создать ссылки (15 декабря)

У человека установка оборвалась на «Creating ModData»: три закрытых окна Frosty и «executor stopped early with code -1». Третье окно Frosty: "One ore more symbolic links could not be created, please restart tool as Administrator and ensure your storage drive is formatted to NTFS (not exFAT)." (опечатка "ore" у самого Frosty). Ссылки он делает через `run.bat` с `mklink`, запуская `cmd.exe` с `runas`. Мешают сторонний антивирус, «Контролируемый доступ к папкам», распаковка в OneDrive или путь со знаками `& % !`.

## [x] С1. Показать текст окон Frosty и подсказку при сбое ссылок
- Файлы: `BF1-Bots-Extra/files/Apply.cs` (изменить), `BF1-Bots-Extra/files/install.ps1` (изменить).
1) `Apply.cs`:
   - Добавить `using System.Windows.Controls;` и `using System.Windows.Media;`.
   - В класс `Tool`: `static bool linksFailed;` и функцию `static string DialogText(DependencyObject node)`: обходит дерево через `VisualTreeHelper.GetChildrenCount/GetChild` и собирает через пробел непустые `Text` всех `TextBlock` и `TextBox` (через `as`, C# 5: без `is X x`), результат `Trim()`.
   - В обработчике таймера вместо `Console.WriteLine("closed a Frosty dialog");`: `string said = DialogText(w);` печатать `"Frosty dialog: " + (said.Length > 0 ? said : w.Title)`; если `said.IndexOf("symbolic links could not be created", StringComparison.OrdinalIgnoreCase) >= 0`, то `linksFailed = true;`. Потом `w.Close();` как было.
   - После строки `Console.WriteLine("executor stopped early with code {0}", code);`: `if (linksFailed) return 3;` (иначе `return 1;` как было). Комментарий над ним: код 3 значит, что Frosty не смог создать символические ссылки, установщик показывает подсказку.
   - Комментарий в начале файла (строка Usage) дополнить: exit code 3 = symbolic links could not be created.
2) `install.ps1`:
   - В каждую из трёх таблиц (`ru`, `en`, `es`) сразу после строки `failed = ...` добавить `noLinks` и `linksHelp` (массив строк):
     - ru: `noLinks = 'Frosty не смог создать символические ссылки в папке игры. Обычно их запрещает антивирус.'`; `linksHelp = @('Что сделать:', '  1) Распакуйте архив в простую папку, например C:\BF1Extra: не в OneDrive и без знаков & % ! в пути.', '  2) Временно выключите сторонний антивирус. Если его нет: Безопасность Windows > Защита от вирусов и угроз > Управление защитой от программ-шантажистов > выключите «Контролируемый доступ к папкам».', '  3) Снова запустите START.bat и на запрос прав администратора нажмите «Да».')`
     - en: `noLinks = 'Frosty could not create symbolic links in the game folder. Usually an antivirus blocks them.'`; `linksHelp = @('What to do:', '  1) Unpack the archive into a simple folder, for example C:\BF1Extra: not in OneDrive and with no & % ! in the path.', '  2) Turn off a third-party antivirus for a while. If there is none: Windows Security > Virus & threat protection > Manage ransomware protection > turn off Controlled folder access.', '  3) Run START.bat again and press Yes when asked for administrator rights.')`
     - es: `noLinks = 'Frosty no pudo crear los enlaces simbólicos en la carpeta del juego. Normalmente los bloquea un antivirus.'`; `linksHelp = @('Qué hacer:', '  1) Descomprime el archivo en una carpeta sencilla, por ejemplo C:\BF1Extra: no en OneDrive y sin & % ! en la ruta.', '  2) Desactiva un rato el antivirus de terceros. Si no hay: Seguridad de Windows > Protección antivirus y contra amenazas > Administrar la protección contra ransomware > desactiva Acceso controlado a carpetas.', '  3) Vuelve a ejecutar START.bat y pulsa Sí cuando pida permisos de administrador.')`
   - Строку `if ($code -ne 0) { Stop-Install $t.failed }` после вызова `Apply.exe` заменить на две:
     `if ($code -eq 3) { Stop-Install ($t.noLinks + "`n" + ($t.linksHelp -join "`n")) }` и затем прежнюю `if ($code -ne 0) { Stop-Install $t.failed }`.
- Не трогать: `tools/src/Apply.cs`, другие файлы и другие вызовы `Stop-Install`. Сохранить BOM `install.ps1` и концы строк обоих файлов. Установщик, меню и игру не запускать, не коммитить.
- Проверка: 1) `Apply.cs` собирается той же строкой `csc`, что в `install.ps1` (ссылки на dll из `%USERPROFILE%\Downloads\Frosty-1.0.6.3\ModManager\FrostyModManager` и `Framework64\v4.0.30319`), `/out:` во временную папку: ошибок нет; 2) `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1 -Severity Error,Warning`: новых видов предупреждений против `git stash`-версии нет; 3) `powershell -NoProfile -Command "& { . { $t=$null }; [ScriptBlock]::Create((Get-Content BF1-Bots-Extra\files\install.ps1 -Raw)) | Out-Null; 'parse ok' }"` печатает `parse ok`.
- Готово, когда: всё выше выполнено, `git diff` касается только двух файлов.
- Проверено: сборка `csc`, `PSScriptAnalyzer` без новых предупреждений, `-DryRun` печатает «Frosty dialog: check» и `check ok`. На настоящем сбое ссылок не проверено.

# Не запускать Frosty, если ничего не изменилось (15 декабря)

Повторное «Установить» с теми же галочками каждый раз удаляет профиль `ModData\<pack>` и 12 с ждёт Frosty. Если список модов, их суммы, игра и Frosty те же, а профиль на месте, его можно оставить. Ключ: `files\work\Profile-<pack>.key` в том же формате, что `Weapons.key` (первая строка: сумма `ModData\<pack>\Patch\layout.toc` профиля, дальше входные строки).

## [x] У4. Пропуск шага Frosty
- Файл: `BF1-Bots-Extra/files/install.ps1` (изменить)
- Шаги:
  1) В три таблицы после строки `reused = ...` добавить `profileReused`: `'Моды и игра не менялись, оставляю прежнюю установку.'` / `'Mods and game not changed, keeping the previous install.'` / `'Mods y juego sin cambios, se mantiene la instalación anterior.'`
  2) После `Save-Ready` добавить `function Get-ProfileInputs($game, $frosty, $files, $pack, [string[]]$mods)`: возвращает массив строк `"game $game"`, `"pack $pack"`, `"layout <Get-Sum $game\Patch\layout.toc>"`, `"frosty $frosty <Get-Sum $frosty\FrostySdk.dll>"`, `"apply <Get-Sum $files\Apply.cs>"`, затем по строке `"mod <имя> <Get-Sum $files\mods\<имя>>"` на каждый мод в том же порядке. Комментарий: что входит и зачем (после обновления игры меняется `layout.toc`).
  3) Строку `if (-not $DryRun) { Remove-Profile $profileDir }` (перед `if ($mods.Count -gt 0)`) заменить на `if (-not $DryRun -and $mods.Count -eq 0) { Remove-Profile $profileDir; Remove-Item -LiteralPath (Join-Path $files "work\Profile-$pack.key") -ErrorAction SilentlyContinue }`.
  4) Перед `Write-Host ""` / `Write-Host $t.working` (вызов `Apply.exe`):
     - `$profileKey = Join-Path $work "Profile-$pack.key"`, `$profileInputs = Get-ProfileInputs $Game $Frosty $files $pack $mods` (уже после того, как `$mods` мог потерять `$weaponsMod`).
     - `$profileOld` читать как `$weaponsOld`. `$keep = (Test-Path -LiteralPath "$profileDir\Data") -and (Get-Ready $profileOld "$profileDir\Patch\layout.toc" $profileInputs) -eq 'ready'`.
     - Если `$keep`: `Write-Host ""`, `Write-Host $t.profileReused -ForegroundColor Cyan`, `Apply.exe` не запускать.
     - Иначе: если не `$DryRun`, удалить `$profileKey` (`-ErrorAction SilentlyContinue`) и вызвать `Remove-Profile $profileDir`; дальше прежний вызов `Apply.exe` и проверки кода без изменений.
  5) В блоке `if (-not $DryRun)` после проверки `layout.toc` (`Stop-Install $t.partial`): если `Apply.exe` запускался (не `$keep`), `Save-Ready $profileKey "$profileDir\Patch\layout.toc" $profileInputs`. Проверку `layout.toc` и копирование `CryptBase.dll` выполнять в обоих случаях, как сейчас.
- Не трогать: `Apply.cs`, список модов, сборку оружия и Джаггернаута, `2-play.bat`, `settings.json`, другие файлы. Сохранить BOM и концы строк (CRLF). PowerShell 5.1. Не коммитить, установщик не запускать.
- Проверка: `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1 -Severity Error,Warning`: новых видов предупреждений против `git show HEAD:BF1-Bots-Extra/files/install.ps1` нет; `git diff --stat` показывает только `install.ps1` (и `PLAN.md`), без замены всех строк.
- Готово, когда: разбор чистый. Пробный прогон делает главная сессия.
- Проверено 15 декабря: разбор без новых предупреждений (функция названа `Get-ProfileInput`), логика ключа на поддельной папке (то же — оставить; порядок, состав, содержимое мода, `layout.toc` игры или профиля, нет ссылки `Data` — собрать заново), `-DryRun` `check ok` за 2 с. Настоящая установка дважды подряд не проверена: это делает пользователь.

# Ссылки создаём сами, если Frosty не смогла (16 декабря)

Обращение № 3: в v1.6 снова «executor stopped early with code -1», а вместо текста окон напечатаны заголовки («Frosty Toolsuite», «Frosty Editor», «Frosty Editor»). По коду Frosty 1.0.6.3 (`FrostyModExecutor.cs`, 1285–1293) это сбой символических ссылок. Подсказка С1 не сработала: текст окна лежит в свойстве `Text` (`FrostyMessageBox.TextProperty`), а не в разметке. Проба `check` этого не поймала: у неё текст равен заголовку.
Найденная причина сбоя: Frosty запускает `cmd.exe /C "<папка work>\\run.bat"`. Проверено: если в пути скобки без пробела (`BF1-Bots-Extra(1)`, так называет повторную загрузку Firefox), `&`, `,` или `^`, команда не выполняется. Скобки вместе с пробелом, `!`, `%` работают. Та ли это причина у человека, неизвестно.
Второй раз Frosty создаёт ссылки в конце (неизменённые `.toc`/`.sb`) и результат НЕ проверяет: профиль может выйти неполным молча.

## [x] С2. `Apply.cs` создаёт недостающие ссылки
- Файл: `BF1-Bots-Extra/files/Apply.cs` (изменить). C# 5 (`csc` из .NET 4): без `is X x`, `$""`, `?.`, `out var`, `nameof`.
- Шаги, всё в классе `Tool`:
  1) Удалить `DialogText`, `CollectText` и ставшие лишними `using System.Windows.Controls;`, `using System.Windows.Media;`. Вместо них `static string DialogText(Window w)`: `return ((w.GetValue(Frosty.Controls.FrostyMessageBox.TextProperty) as string) ?? "").Replace("\r\n", " ").Trim();`.
  2) `internal sealed class MissingLink { public string Dest; public string Source; public bool Folder; }` (рядом с `Tool`).
  3) `internal static List<MissingLink> MissingBase(string game, string data)`: `game` оканчивается на `\`, `data` это папка профиля без `\` на конце. Папки `Data` и `Update` (`Dest = data\Data`, `Source = game + "Data"`), если `!Directory.Exists(Dest)`; `Update` добавлять, даже если её нет в игре: Frosty тоже делает такую ссылку и проверяет её. Затем каждый `*.cas` из `game + "Patch"` (`SearchOption.AllDirectories`), у которого нет файла по тому же относительному пути в `data\Patch`.
  4) `internal static List<MissingLink> MissingBundles(FileSystem files, string data)`: для каждого `files.SuperBundles` и расширений `.toc`, `.sb`: `source = files.ResolvePath(name + ext)`; пустой или несуществующий источник пропустить; `Dest = data\Patch\<name с \ вместо />ext`; добавить, если `!File.Exists(Dest)`.
  5) `internal static bool MakeLinks(List<MissingLink> links)`: для каждой записи создать папку `Path.GetDirectoryName(Dest)`, затем `CreateSymbolicLinkW` (`kernel32`, `CharSet.Unicode`, `SetLastError = true`, `[return: MarshalAs(UnmanagedType.U1)]`, флаг 1 для папки, 0 для файла). Не вышло: запомнить `Marshal.GetLastWin32Error()` и попробовать запасной способ: для файла `CreateHardLinkW(dest, source, IntPtr.Zero)`, для папки `cmd.exe` с аргументами `/D /S /C "mklink /J "<dest>" "<source>""` (`UseShellExecute = false`, `CreateNoWindow = true`, оба вывода перенаправить и прочитать, `WaitForExit`). Удачей считать `File.Exists`/`Directory.Exists(Dest)`. При первой неудаче напечатать `link failed: <dest> (symbolic link error <N>, <текст new Win32Exception(N).Message>)` и вернуть `false`. В конце напечатать `links made by the installer: <всего> (<сколько запасным способом> without symbolic links)` и вернуть `true`. Комментарий: жёсткая ссылка и junction не требуют прав администратора и ведут на те же файлы игры.
  6) Таймер: `string said = DialogText(w);` печатать как сейчас. Если `said` содержит `needs to generate symbolic links` (первая попытка Frosty не удалась), до `w.Close()` вызвать `MakeLinks(MissingBase(game, Path.Combine(game, "ModData", pack)))`: Frosty попробует ещё раз, проверит, что всё на месте, и продолжит. В `try/catch (Exception)`: напечатать `link failed: ` и `e.Message`, окно закрыть в любом случае. Проверка `symbolic links could not be created` остаётся.
  7) После `Run` (перед проверкой `layout.toc`): `if (!MakeLinks(...))` для `MissingBundles(App.FileSystem, data)`, только если список не пуст; при неудаче `return 3`.
  8) Пробное окно: `Frosty.Controls.FrostyMessageBox.Show("check of the dialog text", "check");`.
- Не трогать: `tools/src/Apply.cs`, `install.ps1`, остальное поведение. Концы строк файла сохранить, `sed -i` не использовать.
- Проверка: `csc` той же строкой, что в `install.ps1` (ссылки из папки Frosty), `/out:` во временную папку: ни ошибок, ни предупреждений. Программу не запускать, не коммитить.
- Готово, когда: собирается, `git diff` касается одного файла. Поведение проверяет главная сессия.
- Проверено 16 декабря: на поддельной игре (пути `game(1)`, `a & b, c^d`, без прав администратора, без папки `Update`) созданы все ссылки; на рабочем профиле недостающих 0, для пустого профиля список 404 = 402 `.cas` + `Data` + `Update`, как у Frosty. Не проверено: настоящий сбой Frosty от начала до конца и ветка с символическими ссылками (нужны права администратора).

# Мод без отдельной Frosty (16 декабря)

Люди не должны качать Frosty. Её лицензия (CC BY-NC-ND 4.0, п. 2a1A) разрешает бесплатно раздавать её «in whole or in part» без изменений и с указанием авторов. Нужны 11 файлов из 50 (15 МБ из 194), они лежат в `BF1-Bots-Extra/files/frosty/` вместе с `LICENSES.txt`. Проверено полной установкой 10 модов в поддельную папку игры: набор и целая Frosty дают 649 файлов одинакового размера; 3–16 файлов отличаются порядком записи, но и целая Frosty так же отличается сама от себя (7–13).

## [x] Ф1. Меню, установщик, архив и инструкции без выбора Frosty
Во всех файлах сохранить BOM и концы строк (см. `git ls-files --eol`), `sed -i` не использовать. C# 5, PowerShell 5.1.
1) `BF1-Bots-Extra/files/install.ps1`:
   - Параметр `$Frosty` убрать из `param`; после `$root = ...` добавить `$Frosty = Join-Path $files 'frosty'` с комментарием: 11 неизменённых файлов Frosty Mod Manager 1.0.6.3, см. `frosty\LICENSES.txt`.
   - Из трёх таблиц убрать `pickFrosty` и `version`, добавить `badFrosty`: ru `'файл Frosty пропал или повреждён. Распакуйте архив заново целиком. Если файл снова пропадёт, посмотрите журнал защиты антивируса. Файл:'`; en `'a Frosty file is missing or damaged. Unpack the whole archive again. If the file disappears again, look at the protection history of your antivirus. File:'`; es `'falta un archivo de Frosty o está dañado. Descomprime otra vez todo el archivo. Si vuelve a desaparecer, mira el historial de protección del antivirus. Archivo:'`. Текст `missing` (сейчас «в папке Frosty нет», нужен только для пробных модов) заменить: ru `'не найден файл'`, en `'file not found:'`, es `'no se encuentra el archivo:'`.
   - Выбор папки, `TrimEnd`, проверку пяти файлов и версии `FrostyModManager.exe` заменить: `$frostySums = [ordered]@{ ... }` (относительный путь → SHA-256 всех 11 файлов `.dll` из `files\frosty`, посчитать `Get-FileHash`); для каждого `if ((Get-Sum "$Frosty\$name") -ne $frostySums[$name]) { Stop-Install "$($t.badFrosty) files\frosty\$name" }`. Сразу после цикла снять с этих же проверенных файлов пометку «скачано из интернета»: `Unblock-File -LiteralPath`; комментарий: Windows ставит её при распаковке скачанного архива, а .NET не загружает такие библиотеки.
   - Комментарий в начале файла: `CryptBase.dll from your Frosty` → `CryptBase.dll from files\frosty`.
2) `BF1-Bots-Extra/files/Menu.cs`: убрать поле `frosty`, его строку в карточке «Папки», `FindFrosty()`, `FrostyOk()` и оба его вызова, передачу ` -Frosty`, сохранение `saved["frosty"]` (вместо него `saved.Remove("frosty")`, как у старых ключей). Остальное не менять. Убрать `using`, если стал лишним.
3) `tools/scripts/test-trial.ps1`: убрать `'-Frosty', $ini['frosty'],`.
4) `tools/scripts/makezip.py`: добавить в `names` `files/frosty/LICENSES.txt` и 11 `.dll` явным списком.
5) `README_RU.txt`, `BF1-Bots-Extra/README_EN.txt`, `BF1-Bots-Extra/README_ES.txt`: убрать пункт «Frosty Mod Manager версии 1.0.6.3» из нужного для установки; «вашим Frosty» → просто «установщик соберёт мод оружия»; «CryptBase.dll из вашего Frosty» → «CryptBase.dll (файл Frosty)». В конец каждого файла раздел об авторстве: мод использует 11 неизменённых файлов Frosty Toolsuite 1.0.6.3 (авторы: CadeEvs и участники, https://github.com/CadeEvs/FrostyToolsuite, лицензия CC BY-NC-ND 4.0, https://creativecommons.org/licenses/by-nc-nd/4.0/), скачивать Frosty отдельно не нужно, подробности в `files\frosty\LICENSES.txt`.
- Не трогать: файлы в `files/frosty`, `Apply.cs`, `Weapons.cs`, `Juggernaut.cs`, `.gitignore`, `PLAN.md`, `docs/`. Установщик, меню и игру не запускать, не коммитить.
- Проверка: 1) меню собирается командой `csc` из `START.bat` с `/out:` во временную папку, вывод пустой; 2) `Invoke-ScriptAnalyzer -Severity Error,Warning` по `install.ps1` и `test-trial.ps1`: новых видов предупреждений против HEAD нет; 3) `grep -rn "pickFrosty\|FrostyOk\|FindFrosty\|FrostyModManager" BF1-Bots-Extra tools/scripts --include=*.cs --include=*.ps1` пуст; 4) `git diff --stat` без замены целых файлов.
- Проверено 16 декабря: чистая распаковка архива с пометкой «скачано из интернета» на всех файлах и скобками в пути, `-DryRun` с 11 модами и настройками оружия `check ok` за 125 с; без `BF1SDK.dll` понятная ошибка; меню собирается, снимок верный; Защитник в архиве угроз не нашёл. Настоящая установка и игра не проверены.

---

# Редактор техники (просьба пользователя, 16 декабря)

Как «Настройки оружия», но для техники: окно пишет `files/vehicles.txt`, установщик собирает из него `BF1-Bots-Extra-Vehicles.fbmod` программой `files/Vehicles.cs` (та же замена байт на месте, что в `Weapons.cs`). Список машин, стволов, способностей и крыльев уже готов: `files/VehiclesCatalog.cs` (сделан главной сессией по файлам игры, **не править**). Разбор полей: `docs/VEHICLES.md`. Ни один мод из `files/mods` файлы техники не меняет, базового мода нет.

## Формат `files/vehicles.txt` (общий для всех задач)

UTF-8 без BOM, поля через табуляцию, числа с точкой. Второе поле — файлы игры через `;`. Ключ, которого нет, значит «как в игре».

```
V	<чертежи a;b>	hp=2000	parts=2	repair=2	regen=25	power=1.5	gear=1.3	turn=1.2	turret=2	boost=2	boosttime=2	crash=0.5
G	<файлы оружия a;b>	mag=12	rof=120	reload=2	bolt=2	heat=2	cool=2	penalty=0.5	damage=2	radius=1.5	speed=1.5
E	<файл способности>	cooldown=10	charges=3
P	<файлы крыльев a;b>	turn=1.5
```

## [x] Т1. Сборщик мода техники
- Файл: `BF1-Bots-Extra/files/Vehicles.cs` (создать: скопировать `files/Weapons.cs` командой `cp` и править копию; сам `Weapons.cs` не менять)
- Запуск: `Vehicles.exe <frostyDir> <gameDir> <vehicles.txt> <out.fbmod>` (базового мода нет).
- Оставить без изменений: `Program`, `Logger`, `Ebx`, `Load`, `Parse`, `IndexOf`, `Replace`, `Floats`, `Walk`, `Offsets`, `FlagOffsets`, `QuickPlaces`, `Patched`, `Bytes`, `Num`, `Add`, `Values`.
- Удалить всё про оружие пехоты: `FirstModeIs`, `FiringOf`, `GrowFireModes`, `Half55`, поле `Rule.OwnFirst`, строки `Z`/`F`/`A`/`W`, ключ `--free-tank-rifle`, `source`/базовый мод (исходные байты всегда из игры), правила `mag`-исключений не трогать (`mag` в `Wanted` остаётся).
- Переименовать: namespace `BotsExtraVehicles`, класс `Weapon` → `Patch1`; в `ModSettings` Title `"BF1 Bots Extra Vehicles"`, Description `"Vehicle settings chosen in the menu. Bots too."`; последняя строка вывода `vehicle mod: N files`. Шапку-комментарий переписать под новый формат.
- `Projectiles` оставить, но убрать из неё строку с `Console.WriteLine("no exploding projectile...")`.
- В `Wanted(Rule, ...)` добавить два вида: `"boost"`: `want = 1 + (now - 1) * rule.Number`; `"setpos"`: `if (now <= 0) continue; want = rule.Number;`.
- Новая `Translate`: для каждой строки разбить по `\t`, `assets = p[1].Split(';')` (пустые выкинуть), пары `key=value` из `p.Skip(2)`. Ниже `v` — число пары, «всем файлам» — цикл по `assets`, ×v = множитель.

  | Строка | Ключ | Правила (путь-regex, How, Number) |
  |---|---|---|
  | V | `hp` | factor = v / текущее значение `VehicleEntityData#<i>.FrontHealthZone.MaxHealth` **первого** файла списка (через `Values(am, assets[0])`, первый ключ по regex `^VehicleEntityData#\d+\.FrontHealthZone\.MaxHealth$`); всем файлам: `^VehicleEntityData#\d+\.((Front|Rear|Left|Right|Top)HealthZone\.MaxHealth|DisabledDamageThreshold|ClearDisabledDamageThreshold|LowHealthThreshold)$` mul factor, и `^HorseHealthComponentData#\d+\.MaxHealth$` mul factor |
  | V | `parts` | `^AngleDamageEntityData#\d+\.MaxHealth$` mul v |
  | V | `repair` | `^VehicleEntityData#\d+\.RepairRateModifier$` mul v |
  | V | `regen` | `^VehicleEntityData#\d+\.RegenerationRate$` set v |
  | V | `crash` | `^VehicleEntityData#\d+\.VelocityDamageMagnifier$` mul v |
  | V | `power` | `^CombustionEngineConfigData#\d+\.EnginePowerMultiplier$` mulpos; `^(JetEngineConfigData|PropellerEngineConfigData)#\d+\.ForceMagnitudeMultiplier$` mulpos |
  | V | `gear` (v > 0) | `^GearboxConfigData#\d+\.(ForwardGearRatios|ReverseGearRatios)\[\d+\]$` mul 1/v; `^GearboxConfigData#\d+\.(ForwardGearSpeeds|ReverseGearSpeeds)\[\d+\]$` mulpos v; `^CombustionEngineConfigData#\d+\.MaxReverseSpeed$` mulpos v |
  | V | `turn` (v > 0) | `^WheelConfig(Tracked)?Data#\d+\.SteeringSensitivity\[\d+\]\.SteeringSensitivity$` mul v; `^VehicleConfigData#\d+\.Input\.Yaw(InertiaInDuration|InertiaOutDuration)$` mulpos 1/v; `^TrackedSteeringConfig#\d+\.YawAsThrottleScale$` mul v |
  | V | `turret` | `^AimingAngularSpeedConstraintDataProviderEntityData#\d+\.AimingAngularSpeedConstraints\.(YawSpeed|PitchSpeed)$` mulpos v |
  | V | `boost` | `^JetEngineConfigData#\d+\.Boost\.ForwardStrength$` boost v |
  | V | `boosttime` | `^JetEngineConfigData#\d+\.Boost\.DissipationTime$` mulpos v |
  | G | `mag` | `\.MagazineCapacity$` mag v |
  | G | `rof` | `^FiringFunctionData#\d+\.FireLogic\.(RateOfFire|RateOfFireForBurst)$` set v |
  | G | `reload` (v > 0) | `^FiringFunctionData#\d+\..*\.(ReloadTime|ReloadTimeBulletsLeft|ReloadTimerArray\[\d+\])$` mulpos 1/v |
  | G | `bolt` (v > 0) | `\.BoltAction\.(BoltActionTime|BoltActionDelay)$` mulpos 1/v |
  | G | `heat` | v == 0: `\.OverHeat\.HeatPerBullet$` set 0; v > 0: то же mulpos 1/v |
  | G | `cool` | `\.OverHeat\.HeatDropPerSecond$` mulpos v |
  | G | `penalty` | `\.OverHeat\.OverHeatPenaltyTime$` mul v |
  | G | `speed` (v > 0) | `\.InitialSpeed\.z$` mulpos v |
  | G | `damage` | всем файлам строки **и** всем файлам из `Projectiles(am, asset)`: `^VeniceExplosionEntityData#\d+\.BlastDamage$` mul v; `^(BulletEntityData|MissileEntityData|GrenadeEntityData)#\d+\..*(StartDamage|EndDamage)$` mul v; `^(MissileEntityData|GrenadeEntityData)#\d+\.Damage$` mul v |
  | G | `radius` (v > 0) | файлам строки и файлам из `Projectiles(am, asset)`: только объекты взрыва с уроном. Взять `Values(am, file)`, найти ключи `^VeniceExplosionEntityData#(\d+)\.BlastDamage$` со значением > 0 и для каждого номера N добавить `^VeniceExplosionEntityData#N\.(BlastRadius|InnerBlastRadius|ShockwaveRadius)$` mulpos v |
  | E | `cooldown` | `^FiringFunctionData#\d+\..*\.ReloadTime$` setpos v |
  | E | `charges` | `\.MagazineCapacity$` mag v |
  | P | `turn` | `^WingPhysicsData#\d+\.FlapLift$` mul v |

  Ошибка в строке — как сейчас: `skipped line: ...` и дальше.
- Не трогать: `Weapons.cs`, `VehiclesCatalog.cs`, `install.ps1`, меню.
- Проверка (PowerShell, из корня репозитория; `$g` — папка игры, её даст главная сессия):
  ```powershell
  $run="$env:USERPROFILE\Downloads\BF1-tools\run"; $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $t="$env:TEMP\bf1veh"; New-Item -ItemType Directory -Force $t | Out-Null
  $refs=@("$run\FrostyCore.dll","$run\FrostySdk.dll","$run\FrostyModSupport.dll","$run\FrostyControls.dll","$fw\System.Core.dll","$fw\Microsoft.CSharp.dll","$fw\WPF\WindowsBase.dll","$fw\WPF\PresentationCore.dll","$fw\WPF\PresentationFramework.dll","$fw\System.Xaml.dll") | % { "/reference:$_" }
  & "$fw\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 "/out:$t\Vehicles.exe" $refs BF1-Bots-Extra\files\Vehicles.cs
  "V`tGameplay/Vehicles/GBR_MarkV/GBR_MarkV`thp=2000`tpower=1.5`ngear=" | Out-Null
  [IO.File]::WriteAllLines("$t\v.txt", [string[]]@("V`tGameplay/Vehicles/GBR_MarkV/GBR_MarkV`thp=2000`tpower=1.5","G`tGameplay/Vehicles/common/WeaponData/MarkV/GBR_MarkV_Sponson_Firing`treload=2`tdamage=2","E`tGameplay/Vehicles/common/EquipmentData/Vehicle_Equipment_1_TrackRepair_Trigger`tcooldown=5"))
  Push-Location $run; & "$t\Vehicles.exe" $run $g "$t\v.txt" "$t\v.fbmod"; Pop-Location
  ```
  Ожидается: компиляция без ошибок; в выводе три файла с `N values`, строк `skipped`, `error`, `slow search` нет; последняя строка `vehicle mod: 3 files`.
- Готово, когда: ожидаемый вывод получен.

## [x] Т2. Окно редактора
- Файл: `BF1-Bots-Extra/files/VehiclesMenu.cs` (создать по образцу `files/WeaponsMenu.cs`: те же `DarkWindow`, `GrowStack`, `Ui.*`, `Dialog`, та же палитра, тот же стиль кода и проверки клеток). Данные брать из `VehicleCatalog` (`files/VehiclesCatalog.cs`).
- `internal sealed class VehicleSettings`: `Load(string files)`, `Save(string files)`, `bool Empty`, `static string Signature(string files)` (как у `WeaponSettings`, по строкам `V G E P`), `int Count(string kind)` (сколько строк вида `"V"`, `"G"`, `"E"`, `"P"` с хотя бы одним значением). Хранит словарь `"V|<assets>"` → (ключ → значение), регистр ключей не важен. `Save` пишет строки в порядке каталога: Vehicles, Guns, Abilities, Wings; файл `vehicles.txt` в папке `files`, `UTF8Encoding(false)`.
- `internal sealed class VehiclesWindow : DarkWindow`, конструктор `(string files, int language)`, метод `ShowTab(int index)`. Заголовок: «Настройки техники» / "Vehicle settings" / «Ajustes de vehículos». Ширина тела 1282, как у оружия. Четыре вкладки:
  1. **Машины** / Vehicles / Vehículos. Сверху список «Класс:» (Все + `VehicleCatalog.Groups`), таблица `VehicleCatalog.Vehicles`. Колонки (ключ, заголовок ru / en / es, включена когда):
     - имя
     - `hp` ХП / Health / Vida — всегда
     - `parts` Узлы × / Parts × / Piezas × — `Parts`
     - `repair` Починка × / Repair × / Reparación × — всегда
     - `regen` Самолечение, ХП/с / Self heal, HP/s / Autocura, PV/s — всегда
     - `power` Мощность × / Power × / Potencia × — `Power`
     - `gear` Максималка × / Top speed × / Vel. máx. × — `Gear`
     - `turn` Поворот × / Steering × / Giro × — `Turn`
     - `turret` Башня × / Turret × / Torreta × — `Turret`
     - `boost` Форсаж: сила × / Boost power × / Turbo: fuerza × — `Boost`
     - `boosttime` Форсаж: время × / Boost time × / Turbo: tiempo × — `Boost`
     - `crash` Урон от ударов × / Crash damage × / Daño por choques × — `Crash`
  2. **Оружие техники** / Vehicle weapons / Armas de vehículos. Тот же список классов, таблица `VehicleCatalog.Guns`. Колонки: имя (ширина 230) | У кого / Used by / Lo usan (текст `Users[language]`, обрезается многоточием, полный в ToolTip, ширина 160) | `mag` Магазин — `Magazine != ""` | `rof` Выстр./мин — всегда | `reload` Перезарядка × — `Reload != ""` | `bolt` Затвор × — `Bolt` | `heat` Перегрев × — `Shots != ""` | `cool` Остывание × — `Shots != ""` | `penalty` Штраф перегрева × — `Shots != ""` | `damage` Урон × — `Damage` | `radius` Радиус взрыва × — `Blast` | `speed` Скорость снаряда × — `Damage`. (en/es перевести самому так же коротко.)
  3. **Способности** / Abilities / Habilidades. Без списка классов. `VehicleCatalog.Abilities`: имя (260) | У кого (600) | `cooldown` Кулдаун, с (130) | `charges` Зарядов (130).
  4. **Маневренность самолётов** / Plane handling / Manejo de aviones. `VehicleCatalog.Wings`: имя (300) | `turn` Поворот × (130). Под таблицей подсказка: «Крылья у самолётов общие на класс: число действует сразу на все самолёты строки.»
- Над таблицами подсказка `Ui.Note` (своя на вкладку 1 и 2):
  - 1: «Пустая клетка — как в игре. ХП и самолечение пишутся числом, остальное множителем: ×2 — вдвое больше, ×0,5 — вдвое меньше. Башня: ×2 — вдвое быстрее. Урон от ударов: 0 — не бьётся.»
  - 2: «Пустая клетка — как в игре. Перезарядка и затвор: ×2 — вдвое быстрее. Перегрев: ×2 — вдвое больше выстрелов до перегрева, 0 — без перегрева. Одно оружие может стоять на нескольких машинах: смотрите «У кого».»
- Значения в игре — в ToolTip клетки («В игре: 1000»): hp → `Health`, regen → `Regen`, mag → `Magazine`, rof → `Rate`, reload → `Reload` + « с», heat → «≈ » + `Shots` + « выстрелов до перегрева», cool → `Cool`, penalty → `Penalty` + « с», cooldown → `Cooldown` + « с», charges → `Charges`; у остальных «×1».
- Границы ввода (как `CheckValue`, запятая и точка): `hp` 1..10000000 целое; `regen` 0..100000; `mag` 1..1000 целое; `rof` 1..3000 целое; `charges` 1..100 целое; `cooldown` 0.5..600; `reload`, `bolt`, `cool` 0.1..10; `power`, `gear`, `turn`, `turret`, `boost`, `boosttime`, `speed`, `radius` 0.1..5; `parts`, `repair` 0.1..20; `heat`, `penalty`, `damage`, `crash` 0..10.
- Кнопки внизу как у оружия: «Сбросить всё» (вопрос через `Dialog`), «Сохранить», «Отмена»; красная клетка не даёт сохранить. Переключение класса не теряет введённое.
- Не трогать: остальные `.cs`, `START.bat`.
- Проверка: `powershell -NoProfile -Command "& $env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001 /target:library /out:$env:TEMP\bf1vehui.dll /reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll /reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll /reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll /reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll /reference:System.Core.dll /reference:System.Windows.Forms.dll BF1-Bots-Extra\files\Ui.cs BF1-Bots-Extra\files\Menu.cs BF1-Bots-Extra\files\Servers.cs BF1-Bots-Extra\files\Behaviour.cs BF1-Bots-Extra\files\WeaponsMenu.cs BF1-Bots-Extra\files\VehiclesCatalog.cs BF1-Bots-Extra\files\VehiclesMenu.cs"` — без ошибок (пустой вывод).
- Готово, когда: компилируется.

## [x] Т3. Кнопка в меню
- Файлы: `BF1-Bots-Extra/files/Menu.cs`, `BF1-Bots-Extra/START.bat` (изменить)
- Шаги: 1) в `START.bat` в строку `csc` после `"%DIR%\WeaponsMenu.cs"` добавить `"%DIR%\VehiclesCatalog.cs" "%DIR%\VehiclesMenu.cs"` (концы строк файла CRLF сохранить). 2) В `Menu.cs` в карточку «Техника» (комментарий `// Vehicles` в конструкторе `SettingsWindow`) добавить последней строкой кнопку `T("Настроить технику…", "Vehicle settings…", "Ajustar vehículos…")` и под ней `vehiclesNote`, в точности как `weaponSettings`/`weaponsNote` в карточке «Оружие»; метод `Vehicles()` по образцу `Weapons()`, открывает `VehiclesWindow`. 3) В `Changed()` заполнить `vehiclesNote`: пусто в настройках — «всё как в игре», иначе «изменено: машин N, оружия N, способностей N, крыльев N» (нулевые части не показывать; en/es так же). 4) В `Options`: поле `public string Vehicles = "";` рядом с `Weapons`; в `Wanted` в конец добавить `+ (Vehicles.Length > 0 ? ",v" + Vehicles : "")`; в `CurrentOptions()` `Vehicles = VehicleSettings.Signature(files)`; в `PlayServer` рядом с `options.Weapons = ...` строку `options.Vehicles = VehicleSettings.Signature(files);`. 5) В `Program.Main` ветка `--screenshot-vehicles` по образцу `--screenshot-weapons`.
- Не трогать: остальное поведение меню.
- Проверка: та же строка `csc`, что в `START.bat`, но с `%DIR%` = `BF1-Bots-Extra\files` и `/out:$env:TEMP\bf1menu.exe` — без ошибок.
- Готово, когда: компилируется.

## [x] Т4. Установщик и архив
- Файлы: `BF1-Bots-Extra/files/install.ps1`, `tools/scripts/makezip.py`, `.gitignore` (изменить)
- Шаги: 1) `install.ps1`, в `$texts` во все три языка: `vehicles` / `vehiclesFailed` («Собираю настройки техники...» / «не удалось собрать настройки техники (см. строки выше)»; "Building the vehicle settings..." / "could not build the vehicle settings (see the lines above)"; "Preparando los ajustes de vehículos..." / "no se pudieron preparar los ajustes de vehículos (mira las líneas de arriba)"). 2) Перед комментарием `# The Juggernaut is built below`: `$vehiclesFile` = `files\vehicles.txt`, `$vehiclesMod = 'BF1-Bots-Extra-Vehicles.fbmod'`, `$customVehicles` = файл есть и в нём есть строка `^[VGEP]\t`; если да — `$mods += $vehiclesMod`, если нет — удалить старый `mods\$vehiclesMod` (`-ErrorAction SilentlyContinue`). 3) Сразу после блока `if ($customWeapons -or $freeTankRifle) { ... }` сборки оружия (внутри `if ($mods.Count -gt 0)`) такой же блок сборки техники: ключ `work\Vehicles.key`, входы `@($common) + @("source <сумма Vehicles.cs>", "settings <сумма vehicles.txt>")`, компиляция `work\Vehicles.exe`, аргументы `$Frosty $Game $vehiclesFile $vehiclesModPath`, те же `Get-Ready` / `Save-Ready` / проверка `^(skipped|error)` / выброс из `$mods`, если файла мода нет. Базового мода и `rifle` нет. 4) `makezip.py`: добавить в `names` `files/VehiclesMenu.cs`, `files/VehiclesCatalog.cs`, `files/Vehicles.cs`; в список исключённых модов — `BF1-Bots-Extra-Vehicles.fbmod`. 5) `.gitignore`: рядом с `weapons.txt` добавить `BF1-Bots-Extra/files/vehicles.txt`, рядом с модом оружия `BF1-Bots-Extra/files/mods/BF1-Bots-Extra-Vehicles.fbmod`.
- Не трогать: остальные моды и их порядок. `install.ps1` сохранён с BOM, кодировку не менять. Сам установщик не запускать.
- Проверка: `powershell -NoProfile -Command "$e=$null; [void][Management.Automation.Language.Parser]::ParseFile((Resolve-Path BF1-Bots-Extra\files\install.ps1),[ref]$null,[ref]$e); $e.Count"` → `0`; `python -c "import ast,io; ast.parse(io.open('tools/scripts/makezip.py',encoding='utf-8').read())"` → пусто.
- Готово, когда: обе проверки проходят.

## [x] Т5. Проверка целиком (главная сессия)
- Мод со всеми строками каталога сразу: ни одного `skipped` / `slow search`, `StructDiff` без расхождений, значения перечитаны из мода.
- Снимки четырёх вкладок окна и главного меню.
- Пробная установка (`install.ps1 -DryRun`) в копии папки мода: `check ok`.
- В игре проверяет пользователь: пока не подтвердил — «не проверено в игре».

# Вес портированного оружия (просьба пользователя, 17 декабря)

Цель: полный набор Seven Weapons (7 пушек, 32 карты) вместо 4,89 ГБ мода и 5,1 ГБ профиля занимает около 0,23 ГБ и 1,1 ГБ; данные, которые получает игра, те же байт в байт. Разбор и форматы: `docs/PORTED-WEAPONS.md`, раздел «Уменьшение веса». Черновики на Python (пути этого ПК внутри, в git не класть): `ant-work`, путь в `CLAUDE.local.md`.

Решения:
- `.fbmod` остаётся без файлов карт (вырезка `extract-port.py --all`). Рядом лежит `<то же имя>.anim`: общий хвост и поправки карт.
- Файлы карт собирает наш инструмент **после** Frosty, прямо в профиле, как это делает сама игра: запись каталога «исходник + отличия». Через Frosty их не проводить: она пишет файл целиком.
- Файлы в `Patch` профиля бывают ссылками (символическими или **жёсткими**) на настоящие файлы игры. **Никогда не открывать существующий файл профиля на запись:** прочитать, записать новый рядом, удалить старый, переименовать.
- Игра не той версии (sha1 исходного файла карты не совпал): карту пропустить с понятной строкой, не портить.

## Общие форматы для В1–В3 (проверены на данных игры 17 декабря)

Все три задачи в одном файле `BF1-Bots-Extra/files/AntMaps.cs`, класс `Tool`, стиль C# 5 (старый `csc`: без `$""`, `?.`, `=>`-членов, `out var`). Каркас (`Main`, `Resolve`, `Logger`) взять из `tools/src/ModDump.cs`. `AssetManager` и `ResourceManager` **не загружать**: каталоги читаем сами.

**Каталог `cas.cat`**: 556 байт шапки, `NyanNyanNyanNyan` (16), u32 LE число записей `n` (@572), u32 LE число связей `k` (@576), с @580 `n` записей по 36 байт: sha1 (20), смещение u32, размер u32, 0 u32, номер `cas` u32; затем `k` связей по 60 байт: sha1 результата, исходника, отличий. Данные записи лежат рядом с каталогом в `cas_NN.cas` (`cas_01`, `cas_13`).
**Файл карты**: имя `res` = `animations/antanimations/.../<карта>_win32_antstate`. В `.sb` он стоит как: байт `0x07`, `name\0`, длина (varint), имя, `\0`, затем `0x10 sha1\0` + 20 байт, `0x09 size\0` + int64 LE, `0x09 originalSize\0` + int64 LE. То же имя есть у мелкого `ebx`: брать только запись с `originalSize` больше 10 000 000.
**Исходник (`base`) и отличия (`delta`)**: по sha1 карты найти связь в каталоге `<игра>\Patch\**\cas.cat`; файл отличий в том же каталоге, исходник в нём же или в каталогах `<игра>\Data`.
**Блок**: u32 BE длина распакованного, u16 BE код (`0x0970` LZ4, `0x0070` без сжатия; младшие 4 бита кода это старшие биты длины), u16 BE длина, данные.
**Запись отличий**: u32 BE, старшие 4 бита операция, остальное `k`. 0: `k` блоков исходника; 1: блок исходника с `k` вставками (u16 BE смещение, u16 BE пропустить, блок); 2: блок исходника с правками: u16 BE длина результата минус 1, затем `k` байт правок (u16 BE смещение в исходном блоке, u8 пропустить, u8 добавить, байты); 3: `k` новых блоков; 4: пропустить `k` блоков исходника. Рабочий разбор на Python: `op2.py` в `ant-work`.

## [x] В1. Упаковка: `.anim` из полного мода
- Файл: `BF1-Bots-Extra/files/AntMaps.cs` (создать).
- Запуск: `AntMaps.exe <run> <игра> @pack <полный.fbmod> <выход.anim>`.
- Функции:
  1) `static void LoadCats(string root, Dictionary<string, CasPlace> files, Dictionary<string, Link> links)`: все `cas.cat` под папкой; ключ sha1 в виде hex; `CasPlace { string Cas; long Offset; int Size; }`, `Link { string Cat; string Result, Base, Delta; }`.
  2) `static byte[] ReadPlace(CasPlace p)`: кусок файла, открытого только на чтение.
  3) `static Dictionary<string, string> FindMaps(string patchRoot)`: имя `res` → sha1 по всем `.sb` под `<игра>\Patch` (формат выше, только `/levels/` + `_win32_antstate` и `mp_` в имени).
  4) `static byte[] GamePlain(string sha1)`: `new CasReader(поток исходника, поток отличий).Read()`.
  5) `static List<Seg> FindSegs(byte[] source, byte[] wanted)`: перенос `segs` из `delta.py`; `Seg { int Dst; int Src; int Len; }`, `Src = -1` для вставки. Отрезки идут подряд и покрывают `wanted` целиком.
  6) `static void WriteAnim(...)` и `static AnimFile ReadAnim(string path)`.
  7) `static byte[] Rebuild(byte[] source, MapPatch patch)`: по отрезкам, вставкам и поправкам собирает файл мода.
- Источник карты = файл игры + хвост. Хвост = последние 14 113 160 байт `mp_amiens` из мода. Файлы мода: `FrostyMod`, `GetResourceData`, `CasReader` (как в `ModDump.cs`), читать по одной карте, не держать все в памяти.
- Формат `.anim` (`BinaryWriter`, LE): 8 байт `BF1ANIM1`; int длина хвоста; int длина сжатого; хвост (`DeflateStream`, `CompressionLevel.Optimal`); int число карт; для каждой: строка имени `res`, 20 байт sha1 файла игры, int длина файла игры, int длина файла мода, int длина сжатого тела, тело. Тело до сжатия: int число отрезков и по три int; int длина вставок и их байты; int число поправок; для каждой два varint (расстояние от конца прошлой, длина); затем байты всех поправок подряд. Отличия с промежутком до 1 одинакового байта объединять в одну поправку.
- Проверка самим инструментом: закрыть, перечитать `.anim` и для каждой карты сравнить `Rebuild` с файлом мода побайтно.
- Готово, когда: последняя строка `verified 32 of 32 maps`, `.anim` меньше 7 МБ (у черновика 5,85).

## [x] В2. Сборка отличий и проверка читателем Frosty
- Файл: `BF1-Bots-Extra/files/AntMaps.cs` (изменить).
- Запуск: `AntMaps.exe <run> <игра> @test <полный.fbmod> <файл.anim>`. В игру и профили не пишет.
- Функция: `static byte[] BuildDelta(byte[] baseBlob, byte[] gameDelta, byte[] gamePlain, byte[] wanted, List<Seg> segs)`.
- Шаги:
  1) разобрать `gameDelta` в единицы по одному блоку результата: операция 0 и 3 с `k` больше 1 разбить на `k` единиц; операция 4 своя единица без результата. У единицы: операция, исходные байты записи, блок исходника (распакованный), место в `gamePlain` (начало, длина), а для операций 0 и 2 массив происхождения: для каждого байта результата смещение в блоке исходника или -1, если байт новый;
  2) для единицы найти её участок в `wanted`: начало = место байта `start` по отрезкам, конец = место байта `start + len` (вставка перед этим байтом входит в единицу слева; у последней единицы конец = место конца `gamePlain`). Отрезки с `Src` за длиной `gamePlain` относятся к хвосту;
  3) если байты участка те же, что были: оставить единицу как есть;
  4) иначе для операций 0 и 2, если участок не длиннее 65 536: построить происхождение нового участка (перенести старое по отрезкам; вставленные байты и байты, не равные блоку исходника, = -1; смещения обязаны возрастать) и записать операцией 2: правка = (смещение, сколько пропустить, новые байты); пропуск или добавка больше 255 делятся на несколько правок подряд, следующая начинается там, где кончилась прошлая; куски исходника короче 4 байт между правками считать новыми байтами. Если правок больше 40 000 байт или смещение правки 65 536: писать как в шаге 5;
  5) операции 1 и 3, а также слишком длинные участки: новый блок операцией 3 (перед ним операция 4 с `k = 1`, если единица брала блок исходника: операции 0, 1, 2); участок длиннее 65 536 делить на блоки по 65 536;
  6) всё, что в `wanted` после последней единицы (хвост), операцией 3 блоками по 65 536;
  7) соседние операции 0, 3 и 4 одного вида объединить в одну с суммой `k`.
- Сжатие блока: `Utils.CompressFile(данные, null, ResourceType.Invalid, CompressionType.LZ4, 0)` (проверить сигнатуру отражением; на выходе уже блок с заголовком; вход не длиннее 65 536).
- Проверка: для каждой карты `new CasReader(исходник, отличия).Read()` равен файлу полного мода. Печатать по строке на карту: имя, размер игровых отличий, размер наших.
- Готово, когда: последняя строка `identical 32 of 32, deltas N MB`, N меньше 700.

## [x] В3. Запись в профиль
- Файл: `BF1-Bots-Extra/files/AntMaps.cs` (изменить).
- Запуск: `AntMaps.exe <run> <игра> @apply <папка профиля> <файл.anim>` и `... @check <папка профиля> <полный.fbmod>`.
- `@apply`, для каждой карты: 1) sha1 файла игры из `FindMaps` сравнить с записанным в `.anim`; не совпал: строка `skipped <карта>: the game file is different`, карту не трогать, код выхода в конце 2; 2) отличия через `BuildDelta`; sha1 отличий `D` = sha1 их байтов, sha1 результата `N` = sha1 от (20 байт исходника + 20 байт `D`); 3) в папке профиля `Patch` в каждом каталоге, где есть связь с результатом = файл игры: новый `cas_NN.cas` (номер на 1 больше наибольшего в папке; для нескольких карт одного каталога один общий файл), запись `D` в конец записей, связь (`N`, тот же исходник, `D`) в конец связей, счётчики; 4) во всех `.sb` профиля, где у этого имени `res` стоит sha1 файла игры: заменить sha1 на `N`, `size` на (старый `size` + размер хвоста, сжатого блоками), `originalSize` на длину файла мода. Длина `.sb` не меняется.
- Одинаковые карты (`mp_alps`, `mp_london`): одна запись и одна связь, `.sb` обе.
- **Безопасность.** Файлы профиля бывают символическими или жёсткими ссылками на файлы игры. Запись только так: прочитать весь файл, записать `<имя>.new`, `File.Delete(<имя>)`, `File.Move`. Ни одного `FileMode.Open` с правом записи. До работы проверить, что путь профиля содержит `\ModData\` или начинается с временной папки пользователя, и что это не `<игра>` и не `<игра>\Patch`. Папки `.cat` и `.sb` внутри профиля бывают ссылками на папки: если любая папка пути между профилем и файлом имеет `FileAttributes.ReparsePoint`, остановиться с ошибкой. Сначала собрать все новые данные, потом менять файлы.
- Повторный `@apply` на тот же профиль: карты, где в `.sb` уже стоит `N`, пропустить со строкой `already done`.
- `@check`: взять sha1 карт из `.sb` **профиля**, найти связь и отличия в каталогах **профиля**, исходник в каталогах профиля или `<игра>\Data`, собрать `CasReader` и сравнить с файлами полного мода.
- Проверка: на копии профиля во временной папке (готовит главная сессия, путь даст в поручении). Ожидается `@apply`: `applied 32 of 32 maps`; `@check`: `profile verified 32 of 32`; второй `@apply`: `already done` 32 раза.
- Готово, когда: всё выше и список (имя, размер, дата) файлов `<игра>\Patch` до и после одинаковый.

### Итог В1–В3 (17 декабря; в игре не проверено)
- `.anim` 5 939 620 байт вместо 4,66 ГБ, `verified 32 of 32 maps`.
- Отличия всех карт 622 МБ, `identical 32 of 32` (читатель Frosty против файлов полного мода).
- На копии профиля `BF1_Extra` без ссылок на игру: `applied 32 of 32 maps`, `profile verified 32 of 32`, повторный запуск ничего не меняет, чужая папка получает отказ. Отдельная сверка на Python: старые записи каталогов на месте, 18 новых `cas`, 31 связь (`mp_alps` и `mp_london` общая), 32 места в `.sb`, файлы `<игра>\Patch` прежние.
- К сборке нужен `/r:System.IO.Compression.dll`. На диске профиля нужен свободный 1 ГБ, в памяти около 2 ГБ.

## [x] В4. Установщик и проба
Имена: мод `X.fbmod` и анимации `X.anim` лежат рядом в `files/mods`. Пробные моды (делает главная сессия, в git не идут): `BF1-SevenWeapons-Small`, `BF1-ZK383-Small`.
1. `BF1-Bots-Extra/files/AntMaps.cs`: новый режим `@ready <файл.anim>` (только чтение). Загрузить каталоги и `FindMaps`, как в `Apply`; для каждой карты `.anim`: sha1 файла игры тот же, связь есть, исходник и отличия есть в каталогах и их `.cas` существуют. Не так: строка `skipped <карта>: the game file is different`. В конце `maps ready: N of M`; если N меньше M, код выхода 2. Строку добавить в шапку файла и в `usage`.
2. `BF1-Bots-Extra/files/install.ps1`:
   - тексты `ru`, `en`, `es` (после `juggernautFailed`): `anim` («Добавляю анимации оружия на карты...» / «Adding the weapon animations to the maps...» / «Añadiendo las animaciones de armas a los mapas...») и `animFailed` («не удалось добавить анимации оружия на карты (см. строки выше)» / «could not add the weapon animations to the maps (see the lines above)» / «no se pudieron añadir las animaciones de armas a los mapas (mira las líneas de arriba)»);
   - `Get-ProfileInput`: для каждого мода, рядом с которым есть `.anim`, строка `anim <имя> <сумма>`; если такие есть, ещё одна строка `antmaps <сумма AntMaps.cs>`. Без `.anim` список прежний до символа (ключи уже стоящих профилей не должны устареть);
   - ветка `else` (профиль собирается заново), **до** удаления старого профиля: собрать список `$anims` (полные пути `.anim` модов из `$mods` по порядку). Если он не пуст: собрать `AntMaps.exe` в `$work` той же строкой `csc`, что `Apply.exe`, плюс `/reference:$fw\System.IO.Compression.dll` (ошибка: `noBuild`), и для каждого файла из папки `$work` выполнить `AntMaps.exe $Frosty $Game '@ready' <файл>`; код не 0: `Stop-Install $t.animFailed`. Это делать и при `-DryRun`;
   - после успешного `Apply.exe`, только без `-DryRun`: строка `$t.anim` цветом Cyan, для каждого файла `AntMaps.exe $Frosty $Game '@apply' $profileDir <файл>` из папки `$work`; код не 0: `Remove-Profile $profileDir`, затем `Stop-Install $t.animFailed` (недоделанный профиль не оставлять: проба иначе запустит его).
3. `tools/scripts/test-trial.ps1`: пробы `sevensmall` (`BF1-SevenWeapons-Small.fbmod`, чистая, как `sevenweapons`) и `zk383small` (`BF1-ZK383-Small.fbmod`, с настройками меню, как `zk383`): строки в шапке, `ValidateSet`, таблица `$mods`, список чистых проб. В `$sources` добавить `.anim` этих модов, если файл есть, и тогда же `AntMaps.cs`.
4. `tools/scripts/makezip.py`: чужие моды в архив не класть: пропускать имена, где есть `SevenWeapons`, `BF1-SW-` или `ZK383`. `files/AntMaps.cs` добавить в `names` (установщик без него с `.anim` не работает).
- Не трогать: остальные режимы `AntMaps.cs`, `Apply.cs`, меню.
- Проверка: 1) `Invoke-ScriptAnalyzer` на оба `.ps1`: новых предупреждений против `git stash`-версии нет (сравнить с `git show HEAD:<файл>` во временном файле, сам `git stash` не делать); 2) `AntMaps @ready` → `maps ready: 32 of 32`; 3) `python -m py_compile tools/scripts/makezip.py`; архив не собирать.
- Пробу `-DryRun`, `-Reinstall` и установщик целиком исполнителю не запускать, это делает главная сессия.

### Итог В4 (17 декабря; в игре не проверено)
- `sevensmall` и `zk383small` с `-DryRun`: `maps ready: 32 of 32`, `check ok`; старая проба `behemoth` тоже `check ok`.
- Запись сборкой установщика (`files/work`, `files/frosty`) на свежую копию профиля: 71 с, до 1,9 ГБ памяти, `applied 32 of 32 maps`, `profile verified 32 of 32`. `<игра>\Patch` прежний.
- Моды: весь набор 219,5 + 5,9 МБ, ZK-383 45,9 + 5,9 МБ.
- `makezip.py` раньше положил бы в архив чужие моды из `files/mods`; теперь пропускает.
- Проба `sevensmall` не совсем чистая: настройки оружия и техники из меню (`weapons.txt`, `vehicles.txt`) ставятся и в ней, как в `sevenweapons`.

## [x] В5. Проба в игре (делает пользователь, после согласия на установку)
- Начать с `sevensmall` (сравнивать с `sevenweapons`, который работал правильно), потом `zk383small`.
- Карты: Amiens (обычная), Ballroom Blitz или Albion (перестроенные), Fort Vaux (большие игровые отличия).
- Смотреть: карта загружается, хват и перезарядка каждой пушки как в полном моде.
- Готово, когда пользователь подтвердил. После этого предложить удалить полный мод и старые пробные профили.

### Ход В5
- [x] `sevensmall`, 17 декабря: пользователь подтвердил «всё работает» (карты и пушки поимённо не назвал). Игра принимает наши записи «исходник + отличия». Профиль после игры: `profile verified 32 of 32`, `<игра>\Patch` прежний.
- Размер профиля 1351 МБ вместо 5122 (расчёт был 1,1 ГБ): новые `cas` 1005 МБ, изменённые `.sb` и каталоги 344 МБ. Данные пушек Frosty кладёт трижды (`mp_install`, `frontend_install`, `sp_prologue2_install`, по 131 МБ).
- [x] `zk383small` (с настройками меню), 17 декабря: пользователь подтвердил, что ZK-383 работает. Про Джаггернаута и элитные классы в этой пробе он ничего не написал. Профиль 986 МБ.
- Старые пробные профили удалять по именам: `uninstall.ps1 -Game <игра> -Only имя,имя` (проверено на поддельной папке: настоящие файлы, настройки и другие профили целы). `UNINSTALL.bat` без имён стирает все `BF1_Extra*`.

## [x] В6. Сжатие профиля средствами Windows (решение пользователя, 17 декабря)
- Файл: `BF1-Bots-Extra/files/install.ps1` (изменить). Только для профилей, где у мода есть `.anim`; основной профиль без таких модов не меняется.
- Функции (после `Remove-Profile`):
  1) `function Get-OwnFile($path)`: файлы под `$path\Patch` (`Get-ChildItem -LiteralPath ... -Recurse -File -Force`), которые не ссылки: без `[IO.FileAttributes]::ReparsePoint` и с `LinkType` не `HardLink`. Символические и жёсткие ссылки ведут на файлы игры, их сжимать нельзя. Возвращает `FileInfo`.
  2) `function Compress-Profile($path)`: полные пути из `Get-OwnFile` порциями по 20 передать в `"$env:WINDIR\System32\compact.exe" /c /exe:lzx /i /q <пути>` (вывод в `Out-Null`). Вернуть `$true`, если каждый код выхода 0, иначе `$false`.
- Вызов: в блоке `if (-not $DryRun)` сразу после строки с `$t.partial`, **до** `Save-Ready`: если хотя бы у одного мода из `$mods` рядом есть `.anim`, вывести `$t.compress` цветом Cyan и вызвать `Compress-Profile $profileDir`; при `$false` вывести `$t.compressFailed` цветом Yellow и продолжать (на игру не влияет). Так сжимается и уже стоящий профиль, который установщик оставил без пересборки: сжатые файлы `compact` пропускает сам.
- Тексты `ru`, `en`, `es` после `animFailed`: `compress` («Сжимаю профиль, чтобы он занимал меньше места...» / «Compressing the profile to save disk space...» / «Comprimiendo el perfil para ahorrar espacio...») и `compressFailed` («профиль не удалось сжать полностью: он займёт больше места, на игру это не влияет» / «the profile could not be fully compressed: it takes more space, the game is not affected» / «no se pudo comprimir todo el perfil: ocupa más espacio, el juego no se ve afectado»).
- Не трогать: остальное.
- Проверка исполнителя: разбор `[System.Management.Automation.Language.Parser]::ParseFile` без ошибок; `Invoke-ScriptAnalyzer` против `git show HEAD:`: новых предупреждений нет, кроме `PSAvoidUsingWriteHost` (так в файле выводятся все строки). Установщик не запускать.
- Проверка главной сессии: на копии профиля с жёсткой ссылкой на посторонний файл; `@check` после сжатия; на настоящем профиле только список `Get-OwnFile` (ни одной ссылки).

### Итог В6 (17 декабря; в игре не проверено)
- Копия профиля: 913 → 558 МБ за 12 с, содержимое файлов то же, `profile verified 32 of 32`, повторный запуск 0 с. Посторонний файл, подложенный жёсткой ссылкой, не сжат. Символическую ссылку без прав администратора подложить не удалось; на настоящих профилях `Get-OwnFile` берёт 133 из 641 и 215 из 668 файлов, ссылок среди них нет.
- Уже стоящие пробы сжимает `test-trial.ps1 -Trial <проба> -Reinstall`: профиль не пересобирается. Ожидание для `sevensmall`: 1350 → около 915 МБ.
- [x] Проба в игре 17 декабря: пользователь подтвердил «всё работает». `zk383small` тоже сжат: 986 → 619 МБ.

# Новые пушки рядом с настоящими и меню (решение пользователя, 17 декабря)

Основание: `docs/PORTED-WEAPONS.md`, «Можно ли добавить эти пушки как новые». Сначала одна ZK-383, остальные шесть и меню после подтверждения в игре.

## [x] Н1. Анимации ZK-383 под своим номером (главная сессия)
- `tools/scripts/ant-slots.py` + `tools/recipes/ant-zk383.txt`: ZK-383 под номером 104, Ribeyrolles (84) и остальные доноры полностью игровые, два новых ключа в таблице. Ключи добавлены и в файл главного меню (`frontend`), там они ведут на записи Ribeyrolles. `AntMaps.cs` теперь понимает и `frontend`.
- Проверено: `verified 33 of 33`, `identical 33 of 33, deltas 633 MB`, `maps ready: 33 of 33`; `.anim` 5,9 МБ. В игре не проверено.

## [x] Н2а. Файлы пушки с новыми ключами (главная сессия)
- `tools/scripts/port-keys.py`: `BF1-ZK383-Small.fbmod` → `BF1-ZK383-New.fbmod` (в чертеже два новых ключа, `u_ribeyrolles` убран).

## [x] Н2б. Новое оружие в меню, наборах и реестрах: `tools/src/ExportPortWeapon.cs`
- Файл: `tools/src/ExportPortWeapon.cs` (создать копией `tools/src/ExportCustomWeapon.cs`, `namespace ExportPortWeapon`). Делает `BF1-ZK383-Menu.fbmod`: новый `U_*`, 2 реестра, 12 наборов штурмовика, описание в меню, название. Чертёж пушки НЕ создаёт: он лежит в `BF1-ZK383-New.fbmod`.
- Запуск: `ExportPortWeapon.exe <run> <игра> <out.fbmod> <мод с изменённым U_Ribeyrolles> [earlier.fbmod ...]`; четвёртый аргумент это `BF1-ZK383-Small.fbmod`.
- Постоянные (вместо постоянных C96):
  - `SourceUnlock = "Xpack1/Gameplay/Weapons/Ribeyrolles/U_Ribeyrolles"`, `NewUnlock = "Xpack1/Gameplay/Weapons/Ribeyrolles/U_Port_ZK_383"` (та же длина), короткие имена `U_Ribeyrolles` → `U_Port_ZK_383`;
  - `UnlockFile = 1d98502c-c81d-a9e3-f620-a0e6b05776ed`, `UnlockRoot = 939479ad-c3bb-0e2d-de98-0e9e627f10f0`, `NewIdentifier = 910644255u`, `NewWeaponIdentifier = 3343449226u`;
  - `Magazine = 30`, `Magazines = 6`, `Rate = 720f`, `NameId = "ID_P_WNAME_PORT_ZK_383"`, `NameText = "ZK-383"`.
- Изменения против образца:
  1) убрать `Blueprint`, `PatchPart`, `Blocks`, `Signature`, `Find`, `Slot` и всё, что осталось без вызовов;
  2) `Unlock`: исходные байты взять не из игры, а из четвёртого аргумента (`Current(entry, new List<FrostyMod>{ source }, ...)`; имя в моде строчными, сравнение там уже без регистра). `ReplaceImports` не нужен: ссылка на чертёж `ports/zk383/weapon` уже стоит. Корневой id, `Identifier`, `WeaponIdentifier`, две строки и `FileGuid` меняются как в образце. `Before` для сверки это файл из четвёртого аргумента; ожидаемые отличия только `Name`, `DebugUnlockId`, `Identifier`, `WeaponIdentifier`;
  3) проверить, что `NonStreamedBlueprint` нового файла не ведёт ни на один файл игры (`am.GetEbxEntry(guid) == null`), и напечатать этот GUID;
  4) `Registries`, `Kits`, `CheckAppended`: те же, с новыми постоянными. Ожидание для наборов: ровно 12, все `*Assault`, строка `ID_M_SOLDIER_PRIMARY`; иначе ошибка;
  5) `Metadata`: образец это описание с `Identifier` игрового `U_Ribeyrolles` (2725309252; их должно быть ровно одно). У копии сменить `Name` и `UnlockName` (оба на `NameId`), `ItemIds`, `MagazineCapacity`, `NumberOfMagazines`, `RateOfFire`, `StatFireRate` (= `Rate`); у `UnlockName`, `NumberOfMagazines`, `StatFireRate` сверить смещения с тем, что читает Frosty, так же, как сделано для `MagazineCapacity`;
  6) `Text`: строку проверки `ID_P_WNAME_C96` оставить;
  7) `Run`: `AddEbx` только для `U_*` (в пакеты игрового `U_Ribeyrolles`), в моде должно быть `files.Count + 1` ресурсов; название мода `BF1 ZK-383 (menu)`, категория `Weapons`.
- Не трогать: `ExportCustomWeapon.cs` и остальные файлы.
- Проверка: 1) сборка строкой `csc` из `tools/build.ps1` (папка run: `CLAUDE.local.md`; собрать только этот файл); 2) запуск из папки run с выводом в свою временную папку, ожидается `verified BF1-ZK383-Menu.fbmod: 16 files, text, ... bytes` (1 + 2 + 12 + 1); 3) `StructDiff.exe` и `ModList.exe` на результат.
- Готово, когда: все три проверки прошли, файл мода лежит в `BF1-Bots-Extra/files/mods/BF1-ZK383-Menu.fbmod`.

## [x] Н3. Проба в игре: `test-trial.ps1 -Trial zk383new`
- Подготовлено 17 декабря: `verified BF1-ZK383-Menu.fbmod: 16 files`, повторная сборка даёт тот же файл; анимации на копии профиля `profile verified 33 of 33`; `-DryRun`: `check ok`. Проба идёт без настроек меню: C96 и Джаггернаут правят те же наборы и описания (собирать вместе: Н5).
- Картинка в меню и имя в сообщении об убийстве пока от Ribeyrolles.
- Проба 1 (17 декабря, в игре): карта загружается, Ribeyrolles цел, обе пушки в списке, текстуры ZK-383 верные. Анимаций у ZK-383 нет: новые ключи стояли не по порядку. Исправлено; `.anim` пересобран (`identical 33 of 33`, на копии профиля `verified 33 of 33`, `-DryRun`: `check ok`).
- Проба 2 (17 декабря, в игре): пользователь подтвердил, ZK-383 работает.
- Карта загружается; в меню штурмовика есть и Ribeyrolles, и ZK-383; у каждого своя модель, хват и перезарядка.
- Если игра не примет новые ключи: остановиться и показать пользователю выбор (оставить замену настоящих).

## [x] Н4а. Анимации и файлы всех семи пушек (главная сессия)
- Таблица `tools/recipes/port-weapons.txt` (номера, ключи, чертежи, имена, магазин, темп). `ant-slots.py`: `identical 33 of 33, deltas 638 MB`; `port-keys.py`: `BF1-SevenWeapons-New.fbmod` без семи замен.
- Номера 9 и 12: там заготовки самой игры, не брать.

## [x] Н4б. Мод меню для всех семи пушек: `tools/src/ExportPortWeapon.cs`
- Файл: `tools/src/ExportPortWeapon.cs` (изменить). Сейчас делает одну ZK-383 из постоянных; нужно читать `tools/recipes/port-weapons.txt` и сделать один мод на все строки.
- Запуск: `ExportPortWeapon.exe <run> <игра> <out.fbmod> <port-weapons.txt> <мод с изменёнными U_*> [earlier.fbmod ...]`.
- Строка таблицы: поля через пробел, `#` начинает комментарий; столбцы описаны в шапке файла; столбец 15 (имя в меню) до конца строки, в нём бывают пробелы.
- Класс `Weapon` (поля строки) и вычисляемое: `MD5("bf1-extra/<id>/unlock-file")` и `.../unlock-root` как hex → `new Guid(hex)`; `.../identifier` и `.../weapon-identifier`: первые 8 hex-цифр как `uint`. Для `zk383` должно выйти: `1d98502c-c81d-a9e3-f620-a0e6b05776ed`, `939479ad-c3bb-0e2d-de98-0e9e627f10f0`, `910644255`, `3343449226` (проверить `Need`). `NameId` = `"ID_P_WNAME_PORT_" + id` заглавными, для `zk383` оставить `ID_P_WNAME_PORT_ZK_383`.
- Шаги: 1) постоянные `SourceUnlock`, `NewUnlock`, `UnlockFile`, … сделать статическими полями текущей пушки, функция `Use(Weapon w)` их ставит; `NewUnlock` = папка `SourceUnlock` + столбец 10; короткие имена берутся из путей; длина старого и нового имени одинакова (`Need`); 2) словарь `working` (имя ресурса без регистра → байты): `Current` сначала смотрит в него, потом как сейчас; после каждой пушки результаты реестров, наборов и описания кладутся в `working`, так следующая пушка дописывает поверх; `Unlock` для своего `U_*` берёт байты только из мода (пятый аргумент), не из `working`; 3) `Kits`: класс из столбца 11 (`Assault|Medic|Support`) в регулярном выражении, слот `ID_M_SOLDIER_PRIMARY`, ровно 12 наборов на пушку; 4) `Metadata`: `Identifier` исходного `U_*` читать из игры, описание с ним должно быть ровно одно; если их больше или ноль, остановиться и описать; 5) `Text`: добавить все имена одной базой; 6) `Run`: в мод идут последние версии файлов: 7 новых `U_*` (`AddEbx`, пакеты исходного `U_*`), 2 реестра, 36 наборов, 1 описание = 46 файлов; `Replace` и конечная сверка по байтам как сейчас.
- Все `Need(...)` про «изменилось только добавленное» сохранить: они работают на каждом шаге против предыдущего.
- Название мода `BF1 seven ported weapons (menu)`, категория `Weapons`.
- Не трогать: остальные файлы; таблицу не менять.
- Проверка: 1) сборка одного файла строкой `csc` из `tools/build.ps1`; 2) запуск для всей таблицы: `verified ...: 46 files, text, ...`; 3) запуск для таблицы из одной строки ZK-383 (временная копия): новый `U_Port_ZK_383`, реестры, наборы и описание побайтно те же, что в `BF1-ZK383-Menu.fbmod` (сравнить выводом `ModDump`/`ModList` или размерами 16 файлов); 4) `StructDiff`, `ModList`.
- Готово, когда: проверки прошли, мод лежит в `BF1-Bots-Extra/files/mods/BF1-SevenWeapons-Menu.fbmod`.

## [x] Н4в. Проба `test-trial.ps1 -Trial sevennew`
- Подготовлено 17 декабря: `verified BF1-SevenWeapons-Menu.fbmod: 46 files`, повторная сборка даёт тот же файл, одна ZK-383 из нового инструмента побайтно та же, что проверена в игре; анимации на копии профиля `profile verified 33 of 33`; `-DryRun`: `check ok`. В игре не проверено.
- Особо смотреть MG42 и MP28: у Parabellum (90) и MP18 (19) в игре есть отдельные проверки по номеру (лента и конец стрельбы; руки при прицеливании), на новых номерах их нет.

- Проба 1 (17 декабря, в игре): пользователь подтвердил, что все семь пушек работают. Замечание: у шести пушек (кроме MG42) пропал коллиматор, и пуля идёт мимо мушки.
- Причина: в пакете `..._1p_bpb` у гнезда прицела `BelongsToUnlockAssetGuid` указывает на заменённый `U_*`, а у новых пушек свой GUID. Положение при прицеливании автор настроил под коллиматор.
- Исправлено в `port-keys.py` (решение пользователя: вернуть коллиматоры): GUID заменён на новый в шести пакетах, остальные файлы мода те же байт в байт.

## [x] Н4г. Проба 2 `sevennew`: коллиматоры
- 17 декабря, в игре: пользователь подтвердил, коллиматоры работают.

## [x] Н5. Меню: одна галочка на все семь пушек
- Сделано 17 декабря: меню собирается без ошибок; `install.ps1 -Seven y -DryRun` с настройками пользователя и Джаггернаутом, без C96 и с ним: `check ok`. 17 декабря пользователь подтвердил: всё работает.
Решения: галочка одна (общие таблицы мешей). Общие файлы с другими модами меню только у C96 (наборы санитара, реестры, описания) и у Джаггернаута (реестр; он собирается поверх модов до него). Поэтому два готовых мода меню: `BF1-SevenWeapons-Menu.fbmod` и `BF1-SevenWeapons-Menu-C96.fbmod` (сделан главной сессией: `ExportPortWeapon.exe` с `BF1-Custom-C96.fbmod` последним аргументом, `verified c96.fbmod: 46 files`). Моды чужие, есть только на этом ПК: без файлов галочки не видно.

- Файлы: `BF1-Bots-Extra/files/install.ps1`, `Menu.cs`, `Servers.cs`, `tools/scripts/test-trial.ps1` (изменить). Ключ в `menu.ini` и сохранении: `seven`; параметр установщика: `-Seven y|n`.
- Шаги:
  1) `install.ps1`: в `param` после `$Juggernaut` добавить `[string]$Seven = 'n'`. Сразу после строки `if ($Custom -eq 'y') { $mods += 'BF1-Custom-C96.fbmod' }` блок: при `$Seven -eq 'y'` имена `BF1-SevenWeapons-New.fbmod` и (при `$Custom -eq 'y'` `BF1-SevenWeapons-Menu-C96.fbmod`, иначе `BF1-SevenWeapons-Menu.fbmod`); если в `mods` нет любого из двух или `BF1-SevenWeapons-New.anim`, то `Stop-Install "$($t.missing) mods\<имя>"`; иначе добавить оба в `$mods` в этом порядке. Над блоком комментарий по-английски: зачем два варианта (the C96 mod changes the same Medic kits, registries and menu data) и что это чужой мод, которого нет в архиве.
  2) `Menu.cs`, класс `Options`: поле `Seven`; постоянная `public static readonly string[] SevenMods` с четырьмя именами (три `.fbmod` и `.anim`) и `public static bool SevenReady(string files)` (все четыре есть в `files\mods`). `Wanted`: `(Seven ? ",ported" : "")` сразу после `",c96"`. `Code`: `.Replace(",ported", "p")`. `InstallFlags`: ` -Seven ` сразу после `-Custom`. `Store()`: 14-е поле `YN(Seven)` в конце. `Parse`: до 14 полей, `Seven = p.Length >= 14 && p[13] == "y"`, комментарий дополнить.
  3) `Menu.cs`, окно: `CheckBox seven` рядом с `custom`; `Check("seven", false, ...)` с подписью и подсказкой (ниже); в карточке «Оружие» после `custom`; `Visibility` свёрнута, если `!Options.SevenReady(files)`; `CurrentOptions`: `Seven = Ui.On(seven) && Options.SevenReady(files)`; `Save`: `saved["seven"]`; `Everything(false)` снимает.
  4) `Servers.cs`: такая же галочка после `custom` во всех местах, где есть `custom` (поле, создание, список для `Edited`, стопка, сбор, показ), и такая же видимость.
  5) `test-trial.ps1`: передавать `'-Seven', $(if ($Trial -in 'custom', 'variants', 'zk383', 'zk383small') { 'n' } else { Flag 'seven' })` после `-Custom` (эти пробы меняют те же файлы).
- Подпись: RU «Семь новых пушек (ZK-383, MG 42 и другие)», EN `Seven new weapons (ZK-383, MG 42 and more)`, ES `Siete armas nuevas (ZK-383, MG 42 y más)`.
- Подсказка RU: «Новые пушки рядом с обычными, обычные не меняются. Штурмовик: ZK-383, Suomi KP/-31, MP 28, M1928A1, Type 2A. Санитар: AEK-971. Боец поддержки: MG 42. Бесконечные патроны и настройки оружия на них не действуют. Картинки в меню и имена в сообщениях об убийстве от других пушек. Названия видны только в русской игре.» EN и ES: тот же смысл (классы: Assault, Medic, Support; Asalto, Médico, Apoyo).
- Не трогать: `menu.ini`, файлы в `files/mods`, `makezip.py`, остальные файлы; ничего не коммитить, установщик без `-DryRun` не запускать.
- Проверка: 1) сборка меню строкой `csc` из `START.bat` с выводом во временную папку, без запуска: 0 ошибок; 2) `Invoke-ScriptAnalyzer` для `install.ps1` и `test-trial.ps1`: новых предупреждений нет (сравнить с `git stash`-копией во временной папке, сам stash не делать); 3) `tools/scripts/test-trial.ps1 -Trial sevennew -DryRun`: `check ok`.
- Готово, когда: все проверки прошли.

## [x] Н6. Семь пушек: бесконечный запас и настройки редактора при установке
Решение: файлов этих пушек нет в игре, они в `BF1-SevenWeapons-New.fbmod`. Второй мод с теми же новыми файлами не делаем (не проверено, как Frosty их сложит), а собираем при установке копию `New` с изменёнными чертежами: `BF1-SevenWeapons-Set.fbmod` и рядом `BF1-SevenWeapons-Set.anim` (копия `New.anim`). Остальные записи копии те же байт в байт.

- Файлы: `BF1-Bots-Extra/files/Weapons.cs`, `BF1-Bots-Extra/files/install.ps1` (изменить).
- `Weapons.cs`, новый запуск: `Weapons.exe <frosty> <игра> <weapons.txt> <out.fbmod> --ported <New.fbmod> [--unlimited]` (в шапке файла дописать). Без `--ported` всё как раньше.
  1) `static bool IsPorted(string asset)`: имя начинается с `gameplay/weapons/ports/` или `gameplay/weapons/smg/mp28_bfv/` (без учёта регистра).
  2) `Translate(am, file, bool ported)`: строки `W`, у которых `IsPorted(p[1]) != ported`, пропускать молча; при `ported` строки `Z`, `A`, `F` тоже пропускать. Обычный запуск передаёт `false`.
  3) Часть цикла в `Run`, которая из исходных байтов и правил одного файла делает `patched` и `result`, вынести без изменений в `static byte[] Change(string name, byte[] original, IEnumerable<Rule> rules, out EbxAsset result)`; `null`, если менять нечего. Строки вывода те же.
  4) Новое значение `How`: `"endless"`: в `Wanted` только значения больше 0, новое число -1. В `Change` ограничение `Math.Max(0, ...)` для этого правила не применять (иначе -1 станет 0). Сочетание с `mag` на других путях должно работать.
  5) `static int RunPorted(...)`: `FrostyMod` из `--ported`; при `--unlimited` для семи чертежей (постоянный массив: `gameplay/weapons/ports/{zk383,suomi,aek,mg42,m1928,type2a}/weapon`, `gameplay/weapons/smg/mp28_bfv/mp28`) правило `\.NumberOfMagazines$`, `endless`. Для каждого файла с правилами взять ресурс типа Ebx с этим именем (`Need`, что он есть), байты через `CasReader`, `Change`. Нет изменений ни в одном файле: `nothing to change`, файла нет, код 0.
  6) Запись: прочитать исходный `.fbmod` целиком. Шапка: длина таблицы записей @12 (int64), число блоков @20 (int32), потом по 16 байт на блок (смещение, размер), потом данные. Запись ресурса в шапке: тип 1 байт, номер блока int32, имя и нулевой байт, SHA-1 20 байт, размер распакованного int64. Место SHA-1 изменяемого файла найти поиском его текущей SHA-1 (`resource.Sha1`) в шапке (`Need`: место одно), проверить, что перед ним стоит имя ресурса с нулевым байтом, перед именем номер блока, а перед номером тип 1. В этот блок положить `Utils.CompressFile(patched)`, в шапку новую SHA-1 и длину `patched`; смещения всех блоков пересчитать. Остальные байты не менять.
  7) Проверка результата: открыть `FrostyMod`, число ресурсов прежнее; изменённые распаковываются точно в `patched`; у всех остальных имя и SHA-1 те же и блоки те же байт в байт. Печать `ported weapons: N files, verified`.
- `install.ps1`:
  1) В блоке `$Seven`: если `$Ammo -eq 'y'` или в `weapons.txt` есть строка `^W\t(gameplay/weapons/ports/|gameplay/weapons/smg/mp28_bfv/)`, то в `$mods` вместо `BF1-SevenWeapons-New.fbmod` идёт `BF1-SevenWeapons-Set.fbmod` (переменная `$sevenSet = $true`). Проверка наличия файлов `New.*` остаётся. Если `Set` не нужен, старые `Set.fbmod` и `Set.anim` удалить (`-ErrorAction SilentlyContinue`).
  2) После сборки мода оружия, до `$customVehicles`: если `$sevenSet`, собрать по образцу мода оружия: ключ `work\SevenWeapons.key`; входы: `$common`, сумма `Weapons.cs`, строки `weapons.txt` этих пушек (каждая отдельным входом `line ...`), сумма `New.fbmod`, `unlimited y|n`. Готово, значит «Не менялось, беру готовое». Иначе собрать `Weapons.exe` (та же строка `csc`), удалить старые, запустить, сохранить ключ по тому же правилу (`skipped|error`). Если `Set.fbmod` не появился, в `$mods` вернуть имя `New`. Если появился, скопировать `New.anim` в `Set.anim`, когда суммы разные.
  3) Надпись о сборке взять готовую (`$t.weapons`), ошибка `$t.weaponsFailed`.
- Не трогать: `Menu.cs`, `WeaponsMenu.cs`, `menu.ini`, `weapons.txt` пользователя (для проб своя копия во временной папке).
- Проверка: 1) сборка `Weapons.cs` строкой из `install.ps1` во временную папку; 2) обычный запуск с `weapons.txt` пользователя и базой `BF1-Unlimited-Reserve-Ammo.fbmod`: результат побайтно тот же, что даёт старая версия `Weapons.cs` из git; 3) запуск `--ported ... --unlimited` с пустым `weapons.txt`: 7 файлов, `verified`; 4) то же со строкой `W` для ZK-383 (`mag=60 rof=900 recoil=0.5 fire2=0`, sway `gameplay/weapons/ports/zk383/gunsway`) и MG42 (`heat=0 fire2=0`, sway `gameplay/weapons/ports/mg42/gunsway`): изменённые файлы содержат эти значения; 5) `install.ps1 ... -Ammo y -Seven y -DryRun`: `check ok`, повторный запуск берёт готовое; 6) PSScriptAnalyzer без новых предупреждений.
- Готово, когда: все проверки прошли.

## [x] Н7. Семь пушек в редакторе оружия
- Файлы: `BF1-Bots-Extra/files/WeaponsMenu.cs`, `Menu.cs` (изменить).
- `WeaponCatalog`: новый вид `ported` последним в `Kinds`, название «Новые пушки» / `New weapons` / `Armas nuevas`; семь строк в конце `Weapons`:

| Имя | Asset | Sway | Магазин | Темп | Скорость | Прочее |
|---|---|---|---|---|---|---|
| ZK-383 | `gameplay/weapons/ports/zk383/weapon` | `gameplay/weapons/ports/zk383/gunsway` | 30 | 720 | 495 | fire `2\|0` |
| Suomi KP/-31 | `gameplay/weapons/ports/suomi/weapon` | `.../suomi/gunsway` | 50 | 770 | 330 | fire `2\|` |
| MP 28 | `gameplay/weapons/smg/mp28_bfv/mp28` | `gameplay/weapons/smg/mp28_bfv/mp28_gunsway` | 30 | 670 | 345 | fire `2\|` |
| M1928A1 | `gameplay/weapons/ports/m1928/weapon` | `.../m1928/gunsway` | 50 | 720 | 330 | fire `2\|` |
| Type 2A | `gameplay/weapons/ports/type2a/weapon` | `.../type2a/gunsway` | 50 | 1028 | 315 | fire `2\|` |
| AEK-971 | `gameplay/weapons/ports/aek/weapon` | `.../aek/gunsway` | 31 | 900 | 580 | fire `2\|0` |
| MG 42 | `gameplay/weapons/ports/mg42/weapon` | `.../mg42/gunsway` | 250 | 981 | 740 | heat, fire `2\|` |

  Пуля одна, затвора и взрыва нет.
- Окно: если `!Options.SevenReady(files)`, вид и строки `ported` не показывать (ни в списке классов, ни в «Все»); `Save` их настройки сохраняет как есть.
- `Menu.cs`: в `Wanted` и `Code` `,ported` заменить на `,ported2` (старая установка без бесконечных патронов должна попросить «Установить»). Подсказка галочки: вместо «Бесконечные патроны и настройки оружия на них не действуют.» написать «Бесконечные патроны и настройки оружия действуют и на них (в настройках: класс «Новые пушки»).» и то же на EN и ES.
- Проверка: сборка меню строкой `csc` из `START.bat` во временную папку, 0 ошибок.
- Проверено 18 декабря: копия папки с настройками пользователя и строками ZK-383, MG 42, MP 28, бесконечные патроны, Джаггернаут: `ported weapons: 8 files, verified`, `check ok`, второй запуск берёт готовое. **В игре не проверено.**

## [x] Н8. Гранатомёт медика в редакторе оружия
- Файл: `BF1-Bots-Extra/files/WeaponsMenu.cs` (изменить). Больше ничего не трогать: `install.ps1` и `Weapons.cs` уже собирают строки `W` с пустыми файлами раскачки (так собран проверенный в игре `tools/recipes/medic-riflegl.txt`).
- Шаги:
  1) `WeaponCatalog.Kinds`: вставить `"gadget"` перед `"ported"` (`ported` должен остаться последним). В `KindNames` на том же месте: `new[] { "Гаджеты", "Gadgets", "Gadgets" },`. Комментарий над `Kinds` дополнить: `gadget (medic rifle grenades)`.
  2) В `Weapons` перед комментарием `// Seven new guns` вставить комментарий `// Medic rifle grenade launcher: firing files only (no sway file); mag, rate, reload and fire mode only.` и три строки:
     `new WeaponInfo("gadget", "Винтовочная граната медика: осколочная", "Gameplay/Gadgets/Medic/RifleLauncher/Frag_Firing", "", "1", "299", 1, false, "", fire: "0|"),`
     то же с именем `…: фугасная` и `HE_Firing`, с именем `…: дымовая` и `Smoke_Firing`.
  3) `BuildRow`: в цикле `ColMag..ColPellets` к условию `editable` добавить `&& (w.Kind != "gadget" || key == "mag" || key == "rof" || key == "reload")`. Перегрев и взрыв уже выключены (`heat=false`, `blast=""`).
- Не трогать: остальные строки каталога, `Save`/`Load`, `Menu.cs`, `install.ps1`.
- Проверка: сборка меню строкой `csc` из `START.bat` (строка 8) с `/out:` во временную папку, 0 ошибок и 0 новых предупреждений.
- Готово, когда: меню собирается; в классе «Гаджеты» три строки, у них открыты только «Магазин», «Выстр./мин», «Перезарядка ×» и два списка режима огня.
- Проверено 18 декабря: меню собирается без ошибок и предупреждений; рецепт тех же строк собран `Weapons.exe` поверх `BF1-Unlimited-Ammo-Cooldown.fbmod`: по 5 значений, `weapon mod: 3 files`. **Меню в игре не проверено.**

# Разброс от бедра и в прицеле отдельно (просьба пользователя, 18 декабря)

Разбор (18 декабря, по файлам, в игре не проверено). Разброс пехотного оружия лежит в файле раскачки `*_GunSway` (`GunSwayData`), а не в `FiringFunctionData` (там `WeaponDispersion` у всех нули).
- `GunSwayData.Stand/Crouch/Prone` → `NoZoom` (от бедра) и `Zoom` (в прицеле) → `BaseValue`, `Moving`, `Jumping`, `Sprinting` (у сидя и лёжа только первые два) → `MinAngle`, `MaxAngle`, `IncreasePerShot`, `DecreasePerSecond`.
- Те же числа ещё раз плоским списком `GunSwayData.Dispersion[24]`: номер = поза×8 + прицел×4 + состояние (поза 0 стоя, 1 сидя, 2 лёжа; прицел 0 от бедра, 1 в прицеле; состояние 0 стоит, 1 идёт, 2 прыжок, 3 бег). Проверено на всех 94 файлах раскачки: совпадает всё, кроме места 7 (бег в прицеле), где всегда лежит значение бега от бедра (бегом целиться нельзя). Места 10, 11, 14, 15, 18, 19, 22, 23 у сидя и лёжа — заполнители.
- Какой из двух видов читает игра, неизвестно, поэтому меняем оба одинаково.
- Сейчас ключ `spread=` множит всё сразу: оба вида, штраф смены позы `StanceTransitionDispersion[].MaxPenaltyValue` и поля `WeaponDispersion`.

Решения:
- Новые ключи в `weapons.txt`: `hip=` (от бедра) и `aim=` (в прицеле). `aim` — только места прицела: `Dispersion[4,5,6,12,13,14,20,21,22]`, `*.Zoom.(BaseValue|Moving|Jumping)`, `WeaponDispersion.MoveZoomedDispersionAngle`. `hip` — всё остальное, что множил `spread`. Вместе `hip=x aim=x` дают ровно то же, что `spread=x`.
- `spread=` остаётся в `Weapons.cs` для старых файлов и рецептов.
- В меню колонка «Разброс ×» заменяется двумя: «Разброс от бедра ×» и «Разброс в прицеле ×». Старое `spread=x` меню при чтении превращает в `hip=x` и `aim=x`.
- Модификаторы обвесов (`GSMOD_*`, общие для многих стволов), подавление и `FirstShot*DispersionMultiplier` не трогаем.

## [x] Рз1. Сборщик мода: ключи `hip` и `aim`
- Файл: `BF1-Bots-Extra/files/Weapons.cs` (изменить)
- Шаги:
  1) Перед `case "spread":` (около строки 561) завести константы класса рядом с `Fire` (строка 519 — локальная `const string Fire`; новые константы положить туда же, локально):
     `const string AimSway = @"(\.Dispersion\[(4|5|6|12|13|14|20|21|22)\]|\.Zoom\.(BaseValue|Moving|Jumping))\.(MinAngle|MaxAngle|IncreasePerShot)$";`
     `const string HipSway = @"(\.Dispersion\[(0|1|2|3|7|8|9|10|11|15|16|17|18|19|23)\]|\.NoZoom\.\w+|\.Zoom\.Sprinting|\.StanceTransitionDispersion\[\d+\]\.MaxPenaltyValue)\.(MinAngle|MaxAngle|IncreasePerShot)$";`
  2) Добавить два `case` после `case "spread": ... break;`:
     ```csharp
     // hip: spread from the hip (and the stance change penalty); aim: spread when aiming. hip=x aim=x is the same as spread=x.
     case "hip":
         Add(rules, asset, Fire + @"WeaponDispersion\.(.*\.(MinAngle|MaxAngle|IncreasePerShot)|MoveDispersionAngle|JumpDispersionAngle|ProneTransitionDispersionAngle)$", "mul", v);
         foreach (string s in sways) Add(rules, s, HipSway, "mul", v);
         break;
     case "aim":
         Add(rules, asset, Fire + @"WeaponDispersion\.MoveZoomedDispersionAngle$", "mul", v);
         foreach (string s in sways) Add(rules, s, AimSway, "mul", v);
         break;
     ```
  3) В комментарии в начале файла (строка 8, список `keys:`) после `spread` дописать `hip aim`.
- Не трогать: `case "spread"`, остальные ключи, `tools/src/Weapons.cs` (старая копия).
- Проверка (PowerShell, из корня репозитория):
  ```powershell
  $run="$env:USERPROFILE\Downloads\BF1-tools\run"; $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  & "$fw\csc.exe" /nologo /target:exe /platform:x64 "/out:$run\WeaponsFiles.exe" "/reference:$run\FrostyCore.dll" "/reference:$run\FrostySdk.dll" "/reference:$run\FrostyModSupport.dll" "/reference:$run\FrostyControls.dll" "/reference:$fw\System.Core.dll" "/reference:$fw\Microsoft.CSharp.dll" "/reference:$fw\WPF\WindowsBase.dll" "/reference:$fw\WPF\PresentationCore.dll" "/reference:$fw\WPF\PresentationFramework.dll" "/reference:$fw\System.Xaml.dll" BF1-Bots-Extra\files\Weapons.cs
  ```
  Ожидается: ни одной строки `error`.
- Готово, когда: собирается без ошибок. Пробную сборку мода делает главная сессия.

## [x] Рз2. Меню: две колонки разброса
- Файл: `BF1-Bots-Extra/files/WeaponsMenu.cs` (изменить)
- Шаги:
  1) Строки 248–250: колонки стали такими (15 штук):
     `const int ColName = 0, ColMag = 1, ColRof = 2, ColReload = 3, ColBolt = 4, ColRecoil = 5, ColHip = 6, ColAim = 7, ColSpeed = 8, ColPellets = 9, ColHeat = 10, ColBlast = 11, ColRadius = 12, ColFire = 13, ColFire2 = 14;`
     `ColKeys = { "name", "mag", "rof", "reload", "bolt", "recoil", "hip", "aim", "speed", "pellets", "heat", "blast", "radius", "fire", "fire2" };`
     `ColWidths = { 182, 60, 72, 76, 60, 68, 76, 76, 76, 60, 76, 80, 80, 112, 128 };`
     Слово `ColSpread` больше нигде не должно встречаться (проверить поиском).
  2) `BuildHeader`: вместо строки `Say("Разброс ×", "Spread ×", "Dispersión ×"),` две строки:
     `Say("Разброс от бедра ×", "Hip spread ×", "Dispersión sin apuntar ×"),`
     `Say("Разброс в прицеле ×", "Aimed spread ×", "Dispersión apuntando ×"),`
  3) `WeaponSettings.Load`: после цикла, разбирающего пары `key=value` строки `W` (перед `if (values.Count > 0)`), добавить перевод старого ключа:
     ```csharp
     // An old file: spread=x is the same as hip=x and aim=x.
     string spread;
     if (values.TryGetValue("spread", out spread)) {
         if (!values.ContainsKey("hip")) values["hip"] = spread;
         if (!values.ContainsKey("aim")) values["aim"] = spread;
         values.Remove("spread");
     }
     ```
  4) Подсказка над таблицей (`hint`, около строки 310), три языка: «Отдача и разброс: ×0,5 — вдвое меньше, 0 — нет совсем.» заменить на «Отдача и разброс: ×0,5 — вдвое меньше, 0 — нет совсем. Разброс от бедра — когда стреляете не целясь, в прицеле — с правой кнопкой мыши.»; англ.: «Recoil and spread: ×0.5 = half, 0 = none. Hip spread: firing without aiming; aimed spread: with the right mouse button.»; исп.: «Retroceso y dispersión: ×0,5 = la mitad, 0 = nada. Sin apuntar: disparando sin apuntar; apuntando: con el botón derecho del ratón.»
  5) Комментарии со списком ключей (строка 180 `keys: ... spread ...`): после `spread` дописать `hip aim`.
- Не трогать: `CheckValue` (новые ключи попадают в `default: 0..10`), `TipFor`, `Save`, другие файлы.
- Проверка: сборка меню той же строкой `csc`, что в `BF1-Bots-Extra/START.bat` (строка 8), с `/out:` во временную папку (`%TEMP%\menu-check\Menu.exe`), `%DIR%` = `BF1-Bots-Extra\files`, `%FW%` = `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`. Ожидается: 0 ошибок, 0 предупреждений.
- Готово, когда: меню собирается; поиск `ColSpread` по файлу пуст.

## [x] Рз3. Проверка мода и тексты (главная сессия)
- Рецепт во временной папке: BAR (`Gameplay/Weapons/LMG/BARM1918/BARM1918`, раскачка `..._Gunsway`) `hip=0.5 aim=2`; собрать `WeaponsFiles.exe`, перечитать `ModDump`: `Dispersion[0].MinAngle` 2→1, `[4]` 0,24→0,48, `[7]` 2,75→1,375, `Stand.Zoom.BaseValue.MinAngle` 0,24→0,48. `StructDiff` без расхождений.
- `README_RU.txt`/`README_EN.txt`, `docs/NOTES.md`.
- Итог Рз3 (18 декабря): значения сошлись, `StructDiff` без расхождений, меню собирается без ошибок. При проверке найдено: штрафы смены позы лежат ещё в именованных полях `ProneToCrouch`, `StandToProne` и т. п. (`...MaxPenaltyValue`); старый `spread` их множил, `hip` нет. Дописаны в `HipSway`, теперь `hip` ∪ `aim` = старый `spread` (BAR: 154 значения). Русского README в папке нет, поправлены EN и ES. Пользователь проверил в игре 18 декабря: работает.

# Пульт ИИ-патча v0.7.9 на русском (просьба пользователя, 19 декабря)

Решения:
- Код патча (MIT, `moom1zzziii-glitch/bf1_bot-Optimize`) не меняем. Официальный пакет копируется в новую папку, в `gui/static/index.html` добавляется одна строка `<script defer src="./ru.js">` перед `app.js`. `ru.js` переводит только то, что видно на странице (текст, `title`, `placeholder`, `aria-label`, `data-search`, `confirm`), значения и запросы не трогает.
- `dinput8.dll`, `manifest.json` и прочие файлы копии не меняются; установку и удаление делать из официальной папки.
- Всё своё лежит в `tools/console-ru/`. Словарь `dict/*.json` — объекты `{"китайский": "русский"}`.

## [x] П1. Инструменты перевода
- Файлы (создать): `tools/console-ru/extract.py`, `tools/console-ru/merge.py`, `tools/console-ru/overlay.js`, `tools/console-ru/build.py`.
- `extract.py <пакет> <папка вывода>` (только стандартная библиотека, всё в UTF-8):
  1) Файлы по порядку: `gui/static/index.html`, `gui/static/app.js`, `gui/presets/*.json` (по имени), `gui/data/class_equipment.json`, `gui/server.py`, `gui/logging_sys.py`, `gui/compatibility.py`, `gui/engine.py`.
  2) Из `.py` брать только строковые токены (модуль `tokenize`: `STRING` и `FSTRING_MIDDLE`); из `.js` сначала убрать строки, начинающиеся с `//`, и блоки `/* */`; остальное как есть.
  3) Резать текст регуляркой `\$\{|\\n|\\t|[{}<>"'`\n\r]`, у кусков делать `strip()`, брать куски с иероглифом (`[\u4e00-\u9fff]`). Повторы выбрасывать (первое вхождение).
  4) Писать `zh_01.json`, `zh_02.json`, … — объекты `{"<сквозной номер>": "<кусок>"}` по 300 штук, `ensure_ascii=False`, `indent=1`. Печатать `strings N, chunks M` и номер первого куска из `gui/server.py`.
- `merge.py <папка zh> <папка ru> <папка dict>`: для каждого `ru_NN.json` (`{"номер": "перевод"}`) рядом с `zh_NN.json` проверить: номера совпадают полностью, перевод не пустой, без иероглифов; записать `dict/dict_NN.json` `{"кусок": "перевод"}` в порядке номеров. Ошибки печатать по номерам, код выхода 1. Печатать `merged N`.
- `overlay.js` (без библиотек, одна IIFE; перед ней будет объявлено `const RU_DICT = {...};`):
  - `han = /[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef「」]/`; строки без них возвращать как есть.
  - `translate(s)`: точное совпадение `s.trim()` в словаре (пробелы по краям сохранить); иначе проход слева направо, в каждой позиции самый длинный ключ (ключи заранее разложить по первому символу, длинные первыми). Если вставленный перевод или следующий за ним текст стыкуется буква/цифра с буквой/цифрой (латиница, кириллица, цифры), добавить пробел. Потом заменить остатки: `，、`→`, ` `。`→`. ` `：`→`: ` `；`→`; ` `（`→` (` `）`→`)` `「`→`«` `」`→`»` `？`→`?` `！`→`!` `～`→`–`, убрать двойные пробелы и пробел перед `.,:;)`. Если после этого остались иероглифы, добавить исходную строку в `window.__ruMissing` (`Set`).
  - Переводить: текстовые узлы (кроме внутри `SCRIPT`, `STYLE`, `TEXTAREA`), атрибуты `title`, `placeholder`, `aria-label`, `data-search`. У `<option>` без атрибута `value` перед переводом записать `value` = исходный текст.
  - Сначала обойти `document.documentElement`, затем `MutationObserver` (`subtree`, `childList`, `characterData`, `attributes` с `attributeFilter`). Не присваивать, если значение не изменилось.
  - Обернуть `window.confirm` и `window.alert`; поставить `document.documentElement.lang = "ru"`.
- `build.py <пакет> <куда>`:
  1) `<куда>` не должна существовать, иначе выйти с сообщением. `shutil.copytree` всего пакета.
  2) Собрать все `dict/*.json` рядом со скриптом в `RU_DICT`, записать `<куда>/gui/static/ru.js` (словарь + `overlay.js`).
  3) В `<куда>/gui/static/index.html` перед строкой `<script defer src="./app.js"></script>` вставить `<script defer src="./ru.js"></script>`; если строки нет, ошибка.
  4) Создать `<куда>/ПУЛЬТ.bat` (`@call "%~dp0gui\launch_gui.bat" %*`) и `<куда>/ИГРАТЬ.bat` (`@call "%~dp0gui\launch_gui.bat" --launch-game %*`), в ASCII, переводы строк CRLF.
  5) Печатать `built: dictionary N entries`.
- Проверка: `python -I -X utf8 tools/console-ru/extract.py <пакет> <временная папка>` печатает `strings N, chunks M`; `ruff check tools/console-ru` без замечаний, если `ruff` доступен; `node --check tools/console-ru/overlay.js`, если есть `node`.

## [x] П2. Перевод: куски `zh_NN.json` → `ru_NN.json` (по одному куску на поручение)
- Перевести каждое значение на русский, номера сохранить, все до одного. Это надписи пульта настроек ботов Battlefield 1: коротко, как на кнопках. Куски бывают обрывками фраз, склеиваемых с числами и названиями: переводить так, чтобы склейка читалась.
- Словарь: 人机=бот; 精英兵=элитный боец; 部署=применить (настройки); 一键部署并启动=Применить и запустить; 载具=техника; 兵种=класс; 突击=штурмовик; 医疗=медик; 支援=поддержка; 侦察=разведчик; 征服=Завоевание; 行动=Операции; 突袭=Штурм; 团队死斗=Командный бой; 控制/抢攻 и другие режимы — названиями русской версии игры; 哨兵=Часовой; 喷火兵=Огнемётчик; 坦克猎手=Охотник на танки; 战壕奇兵=Окопный налётчик; 入侵者=Инфильтратор; 资源方案=набор модов; 原游戏资源=Без модов; 房主=хост; 预设=пресет; 回退=откат; 上游=базовый мод; 宿主=exe игры; 补丁=патч.
- Названия оружия и техники писать как в игре (латиницей, если так в игре). Имена файлов, ключи настроек, числа и латиницу не менять.
- Проверка: `python -I -X utf8 tools/console-ru/merge.py <zh> <ru> tools/console-ru/dict` печатает `merged N` без ошибок.

## [x] П3. Проверка и копия (главная сессия)
- `build.py` из официального пакета в новую папку; открыть пульт копии во встроенном браузере (ничего не применять и не запускать), обойти четыре вкладки, `window.__ruMissing` пуст, вёрстка не разъехалась, выпадающие списки работают.
- `tools/console-ru/README.md`, `docs/NOTES.md`, коммит.
- Итог П3 (19 декабря): копия собрана, все четыре вкладки по-русски, непереведённой осталась одна команда (имя bat-файла, намеренно). Список наборов модов виден (`BF1_Extra`). Кнопки «Применить» и «Запустить» из копии не нажимались.

# Наше меню запускает игру с ИИ-патчем (просьба пользователя, 19 декабря), этап 1

Разбор: пульт патча запускает `<игра>\BF1BOT_Alpha_Solo\bf1_no_drm.exe` с рабочей папкой там же и переменной `BF1BOT_ALPHA_SOLO=1`; `ModData` там ссылка на настоящую, поэтому наш `-dataPath "ModData/<набор>"` годится. Но `CryptBase.dll` от Frosty (без него игра не берёт `-dataPath`) в папке патча нет, его надо положить туда перед запуском. Настройки самого патча читает его dll из своей папки; файлы настроек бот-мода наше меню не открывает (поэтому необязательный аргумент числа ядер, который пульт берёт из них, не передаётся).

## [x] М1. Галочка «ИИ-патч» и запуск через его папку
- Файл: `BF1-Bots-Extra/files/Menu.cs` (изменить). Другие файлы не трогать.
- Шаги:
  1) Рядом с `HasAiPatch` добавить:
     - `internal static string PatchFolder(string game)` => `Path.Combine(game, "BF1BOT_Alpha_Solo")`;
     - `internal static bool HasAlphaPatch(string game)`: `NewBotMod(game)` и в `PatchFolder` есть файлы `.bf1bot-alpha-solo`, `bf1_no_drm.exe`, `dinput8.dll`, `bf1bot.dll`;
     - `static bool PatchOutdated(string game)`: `true`, если `bf1_no_drm.exe` или `navigation.bf1pack` в игре и в папке патча различаются длиной или `LastWriteTimeUtc` (это жёсткие ссылки, они совпадают), или содержимое `<игра>\dinput8.dll` не равно `<патч>\bf1bot.dll`. Отсутствие файла тоже `true`. `IOException` и `UnauthorizedAccessException` → `true`.
  2) Галочка `aipatch` тем же способом, что `quick` (`Check("aipatch", true, T(...))`), в карточке «Матч» под `quick`. Подпись: «ИИ-патч для ботов» / «AI patch for bots» / «Parche de IA para los bots». Подсказка (`Tip`), три языка: «Игра запускается через ИИ-патч (BF1BOT AI Patch): боты умнее, в каждой команде бывают элитные боты. Патч ставится отдельно его установщиком, настройки самого патча меняются в его пульте. Речи ботов в нём нет. Без галочки игра запускается как раньше.» (англ. и исп. того же смысла).
  3) `Changed()`: `aipatch` видна только при `HasAlphaPatch(game.Text)`. `Save()`: `saved["aipatch"] = YN(aipatch);`.
  4) `Start(string arguments)`: если `HasAlphaPatch(game.Text) && Ui.On(aipatch)`:
     - если `PatchOutdated`, спросить `Dialog.Show(..., DialogKind.YesNo)`: «Файлы игры или бот-мода изменились после установки ИИ-патча. Поставьте патч заново его установщиком. Запустить сейчас без патча?» (три языка); «Да» — обычный запуск, «Нет» — ничего;
     - иначе, если в `arguments` есть `-dataPath`: скопировать `<игра>\CryptBase.dll` в папку патча (перезаписать, только если отличается длиной или временем); если в папке патча нет `ModData` — сообщение «ИИ-патч не видит папку модов. Поставьте патч заново его установщиком.» и выход; ошибки копирования (`IOException`, `UnauthorizedAccessException`) — сообщение и выход;
     - запустить `<патч>\bf1_no_drm.exe` с теми же `arguments`, `WorkingDirectory` = папка патча, `UseShellExecute = false`, `EnvironmentVariables["BF1BOT_ALPHA_SOLO"] = "1"`; `StartWatchdog()` не нужен.
     Если запуск отменён, `PlayServer` может по-прежнему возвращать `true` — это не важно.
  5) Для проверки без игры: в обработке `args` в `Main` добавить `--print-start <файл>`: `SettingsWindow.NoSave = true`, метод меню пишет в файл три строки (путь exe, рабочая папка, аргументы), которые использовал бы «ИГРАТЬ» для текущих настроек, ничего не копируя и не запуская, и выходит. Выбор exe/папки/аргументов вынести в один метод, чтобы его использовали и `Start`, и эта проверка.
- Не трогать: `Options.LaunchArguments`, `install.ps1`, `2-play.bat`, ветку v0.3.
- Проверка: собрать меню строкой `csc` из `BF1-Bots-Extra/START.bat` (строка 8, `%DIR%` = `BF1-Bots-Extra\files`, `%FW%` = `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`) с `/out:` во временную папку `<temp>\menu-check\work\Menu.exe` (меню берёт настройки из папки на уровень выше exe: скопировать туда `menu.ini` и папку `mods` из `BF1-Bots-Extra\files`): 0 ошибок, 0 новых предупреждений. `Menu.exe --screenshot <png>` и `Menu.exe --print-start <txt>`.
- Готово, когда: собирается; на снимке есть галочка «ИИ-патч для ботов»; `--print-start` показывает путь в `BF1BOT_Alpha_Solo`; с `aipatch=n` в `menu.ini` копии — путь в папке игры.
- Итог М1 (19 декабря): сделано, меню собирается; после проверки добавлены отдельное сообщение при неудачной копии CryptBase.dll, уточнённая подсказка и удаление копии в uninstall.ps1. Запуск проверен пустышкой вместо игры (папка патча, переменная, аргументы, копия файла, распознавание устаревшего патча). В игре не проверено.

## [x] М2. Очки, погода и возрождение техники с патчем через `user.cfg`
Почему: патч отвергает эти аргументы запуска (`PatchOnly` в `Menu.cs`). Игра читает настройки и из файла `user.cfg` в своей папке (строки `Ключ значение`, без дефиса). Для патча это `<игра>\BF1BOT_Alpha_Solo\user.cfg`. Действует ли он на эти настройки, в игре ещё не проверено.
- Файлы: `BF1-Bots-Extra/files/Menu.cs`, `BF1-Bots-Extra/files/uninstall.ps1` (изменить). Других не трогать.
- Шаги:
  1) `Menu.cs`, рядом с `PatchOnly`: `static readonly string[] CfgKeys = { "Server.VehicleRespawnTimeScale", "Game.DisablePreRound", "GameSettings.DisablePreRound", "SyncedBFSettings.TicketCountScale", "SyncedBFSettings.WeatherSequencerState" };` и `internal static string[] UserCfg(string arguments, string[] existing)`: берёт строки `existing`, выбрасывает те, чьё первое слово есть в `CfgKeys` (без учёта регистра), и пустые; добавляет `Ключ значение` для каждой пары `-Ключ значение` из `arguments`, чей ключ есть в `CfgKeys`. Чужие строки остаются на месте.
  2) `Menu.cs`: метод `bool WritePatchSettings(string arguments)`: путь `Path.Combine(PatchFolder(game.Text), "user.cfg")`; старые строки из файла, если он есть; если `UserCfg` вернул пусто, удалить файл (если есть), иначе записать `File.WriteAllLines(..., new UTF8Encoding(false))`. `IOException` и `UnauthorizedAccessException` → `Message(...)` «Не получилось записать user.cfg в папку ИИ-патча.\n\n» + `e.Message` (три языка) и `false`.
  3) `Start`: при `patch` вызвать `WritePatchSettings(arguments)` после `PrepareAiPatch`; `false` → выход. Аргументы запуска остаются `PatchOnly`.
  4) Убрать поле и строки `patchNote` и строку `score.IsEnabled = weather.IsEnabled = !UsesAiPatch;` (очки и погода снова активны).
  5) `uninstall.ps1`, там же, где удаляется копия `CryptBase.dll` из папки патча: если есть `"$Game\BF1BOT_Alpha_Solo\user.cfg"`, оставить только строки, чьё первое слово не из того же списка ключей; если непустых не осталось, удалить файл, иначе записать обратно в UTF-8 без BOM (`[IO.File]::WriteAllLines(путь, [string[]]строки, (New-Object Text.UTF8Encoding($false)))`). Кодировку самого `uninstall.ps1` (BOM) сохранить.
- Проверка: сборка меню строкой `csc` из `BF1-Bots-Extra/START.bat` с `/out:` во временную папку: 0 ошибок и предупреждений; `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\uninstall.ps1 -Severity Error` пусто, число предупреждений не выросло (было 4).
- Готово, когда: собирается, в `git diff` только описанное.
- Итог М2 (19 декабря): сделано; на пустышке вместо игры `user.cfg` пишется, обновляется и убирается как задумано. В игре пользователь подтвердил туман и счёт 3000; возрождение техники отдельно не проверялось.

# План: окно настроек ИИ-патча в нашем меню (этап 2, 19 декабря)

Решения (архитектор):
- Файлы настроек патча и бот-мода наш код не открывает. Всё читает и пишет движок самого патча (`gui/engine.py`, `load_game_config(..., solo=True)` и `deploy_to_game_dir(..., {"alpha_solo": True})`), который запускает встроенный Python из пакета патча.
- Список настроек, подписи и раскладка уже написаны: `BF1-Bots-Extra/files/AiPatchFields.cs` (описание формата в его начале). Типы, пределы, значения по умолчанию и текущие значения окно берёт у патча.
- Пишутся только значения, которые пользователь изменил.
- Сетевых функций патча не переносим. Возрождение, очки, погода остаются в главном меню.

## [x] М3. Помощник `aipatch.py`
- Файлы: `BF1-Bots-Extra/files/aipatch.py` (создать), `tools/scripts/test-aipatch.py` (создать). Другие не менять. Пакет патча (путь в `CLAUDE.local.md`) только читать.
- Запуск: `<пакет>\gui\runtime\python.exe -I -B -X utf8 aipatch.py <пакет> <игра> get <out>` и `... <пакет> <игра> set <changes> <out>`. В начале `sys.path.insert(0, <пакет>)`, потом `from gui import engine`. Файлы UTF-8 без BOM, поля через табуляцию, по записи в строке.
- Сначала, в обоих режимах: если нет файла `<игра>\BF1BOT_Alpha_Solo\.bf1bot-alpha-solo`, записать в `<out>` `error\tAI patch is not installed` и выйти с кодом 1 (иначе движок сам создаст папку).
- `get`: `data = engine.load_game_config(game, solo=True)`; `caps = data["capabilities"]`; `mod = data["config"]["mod_config"]`. Записать:
  - `version\t<содержимое файла VERSION пакета>`
  - на каждый ключ `field\t<key>\t<type>\t<min>\t<max>\t<default>\t<value>\t<1|0 доступно>`. Ключи: `mod.bots`, `mod.Squad`, `mod.AimErrorPercent`, `mod.MaxVehicleCrewPerTeam`, `mod.UnlockAll`, `mod.Enable60Hz`, `mod.<каждое имя из engine.OFFLINE_FIELDS>`, `switch.<engine.BOT_SWITCHES>`, `ops.<engine.OPERATIONS_PARAMETERS>`.
    - type: `spec["type"]` (для mod из `engine.ALL_MOD_FIELDS`; `mod.bots` = int 0..255; switch = bool; ops = `engine.OPERATIONS_PARAMETERS`).
    - min, max: из spec, пусто если нет.
    - default: `spec.get("initial")`; свои значения: bots 63, Squad 0, AimErrorPercent 100, Enable60Hz 0; ops -1; switch пусто.
    - value: из `mod[имя]`, `mod["bots_switches"][имя]`, `data["config"]["operations"][имя]`; None → пусто. bool → `1`/`0`, float → `format(v, "g")`.
    - доступно: `caps.get(имя, {}).get("available")`, где имя без префикса.
  - `names\t<имя1>\t<имя2>...` из `data["config"].get("bot_names")`; если None или пусто — строка `names`.
- `set`: строки `<key>\t<value>`; для `names` — `names\t<имя1>\t<имя2>...`. Значение переводить по типу (bool: `1` → True, `0` → False; int; float; остальное строка). Собрать `config`: `mod_config` (вместе с `bots_switches`), `operations`, `bot_names` — только переданные. Вызвать `engine.deploy_to_game_dir(config, game, {"alpha_solo": True, "copy_proxy_dll": False, "write_mod_config": True})`. Записать `ok\t<result["written"] через табуляцию>`. Неизвестный ключ — ошибка.
- Любое исключение: `<out>` = `error\t<str(exc) без табуляций и переводов строк>`, код 1. Трассировку и содержимое файлов настроек никуда не печатать. Сам `aipatch.py` файлы настроек не открывает.
- Тест `test-aipatch.py <пакет> <игра>`: сначала `os.environ["LOCALAPPDATA"]` = временная папка; импортировать движок и `aipatch` (по пути от файла теста); получить настоящий `compat = engine.resolve_compatibility(<игра>)` (только читает) и подменить `engine.resolve_compatibility` функцией, отдающей копию этого словаря для любой папки. Сделать временную «игру»: `BF1BOT_Alpha_Solo\.bf1bot-alpha-solo` (байты `MSK 5161504 Alpha\n`) и там же придуманный файл настроек с именем `engine.MOD_FILE`: раздел `[Login]` с `Mail=fake@example.com` и `Password=fakepass`, `[Bots]` `Count=40`, `[OfflineAI]` `EliteBots=1`. Проверить: get даёт bots 40 и EliteBots 1, в выводе нет `fakepass`; set (bots 50, ElitePerTeam 3, SupportRadius 20.5, banned_weapons MP18, switch.Grenades 0, ops.InitialTickets 300, names два имени) записывает значения, строки `[Login]` остаются байт в байт; повторный get их возвращает; set с ElitePerTeam 99 даёт `error` и не меняет файл. В конце `aipatch test ok`. Настоящую игру не менять. Если движок мешает на поддельной папке (например `_proxy_deployment`), подменить и эту функцию в тесте и написать об этом в отчёте.
- Проверка: `<пакет>\gui\runtime\python.exe -I -B -X utf8 tools\scripts\test-aipatch.py <пакет> "<игра>"` → `aipatch test ok`. Пути этого компьютера в файлы не писать.

- Итог М3 (19 декабря): сделано, `test-aipatch.py` проходит на поддельной папке игры. Настоящие настройки патча не менялись.

## [x] М4. Окно «Настройки ИИ-патча» и кнопка в меню
- Файлы: `BF1-Bots-Extra/files/AiPatch.cs` (создать), `files/Menu.cs`, `files/Behaviour.cs` (только сделать `Line` internal), `START.bat`, `tools/scripts/makezip.py`. `AiPatchFields.cs` и `aipatch.py` не менять (если в них ошибка — написать в отчёте). Компилятор старый: только C# 5 (без `$"..."`, `nameof`, `=>` у членов, `out var`, `?.`).
- `AiPatch.cs`:
  - `internal static class AiPatchTool`: `IsPackage(dir)` = есть `gui\engine.py` и `gui\runtime\python.exe`; `Find(files)`: папки с именем на `BF1BOT*` в «Загрузках», на рабочем столе и в папке на два уровня выше `files`, на глубине 1 и 2, первая по убыванию имени, для которой `IsPackage`; `Run(package, game, files, mode, changes)`: запуск `gui\runtime\python.exe -I -B -X utf8 "<files>\aipatch.py" "<package>" "<game>" get|set ...` (`UseShellExecute=false`, `CreateNoWindow=true`, ждать 60 с), выход в `files\work\aipatch-out.txt` (удалить перед запуском), вернуть строки; нет файла — исключение с понятным текстом.
  - `internal sealed class AiPatchWindow : DarkWindow` (образец — `BehaviourWindow`): конструктор `(string files, string package, string game, int language)`, `base(false, true)`, три языка через `Say(ru,en,es)`; читает `get`; разбирает `AiPatchFields.Table`; `TabControl` (как в `WeaponsMenu.cs`), вкладка = строка T, внутри `ScrollViewer` и `Ui.Columns(1,1,1)` со стопкой карточек `Ui.Card` в каждой колонке. Ширина 1190, высота вкладок около 600 (`GrowStack`). `ShowTab(int)` для снимков.
  - Элементы: `bit:Поле:N` → выключатель (бит N числа `mod.Поле`); `ban:Поле:A+B` → выключатель (все id есть в списке через запятую, без учёта регистра); запись с `O` → `Ui.Combo`; bool → выключатель с переносом длинной подписи (`new CheckBox { Content = Ui.Label(...) }`); int и float → `Spinner` (пределы и значение умножить на `scale`, шаг `step`, по умолчанию 1) через `BehaviourWindow.Line`; `M` → многострочный `TextBox` (высота 220, прокрутка). Числа разбирать и писать с `CultureInfo.InvariantCulture`, `decimal`.
  - Значение не задано: показать `def=` из таблицы, иначе default от патча, иначе выключено / минимум. Поле недоступно или его нет в выводе → элемент выключен (`IsEnabled=false`).
  - Запомнить показанное состояние каждого элемента. «Сохранить»: в `set` идут только изменённые. Биты: взять нынешнюю маску (или default) и поменять только изменённые биты. Запреты: нынешний список, у изменённых выключателей убрать их id и добавить, если включён. Имена: непустые строки без пробелов по краям, больше 255 — сообщение. Все четыре доли классов 0 — сообщение, не сохранять. Ничего не изменено — просто закрыть. `error` — окно «Патч не принял настройки:» + текст, не закрывать; `ok` — сообщение «Сохранено. Начнёт действовать при следующем запуске игры.» и закрыть.
  - Кнопки: «Значения патча» (элементы → `def=` или default; где его нет, не трогать; запреты выключить; имена не трогать), «Отмена», «Сохранить» (`Ui.Primary`).
  - Подзаголовок: «Настройки ИИ-патча. Действуют при следующем запуске игры.»; если `version` не `0.7.9`, добавить « Проверено только с версией 0.7.9.». Внизу серая строка: «При сохранении патч сам делает копию своих настроек в своей папке (в копии есть почта и пароль EA).» (три языка).
- `Menu.cs`: кнопка `aiSettings` «Настройки ИИ-патча…» / «AI patch settings…» / «Ajustes del parche IA…» в шапке рядом с `behaviour`, видна только при `HasAlphaPatch(game.Text)` (в `Changed()`). По нажатию: папка пакета из `menu.ini` (ключ `patchpkg`); если не `IsPackage` — `AiPatchTool.Find`; если не нашлась — сообщение и `FolderBrowserDialog` («Укажите папку пакета ИИ-патча: в ней лежит ПУЛЬТ.bat или 参数控制台.bat»), не пакет — сообщение и выход; сохранить в `saved["patchpkg"]`. Ошибки — через `Ui.Safe`. Подсказка галочки `aipatch`: «настройки самого патча меняются в его пульте» → «настройки патча меняются кнопкой «Настройки ИИ-патча» или в его пульте» (три языка). Для снимков: `--screenshot-aipatch <png> [вкладка]` в `Main`, как у `-weapons` (пакет и игра те же, что по кнопке, без диалогов).
- `START.bat`: добавить `"%DIR%\AiPatch.cs" "%DIR%\AiPatchFields.cs"` в строку `csc`. `makezip.py`: добавить `files/AiPatch.cs`, `files/AiPatchFields.cs`, `files/aipatch.py`. Окончания строк CRLF в `START.bat` сохранить.
- Проверка: сборка строкой `csc` из `START.bat` с `/out:<temp>\menu-check\work\Menu.exe` (рядом, уровнем выше exe: копии `menu.ini`, `mods`, `aipatch.py`): 0 ошибок и предупреждений; `Menu.exe --screenshot-aipatch <png> 0..5` для всех шести вкладок (окно читает настоящий патч только на чтение). «Сохранить» не нажимать.
- Готово, когда: собирается, на снимках все карточки читаются и текущие значения видны.
- Итог М4 (19 декабря): сделано, меню собирается, снимки всех шести вкладок проверены. Кнопки «Сохранить» и «Значения патча» нажатием не проверены (запись покрыта только тестом помощника). После проверки поправлены: -1 у билетов операций, незаданный предел ботов в технике, округление до шага патча в `aipatch.py`.
- Проверка пользователя (19 декабря): «Сохранить» и изменения в бою работают.

# План: игра по сети с друзьями (просьба пользователя, 19 декабря)

Как устроено (по коду пульта патча, `gui/server.py` `join_friend`, `gui/engine.py` `_deploy`): отдельного сервера нет. Хозяин запускает `<игра>\bf1_no_drm.exe` как обычно, друг запускает тот же exe с добавкой `-Client.ServerIp <IPv4>:<порт>`, порт по умолчанию 25200. ИИ-патч по сети не участвует. Наши моды подключаются той же строкой `-dataPath`, у обоих должны быть одинаковыми. Только v0.4. Своего сетевого кода нет. **В игре не проверено.**

## [x] С1. Окно «Игра по сети» и кнопка в меню
- Файлы: `BF1-Bots-Extra/files/Network.cs` (создать), `BF1-Bots-Extra/files/Menu.cs`, `BF1-Bots-Extra/START.bat`, `tools/scripts/makezip.py` (добавить `files/Network.cs`). Только C# 5 (компилятор .NET 4).
- `Network.cs`:
  - `internal static class Friends`: `const int Port = 25200`; `static string Address(string text)` — повторяет `friend_address` из пульта: `IPv4` или `IPv4:порт` (двоеточие обычное или `：`, пробелы вокруг допустимы); ровно четыре числа 0-255 через точку; первое не 0, не 127 и меньше 224; порт 1-65535, без порта 25200; вернуть `ip:порт` или `null`. `static string[] LocalAddresses()` — IPv4 всех включённых интерфейсов (`System.Net.NetworkInformation`), без loopback и 169.254.x.x, без повторов, каждый как `ip:25200`; строка с названием интерфейса нужна для показа (например вернуть пары «название, адрес»). `static string JoinArguments(string arguments, string address)` — из строки запуска оставить только пару `-dataPath "..."` (если есть) и добавить `-Client.ServerIp <address>`.
  - `internal sealed class NetworkWindow : DarkWindow` — окно в стиле `BehaviourWindow`/`AiPatchWindow`, три языка, две карточки рядом:
    - «Я хозяин»: список адресов (название сети и адрес, у каждого кнопка «Копировать»); строка «Дайте другу адрес из той сети, где вы оба (домашняя или Radmin VPN / ZeroTier).»; кнопка «Запустить как хозяин»; «Зайдите в карту как обычно. Друг подключается после этого. Если Windows спросит про брандмауэр, разрешите для частных сетей.»
    - «Подключиться к другу»: поле адреса (запоминается в `menu.ini`, ключ `friend`), подсказка «например 192.168.1.20 или 192.168.1.20:25200», кнопка «Подключиться».
    - Внизу серым: «Набор модов: <код>. У друга должен быть такой же: те же галочки и те же настройки оружия и техники.» Код — `options.Code`, если `options.NeedsMods`, иначе «без модов». Вторая серая строка: «Каждому нужна своя купленная Battlefield 1, та же версия игры и бот-мод v0.4. ИИ-патч по сети не работает. На серверы EA с этим не заходить.»
- `Menu.cs`:
  - кнопка «Игра по сети…» / «Play with friends…» / «Jugar con amigos…» в нижнем ряду рядом с «Настроить ботов» / «Включить всё» / «Как в игре»; видна только при `NewBotMod(game.Text)` (там же, где в `Apply()`/обновлении прячутся другие элементы);
  - метод `void Network()`: `GameOk()`, открыть `NetworkWindow`;
  - метод `internal void StartNetwork(string address, Window owner)` (`null` = хозяин): те же проверки, что в `Play()` (`GameOk`, `GameClosed`, `Installed`); `Options options = CurrentOptions(); options.ApplyPatch(game.Text);` аргументы `options.LaunchArguments(Pack)`, для друга `Friends.JoinArguments(...)`; запуск `bf1_no_drm.exe` из папки игры **без ИИ-патча, даже если галочка стоит** (`LaunchTarget(arguments, false)`), без `user.cfg`, `CryptBase.dll` и переменной `BF1BOT_ALPHA_SOLO`;
  - `--screenshot-network <png>` по образцу `--screenshot-aipatch`; `--print-join <адрес>`, если рядом уже есть `--print-start` — по его образцу (ничего не запускает);
  - подзаголовок «● Только для игры с ботами без сети» заменить на «● Боты без сети или с друзьями. Не для серверов EA» (три языка).
- Не трогать: `install.ps1`, окно ИИ-патча, `Play()` и запуск через патч.
- Проверка: сборка строкой `csc` из `START.bat` (добавив `Network.cs`) с `/warn:4` и `/out:` во временную папку: вывод пустой. Снимки `--screenshot-network` и `--screenshot` копией меню во временной папке (как для М4). Маленькой проверкой или через `--print-join` убедиться: `192.168.1.20` → `...:25200`; `300.1.1.1`, `127.0.0.1`, `abc` отклонены; в строке друга только `-dataPath` и `-Client.ServerIp`. Игру не запускать, в папку игры ничего не писать.
- Готово, когда: собирается без предупреждений, окно и кнопка видны на снимках.

## [x] С2. Инструкции и заметки (главная сессия)
- README на трёх языках, `docs/NOTES.md`.
- Итог (19 декабря): сделано, меню собирается без предупреждений, снимки окна и главного меню и `--print-join` проверены. Запуск хозяином и подключение друга **в игре не проверены**.

# Оружие элитных классов у «Джаггернаута» (просьба с GitHub, 19 декабря)

Основное оружие элиты по файлам игры: Часовой — MG 08/15 и Villar-Perosa (у Джаггернаута уже есть), огнемётчик, танкобой (Tankgewehr), инфильтратор (гранатомёт Martini-Henry), налётчик (стальная дубина). Ставим: в первое оружие всё, чего там нет; во второе (после ракетницы) огнемёт, ПТ-ружьё, гранатомёт и Villar-Perosa. Выбор по умолчанию прежний (MG 08/15 и ракетница).

## [x] Дж1. Списки оружия в `Juggernaut.cs`
- Файл: `BF1-Bots-Extra/files/Juggernaut.cs` (изменить; кодировку, BOM и переводы строк не менять, C# 5, комментарии по-английски).
- Шаг 1. Сразу после массива `Free` добавить:
```csharp
    // The main weapons of the elite classes. The first weapon list of the kit gets those it has not got (the default, the
    // MG 08/15, stays); the second weapon list gets them after the flare gun, so two of them can be carried at once.
    static readonly string[] MainWeapons = {
        "Gameplay/Weapons/FieldKits/VillarPerosa/U_VillarPerosa",
        "Gameplay/Weapons/FieldKits/Flamethrower/U_FlameThrower",
        "Gameplay/Weapons/FieldKits/TankGewehr/U_TankGewehr",
        "Xpack3/Gameplay/Weapons/MartiniGrenadeLauncher/U_MartiniGrenadeLauncher",
    };
    // The Trench Raider's main weapon is a club: only in the first weapon list.
    const string RaiderClub = "Xpack1/Gameplay/Weapons/Gadgets/Melee/SteelClub/U_RoyalClub";
```
- Шаг 2. Перед функцией `Kit` (перед её комментарием `// The Juggernaut kit of one side`) добавить:
```csharp
    // The stored reference to an item for a list of the kit, and the value that Frosty reads back for it.
    static uint Item(AssetManager am, Ebx file, string name, out string value) {
        EbxAssetEntry item = am.GetEbxEntry(name);
        Need(item != null, name + " not found");
        Guid itemRoot = Id(am.GetEbx(item).RootObject);
        value = "ext " + item.Guid + " " + itemRoot;
        return Ebx.External(file.Import(item.Guid, itemRoot));
    }
```
- Шаг 3. В `Kit`, в цикле `foreach (string[] pair in Free)`, заменить всё от строки `EbxAssetEntry item = am.GetEbxEntry(pair[1]);` до строки `expected["o" + index + ".SelectableUnlocks[1]"] = ...;` включительно (строку `parts.Add(index);` оставить) на:
```csharp
            var order = new List<uint> { oldRef };
            string[] added = pair[0] == Free[2][0] ? new[] { pair[1] }.Concat(MainWeapons).ToArray() : new[] { pair[1] };
            foreach (string name2 in added) {
                string value;
                order.Add(Item(am, file, name2, out value));
                expected["o" + index + ".SelectableUnlocks[" + (order.Count - 1) + "]"] = value;
            }
            file.Replace(array, order.Select(v => BitConverter.GetBytes(v)).ToList());
            parts.Add(index);
```
  (в итоге `parts.Add(index);` должен быть один раз).
- Шаг 4. После цикла `foreach (int index in parts) { ... }` (он ставит `DefaultSelectionIndex`) и перед комментарием `// The root's id` добавить:
```csharp
        // The first weapon list: the elite weapons that it has not got go to its end; the default stays.
        var main = Enumerable.Range(0, objects.Count).Where(i => objects[i].GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(objects[i], "UICategorySid")) == "ID_M_SOLDIER_PRIMARY").ToList();
        Need(main.Count == 1, source + ": expected one first weapon part, found " + main.Count);
        int first = main[0];
        int list = (int)file.ReadU32(FieldPlace(file, starts, first, classes, fields, objects[first], "SelectableUnlocks"));
        Need(!arrays.Contains(list), source + ": the first weapon list is shared");
        var have = ((IList)Get(objects[first], "SelectableUnlocks")).Cast<PointerRef>().ToList();
        List<uint> kept = have.Select(p => Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid))).ToList();
        List<byte[]> held = file.Elements(list, 4);
        Need(held.Count == kept.Count && Enumerable.Range(0, kept.Count).All(i => BitConverter.ToUInt32(held[i], 0) == kept[i]), source + ": the stored first weapon list is not the one Frosty reads");
        var listed = have.Select(p => am.GetEbxEntry(p.External.FileGuid)).Where(e => e != null).Select(e => e.Name).ToList();
        foreach (string weapon in MainWeapons.Concat(new[] { RaiderClub }).Where(n => !listed.Contains(n, StringComparer.OrdinalIgnoreCase))) {
            string value;
            kept.Add(Item(am, file, weapon, out value));
            expected["o" + first + ".SelectableUnlocks[" + (kept.Count - 1) + "]"] = value;
        }
        file.Replace(list, kept.Select(v => BitConverter.GetBytes(v)).ToList());
```
- Шаг 5. Тексты в коде: в шапке файла (строки 1–2) дописать после `in its three free slots.` фразу ` Its weapon lists also offer the main weapons of the other elite classes.`; в `ModSettings`: `Version` `1.0` → `1.1`, в `Description` после `and a flare gun` вставить `, offers the weapons of the other elite classes`.
- Не трогать: защиту (`Prefab`, `Soldier`), списки классов и реестры, `install.ps1`.
- Проверка (PowerShell, из корня репозитория):
```powershell
$run = '<run>'; $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /target:exe /platform:x64 "/out:$run\Juggernaut.exe" "/r:$run\FrostySdk.dll" "/r:$run\FrostyCore.dll" "/r:$run\FrostyHash.dll" BF1-Bots-Extra\files\Juggernaut.cs
```
  Если не хватает ссылок (`/r:`), взять набор `$refs` из `BF1-Bots-Extra/files/install.ps1`. Затем из папки `$run`: `.\Juggernaut.exe . "<игра>" <временная папка>\BF1-Juggernaut.fbmod "<полный путь репозитория>\BF1-Bots-Extra\files\mods\BF1-Bot-Elite-Deploy.fbmod"`.
  Ожидается 12 строк `<сторона>Juggernaut: ok (N changes)` и `verified BF1-Juggernaut.fbmod: 60 files, text, …`.
- Готово, когда: сборка без ошибок и есть строка `verified`.
- Итог (19 декабря): сделано. 12 наборов `ok (21 changes)`, `verified … 60 files`; без базового мода StructDiff лишних типов не находит (с элитными ботами отличия `MpSoldier` идут из их мода); пробная установка `check ok`. Исполнитель переименовал переменную `list` в `weaponList`. **В игре не проверено.**

# План: установка без окна PowerShell (19 декабря)

Решение пользователя: окно PowerShell людям не показывать. Установка и удаление идут скрытыми, ход работы показывает окно меню. `START.bat` не держит чёрную консоль, пока собирается меню.

Как устроено:
- `install.ps1` и `uninstall.ps1` получают `-Log <файл>`. С ним скрипт запускает сам себя ещё раз внутри того же процесса и пишет весь вывод (свой текст, вывод программ, ошибки) построчно в этот файл, а затем выходит с кодом внутреннего запуска. Пробу сделала главная сессия: вывод, ошибки и коды 0, 3, 1 доходят верно.
- Метки в начале строки для меню: `@step текст` (шаг), `@warn текст` (предупреждение), `@done текст` (готово), `@error текст` (ошибка, все строки после неё тоже относятся к ошибке). Без `-Log` скрипты пишут цветной текст, как раньше (это нужно `UNINSTALL.bat` и `test-trial.ps1`).
- Меню запускает PowerShell с `runas` и скрытым окном, без `-Hold`, и показывает окно `ProgressWindow` (`files/Progress.cs`), которое читает файл журнала.
- `START.bat` только запускает `files/start.ps1` скрытым. Тот показывает маленькую заставку, пока `csc` собирает меню, и пересобирает меню только когда изменились исходники.

## [x] З1. Метки и `-Log` в `install.ps1` и `uninstall.ps1`
- Файлы: `BF1-Bots-Extra/files/install.ps1`, `BF1-Bots-Extra/files/uninstall.ps1` (изменить). Кодировка: UTF-8 с BOM, как сейчас; переводы строк не менять.
- Шаги:
  1) В обоих `param(...)`: добавить `[string]$Log` перед `[switch]$Hold`.
  2) В обоих сразу после строки `param(...)` (в `install.ps1` после строки 1, до строк `if ($Sinai ...`) вставить блок:
     ```powershell
     # With -Log the script runs itself again in this process and writes every line of its output to that file: the menu shows it, no window is needed.
     if ($Log -and -not $env:BF1X_LOGGED) {
         $env:BF1X_LOGGED = '1'
         $code = 1
         $out = New-Object IO.StreamWriter($Log, $false, (New-Object Text.UTF8Encoding($false)))
         $out.AutoFlush = $true
         try {
             & $PSCommandPath @PSBoundParameters *>&1 | ForEach-Object { $out.WriteLine([string]$_) }
             $code = $LASTEXITCODE
         } catch { $out.WriteLine("@error $_") }
         finally { $out.Close() }
         exit $code
     }
     ```
  3) `install.ps1`, перед `function Wait-Close`: добавить
     ```powershell
     # A line for the menu's progress window: with -Log it starts with @step, @warn, @done or @error; without it the text is coloured as before.
     function Write-Mark($kind, $text, $color) { if ($env:BF1X_LOGGED) { Write-Host "@$kind $text" } else { Write-Host $text -ForegroundColor $color } }
     ```
  4) `install.ps1`: в `Stop-Install` заменить `Write-Host "$($t.error): $text" -ForegroundColor Red` на `Write-Mark error "$($t.error): $text" Red`.
  5) `install.ps1`: каждую строку `Write-Host <текст> -ForegroundColor Cyan` заменить на `Write-Mark step <текст> Cyan` (строки около 121, 383, 486, 505, 522, 531, 547). Строку 220 `Write-Host $t.title -ForegroundColor Yellow` заменить на `Write-Mark step $t.title Yellow`. Строки `Write-Host "$($t.reused) ..."` (около 378 и 481) заменить на `Write-Mark step "$($t.reused) ..." White`. Строку 451 `Write-Information "`n$($t.vehiclesBuild)" -InformationAction Continue` заменить на две: `Write-Host ""` и `Write-Mark step $t.vehiclesBuild Cyan`. Если найдутся другие строки с `-ForegroundColor Cyan`, сделать с ними так же.
  6) `install.ps1`: `Write-Host $t.compressFailed -ForegroundColor Yellow` → `Write-Mark warn $t.compressFailed Yellow`; `Write-Host $t.done -ForegroundColor Green` → `Write-Mark done $t.done Green`.
  7) `uninstall.ps1`: в функции `Say` заменить последнюю строку `Write-Host $text -ForegroundColor $color` на
     ```powershell
     $kind = @{ Red = 'error'; Green = 'done'; Yellow = 'warn' }[[string]$color]
     if ($env:BF1X_LOGGED -and $kind) { Write-Host "@$kind $text" } else { Write-Host $text -ForegroundColor $color }
     ```
- Не трогать: тексты `$texts`, логику установки, `Wait-Close`, `-Hold`, `-DryRun`.
- Проверка (игра — путь из `CLAUDE.local.md`, папка для файлов `<scratch>`):
  - `powershell -NoProfile -ExecutionPolicy Bypass -File BF1-Bots-Extra\files\install.ps1 -Lang ru -Game "<игра>" -DryRun -Log <scratch>\i.log; echo $LASTEXITCODE` → `0`, в `i.log` есть строки `@step ` и последняя метка `@done ГОТОВО...`.
  - `powershell -NoProfile -ExecutionPolicy Bypass -File BF1-Bots-Extra\files\install.ps1 -Lang ru -Game "C:\Windows" -Log <scratch>\e.log; echo $LASTEXITCODE` → `1`, в `e.log` строка `@error ОШИБКА: ...`.
  - `powershell -NoProfile -ExecutionPolicy Bypass -File BF1-Bots-Extra\files\uninstall.ps1 -Game "C:\Windows" -Log <scratch>\u.log; echo $LASTEXITCODE` → `1`, в `u.log` строка `@error `.
  - `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial behemoth -DryRun` → `check ok`.
  - `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\install.ps1,BF1-Bots-Extra\files\uninstall.ps1 -Severity Error,Warning`: новых предупреждений нет (сравнить с `git stash` версией).
- Готово, когда: все четыре проверки дают ожидаемое.

## [x] З2. Окно хода работы в меню
- Файлы: `BF1-Bots-Extra/files/Progress.cs` (создать), `BF1-Bots-Extra/files/Menu.cs` (изменить).
- `Progress.cs`: те же `using`, что в начале `AiPatch.cs` (плюс `System.Diagnostics`, `System.IO`, `System.Text`, `System.Windows.Threading`). Класс `internal sealed class ProgressWindow : DarkWindow`, конструктор `ProgressWindow(Window owner, string heading, string log, Process process, int language)`, база `: base(false, true, false)`.
  - Тексты по `language` (0 ru, 1 en, 2 es): «Подготовка…»/«Preparing…»/«Preparando…»; «Подробности»/«Details»/«Detalles»; «Закрыть»/«Close»/«Cerrar»; «Прошло»/«Elapsed»/«Tiempo».
  - `Heading = heading`; если `owner != null && owner.IsVisible`, `Owner = owner`, иначе `WindowStartupLocation = CenterScreen`.
  - Тело `StackPanel { Margin = 24,18,24,16; Width = 520 }`: `step` — `TextBlock` (FontFamily `Ui.Display`, FontSize 16, перенос строк); `bar` — `ProgressBar { Height = 6, IsIndeterminate = true, Foreground = Ui.Accent, Background = Ui.FieldBack, BorderThickness = 0, Margin 0,12,0,6 }`; `time` — `Ui.Note("")` с текстом «Прошло 0:42»; `warnings` — `TextBlock` (Foreground `Ui.Hex("#F5B48A")`, перенос, скрыт пока пуст); `result` — `TextBlock` (FontSize 14, перенос, скрыт до конца); `details` — `TextBox` только для чтения, `FontFamily = new FontFamily("Consolas")`, FontSize 12, Height 220, `TextWrapping.Wrap`, `VerticalScrollBarVisibility = Auto`, скрыт; ряд кнопок справа: `Ui.Button(«Подробности»)` переключает видимость `details`, `Ui.Primary(«Закрыть»)` закрывает окно, пока работа идёт `IsEnabled = false`.
  - Чтение журнала: `DispatcherTimer` 250 мс. Каждый раз открывать `new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)` (если файла нет — пропустить), если длина меньше прочитанного места, начать с 0 и очистить всё показанное; читать новые байты, разбирать только полные строки (до `\n`, хвост оставить на следующий раз), UTF-8, убирать `\r`.
  - Разбор строки: `@step X` → `step.Text = X`; `@warn X` → дописать X в `warnings`; `@done X` → запомнить X как итог; `@error X` → с этой строки все следующие строки дописываются в текст ошибки. В `details` дописывать каждую строку без метки (`X`). После дописывания прокрутить `details` в конец.
  - Когда `process == null || process.HasExited`: дочитать журнал, остановить таймер, `bar.IsIndeterminate = false`, `bar.Value = bar.Maximum`. Код 0 (или `process == null` и нет ошибки): `bar.Foreground = Ui.Good`, `result` = итог `@done` (если его нет — «Готово»/«Done»/«Listo»), цвет `Ui.Good`. Иначе: `bar.Foreground = Ui.Warn`, `result` = текст ошибки (если пуст — последние 5 строк журнала), цвет `Ui.Warn`, и сразу показать `details`. `step` скрыть. Кнопка «Закрыть» включается и получает фокус (`IsDefault = true`).
  - Пока работа идёт, окно не закрывается: `Closing += (s, e) => { if (!finished) e.Cancel = true; }`.
  - Время: `Stopwatch` от создания окна, текст `«Прошло» + " " + m:ss`, обновлять в том же таймере; после конца не менять.
  - `process == null` (для снимков): разобрать журнал целиком сразу в конструкторе и показать итог как выше.
- `Menu.cs`:
  1) `Elevated(string script, string arguments, Window owner)` → `Elevated(string script, string arguments, Window owner, string[] heading)`. Внутри: `string log = Path.Combine(files, "work", Path.GetFileNameWithoutExtension(script) + ".log");` удалить старый файл (`try { File.Delete(log); } catch (IOException) { } catch (UnauthorizedAccessException) { }`); аргументы `"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + Quote(Path.Combine(files, script)) + arguments + " -Log " + Quote(log)`, `UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden`. `Process.Start` в `try`, при `Win32Exception` вернуть -1 (окно не показывать). Затем `using (process) { new ProgressWindow(owner, Say(heading), log, process, language).ShowDialog(); return process.ExitCode; }`, в `finally` — `owner.Activate()`. Цикл с `WaitForExit(100)` и `owner.IsEnabled` убрать (`ShowDialog` сам блокирует окно-хозяина).
  2) `RunInstall`: убрать `+ " -Hold"`, передать `T("Установка", "Installation", "Instalación")`.
  3) `Uninstall`: убрать `+ " -Hold"` из аргументов, передать `T("Удаление", "Removal", "Desinstalación")`.
  4) В `Program.Main` рядом с другими `--screenshot-...`: `if (args[0] == "--screenshot-progress") shot = new ProgressWindow(null, "Установка", args[2], null, 0);`.
- Не трогать: остальные окна, `Ui.cs`.
- Проверка: собрать меню во временную папку строкой `csc` из `START.bat` (в конец списка файлов добавить `"%DIR%\Progress.cs"`; путь вывода заменить на `<scratch>\Menu.exe`) → без ошибок и предупреждений. Сделать журнал `<scratch>\ok.log` (строки `@step Собираю профиль...`, `обычная строка`, `@warn не удалось сжать`, `@done ГОТОВО. Можно играть.`) и `<scratch>\bad.log` (`@step Собираю профиль...`, `строка`, `@error ОШИБКА: Frosty не смог создать ссылки`, `Что делать:`, `  1) ...`), снять `<scratch>\Menu.exe --screenshot-progress <scratch>\ok.png <scratch>\ok.log` и так же `bad.png`. Файлы png появились.
- Готово, когда: сборка чистая, оба снимка есть (смотрит главная сессия).

## [x] З3. `START.bat` без консоли, заставка и сборка только при изменениях
- Файлы: `BF1-Bots-Extra/files/start.ps1` (создать, UTF-8 с BOM), `BF1-Bots-Extra/START.bat` (переписать), `tools/scripts/makezip.py` (добавить `'files/Progress.cs'` и `'files/start.ps1'` в `names`).
- `start.ps1`:
  - `$files = $PSScriptRoot`, `$work = Join-Path $files 'work'`, `$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"`, создать `$work`, если нет.
  - Исходники по порядку: `Ui.cs Menu.cs Servers.cs Behaviour.cs WeaponsMenu.cs VehiclesCatalog.cs VehiclesMenu.cs AiPatch.cs AiPatchFields.cs Network.cs Progress.cs`.
  - Ключ: строки `"<имя> <SHA256>"` для каждого исходника плюс `"csc <SHA256 csc.exe>"`. Если `work\Menu.exe` есть и текст `work\Menu.key` равен ключу (`-ceq`), сразу `Start-Process "$work\Menu.exe"` и `exit 0`.
  - Иначе: заставка WinForms (`Add-Type -AssemblyName System.Windows.Forms, System.Drawing`): `Form` без рамки (`FormBorderStyle = None`), 380×120, `StartPosition = CenterScreen`, `TopMost = $true`, `ShowInTaskbar = $true`, `Text = 'BF1 Bots Extra'`, фон `#131417`. Внутри: надпись `BF1 BOTS EXTRA` (цвет `#F07A1E`, шрифт `Bahnschrift SemiBold` 11, слева сверху 24,18), надпись `Сборка меню… / Building the menu… / Creando el menú…` (цвет `#ECEAE4`, `Segoe UI` 10, 24,44), `ProgressBar` `Style = Marquee`, 24,80, ширина 332, высота 8; снизу полоска 3 px цвета `#F07A1E` (`Panel`, `Dock = Bottom`). `Show()`, `Refresh()`.
  - Удалить старые `Menu.exe` и `Menu.key`. Запустить `csc.exe` через `Start-Process -FilePath "$fw\csc.exe" -ArgumentList <строка> -RedirectStandardOutput "$work\build.log" -NoNewWindow -PassThru` с теми же ключами, что сейчас в `START.bat` (`/nologo /codepage:65001 /target:winexe /out:... /reference:...` — пути в кавычках внутри строки). Пока не закончил: `[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50`. Закрыть заставку.
  - Если `Menu.exe` появился: записать ключ в `Menu.key` (`[IO.File]::WriteAllLines`, UTF-8 без BOM), `Start-Process "$work\Menu.exe"`, `exit 0`. Иначе `[Windows.Forms.MessageBox]::Show(<последние 15 строк build.log> + "`n`nНе удалось собрать меню. / Could not build the menu. / No se pudo crear el menú.", 'BF1 Bots Extra', 'OK', 'Error')`, `exit 1`.
- `START.bat`: ровно
  ```bat
  @echo off
  rem The menu is built from its source (files\*.cs) by files\start.ps1, with the compiler and WPF that come with Windows, without a console window.
  start "" /min powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0files\start.ps1"
  ```
- Не трогать: `UNINSTALL.bat`, `2-play.bat`.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File BF1-Bots-Extra\files\start.ps1` **не запускать** (он открывает меню). Вместо этого: `Invoke-ScriptAnalyzer -Path BF1-Bots-Extra\files\start.ps1 -Severity Error,Warning` (ошибок нет; предупреждения перечислить в отчёте) и разбор без запуска: `[System.Management.Automation.Language.Parser]::ParseFile(<полный путь start.ps1>, [ref]$null, [ref]$e); $e.Count` → `0`. `python -I -m py_compile tools\scripts\makezip.py` без ошибок.
- Готово, когда: проверки чистые. Запуск `START.bat` проверяет главная сессия.

## [x] З4. Проверка целиком (главная сессия)
- Сборка через `START.bat` (заставка, меню открылось), второй запуск без сборки; снимки окна хода работы; `-DryRun` с `-Log`; `test-trial -DryRun`; `CLAUDE.md` (строка про сборку меню) и `docs/NOTES.md`.

# Гаджеты, холодное оружие и специализация у «Джаггернаута» (вторая просьба с GitHub, 19 декабря)

Оба слота гаджетов получают общий список (ракета переезжает сюда из второго оружия), холодное оружие берётся из списка штурмовика той же стороны, специализация штурмовика (в ней есть навык «Джаггернаут»). Защита: раньше «оба ящика», теперь «первое оружие из элитных» И «любой гаджет, кроме медицинского ящика и ракеты» (эти два есть у налётчика и инфильтратора). Наборы на карте убирают всё оружие (`RemoveAllExistingWeapons=True`), поэтому обычный боец это сочетание не получит.

## [x] Дж2. Гаджеты, холодное, специализация и новая защита в `Juggernaut.cs`
- Файл: `BF1-Bots-Extra/files/Juggernaut.cs` (изменить; BOM и переводы строк не менять, C# 5: без `$"…"`, `nameof`, `out var`; комментарии по-английски).

### Шаг 1. Данные
Массив `Free` (вместе с комментарием над ним) заменить на:
```csharp
    // The three slots that a Sentry kit leaves empty: gadget 1, gadget 2, second weapon. Each part holds one "no item" entry
    // in the game; the new items come after it.
    static readonly string[] Free = {
        "Gameplay/Weapons/Common/NoGadget1",
        "Gameplay/Weapons/Common/NoGadget2",
        "Gameplay/Weapons/Common/NoSecondaryWeapon",
    };
    const string MaximMG = "Gameplay/Weapons/FieldKits/ArmoredLMG/U_MaximMG0815";
    const string MedicBag = "Gameplay/Gadgets/Medic/Medicbag/U_MedicBag";
    const string FlareGun = "Gameplay/Gadgets/Scout/FlareGun/U_FlareGun_Elite";
    // Both gadget lists offer all of these. The first two are the defaults of the first and the second gadget.
    static readonly string[] Gadgets = {
        MedicBag,
        "Gameplay/Gadgets/Support/AmmoCrate/U_AmmoCrate",
        FlareGun,
        "Gameplay/Gadgets/Medic/Syringe/U_Syringe",
        "Gameplay/Gadgets/Medic/Wrench/U_Wrench",
        "Xpack0/Gameplay/Weapons/Gadgets/Support/Crossbow/U_Crossbow",
        "Xpack0/Gameplay/Weapons/Gadgets/Support/Crossbow/U_Crossbow_HE",
        "Gameplay/Gadgets/Assault/BreechGun/U_BreechGun",
        "Gameplay/Gadgets/Assault/BreechGun/U_BreechGun_Flak",
        "Gameplay/Gadgets/Assault/ATMine/U_ATMine",
        "Gameplay/Gadgets/Support/TripWireBomb/U_TripWireBomb",
        "Gameplay/Gadgets/Scout/LimpetMine/U_LimpetMine",
        "Gameplay/Gadgets/Assault/Dynamite/U_Dynamite",
    };
    // One set of perks: the Assault's (it holds the perk called Juggernaut).
    const string Specialization = "Gameplay/Kits/AssaultSpec";
```
`MainWeapons` и `RaiderClub` остаются.

### Шаг 2. Две функции перед `Kit` (после `Item`)
```csharp
    // The names of the items in the melee list of the side's Assault kit.
    static List<string> Melee(AssetManager am, string side) {
        EbxAssetEntry e = am.GetEbxEntry("Gameplay/Kits/" + side + "Assault");
        Need(e != null, side + "Assault not found");
        var parts = am.GetEbx(e).Objects.Where(o => o.GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(o, "UICategorySid")) == "ID_M_SOLDIER_MELEE").ToList();
        Need(parts.Count == 1, side + "Assault: expected one melee part, found " + parts.Count);
        return ((IList)Get(parts[0], "SelectableUnlocks")).Cast<PointerRef>().Select(p => am.GetEbxEntry(p.External.FileGuid).Name)
            .Where(n => n != "Gameplay/Weapons/Common/NoMeleeWeapon").ToList();
    }

    // Adds the items that the list of part `index` does not hold yet to its end. Nothing in the list moves.
    static void Extend(AssetManager am, Ebx file, List<int> starts, IList classes, IList fields, List<object> objects, int index, IEnumerable<string> items, List<int> arrays, Dictionary<string, string> expected, string source) {
        object part = objects[index];
        int array = (int)file.ReadU32(FieldPlace(file, starts, index, classes, fields, part, "SelectableUnlocks"));
        Need(!arrays.Contains(array), source + ": two parts share one list");
        arrays.Add(array);
        var have = ((IList)Get(part, "SelectableUnlocks")).Cast<PointerRef>().ToList();
        Need(have.Count > 0 && have.All(p => p.Type == PointerRefType.External), source + ": a list is empty or not external");
        List<uint> kept = have.Select(p => Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid))).ToList();
        List<byte[]> held = file.Elements(array, 4);
        Need(held.Count == kept.Count && Enumerable.Range(0, kept.Count).All(i => BitConverter.ToUInt32(held[i], 0) == kept[i]), source + ": a stored list is not the one Frosty reads");
        var listed = have.Select(p => am.GetEbxEntry(p.External.FileGuid)).Where(e => e != null).Select(e => e.Name).ToList();
        foreach (string item in items.Where(n => !listed.Contains(n, StringComparer.OrdinalIgnoreCase))) {
            string value;
            kept.Add(Item(am, file, item, out value));
            expected["o" + index + ".SelectableUnlocks[" + (kept.Count - 1) + "]"] = value;
        }
        file.Replace(array, kept.Select(v => BitConverter.GetBytes(v)).ToList());
    }
```

### Шаг 3. Функция `Kit`
Всё от комментария `// The three free slots: each part holds exactly one item` до комментария `// The root's id` (его оставить) заменить на код, который делает по порядку:
1. `var arrays = new List<int>(); var slots = new int[3];` для `k` 0..2: найти ровно одну часть `CustomizationUnlockParts`, чей список из одного элемента ссылается на `Free[k]` (как нынешний цикл, через `Refers`), записать её номер в `slots[k]`.
2. `Extend` для `slots[0]` с `Gadgets`, для `slots[1]` с `Gadgets`, для `slots[2]` с `MainWeapons`.
3. Первое оружие: часть с `UICategorySid` == `ID_M_SOLDIER_PRIMARY` (ровно одна), `Extend` с `MainWeapons.Concat(new[] { RaiderClub })`.
4. Холодное: часть `ID_M_SOLDIER_MELEE` (ровно одна), `Extend` с `Melee(am, side)`.
5. Специализация: часть `ID_M_SOLDIER_SPECIALIZATION` (ровно одна), `Extend` с `new[] { Specialization }`.
6. `DefaultSelectionIndex` (проверить, что был 0, записать, добавить в `expected`): `slots[0]` → 1, `slots[1]` → 2, часть специализации → 1. У `slots[2]` не менять (второе оружие по умолчанию пустое).
7. У части `slots[1]` `UICategorySid` пустой, поэтому меню её не показывает: проверить, что он `""`, записать `file.WriteBytes(FieldPlace(..., "UICategorySid"), BitConverter.GetBytes((uint)file.AddString("ID_M_SOLDIER_GADGET2")))` и `expected["o" + slots[1] + ".UICategorySid"] = "ID_M_SOLDIER_GADGET2";`.

### Шаг 4. Функция `Prefab`: защита из двух проверок и блока «И»
- Константы рядом с `UnlockOutputId`: `const int In1Id = 0x0b87d373, In2Id = 0x0b87d370, AndOutputId = 0x0b87df4b;`
- Образцы: unlock (MG + Villar) и float как сейчас. Образец «И»: среди `PropertyConnections` корня записи, где `Source` — `UnlockEntityData`, `Target` — `AndEntityData` с `Realm` == `Realm_ClientAndServer` и `InputCount` == 2, `TargetFieldId` == `In1Id`; взять первую (`andLink`), её `Target` — образец `sampleAnd` (номер в `objects`). `SourceFieldId` этой записи должен быть `UnlockOutputId`, и для неё тоже сделать `CheckRecord`. (Объявление `props` для этого перенести выше.)
- Новые объекты `AppendCopy` по порядку: `unlockA` (из unlock), `unlockB` (из unlock), `and` (из sampleAnd), `factor` (из float). Их номера `objects.Count` … `objects.Count + 3`; `starts.Count == objects.Count + 5`.
- `unlockA`: guid'ы `new[] { MaximMG, RaiderClub }.Concat(MainWeapons)` (через `RootId`), всего 6. `unlockB`: `Gadgets.Where(n => n != MedicBag && n != FlareGun)`, всего 11. У обоих `Logic` = `UnlockEntityLogic_OR`, свой массив (`AddArray(sampleGuids, …)`), свои `Flags` = `0x06000000 | (25 бит NewGuid("flags|juggernaut weapons"))` и то же с `"flags|juggernaut gadgets"`.
- `and`: `Realm` = то же число, что у unlock, `Flags` = `0x18000000 | (25 бит NewGuid("flags|juggernaut and"))`. `InputCount` не менять.
- `factor`: как сейчас.
- `Objects` корня: добавить все четыре.
- `EventConnections`: запись recheck-события скопировать дважды (Target = `unlockA + 1` и `unlockB + 1`).
- `PropertyConnections`, четыре новые записи: (а) копия `andLink`: Source `unlockA+1`, Target `and+1`; (б) копия `andLink`: Source `unlockB+1`, Target `and+1`, TargetFieldId `In2Id`; (в) копия записи unlock→CompareBool (как сейчас `conditionCopy`): Source `and+1`, SourceFieldId `AndOutputId`, Target `factor+1`, TargetFieldId `ConditionId`; (г) `damageCopy` как сейчас.
- Проверки после перечитывания исправить под новое число (объектов +4, событий +2, связей +4, `allowed` для новых значений — все четыре объекта) и проверить новые значения: у unlockA/unlockB `Logic` OR и списки guid, у «И» `Realm`, `InputCount` 2 и `Flags`, все четыре связи (кто с кем и какие поля), события ведут к обоим unlock.
- Печать: `  …MPSoldier_GameplayPrefab: +4 objects, N new values`; строку `protection:` в `Run` тоже на `+4 objects`.

### Шаг 5. Тексты
- Шапка файла: `with a medical crate, an ammo crate and a flare gun in its three free slots…` переписать: gadgets, melee weapons and a set of perks to choose; main weapons of the elite classes; 20 times less damage while it holds an elite first weapon and a gadget other than the medical crate and the flare gun.
- Комментарий перед `DamageFactor` и комментарий перед `Prefab`: то же правило вместо «both boxes».
- `ModSettings`: `Version` `1.1` → `1.2`, `Description` под то же.

- Не трогать: `Append`, `Registries`, `Teams`, `Soldier`, `Text`, `install.ps1`, другие файлы.
- Проверка: как в Дж1 (csc с `/r:` из задачи Дж1, запуск из `<run>` с базой `BF1-Bot-Elite-Deploy.fbmod`, вывод во временную папку). Ожидается 12 строк `ok (N changes)`, `verified BF1-Juggernaut.fbmod: 60 files, text, …`.
- Готово, когда: есть строка `verified`.
- Итог (19 декабря): сделано. 12 наборов `ok (86 changes)`, у UKG и UKM 87; префаб `+4 objects`; `verified … 60 files`; без базового мода StructDiff лишних типов не находит; пробная установка `check ok`. Отличие от плана: пустая строка в файле — указатель `0xFFFFFFFF`, проверяется само это значение. **Проверено в игре пользователем 19 декабря: всё работает.**

## [x] Б1. Предупреждение о брандмауэре в окне «Игра по сети»
Зачем: запрещающие входящие правила Windows на `bf1_no_drm.exe` хозяина дают другу вечный чёрный экран (проверено 19 декабря).
- Файлы: `BF1-Bots-Extra/files/Network.cs`, `BF1-Bots-Extra/files/Menu.cs` (изменить), `README_RU.txt`, `BF1-Bots-Extra/README_EN.txt`, `BF1-Bots-Extra/README_ES.txt` (по одной фразе).
- C# 5 (csc из .NET 4): без `?.`, `$""`, `dynamic`.
- Шаг 1, `Network.cs`: добавить `using System.Collections;`, `using System.IO;`, `using System.Reflection;` и перед классом окна новый класс:

```csharp
// Windows Firewall rules that block incoming connections to the host's game. Windows makes them when its question was
// answered with "Cancel", and it never asks again: the friend then hangs on a black loading screen.
internal static class Firewall {
    // True when an enabled inbound block rule for this program applies to a network this PC is on now.
    // Only reads the rules (no administrator rights, nothing is changed). false when they cannot be read.
    internal static bool Blocks(string exe) {
        try {
            string full = Path.GetFullPath(exe);
            object policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            int current = Convert.ToInt32(Get(policy, "CurrentProfileTypes"));
            foreach (object rule in (IEnumerable)Get(policy, "Rules")) {
                // Direction 1 = inbound, Action 0 = block.
                if (Convert.ToInt32(Get(rule, "Direction")) != 1 || Convert.ToInt32(Get(rule, "Action")) != 0 || !Convert.ToBoolean(Get(rule, "Enabled"))) continue;
                string program = Get(rule, "ApplicationName") as string;
                if (program == null || (Convert.ToInt32(Get(rule, "Profiles")) & current) == 0) continue;
                if (string.Equals(Environment.ExpandEnvironmentVariables(program), full, StringComparison.OrdinalIgnoreCase)) return true;
            }
        } catch (Exception) { }
        return false;
    }

    static object Get(object target, string name) { return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null); }

    // The commands that fix it, for PowerShell opened as administrator. The block rules of this program are switched off
    // (not deleted); the new rule lets in only the local networks of this PC and the Tailscale and Radmin VPN addresses.
    internal static string FixCommands(string exe) {
        string quoted = "'" + Regex.Replace(exe, "['\u2018\u2019\u201A\u201B]", "$0$0") + "'";
        return "Get-NetFirewallApplicationFilter | Where-Object Program -eq " + quoted
            + " | Get-NetFirewallRule | Where-Object Action -eq 'Block' | Disable-NetFirewallRule\r\n"
            + "New-NetFirewallRule -DisplayName 'BF1 Bots Extra: friends' -Direction Inbound -Action Allow -Program " + quoted
            + " -RemoteAddress LocalSubnet,100.64.0.0/10,26.0.0.0/8\r\n";
    }
}
```

- Шаг 2, `Network.cs`, конструктор `NetworkWindow`: прямо перед строкой `Button start = Ui.Primary(Say("Запустить как хозяин"…` вставить:

```csharp
        string exe = Path.Combine(menu.GameFolder, "bf1_no_drm.exe");
        if (Firewall.Blocks(exe)) {
            TextBlock alarm = Ui.Note(Say("Брандмауэр Windows блокирует подключения к игре: друг зависнет на чёрном экране. Нажмите кнопку ниже, откройте PowerShell от имени администратора («Пуск», правой кнопкой по PowerShell), вставьте (Ctrl+V), нажмите Enter и откройте это окно снова. Команды пускают только локальную сеть, Tailscale и Radmin VPN.",
                "Windows Firewall blocks connections to the game: your friend would hang on a black screen. Press the button below, open PowerShell as administrator (Start, right-click PowerShell), paste (Ctrl+V), press Enter and open this window again. The commands let in only the local network, Tailscale and Radmin VPN.",
                "El cortafuegos de Windows bloquea las conexiones al juego: tu amigo se quedaría en una pantalla negra. Pulsa el botón de abajo, abre PowerShell como administrador (Inicio, clic derecho en PowerShell), pega (Ctrl+V), pulsa Intro y vuelve a abrir esta ventana. Los comandos solo dejan entrar a la red local, Tailscale y Radmin VPN."));
            alarm.Foreground = Ui.Hex("#F5B48A");
            host.Children.Add(Ui.Margin(alarm, 0, 0, 0, 8));
            host.Children.Add(Ui.Margin(Ui.Button(Say("Скопировать команды исправления", "Copy the fix commands", "Copiar los comandos"),
                () => Clipboard.SetText(Firewall.FixCommands(exe))), 0, 0, 0, 10));
        }
```

- Шаг 3, `Menu.cs`: в строке `SettingsWindow.NoSave = …` добавить `|| args[0] == "--print-firewall"`; после блока `--print-join` добавить:

```csharp
        // For checks: --print-firewall <file> <program>: writes "blocked" or "clear" for the program, then the fix
        // commands. Changes nothing.
        if (args.Length >= 3 && args[0] == "--print-firewall") {
            File.WriteAllText(args[1], (Firewall.Blocks(args[2]) ? "blocked" : "clear") + "\r\n" + Firewall.FixCommands(args[2]), Encoding.UTF8);
            return;
        }
```

- Шаг 4, три README, конец раздела про игру по сети, по одной фразе на языке файла: «Если друг видит чёрный экран и долгую загрузку, хозяин открывает «Игра по сети»: меню покажет, не блокирует ли игру брандмауэр Windows, и даст команды исправления.» Названия кнопок брать как в этом разделе. Кодировку (BOM) и концы строк CRLF сохранить.
- Не трогать: запуск игры, установщик, остальные файлы. Правила брандмауэра не менять и PowerShell-команды из этой задачи не запускать.
- Проверка: собрать меню тем же списком файлов и ключами, что в `files/start.ps1`, во временную папку (вне репозитория), без предупреждений; меню не запускать без `--print-…`/`--screenshot-…`.
- Готово, когда: csc без ошибок и предупреждений.
- Итог (20 декабря): сделано. Формулировку «как открыть PowerShell администратором» поправила главная сессия. Сборка без предупреждений; `--print-firewall` на ПК хозяина: основная игра `clear` (правила выключены), копия ИИ-патча `blocked`; адреса разрешающего правила Windows принимает; вид окна проверен по снимку. Команды из кнопки целиком не запускались (запускались такие же, но только с адресами Tailscale).

# Пульт ИИ-патча 0.8.0 на русском и английском, кнопка отдельного сервера в меню (просьба пользователя, 20 декабря)

Разбор (главная сессия):
- Пульт 0.8.0: 1921 кусок текста (`extract.py`), из них 1644 уже есть в `tools/console-ru/dict`, новых 277. Английского словаря нет: переводить все 1921.
- Куски подготовлены в `<scratchpad сессии>\i18n`: `ru-new\zh_07.json` (277 новых для русского), `en\zh_01.json` … `en\zh_07.json` (все для английского). Ниже эта папка = `<i18n>`.
- Сервер пульт запускает так (`gui/engine.py` 0.8.0): `install_alpha_server(game)`, затем `deploy_and_launch({}, game, {"headless": True, "alpha_server": True}, profile=...)`; вход на свой сервер: `gui.server.join_friend(game, None, profile, local=True)`. Наш набор модов патч видит как профиль `custom:BF1_Extra` (проверено чтением: `ready=True`, `ModData/BF1_Extra`). Сервер запускается из `<игра>\BF1BOT_Alpha_Server\bf1_no_drm.exe`.

## [x] Л1. Два языка в наложении пульта
- Файлы: `tools/console-ru/overlay.js`, `tools/console-ru/build.py`, `tools/console-ru/README.md` (изменить); `tools/console-ru/dict-en/fixes.json` (создать, содержимое `{}`).
- `build.py`:
  1) Вынести сборку словаря в `def load_dict(folder, pkg)`: все `folder/dict_*.json` по имени, затем `catalog_names(pkg)`, удалить `None`, затем `folder/fixes.json` (`None` удаляет ключ), затем добавление коротких ключей «name（Key）» — ровно как сейчас. Если `folder` нет или в ней нет `dict_*.json`, вернуть то, что получилось (без ошибки).
  2) Словари: `ru = load_dict(HERE / "dict", pkg)`, `en = load_dict(HERE / "dict-en", pkg)`.
  3) Писать `<куда>/gui/static/i18n.js` = `"const LANG_DICTS = " + json.dumps({"ru": ru, "en": en}, ensure_ascii=False, indent=1) + ";\n" + overlay`. Файл `ru.js` больше не создаётся. `TAG_NEW = '<script defer src="./i18n.js"></script>'`.
  4) Bat-файлы: `ПУЛЬТ.bat` и `CONSOLE.bat` (строка `BAT_MENU`), `ИГРАТЬ.bat` и `PLAY.bat` (строка `BAT_GAME`).
  5) Печатать `built: ru N entries, en M entries`.
- `overlay.js`:
  1) Вместо `RU_DICT` везде `DICT`. В начале IIFE: `const KEY = "bf1extra-lang";` `let lang = null; try { lang = localStorage.getItem(KEY); } catch (e) {}` если `lang` не `"ru"`, `"en"`, `"zh"`, то `lang = (navigator.language || "").toLowerCase().startsWith("ru") ? "ru" : "en";` `const DICT = lang === "zh" ? {} : (LANG_DICTS[lang] || {});`
  2) `window.__i18nMissing = new Set(); window.__ruMissing = window.__i18nMissing;` и пополнять `__i18nMissing`.
  3) `alnum` дополнить не нужно (латиница, кириллица, цифры уже есть).
  4) Пропуск: элемент с атрибутом `data-no-i18n` и всё внутри не переводить (в `walk`, `fixText` по родителю через `closest("[data-no-i18n]")`, `fixAttr`).
  5) Переключатель: функция `addSwitch()` создаёт `<div data-no-i18n>` с `position:fixed;right:8px;bottom:8px;z-index:9999;display:flex;gap:4px;font-size:12px` и тремя кнопками `RU`, `EN`, `中文` (значения `ru`, `en`, `zh`); у текущей `font-weight:bold`. По щелчку `try { localStorage.setItem(KEY, value) } catch (e) {}` и `location.reload()`. Вызывать в `start()` до обхода (кнопки получают `style` на самих элементах, без классов страницы).
  6) При `lang === "zh"`: только `addSwitch()`, ни словаря, ни `MutationObserver`, ни обёрток `confirm`/`alert`, ни стиля, `lang` страницы не менять. Иначе `document.documentElement.lang = lang`.
- README: два языка, `dict-en/`, четыре bat-файла, переключатель внизу справа, `window.__i18nMissing`.
- Не трогать: `extract.py`, `merge.py`, `dict/*.json`.
- Проверка: `node --check tools/console-ru/overlay.js` (если `node` есть); `python -I -X utf8 tools/console-ru/build.py "<пакет 0.8.0>" "<i18n>\build-test"` печатает `built: ru N entries, en 0 entries` (en пока пуст, fixes `{}`); в `build-test\gui\static\index.html` ровно одна строка с `i18n.js`; в папке есть четыре bat-файла.
- Готово, когда: проверки выше прошли; папку `build-test` после проверки удалить.

## [x] Л2. Русский: 277 новых кусков
- Вход `<i18n>\ru-new\zh_07.json`, выход `<i18n>\ru-new\ru_07.json` (`{"номер": "перевод"}`, все номера).
- Правила и словарь как в П2 выше, плюс: 独立服/独立服务器=отдельный сервер; 开服=запуск сервера; 优化独立服=сервер с ИИ-патчем; 玩家精英兵=элитные классы игрока; 换边=смена команды; 联机=игра по сети; 客户端=клиент; 服务端=сервер; MSK=бот-мод (если стоит отдельно как имя мода, оставить MSK).
- Проверка: `python -I -X utf8 tools/console-ru/merge.py "<i18n>\ru-new" "<i18n>\ru-new" tools/console-ru/dict` печатает `merged 277`, создан `tools/console-ru/dict/dict_07.json`.

## [x] Л3. Английский: 7 кусков (по одному куску на поручение, номер куска в поручении)
- Вход `<i18n>\en\zh_NN.json`, выход `<i18n>\en-out\ru_NN.json` (имя с `ru_`, его ждёт `merge.py`; внутри английский), все номера.
- Надписи пульта ботов Battlefield 1: коротко, как на кнопках; обрывки переводить так, чтобы склейка с числами читалась. Словарь: 人机=bot; 精英兵=elite soldier; 部署=apply (настройки) / deploy (в игре: экран развёртывания); 一键部署并启动=Apply and start; 载具=vehicle; 兵种=class; 突击=Assault; 医疗=Medic; 支援=Support; 侦察=Scout; 征服=Conquest; 行动=Operations; 突袭=Rush; 团队死斗=Team Deathmatch; 抢攻=Domination; 前线=Frontlines; 战争信鸽=War Pigeons; 空降突击/空中突击=Air Assault; 空投=Supply Drop; 哨兵=Sentry; 喷火兵=Flame Trooper; 坦克猎手=Tank Hunter; 战壕奇兵=Trench Raider; 入侵者=Infiltrator; 资源方案=mod set; 原游戏资源=No mods; 房主=host; 独立服=dedicated server; 开服=start server; 换边=switch team; 预设=preset; 回退=rollback; 上游=bot mod; 宿主=game exe; 补丁=patch; MSK оставить MSK.
- Имена файлов, ключи настроек, числа, латиницу не менять. Ни одного иероглифа и китайской пунктуации в переводе.
- Проверка после всех семи: `python -I -X utf8 tools/console-ru/merge.py "<i18n>\en" "<i18n>\en-out" tools/console-ru/dict-en` печатает `merged 1921`.

## [x] Л4. Кнопки отдельного сервера в окне «Игра по сети»
- Файлы (изменить): `BF1-Bots-Extra/files/aipatch.py`, `BF1-Bots-Extra/files/Menu.cs`, `BF1-Bots-Extra/files/Network.cs`.
- `aipatch.py`:
  1) Новые режимы `server` и `join-local`: `aipatch.py <пакет> <игра> server <набор> <out>` и `... join-local <набор> <out>` (5 аргументов, как у `set`). Проверку числа аргументов в `main` поправить.
  2) `server`: `engine.install_alpha_server(game)`, затем `result = engine.deploy_and_launch({}, game, {"headless": True, "alpha_server": True}, profile="custom:" + набор)`; вывод `ok\t<result.get("arguments", "")>`.
  3) `join-local`: `from gui.server import join_friend`; `join_friend(game, None, "custom:" + набор, local=True)`; вывод `ok`.
  4) В `_get` добавить строку `cap\tserver_ai\t1|0` по `caps.get("server_ai", {}).get("available")`.
  5) Шапку файла дополнить описанием режимов.
- `Menu.cs` (рядом с `StartNetwork`):
  1) `internal bool HasServerPatch` : `NewBotMod(game.Text) && HasAlphaPatch(game.Text)`, пакет `AiPackage()` не пуст и его `gui\engine.py` содержит `def install_alpha_server` (при ошибке чтения false).
  2) `internal static string ServerFolder(string game)` = `Path.Combine(game, "BF1BOT_Alpha_Server")`.
  3) `WritePatchSettings(string arguments)` переделать в `WritePatchSettings(string arguments, string folder)` (пишет `folder\user.cfg`); прежний вызов передаёт `PatchFolder(game.Text)`. Для сервера ключи `user.cfg`: `CfgKeys` плюс `Server.SoldierRespawnTimeScale` и `SyncedGame.ManDownTimeModifier` (сделать `UserCfg(arguments, existing, keys)` с массивом ключей; для одиночной игры прежний `CfgKeys`).
  4) `internal void StartServer(Window owner)`: `GameOk()`, `GameClosed()`, `Installed` (как в `StartNetwork`); `options = CurrentOptions(); options.ApplyPatch(game.Text);` `WritePatchSettings(options.LaunchArguments(Pack), ServerFolder(game.Text))` с серверными ключами; `AiPatchTool.Run(AiPackage(), game.Text, files, "server", Pack)`; ошибка (`ErrorOf` или null) → `Message(owner, ...)` с текстом; иначе сообщение: «Сервер запускается без окна, это до минуты. Потом нажмите «Войти на свой сервер». Друзья подключаются к вашему адресу как обычно. Панель сервера: http://127.0.0.1:10721» (ru/en/es).
  5) `internal void JoinOwnServer(Window owner)`: `GameOk()`, без `GameClosed()` (сервер сам процесс игры); `AiPatchTool.Run(AiPackage(), game.Text, files, "join-local", Pack)`; ошибка → сообщение с текстом.
  6) `internal void OpenServerPanel()`: `Process.Start(new ProcessStartInfo("http://127.0.0.1:10721/") { UseShellExecute = true })`.
- `Network.cs`:
  1) Блок предупреждения брандмауэра вынести в `void AddFirewallAlarm(StackPanel panel, string exe)` без изменения текстов; для хозяина вызывать как сейчас.
  2) Если `menu.HasServerPatch`: под двумя карточками третья во всю ширину «Отдельный сервер (бот-мод v0.5 + ИИ-патч 0.8.0)» / «Dedicated server (bot mod v0.5 + AI patch 0.8.0)» / «Servidor dedicado (mod de bots v0.5 + parche de IA 0.8.0)». Внутри: пояснение (боты считаются в отдельном процессе без окна, игра не тормозит; на сервере наши моды и настройки ИИ-патча для сервера; друзья подключаются к вашему адресу кнопкой «Подключиться»); `AddFirewallAlarm(panel, <ServerFolder>\bf1_no_drm.exe)`, если этот файл есть; ряд из трёх кнопок: `Ui.Primary` «Запустить сервер» → `menu.StartServer(this)`, `Ui.Button` «Войти на свой сервер» → `menu.JoinOwnServer(this)`, `Ui.Button` «Панель сервера» → `menu.OpenServerPanel()`.
  3) Текст `warn`: вместо «бот-мод v0.4. ИИ-патч по сети не работает.» — «тот же бот-мод (v0.4 или v0.5). Обычная игра по сети идёт без ИИ-патча.» (и en/es так же).
- Не трогать: остальное поведение `Start`, `StartNetwork`, `PlayServer`.
- Проверка: сборка меню (ключи и список файлов из `files/start.ps1`, вывод во временную папку) без ошибок; `Menu.exe --screenshot-network <png>` из сборки, где рядом с `work\Menu.exe` лежат `aipatch.py` и копия `menu.ini` (как делали для `--screenshot-aipatch`); `python -I -m py_compile BF1-Bots-Extra/files/aipatch.py`; `ruff check BF1-Bots-Extra/files/aipatch.py`, если `ruff` доступен. Игру и сервер не запускать.

## [x] Л5. Проверка и записи (главная сессия)
- Собрать копию пульта в новую папку рядом с пакетом (путь в `CLAUDE.local.md`), открыть во встроенном браузере (ничего не применять и не запускать), обойти вкладки на RU и EN, `window.__i18nMissing`.
- Снимок окна «Игра по сети», diff, `docs/NOTES.md`, коммит. В игре сервер проверяет пользователь.

# План: джаггернаут у ботов отдельным классом (26 декабря)

Просьба людей: вражеские боты выходят нашим «Джаггернаутом». Часовой остаётся часовым. Патч с этой правкой кладём сразу в наш архив BF1-Bots-Extra (патч под MIT; бот-мод не кладём).

Как устроено:
- На бот-моде v0.5+ патч берёт номер набора из `SoldierCustomization` команды, но только места 6–11 и только по известным именам (`t5_pick`, `t5_rebuild`). Все шесть заняты, кавалерист (9) нужен конным ботам. Наш «Джаггернаут» стоит на месте 12.
- Тип патча №5 (`SentrySMG`, «часовой с ПП», бит 32 в `EliteMask`) в данных игры не встречается ни у одной стороны: отдаём его джаггернауту.
- Исходников 0.8.1 нет, а в ней свой набор адресов под v0.5.1 (`dinput8.dll` v0.5.1 другого размера). Поэтому не пересборка 0.8.0, а правка готового `files/dinput8.dll` 0.8.1 (`790df3a1…`) сценарием, который сверяет сумму и каждый заменяемый байт.
- Настройки в `[OfflineAI]`: `JuggernautPerTeam` (по умолчанию 1, 0 = выключено), `JuggernautEnemyOnly` (по умолчанию 1). Общий предел `ElitePerTeam` действует сверху.

Главный риск: неизвестно, принимает ли закрытый бот-мод номер набора больше 11. Показывает только проба в игре. Не примет: запасной путь — защита у части часовых (скрытый гаджет).

## [x] ДжБ1. Набор для ботов в `Juggernaut.cs`
- Файл: `BF1-Bots-Extra/files/Juggernaut.cs` (изменить; UTF-8 с BOM, CRLF, C# 5; комментарии по-английски, в стиле файла).
- Функция: `static Built Bot(AssetManager am, string side)` — копия `Gameplay/Kits/<side>Sentry` под именем `Gameplay/Kits/<side>Juggerbot`, возвращает `Built` так же, как `Kit`.
- Шаги:
  1. `Bot` по образцу `Kit` (те же проверки `Need`, `Ebx`, `ObjectStarts`, `FieldPlace`, `CheckString`, новые guid через `NewGuid("file|" + name)` и `NewGuid("root|" + name)`, та же сверка `Values` до и после). Общие куски можно вынести в маленькие функции, но вывод и результат `Kit` не менять.
  2. Строки корня: `Name` → новое имя; `ShortName` и `LabelSid` → `ID_M_JUGGERNAUT`; `LongName` → `JUGGERNAUT SOLDIER`; `KitId` → `juggerbot`. `Category` и `AllowedAsClientAuthorative` НЕ менять: набор остаётся скрытым от игрока (проверить `Need`, что Category = 1, а AllowedAsClientAuthorative = False).
  3. Часть с единственным элементом `Free[0]` (`NoGadget1`): её элемент 0 заменить на `Gadgets[1]` (`U_AmmoCrate`), длина списка та же (1). Через `Item` и `file.Replace(array, …)`, перед заменой та же проверка сохранённого списка, что в `Extend`. В `expected`: `o<номер>.SelectableUnlocks[0]` → значение из `Item`.
  4. Часть `ID_M_SOLDIER_PRIMARY` (в ней ровно 3 элемента: `NoPrimaryWeapon`, `MaximMG`, `U_VillarPerosa`; проверить `Need`): элемент 0 заменить на `MaximMG`, остальное и длину не менять. В `expected`: `o<номер>.SelectableUnlocks[0]`.
  5. Больше ничего в наборе не меняется. Печать `  <side>Juggerbot: ok (N changes)`.
  6. `Kits`: после 12 наборов `Kit` добавить 12 наборов `Bot` в том же порядке `Sides`; `Need(kits.Count == 24, …)`.
  7. `Registries`: после каждого `<side>Juggernaut` добавлять `<side>Juggerbot` той же стороны. `Teams`: добавлять оба, сначала `Juggernaut`, потом `Juggerbot` (места 12 и 13); печать должна показать `12 -> 14`.
  8. `ModSettings.Version` → `1.3`; в `Description` добавить фразу, что второй скрытый набор служит ботам с патчем из BF1 Bots Extra. Шапку файла (комментарий) дополнить одной строкой об этом.
- Не трогать: `Kit` по смыслу, `Prefab`, `Soldier`, `Text`, `DamageFactor`, `install.ps1`, меню, `AntMaps.cs`, `docs/`, папку игры, git-коммиты.
- Проверка (PowerShell, из корня репозитория; `$out` — любая новая временная папка):
  1. собрать `csc` в `$out\Juggernaut.exe` с теми же ключами `/r:`, что в `tools/build.ps1`, `$Run` = папка `run` инструментов;
  2. `Push-Location $out; .\Juggernaut.exe <run> "<папка игры>" $out\a\BF1-Juggernaut.fbmod`;
  3. то же с четвёртым аргументом `<репозиторий>\BF1-Bots-Extra\files\mods\BF1-Bot-Elite-Deploy.fbmod` и выводом в `$out\b\`.
- Готово, когда: оба запуска с кодом 0; `kits: 24`, `registries: 33`, `teams: 13`, у каждой команды `12 -> 14`, 12 строк `Juggernaut: ok` с прежним числом изменений и 12 строк `Juggerbot: ok`, `verified BF1-Juggernaut.fbmod: 72 files, text, …` (было 60).

## [x] ДжБ2. Вставка в патч 0.8.1 (главная сессия)
- `tools/ai-juggernaut/patch.py`: вход — `files/dinput8.dll` 0.8.1 (сумма сверяется), выход — новый файл. Правки: предел места в `t5_pick` и `t5_rebuild` 11 → 15; имя типа `SentrySMG` → `Juggerbot`; второе допустимое оружие типа 5 → MG 08/15; вставка в свободный хвост `.text`, которая для типа 5 проверяет «только врагам» и своё количество.
- `tools/ai-juggernaut/test.py`: загружает готовый файл в отдельный процесс Python (не в игру) и вызывает выбор набора на выдуманных данных.

## [x] ДжБ3. Пакет патча для пробы (главная сессия)
- Копия пакета 0.8.1 с нашим `dinput8.dll`, исправленным `manifest.json` и суммами прежних прокси (`790df3a1…`, `f9f02cb2…`) в списке известных, чтобы ставился поверх них.

## [x] ДжБ4. Проба в игре (пользователь)
- Бот-мод v0.5.1, наш патч, профиль с «Джаггернаутом». В журнале `bf1bot_test5.log` ждём `kit=Juggerbot index=13 stage=selected`, `primary_verified`, `spawned`.

## [ ] ДжБ5. После удачной пробы
- [x] Защита бота ×0,25 вместо ×0,05 (`Juggernaut.cs` 1.7). Собрано, в игре не проверено.
- [x] Три пункта в «Настройках ИИ-патча», пакет патча в `files/aipatch` и в архиве, кнопка «Поставить ИИ-патч» (`patch.ps1`). Проверено без игры.
- [x] Проба в игре 26 декабря, мод 1.7: пользователь «всё нормально». Матч короткий, Джаггернаут-бот вышел один раз и дожил до конца (2 мин 15 с), его гибели в журнале нет.
- [x] README (EN, ES), версия 2.6, текст выпуска `docs/releases/v2.6.md`, архив собран и проверен из чистой папки.
- [ ] Выложить v2.6 (GitHub, README страницы скачивания, открытая копия): после «да» пользователя.

## [x] ДжБ6. Класс элиты у ботов и очки за неё (главная сессия)
- Патч `67384cc7…` не помог: боты на экране смерти остались поддержкой и разведчиками, очков за элиту нет (26 декабря, пользователь).
- Новый патч `6cbf8c11…` (пакет `juggernaut3`): игра узнаёт о смене класса (`0xe70e10`, бит 0x80), класс проверяется, пока бот жив, строки `class_lost` и `class_at_end` в журнале. `Juggernaut.cs` 1.6: наборы «Джаггернаута» в `KitCategories` Часового (очки 200).
- Мод 1.6 поставлен пользователем 26 декабря, очки за элиту приходят. Патч `juggernaut3` поставлен 26 декабря, пользователь подтвердил: значки работают.

## [x] ДжБ7. Свой значок «Джаггернаута» (череп)
- Версия 1.4 испортила значки, исправлено в 1.5. Пользователь подтвердил 26 декабря: «значки заработали».
