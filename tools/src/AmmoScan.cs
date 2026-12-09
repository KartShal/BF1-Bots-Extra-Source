// Read-only: how BF1 weapon data defines reserve ammo (Frosty 1.0.6.3).
// Usage: AmmoScan.exe <frostyEditorDir> <gameDir>
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace AmmoScan {
internal static class Program {
    static string frosty;

    [STAThread]
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Console.OutputEncoding = new UTF8Encoding(false);
        try { Tool.Run(args); return 0; }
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

internal sealed class Logger : ILogger {
    public void Log(string text, params object[] args) { }
    public void LogWarning(string text, params object[] args) { }
    public void LogError(string text, params object[] args) { Console.WriteLine("error: " + text); }
}

internal static class Tool {
    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
        File.WriteAllText("scan-config.json", "{}");
        Config.Load("scan-config.json");
        App.FileSystem = new FileSystem(game);
        foreach (var source in ProfilesLibrary.Sources) App.FileSystem.AddSource(source.Path, source.SubDirs);
        App.FileSystem.Initialize();
        App.ResourceManager = new ResourceManager(App.FileSystem);
        App.ResourceManager.SetLogger(logger);
        App.ResourceManager.Initialize();
        App.AssetManager = new AssetManager(App.FileSystem, App.ResourceManager);
        TypeLibrary.Initialize();
        App.AssetManager.SetLogger(logger);
        App.AssetManager.Initialize(true);
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        var weapons = am.EnumerateEbx().Where(e => e.Type == "SoldierWeaponBlueprint" && !e.Name.ToLowerInvariant().Contains("/sp/")).OrderBy(e => e.Name).ToList();
        Console.WriteLine("soldier weapon blueprints: {0}", weapons.Count);
        bool described = false;
        int withAmmo = 0, failed = 0;
        var magazines = new Dictionary<string, int>();
        var examples = new Dictionary<string, List<string>>();
        foreach (EbxAssetEntry entry in weapons) {
            try {
                bool found = false;
                foreach (object o in am.GetEbx(entry).Objects) {
                    PropertyInfo p = o.GetType().GetProperty("Ammo");
                    if (p == null) continue;
                    object ammo = p.GetValue(o, null);
                    if (ammo == null || ammo.GetType().GetProperty("NumberOfMagazines") == null) continue;
                    if (!described) {
                        described = true;
                        Console.WriteLine("{0}.Ammo is {1}: {2}", o.GetType().Name, ammo.GetType().Name, string.Join(", ",
                            ammo.GetType().GetProperties().Where(q => !q.Name.StartsWith("__")).Select(q => q.Name + "=" + Convert.ToString(q.GetValue(ammo, null), CultureInfo.InvariantCulture)).ToArray()));
                    }
                    string value = Convert.ToString(ammo.GetType().GetProperty("NumberOfMagazines").GetValue(ammo, null), CultureInfo.InvariantCulture);
                    int n; magazines.TryGetValue(value, out n); magazines[value] = n + 1;
                    if (!examples.ContainsKey(value)) examples[value] = new List<string>();
                    if (examples[value].Count < 4 && !examples[value].Contains(entry.Filename)) examples[value].Add(entry.Filename);
                    found = true;
                }
                if (found) withAmmo++;
            } catch (Exception ex) {
                if (failed++ < 3) Console.WriteLine("cannot read {0}: {1}", entry.Name, ex.Message);
            }
        }
        Console.WriteLine("weapons with ammo settings: {0}, unreadable: {1}", withAmmo, failed);
        foreach (var pair in magazines.OrderByDescending(x => x.Value))
            Console.WriteLine("NumberOfMagazines={0}: {1} entries, e.g. {2}", pair.Key, pair.Value, string.Join(", ", examples[pair.Key].ToArray()));
    }
}
}
