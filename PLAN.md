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

## [ ] 1а. Элитный танкобой ложится перед выстрелом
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

## [ ] 1б. Элитный танкобой охотится на танки (решение за пользователем)
Сейчас он от танков убегает (см. 1а). Почему бот-мод не признаёт его ружьё противотанковым, неизвестно: этот код в упакованном `bf1bot.dll`. Путь: в своём такте взять ближайшую вражескую технику до 120 м, навести (`human_set_aim`) и стрелять лёжа.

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
