// The settings window of the AI patch (BF1BOT AI Patch 0.7.9 for bot mod v0.4, 0.8.0 for v0.5, 0.8.1 for v0.5.1). The patch does all the reading and
// writing: files\aipatch.py runs the patch's own Python with its engine. This window shows the table of AiPatchFields.cs
// with the values the patch reports and sends only the values the player changed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

// Finds the patch package and runs aipatch.py with the Python that comes with the package.
internal static class AiPatchTool {
    // True when the folder is the AI patch package (its engine and its own Python).
    internal static bool IsPackage(string dir) {
        if (string.IsNullOrEmpty(dir)) return false;
        return File.Exists(Path.Combine(dir, "gui", "engine.py")) && File.Exists(Path.Combine(dir, "gui", "runtime", "python.exe"));
    }

    // True when this package is the one installed in the game: its files\dinput8.dll is the one in BF1BOT_Alpha_Solo.
    // An older package next to a newer install would read the settings of a bot mod it does not know (all of them grey).
    internal static bool Installed(string dir, string game) {
        try {
            FileInfo own = new FileInfo(Path.Combine(dir, "files", "dinput8.dll"));
            FileInfo used = new FileInfo(Path.Combine(game, "BF1BOT_Alpha_Solo", "dinput8.dll"));
            if (!own.Exists || !used.Exists || own.Length != used.Length) return false;
            return File.ReadAllBytes(own.FullName).SequenceEqual(File.ReadAllBytes(used.FullName));
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    // A folder named BF1BOT* one or two levels down from Downloads, the Desktop or the folder two levels above the menu,
    // whose patch is the one installed in the game. The name sorted from the largest. "" = none found.
    internal static string Find(string files, string game) {
        string[] roots = {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.GetFullPath(Path.Combine(files, "..", "..")) };
        List<string> found = new List<string>();
        foreach (string root in roots) Collect(root, found, 2);
        found.Sort((a, b) => string.Compare(Path.GetFileName(b), Path.GetFileName(a), StringComparison.OrdinalIgnoreCase));
        foreach (string dir in found) if (IsPackage(dir) && Installed(dir, game)) return dir;
        return "";
    }

    static void Collect(string dir, List<string> found, int depth) {
        if (depth == 0 || !Directory.Exists(dir)) return;
        try {
            foreach (string sub in Directory.GetDirectories(dir)) {
                if (Path.GetFileName(sub).StartsWith("BF1BOT", StringComparison.OrdinalIgnoreCase)) found.Add(sub);
                Collect(sub, found, depth - 1);
            }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // Runs aipatch.py: mode "get", or "set" with the changes file. Returns the lines the script wrote,
    // or null when it wrote nothing (no answer in 60 s).
    internal static string[] Run(string package, string game, string files, string mode, string changes) {
        string work = Path.Combine(files, "work");
        Directory.CreateDirectory(work);
        string output = Path.Combine(work, "aipatch-out.txt");
        if (File.Exists(output)) File.Delete(output);
        string arguments = "-I -B -X utf8 " + Quote(Path.Combine(files, "aipatch.py")) + " " + Quote(package) + " " + Quote(game) + " " + mode + " "
            + (changes == null ? "" : Quote(changes) + " ") + Quote(output);
        ProcessStartInfo start = new ProcessStartInfo(Path.Combine(package, "gui", "runtime", "python.exe"), arguments);
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        using (Process process = Process.Start(start)) {
            if (!process.WaitForExit(60000)) {
                process.Kill();
                return null;
            }
        }
        return File.Exists(output) ? File.ReadAllLines(output, Encoding.UTF8) : null;
    }

    // The text of the "error" line that aipatch.py wrote, or null.
    internal static string ErrorOf(string[] lines) {
        foreach (string line in lines) if (line.StartsWith("error\t", StringComparison.Ordinal)) return line.Substring(6);
        return null;
    }

    static string Quote(string path) { return "\"" + path + "\""; }
}

// The window itself: one tab per "T" line of AiPatchFields.Table, cards in three columns, a save that writes only changes.
internal sealed class AiPatchWindow : DarkWindow {
    // A field as aipatch.py reports it ("" = not set).
    sealed class AiField {
        public string Type, Min, Max, Default, Value;
        public bool Available;
    }

    // A line of AiPatchFields.Table. Kind: T, C, N, F, O or M.
    sealed class AiRow {
        public string Kind, Key, Extra;
        public string[] Text;
        public int Column;
    }

    // A control of the window. Kind: bit, ban, bool, number, option, text or names.
    sealed class AiItem {
        public string Key, Field, Kind, Type, TableDef;
        public int Mask;
        public string[] Ids, Values;
        public decimal Scale = 1m;
        public bool Present;
        public FrameworkElement Control;
        public UIElement Row;
        public string Loaded;
    }

    readonly string files, package, game;
    readonly int language;
    readonly string title;
    readonly Dictionary<string, AiField> fields = new Dictionary<string, AiField>();
    readonly List<AiItem> items = new List<AiItem>();
    readonly List<string> botNames = new List<string>();
    readonly List<Spinner> classShares = new List<Spinner>();
    readonly TabControl tabs = new TabControl();
    string version = "";

    public AiPatchWindow(string files, string package, string game, int language) : base(false, true) {
        this.files = files;
        this.package = package;
        this.game = game;
        this.language = language;
        title = Say("Настройки ИИ-патча", "AI patch settings", "Ajustes del parche IA");
        Heading = title;

        string[] answer = Ask("get", null);
        string error = AiPatchTool.ErrorOf(answer);
        if (error != null) throw new InvalidOperationException(error);
        foreach (string line in answer) {
            string[] p = line.Split('\t');
            if (p[0] == "version" && p.Length > 1) version = p[1];
            else if (p[0] == "field" && p.Length >= 8)
                fields[p[1]] = new AiField { Type = p[2], Min = p[3], Max = p[4], Default = p[5], Value = p[6], Available = p[7] == "1" };
            else if (p[0] == "names")
                for (int i = 1; i < p.Length; i++) if (p[i].Length > 0) botNames.Add(p[i]);
        }

        Subtitle(Say("Настройки ИИ-патча. Действуют при следующем запуске игры.",
            "Settings of the AI patch. They apply the next time the game starts.",
            "Ajustes del parche de IA. Se aplican la próxima vez que inicies el juego.")
            + (version == "0.7.9" || version == "0.8.0" || version == "0.8.1" ? "" : Say(" Проверено только с версиями 0.7.9, 0.8.0 и 0.8.1.", " Tested only with versions 0.7.9, 0.8.0 and 0.8.1.", " Probado solo con las versiones 0.7.9, 0.8.0 y 0.8.1.")), Ui.Muted);

        // One tab per T line; the cards of the table go into its three columns.
        List<AiRow> rows = ParseTable();
        StackPanel[] columns = null;
        StackPanel cardBody = null;
        for (int i = 0; i < rows.Count; i++) {
            AiRow row = rows[i];
            if (row.Kind == "T") {
                columns = new[] { new StackPanel(), new StackPanel(), new StackPanel() };
                Grid grid = Ui.Columns(1, 1, 1);
                grid.Margin = new Thickness(12, 12, 12, 0);
                for (int c = 0; c < 3; c++) grid.Children.Add(Ui.At(columns[c], c));
                ScrollViewer scroll = new ScrollViewer {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = grid };
                tabs.Items.Add(new TabItem { Header = Say(row.Text), Content = new GrowStack().Add(scroll, true, 600) });
                cardBody = null;
            } else if (row.Kind == "C") {
                cardBody = new StackPanel();
                columns[row.Column].Children.Add(Ui.Card(Say(row.Text), cardBody));
            } else if (row.Kind == "N") {
                cardBody.Children.Add(Ui.Margin(Ui.Note(Say(row.Text)), 0, 0, 0, 6));
            } else if (row.Kind == "F" || row.Kind == "M") {
                List<AiRow> options = new List<AiRow>();
                while (i + 1 < rows.Count && rows[i + 1].Kind == "O") options.Add(rows[++i]);
                AiItem item = MakeItem(row, options);
                items.Add(item);
                cardBody.Children.Add(item.Row);
            }
        }
        foreach (AiItem item in items) {
            item.Loaded = StateOf(item.Control);
            if (item.Key.StartsWith("mod.class_weight_", StringComparison.Ordinal) && item.Control is Spinner) classShares.Add((Spinner)item.Control);
        }

        TextBlock notice = Ui.Note(Say("При сохранении патч сам делает копию своих настроек в своей папке (в копии есть почта и пароль EA).",
            "When saved, the patch makes its own copy of its settings in its folder (the copy holds the EA mail and password).",
            "Al guardar, el parche hace su propia copia de sus ajustes en su carpeta (la copia tiene el correo y la contraseña de EA)."));
        notice.Margin = new Thickness(12, 0, 12, 0);

        Button reset = Ui.Button(Say("Значения патча", "Patch defaults", "Valores del parche"), ResetDefaults);
        Button close = Ui.Button(Say("Отмена", "Cancel", "Cancelar"), () => Close());
        close.IsCancel = true;
        Button save = Ui.Primary(Say("Сохранить", "Save", "Guardar"), SaveClick);
        save.Height = 36;
        save.FontSize = 14;
        save.MinWidth = 140;
        reset.MinWidth = 150;
        close.MinWidth = 120;
        StackPanel actions = Ui.Row(reset, close, save);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new Thickness(12, 8, 12, 12);

        GrowStack body = new GrowStack { Width = 1190 };
        body.Add(tabs).Add(notice).Add(actions);
        Body = body;
    }

    // Selects a tab (0 to 5); used for screenshots.
    public void ShowTab(int index) {
        tabs.SelectedIndex = index;
    }

    string Say(string ru, string en, string es) { return language == 0 ? ru : language == 1 ? en : es; }

    string Say(string[] text) { return text[language]; }

    // Runs aipatch.py with the given mode; no answer is an error.
    string[] Ask(string mode, string changes) {
        string[] lines = AiPatchTool.Run(package, game, files, mode, changes);
        if (lines == null) throw new InvalidOperationException(Say("Помощник ИИ-патча не ответил.", "The AI patch helper did not answer.", "El ayudante del parche de IA no respondió."));
        return lines;
    }

    // ---- the table --------------------------------------------------------------------------------------

    static List<AiRow> ParseTable() {
        List<AiRow> rows = new List<AiRow>();
        foreach (string raw in AiPatchFields.Table.Split('\n')) {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            string[] p = line.Split('|');
            AiRow row = new AiRow { Kind = p[0] };
            if (p[0] == "T" || p[0] == "N") row.Text = new[] { p[1], p[2], p[3] };
            else if (p[0] == "C") {
                row.Text = new[] { p[1], p[2], p[3] };
                row.Column = int.Parse(p[4], CultureInfo.InvariantCulture);
            } else {
                row.Key = p[1];
                row.Text = new[] { p[2], p[3], p[4] };
                if (p[0] == "F" && p.Length > 5) row.Extra = p[5];
            }
            rows.Add(row);
        }
        return rows;
    }

    static Dictionary<string, string> ParseExtra(string extra) {
        Dictionary<string, string> result = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(extra)) return result;
        foreach (string part in extra.Split(';')) {
            int at = part.IndexOf('=');
            if (at > 0) result[part.Substring(0, at)] = part.Substring(at + 1);
        }
        return result;
    }

    // The value to show: the patch's value; if it is not set, the table's def=, else the patch's default ("" = not set).
    string Effective(string field, string tableDef) {
        AiField f;
        if (!fields.TryGetValue(field, out f)) return tableDef ?? "";
        if (f.Value.Length > 0) return f.Value;
        if (!string.IsNullOrEmpty(tableDef)) return tableDef;
        return f.Default;
    }

    static double ParseNumber(string text, double fallback) {
        double number;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : fallback;
    }

    static int Shown(double value) { return (int)Math.Max(-1000000000, Math.Min(1000000000, Math.Round(value))); }

    static bool HasAll(string list, string[] ids) {
        List<string> have = list.Split(',').Select(x => x.Trim()).ToList();
        return ids.All(id => have.Contains(id, StringComparer.OrdinalIgnoreCase));
    }

    // A control and its label (or the switch with its own label) for one table line.
    AiItem MakeItem(AiRow row, List<AiRow> options) {
        AiItem item = new AiItem();
        string text = Say(row.Text);
        Dictionary<string, string> extra = ParseExtra(row.Extra);
        item.TableDef = extra.ContainsKey("def") ? extra["def"] : null;

        if (row.Kind == "M") {
            item.Kind = "names";
            item.Key = "names";
            item.Present = true;
            TextBox names = new TextBox {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 220,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Text = string.Join("\r\n", botNames) };
            item.Control = names;
            item.Row = Ui.Stack(Ui.Margin(Ui.Label(text), 0, 0, 0, 4), names);
            return item;
        }

        item.Key = row.Key;
        item.Field = row.Key;
        if (row.Key.StartsWith("bit:", StringComparison.Ordinal)) {
            string[] p = row.Key.Split(':');
            item.Kind = "bit";
            item.Field = "mod." + p[1];
            item.Mask = int.Parse(p[2], CultureInfo.InvariantCulture);
        } else if (row.Key.StartsWith("ban:", StringComparison.Ordinal)) {
            string[] p = row.Key.Split(':');
            item.Kind = "ban";
            item.Field = "mod." + p[1];
            item.Ids = p[2].Split('+');
        }

        AiField f;
        if (!fields.TryGetValue(item.Field, out f)) f = new AiField { Type = "", Min = "", Max = "", Default = "", Value = "", Available = false };
        item.Present = fields.ContainsKey(item.Field);
        bool usable = item.Present && f.Available && (!extra.ContainsKey("needs") || fields.ContainsKey(extra["needs"]));
        item.Type = f.Type;
        if (item.Kind == null) {
            if (options.Count > 0) item.Kind = "option";
            else if (f.Type == "int" || f.Type == "float") item.Kind = "number";
            else if (f.Type == "bool") item.Kind = "bool";
            else if (f.Type.Length == 0) item.Kind = extra.ContainsKey("scale") || extra.ContainsKey("step") ? "number" : "bool";
            else item.Kind = "text";
        }

        switch (item.Kind) {
            case "bit":
                item.Control = new CheckBox { Content = Ui.Label(text), IsChecked = ((int)ParseNumber(Effective(item.Field, null), 0) & item.Mask) != 0 };
                break;
            case "ban":
                item.Control = new CheckBox { Content = Ui.Label(text), IsChecked = HasAll(Effective(item.Field, null), item.Ids) };
                break;
            case "bool":
                item.Control = new CheckBox { Content = Ui.Label(text), IsChecked = Effective(item.Field, item.TableDef) == "1" };
                break;
            case "option": {
                item.Values = options.Select(o => o.Key).ToArray();
                string current = Effective(item.Field, item.TableDef);
                int index = Array.FindIndex(item.Values, v => string.Equals(v, current, StringComparison.OrdinalIgnoreCase));
                ComboBox combo = Ui.Combo(options.Select(o => Say(o.Text)), Math.Max(0, index));
                combo.MinWidth = 220;
                item.Control = combo;
                break;
            }
            case "number": {
                decimal scale = extra.ContainsKey("scale") ? decimal.Parse(extra["scale"], NumberStyles.Float, CultureInfo.InvariantCulture) : 1m;
                int step = extra.ContainsKey("step") ? int.Parse(extra["step"], CultureInfo.InvariantCulture) : 1;
                double low = ParseNumber(f.Min, 0);
                double high = ParseNumber(f.Max, 1000000);
                // Operations tickets also take -1 ("as in the game"), which the patch keeps outside its limits.
                if (item.Field.StartsWith("ops.", StringComparison.Ordinal)) low = -1;
                double start = ParseNumber(Effective(item.Field, item.TableDef), low);
                double sc = (double)scale;
                item.Scale = scale;
                Spinner spin = new Spinner(Shown(low * sc), Shown(high * sc), step, Shown(start * sc));
                // The number box of Spinner has side padding that cut off the last digit of three-digit values.
                StackPanel spinRow = spin.Child as StackPanel;
                if (spinRow != null && spinRow.Children.Count == 3 && spinRow.Children[1] is TextBox) ((TextBox)spinRow.Children[1]).Padding = new Thickness(0);
                item.Control = spin;
                break;
            }
            case "text":
                item.Control = new TextBox { Text = Effective(item.Field, item.TableDef), MinWidth = 200 };
                break;
        }
        item.Control.IsEnabled = usable;
        if (item.Kind == "bit" || item.Kind == "ban" || item.Kind == "bool") item.Row = (UIElement)item.Control;
        else item.Row = BehaviourWindow.Line(text, item.Control);
        return item;
    }

    // What a control shows as text, to see whether the player changed it.
    static string StateOf(FrameworkElement control) {
        CheckBox box = control as CheckBox;
        if (box != null) return box.IsChecked == true ? "1" : "0";
        Spinner spin = control as Spinner;
        if (spin != null) return spin.Value.ToString(CultureInfo.InvariantCulture);
        ComboBox combo = control as ComboBox;
        if (combo != null) return combo.SelectedIndex.ToString(CultureInfo.InvariantCulture);
        TextBox text = control as TextBox;
        return text != null ? text.Text : "";
    }

    // Shows a value (as the patch writes it) in the control of an item.
    void SetControl(AiItem item, string value) {
        CheckBox box = item.Control as CheckBox;
        if (box != null) { box.IsChecked = value == "1"; return; }
        Spinner spin = item.Control as Spinner;
        if (spin != null) { spin.Value = Shown(ParseNumber(value, 0) * (double)item.Scale); return; }
        ComboBox combo = item.Control as ComboBox;
        if (combo != null) {
            int index = Array.FindIndex(item.Values, v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) combo.SelectedIndex = index;
            return;
        }
        TextBox text = item.Control as TextBox;
        if (text != null) text.Text = value;
    }

    // "Значения патча": the table's def= or the patch's default; bans off; names untouched.
    void ResetDefaults() {
        foreach (AiItem item in items) {
            if (item.Kind == "names" || !item.Present) continue;
            AiField f = fields[item.Field];
            if (item.Kind == "ban") { ((CheckBox)item.Control).IsChecked = false; continue; }
            if (item.Kind == "bit") {
                if (f.Default.Length > 0) ((CheckBox)item.Control).IsChecked = ((int)ParseNumber(f.Default, 0) & item.Mask) != 0;
                continue;
            }
            string value = !string.IsNullOrEmpty(item.TableDef) ? item.TableDef : f.Default;
            if (value.Length > 0) SetControl(item, value);
        }
    }

    // "Сохранить": checks the names and the classes, writes the changes through the patch, then closes.
    void SaveClick() {
        List<string> names = null;
        AiItem namesItem = items.FirstOrDefault(i => i.Kind == "names");
        if (namesItem != null && StateOf(namesItem.Control) != namesItem.Loaded) {
            names = new List<string>();
            foreach (string raw in ((TextBox)namesItem.Control).Text.Split('\n')) {
                string line = raw.TrimEnd('\r');
                if (line.Trim().Length == 0) continue;
                if (line != line.Trim() || line.IndexOf('\t') >= 0) {
                    Dialog.Show(this, Say("Имя не может начинаться или заканчиваться пробелом и не может содержать табуляцию: «" + line + "».",
                        "A name cannot start or end with a space or contain a tab: «" + line + "».",
                        "Un nombre no puede empezar ni acabar con espacio ni contener tabulación: «" + line + "»."), title, DialogKind.Warning);
                    return;
                }
                names.Add(line);
            }
            if (names.Count > 255) {
                Dialog.Show(this, Say("Имён не больше 255.", "No more than 255 names.", "No más de 255 nombres."), title, DialogKind.Warning);
                return;
            }
        }
        if (classShares.Count == 4 && classShares.All(s => s.Value == 0)) {
            Dialog.Show(this, Say("Оставьте хотя бы один класс больше нуля.", "Leave at least one class above zero.", "Deja al menos una clase por encima de cero."), title, DialogKind.Warning);
            return;
        }

        List<string> lines = new List<string>();
        Dictionary<string, int> masks = new Dictionary<string, int>();
        Dictionary<string, List<string>> bans = new Dictionary<string, List<string>>();
        foreach (AiItem item in items) {
            if (item.Kind == "names" || StateOf(item.Control) == item.Loaded) continue;
            if (item.Kind == "bit") {
                if (!masks.ContainsKey(item.Field)) masks[item.Field] = (int)ParseNumber(Effective(item.Field, null), 0);
                int mask = masks[item.Field];
                masks[item.Field] = Ui.On((CheckBox)item.Control) ? (mask | item.Mask) : (mask & ~item.Mask);
            } else if (item.Kind == "ban") {
                if (!bans.ContainsKey(item.Field)) bans[item.Field] = Effective(item.Field, null).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                List<string> list = bans[item.Field];
                list.RemoveAll(x => item.Ids.Contains(x, StringComparer.OrdinalIgnoreCase));
                if (Ui.On((CheckBox)item.Control)) list.AddRange(item.Ids);
            } else if (item.Kind == "bool") {
                lines.Add(item.Key + "\t" + (Ui.On((CheckBox)item.Control) ? "1" : "0"));
            } else if (item.Kind == "number") {
                decimal value = ((Spinner)item.Control).Value / item.Scale;
                string text = item.Type == "int"
                    ? ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture)
                    : value.ToString("0.############################", CultureInfo.InvariantCulture);
                lines.Add(item.Key + "\t" + text);
            } else if (item.Kind == "option") {
                lines.Add(item.Key + "\t" + item.Values[((ComboBox)item.Control).SelectedIndex]);
            } else if (item.Kind == "text") {
                lines.Add(item.Key + "\t" + ((TextBox)item.Control).Text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
            }
        }
        foreach (KeyValuePair<string, int> pair in masks) lines.Add(pair.Key + "\t" + pair.Value.ToString(CultureInfo.InvariantCulture));
        foreach (KeyValuePair<string, List<string>> pair in bans) lines.Add(pair.Key + "\t" + string.Join(",", pair.Value));
        if (names != null) {
            List<string> parts = new List<string> { "names" };
            parts.AddRange(names);
            lines.Add(string.Join("\t", parts));
        }
        if (lines.Count == 0) {
            Close();
            return;
        }

        string work = Path.Combine(files, "work");
        Directory.CreateDirectory(work);
        string changes = Path.Combine(work, "aipatch-changes.txt");
        File.WriteAllLines(changes, lines, new UTF8Encoding(false));
        string[] answer = AiPatchTool.Run(package, game, files, "set", changes);
        if (answer == null) throw new InvalidOperationException(Say("Помощник ИИ-патча не ответил.", "The AI patch helper did not answer.", "El ayudante del parche de IA no respondió."));
        string error = AiPatchTool.ErrorOf(answer);
        if (error != null || answer.Length == 0 || !answer[0].StartsWith("ok", StringComparison.Ordinal)) {
            string reason = error ?? (answer.Length > 0 ? answer[0] : "");
            Dialog.Show(this, Say("Патч не принял настройки:", "The patch did not accept the settings:", "El parche no aceptó los ajustes:") + "\n\n" + reason, title, DialogKind.Warning);
            return;
        }
        Dialog.Show(this, Say("Сохранено. Начнёт действовать при следующем запуске игры.", "Saved. It takes effect the next time the game starts.", "Guardado. Se aplica la próxima vez que inicies el juego."), title, DialogKind.Info);
        Close();
    }
}
