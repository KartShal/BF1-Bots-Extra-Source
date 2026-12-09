// Read-only: where the elite kit points are placed in multiplayer levels, what connects to them, and whether a
// network registry lists the placements. Usage: KitPlaces.exe <frostyEditorDir> <gameDir> <out.tsv>
using System;
using System.Collections;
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

namespace KitPlaces {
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

    static object Get(object o, string name) { PropertyInfo p = o.GetType().GetProperty(name); return p == null ? null : p.GetValue(o, null); }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        EbxAssetEntry request = am.GetEbxEntry("Gameplay/Weapons/FieldKits/FieldKit_SpawnRequest");
        var kits = am.EnumerateEbx().Where(e => e.Type == "SpatialPrefabBlueprint" && e.DependentAssets.Contains(request.Guid)
            && !e.Name.ToLowerInvariant().Contains("zonecontrol")).ToDictionary(e => e.Guid, e => e.Filename);
        var files = am.EnumerateEbx().Where(e => (e.Type == "WorldPartData" || e.Type == "SubWorldData") && !e.Name.ToLowerInvariant().Contains("/sp/")
            && e.Name.ToLowerInvariant().Contains("levels/") && e.DependentAssets.Any(kits.ContainsKey)).OrderBy(e => e.Name).ToList();

        var subworlds = am.EnumerateEbx().Where(e => e.Type == "SubWorldData" && !e.Name.ToLowerInvariant().Contains("/sp/")).ToList();
        var registries = am.EnumerateEbx().Where(e => e.Type == "NetworkRegistryAsset" && !e.Name.ToLowerInvariant().Contains("/sp/")).ToList();
        var rows = new List<string>();
        foreach (EbxAssetEntry entry in files) {
            EbxAsset asset = am.GetEbx(entry);
            var placements = new List<object>();
            foreach (object o in asset.Objects) {
                object b = Get(o, "Blueprint");
                if (b is PointerRef && ((PointerRef)b).Type == PointerRefType.External && kits.ContainsKey(((PointerRef)b).External.FileGuid)) placements.Add(o);
            }
            var ids = new HashSet<Guid>(placements.Select(o => (Guid)Get(Get(o, "__InstanceGuid"), "ExportedGuid")));
            int own = 0, outside = 0, listed = 0;
            foreach (string list in new[] { "PropertyConnections", "EventConnections", "LinkConnections" }) {
                IList connections = Get(asset.RootObject, list) as IList;
                if (connections == null) continue;
                foreach (object c in connections)
                    foreach (string end in new[] { "Source", "Target" }) {
                        PointerRef p = (PointerRef)Get(c, end);
                        if (p.Type == PointerRefType.Internal && placements.Contains(p.Internal)) own++;
                    }
            }
            foreach (EbxAssetEntry sub in subworlds.Where(s => s.DependentAssets.Contains(entry.Guid))) {
                object root = am.GetEbx(sub).RootObject;
                foreach (string list in new[] { "PropertyConnections", "EventConnections", "LinkConnections" })
                    foreach (object c in (IEnumerable)Get(root, list))
                        foreach (string end in new[] { "Source", "Target" }) {
                            PointerRef p = (PointerRef)Get(c, end);
                            if (p.Type == PointerRefType.External && p.External.FileGuid == entry.Guid && ids.Contains(p.External.ClassGuid)) outside++;
                        }
            }
            foreach (EbxAssetEntry registry in registries.Where(r => r.DependentAssets.Contains(entry.Guid)))
                foreach (object o in (IEnumerable)Get(am.GetEbx(registry).RootObject, "Objects")) {
                    PointerRef p = (PointerRef)o;
                    if (p.Type == PointerRefType.External && p.External.FileGuid == entry.Guid && ids.Contains(p.External.ClassGuid)) listed++;
                }
            rows.Add(string.Join("\t", new[] { entry.Name, entry.Type, placements.Count.ToString(), own.ToString(), outside.ToString(), listed.ToString(),
                string.Join(",", asset.Objects.Select(o => o.GetType().Name).Distinct().OrderBy(n => n).ToArray()) }));
        }
        File.WriteAllLines(args[2], new[] { "asset\ttype\tkits\townConnections\tsubworldConnections\tregistryEntries\tobjectTypes" }.Concat(rows).ToArray(), new UTF8Encoding(false));
        Console.WriteLine("level files with kit points: {0}", rows.Count);
    }
}
}
