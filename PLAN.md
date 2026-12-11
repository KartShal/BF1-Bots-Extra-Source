# План: элитные боты в окне «Поведение ботов»

Что выяснено (11 декабря):
- ИИ-патч bf1_bot-Optimize v0.5.21 сам выдаёт ботам элитные наборы. Настройки в `bf1bot_tweaks.ini` (папка игры), раздел `[elite_kits]`:
  - `enabled` — включает меню само (`Options.ApplyPatch` в `Menu.cs`, галочка «Элитные боты»); окно поведения его НЕ трогает;
  - `max_per_team` — сколько элитных ботов в каждой команде (патч принимает 0–256, 0 = выключено);
  - `respawn_cooldown_s` — через сколько секунд освободившееся место элитного бота снова можно занять (0 = сразу);
  - `classes` — через запятую из `Sentry, Flamethrower, AntiTank, Raider, Runner`;
  - `player_enabled` — не трогаем.
- Значения патча из коробки (файл `.before-elite`): `max_per_team=1`, `respawn_cooldown_s=120`, `classes=Sentry,Flamethrower`.
- Ресурсы всех пяти классов, включая `AntiTank`, есть в `BF1-Bot-Elite-Deploy.fbmod`.

## [x] 1. Карточка «Элитные боты» в окне поведения
- Файл: `BF1-Bots-Extra/files/Behaviour.cs` (изменить)
- Шаги:
  1) В `BehaviourWindow` рядом с другими массивами добавить
     `static readonly string[] EliteClasses = { "Sentry", "Flamethrower", "AntiTank", "Raider", "Runner" };`
     и поля `Spinner eliteCount, eliteCooldown;` и `readonly CheckBox[] elites = new CheckBox[5];`.
  2) В конструкторе после карточки «Имена ботов» создать:
     - `eliteCount = new Spinner(0, 32, 1, ini.Number("elite_kits", "max_per_team", 1));`
     - `eliteCooldown = new Spinner(0, 600, 10, ini.Number("elite_kits", "respawn_cooldown_s", 120));`
     - список выбранных: `ini.Get("elite_kits", "classes", "Sentry,Flamethrower")`, разбить по запятой, обрезать пробелы; `elites[i] = Ui.Toggle(имя, список содержит EliteClasses[i] без учёта регистра)`.
     - Имена (ru / en / es): часовой / Sentry / Centinela; огнемётчик / Flame Trooper / Lanzallamas; танкобой / Tank Hunter / Cazatanques; рейдер / Trench Raider / Asaltante; инфильтратор / Infiltrator / Infiltrado.
     - Карточка `Border eliteCard = Ui.Card(Say("Элитные боты", "Elite bots", "Bots de élite"), ...)`. Внутри `Ui.Columns(1, 1)` в одну строку:
       слева `Ui.Stack(` заметка `Ui.Note(Say("Работает, когда в главном меню включено «Элитные боты».", "Works when 'Elite bots' is on in the main menu.", "Funciona cuando 'Bots de élite' está activado en el menú principal."))` с отступом снизу 6 (как у других заметок), `Line(Say("Сколько в каждой команде (0 = нет)", "Per team (0 = none)", "Por equipo (0 = ninguno)"), eliteCount)`, `Line(Say("Перерыв до замены, с", "Cooldown before a new one, s", "Espera hasta el siguiente, s"), eliteCooldown)` `)`;
       справа `Ui.Stack(Ui.Margin(Ui.Label(Say("Какие классы", "Which classes", "Qué clases")), 0, 0, 0, 4), elites[0..4])` с левым отступом 12.
  3) Сетка карточек `cards`: строк станет 5 (цикл `for (int i = 0; i < 5; i++)`). `eliteCard` поставить в строку 3 на две колонки (`Ui.At(eliteCard, 0, 3, 2)`), `namesCard` сдвинуть в строку 4 (`Ui.At(namesCard, 0, 4, 2)`).
  4) Добавить `eliteCount, eliteCooldown` и все `elites[i]` в список, который заполняет `loaded` (в конце конструктора).
  5) `ResetDefaults`: `eliteCount.Value = 1; eliteCooldown.Value = 120;` выбраны только `elites[0]` и `elites[1]` (часовой и огнемётчик), остальные сняты.
  6) `Save`:
     - Проверка в начале, рядом с проверкой классов: если `eliteCount.Value > 0` и ни один `elites[i]` не включён — `Dialog.Show(this, Say("Выберите хотя бы один элитный класс или поставьте 0 ботов.", "Pick at least one elite class or set 0 bots.", "Elige al menos una clase de élite o pon 0 bots."), title, DialogKind.Info); return false;`
     - Перед `ini.Save()`: `Value(eliteCount, "elite_kits", "max_per_team"); Value(eliteCooldown, "elite_kits", "respawn_cooldown_s");` и, если изменилась хоть одна из `elites`, `ini.Set("elite_kits", "classes", string.Join(",", выбранные EliteClasses по порядку))`.
- Не трогать: ключи `enabled` и `player_enabled`, класс `IniFile`, `Menu.cs`, остальные карточки.
- Проверка:
  1) сборка той же строкой `csc`, что в `BF1-Bots-Extra/START.bat` (стр. 8), с `/out:` во временную папку (scratchpad); ожидается пустой вывод, без `error`.
  2) снимок окна делает архитектор (`Menu.exe --screenshot-behaviour <png> <копия bf1bot_tweaks.ini>`).
- Готово, когда: сборка без ошибок; на снимке карточка «Элитные боты» с двумя числами (сейчас в файле 3 и 10) и пятью галочками (включены часовой, огнемётчик, рейдер, инфильтратор).

## [x] 2. Подсказка галочки «Элитные боты» в главном меню
- Файл: `BF1-Bots-Extra/files/Menu.cs` (изменить), строки 178–180 (`Tip(eliteBots, T(...))`)
- Шаги: в трёх строках подсказки заменить начало «До 3 ботов в каждой команде выходят часовым, огнемётчиком, рейдером или инфильтратором.» на «Часть ботов в каждой команде выходит элитными классами: часовым, огнемётчиком, танкобоем, рейдером или инфильтратором.», а конец «Класс и число ботов задаются в настройках патча.» на «Сколько их, каких классов и через сколько секунд приходит замена, задаётся в окне «Поведение ботов».» Так же в английской и испанской строках (en: "Some bots in each team come as elite classes: Sentry, Flame Trooper, Tank Hunter, Trench Raider or Infiltrator." / "How many, which classes and the cooldown before a new one are set in the Bot behaviour window."; es: "Parte de los bots de cada equipo sale con clases de élite: Centinela, Lanzallamas, Cazatanques, Asaltante o Infiltrado." / "Cuántos, qué clases y la espera hasta el siguiente se ajustan en la ventana Conducta de los bots.").
- Не трогать: середину подсказки (про ИИ-патч и `BF1-Bot-Elite-Deploy.fbmod`), остальной код.
- Проверка: та же сборка `csc`, без ошибок.
- Готово, когда: сборка чистая, в `git diff` меняются только эти три строки.
