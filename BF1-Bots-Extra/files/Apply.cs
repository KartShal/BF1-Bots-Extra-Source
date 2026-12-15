// Builds ModData\<pack> from .fbmod files with Frosty Mod Manager 1.0.6.3, without starting the game.
// Usage: Apply.exe <frostyModManagerDir> <gameDir> <modsDir> <packName> <modFile> [<modFile> ...] [--check]
// "--check" only loads everything and writes nothing into the game folder.
// Exit code 3 = Frosty could not create symbolic links ("symbolic links could not be created"); other failures are 1.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using Frosty.ModSupport;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.Managers;

namespace Apply {
internal static class Program {
    static string frosty;

    [STAThread]
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Console.OutputEncoding = new UTF8Encoding(false);
        try { return Tool.Run(args); }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }

    static Assembly Resolve(object sender, ResolveEventArgs e) {
        string name = new AssemblyName(e.Name).Name;
        if (name == "EbxClasses") return Assembly.LoadFrom(Path.Combine(frosty, "Profiles", "BF1SDK.dll"));
        foreach (string dir in new[] { frosty, Path.Combine(frosty, "ThirdParty"), Path.Combine(frosty, "Plugins") }) {
            string path = Path.Combine(dir, name + ".dll");
            if (File.Exists(path)) return Assembly.LoadFrom(path);
        }
        return null;
    }
}

// Frosty always ends by launching the game. The mod data is complete at the "applied" message,
// so cancel there; "Launching Game" is a second guard that aborts before the launch call.
internal sealed class Logger : ILogger {
    public readonly CancellationTokenSource Cancel = new CancellationTokenSource();
    public bool Applied;

    public void Log(string text, params object[] args) {
        if (text.StartsWith("progress:") || text.StartsWith("Initial load")) return;
        Console.WriteLine(text);
        if (text.StartsWith("Applied Mods in") || text == "Launching with previously generated data.") {
            Applied = true;
            Cancel.Cancel();
        }
        if (text == "Launching Game") throw new OperationCanceledException("game launch blocked");
    }
    public void LogWarning(string text, params object[] args) { Console.WriteLine("warning: " + text); }
    public void LogError(string text, params object[] args) { Console.WriteLine("error: " + text); }
}

internal static class Tool {
    static bool linksFailed;

    // Collects the text of all TextBlock and TextBox controls in the dialog, in visual-tree order.
    static string DialogText(DependencyObject node) {
        StringBuilder sb = new StringBuilder();
        CollectText(node, sb);
        return sb.ToString().Trim();
    }

    static void CollectText(DependencyObject node, StringBuilder sb) {
        string text = null;
        TextBlock block = node as TextBlock;
        TextBox box = node as TextBox;
        if (block != null) text = block.Text;
        else if (box != null) text = box.Text;
        if (!string.IsNullOrEmpty(text)) sb.Append(text).Append(' ');
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++) CollectText(VisualTreeHelper.GetChild(node, i), sb);
    }

    internal static int Run(string[] args) {
        string game = Path.GetFullPath(args[1]).TrimEnd('\\') + "\\";
        string mods = Path.GetFullPath(args[2]);
        string pack = args[3];
        bool check = args.Contains("--check");
        string[] files = args.Skip(4).Where(a => a != "--check").ToArray();

        // Frosty shows a "you will be prompted for elevated privileges" dialog. Close it automatically.
        Application window = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        DispatcherTimer closer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        closer.Tick += (s, e) => {
            foreach (Window w in window.Windows.Cast<Window>().Where(w => w.GetType().Name == "FrostyMessageBox").ToList()) {
                string said = DialogText(w);
                Console.WriteLine("Frosty dialog: " + (said.Length > 0 ? said : w.Title));
                if (said.IndexOf("symbolic links could not be created", StringComparison.OrdinalIgnoreCase) >= 0) linksFailed = true;
                w.Close();
            }
        };
        closer.Start();

        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.ModManager);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
        File.WriteAllText("scan-config.json", "{}");
        Config.Load("scan-config.json");
        App.FileSystem = new FileSystem(game);
        foreach (var source in ProfilesLibrary.Sources) App.FileSystem.AddSource(source.Path, source.SubDirs);
        App.FileSystem.Initialize();
        TypeLibrary.Initialize();
        // Mods that add text carry a resource of the localization plugin; the mod manager registers its handler only with the UI.
        Assembly text = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "FsLocalizationPlugin");
        string textPath = Path.Combine(Path.Combine(args[0], "Plugins"), "FsLocalizationPlugin.dll");
        if (text == null && File.Exists(textPath)) text = Assembly.LoadFrom(textPath);
        if (text != null) {
            MethodInfo define = typeof(PluginManager).GetMethod("LoadDefinitionsFromAssembly", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (object kind in Enum.GetValues(define.GetParameters()[0].ParameterType)) define.Invoke(App.PluginManager, new object[] { kind, text });
        }
        Console.WriteLine("text handler: " + (App.PluginManager.GetCustomHandler("FsUITextDatabase") != null));
        if (!File.Exists(Path.Combine("Caches", "bf1.cache"))) {
            Console.WriteLine("First run: indexing the game files, this takes a few minutes.");
            App.ResourceManager = new ResourceManager(App.FileSystem);
            App.ResourceManager.SetLogger(logger);
            App.ResourceManager.Initialize();
            App.AssetManager = new AssetManager(App.FileSystem, App.ResourceManager);
            App.AssetManager.SetLogger(logger);
            App.AssetManager.Initialize(true);
        }

        foreach (string file in files) {
            FrostyMod mod = new FrostyMod(Path.Combine(mods, file));
            Console.WriteLine("mod: {0} ({1} resources)", mod.ModDetails.Title, mod.Resources.Count());
        }

        if (check) {
            // Compile the executor methods now, so a missing dependency shows up before anything is written.
            foreach (MethodInfo m in typeof(FrostyModExecutor).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                if (!m.IsGenericMethodDefinition && !m.IsAbstract) RuntimeHelpers.PrepareMethod(m.MethodHandle);
            Frosty.Controls.FrostyMessageBox.Show("check", "check");
            Console.WriteLine("check ok");
            return 0;
        }

        try {
            int code = new FrostyModExecutor().Run(App.FileSystem, logger.Cancel.Token, logger, mods, pack, "", files);
            Console.WriteLine("executor stopped early with code {0}", code);
            // Code 3 means Frosty could not create symbolic links; install.ps1 shows a hint for it.
            if (linksFailed) return 3;
            return 1;
        } catch (OperationCanceledException) {
            if (!logger.Applied) { Console.WriteLine("cancelled before the mod data was complete"); return 1; }
        }

        string data = Path.Combine(game, "ModData", pack);
        if (!Directory.Exists(data) || !File.Exists(Path.Combine(data, "Patch", "layout.toc"))) throw new InvalidDataException("ModData is incomplete: " + data);
        Console.WriteLine("ModData ready: " + data);
        return 0;
    }
}
}
