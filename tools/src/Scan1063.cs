// Read-only scan of BF1 level data for vehicle spawn limits (Frosty 1.0.6.3).
// Usage: Scan1063.exe <frostyEditorDir> <gameDir> <outFile> <assetNameRegex>
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace VehicleScan {
internal static class Program {
    static string frosty;

    [STAThread]
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Console.OutputEncoding = new UTF8Encoding(false);
        try { Scan.Run(args[1], args[2], args[3]); return 0; }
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
    public void LogWarning(string text, params object[] args) { Console.WriteLine("warn: " + text); }
    public void LogError(string text, params object[] args) { Console.WriteLine("error: " + text); }
}

internal static class Scan {
    static readonly string[] Fields = { "MaxCount", "MaxCountSimultaneously", "TotalCountSimultaneouslyOfType",
        "TotalCountSimultaneouslyOfTypeTeam1", "TotalCountSimultaneouslyOfTypeTeam2", "LockedTeam", "AutoSpawn",
        "Enabled", "InitialSpawnDelay", "SpawnDelay" };

    static object Get(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        return p == null ? "-" : p.GetValue(o, null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Load(string game) {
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

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run(string game, string outFile, string filter) {
        Stopwatch watch = Stopwatch.StartNew();
        Load(game);
        AssetManager am = App.AssetManager;
        Console.WriteLine("index loaded in {0:0} s", watch.Elapsed.TotalSeconds);
        Regex wanted = new Regex(filter, RegexOptions.IgnoreCase);
        List<EbxAssetEntry> entries = am.EnumerateEbx().Where(e => wanted.IsMatch(e.Name)).OrderBy(e => e.Name).ToList();
        Console.WriteLine("matching assets: {0}", entries.Count);
        StringBuilder text = new StringBuilder();
        text.AppendLine("asset\tvehicle\t" + string.Join("\t", Fields));
        Dictionary<string, int> types = new Dictionary<string, int>();
        int rows = 0, failed = 0;
        bool sample = false;
        foreach (EbxAssetEntry entry in entries) {
            try {
                EbxAsset asset = am.GetEbx(entry);
                foreach (object o in asset.Objects) {
                    string type = o.GetType().Name;
                    if (type.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("Spawn", StringComparison.OrdinalIgnoreCase) >= 0) {
                        int n; types.TryGetValue(type, out n); types[type] = n + 1;
                    }
                    if (type != "VehicleSpawnReferenceObjectData") continue;
                    if (!sample) {
                        sample = true;
                        Console.WriteLine("fields of a spawner: " + string.Join(", ", o.GetType().GetProperties().Select(p => p.Name).ToArray()));
                    }
                    string vehicle = "?";
                    object blueprint = Get(o, "Blueprint");
                    if (blueprint is PointerRef) {
                        PointerRef pointer = (PointerRef)blueprint;
                        if (pointer.Type == PointerRefType.External) {
                            EbxAssetEntry target = am.GetEbxEntry(pointer.External.FileGuid);
                            if (target != null) vehicle = target.Name;
                        }
                    }
                    text.Append(entry.Name).Append('\t').Append(vehicle);
                    foreach (string field in Fields) text.Append('\t').Append(Convert.ToString(Get(o, field), CultureInfo.InvariantCulture));
                    text.AppendLine();
                    rows++;
                }
            } catch (Exception ex) {
                if (failed++ < 3) Console.WriteLine("cannot read {0}: {1}", entry.Name, ex.Message);
            }
        }
        File.WriteAllText(outFile, text.ToString(), new UTF8Encoding(false));
        Console.WriteLine("vehicle spawners: {0}, unreadable assets: {1}, total {2:0} s", rows, failed, watch.Elapsed.TotalSeconds);
        foreach (var pair in types.OrderByDescending(p => p.Value).Take(30)) Console.WriteLine("type {0} x{1}", pair.Key, pair.Value);
    }
}
}
