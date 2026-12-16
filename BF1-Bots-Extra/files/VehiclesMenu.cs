// Vehicle settings of the BF1 Bots Extra menu: the window "Vehicle settings" (vehicles, their guns, abilities and plane
// wings) and the file it writes (vehicles.txt). install.ps1 turns vehicles.txt into one mod with Vehicles.cs.
// The lists come from VehiclesCatalog.cs; the values are the game's own.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// What the player chose. Stored in files\vehicles.txt (tabs), the file install.ps1 reads:
//   V <vehicle files a;b> key=value ...   keys: hp parts repair regen power gear turn turret boost boosttime crash
//   G <gun firing files a;b> key=value ... keys: mag rof reload bolt heat cool penalty damage radius speed
//   E <ability file> key=value ...        keys: cooldown charges
//   P <wing files a;b> key=value ...      keys: turn
// A key that is not in the line means "as in the game".
internal sealed class VehicleSettings {
    // "kind|assets" -> key -> value as typed (invariant culture). Only entries with at least one value are kept.
    public readonly Dictionary<string, Dictionary<string, string>> Values = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

    public static string FileOf(string files) { return Path.Combine(files, "vehicles.txt"); }

    public static VehicleSettings Load(string files) {
        var s = new VehicleSettings();
        string path = FileOf(files);
        if (!File.Exists(path)) return s;
        foreach (string raw in File.ReadAllLines(path, Encoding.UTF8)) {
            string[] p = raw.Trim('﻿', '\r').Split('\t');
            if (p.Length < 2 || p[0].Length != 1 || "VGEP".IndexOf(p[0][0]) < 0) continue;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string pair in p.Skip(2)) {
                int at = pair.IndexOf('=');
                if (at > 0) values[pair.Substring(0, at)] = pair.Substring(at + 1);
            }
            if (values.Count > 0) s.Values[p[0] + "|" + p[1]] = values;
        }
        return s;
    }

    public void Save(string files) {
        var lines = new List<string> { "# BF1 Bots Extra: vehicle settings, written by the menu" };
        foreach (VehicleInfo v in VehicleCatalog.Vehicles) AddLine(lines, "V", v.Assets);
        foreach (VehicleGunInfo g in VehicleCatalog.Guns) AddLine(lines, "G", g.Assets);
        foreach (AbilityInfo a in VehicleCatalog.Abilities) AddLine(lines, "E", a.Asset);
        foreach (WingInfo w in VehicleCatalog.Wings) AddLine(lines, "P", w.Assets);
        File.WriteAllLines(FileOf(files), lines.ToArray(), new UTF8Encoding(false));
    }

    private void AddLine(List<string> lines, string kind, string assets) {
        Dictionary<string, string> values;
        if (!Values.TryGetValue(kind + "|" + assets, out values) || values.Count == 0) return;
        lines.Add(kind + "\t" + assets + "\t" + string.Join("\t", values.OrderBy(v => v.Key).Select(v => v.Key + "=" + v.Value).ToArray()));
    }

    // How many entries of a kind ("V", "G", "E" or "P") have at least one value.
    public int Count(string kind) {
        return Values.Count(e => e.Key.StartsWith(kind + "|", StringComparison.Ordinal));
    }

    public bool Empty { get { return Values.Count == 0; } }

    // Short fingerprint of the chosen settings ("" when none): a change means the mods must be installed again.
    public static string Signature(string files) {
        string path = FileOf(files);
        if (!File.Exists(path)) return "";
        string text = string.Join("\n", File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Length > 1 && "VGEP".IndexOf(l[0]) >= 0 && l[1] == '\t').ToArray());
        if (text.Length == 0) return "";
        using (SHA1 sha = SHA1.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(3).Select(b => b.ToString("x2")).ToArray());
    }
}

// The window: four tabs (vehicles, their guns, abilities, plane wings). The rules are the same as in the weapons window:
// a valid number is stored at once, a wrong one turns its cell red and is not stored. An empty cell = as in the game.
internal sealed class VehiclesWindow : DarkWindow {
    // The keys of the columns (the name and "used by" columns come first and have no key).
    static readonly string[] VehicleKeys = { "name", "hp", "parts", "repair", "regen", "power", "gear", "turn", "turret", "boost", "boosttime", "crash" };
    static readonly string[] GunKeys = { "name", "users", "mag", "rof", "reload", "bolt", "heat", "cool", "penalty", "damage", "radius", "speed" };
    // Column widths (relative; the table fills the window).
    static readonly double[] VehicleWidths = { 200, 90, 90, 90, 90, 90, 90, 90, 90, 90, 90, 90 };
    static readonly double[] GunWidths = { 230, 160, 83, 83, 83, 83, 83, 83, 83, 83, 83, 83 };
    static readonly double[] AbilityWidths = { 260, 600, 130, 130 };
    static readonly double[] WingWidths = { 300, 130 };
    static readonly Thickness CellMargin = new Thickness(3, 2, 3, 2);
    static readonly Brush BandA = Ui.Hex("#18191C"), BandB = Ui.Hex("#1C1E22"), HeadStrip = Ui.Hex("#24272C");

    private readonly string files;
    private readonly int language;
    private readonly string title;
    private readonly VehicleSettings settings;
    // "kind|assets|key" -> the text typed in a red cell (not stored until it is valid)
    private readonly Dictionary<string, string> invalidText = new Dictionary<string, string>();

    private TabControl tabs;
    private ComboBox vehicleClass, gunClass;
    private StackPanel vehicleRows, gunRows, abilityRows, wingRows;

    public VehiclesWindow(string files, int language) : base(false, true) {
        this.files = files;
        this.language = language;
        settings = VehicleSettings.Load(files);
        title = Say("Настройки техники", "Vehicle settings", "Ajustes de vehículos");
        Heading = title;

        tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = Say("Машины", "Vehicles", "Vehículos"), Content = BuildVehicles() });
        tabs.Items.Add(new TabItem { Header = Say("Оружие техники", "Vehicle weapons", "Armas de vehículos"), Content = BuildGuns() });
        tabs.Items.Add(new TabItem { Header = Say("Способности", "Abilities", "Habilidades"), Content = BuildAbilities() });
        tabs.Items.Add(new TabItem { Header = Say("Маневренность самолётов", "Plane handling", "Manejo de aviones"), Content = BuildWings() });

        Body = new GrowStack { Width = 1282, Margin = new Thickness(24, 18, 24, 20) }.Add(tabs, true).Add(BuildButtons());
    }

    // Selects a tab (0 vehicles, 1 guns, 2 abilities, 3 wings); used for screenshots.
    public void ShowTab(int index) {
        tabs.SelectedIndex = index;
    }

    private string Say(string ru, string en, string es) {
        return language == 0 ? ru : language == 1 ? en : es;
    }

    // ---- shared pieces -------------------------------------------------------------------------------

    private ComboBox ClassBox() {
        List<string> items = new List<string> { Say("Все", "All", "Todas") };
        foreach (string[] group in VehicleCatalog.Groups) items.Add(group[language]);
        ComboBox box = Ui.Combo(items, 0);
        box.Width = 260;
        return box;
    }

    // The class list with its hint on one line.
    private DockPanel ClassRow(ComboBox box, string hintText) {
        TextBlock label = Ui.Label(Say("Класс:", "Class:", "Clase:"));
        label.Margin = new Thickness(0, 0, 10, 0);
        TextBlock hint = Ui.Note(hintText);
        hint.Margin = new Thickness(24, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        DockPanel top = new DockPanel();
        foreach (UIElement e in new UIElement[] { label, box, hint }) top.Children.Add(e);
        return top;
    }

    private Grid ColumnGrid(double[] widths) {
        Grid g = new Grid();
        foreach (double width in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return g;
    }

    // The caption strip above a table. The first leftCols columns are aligned to the left.
    private Border BuildHeader(double[] widths, string[] headers, int leftCols) {
        Grid g = ColumnGrid(widths);
        for (int c = 0; c < headers.Length; c++) {
            TextBlock t = new TextBlock {
                Text = headers[c], TextWrapping = TextWrapping.Wrap, FontFamily = Ui.Display, FontSize = 11,
                Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = c < leftCols ? TextAlignment.Left : TextAlignment.Center, Margin = new Thickness(6, 6, 6, 6)
            };
            g.Children.Add(Ui.At(t, c));
        }
        g.Margin = new Thickness(0, 0, 10, 0);    // above the scroll bar of the rows
        return new Border { Background = HeadStrip, CornerRadius = new CornerRadius(4), Child = g };
    }

    // The rows of a table in a scroll view, scrolled as in the weapons window.
    private ScrollViewer TableScroll(StackPanel rows) {
        return new ScrollViewer {
            Margin = new Thickness(0, 8, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = rows
        };
    }

    // The band colour of the next row: rows alternate.
    private static Brush BandOf(StackPanel rows) {
        return rows.Children.Count % 2 == 0 ? BandA : BandB;
    }

    // A name or "used by" cell: one line, cut with dots; the whole text is in the tip.
    private static TextBlock TextCell(string text) {
        TextBlock t = Ui.Label(text);
        t.TextWrapping = TextWrapping.NoWrap;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        t.Margin = new Thickness(6, 0, 6, 0);
        t.ToolTip = text;
        return t;
    }

    // "В игре: 1000" (or a dash when the game has no value).
    private string GameText(string value, string unit) {
        return Say("В игре: ", "In the game: ", "En el juego: ") + (value.Length == 0 ? "—" : value + unit);
    }

    // A value cell: an input box. Not editable (this game object has no such value): an empty dim block.
    private TextBox ValueCell(string kind, string assets, string key, bool editable, string tip) {
        TextBox box = new TextBox { Margin = CellMargin };
        if (!editable) {
            box.IsEnabled = false;
            box.Background = Ui.Disabled;
            return box;
        }
        box.ToolTip = tip;
        box.Text = ShownText(kind, assets, key);
        Paint(box, invalidText.ContainsKey(kind + "|" + assets + "|" + key));
        box.TextChanged += delegate { Typed(kind, assets, key, box); };
        return box;
    }

    // Paints a cell: red when its text is wrong, orange when it holds a value.
    private static void Paint(TextBox box, bool bad) {
        box.Background = bad ? Ui.Bad : Ui.FieldBack;
        box.Foreground = !bad && box.Text.Trim().Length > 0 ? Ui.Accent : Ui.Text;
    }

    // The text of a cell changed: store a valid value at once, or mark the cell red.
    private void Typed(string kind, string assets, string key, TextBox box) {
        string id = kind + "|" + assets + "|" + key;
        string raw = box.Text.Trim();
        if (raw.Length == 0) {
            invalidText.Remove(id);
            SetStored(kind, assets, key, null);
            Paint(box, false);
            return;
        }
        string stored;
        if (CheckValue(key, raw, out stored)) {
            invalidText.Remove(id);
            SetStored(kind, assets, key, stored);
            Paint(box, false);
        } else {
            invalidText[id] = raw;
            Paint(box, true);
        }
    }

    private string ShownText(string kind, string assets, string key) {
        string raw;
        if (invalidText.TryGetValue(kind + "|" + assets + "|" + key, out raw)) return raw;
        return Stored(kind, assets, key);
    }

    private string Stored(string kind, string assets, string key) {
        Dictionary<string, string> values;
        string v = null;
        if (settings.Values.TryGetValue(kind + "|" + assets, out values)) values.TryGetValue(key, out v);
        return v;
    }

    private void SetStored(string kind, string assets, string key, string value) {
        string id = kind + "|" + assets;
        Dictionary<string, string> values;
        if (value == null) {
            if (settings.Values.TryGetValue(id, out values)) {
                values.Remove(key);
                if (values.Count == 0) settings.Values.Remove(id);
            }
            return;
        }
        if (!settings.Values.TryGetValue(id, out values)) {
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            settings.Values[id] = values;
        }
        values[key] = value;
    }

    // ---- vehicles tab --------------------------------------------------------------------------------

    private GrowStack BuildVehicles() {
        vehicleClass = ClassBox();
        vehicleRows = new StackPanel();
        vehicleClass.SelectionChanged += delegate { FillVehicles(); };
        FillVehicles();
        string[] headers = {
            Say("Машина", "Vehicle", "Vehículo"),
            Say("ХП", "Health", "Vida"),
            Say("Узлы ×", "Parts ×", "Piezas ×"),
            Say("Починка ×", "Repair ×", "Reparación ×"),
            Say("Самолечение, ХП/с", "Self heal, HP/s", "Autocura, PV/s"),
            Say("Мощность ×", "Power ×", "Potencia ×"),
            Say("Максималка ×", "Top speed ×", "Vel. máx. ×"),
            Say("Поворот ×", "Steering ×", "Giro ×"),
            Say("Башня ×", "Turret ×", "Torreta ×"),
            Say("Форсаж: сила ×", "Boost power ×", "Turbo: fuerza ×"),
            Say("Форсаж: время ×", "Boost time ×", "Turbo: tiempo ×"),
            Say("Урон от ударов ×", "Crash damage ×", "Daño por choques ×"),
        };
        string hint = Say("Пустая клетка — как в игре. ХП и самолечение пишутся числом, остальное множителем: ×2 — вдвое больше, ×0,5 — вдвое меньше. Башня: ×2 — вдвое быстрее. Урон от ударов: 0 — не бьётся.",
                          "Empty cell = as in the game. Health and self heal are typed as numbers, the rest as multipliers: ×2 = twice as much, ×0.5 = half. Turret: ×2 = twice as fast. Crash damage: 0 = no damage from crashes.",
                          "Celda vacía = como el juego. La vida y la autocura se escriben como número, lo demás como multiplicador: ×2 = el doble, ×0,5 = la mitad. Torreta: ×2 = el doble de rápida. Daño por choques: 0 = no se daña.");
        return new GrowStack().Add(ClassRow(vehicleClass, hint)).Add(BuildHeader(VehicleWidths, headers, 1)).Add(TableScroll(vehicleRows), true, 388);
    }

    private void FillVehicles() {
        vehicleRows.Children.Clear();
        int wanted = vehicleClass.SelectedIndex - 1;    // -1 = all classes
        foreach (VehicleInfo v in VehicleCatalog.Vehicles) {
            if (wanted >= 0 && v.Group != wanted) continue;
            Brush band = BandOf(vehicleRows);
            vehicleRows.Children.Add(BuildVehicleRow(v, band));
        }
    }

    private Border BuildVehicleRow(VehicleInfo v, Brush band) {
        Grid g = ColumnGrid(VehicleWidths);
        g.Children.Add(Ui.At(TextCell(v.Name[language]), 0));
        for (int c = 1; c < VehicleKeys.Length; c++) {
            string key = VehicleKeys[c];
            g.Children.Add(Ui.At(ValueCell("V", v.Assets, key, VehicleHas(v, key), VehicleTip(v, key)), c));
        }
        return new Border { Background = band, Child = g };
    }

    // Whether a vehicle has the column's value at all.
    private static bool VehicleHas(VehicleInfo v, string key) {
        switch (key) {
            case "parts": return v.Parts;
            case "power": return v.Power;
            case "gear": return v.Gear;
            case "turn": return v.Turn;
            case "turret": return v.Turret;
            case "boost": case "boosttime": return v.Boost;
            case "crash": return v.Crash;
            default: return true;    // hp, repair, regen
        }
    }

    private string VehicleTip(VehicleInfo v, string key) {
        switch (key) {
            case "hp": return GameText(v.Health, "");
            case "regen": return GameText(v.Regen, "");
            default: return "×1";
        }
    }

    // ---- vehicle weapons tab -------------------------------------------------------------------------

    private GrowStack BuildGuns() {
        gunClass = ClassBox();
        gunRows = new StackPanel();
        gunClass.SelectionChanged += delegate { FillGuns(); };
        FillGuns();
        string[] headers = {
            Say("Оружие", "Weapon", "Arma"),
            Say("У кого", "Used by", "Lo usan"),
            Say("Магазин", "Magazine", "Cargador"),
            Say("Выстр./мин", "Rounds/min", "Disparos/min"),
            Say("Перезарядка ×", "Reload ×", "Recarga ×"),
            Say("Затвор ×", "Bolt ×", "Cerrojo ×"),
            Say("Перегрев ×", "Overheat ×", "Sobrecalentamiento ×"),
            Say("Остывание ×", "Cooling ×", "Enfriamiento ×"),
            Say("Штраф перегрева ×", "Overheat penalty ×", "Penalización ×"),
            Say("Урон ×", "Damage ×", "Daño ×"),
            Say("Радиус взрыва ×", "Blast radius ×", "Radio explosión ×"),
            Say("Скорость снаряда ×", "Shell speed ×", "Velocidad proyectil ×"),
        };
        string hint = Say("Пустая клетка — как в игре. Перезарядка и затвор: ×2 — вдвое быстрее. Перегрев: ×2 — вдвое больше выстрелов до перегрева, 0 — без перегрева. Одно оружие может стоять на нескольких машинах: смотрите «У кого».",
                          "Empty cell = as in the game. Reload and bolt: ×2 = twice as fast. Overheat: ×2 = twice as many shots before overheating, 0 = no overheat. One gun can sit on several vehicles: see 'Used by'.",
                          "Celda vacía = como el juego. Recarga y cerrojo: ×2 = el doble de rápido. Sobrecalentamiento: ×2 = el doble de disparos antes de sobrecalentarse, 0 = sin sobrecalentamiento. Un arma puede estar en varios vehículos: mira «Lo usan».");
        return new GrowStack().Add(ClassRow(gunClass, hint)).Add(BuildHeader(GunWidths, headers, 2)).Add(TableScroll(gunRows), true, 388);
    }

    private void FillGuns() {
        gunRows.Children.Clear();
        int wanted = gunClass.SelectedIndex - 1;    // -1 = all classes
        foreach (VehicleGunInfo gun in VehicleCatalog.Guns) {
            if (wanted >= 0 && gun.Group != wanted) continue;
            Brush band = BandOf(gunRows);
            gunRows.Children.Add(BuildGunRow(gun, band));
        }
    }

    private Border BuildGunRow(VehicleGunInfo gun, Brush band) {
        Grid g = ColumnGrid(GunWidths);
        g.Children.Add(Ui.At(TextCell(gun.Name[language]), 0));
        g.Children.Add(Ui.At(TextCell(gun.Users[language]), 1));
        for (int c = 2; c < GunKeys.Length; c++) {
            string key = GunKeys[c];
            g.Children.Add(Ui.At(ValueCell("G", gun.Assets, key, GunHas(gun, key), GunTip(gun, key)), c));
        }
        return new Border { Background = band, Child = g };
    }

    // Whether a gun has the column's value at all.
    private static bool GunHas(VehicleGunInfo gun, string key) {
        switch (key) {
            case "mag": return gun.Magazine.Length > 0;
            case "reload": return gun.Reload.Length > 0;
            case "bolt": return gun.Bolt;
            case "heat": case "cool": case "penalty": return gun.Shots.Length > 0;
            case "damage": case "speed": return gun.Damage;
            case "radius": return gun.Blast;
            default: return true;    // rof
        }
    }

    private string GunTip(VehicleGunInfo gun, string key) {
        switch (key) {
            case "mag": return GameText(gun.Magazine, "");
            case "rof": return GameText(gun.Rate, "");
            case "reload": return GameText(gun.Reload, Say(" с", " s", " s"));
            case "heat": return GameText(gun.Shots.Length == 0 ? "" : "≈ " + gun.Shots, Say(" выстрелов до перегрева", " shots before overheat", " disparos antes del sobrecalentamiento"));
            case "cool": return GameText(gun.Cool, "");
            case "penalty": return GameText(gun.Penalty, Say(" с", " s", " s"));
            default: return "×1";
        }
    }

    // ---- abilities tab -------------------------------------------------------------------------------

    private GrowStack BuildAbilities() {
        abilityRows = new StackPanel();
        FillAbilities();
        string[] headers = {
            Say("Способность", "Ability", "Habilidad"),
            Say("У кого", "Used by", "Lo usan"),
            Say("Кулдаун, с", "Cooldown, s", "Enfriamiento, s"),
            Say("Зарядов", "Charges", "Cargas"),
        };
        return new GrowStack().Add(BuildHeader(AbilityWidths, headers, 2)).Add(TableScroll(abilityRows), true, 388);
    }

    private void FillAbilities() {
        abilityRows.Children.Clear();
        foreach (AbilityInfo a in VehicleCatalog.Abilities) {
            Brush band = BandOf(abilityRows);
            abilityRows.Children.Add(BuildAbilityRow(a, band));
        }
    }

    private Border BuildAbilityRow(AbilityInfo a, Brush band) {
        Grid g = ColumnGrid(AbilityWidths);
        g.Children.Add(Ui.At(TextCell(a.Name[language]), 0));
        g.Children.Add(Ui.At(TextCell(a.Users[language]), 1));
        g.Children.Add(Ui.At(ValueCell("E", a.Asset, "cooldown", true, GameText(a.Cooldown, Say(" с", " s", " s"))), 2));
        g.Children.Add(Ui.At(ValueCell("E", a.Asset, "charges", true, GameText(a.Charges, "")), 3));
        return new Border { Background = band, Child = g };
    }

    // ---- plane wings tab -----------------------------------------------------------------------------

    private GrowStack BuildWings() {
        wingRows = new StackPanel();
        FillWings();
        string[] headers = {
            Say("Крылья", "Wings", "Alas"),
            Say("Поворот ×", "Turn ×", "Giro ×"),
        };
        TextBlock hint = Ui.Note(Say("Крылья у самолётов общие на класс: число действует сразу на все самолёты строки.",
                                     "Plane wings are shared by class: the number applies at once to all planes of the row.",
                                     "Las alas de los aviones son comunes por clase: el número vale a la vez para todos los aviones de la fila."));
        hint.Margin = new Thickness(0, 8, 0, 0);
        return new GrowStack().Add(BuildHeader(WingWidths, headers, 1)).Add(TableScroll(wingRows), true, 388).Add(hint);
    }

    private void FillWings() {
        wingRows.Children.Clear();
        foreach (WingInfo w in VehicleCatalog.Wings) {
            Brush band = BandOf(wingRows);
            wingRows.Children.Add(BuildWingRow(w, band));
        }
    }

    private Border BuildWingRow(WingInfo w, Brush band) {
        Grid g = ColumnGrid(WingWidths);
        g.Children.Add(Ui.At(TextCell(w.Name[language]), 0));
        g.Children.Add(Ui.At(ValueCell("P", w.Assets, "turn", true, "×1"), 1));
        return new Border { Background = band, Child = g };
    }

    // ---- checks and buttons --------------------------------------------------------------------------

    // Parses a number typed with "," or "." and checks its range; stored is the invariant text to save.
    private static bool CheckValue(string key, string text, out string stored) {
        stored = null;
        double v;
        if (!double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
        double lo, hi;
        bool whole = false;
        switch (key) {
            case "hp": lo = 1; hi = 10000000; whole = true; break;
            case "regen": lo = 0; hi = 100000; break;
            case "mag": lo = 1; hi = 1000; whole = true; break;
            case "rof": lo = 1; hi = 3000; whole = true; break;
            case "charges": lo = 1; hi = 100; whole = true; break;
            case "cooldown": lo = 0.5; hi = 600; break;
            case "reload": case "bolt": case "cool": lo = 0.1; hi = 10; break;
            case "power": case "gear": case "turn": case "turret": case "boost": case "boosttime": case "speed": case "radius": lo = 0.1; hi = 5; break;
            case "parts": case "repair": lo = 0.1; hi = 20; break;
            case "heat": case "penalty": case "damage": case "crash": lo = 0; hi = 10; break;
            default: return false;
        }
        if (double.IsNaN(v) || v < lo || v > hi) return false;
        if (whole) {
            if (v != Math.Floor(v)) return false;
            stored = ((long)v).ToString(CultureInfo.InvariantCulture);
        } else {
            stored = v.ToString("0.###", CultureInfo.InvariantCulture);
        }
        return true;
    }

    private Grid BuildButtons() {
        Grid bar = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Button reset = Ui.Button(Say("Сбросить всё", "Reset all", "Restablecer todo"), ResetAll);
        reset.Width = 180;
        bar.Children.Add(Ui.At(reset, 0));

        Button save = Ui.Primary(Say("Сохранить", "Save", "Guardar"), SaveAll);
        save.Width = 170;
        save.Height = 40;
        save.FontSize = 16;
        save.IsDefault = true;
        Button cancel = Ui.Button(Say("Отмена", "Cancel", "Cancelar"), null);
        cancel.Width = 130;
        cancel.IsCancel = true;
        cancel.Click += delegate { DialogResult = false; };

        bar.Children.Add(Ui.At(Ui.Row(save, cancel), 2));
        return bar;
    }

    private void ResetAll() {
        string question = Say("Сбросить все настройки техники?", "Reset all vehicle settings?", "¿Restablecer todos los ajustes de vehículos?");
        if (!Dialog.Show(this, question, title, DialogKind.YesNo)) return;
        settings.Values.Clear();
        invalidText.Clear();
        FillVehicles();
        FillGuns();
        FillAbilities();
        FillWings();
    }

    private void SaveAll() {
        if (invalidText.Count > 0) {
            Dialog.Show(this, Say("Исправьте красные клетки.", "Fix the red cells.", "Corrige las celdas rojas."), title, DialogKind.Warning);
            return;
        }
        try {
            settings.Save(files);
        } catch (Exception ex) {
            Dialog.Show(this, ex.Message, title, DialogKind.Warning);
            return;
        }
        DialogResult = true;
    }
}
