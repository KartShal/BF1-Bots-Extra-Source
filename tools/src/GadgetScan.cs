// Read-only: lists the ammo settings of every multiplayer soldier weapon. Usage: GadgetScan.exe <frostyEditorDir> <gameDir>
using System;
using System.Collections.Generic;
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

namespace GadgetScan {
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

    static object Get(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(o, null);
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        Console.WriteLine("weapon\tholder\tcapacity\tmagazines\tdelay\tpassive\tself\tinactive\tspeedup\tbagMultiplier");
        foreach (EbxAssetEntry entry in am.EnumerateEbx().Where(e => e.Type == "SoldierWeaponBlueprint" && !e.Name.ToLowerInvariant().Contains("/sp/")).OrderBy(e => e.Name)) {
            int rows = 0;
            foreach (object o in am.GetEbx(entry).Objects) {
                foreach (object holder in new[] { Get(o, "Ammo"), o }) {
                    if (holder == null || Get(holder, "NumberOfMagazines") == null) continue;
                    rows++;
                    Console.WriteLine(string.Join("\t", new[] { entry.Name, holder == o ? o.GetType().Name : o.GetType().Name + ".Ammo" }
                        .Concat(new[] { "MagazineCapacity", "NumberOfMagazines", "AutoReplenishDelay", "AutoReplenishMagazinesForPassiveReplenish", "AutoReplenishMagazine",
                            "AutoReplenishWhenInactive", "AutoReplenishSpeedupFactor", "AmmoBagPickupDelayMultiplier" }.Select(n => Convert.ToString(Get(holder, n), System.Globalization.CultureInfo.InvariantCulture))).ToArray()));
                }
            }
            if (rows == 0) Console.WriteLine(entry.Name + "\t-");
        }
    }
}
}
