// Settings window for the BF1 offline bot mod add-on. It stores the choices, runs install.ps1 / uninstall.ps1
// with administrator rights, and starts the game. Built on the target PC with the C# compiler of Windows (WPF).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

internal static class Program {
    [STAThread]
    static void Main(string[] args) {
        // --area=WxH: pretend the screen has that size, for checks of small screens; --size=WxH: the window has that size.
        List<string> rest = new List<string>();
        foreach (string a in args) {
            if (a.StartsWith("--area=") || a.StartsWith("--size=")) {
                string[] wh = a.Substring(7).Split('x');
                Size size = new Size(int.Parse(wh[0]), int.Parse(wh[1]));
                if (a.StartsWith("--area=")) DarkWindow.TestArea = size; else DarkWindow.TestSize = size;
            } else rest.Add(a);
        }
        args = rest.ToArray();
        Ui.Init();
        // The program is built into files\work; the add-on lives one level above.
        string files = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        // Pictures of windows must not change the player's saved choices.
        SettingsWindow.NoSave = args.Length >= 2 && (args[0].StartsWith("--screenshot") || args[0] == "--print-start" || args[0] == "--print-join" || args[0] == "--print-firewall");
        SettingsWindow menu = new SettingsWindow(files);
        // For checks: writes the file, folder and arguments that PLAY would use now (three lines), and exits. Starts nothing.
        if (args.Length >= 2 && args[0] == "--print-start") {
            File.WriteAllLines(args[1], menu.PreviewStart(), Encoding.UTF8);
            return;
        }
        // For checks: --print-join <file> <address>: writes the friend's address (or "rejected"), then, for an address, the
        // file, folder and arguments of the friend's start (three lines). Starts nothing.
        if (args.Length >= 3 && args[0] == "--print-join") {
            string address = Friends.Address(args[2]);
            List<string> lines = new List<string> { address ?? "rejected" };
            if (address != null) lines.AddRange(menu.PreviewJoin(address));
            File.WriteAllLines(args[1], lines.ToArray(), Encoding.UTF8);
            return;
        }
        // For checks: --print-firewall <file> <program>: writes "blocked" or "clear" for the program, then the fix
        // commands. Changes nothing.
        if (args.Length >= 3 && args[0] == "--print-firewall") {
            File.WriteAllText(args[1], (Firewall.Blocks(args[2]) ? "blocked" : "clear") + "\r\n" + Firewall.FixCommands(args[2]), Encoding.UTF8);
            return;
        }
        // Pictures of the windows, for checks: --screenshot[-weapons|-servers|-behaviour] <png> [tab] [--area=WxH] [--size=WxH]
        if (args.Length >= 2 && args[0].StartsWith("--screenshot")) {
            Window shot = menu;
            if (args[0] == "--screenshot-servers") shot = new ServersWindow(menu, 0);
            if (args[0] == "--screenshot-behaviour") shot = new BehaviourWindow(args.Length > 2 ? args[2] : menu.TweaksPath, 0);
            if (args[0] == "--screenshot-weapons") {
                WeaponsWindow weapons = new WeaponsWindow(files, 0);
                if (args.Length > 2) weapons.ShowTab(int.Parse(args[2]));
                shot = weapons;
            }
            if (args[0] == "--screenshot-vehicles") {
                VehiclesWindow vehicles = new VehiclesWindow(files, 0);
                if (args.Length > 2) vehicles.ShowTab(int.Parse(args[2]));
                shot = vehicles;
            }
            if (args[0] == "--screenshot-network") shot = new NetworkWindow(menu, 0);
            if (args[0] == "--screenshot-progress") shot = new ProgressWindow(null, "Установка", args[2], null, 0);
            if (args[0] == "--screenshot-aipatch") {
                AiPatchWindow aiPatch = new AiPatchWindow(files, menu.AiPackage(), menu.GameFolder, 0);
                if (args.Length > 2) aiPatch.ShowTab(int.Parse(args[2]));
                shot = aiPatch;
            }
            Ui.Snapshot(shot, args[1]);
            return;
        }
        menu.Closed += (s, e) => Application.Current.Shutdown();
        menu.Show();
        Application.Current.Run();
    }
}

internal sealed class SettingsWindow : DarkWindow {
    const string Pack = "BF1_Extra";
    internal static bool NoSave;
    readonly string files, store;
    readonly Dictionary<string, string> saved = new Dictionary<string, string>();
    readonly List<Action> translate = new List<Action>();
    int language;
    bool loading = true;

    ComboBox languages, sinai, weather, respawn;
    ScorePicker score;
    CheckBox ammo, cooldown, kits, eliteDeploy, juggernaut, eliteArmor, eliteBots, custom, seven, quick, aipatch;
    TextBox game;
    Border statusBox;
    TextBlock status, weaponsNote, vehiclesNote;
    Button behaviour, aiSettings, installPatch, network;

    // Russian, English, Spanish.
    static string[] T(string ru, string en, string es) { return new[] { ru, en, es }; }

    public SettingsWindow(string files) : base(true, false) {
        this.files = files;
        store = Path.Combine(files, "menu.ini");
        if (File.Exists(store))
            foreach (string line in File.ReadAllLines(store, Encoding.UTF8)) {
                int at = line.IndexOf('=');
                if (at > 0) saved[line.Substring(0, at)] = line.Substring(at + 1);
            }
        string system = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        language = int.Parse(Read("language", system == "ru" ? "0" : system == "es" ? "2" : "1"));
        Build();
        loading = false;
        Apply();
        Changed();
    }

    string Read(string key, string otherwise) { string v; return saved.TryGetValue(key, out v) ? v : otherwise; }
    bool On(string key, bool otherwise) { return Read(key, otherwise ? "y" : "n") == "y"; }
    string Say(string[] text) { return text[language]; }
    void Apply() { Dialog.SetLanguage(language); foreach (Action a in translate) a(); }

    // Text that follows the chosen language.
    T2 Caption<T2>(T2 element, string[] text) where T2 : FrameworkElement {
        FrameworkElement e = element;
        translate.Add(() => {
            if (e is TextBlock) ((TextBlock)e).Text = Say(text);
            else if (e is ContentControl) ((ContentControl)e).Content = Say(text);
            else if (e is Border && e.Tag is TextBlock) ((TextBlock)e.Tag).Text = Say(text).ToUpperInvariant();
        });
        return element;
    }

    void Tip(FrameworkElement element, string[] text) { translate.Add(() => element.ToolTip = Say(text)); }

    CheckBox Check(string key, bool otherwise, string[] text) {
        CheckBox box = Caption(new CheckBox { IsChecked = On(key, otherwise) }, text);
        box.Checked += (s, e) => Changed();
        box.Unchecked += (s, e) => Changed();
        return box;
    }

    Button Press(string[] text, Action action) { return Caption(Ui.Button("", action), text); }

    Border Card(string[] title, UIElement content) { return Caption(Ui.Card("", content), title); }

    void Build() {
        translate.Add(() => {
            Heading = Say(T("Настройки игры с ботами", "Bot game settings", "Ajustes de la partida con bots"));
            Subtitle("● " + Say(T("Боты без сети или с друзьями. Не для серверов EA", "Bots offline or with friends. Not for EA servers", "Bots sin conexión o con amigos. No para servidores de EA")), Ui.Warn);
        });

        // Header: bot behaviour (only with the AI patch), servers, language.
        behaviour = Press(T("Поведение ботов…", "Bot behaviour…", "Conducta bots…"), Behaviour);
        Tip(behaviour, T("Настройки ИИ-патча bf1_bot-Optimize: урон, запреты, классы ботов, техника.",
            "Settings of the bf1_bot-Optimize AI patch: damage, bans, bot classes, vehicles.",
            "Ajustes del parche de IA bf1_bot-Optimize: daño, prohibiciones, clases, vehículos."));
        Button servers = Press(T("Настроить серверы…", "Server settings…", "Ajustar servidores…"), Servers);
        aiSettings = Press(T("Настройки ИИ-патча…", "AI patch settings…", "Ajustes del parche IA…"), AiSettings);
        foreach (Button b in new[] { behaviour, aiSettings, servers }) { b.Height = 32; b.Margin = new Thickness(0, 0, 8, 0); }
        languages = Ui.Combo(new[] { "Русский", "English", "Español" }, language);
        languages.Width = 110;
        languages.SelectionChanged += (s, e) => { if (loading) return; language = languages.SelectedIndex; Apply(); Changed(); };
        HeaderRight.Children.Add(behaviour);
        HeaderRight.Children.Add(aiSettings);
        HeaderRight.Children.Add(servers);
        HeaderRight.Children.Add(languages);

        // Weapons
        ammo = Check("ammo", true, T("Бесконечные патроны (и у ботов)", "Unlimited ammo (bots too)", "Munición ilimitada (también bots)"));
        cooldown = Check("cooldown", false, T("Кулдаун гранат и гаджетов", "Grenade and gadget cooldown", "Granadas y gadgets con espera"));
        Tip(cooldown, T("С бесконечными патронами гранаты и гаджеты пополняются со временем, а не сразу.",
            "With unlimited ammo, grenades and gadgets refill over time instead of at once.",
            "Con munición ilimitada, granadas y gadgets se recargan con el tiempo y no al instante."));
        Button weaponSettings = Press(T("Настроить оружие…", "Weapon settings…", "Ajustar armas…"), Weapons);
        weaponSettings.HorizontalAlignment = HorizontalAlignment.Left;
        weaponSettings.Margin = new Thickness(0, 10, 0, 6);
        weaponSettings.MinWidth = 190;
        weaponsNote = Ui.Note("");
        custom = Check("c96", false, T("«C96 Особый» у санитара", "\"C96 Особый\" for the Medic", "«C96 Особый» para el Médico"));
        Tip(custom, T("Новый пистолет в выборе санитара рядом с обычным C96: магазин 20, 600 выстрелов в минуту. Вид и звук как у C96. Бесконечные патроны и настройки оружия на него не действуют. Название видно только в русской игре.",
            "A new pistol in the Medic's choice next to the usual C96: 20 rounds, 600 rounds a minute. Looks and sounds like the C96. Unlimited ammo and the weapon settings do not apply to it. Its name shows only in the Russian game.",
            "Una pistola nueva en la elección del Médico junto a la C96 normal: cargador de 20, 600 disparos por minuto. Se ve y suena como la C96. La munición ilimitada y los ajustes de armas no se aplican a ella. Su nombre solo se ve con el juego en ruso."));
        seven = Check("seven", false, T("Семь новых пушек (ZK-383, MG 42 и другие)", "Seven new weapons (ZK-383, MG 42 and more)", "Siete armas nuevas (ZK-383, MG 42 y más)"));
        Tip(seven, T("Новые пушки рядом с обычными, обычные не меняются. Штурмовик: ZK-383, Suomi KP/-31, MP 28, M1928A1, Type 2A. Санитар: AEK-971. Боец поддержки: MG 42. Бесконечные патроны и настройки оружия действуют и на них (в настройках: класс «Новые пушки»). Картинки в меню и имена в сообщениях об убийстве от других пушек. Названия видны только в русской игре.",
            "New weapons next to the usual ones, the usual ones do not change. Assault: ZK-383, Suomi KP/-31, MP 28, M1928A1, Type 2A. Medic: AEK-971. Support: MG 42. Unlimited ammo and the weapon settings apply to them too (in the settings: class «New weapons»). Pictures in the menu and kill feed names come from other weapons. Names show only in the Russian game.",
            "Armas nuevas junto a las normales, las normales no cambian. Asalto: ZK-383, Suomi KP/-31, MP 28, M1928A1, Type 2A. Médico: AEK-971. Apoyo: MG 42. La munición ilimitada y los ajustes de armas también se aplican a ellas (en los ajustes: clase «Armas nuevas»). Las imágenes del menú y los nombres en los mensajes de baja vienen de otras armas. Los nombres solo se ven con el juego en ruso."));
        Border weapons = Card(T("Оружие", "Weapons", "Armas"), Ui.Stack(ammo, cooldown, custom, seven, weaponSettings, weaponsNote));

        // Vehicles
        sinai = Ui.Combo(new string[0], 0);
        int sinaiStart = Math.Max(0, Array.IndexOf(Options.SinaiLevels, Read("sinai", "0")));
        translate.Add(() => {
            int chosen = sinai.Items.Count > 0 ? sinai.SelectedIndex : sinaiStart;
            bool before = loading;
            loading = true;
            Ui.Fill(sinai, new[] {
                Say(T("выкл", "off", "no")),
                Say(T("5 танков, 6 самолётов, 5 коней", "5 tanks, 6 planes, 5 horses", "5 tanques, 6 aviones, 5 caballos")),
                Say(T("8 танков, 9 самолётов, 8 коней", "8 tanks, 9 planes, 8 horses", "8 tanques, 9 aviones, 8 caballos")) }, chosen);
            loading = before;
        });
        sinai.SelectionChanged += (s, e) => Changed();
        Button vehicleSettings = Press(T("Настроить технику…", "Vehicle settings…", "Ajustar vehículos…"), Vehicles);
        vehicleSettings.HorizontalAlignment = HorizontalAlignment.Left;
        vehicleSettings.Margin = new Thickness(0, 10, 0, 6);
        vehicleSettings.MinWidth = 190;
        vehiclesNote = Ui.Note("");
        Border vehicles = Card(T("Техника", "Vehicles", "Vehículos"), Ui.Stack(
            Ui.Margin(Caption(Ui.Label(""), T("Синай, Захват: больше техники", "Sinai Conquest: more vehicles", "Sinaí Conquista: más vehículos")), 0, 0, 0, 8),
            sinai,
            Ui.Margin(Caption(Ui.Note(""), T("Только эта карта и режим. Другие карты как в игре.", "Only this map and mode. Other maps as in the game.", "Solo este mapa y modo. Otros mapas como el juego.")), 0, 10, 0, 0),
            vehicleSettings, vehiclesNote));

        // Elite classes
        kits = Check("kits", true, T("Больше наборов, возвращаются через минуту", "More kits, they return after a minute", "Más equipos, vuelven al cabo de un minuto"));
        Tip(kits, T("По два набора в ящике, после взятия возвращаются через минуту. Боты наборы не берут.",
            "Two kits in every crate, they come back a minute after being taken. Bots do not take kits.",
            "Dos equipos por caja, vuelven un minuto después de cogerlos. Los bots no los cogen."));
        eliteDeploy = Check("elite", false, T("Элитные классы в выборе класса", "Elite classes at deploy", "Clases de élite al desplegar"));
        Tip(eliteDeploy, T("Рейдер, огнемётчик, часовой, танкобой и инфильтратор появляются в выборе класса, как обычные классы. Наборы на карте остаются. Второе оружие можно взять из оружия других элитных классов.",
            "Trench Raider, Flame Trooper, Sentry, Tank Hunter and Infiltrator appear in the class choice like the usual classes. Kits on the map stay. The second weapon can be taken from the weapons of the other elite classes.",
            "Asaltante, Lanzallamas, Centinela, Cazatanques e Infiltrado aparecen al elegir clase como las clases normales. Los equipos del mapa siguen. El segundo arma puede ser un arma de las otras clases de élite."));
        juggernaut = Check("jugg", false, T("Класс «Джаггернаут»", "Juggernaut class", "Clase Juggernaut"));
        Tip(juggernaut, T("Новый класс в выборе класса: вид Часового, оружие элитных классов, два гаджета на выбор (ящики, ракета, шприц, ключ, арбалет, противотанковая пушка, мины, динамит), холодное оружие и навыки штурмовика. Урона получает в 20 раз меньше, чем Часовой, пока есть первое оружие и хотя бы один гаджет, кроме медицинского ящика и ракеты. Название видно только в русской игре.",
            "A new class in the class choice: the look of the Sentry, the weapons of the elite classes, two gadgets of your choice (crates, flare, syringe, repair tool, crossbow, AT rocket gun, mines, dynamite), melee weapons and the Assault's perks. Takes 20 times less damage than the Sentry while it has a first weapon and a gadget other than the medical crate and the flare. Its name shows only in the Russian game.",
            "Una clase nueva al elegir clase: el aspecto del Centinela, las armas de las clases de élite, dos accesorios a elegir (cajas, bengala, jeringuilla, herramienta, ballesta, cañón antitanque, minas, dinamita), armas cuerpo a cuerpo y las ventajas del Asalto. Recibe 20 veces menos daño que el Centinela mientras lleva un arma principal y un accesorio que no sea la caja médica ni la bengala. Su nombre solo se ve con el juego en ruso."));
        eliteArmor = Check("armor", false, T("Броня элитных классов ×2", "Elite class armor ×2", "Armadura de las clases de élite ×2"));
        Tip(eliteArmor, T("Элитные классы получают вдвое меньше урона, чем в игре (пули, ближний бой, взрывы). Здоровье у всех остаётся 100: меняется только броня элиток. Действует и на ботов-элиток, если они есть, и на наборы на карте.",
            "Elite classes take half of the damage they take in the game (bullets, melee, explosions). Health stays 100 for every class: only the armor of the elite classes changes. Works for the kits on the map too.",
            "Las clases de élite reciben la mitad del daño que en el juego (balas, cuerpo a cuerpo, explosiones). La vida sigue en 100 para todas las clases: solo cambia la armadura de las clases de élite. Vale también para los equipos del mapa."));
        eliteBots = Check("ebots", false, T("Элитные боты (нужен ИИ-патч)", "Elite bots (needs the AI patch)", "Bots de élite (requiere el parche IA)"));
        Tip(eliteBots, T("Часть ботов в каждой команде выходит элитными классами: часовым, огнемётчиком, танкобоем, рейдером или инфильтратором. Нужен ИИ-патч bf1_bot-Optimize v0.5.21 и его файл BF1-Bot-Elite-Deploy.fbmod в папке files\\mods (делается его программой «Подготовить элитные ресурсы»). Сколько их, каких классов и через сколько секунд приходит замена, задаётся в окне «Поведение ботов». Ружьё танкобоя стреляет без сошек, у игрока тоже.",
            "Some bots in each team come as elite classes: Sentry, Flame Trooper, Tank Hunter, Trench Raider or Infiltrator. Needs the AI patch bf1_bot-Optimize v0.5.21 and its file BF1-Bot-Elite-Deploy.fbmod in the files\\mods folder (made by its 'Prepare Elite Resources' tool). How many, which classes and the cooldown before a new one are set in the Bot behaviour window. The Tank Hunter rifle fires without a bipod, for the player too.",
            "Parte de los bots de cada equipo sale con clases de élite: Centinela, Lanzallamas, Cazatanques, Asaltante o Infiltrado. Requiere el parche IA bf1_bot-Optimize v0.5.21 y su archivo BF1-Bot-Elite-Deploy.fbmod en la carpeta files\\mods (lo crea su herramienta 'Prepare Elite Resources'). Cuántos, qué clases y la espera hasta el siguiente se ajustan en la ventana Conducta de los bots. El rifle del Cazatanques dispara sin bípode, también para el jugador."));
        Border elite = Card(T("Элитные классы", "Elite classes", "Clases de élite"), Ui.Stack(kits, eliteDeploy, juggernaut, eliteArmor, eliteBots,
            Ui.Margin(Caption(Ui.Note(""), T("Рейдер, огнемётчик, часовой, танкобой, инфильтратор", "Raider, Flame Trooper, Sentry, Tank Hunter, Infiltrator", "Asaltante, Lanzallamas, Centinela, Cazatanques, Infiltrado")), 48, 0, 0, 0)));

        // Match
        // The speed of soldier respawn, passed at start. "y" is the old x3 checkbox; it works for the bots too.
        respawn = Ui.Combo(new string[0], 0);
        int respawnStart = Math.Max(0, Array.IndexOf(Options.Respawns, Read("respawn", "y")));
        translate.Add(() => {
            int chosen = respawn.Items.Count > 0 ? respawn.SelectedIndex : respawnStart;
            bool before = loading;
            loading = true;
            Ui.Fill(respawn, new[] {
                Say(T("как в игре", "as in the game", "como el juego")), "×3", "×5", "×10" }, chosen);
            loading = before;
        });
        respawn.SelectionChanged += (s, e) => Changed();
        TextBlock revive = Caption(Ui.Label(""), T("Возрождение", "Respawn", "Reaparición"));
        revive.Width = 130;
        DockPanel respawnRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        respawnRow.Children.Add(revive);
        respawnRow.Children.Add(respawn);
        Tip(respawnRow, T("Во сколько раз быстрее возрождаются солдаты: вы и боты одинаково. В «Завоевании» обычно 15 секунд, при ×3 около 5. Техника при любом ускорении возвращается втрое быстрее. Применяется при нажатии «ИГРАТЬ».",
            "How many times faster soldiers respawn: you and the bots alike. In Conquest it is usually 15 seconds, at ×3 about 5. Vehicles come back three times faster at any speed. Takes effect when you press PLAY.",
            "Cuántas veces más rápido reaparecen los soldados: tú y los bots igual. En Conquista suele ser 15 segundos, con ×3 unos 5. Los vehículos vuelven tres veces más rápido a cualquier velocidad. Se aplica al pulsar JUGAR."));
        quick = Check("quick", false, T("Короткая сцена победы", "Short victory scene", "Escena de victoria corta"));
        Tip(quick, T("После последнего очка экран итогов появляется через 8 секунд, а не через 33: следующий матч начинается на 25 секунд раньше. Сам экран итогов бот-мод держит около 45 секунд, это не меняется. Для всех карт и режимов, нужна установка.",
            "After the last point the results screen comes up in 8 seconds instead of 33, so the next match starts 25 seconds sooner. The bot mod keeps the results screen itself for about 45 seconds, that stays. Every map and mode; needs Install.",
            "Tras el último punto la pantalla de resultados aparece en 8 segundos en vez de 33: la siguiente partida empieza 25 segundos antes. El mod de bots mantiene esa pantalla unos 45 segundos, eso no cambia. Todos los mapas y modos; hay que instalar."));
        aipatch = Check("aipatch", true, T("ИИ-патч для ботов", "AI patch for bots", "Parche de IA para los bots"));
        installPatch = Press(T("Поставить ИИ-патч", "Install the AI patch", "Instalar el parche de IA"), InstallPatch);
        installPatch.Height = 32;
        installPatch.Margin = new Thickness(0, 4, 0, 4);
        Tip(installPatch, T("ИИ-патч уже лежит в папке этого мода, скачивать ничего не нужно: боты умнее, элитные классы и «Джаггернаут» у ботов. Бот-мод (v0.4, v0.5 или v0.5.1) должен уже стоять в игре.",
            "The AI patch is already in this add-on's folder, nothing to download: smarter bots, elite classes and the Juggernaut for bots. The bot mod (v0.4, v0.5 or v0.5.1) must be in the game already.",
            "El parche de IA ya está en la carpeta de este complemento, no hay que descargar nada: bots más listos, clases de élite y el Juggernaut para los bots. El mod de bots (v0.4, v0.5 o v0.5.1) ya debe estar en el juego."));
        Tip(aipatch, T("Игра запускается через ИИ-патч (BF1BOT AI Patch): боты ведут себя умнее, а в его пульте можно включить элитных ботов. Патч ставится кнопкой «Поставить ИИ-патч» под этой галочкой, настройки патча меняются кнопкой «Настройки ИИ-патча» или в его пульте. Речи ботов в нём нет. Без галочки игра запускается как раньше.",
            "The game starts through the AI patch (BF1BOT AI Patch): the bots behave smarter, and elite bots can be switched on in its console. The patch is installed with the button «Install the AI patch» below; its settings are changed with the button «AI patch settings» or in its console. It has no bot speech. Without the tick the game starts as before.",
            "El juego se inicia con el parche de IA (BF1BOT AI Patch): los bots actúan con más cabeza y en su consola se pueden activar bots de élite. El parche se instala con el botón «Instalar el parche de IA» de abajo; sus ajustes se cambian con el botón «Ajustes del parche IA» o en su consola. No tiene voz de bots. Sin la marca el juego arranca como antes."));
        score = new ScorePicker(130) { Margin = new Thickness(0, 8, 0, 0), Value = Read("score", "1") };
        translate.Add(() => score.SetLanguage(language));
        score.Changed += Changed;
        Caption(score.Label, T("Очки, все режимы", "Score, all modes", "Puntos, cada modo"));
        // The game's own ticket scale, passed at start: no reinstall needed. TDM is 100 points at ×1.
        Tip(score, T("Сколько очков или билетов нужно для победы. Своё число: 5–1000 очков командного боя, остальные режимы меняются во столько же раз. Применяется при нажатии «ИГРАТЬ».",
            "Points or tickets needed to win. Own number: 5–1000 Team Deathmatch points, the other modes change by the same factor. Takes effect when you press PLAY.",
            "Puntos o tiques para ganar. Número propio: 5–1000 puntos de Duelo por equipos; los demás modos cambian en la misma proporción. Se aplica al pulsar JUGAR."));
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
        Border match = Card(T("Матч", "Match", "Partida"), Ui.Stack(quick, aipatch, installPatch, respawnRow, score, weatherRow));

        // Folders
        game = Ui.Field(Read("game", FindGame()), true);
        Border folders = Card(T("Папки", "Folders", "Carpetas"), Ui.Stack(
            FolderRow(T("Игра", "Game", "Juego"), game, "bf1_no_drm.exe|BF1OFFLINE.exe")));

        Grid row1 = Ui.Columns(1, 1), row2 = Ui.Columns(1, 1);
        row1.Margin = new Thickness(12, 12, 12, 0);
        row1.Children.Add(Ui.At(weapons, 0));
        row1.Children.Add(Ui.At(vehicles, 1));
        row2.Margin = new Thickness(12, 0, 12, 0);
        row2.Children.Add(Ui.At(elite, 0));
        row2.Children.Add(Ui.At(match, 1));
        folders.Margin = new Thickness(18, 6, 18, 6);

        // Status and actions
        status = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold };
        statusBox = new Border { Margin = new Thickness(18, 8, 18, 0), Padding = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = status };

        Grid actions = Ui.Columns(1, 1.4, 1);
        actions.Margin = new Thickness(12, 8, 12, 0);
        Button install = Press(T("Установить", "Install", "Instalar"), Install);
        Button play = Caption(Ui.Primary("", Play), T("ИГРАТЬ", "PLAY", "JUGAR"));
        Button remove = Press(T("Удалить мод", "Remove mod", "Quitar mod"), Uninstall);
        install.Height = remove.Height = 58;
        install.FontSize = remove.FontSize = 14;
        actions.Children.Add(Ui.At(install, 0));
        actions.Children.Add(Ui.At(play, 1));
        actions.Children.Add(Ui.At(remove, 2));

        Grid more = Ui.Columns(1, 1, 1, 1);
        more.Margin = new Thickness(12, 0, 12, 14);
        more.Children.Add(Ui.At(Press(T("Настроить ботов", "Bot settings", "Ajustes de bots"), Bots), 0));
        more.Children.Add(Ui.At(Press(T("Включить всё", "Turn all on", "Activar todo"), () => Everything(true)), 1));
        more.Children.Add(Ui.At(Press(T("Как в игре", "Original game", "Como el juego"), () => Everything(false)), 2));
        network = Press(T("Игра по сети…", "Play with friends…", "Jugar con amigos…"), Network);
        more.Children.Add(Ui.At(network, 3));

        Body = new GrowStack { Width = 780 }.Add(row1, true).Add(row2, true).Add(folders).Add(statusBox).Add(actions).Add(more);
    }

    DockPanel FolderRow(string[] name, TextBox box, string need) {
        DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        TextBlock label = Caption(Ui.Label(""), name);
        label.Width = 60;
        label.Foreground = Ui.Muted;
        Button pick = Ui.Button("…", () => Pick(box, need));
        pick.Width = 40; pick.Height = 30; pick.Padding = new Thickness(0); pick.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(pick, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(pick);
        row.Children.Add(box);
        return row;
    }

    void Everything(bool on) {
        loading = true;
        ammo.IsChecked = kits.IsChecked = on;
        // Turn all on makes the speed at least x3; As in the game puts it back to the game's own.
        if (on && respawn.SelectedIndex == 0) respawn.SelectedIndex = 1;
        sinai.SelectedIndex = on ? 2 : 0;
        // The cooldown and elite classes at deploy are a matter of taste, so "all on" leaves them as chosen.
        if (!on) { cooldown.IsChecked = custom.IsChecked = seven.IsChecked = quick.IsChecked = eliteDeploy.IsChecked = juggernaut.IsChecked = eliteArmor.IsChecked = eliteBots.IsChecked = false; score.Value = "1"; weather.SelectedIndex = 0; respawn.SelectedIndex = 0; }
        loading = false;
        Changed();
    }

    string Sinai { get { return Options.SinaiLevels[Math.Max(0, sinai.SelectedIndex)]; } }
    string Score { get { return score.Value; } }
    string Weather { get { return Options.Weathers[Math.Max(0, weather.SelectedIndex)]; } }
    string Respawn { get { return Options.Respawns[Math.Max(0, respawn.SelectedIndex)]; } }
    static string YN(CheckBox box) { return Ui.On(box) ? "y" : "n"; }

    internal Options CurrentOptions() {
        return new Options {
            Ammo = Ui.On(ammo), Cooldown = Ui.On(cooldown), Sinai = Sinai, Kits = Ui.On(kits), Respawn = Respawn, Score = Score, Weather = Weather,
            Elite = Ui.On(eliteDeploy), Juggernaut = Ui.On(juggernaut), Armor = Ui.On(eliteArmor), EliteBots = Ui.On(eliteBots) && !NewBotMod(game.Text), Custom = Ui.On(custom), Seven = Ui.On(seven) && Options.SevenReady(files), Quick = Ui.On(quick), Weapons = WeaponSettings.Signature(files), Vehicles = VehicleSettings.Signature(files)
        };
    }

    // Elite bots need the AI patch in the game folder and its resources mod in files\mods.
    internal bool EliteBotsReady {
        get { return HasAiPatch(game.Text) && File.Exists(Path.Combine(files, "mods", Options.EliteBotsMod)); }
    }
    // Seven new weapons need their files in files\mods (see Options.SevenMods).
    internal bool SevenReady { get { return Options.SevenReady(files); } }
    // v0.4 of the bot mod (bf1_no_drm.exe) has no separate elite bots.
    internal bool NewBot { get { return NewBotMod(game.Text); } }
    string Wanted { get { return CurrentOptions().Wanted; } }
    bool NeedsMods { get { return CurrentOptions().NeedsMods; } }

    bool Installed {
        get {
            if (!NeedsMods) return true;
            return Read("installed", "") == Wanted && File.Exists(Path.Combine(game.Text, "ModData", Pack, "Patch", "layout.toc"))
                && File.Exists(Path.Combine(game.Text, "CryptBase.dll"));
        }
    }

    void Changed() {
        if (loading) return;
        ForgetOldBuilds();
        behaviour.Visibility = File.Exists(TweaksPath) && HasAiPatch(game.Text) ? Visibility.Visible : Visibility.Collapsed;
        eliteBots.Visibility = NewBotMod(game.Text) ? Visibility.Collapsed : Visibility.Visible;
        // Without the patch the tick can only be switched off.
        eliteBots.IsEnabled = EliteBotsReady || Ui.On(eliteBots);
        // The AI patch tick is shown only when its folder is there.
        aipatch.Visibility = HasAlphaPatch(game.Text) ? Visibility.Visible : Visibility.Collapsed;
        aiSettings.Visibility = HasAlphaPatch(game.Text) ? Visibility.Visible : Visibility.Collapsed;
        installPatch.Visibility = PatchOffered ? Visibility.Visible : Visibility.Collapsed;
        network.Visibility = NewBotMod(game.Text) ? Visibility.Visible : Visibility.Collapsed;
        // Seven new weapons are hidden without their files in files\mods.
        seven.Visibility = Options.SevenReady(files) ? Visibility.Visible : Visibility.Collapsed;
        WeaponSettings chosen = WeaponSettings.Load(files);
        weaponsNote.Text = chosen.Empty ? Say(T("всё как в игре", "all as in the game", "todo como el juego"))
            : Say(T("изменено: стволов ", "changed: guns ", "cambiado: armas ")) + chosen.Weapons.Count + Say(T(", прицелов ", ", sights ", ", miras ")) + chosen.Zooms.Count
              + (chosen.Flame.Length > 0 ? Say(T(", огнемёт", ", flamethrower", ", lanzallamas")) : "")
              + (chosen.Artillery.Any(a => a.Length > 0) ? Say(T(", артобстрел", ", artillery", ", artillería")) : "");
        VehicleSettings vehicleChosen = VehicleSettings.Load(files);
        if (vehicleChosen.Empty) vehiclesNote.Text = Say(T("всё как в игре", "all as in the game", "todo como el juego"));
        else {
            var parts = new List<string>();
            if (vehicleChosen.Count("V") > 0) parts.Add(Say(T("машин ", "vehicles ", "vehículos ")) + vehicleChosen.Count("V"));
            if (vehicleChosen.Count("G") > 0) parts.Add(Say(T("оружия ", "guns ", "armas ")) + vehicleChosen.Count("G"));
            if (vehicleChosen.Count("E") > 0) parts.Add(Say(T("способностей ", "abilities ", "habilidades ")) + vehicleChosen.Count("E"));
            if (vehicleChosen.Count("P") > 0) parts.Add(Say(T("крыльев ", "wings ", "alas ")) + vehicleChosen.Count("P"));
            vehiclesNote.Text = Say(T("изменено: ", "changed: ", "cambiado: ")) + string.Join(", ", parts.ToArray());
        }
        bool ready = Installed;
        status.Text = ready
            ? "✔  " + Say(T("Готово: можно играть.", "Ready: you can play.", "Listo: puedes jugar."))
            : "⚠  " + Say(T("Настройки изменены: нажмите «Установить».", "Settings changed: press Install.", "Ajustes cambiados: pulsa Instalar."));
        status.Foreground = ready ? Ui.Hex("#7FD69A") : Ui.Hex("#F59A50");
        statusBox.Background = ready ? Ui.Hex("#14241A") : Ui.Hex("#2A1E12");
        statusBox.BorderBrush = ready ? Ui.Hex("#2F6B3E") : Ui.Hex("#6B4216");
        Save();
    }

    void Save() {
        if (NoSave) return;
        saved["language"] = language.ToString();
        saved["ammo"] = YN(ammo); saved["sinai"] = Sinai; saved["cooldown"] = YN(cooldown);
        saved["kits"] = YN(kits); saved["respawn"] = Respawn; saved["elite"] = YN(eliteDeploy); saved["armor"] = YN(eliteArmor);
        saved["ebots"] = YN(eliteBots); saved["c96"] = YN(custom); saved["quick"] = YN(quick); saved["jugg"] = YN(juggernaut); saved["seven"] = YN(seven);
        saved["aipatch"] = YN(aipatch);
        foreach (string old in new[] { "tanks", "planes", "cavalry", "limit" }) saved.Remove(old);
        saved["score"] = Score;
        saved["weather"] = Weather;
        saved["game"] = game.Text; saved.Remove("frosty");
        File.WriteAllLines(store, saved.Select(p => p.Key + "=" + p.Value).ToArray(), Encoding.UTF8);
    }

    void Pick(TextBox box, string need) {
        string shown = need.Replace("|", " / ");
        using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog { Description = shown, ShowNewFolderButton = false }) {
            if (Directory.Exists(box.Text)) dialog.SelectedPath = box.Text;
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            // need can list several files ("a|b"): the folder is good if it has any of them.
            if (!need.Split('|').Any(name => File.Exists(Path.Combine(dialog.SelectedPath, name)))) {
                Dialog.Show(this, shown + " ?", "BF1 Bots Extra", DialogKind.Warning);
                return;
            }
            box.Text = dialog.SelectedPath;
            Changed();
        }
    }

    static string FindGame() {
        var steam = new List<string> { @"C:\Program Files (x86)\Steam", @"C:\Games\Steam", @"D:\Steam", @"D:\SteamLibrary", @"E:\SteamLibrary" };
        object registry = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
        if (registry != null) steam.Add(registry.ToString().Replace('/', '\\'));
        foreach (string dir in steam.ToList()) {
            string list = Path.Combine(dir, @"steamapps\libraryfolders.vdf");
            if (File.Exists(list))
                foreach (Match m in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"")) steam.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        foreach (string dir in steam) {
            string candidate = Path.Combine(dir, @"steamapps\common\Battlefield 1");
            if (HasBotMod(candidate)) return candidate;
        }
        return "";
    }

    void Message(Window owner, string[] text) { Dialog.Show(owner ?? this, Say(text), "BF1 Bots Extra", DialogKind.Info); }

    bool GameOk() {
        if (HasBotMod(game.Text)) return true;
        Message(this, T("Укажите папку игры, где лежит bf1_no_drm.exe или BF1OFFLINE.exe.", "Choose the game folder with bf1_no_drm.exe or BF1OFFLINE.exe.", "Elige la carpeta del juego con bf1_no_drm.exe o BF1OFFLINE.exe."));
        return false;
    }

    static bool GameRunning() { return Process.GetProcessesByName("bf1_no_drm").Length + Process.GetProcessesByName("BF1OFFLINE").Length + Process.GetProcessesByName("bf1").Length > 0; }

    // v0.4 of the bot mod starts bf1_no_drm.exe. The old BF1OFFLINE.exe can stay in the folder next to it, so bf1_no_drm.exe counts first.
    internal static bool NewBotMod(string game) { return File.Exists(Path.Combine(game, "bf1_no_drm.exe")); }
    internal static string GameExe(string game) { return NewBotMod(game) ? "bf1_no_drm.exe" : "BF1OFFLINE.exe"; }
    internal static bool HasBotMod(string game) { return File.Exists(Path.Combine(game, "bf1_no_drm.exe")) || File.Exists(Path.Combine(game, "BF1OFFLINE.exe")); }
    // The AI patch (v0.3). Its bf1bot.dll and bf1bot_tweaks.ini are left next to the v0.4 files, so they count only without bf1_no_drm.exe.
    internal static bool HasAiPatch(string game) { return !NewBotMod(game) && File.Exists(Path.Combine(game, "bf1bot.dll")); }
    // The AI patch for v0.4 (BF1BOT_Alpha_Solo) lives in its own folder inside the game folder.
    internal static string PatchFolder(string game) { return Path.Combine(game, "BF1BOT_Alpha_Solo"); }
    // The AI patch's dedicated server (BF1BOT_Alpha_Server), made by its engine.install_alpha_server.
    internal static string ServerFolder(string game) { return Path.Combine(game, "BF1BOT_Alpha_Server"); }
    internal static bool HasAlphaPatch(string game) {
        if (!NewBotMod(game)) return false;
        string patch = PatchFolder(game);
        return File.Exists(Path.Combine(patch, ".bf1bot-alpha-solo")) && File.Exists(Path.Combine(patch, "bf1_no_drm.exe"))
            && File.Exists(Path.Combine(patch, "dinput8.dll")) && File.Exists(Path.Combine(patch, "bf1bot.dll"));
    }
    // True when the game or the bot mod changed after the AI patch was installed (its copies no longer match), or a file is missing.
    static bool PatchOutdated(string game) {
        string patch = PatchFolder(game);
        try {
            foreach (string name in new[] { "bf1_no_drm.exe", "navigation.bf1pack" }) {
                FileInfo a = new FileInfo(Path.Combine(game, name));
                FileInfo b = new FileInfo(Path.Combine(patch, name));
                if (!a.Exists || !b.Exists) return true;
                if (a.Length != b.Length || a.LastWriteTimeUtc != b.LastWriteTimeUtc) return true;
            }
            byte[] dinput = File.ReadAllBytes(Path.Combine(game, "dinput8.dll"));
            return !dinput.SequenceEqual(File.ReadAllBytes(Path.Combine(patch, "bf1bot.dll")));
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    // The game build from version.json, "" if unknown.
    string GameBuild() {
        try {
            if (game.Text.Length == 0) return "";
            string file = Path.Combine(game.Text, "version.json");
            if (!File.Exists(file)) return "";
            Match m = Regex.Match(File.ReadAllText(file), "\"build\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    // Mods made for another game build do not count: they are built again.
    void ForgetOldBuilds() {
        string build = GameBuild();
        if (build == "" || build == Read("build", "")) return;
        saved["installed"] = "";
        foreach (string key in saved.Keys.Where(k => k.StartsWith("built.")).ToList()) saved.Remove(key);
        saved["build"] = build;
    }

    bool GameClosed() {
        if (!GameRunning()) return true;
        Message(this, T("Сначала закройте игру.", "Close the game first.", "Cierra primero el juego."));
        return false;
    }

    static string Quote(string value) { return "\"" + value.TrimEnd('\\') + "\""; }

    // Returns the script's exit code, or -1 if administrator rights were refused. The script runs hidden with -Log;
    // the progress window reads the log file while it works.
    int Elevated(string script, string arguments, Window owner, string[] heading) {
        string log = Path.Combine(files, "work", Path.GetFileNameWithoutExtension(script) + ".log");
        try { File.Delete(log); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        var start = new ProcessStartInfo("powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + Quote(Path.Combine(files, script)) + arguments + " -Log " + Quote(log))
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        Process process;
        try { process = Process.Start(start); }
        catch (Win32Exception) { return -1; }
        try {
            using (process) {
                new ProgressWindow(owner, Say(heading), log, process, language).ShowDialog();
                return process.ExitCode;
            }
        }
        finally { owner.Activate(); }
    }

    int RunInstall(Options options, string pack, Window owner) {
        string arguments = " -Lang " + new[] { "ru", "en", "es" }[language] + " -Game " + Quote(game.Text)
            + options.InstallFlags + " -Pack " + pack;
        return Elevated("install.ps1", arguments, owner, T("Установка", "Installation", "Instalación"));
    }

    void Install() {
        Options options = CurrentOptions();
        if (!GameOk() || !GameClosed()) return;
        saved["installed"] = "";
        Save();
        if (RunInstall(options, Pack, this) == 0) saved["installed"] = options.Wanted;
        Changed();
    }

    void Uninstall() {
        if (!GameOk() || !GameClosed()) return;
        if (!Dialog.Show(this, Say(T("Убрать мод из папки игры? Наборы серверов в игре тоже удалятся, их настройки в меню останутся.",
            "Remove the mod from the game folder? The built server sets are removed too; their settings stay in the menu.",
            "¿Quitar el mod de la carpeta del juego? También se borran los conjuntos de servidores; sus ajustes quedan en el menú.")), "BF1 Bots Extra", DialogKind.YesNo)) return;
        if (Elevated("uninstall.ps1", " -Game " + Quote(game.Text), this, T("Удаление", "Removal", "Desinstalación")) == 0) {
            saved["installed"] = "";
            foreach (string key in saved.Keys.Where(k => k.StartsWith("built.")).ToList()) saved.Remove(key);
        }
        Changed();
    }

    // The AI patch is used when its tick is on and its folder is there.
    internal bool UsesAiPatch { get { return HasAlphaPatch(game.Text) && Ui.On(aipatch); } }

    // The AI patch starts only with arguments it knows: its dinput8.dll rejects the whole start otherwise (the log says
    // "stage=rejected"), the bot mod is not loaded and the game asks for the EA App. Everything else is left out.
    static readonly string[] PatchArguments = { "-dataPath", "-Server.SoldierRespawnTimeScale", "-SyncedGame.ManDownTimeModifier" };
    internal static string PatchOnly(string arguments) {
        return string.Join(" ", Regex.Matches(arguments, "(-\\S+)\\s+(\"[^\"]*\"|\\S+)").Cast<Match>()
            .Where(m => PatchArguments.Contains(m.Groups[1].Value)).Select(m => m.Value).ToArray());
    }

    // The patch ignores these start arguments, so they are written to its user.cfg instead (lines "Key value").
    static readonly string[] CfgKeys = { "Server.VehicleRespawnTimeScale", "Game.DisablePreRound", "GameSettings.DisablePreRound", "SyncedBFSettings.TicketCountScale", "SyncedBFSettings.WeatherSequencerState" };
    // The dedicated server takes these two from user.cfg too.
    static readonly string[] ServerCfgKeys = CfgKeys.Concat(new[] { "Server.SoldierRespawnTimeScale", "SyncedGame.ManDownTimeModifier" }).ToArray();
    internal static string[] UserCfg(string arguments, string[] existing, string[] keys) {
        List<string> lines = existing.Where(line => {
            string[] words = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length > 0 && !keys.Contains(words[0], StringComparer.OrdinalIgnoreCase);
        }).ToList();
        foreach (Match m in Regex.Matches(arguments, "(-\\S+)\\s+(\"[^\"]*\"|\\S+)")) {
            string key = m.Groups[1].Value.Substring(1);
            if (keys.Contains(key, StringComparer.OrdinalIgnoreCase)) lines.Add(key + " " + m.Groups[2].Value);
        }
        return lines.ToArray();
    }

    // What is started: the file, its folder and the arguments. The game's own exe, or the AI patch's exe when patch is true.
    internal string[] LaunchTarget(string arguments, bool patch) {
        if (patch) return new[] { Path.Combine(PatchFolder(game.Text), "bf1_no_drm.exe"), PatchFolder(game.Text), PatchOnly(arguments) };
        return new[] { Path.Combine(game.Text, GameExe(game.Text)), game.Text, arguments };
    }

    // What PLAY would start now, for checks: nothing is copied or started.
    internal string[] PreviewStart() { return LaunchTarget(CurrentOptions().LaunchArguments(Pack), UsesAiPatch); }

    // A start with -dataPath needs the game's CryptBase.dll next to the patch and the patch's own ModData folder.
    bool PrepareAiPatch() {
        string patch = PatchFolder(game.Text);
        try {
            FileInfo from = new FileInfo(Path.Combine(game.Text, "CryptBase.dll"));
            FileInfo to = new FileInfo(Path.Combine(patch, "CryptBase.dll"));
            if (!to.Exists || from.Length != to.Length || from.LastWriteTimeUtc != to.LastWriteTimeUtc) File.Copy(from.FullName, to.FullName, true);
            if (!Directory.Exists(Path.Combine(patch, "ModData"))) {
                Message(this, T("ИИ-патч не видит папку модов. Поставьте патч заново его установщиком.", "The AI patch cannot see the mods folder. Install the patch again with its installer.", "El parche de IA no ve la carpeta de mods. Instala el parche otra vez con su instalador."));
                return false;
            }
        }
        catch (IOException e) { return CopyFailed(e.Message); }
        catch (UnauthorizedAccessException e) { return CopyFailed(e.Message); }
        return true;
    }

    bool CopyFailed(string why) {
        Message(this, T("Не получилось положить CryptBase.dll в папку ИИ-патча. Без него моды там не включатся.\n\n" + why,
            "Could not put CryptBase.dll into the AI patch folder. Without it the mods do not load there.\n\n" + why,
            "No se pudo copiar CryptBase.dll a la carpeta del parche de IA. Sin él los mods no se cargan allí.\n\n" + why));
        return false;
    }

    // Writes the settings the patch takes from user.cfg in its folder; the file is removed when nothing is left for it.
    // The dedicated server's folder gets its own keys (ServerCfgKeys); the single-player folder gets CfgKeys.
    bool WritePatchSettings(string arguments, string folder) {
        string path = Path.Combine(folder, "user.cfg");
        try {
            Directory.CreateDirectory(folder);
            string[] existing = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
            string[] keys = folder == ServerFolder(game.Text) ? ServerCfgKeys : CfgKeys;
            string[] lines = UserCfg(arguments, existing, keys);
            if (lines.Length == 0) {
                if (File.Exists(path)) File.Delete(path);
            }
            else File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }
        catch (IOException e) { return CfgFailed(e.Message); }
        catch (UnauthorizedAccessException e) { return CfgFailed(e.Message); }
        return true;
    }

    bool CfgFailed(string why) {
        Message(this, T("Не получилось записать user.cfg в папку ИИ-патча.\n\n" + why,
            "Could not write user.cfg into the AI patch folder.\n\n" + why,
            "No se pudo escribir user.cfg en la carpeta del parche de IA.\n\n" + why));
        return false;
    }

    void Start(string arguments) {
        bool patch = UsesAiPatch;
        if (patch && PatchOutdated(game.Text)) {
            if (!Dialog.Show(this, Say(T("Файлы игры или бот-мода изменились после установки ИИ-патча. Поставьте патч заново: кнопка «Поставить ИИ-патч» в карточке «Матч». Запустить сейчас без патча?",
                "The game or bot mod files changed after the AI patch was installed. Install the patch again: the button «Install the AI patch» in the Match card. Start now without the patch?",
                "Los archivos del juego o del mod de bots cambiaron después de instalar el parche de IA. Instala el parche otra vez: el botón «Instalar el parche de IA» en la tarjeta Partida. ¿Iniciar ahora sin el parche?")), "BF1 Bots Extra", DialogKind.YesNo)) return;
            patch = false;
        }
        if (patch && arguments.Contains("-dataPath") && !PrepareAiPatch()) return;
        if (patch && !WritePatchSettings(arguments, PatchFolder(game.Text))) return;
        string[] target = LaunchTarget(arguments, patch);
        ProcessStartInfo start = new ProcessStartInfo(target[0], target[2]) { WorkingDirectory = target[1], UseShellExecute = false };
        if (patch) start.EnvironmentVariables["BF1BOT_ALPHA_SOLO"] = "1";
        Process.Start(start);
        // The watchdog reads the bot mod's log, which the AI patch start does not use.
        if (!patch) StartWatchdog();
    }

    // Closes the game when it freezes on the way to the main menu (see watchdog.ps1). It only reads the bot mod's log.
    void StartWatchdog() {
        // Not with v0.4: it does not write the runtime log that the watchdog reads.
        if (NewBotMod(game.Text)) return;
        string script = Path.Combine(files, "watchdog.ps1");
        if (!File.Exists(script)) return;
        try {
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + Quote(script)
                + " -Reports " + Quote(Path.Combine(game.Text, "reports"))) { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Win32Exception) { }
    }

    void Play() {
        if (!GameOk() || !GameClosed()) return;
        if (!Installed) {
            Message(this, T("Сначала нажмите «Установить».", "Press Install first.", "Pulsa primero Instalar."));
            return;
        }
        Options options = CurrentOptions();
        options.ApplyPatch(game.Text);
        Start(options.LaunchArguments(Pack));
    }

    // The network game window. Its address box remembers the friend's address (key friend in menu.ini).
    void Network() {
        if (!GameOk()) return;
        NetworkWindow window = new NetworkWindow(this, language) { Owner = this };
        window.ShowDialog();
    }

    internal string FriendAddress { get { return Read("friend", ""); } }

    internal void SaveFriend(string text) {
        saved["friend"] = text;
        Save();
    }

    // What the friend's start would use now, for checks: the file, the folder and the arguments. Nothing is started.
    internal string[] PreviewJoin(string address) { return LaunchTarget(Friends.JoinArguments(CurrentOptions().LaunchArguments(Pack), address), false); }

    // Starts the game for a network game with the same checks as PLAY. address = the host's address, null = this PC is the host.
    // Always the bot mod's own exe: no AI patch, no user.cfg, no CryptBase.dll, no BF1BOT_ALPHA_SOLO.
    internal void StartNetwork(string address, Window owner) {
        if (!GameOk() || !GameClosed()) return;
        if (!Installed) {
            Message(owner, T("Сначала нажмите «Установить».", "Press Install first.", "Pulsa primero Instalar."));
            return;
        }
        Options options = CurrentOptions();
        options.ApplyPatch(game.Text);
        string arguments = options.LaunchArguments(Pack);
        if (address != null) arguments = Friends.JoinArguments(arguments, address);
        string[] target = LaunchTarget(arguments, false);
        Process.Start(new ProcessStartInfo(target[0], target[2]) { WorkingDirectory = target[1], UseShellExecute = false });
    }

    bool Built(string pack) {
        return File.Exists(Path.Combine(game.Text, "ModData", pack, "Patch", "layout.toc")) && File.Exists(Path.Combine(game.Text, "CryptBase.dll"));
    }

    // Starts a saved server. Its mods get their own folder, built once; the main installation is not touched.
    internal bool PlayServer(Options options, string what, Window owner) {
        ForgetOldBuilds();
        if (!GameOk() || !GameClosed()) return false;
        // v0.4 has no elite bots.
        if (NewBotMod(game.Text)) options.EliteBots = false;
        // Weapon settings are the same for every server: they are part of what has to be built.
        options.Weapons = WeaponSettings.Signature(files);
        options.Vehicles = VehicleSettings.Signature(files);
        string pack = Pack;
        if (options.NeedsMods && !(Read("installed", "") == options.Wanted && Built(Pack))) {
            pack = Pack + "_" + options.Code;
            if (!(On("built." + pack, false) && Built(pack))) {
                if (!Dialog.Show(owner, Say(T("Такой набор модов ставится в первый раз: это несколько минут и около 200 МБ на диске. Установить?",
                    "This set of mods is built for the first time: a few minutes and about 200 MB of disk space. Install?",
                    "Este conjunto de mods se crea por primera vez: unos minutos y unos 200 MB de disco. ¿Instalar?")), "BF1 Bots Extra", DialogKind.YesNo)) return false;
                saved.Remove("built." + pack);
                Save();
                if (RunInstall(options, pack, owner) != 0) return false;
                saved["built." + pack] = "y";
                Save();
                Changed();
            }
        }
        if (!Dialog.Show(owner, Say(T("Запускаю. В игре выберите:\n\n", "Starting. In the game choose:\n\n", "Iniciando. En el juego elige:\n\n")) + what,
            "BF1 Bots Extra", DialogKind.OkCancel)) return false;
        options.ApplyPatch(game.Text);
        Start(options.LaunchArguments(pack));
        return true;
    }

    internal Dictionary<string, Options> LoadServers() {
        var servers = new Dictionary<string, Options>();
        foreach (var pair in saved.Where(p => p.Key.StartsWith("server."))) {
            Options options = Options.Parse(pair.Value);
            if (options != null) servers[pair.Key.Substring(7)] = options;
        }
        return servers;
    }

    internal void SaveServers(Dictionary<string, Options> servers) {
        foreach (string key in saved.Keys.Where(k => k.StartsWith("server.")).ToList()) saved.Remove(key);
        foreach (var pair in servers) saved["server." + pair.Key] = pair.Value.Store();
        Save();
    }

    void Servers() {
        ServersWindow window = new ServersWindow(this, language) { Owner = this };
        window.ShowDialog();
    }

    void Weapons() {
        WeaponsWindow window = new WeaponsWindow(files, language) { Owner = this };
        if (window.ShowDialog() == true) Changed();
    }

    void Vehicles() {
        VehiclesWindow window = new VehiclesWindow(files, language) { Owner = this };
        if (window.ShowDialog() == true) Changed();
    }

    internal string TweaksPath { get { return Path.Combine(game.Text, "bf1bot_tweaks.ini"); } }

    void Behaviour() {
        if (!GameOk()) return;
        BehaviourWindow window = new BehaviourWindow(TweaksPath, language) { Owner = this };
        window.ShowDialog();
    }

    internal string GameFolder { get { return game.Text; } }

    // The AI patch package that comes with this add-on (made by tools\ai-juggernaut\package.py).
    string BundledPatch { get { return Path.Combine(files, "aipatch"); } }

    // True when the add-on's own patch can be put into the game: it is not there, it is another one, or the bot mod changed after it.
    bool PatchOffered {
        get {
            return NewBotMod(game.Text) && AiPatchTool.IsPackage(BundledPatch)
                && (!HasAlphaPatch(game.Text) || !AiPatchTool.Installed(BundledPatch, game.Text) || PatchOutdated(game.Text));
        }
    }

    // Puts the add-on's own AI patch into the game: patch.ps1 runs the patch's own installer, which keeps the files it replaces.
    void InstallPatch() {
        if (!GameOk() || !GameClosed()) return;
        bool other = HasAlphaPatch(game.Text) && !AiPatchTool.Installed(BundledPatch, game.Text);
        if (!Dialog.Show(this, Say(T("Поставить в игру ИИ-патч 0.8.1 с «Джаггернаутом» для ботов?", "Install the AI patch 0.8.1 with the Juggernaut for bots?", "¿Instalar el parche de IA 0.8.1 con el Juggernaut para los bots?"))
            + (other ? "\n\n" + Say(T("Сейчас в игре стоит другая сборка ИИ-патча. Она будет заменена, её файл останется рядом как копия, настройки сохранятся.",
                "The game has another build of the AI patch now. It will be replaced; its file stays beside as a copy and the settings are kept.",
                "El juego tiene ahora otra versión del parche de IA. Se reemplazará; su archivo queda al lado como copia y los ajustes se conservan.")) : ""),
            "BF1 Bots Extra", DialogKind.YesNo)) return;
        string arguments = " -Lang " + new[] { "ru", "en", "es" }[language] + " -Game " + Quote(game.Text);
        if (Elevated("patch.ps1", arguments, this, T("Установка ИИ-патча", "AI patch installation", "Instalación del parche de IA")) == 0) aipatch.IsChecked = true;
        Changed();
    }

    // The AI patch package installed in the game: the add-on's own one if it is that one, else the folder saved as patchpkg
    // in menu.ini, else the one found next to the menu. "" = none.
    internal string AiPackage() {
        if (AiPatchTool.IsPackage(BundledPatch) && AiPatchTool.Installed(BundledPatch, game.Text)) return BundledPatch;
        string chosen = Read("patchpkg", "");
        if (AiPatchTool.IsPackage(chosen) && AiPatchTool.Installed(chosen, game.Text)) return chosen;
        return AiPatchTool.Find(files, game.Text);
    }

    // The dedicated server needs v0.4 or v0.5 of the bot mod with the AI patch installed, and a package whose engine has install_alpha_server.
    internal bool HasServerPatch {
        get {
            try {
                string package = AiPackage();
                if (string.IsNullOrEmpty(package) || !NewBotMod(game.Text) || !HasAlphaPatch(game.Text)) return false;
                return File.ReadAllText(Path.Combine(package, "gui", "engine.py")).Contains("def install_alpha_server");
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    // Starts the dedicated server without a window (aipatch.py server): its own folder and user.cfg, the same checks as StartNetwork.
    internal void StartServer(Window owner) {
        if (!GameOk() || !GameClosed()) return;
        if (!Installed) {
            Message(owner, T("Сначала нажмите «Установить».", "Press Install first.", "Pulsa primero Instalar."));
            return;
        }
        Options options = CurrentOptions();
        options.ApplyPatch(game.Text);
        if (!WritePatchSettings(options.LaunchArguments(Pack), ServerFolder(game.Text))) return;
        string[] answer = AiPatchTool.Run(AiPackage(), game.Text, files, "server", Pack);
        if (answer == null) {
            Message(owner, T("Сервер не ответил за минуту.", "The server did not answer within a minute.", "El servidor no respondió en un minuto."));
            return;
        }
        string error = AiPatchTool.ErrorOf(answer);
        if (error != null) {
            Message(owner, T("Сервер не запустился.\n\n" + error, "The server did not start.\n\n" + error, "El servidor no se inició.\n\n" + error));
            return;
        }
        Message(owner, T("Сервер запускается без окна, это до минуты. Потом нажмите «Войти на свой сервер». Друзья подключаются к вашему адресу как обычно. Панель сервера: http://127.0.0.1:10721",
            "The server starts without a window, it takes up to a minute. Then press \"Join my own server\". Friends connect to your address as usual. Server panel: http://127.0.0.1:10721",
            "El servidor se inicia sin ventana, tarda hasta un minuto. Después pulsa «Entrar a mi servidor». Los amigos se conectan a tu dirección como siempre. Panel del servidor: http://127.0.0.1:10721"));
    }

    // Connects this PC to its own dedicated server (aipatch.py join-local). The server is the game process, so the game is not checked as closed.
    internal void JoinOwnServer(Window owner) {
        if (!GameOk()) return;
        string[] answer = AiPatchTool.Run(AiPackage(), game.Text, files, "join-local", Pack);
        if (answer == null) {
            Message(owner, T("Не получилось подключиться к своему серверу: он не ответил за минуту.", "Could not connect to your own server: it did not answer within a minute.", "No se pudo conectar a tu servidor: no respondió en un minuto."));
            return;
        }
        string error = AiPatchTool.ErrorOf(answer);
        if (error != null) Message(owner, T("Не получилось подключиться к своему серверу.\n\n" + error, "Could not connect to your own server.\n\n" + error, "No se pudo conectar a tu servidor.\n\n" + error));
    }

    // The server panel in the browser (the dedicated server listens on this address on this PC).
    internal void OpenServerPanel() {
        Process.Start(new ProcessStartInfo("http://127.0.0.1:10721/") { UseShellExecute = true });
    }

    void AiSettings() {
        if (!GameOk()) return;
        string package = AiPackage();
        if (package.Length == 0) {
            Message(this, T("Папка ИИ-патча, который стоит в игре, не найдена. Укажите папку, из которой запускали его установщик (一键安装.bat).", "The folder of the AI patch installed in the game was not found. Choose the folder you ran its installer (一键安装.bat) from.", "No se encontró la carpeta del parche de IA instalado en el juego. Elija la carpeta desde la que ejecutó su instalador (一键安装.bat)."));
            using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog {
                Description = Say(T("Укажите папку пакета ИИ-патча: в ней лежит ПУЛЬТ.bat или 参数控制台.bat", "Choose the AI patch package folder: it holds ПУЛЬТ.bat or 参数控制台.bat", "Elija la carpeta del paquete del parche de IA: en ella está ПУЛЬТ.bat o 参数控制台.bat")),
                ShowNewFolderButton = false }) {
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                package = dialog.SelectedPath;
            }
            if (!AiPatchTool.IsPackage(package)) {
                Message(this, T("В этой папке нет ИИ-патча: нужны gui\\engine.py и gui\\runtime\\python.exe.", "This folder has no AI patch: it needs gui\\engine.py and gui\\runtime\\python.exe.", "Esta carpeta no tiene el parche de IA: hacen falta gui\\engine.py y gui\\runtime\\python.exe."));
                return;
            }
            if (!AiPatchTool.Installed(package, game.Text)) {
                Message(this, T("В игре стоит другая версия ИИ-патча, не из этой папки. Укажите папку, из которой запускали его установщик, или поставьте патч заново из этой.", "The game has another version of the AI patch, not the one from this folder. Choose the folder you ran its installer from, or install the patch again from this one.", "El juego tiene otra versión del parche de IA, no la de esta carpeta. Elija la carpeta desde la que ejecutó su instalador o instale el parche otra vez desde esta."));
                return;
            }
            saved["patchpkg"] = package;
            Save();
        }
        AiPatchWindow window = new AiPatchWindow(files, package, game.Text, language) { Owner = this };
        window.ShowDialog();
    }

    void Bots() {
        if (!GameOk()) return;
        string console = Directory.GetFiles(game.Text, "BF1_BotConfigConsole*.exe").OrderByDescending(f => f).FirstOrDefault();
        if (console == null) {
            Message(this, T("Консоли настройки ботов в папке игры нет.", "There is no bot config console in the game folder.", "No hay consola de bots en la carpeta del juego."));
            return;
        }
        Process.Start(new ProcessStartInfo(console) { WorkingDirectory = game.Text, UseShellExecute = true });
    }
}

// The score box of the match settings: "as in the game", the usual multipliers, and a field for an own number of points.
internal sealed class ScorePicker : StackPanel {
    public readonly TextBlock Label;
    readonly ComboBox list;
    readonly Spinner spinner;
    readonly TextBlock note;
    readonly DockPanel spinnerRow;
    int language;
    // True while the picker itself changes the list or the spinner: nothing is reported then.
    bool quiet;
    public event Action Changed;

    public ScorePicker(double labelWidth) {
        Label = Ui.Label("");
        Label.Width = labelWidth;
        list = new ComboBox();
        DockPanel row = new DockPanel();
        DockPanel.SetDock(Label, Dock.Left);
        row.Children.Add(Label);
        row.Children.Add(list);
        Children.Add(row);

        spinner = new Spinner(Options.MinPoints, Options.MaxPoints, 5, 100);
        note = Ui.Note("");
        note.VerticalAlignment = VerticalAlignment.Center;
        spinnerRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        DockPanel.SetDock(spinner, Dock.Right);
        spinnerRow.Children.Add(spinner);
        spinnerRow.Children.Add(note);
        Children.Add(spinnerRow);

        // Choosing a ready score puts its points into the spinner, so that "own number" starts from them.
        list.SelectionChanged += (s, e) => {
            if (quiet) return;
            int at = list.SelectedIndex;
            quiet = true;
            if (at >= 0 && at < Options.Scores.Length) spinner.Value = Options.Points(Options.Scores[at]);
            quiet = false;
            Refresh();
            if (Changed != null) Changed();
        };
        spinner.Changed += () => {
            Refresh();
            if (!quiet && Changed != null) Changed();
        };
        Fill(0);
    }

    string Say(string ru, string en, string es) { return new[] { ru, en, es }[language]; }

    // The list again, keeping the chosen item. Nothing is reported as changed.
    void Fill(int chosen) {
        List<string> items = new List<string>();
        items.Add(Say("как в игре", "as in the game", "como el juego"));
        foreach (string score in Options.Scores.Skip(1)) items.Add(Options.ScoreName(score));
        items.Add(Say("своё число…", "own number…", "número propio…"));
        quiet = true;
        Ui.Fill(list, items, chosen);
        quiet = false;
        Refresh();
    }

    // The second row, with the spinner, is there only when the own number is chosen. The note shows the multiplier of the spinner.
    void Refresh() {
        spinnerRow.Visibility = list.SelectedIndex == Options.Scores.Length ? Visibility.Visible : Visibility.Collapsed;
        note.Text = Say("Очки командного боя", "Team Deathmatch points", "Puntos de Duelo por equipos") + " (×" + Options.FromPoints(spinner.Value) + ")";
    }

    // Language of the list and of the note. The chosen item stays. Nothing is reported as changed.
    public void SetLanguage(int language) {
        this.language = language;
        Fill(Math.Max(0, list.SelectedIndex));
    }

    // The score as the game takes it ("0.75"). Setting it chooses a ready score, or the own number with the spinner at its points.
    public string Value {
        get {
            int at = Math.Max(0, list.SelectedIndex);
            return at < Options.Scores.Length ? Options.Scores[at] : Options.FromPoints(spinner.Value);
        }
        set {
            string known = Options.Known(value);
            int at = Array.IndexOf(Options.Scores, known);
            quiet = true;
            list.SelectedIndex = at >= 0 ? at : Options.Scores.Length;
            spinner.Value = Options.Points(known);
            quiet = false;
            Refresh();
        }
    }
}

// The settings of one match: what the ticks of the main window hold, or what a saved server holds.
internal sealed class Options {
    public static readonly string[] Scores = { "1", "0.5", "2", "3", "5" };
    // Own number of points for Team Deathmatch (100 as in the game): 5 to 1000, that is a score of 0.05 to 10.
    public const int MinPoints = 5, MaxPoints = 1000;
    // The score for a number of points: 75 becomes "0.75", 250 becomes "2.5", 100 becomes "1".
    public static string FromPoints(int points) { return (points / 100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }
    // The points for a score: "0.75" becomes 75. Anything unreadable or out of 5 to 1000 counts as 100.
    public static int Points(string score) {
        decimal value;
        if (!decimal.TryParse(score, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out value)) return 100;
        if (value < MinPoints / 100m || value > MaxPoints / 100m) return 100;
        return (int)Math.Round(value * 100m, MidpointRounding.AwayFromZero);
    }
    // Always a usable score: whatever is given, the result is a score the menu and the game accept ("garbage" becomes "1").
    public static string Known(string score) { return FromPoints(Points(score)); }
    // Name of a score in the list: x0.5 halves the points, so Team Deathmatch goes to 50 instead of 100.
    public static string ScoreName(string score) { return "×" + score + " (TDM " + Points(score) + ")"; }
    // The number given to the game: "2" becomes "2.0", "0.5" stays as it is.
    public static string Scale(string score) { return score.Contains(".") ? score : score + ".0"; }
    // SyncedBFSettings.WeatherSequencerState: -1 as in the game (random weather late in the round), 0 sun, 1 overcast, 2 rain, 3 fog, 4 thick fog, 5 storm.
    public static readonly string[] Weathers = { "-1", "0", "1", "2", "3", "4", "5" };
    // Speed of soldier respawn: as in the game, x3 (the old checkbox "y", on the bots too), x5, x10. Vehicles stay x3 (see RespawnArguments).
    public static readonly string[] Respawns = { "n", "y", "5", "10" };
    // Off, 5 tanks + 6 planes + 5 horses per base, 8 + 9 + 8.
    public static readonly string[] SinaiLevels = { "0", "565", "898" };
    public bool Ammo, Cooldown, Kits, Elite, Armor, EliteBots, Custom, Quick, Juggernaut, Seven;
    public string Sinai = "0", Score = "1", Weather = "-1", Respawn = "n";
    // Made on each PC by the AI patch's own tool (from the game files), so it is not in the zip.
    public const string EliteBotsMod = "BF1-Bot-Elite-Deploy.fbmod";
    // Seven new weapons (one menu checkbox): their mods in files\mods, all four must be there. Made by a third party, not in the zip.
    public static readonly string[] SevenMods = { "BF1-SevenWeapons-New.fbmod", "BF1-SevenWeapons-Menu.fbmod", "BF1-SevenWeapons-Menu-C96.fbmod", "BF1-SevenWeapons-New.anim" };
    public static bool SevenReady(string files) {
        foreach (string mod in SevenMods) if (!File.Exists(Path.Combine(files, "mods", mod))) return false;
        return true;
    }
    // Fingerprint of files\weapons.txt, "" when the weapons are as in the game. Not stored with a server.
    public string Weapons = "";
    public string Vehicles = "";

    static string YN(bool on) { return on ? "y" : "n"; }

    // What has to be built into the game folder. Respawn, score and weather are not part of it: they are passed at start.
    public string Wanted { get { return string.Join(",", new[] { YN(Ammo), Sinai, YN(Kits) }) + (Cooldown ? ",cooldown" : "") + (Elite ? ",elite2" : "") + (Armor ? ",armor" : "") + (EliteBots ? ",ebots2" : "") + (Custom ? ",c96" : "") + (Seven ? ",ported2" : "") + (Juggernaut ? ",jugg" : "") + (Quick ? ",q" : "") + (Weapons.Length > 0 ? ",w" + Weapons : "") + (Vehicles.Length > 0 ? ",v" + Vehicles : ""); } }
    public bool NeedsMods { get { return Wanted != "n,0,n"; } }
    // Short name of this combination, for its own folder in ModData.
    public string Code { get { return Wanted.Replace(",cooldown", "c").Replace(",elite2", "e").Replace(",armor", "a").Replace(",ebots2", "b").Replace(",ported2", "p").Replace(",jugg", "j").Replace(",", ""); } }

    public string InstallFlags {
        get {
            return " -Ammo " + YN(Ammo) + " -Sinai " + Sinai
                + " -Kits " + YN(Kits) + " -Respawn " + Respawn + " -Cooldown " + YN(Cooldown) + " -Elite " + YN(Elite) + " -Armor " + YN(Armor) + " -EliteBots " + YN(EliteBots) + " -Custom " + YN(Custom) + " -Seven " + YN(Seven) + " -Juggernaut " + YN(Juggernaut) + " -Quick " + YN(Quick) + " -Score " + Score + " -Weather " + Weather;
        }
    }

    // The AI patch reads its settings file at start and is used by every set of mods: elite bots are switched on only
    // for a set that holds their resources (without them the patch has nothing to give the bots).
    public void ApplyPatch(string game) {
        string ini = Path.Combine(game, "bf1bot_tweaks.ini");
        if (!File.Exists(ini) || !SettingsWindow.HasAiPatch(game)) return;
        try {
            IniFile file = new IniFile(ini);
            string want = EliteBots ? "1" : "0";
            if (file.Get("elite_kits", "enabled", "0") == want) return;
            file.Set("elite_kits", "enabled", want);
            file.Save();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Launch arguments of the speed: soldiers and their man-down time; vehicles stay x3 at any speed. "n" gives nothing.
    public static string RespawnArguments(string level) {
        switch (level) {
            case "y": return " -Server.SoldierRespawnTimeScale 0.33 -SyncedGame.ManDownTimeModifier 0.17 -Server.VehicleRespawnTimeScale 0.33";
            case "5": return " -Server.SoldierRespawnTimeScale 0.2 -SyncedGame.ManDownTimeModifier 0.1 -Server.VehicleRespawnTimeScale 0.33";
            case "10": return " -Server.SoldierRespawnTimeScale 0.1 -SyncedGame.ManDownTimeModifier 0.05 -Server.VehicleRespawnTimeScale 0.33";
            default: return "";
        }
    }

    public string LaunchArguments(string pack) {
        string arguments = NeedsMods ? "-dataPath \"ModData/" + pack + "\"" : "";
        arguments += RespawnArguments(Respawn);
        // Always: most of the freezes we saw were at the round restart that follows the warm-up.
        arguments += " -Game.DisablePreRound true -GameSettings.DisablePreRound true";
        if (Score != "1") arguments += " -SyncedBFSettings.TicketCountScale " + Scale(Score);
        if (Weather != "-1") arguments += " -SyncedBFSettings.WeatherSequencerState " + Weather;
        return arguments;
    }

    public string Store() { return string.Join(",", new[] { YN(Ammo), YN(Cooldown), Sinai, YN(Kits), Respawn, Score, YN(Elite), YN(Armor), YN(EliteBots), YN(Custom), Weather, YN(Quick), YN(Juggernaut), YN(Seven) }); }

    // Reads the current 14 fields (with the seven new weapons), the 13 (with the Juggernaut class), the 12 (with the short victory scene), the older 11 (with the weather), 10 (with the custom C96), 9 (with elite bots), 8, 7 and 6, and the old 9 (ammo,cooldown,limit,tanks,planes,cavalry,kits,respawn,score):
    // the two kinds of 9 differ in the 6th field, a score now and y/n (cavalry) then.
    public static Options Parse(string text) {
        string[] p = text.Split(',');
        bool oldNine = p.Length == 9 && (p[5] == "y" || p[5] == "n");
        if (p.Length >= 6 && p.Length <= 14 && !oldNine)
            return new Options {
                Ammo = p[0] == "y", Cooldown = p[1] == "y", Sinai = Level(p[2]), Kits = p[3] == "y", Respawn = RespawnLevel(p[4]), Score = Known(p[5]),
                Elite = p.Length >= 7 && p[6] == "y", Armor = p.Length >= 8 && p[7] == "y", EliteBots = p.Length >= 9 && p[8] == "y", Custom = p.Length >= 10 && p[9] == "y", Weather = p.Length >= 11 && Weathers.Contains(p[10]) ? p[10] : "-1", Quick = p.Length >= 12 && p[11] == "y", Juggernaut = p.Length >= 13 && p[12] == "y", Seven = p.Length >= 14 && p[13] == "y"
            };
        if (oldNine)
            return new Options {
                Ammo = p[0] == "y", Cooldown = p[1] == "y", Sinai = "0", Kits = p[6] == "y", Respawn = RespawnLevel(p[7]), Score = Known(p[8])
            };
        return null;
    }
    static string Level(string value) { return SinaiLevels.Contains(value) ? value : "0"; }
    static string RespawnLevel(string value) { return Respawns.Contains(value) ? value : "n"; }
}

