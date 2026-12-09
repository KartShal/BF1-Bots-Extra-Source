// Read-only explorer of BF1 EBX data (Frosty 1.0.6.3).
// Usage: Explore.exe <frostyEditorDir> <gameDir> refs <targetRegex>
//        Explore.exe <frostyEditorDir> <gameDir> dump <assetName> [objectTypeRegex]
//        Explore.exe <frostyEditorDir> <gameDir> users <assetName>
using System;
using System.Collections;
using System.Collections.Generic;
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

namespace Stands {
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
    static readonly Dictionary<int, string> names = new Dictionary<int, string>();

    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }

    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
        File.WriteAllText("scan-config.json", "{}");
        Config.Load("scan-config.json");
        App.FileSystem = new FileSystem(game);
        // A mod profile keeps a link to an Update folder the game does not have.
        foreach (var source in ProfilesLibrary.Sources)
            try { App.FileSystem.AddSource(source.Path, source.SubDirs); } catch (DirectoryNotFoundException) { }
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
    static string F(object v) { return Convert.ToSingle(v).ToString("0.0", CultureInfo.InvariantCulture); }

    // Tank stands of one layer (place, ids), then every connection and registry entry of the mode that names them.
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        EbxAssetEntry layer = am.GetEbxEntry(args[2]);
        EbxAsset asset = am.GetEbx(layer);
        var stands = new Dictionary<Guid, string>();
        var objects = new List<object>();
        int index = 0;
        foreach (object o in asset.Objects) {
            int at = index++;
            object blueprint = Get(o, "Blueprint");
            if (!(blueprint is PointerRef) || ((PointerRef)blueprint).Type != PointerRefType.External) continue;
            EbxAssetEntry b = am.GetEbxEntry(((PointerRef)blueprint).External.FileGuid);
            if (b == null || !System.Text.RegularExpressions.Regex.IsMatch(b.Filename, "^SpawnerPrefab_(Tanker|Pilot|Cavalryman)")) continue;
            object id = Get(o, "__InstanceGuid");
            bool exported = (bool)Get(id, "IsExported");
            Guid guid = exported ? (Guid)Get(id, "ExportedGuid") : Guid.Empty;
            object trans = Get(Get(o, "BlueprintTransform"), "trans");
            string name = "stand@" + at;
            stands[guid] = name;
            objects.Add(o);
            Console.WriteLine("{0}: {1} exported={2} at {3} {4} {5} flags={6}", name, b.Filename, exported, F(Get(trans, "x")), F(Get(trans, "y")), F(Get(trans, "z")), Get(o, "Flags"));
        }
        string mode = layer.Name.Substring(0, layer.Name.LastIndexOf('/')).ToLowerInvariant();
        foreach (EbxAssetEntry e in am.EnumerateEbx().Where(e => e.Name.ToLowerInvariant().StartsWith(mode)).OrderBy(e => e.Name).ToList()) {
            EbxAsset a = am.GetEbx(e);
            object root = a.RootObject;
            var found = new Dictionary<string, List<string>>();
            Func<object, string> which = r => {
                if (!(r is PointerRef)) return null;
                PointerRef p = (PointerRef)r;
                if (p.Type == PointerRefType.Internal) { int i = objects.FindIndex(x => Object.ReferenceEquals(x, p.Internal)); return i < 0 ? null : stands.Values.ElementAt(i); }
                string n;
                return p.Type == PointerRefType.External && p.External.FileGuid == layer.Guid && stands.TryGetValue(p.External.ClassGuid, out n) ? n : null;
            };
            foreach (string list in new[] { "PropertyConnections", "EventConnections", "LinkConnections" }) {
                IList links = Get(root, list) as IList;
                if (links == null) continue;
                foreach (object link in links) {
                    string s = which(Get(link, "Source")), t = which(Get(link, "Target"));
                    if (s == null && t == null) continue;
                    string key = (s ?? "other") + " -> " + (t ?? "other");
                    string detail = list.Replace("Connections", "") + " " + (Get(link, "SourceFieldId") ?? Get(Get(link, "SourceEvent"), "Id")) + ">" + (Get(link, "TargetFieldId") ?? Get(Get(link, "TargetEvent"), "Id"));
                    if (!found.ContainsKey(key)) found[key] = new List<string>();
                    found[key].Add(detail);
                }
            }
            IList registered = Get(root, "Objects") as IList;
            if (registered != null) {
                var hits = registered.Cast<object>().Select(which).Where(x => x != null).ToList();
                if (hits.Count > 0) Console.WriteLine("{0} [{1}] Objects list: {2}", e.Filename, e.Type, string.Join(" ", hits.ToArray()));
            }
            foreach (var pair in found) Console.WriteLine("{0}  {1}: {2}", e.Filename, pair.Key, string.Join(", ", pair.Value.ToArray()));
        }
    }
}
}
