// Own settings for each map and mode ("servers"). The game does not read them by itself: the player starts
// one from this window, and then chooses the same map and mode in the game.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

internal sealed class ServersWindow : DarkWindow {
    // Folder name of the level, Russian name, English name, modes of the level (letters of Modes).
    static readonly string[][] Maps = {
        new[] { "MP_Amiens", "Амьен", "Amiens", "CTDRBP" },
        new[] { "MP_Chateau", "Бальный блиц", "Ballroom Blitz", "CTDRBP" },
        new[] { "MP_Desert", "Синайская пустыня", "Sinai Desert", "CTDRBP" },
        new[] { "MP_FaoFortress", "Форт Фао", "Fao Fortress", "CTDRBP" },
        new[] { "MP_Forest", "Аргоннский лес", "Argonne Forest", "CTDRBP" },
        new[] { "MP_ItalianCoast", "Край империи", "Empire's Edge", "CTDRBP" },
        new[] { "MP_MountainFort", "Монте-Граппа", "Monte Grappa", "CTDRBP" },
        new[] { "MP_Scar", "Шрамы Сен-Кантена", "St. Quentin Scar", "CTDRBP" },
        new[] { "MP_Suez", "Суэц", "Suez", "CTDRBP" },
        new[] { "MP_Giant", "Тень гиганта", "Giant's Shadow", "CTDRBP" },
        new[] { "MP_Underworld", "Форт де Во", "Fort de Vaux", "CTDRBP" },
        new[] { "MP_Verdun", "Высоты Вердена", "Verdun Heights", "CTDRBP" },
        new[] { "MP_Fields", "Суассон", "Soissons", "CTDRBP" },
        new[] { "MP_Graveyard", "Прорыв", "Rupture", "CTDRBP" },
        new[] { "MP_Trench", "Ночи Нивеля", "Nivelle Nights", "CTDRP" },
        new[] { "MP_ShovelTown", "Захват Тагюра", "Prise de Tahure", "CTDRBP" },
        new[] { "MP_Bridge", "Крепость Брусилова", "Brusilov Keep", "CTDRBP" },
        new[] { "MP_Valley", "Галиция", "Galicia", "CTDRBP" },
        new[] { "MP_Ravines", "Лупковский перевал", "Łupków Pass", "CTDRBP" },
        new[] { "MP_Islands", "Альбион", "Albion", "CTDRP" },
        new[] { "MP_Volga", "Река Волга", "Volga River", "CTDRBP" },
        new[] { "MP_Tsaritsyn", "Царицын", "Tsaritsyn", "TDRBP" },
        new[] { "MP_Beachhead", "Мыс Геллес", "Cape Helles", "CTDRBP" },
        new[] { "MP_Ridge", "Ачи-Баба", "Achi Baba", "CTDRBP" },
        new[] { "MP_Harbor", "Зебрюгге", "Zeebrugge", "CTDRBP" },
        new[] { "MP_Naval", "Гельголандская бухта", "Heligoland Bight", "C" },
        new[] { "MP_Hell", "Пашендейл", "Passchendaele", "CTDRP" },
        new[] { "MP_River", "Капоретто", "Caporetto", "CTDRP" },
        new[] { "MP_Offensive", "Река Сомма", "River Somme", "CTDRBP" }
    };
    // Letter, Russian, English, Spanish.
    static readonly string[][] Modes = {
        new[] { "C", "Захват", "Conquest", "Conquista" },
        new[] { "T", "Командный бой (TDM)", "Team Deathmatch", "Duelo por equipos" },
        new[] { "D", "Превосходство", "Domination", "Dominación" },
        new[] { "R", "Штурм (Rush)", "Rush", "Asalto (Rush)" },
        new[] { "B", "Операции", "Operations", "Operaciones" },
        new[] { "P", "Голуби войны", "War Pigeons", "Palomas de guerra" }
    };

    readonly SettingsWindow main;
    readonly int language;
    readonly string windowTitle;
    // Own settings by "MP_Desert.C". Kept here until "save and close".
    readonly Dictionary<string, Options> own;

    readonly List<TreeViewItem> mapItems = new List<TreeViewItem>();
    TreeView tree;
    TextBlock title, state;
    Border card;
    CheckBox ammo, cooldown, eliteDeploy, juggernaut, eliteArmor, eliteBots, kits, custom, seven, quick;
    ComboBox sinai, weather, respawn;
    ScorePicker score;
    Button forget, play;
    bool showing;

    string Say(string ru, string en, string es) { return language == 0 ? ru : language == 1 ? en : es; }
    string MapName(string[] map) { return language == 0 ? map[1] + " (" + map[2] + ")" : map[2]; }
    string ModeName(string letter) { return Modes.First(m => m[0] == letter)[language + 1]; }

    // The selected tree item's key ("MP_Desert.C"), null for a map.
    string Key { get { TreeViewItem item = tree.SelectedItem as TreeViewItem; return item == null ? null : item.Tag as string; } }

    public ServersWindow(SettingsWindow main, int language) : base(false, true) {
        this.main = main;
        this.language = language;
        own = main.LoadServers();
        windowTitle = Say("Настройка серверов", "Server settings", "Ajustes de servidores");
        Heading = windowTitle;
        Body = Build();
        Mark();

        tree.SelectedItemChanged += (s, e) => Display();
        foreach (TreeViewItem map in mapItems)
            if (map.Items.Cast<TreeViewItem>().Any(n => own.ContainsKey((string)n.Tag))) map.IsExpanded = true;
        // The first mode with own settings, else the first mode of the first map.
        TreeViewItem start = null, startMap = mapItems[0];
        foreach (TreeViewItem map in mapItems)
            foreach (TreeViewItem mode in map.Items.Cast<TreeViewItem>())
                if (start == null && own.ContainsKey((string)mode.Tag)) { start = mode; startMap = map; }
        if (start == null) start = (TreeViewItem)mapItems[0].Items[0];
        startMap.IsExpanded = true;
        start.IsSelected = true;
    }

    Grid Build() {
        // Left: maps with their modes.
        tree = new TreeView();
        foreach (string[] map in Maps) {
            TreeViewItem node = new TreeViewItem();
            foreach (char letter in map[3]) node.Items.Add(new TreeViewItem { Tag = map[0] + "." + letter });
            tree.Items.Add(node);
            mapItems.Add(node);
        }

        // Right: title, state, settings card, forget, play, notes, buttons.
        title = new TextBlock { FontFamily = Ui.DisplayBold, FontSize = 24, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        state = Ui.Note("");
        state.Margin = new Thickness(0, 0, 0, 12);

        ammo = Ui.Toggle(Say("Бесконечные патроны (и у ботов)", "Unlimited ammo (bots too)", "Munición ilimitada (también bots)"), false);
        cooldown = Ui.Toggle(Say("Кулдаун гранат и гаджетов", "Grenade and gadget cooldown", "Granadas y gadgets con espera"), false);
        custom = Ui.Toggle(Say("«C96 Особый» у санитара", "\"C96 Особый\" for the Medic", "«C96 Особый» para el Médico"), false);
        seven = Ui.Toggle(Say("Семь новых пушек (ZK-383, MG 42 и другие)", "Seven new weapons (ZK-383, MG 42 and more)", "Siete armas nuevas (ZK-383, MG 42 y más)"), false);
        eliteDeploy = Ui.Toggle(Say("Элитные классы в выборе класса", "Elite classes at deploy", "Clases de élite al desplegar"), false);
        juggernaut = Ui.Toggle(Say("Класс «Джаггернаут»", "Juggernaut class", "Clase Juggernaut"), false);
        eliteArmor = Ui.Toggle(Say("Броня элитных классов ×2", "Elite class armor ×2", "Armadura de las clases de élite ×2"), false);
        eliteBots = Ui.Toggle(Say("Элитные боты (нужен ИИ-патч)", "Elite bots (needs the AI patch)", "Bots de élite (requiere el parche IA)"), false);
        kits = Ui.Toggle(Say("Больше элитных наборов", "More elite kits", "Más equipos de élite"), false);
        quick = Ui.Toggle(Say("Короткая сцена победы", "Short victory scene", "Escena de victoria corta"), false);
        foreach (CheckBox box in new[] { ammo, cooldown, custom, seven, eliteDeploy, juggernaut, eliteArmor, eliteBots, kits, quick }) {
            box.Checked += (s, e) => Edited();
            box.Unchecked += (s, e) => Edited();
        }
        // v0.4 of the bot mod has no separate elite bots: the tick is hidden, as in the main window.
        if (main.NewBot) eliteBots.Visibility = Visibility.Collapsed;
        // Seven new weapons are hidden without their files, as in the main window.
        if (!main.SevenReady) seven.Visibility = Visibility.Collapsed;

        TextBlock sinaiLabel = Ui.Label(Say("Синай, Захват: больше техники:", "Sinai Conquest: more vehicles:", "Sinaí Conquista: más vehículos:"));
        sinaiLabel.Margin = new Thickness(0, 10, 0, 4);
        sinai = Ui.Combo(new[] {
            Say("выкл", "off", "no"),
            Say("5 танков, 6 самолётов, 5 коней", "5 tanks, 6 planes, 5 horses", "5 tanques, 6 aviones, 5 caballos"),
            Say("8 танков, 9 самолётов, 8 коней", "8 tanks, 9 planes, 8 horses", "8 tanques, 9 aviones, 8 caballos") }, 0);
        sinai.SelectionChanged += (s, e) => Edited();

        score = new ScorePicker(200) { Margin = new Thickness(0, 8, 0, 0) };
        score.SetLanguage(language);
        score.Label.Text = Say("Очки для победы:", "Score to win:", "Puntos para ganar:");
        score.Changed += Edited;

        TextBlock weatherLabel = Ui.Label(Say("Погода:", "Weather:", "Clima:"));
        weatherLabel.Width = 200;
        weather = Ui.Combo(new[] { Say("как в игре", "as in the game", "como el juego"), Say("солнце", "sun", "sol"), Say("пасмурно", "overcast", "nublado"),
            Say("дождь", "rain", "lluvia"), Say("туман", "fog", "niebla"), Say("густой туман", "thick fog", "niebla densa"), Say("буря", "storm", "tormenta") }, 0);
        weather.SelectionChanged += (s, e) => Edited();
        DockPanel weatherRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(weatherLabel, Dock.Left);
        weatherRow.Children.Add(weatherLabel);
        weatherRow.Children.Add(weather);
        TextBlock respawnLabel = Ui.Label(Say("Возрождение:", "Respawn:", "Reaparición:"));
        respawnLabel.Width = 200;
        respawn = Ui.Combo(new[] { Say("как в игре", "as in the game", "como el juego"), "×3", "×5", "×10" }, 0);
        respawn.SelectionChanged += (s, e) => Edited();
        DockPanel respawnRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(respawnLabel, Dock.Left);
        respawnRow.Children.Add(respawnLabel);
        respawnRow.Children.Add(respawn);

        card = Ui.Card(Say("Настройки режима", "Mode settings", "Ajustes del modo"),
            Ui.Stack(ammo, cooldown, custom, seven, sinaiLabel, sinai, eliteDeploy, juggernaut, eliteArmor, eliteBots, kits, quick, respawnRow, score, weatherRow));

        forget = Ui.Button(Say("Убрать свои настройки (как в главном окне)", "Remove own settings (same as main window)", "Quitar ajustes propios (como la ventana principal)"), () => {
            own.Remove(Key);
            Mark();
            Display();
        });
        forget.HorizontalAlignment = HorizontalAlignment.Left;

        play = Ui.Primary(Say("ИГРАТЬ ЭТОТ РЕЖИМ", "PLAY THIS MODE", "JUGAR ESTE MODO"), Play);
        Ui.Margin(play, 6, 14, 6, 0);

        TextBlock playNote = Ui.Note(Say("Игра сама карту не выбирает: после запуска откройте в ней эту же карту и режим.",
            "The game does not pick the map by itself: open this map and mode in the game.",
            "El juego no elige el mapa: abre en él este mismo mapa y modo."));
        Ui.Margin(playNote, 6, 4, 6, 0);

        Button save = Ui.Button(Say("Сохранить и выйти", "Save and close", "Guardar y cerrar"), () => {
            main.SaveServers(own);
            DialogResult = true;
        });
        save.MinWidth = 170;
        Button cancel = Ui.Button(Say("Отмена", "Cancel", "Cancelar"), () => Close());
        cancel.MinWidth = 110;
        cancel.IsCancel = true;
        StackPanel bottom = Ui.Row(save, cancel);
        bottom.HorizontalAlignment = HorizontalAlignment.Right;
        bottom.Margin = new Thickness(0, 12, 0, 0);

        GrowStack left = new GrowStack().Add(tree, true, 480);
        GrowStack right = new GrowStack().Add(title).Add(state).Add(card, true).Add(forget).Add(play).Add(playNote).Add(bottom);

        Grid grid = new Grid { Width = 776, Margin = new Thickness(22, 20, 22, 22) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(454, GridUnitType.Star) });
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    // A dot marks every mode and map that has its own settings.
    void Mark() {
        for (int i = 0; i < mapItems.Count; i++) {
            TreeViewItem map = mapItems[i];
            bool any = false;
            foreach (TreeViewItem mode in map.Items.Cast<TreeViewItem>()) {
                string key = (string)mode.Tag;
                mode.Header = (own.ContainsKey(key) ? "● " : "") + ModeName(key.Split('.')[1]);
                if (own.ContainsKey(key)) any = true;
            }
            map.Header = (any ? "● " : "") + MapName(Maps[i]);
        }
    }

    Options Current() {
        return new Options {
            Ammo = Ui.On(ammo), Cooldown = Ui.On(cooldown), Sinai = Options.SinaiLevels[Math.Max(0, sinai.SelectedIndex)],
            Kits = Ui.On(kits), Respawn = Options.Respawns[Math.Max(0, respawn.SelectedIndex)], Score = score.Value, Weather = Options.Weathers[Math.Max(0, weather.SelectedIndex)],
            Elite = Ui.On(eliteDeploy), Juggernaut = Ui.On(juggernaut), Armor = Ui.On(eliteArmor), EliteBots = Ui.On(eliteBots), Custom = Ui.On(custom), Seven = Ui.On(seven) && main.SevenReady, Quick = Ui.On(quick)
        };
    }

    void Display() {
        string key = Key;
        card.IsEnabled = play.IsEnabled = key != null;
        if (key == null) {
            TreeViewItem selected = tree.SelectedItem as TreeViewItem;
            title.Text = selected == null ? "" : selected.Header.ToString().Replace("● ", "");
            state.Text = Say("Выберите режим этой карты слева.", "Choose a mode of this map on the left.", "Elige un modo de este mapa a la izquierda.");
            forget.IsEnabled = false;
            return;
        }
        string[] parts = key.Split('.');
        title.Text = MapName(Maps.First(m => m[0] == parts[0])) + " — " + ModeName(parts[1]);
        Options options;
        bool has = own.TryGetValue(key, out options);
        if (!has) options = main.CurrentOptions();
        showing = true;
        ammo.IsChecked = options.Ammo;
        cooldown.IsChecked = options.Cooldown;
        kits.IsChecked = options.Kits;
        respawn.SelectedIndex = Math.Max(0, Array.IndexOf(Options.Respawns, options.Respawn));
        eliteDeploy.IsChecked = options.Elite;
        juggernaut.IsChecked = options.Juggernaut;
        eliteArmor.IsChecked = options.Armor;
        eliteBots.IsChecked = options.EliteBots;
        custom.IsChecked = options.Custom;
        seven.IsChecked = options.Seven;
        quick.IsChecked = options.Quick;
        eliteBots.IsEnabled = main.EliteBotsReady || options.EliteBots;
        sinai.SelectedIndex = Math.Max(0, Array.IndexOf(Options.SinaiLevels, options.Sinai));
        score.Value = options.Score;
        weather.SelectedIndex = Math.Max(0, Array.IndexOf(Options.Weathers, options.Weather));
        showing = false;
        State(has);
    }

    void State(bool has) {
        forget.IsEnabled = has;
        state.Text = has ? Say("Свои настройки этого режима.", "This mode has its own settings.", "Este modo tiene ajustes propios.")
            : Say("Пока как в главном окне. Измените что-нибудь.", "Same as the main window so far. Change something.", "Igual que la ventana principal. Cambia algo.");
    }

    void Edited() {
        if (showing || Key == null) return;
        own[Key] = Current();
        Mark();
        State(true);
    }

    // Saves the server and starts the game with it; the window closes only when the game was started.
    void Play() {
        try {
            string[] parts = Key.Split('.');
            string what = MapName(Maps.First(m => m[0] == parts[0])) + " — " + ModeName(parts[1]);
            main.SaveServers(own);
            if (main.PlayServer(Current(), what, this)) DialogResult = true;
        }
        catch (Exception problem) { Dialog.Show(this, problem.Message, windowTitle, DialogKind.Warning); }
    }
}
