// Read-only: which objects of the given prefabs appear in network registries, and how their flags look.
// Usage: Registry.exe <frostyEditorDir> <gameDir> <assetName> [<assetName> ...]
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

namespace Registry {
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
        var registries = am.EnumerateEbx().Where(e => e.Type == "NetworkRegistryAsset").ToList();
        Console.WriteLine("network registries in the game: {0}", registries.Count);
        foreach (string name in args.Skip(2)) {
            EbxAssetEntry entry = am.GetEbxEntry(name);
            EbxAsset asset = am.GetEbx(entry);
            var types = new Dictionary<Guid, string>();
            foreach (object o in asset.Objects) {
                object id = Get(o, "__InstanceGuid");
                if ((bool)Get(id, "IsExported")) types[(Guid)Get(id, "ExportedGuid")] = o.GetType().Name;
            }
            var listed = new Dictionary<string, int>();
            var users = registries.Where(r => r.DependentAssets.Contains(entry.Guid)).ToList();
            foreach (EbxAssetEntry registry in users.Take(60)) {
                foreach (object o in (IEnumerable)Get(am.GetEbx(registry).RootObject, "Objects")) {
                    PointerRef p = (PointerRef)o;
                    if (p.Type != PointerRefType.External || p.External.FileGuid != entry.Guid) continue;
                    string type;
                    if (!types.TryGetValue(p.External.ClassGuid, out type)) type = "?";
                    int n; listed.TryGetValue(type, out n); listed[type] = n + 1;
                }
            }
            Console.WriteLine("== {0}: referenced by {1} registries", entry.Filename, users.Count);
            Console.WriteLine("   listed objects: {0}", listed.Count == 0 ? "none" : string.Join(", ", listed.Select(p => p.Key + " x" + p.Value).ToArray()));
            foreach (EbxAssetEntry registry in users.Take(3)) Console.WriteLine("   e.g. {0}", registry.Name);
            foreach (object o in asset.Objects.Where(o => o.GetType().Name.EndsWith("ReferenceObjectData"))) {
                object flags = Get(o, "Flags");
                Console.WriteLine("   {0}: Flags=0x{1:x} IndexInBlueprint={2} exported={3}", o.GetType().Name, flags == null ? 0 : Convert.ToUInt32(flags),
                    Get(o, "IndexInBlueprint"), Get(Get(o, "__InstanceGuid"), "IsExported"));
            }
            Console.WriteLine("   blueprint Objects: {0}, descriptor flags=0x{1:x}", ((IList)Get(asset.RootObject, "Objects")).Count, Convert.ToUInt32(Get(asset.RootObject, "Flags") ?? 0u));
        }
    }
}
}
