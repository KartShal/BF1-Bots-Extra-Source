// Read-only: lists every soldier weapon of BF1 (multiplayer and campaign) and where it is used. Summary: docs/WEAPONS.md.
// Usage: WeaponAll.exe <frostyEditorDir> <gameDir>
// Output lines: B blueprint + bundles, U unlock (variant) + its blueprint + bundles, R who refers to a weapon,
//               F firing data + its users, A AI weapon data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.Managers;

namespace WeaponAll {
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

    static string Bundles(AssetManager am, EbxAssetEntry e) {
        var names = new List<string>();
        foreach (int b in e.Bundles) { var be = am.GetBundleEntry(b); if (be != null) names.Add(be.Name); }
        return string.Join(";", names.Distinct().OrderBy(n => n).ToArray());
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        var all = am.EnumerateEbx().ToList();
        var byGuid = all.GroupBy(e => e.Guid).ToDictionary(g => g.Key, g => g.First());
        Console.WriteLine("#types");
        foreach (var g in all.Where(e => e.Type.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0).GroupBy(e => e.Type).OrderBy(g => g.Key))
            Console.WriteLine("{0}\t{1}", g.Key, g.Count());
        Console.WriteLine("#blueprints");
        foreach (var e in all.Where(e => e.Type == "SoldierWeaponBlueprint").OrderBy(e => e.Name))
            Console.WriteLine("B\t{0}\t{1}", e.Name, Bundles(am, e));
        Console.WriteLine("#unlocks");
        foreach (var e in all.Where(e => e.Type == "SoldierWeaponUnlockAsset").OrderBy(e => e.Name)) {
            var deps = e.DependentAssets.Where(byGuid.ContainsKey).Select(g => byGuid[g])
                .Where(d => d.Type == "SoldierWeaponBlueprint").Select(d => d.Name).ToArray();
            Console.WriteLine("U\t{0}\t{1}\t{2}", e.Name, string.Join(";", deps), Bundles(am, e));
        }
        // Who refers to each blueprint or to an unlock of it (one step back), with the referrer's bundles.
        var bp = all.Where(e => e.Type == "SoldierWeaponBlueprint").ToList();
        var owner = new Dictionary<Guid, string>();
        foreach (var e in bp) owner[e.Guid] = e.Name;
        foreach (var e in all.Where(e => e.Type == "SoldierWeaponUnlockAsset" || e.Type == "SoldierWeaponMultiUnlock" || e.Type == "SoldierWeaponBlueprintBundle"))
            foreach (var g in e.DependentAssets) if (byGuid.ContainsKey(g) && byGuid[g].Type == "SoldierWeaponBlueprint" && !owner.ContainsKey(e.Guid)) owner[e.Guid] = byGuid[g].Name;
        Console.WriteLine("#referrers");
        foreach (var e in all) {
            if (owner.ContainsKey(e.Guid) && e.Type != "SoldierWeaponMultiUnlock") continue;
            var hits = e.DependentAssets.Where(owner.ContainsKey).Select(g => owner[g]).Distinct().ToArray();
            if (hits.Length == 0) continue;
            string bundles = Bundles(am, e);
            foreach (string w in hits) Console.WriteLine("R\t{0}\t{1}\t{2}\t{3}", w, e.Name, e.Type, bundles.Length > 300 ? bundles.Substring(0, 300) + "..." : bundles);
        }
        Console.WriteLine("#firing");
        var firing = new HashSet<Guid>(all.Where(e => e.Type == "WeaponFiringDataAsset").Select(e => e.Guid));
        foreach (var f in all.Where(e => e.Type == "WeaponFiringDataAsset").OrderBy(e => e.Name)) {
            var users = all.Where(e => e.DependentAssets.Contains(f.Guid) && e.Type != "NetworkRegistryAsset").Select(e => e.Name + "[" + e.Type + "]").ToArray();
            Console.WriteLine("F\t{0}\t{1}", f.Name, string.Join(" | ", users));
        }
        Console.WriteLine("#aiweapons");
        foreach (var e in all.Where(e => e.Type == "AIWeaponData").OrderBy(e => e.Name)) Console.WriteLine("A\t{0}\t{1}", e.Name, Bundles(am, e));
    }
}
}
