using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// A small editor for the AI patch's settings file. Only the values changed in the window are rewritten;
// every other line (including the patch's own comments) stays as it was.
internal sealed class IniFile {
    readonly string path, newline;
    readonly bool bom;
    readonly List<string> lines;

    public IniFile(string path) {
        this.path = path;
        byte[] data = File.ReadAllBytes(path);
        bom = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
        string text = new UTF8Encoding(false, true).GetString(data, bom ? 3 : 0, data.Length - (bom ? 3 : 0));
        // A file edited by hand may mix the two kinds of line ends: split on \n, keep the kind most lines use.
        string[] raw = text.Split('\n');
        int windows = raw.Count(l => l.EndsWith("\r"));
        newline = windows * 2 > raw.Length - 1 ? "\r\n" : "\n";
        lines = raw.Select(l => l.TrimEnd('\r')).ToList();
    }

    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    // The line holding the key, or -1. "insert" is where a missing key belongs (-1: no such section).
    int Find(string section, string key, out int insert) {
        string current = "";
        insert = -1;
        for (int i = 0; i < lines.Count; i++) {
            string line = lines[i].Trim();
            if (line.StartsWith("[") && line.EndsWith("]")) {
                current = line.Substring(1, line.Length - 2).Trim();
                if (Same(current, section)) insert = i + 1;
                continue;
            }
            if (!Same(current, section) || line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            insert = i + 1;
            int at = line.IndexOf('=');
            if (at > 0 && Same(line.Substring(0, at).Trim(), key)) return i;
        }
        return -1;
    }

    public string Get(string section, string key, string otherwise) {
        int insert, found = Find(section, key, out insert);
        return found < 0 ? otherwise : lines[found].Substring(lines[found].IndexOf('=') + 1).Trim();
    }

    public int Number(string section, string key, int otherwise) {
        int value;
        return int.TryParse(Get(section, key, ""), out value) ? value : otherwise;
    }

    public void Set(string section, string key, string value) {
        int insert, found = Find(section, key, out insert);
        if (found >= 0) lines[found] = key + "=" + value;
        else if (insert >= 0) lines.Insert(insert, key + "=" + value);
        else lines.AddRange(new[] { "[" + section + "]", key + "=" + value, "" });
    }

    public void Save() {
        string backup = path + ".before-menu";
        if (!File.Exists(backup)) File.Copy(path, backup);
        File.WriteAllText(path, string.Join(newline, lines.ToArray()), new UTF8Encoding(bom));
    }
}

internal sealed class BehaviourWindow : DarkWindow {
    // Weapon folders and gadget names as the patch itself lists them.
    static readonly string[] Shotguns = { "RemingtonM10", "Winchester1897", "BrowningA5", "SjogrenShotgun", "RemingtonModel1900" };
    static readonly string[] Flares = { "FlareGun" };
    static readonly string[] Wires = { "TripWire", "U_TripWireBomb", "U_TripWireGas", "U_TripWireBurn" };
    static readonly string[] Classes = { "assault", "medic", "support", "scout" };
    static readonly string[] Tanks = { "heavy_tank", "landship", "light_tank", "assault_tank" };
    static readonly string[] Planes = { "fighter", "attack_plane", "bomber", "heavy_bomber" };
    static readonly string[] EliteClasses = { "Sentry", "Flamethrower", "AntiTank", "Raider", "Runner" };

    readonly IniFile ini;
    readonly int language;
    readonly string title;
    Spinner dealt, taken, between, tanks, planes, horses;
    readonly Spinner[] weights = new Spinner[4];
    Spinner eliteCount, eliteCooldown;
    Spinner grenades, shotgunDelay, flak, guns, botRespawn;
    readonly CheckBox[] elites = new CheckBox[5];
    CheckBox shotguns, flares, mortar, wires, names, smoke;
    ComboBox history, side;
    // Control values as loaded, so that Save touches only what the player changed.
    readonly Dictionary<FrameworkElement, string> loaded = new Dictionary<FrameworkElement, string>();

    string Say(string ru, string en, string es) { return language == 0 ? ru : language == 1 ? en : es; }

    public BehaviourWindow(string path, int language) : base(false, true) {
        this.language = language;
        ini = new IniFile(path);
        title = Say("Поведение ботов", "Bot behaviour", "Conducta de los bots");
        Heading = title;
        Subtitle(Say("Настройки ИИ-патча. Начинают действовать при следующем запуске игры.",
            "Settings of the AI patch. They apply the next time the game starts.",
            "Ajustes del parche de IA. Se aplican la próxima vez que inicies el juego."), Ui.Muted);

        // Damage
        dealt = new Spinner(25, 300, 25, ini.Number("rules", "player_damage_dealt_percent", 100));
        taken = new Spinner(25, 300, 25, ini.Number("rules", "player_damage_taken_percent", 100));
        between = new Spinner(25, 300, 25, ini.Number("rules", "ai_damage_percent", 100));
        Border damageCard = Ui.Card(Say("Урон", "Damage", "Daño"), Ui.Stack(
            Ui.Margin(Ui.Note(Say("Урон по солдатам, % (100 = как в игре)", "Soldier damage, % (100 = normal)", "Daño a soldados, % (100 = normal)")), 0, 0, 0, 6),
            Line(Say("Ваш урон", "Your damage", "Tu daño"), dealt),
            Line(Say("Урон по вам (меньше = вы живучее)", "Damage you take (less = tougher)", "Daño que recibes (menos = más duro)"), taken),
            Line(Say("Боты друг по другу", "Bots against bots", "Bots contra bots"), between)));

        // Bans
        shotguns = Ui.Toggle(Say("дробовики", "shotguns", "escopetas"), Has("banned_weapons", Shotguns.Take(3)));
        flares = Ui.Toggle(Say("сигнальный пистолет", "flare gun", "pistola de bengalas"), Has("banned_gadgets", Flares));
        mortar = Ui.Toggle(Say("миномёт", "mortar", "mortero"), ini.Number("mortar", "enabled", 1) == 0);
        wires = Ui.Toggle(Say("растяжки", "trip wires", "cables trampa"), Has("banned_gadgets", Wires.Take(1)));
        Border bansCard = Ui.Card(Say("Запретить ботам", "Forbid for bots", "Prohibir a los bots"), Ui.Stack(shotguns, flares, mortar, wires));

        // Bot classes
        string[] titles = { Say("штурмовики", "assault", "asalto"), Say("медики", "medics", "médicos"), Say("поддержка", "support", "apoyo"), Say("разведчики", "scouts", "exploradores") };
        Grid classGrid = Ui.Columns(1, 1);
        classGrid.RowDefinitions.Add(new RowDefinition());
        classGrid.RowDefinitions.Add(new RowDefinition());
        for (int i = 0; i < 4; i++) {
            int weight = ini.Number("rules", "ban_" + Classes[i], 0) == 1 ? 0 : ini.Number("rules", "class_weight_" + Classes[i], 25);
            weights[i] = new Spinner(0, 100, 5, weight);
            StackPanel cell = Ui.Stack(Ui.Margin(Ui.Label(titles[i]), 0, 0, 0, 4), weights[i]);
            classGrid.Children.Add(Ui.At(Ui.Margin(cell, 4, 4, 4, 4), i % 2, i / 2));
        }
        Border classesCard = Ui.Card(Say("Классы ботов", "Bot classes", "Clases de bots"), Ui.Stack(
            Ui.Margin(Ui.Note(Say("Кого среди ботов больше (0 = никого)", "Bot classes (0 = none)", "Clases de los bots (0 = ninguna)")), 0, 0, 0, 6),
            classGrid));

        // Weapons by war side
        history = ComboFor(new[] {
            Say("любое (как в игре)", "any (as in the game)", "cualquiera (como el juego)"),
            Say("сначала своей стороны", "own side first", "primero las de su bando"),
            Say("только своей стороны (строго)", "own side only (strict)", "solo las de su bando (estricto)") },
            new[] { "off", "loose", "strict" }, ini.Get("rules", "faction_weapons", "off"));
        side = ComboFor(new[] {
            Say("команда 1 на этой карте: Антанта", "team 1 on this map: Entente", "equipo 1 en este mapa: Entente"),
            Say("команда 1 на этой карте: Центральные державы", "team 1 on this map: Central Powers", "equipo 1 en este mapa: Potencias Centrales") },
            new[] { "entente", "central" }, ini.Get("rules", "team1_faction", "entente"));
        Border sidesCard = Ui.Card(Say("Оружие по сторонам войны", "Weapons by war side", "Armas según el bando"),
            Ui.Stack(Ui.Margin(history, 0, 0, 0, 8), side));

        // Vehicles
        tanks = new Spinner(0, 100, 25, ini.Number("vehicle_claims", "heavy_tank", 50));
        planes = new Spinner(0, 100, 25, ini.Number("vehicle_claims", "fighter", 100));
        horses = new Spinner(0, 100, 25, ini.Number("vehicle_claims", "horse", 100));
        Border vehiclesCard = Ui.Card(Say("Техника", "Vehicles", "Vehículos"), Ui.Stack(
            Ui.Margin(Ui.Note(Say("Как часто боты садятся в технику, % (0 = только вы)", "How often bots take vehicles, % (0 = only you)", "Frecuencia con que los bots usan vehículos, % (0 = solo tú)")), 0, 0, 0, 6),
            Line(Say("танки", "tanks", "tanques"), tanks),
            Line(Say("самолёты", "planes", "aviones"), planes),
            Line(Say("лошади", "horses", "caballos"), horses)));

        // Varied names
        names = Ui.Toggle(Say("разные имена ботов", "varied bot names", "nombres variados"), ini.Number("rules", "random_bot_names", 0) == 1);
        Border namesCard = Ui.Card(Say("Имена ботов", "Bot names", "Nombres de bots"), names);

        // Elite bots (the AI patch's [elite_kits] section)
        string[] eliteNames = {
            Say("часовой", "Sentry", "Centinela"),
            Say("огнемётчик", "Flame Trooper", "Lanzallamas"),
            Say("танкобой", "Tank Hunter", "Cazatanques"),
            Say("рейдер", "Trench Raider", "Asaltante"),
            Say("инфильтратор", "Infiltrator", "Infiltrado") };
        eliteCount = new Spinner(0, 32, 1, ini.Number("elite_kits", "max_per_team", 1));
        eliteCooldown = new Spinner(0, 600, 10, ini.Number("elite_kits", "respawn_cooldown_s", 120));
        List<string> picked = ini.Get("elite_kits", "classes", "Sentry,Flamethrower").Split(',').Select(x => x.Trim()).ToList();
        for (int i = 0; i < 5; i++) elites[i] = Ui.Toggle(eliteNames[i], picked.Contains(EliteClasses[i], StringComparer.OrdinalIgnoreCase));
        StackPanel eliteLeft = Ui.Stack(
            Ui.Margin(Ui.Note(Say("Работает, когда в главном меню включено «Элитные боты».", "Works when 'Elite bots' is on in the main menu.", "Funciona cuando 'Bots de élite' está activado en el menú principal.")), 0, 0, 0, 6),
            Line(Say("Сколько в каждой команде (0 = нет)", "Per team (0 = none)", "Por equipo (0 = ninguno)"), eliteCount),
            Line(Say("Перерыв до замены, с", "Cooldown before a new one, s", "Espera hasta el siguiente, s"), eliteCooldown));
        StackPanel eliteRight = Ui.Stack(Ui.Margin(Ui.Label(Say("Какие классы", "Which classes", "Qué clases")), 0, 0, 0, 4),
            elites[0], elites[1], elites[2], elites[3], elites[4]);
        Ui.Margin(eliteRight, 12, 0, 0, 0);
        Grid eliteGrid = Ui.Columns(1, 1);
        eliteGrid.Children.Add(Ui.At(eliteLeft, 0));
        eliteGrid.Children.Add(Ui.At(eliteRight, 1));
        Border eliteCard = Ui.Card(Say("Элитные боты", "Elite bots", "Bots de élite"), eliteGrid);

        // In battle and guns
        grenades = new Spinner(25, 200, 5, ini.Number("grenades", "base_cooldown_pct", 55));
        shotgunDelay = new Spinner(0, 800, 100, ini.Number("rules", "shotgun_reaction_ms", 0));
        smoke = Ui.Toggle(Say("дым мешает ботам целиться", "smoke spoils their aim", "el humo les estropea la puntería"), ini.Number("rules", "smoke_sight", 0) == 1);
        Border fightCard = Ui.Card(Say("В бою", "In battle", "En combate"), Ui.Stack(
            Line(Say("Перерыв между гранатами, % (меньше = чаще)", "Pause between grenades, % (less = more often)", "Pausa entre granadas, % (menos = más seguido)"), grenades),
            Line(Say("Задержка выстрела из дробовика по вам, мс", "Shotgun delay before firing at you, ms", "Retraso de la escopeta contra ti, ms"), shotgunDelay),
            smoke));

        flak = new Spinner(5, 100, 5, FlakPercent(ini.Number("aircraft", "fixed_aa_pause_ticks", 24)));
        guns = new Spinner(0, 200, 25, ini.Number("fixed_weapons", "use_frequency_pct", 150));
        botRespawn = new Spinner(0, 120, 5, ini.Number("respawn", "bot_extra_seconds", 0));
        Border gunsCard = Ui.Card(Say("Орудия и возрождение", "Guns and respawn", "Cañones y reaparición"), Ui.Stack(
            Line(Say("Сила зениток у ботов, % (100 = без пауз)", "Bot anti-air fire, % (100 = no pauses)", "Fuego antiaéreo de los bots, % (100 = sin pausas)"), flak),
            Line(Say("Как часто садятся за орудия, %", "How often they man fixed guns, %", "Frecuencia con que usan cañones fijos, %"), guns),
            Line(Say("Боты возрождаются позже на, с", "Bots respawn later by, s", "Los bots reaparecen más tarde, s"), botRespawn)));

        Grid[] lines = { Ui.Columns(1, 1, 1), Ui.Columns(1, 1, 1), Ui.Columns(1, 1, 1), Ui.Columns(1) };
        foreach (Grid line in lines) line.Margin = new Thickness(12, line == lines[0] ? 12 : 0, 12, 0);
        lines[0].Children.Add(Ui.At(damageCard, 0));
        lines[0].Children.Add(Ui.At(bansCard, 1));
        lines[0].Children.Add(Ui.At(fightCard, 2));
        lines[1].Children.Add(Ui.At(classesCard, 0));
        lines[1].Children.Add(Ui.At(vehiclesCard, 1));
        lines[1].Children.Add(Ui.At(gunsCard, 2));
        lines[2].Children.Add(Ui.At(sidesCard, 0, 0, 2));
        lines[2].Children.Add(Ui.At(namesCard, 2));
        lines[3].Children.Add(eliteCard);

        // Buttons
        Button save = Ui.Primary(Say("Сохранить", "Save", "Guardar"), null);
        save.Height = 36;
        save.FontSize = 14;
        save.MinWidth = 140;
        save.Click += (s, e) => {
            try { if (Save()) Close(); }
            catch (Exception problem) { Dialog.Show(this, problem.Message, title, DialogKind.Warning); }
        };
        Button reset = Ui.Button(Say("Значения патча", "Patch defaults", "Valores del parche"), ResetDefaults);
        Button close = Ui.Button(Say("Отмена", "Cancel", "Cancelar"), () => Close());
        close.IsCancel = true;
        reset.MinWidth = 150;
        close.MinWidth = 120;
        StackPanel actions = Ui.Row(reset, close, save);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new Thickness(12, 4, 12, 12);

        GrowStack body = new GrowStack { Width = 1190 };
        foreach (Grid line in lines) body.Add(line, true);
        Body = body.Add(actions);

        foreach (FrameworkElement c in new FrameworkElement[] { dealt, taken, between, tanks, planes, horses, weights[0], weights[1], weights[2], weights[3], shotguns, flares, mortar, wires, names, history, side, eliteCount, eliteCooldown, elites[0], elites[1], elites[2], elites[3], elites[4], grenades, shotgunDelay, smoke, flak, guns, botRespawn })
            loaded[c] = State(c);
    }

    // The patch counts the ticks of silence in every 32; the window shows how much of the time the gun may fire.
    static int FlakPercent(int pause) { return (int)Math.Round((32 - Math.Max(0, Math.Min(31, pause))) * 100 / 32.0); }
    static int FlakPause(int percent) { return Math.Max(0, Math.Min(31, 32 - (int)Math.Round(percent * 32 / 100.0))); }

    // A label on the left and a number field on the right of one line.
    internal static DockPanel Line(string text, FrameworkElement control) {
        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = new Thickness(12, 0, 0, 0);
        DockPanel row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        row.Children.Add(Ui.Label(text));
        return row;
    }

    static ComboBox ComboFor(string[] shown, string[] values, string current) {
        ComboBox box = Ui.Combo(shown, Math.Max(0, Array.FindIndex(values, v => string.Equals(v, current, StringComparison.OrdinalIgnoreCase))));
        box.Tag = values;
        return box;
    }

    void ResetDefaults() {
        dealt.Value = taken.Value = between.Value = 100;
        shotguns.IsChecked = flares.IsChecked = mortar.IsChecked = wires.IsChecked = names.IsChecked = smoke.IsChecked = false;
        foreach (Spinner w in weights) w.Value = 25;
        history.SelectedIndex = side.SelectedIndex = 0;
        tanks.Value = 50;
        planes.Value = horses.Value = 100;
        eliteCount.Value = 1;
        eliteCooldown.Value = 120;
        grenades.Value = 55;
        shotgunDelay.Value = 0;
        flak.Value = 25;
        guns.Value = 150;
        botRespawn.Value = 0;
        for (int i = 0; i < 5; i++) elites[i].IsChecked = i < 2;
    }

    static string State(FrameworkElement c) {
        if (c is Spinner) return ((Spinner)c).Value.ToString();
        if (c is CheckBox) return Ui.On((CheckBox)c) ? "1" : "0";
        return ((ComboBox)c).SelectedIndex.ToString();
    }

    bool Changed(FrameworkElement c) { return State(c) != loaded[c]; }

    List<string> Listed(string key) {
        return ini.Get("rules", key, "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
    }

    bool Has(string key, IEnumerable<string> wanted) {
        List<string> list = Listed(key);
        return wanted.All(w => list.Contains(w, StringComparer.OrdinalIgnoreCase));
    }

    // Adds or removes one group of names, keeping whatever else is already banned.
    void Ban(string key, CheckBox box, string[] group) {
        if (!Changed(box)) return;
        List<string> list = Listed(key).Where(x => !group.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
        if (Ui.On(box)) list.AddRange(group);
        ini.Set("rules", key, string.Join(",", list.ToArray()));
    }

    void Value(Spinner box, string section, params string[] keys) {
        if (!Changed(box)) return;
        foreach (string key in keys) ini.Set(section, key, State(box));
    }

    bool Save() {
        if (weights.All(w => w.Value == 0)) {
            Dialog.Show(this, Say("Оставьте хотя бы один класс больше нуля.", "Leave at least one class above zero.", "Deja al menos una clase por encima de cero."), title, DialogKind.Info);
            return false;
        }
        if (eliteCount.Value > 0 && !elites.Any(e => Ui.On(e))) {
            Dialog.Show(this, Say("Выберите хотя бы один элитный класс или поставьте 0 ботов.", "Pick at least one elite class or set 0 bots.", "Elige al menos una clase de élite o pon 0 bots."), title, DialogKind.Info);
            return false;
        }
        if (!loaded.Keys.Any(c => Changed(c))) return true;
        Value(dealt, "rules", "player_damage_dealt_percent");
        Value(taken, "rules", "player_damage_taken_percent");
        Value(between, "rules", "ai_damage_percent");
        Ban("banned_weapons", shotguns, Shotguns);
        Ban("banned_gadgets", flares, Flares);
        Ban("banned_gadgets", wires, Wires);
        if (Changed(mortar)) ini.Set("mortar", "enabled", Ui.On(mortar) ? "0" : "1");
        for (int i = 0; i < 4; i++) {
            Value(weights[i], "rules", "class_weight_" + Classes[i]);
            // The patch's old on/off switch wins over the weight, so release it.
            if (Changed(weights[i]) && weights[i].Value > 0 && ini.Number("rules", "ban_" + Classes[i], 0) == 1) ini.Set("rules", "ban_" + Classes[i], "0");
        }
        foreach (ComboBox box in new[] { history, side })
            if (Changed(box)) ini.Set("rules", box == history ? "faction_weapons" : "team1_faction", ((string[])box.Tag)[box.SelectedIndex]);
        Value(tanks, "vehicle_claims", Tanks);
        Value(planes, "vehicle_claims", Planes);
        Value(horses, "vehicle_claims", "horse");
        if (Changed(names)) ini.Set("rules", "random_bot_names", State(names));
        Value(eliteCount, "elite_kits", "max_per_team");
        Value(eliteCooldown, "elite_kits", "respawn_cooldown_s");
        if (elites.Any(e => Changed(e)))
            ini.Set("elite_kits", "classes", string.Join(",", Enumerable.Range(0, 5).Where(i => Ui.On(elites[i])).Select(i => EliteClasses[i]).ToArray()));
        Value(grenades, "grenades", "base_cooldown_pct");
        Value(shotgunDelay, "rules", "shotgun_reaction_ms");
        Value(guns, "fixed_weapons", "use_frequency_pct");
        Value(botRespawn, "respawn", "bot_extra_seconds");
        if (Changed(smoke)) ini.Set("rules", "smoke_sight", State(smoke));
        if (Changed(flak)) ini.Set("aircraft", "fixed_aa_pause_ticks", FlakPause(flak.Value).ToString());
        ini.Save();
        return true;
    }
}
