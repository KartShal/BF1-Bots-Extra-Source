// The progress window of the menu: while install.ps1 or uninstall.ps1 works (started hidden with -Log), it shows the
// marks and the lines the script writes to its log file. The player sees steps, time and the result, not a console.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed class ProgressWindow : DarkWindow {
    static readonly string[] Marks = { "step", "warn", "done", "error" };

    readonly string log;
    readonly Process process;
    readonly int language;
    readonly TextBlock step, warnings, result, time;
    readonly ProgressBar bar;
    readonly TextBox details;
    readonly Button close;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    readonly List<byte> partial = new List<byte>();
    readonly List<string> recent = new List<string>();
    readonly StringBuilder errorText = new StringBuilder();
    long position;
    string done;
    bool inError, finished;

    // process == null: the window only shows a finished log (for pictures of the window).
    internal ProgressWindow(Window owner, string heading, string log, Process process, int language) : base(false, true, false) {
        this.log = log;
        this.process = process;
        this.language = language;
        Heading = heading;
        if (owner != null && owner.IsVisible) Owner = owner;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;

        StackPanel body = new StackPanel { Margin = new Thickness(24, 18, 24, 16), Width = 520 };
        step = new TextBlock { FontFamily = Ui.Display, FontSize = 16, TextWrapping = TextWrapping.Wrap, Text = T("Подготовка…", "Preparing…", "Preparando…") };
        bar = new ProgressBar { Height = 6, IsIndeterminate = true, Foreground = Ui.Accent, Background = Ui.FieldBack, BorderThickness = new Thickness(0), Margin = new Thickness(0, 12, 0, 6) };
        time = Ui.Note(T("Прошло", "Elapsed", "Tiempo") + " 0:00");
        warnings = new TextBlock { Foreground = Ui.Hex("#F5B48A"), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        result = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
        details = new TextBox {
            IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 12, Height = 220, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 8, 6), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0)
        };
        body.Children.Add(step);
        body.Children.Add(bar);
        body.Children.Add(time);
        body.Children.Add(warnings);
        body.Children.Add(result);
        body.Children.Add(details);

        Button toggle = Ui.Button(T("Подробности", "Details", "Detalles"), () => {
            details.Visibility = details.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            Refit();
        });
        toggle.Margin = new Thickness(0, 0, 8, 0);
        close = Ui.Primary(T("Закрыть", "Close", "Cerrar"), () => Close());
        close.Visibility = Visibility.Collapsed;    // the Play style looks the same when disabled: the button appears at the end
        StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(toggle);
        row.Children.Add(close);
        body.Children.Add(row);
        Body = body;

        Closing += (s, e) => { if (!finished) e.Cancel = true; };
        timer.Tick += (s, e) => Tick();
        ReadLog();
        if (process == null) Finish();
        else timer.Start();
    }

    string T(string ru, string en, string es) { return new[] { ru, en, es }[language]; }

    void Tick() {
        if (finished) return;
        ReadLog();
        time.Text = T("Прошло", "Elapsed", "Tiempo") + " " + Clock();
        if (process.HasExited) Finish();
    }

    string Clock() {
        TimeSpan span = clock.Elapsed;
        return ((int)span.TotalMinutes).ToString() + ":" + span.Seconds.ToString("00");
    }

    // Reads the bytes the script wrote since the last time and shows every whole line.
    void ReadLog() {
        if (!File.Exists(log)) return;
        using (FileStream file = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            if (file.Length < position) Reset();
            file.Position = position;
            MemoryStream chunk = new MemoryStream();
            file.CopyTo(chunk);
            position += chunk.Length;
            partial.AddRange(chunk.ToArray());
        }
        int end = partial.LastIndexOf((byte)'\n');
        if (end < 0) return;
        string text = Encoding.UTF8.GetString(partial.GetRange(0, end + 1).ToArray());
        partial.RemoveRange(0, end + 1);
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length - 1; i++) Line(lines[i].TrimEnd('\r'));
        details.ScrollToEnd();
    }

    void Reset() {
        position = 0;
        partial.Clear();
        recent.Clear();
        errorText.Clear();
        done = null;
        inError = false;
        step.Text = "";
        warnings.Text = "";
        warnings.Visibility = Visibility.Collapsed;
        details.Text = "";
    }

    void Line(string line) {
        string kind = null;
        string text = line;
        foreach (string mark in Marks) {
            if (line.StartsWith("@" + mark + " ", StringComparison.Ordinal)) { kind = mark; text = line.Substring(mark.Length + 2); break; }
        }
        details.AppendText(text + "\n");
        recent.Add(text);
        if (inError) { errorText.AppendLine(text); return; }
        if (kind == "step") step.Text = text.Trim('=', ' ');    // the title line of install.ps1 is "=== ... ==="
        else if (kind == "warn") {
            warnings.Text = warnings.Text.Length > 0 ? warnings.Text + "\n" + text : text;
            warnings.Visibility = Visibility.Visible;
        }
        else if (kind == "done") done = text;
        else if (kind == "error") { inError = true; errorText.AppendLine(text); }
    }

    void Finish() {
        if (finished) return;
        finished = true;
        timer.Stop();
        if (process != null) ReadLog();
        int code = process == null ? (inError ? 1 : 0) : process.ExitCode;
        bar.IsIndeterminate = false;
        bar.Value = bar.Maximum;
        step.Visibility = Visibility.Collapsed;
        result.Visibility = Visibility.Visible;
        if (code == 0) {
            bar.Foreground = Ui.Good;
            result.Text = done ?? T("Готово", "Done", "Listo");
            result.Foreground = Ui.Good;
        } else {
            bar.Foreground = Ui.Warn;
            string text = errorText.ToString().Trim();
            if (text.Length == 0) text = string.Join("\n", recent.GetRange(Math.Max(0, recent.Count - 5), Math.Min(5, recent.Count)));
            result.Text = text;
            result.Foreground = Ui.Warn;
            details.Visibility = Visibility.Visible;
        }
        close.Visibility = Visibility.Visible;
        close.IsDefault = true;
        close.Focus();
        Refit();
    }

    // A shown window that follows its content does not grow by itself when parts of it appear: switch it off and on.
    void Refit() {
        if (!IsLoaded) return;
        UpdateLayout();
        SizeToContent = SizeToContent.Manual;
        SizeToContent = SizeToContent.WidthAndHeight;
    }
}
