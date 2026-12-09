// Read-only: lists the team-wide vehicle limits (TotalCountSimultaneouslyOfType...) of every multiplayer
// level mode: where the number comes from and which spawners it feeds.
// Usage: Caps.exe <frostyEditorDir> <gameDir> <out.tsv>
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

namespace Caps {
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
    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }
    static readonly Dictionary<int, string> Limits = new Dictionary<int, string> {
        { Hash("TotalCountSimultaneouslyOfType"), "any" },
        { Hash("TotalCountSimultaneouslyOfTypeTeam1"), "team1" },
        { Hash("TotalCountSimultaneouslyOfTypeTeam2"), "team2" } };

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

    static readonly Dictionary<Guid, Dictionary<Guid, object>> cache = new Dictionary<Guid, Dictionary<Guid, object>>();

    static object Target(PointerRef p) {
        if (p.Type == PointerRefType.Internal) return p.Internal;
        if (p.Type != PointerRefType.External) return null;
        Dictionary<Guid, object> map;
        if (!cache.TryGetValue(p.External.FileGuid, out map)) {
            map = new Dictionary<Guid, object>();
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            if (entry != null)
                foreach (object o in App.AssetManager.GetEbx(entry).Objects) {
                    object id = Get(o, "__InstanceGuid");
                    if (id != null && (bool)Get(id, "IsExported")) map[(Guid)Get(id, "ExportedGuid")] = o;
                }
            cache[p.External.FileGuid] = map;
        }
        object found;
        return map.TryGetValue(p.External.ClassGuid, out found) ? found : null;
    }

    static string Blueprint(object o) {
        if (o == null) return "?";
        object b = Get(o, "Blueprint");
        if (b is PointerRef && ((PointerRef)b).Type == PointerRefType.External) {
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(((PointerRef)b).External.FileGuid);
            if (e != null) return e.Filename;
        }
        return o.GetType().Name;
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        var assets = am.EnumerateEbx().Where(e => (e.Type == "SubWorldData" || e.Type == "WorldPartData")
            && e.Name.ToLowerInvariant().Contains("levels/") && !e.Name.ToLowerInvariant().Contains("/sp/")).OrderBy(e => e.Name).ToList();
        var rows = new List<string>();
        foreach (EbxAssetEntry entry in assets) {
            EbxAsset asset = am.GetEbx(entry);
            IList connections = Get(asset.RootObject, "PropertyConnections") as IList;
            if (connections == null) continue;
            var found = new Dictionary<string, int>();
            foreach (object c in connections) {
                string team;
                if (!Limits.TryGetValue((int)Get(c, "TargetFieldId"), out team)) continue;
                object source = Target((PointerRef)Get(c, "Source"));
                int id = (int)Get(c, "SourceFieldId");
                string value = source == null ? "?" : source.GetType().Name;
                IList fields = source == null ? null : Get(source, "Fields") as IList;
                if (fields != null) {
                    object field = fields.Cast<object>().FirstOrDefault(f => (int)Get(f, "Id") == id);
                    value = field == null ? "no field" : Get(field, "Value").ToString();
                }
                string key = id + "\t" + value + "\t" + team + "\t" + Blueprint(Target((PointerRef)Get(c, "Target")));
                int n; found.TryGetValue(key, out n); found[key] = n + 1;
            }
            foreach (var pair in found) rows.Add(entry.Name + "\t" + pair.Key + "\t" + pair.Value);
        }
        File.WriteAllLines(args[2], new[] { "asset\tfield\tvalue\tteam\tspawner\tinstances" }.Concat(rows).ToArray(), new UTF8Encoding(false));
        Console.WriteLine("assets scanned: {0}, rows: {1}", assets.Count, rows.Count);
    }
}
}
