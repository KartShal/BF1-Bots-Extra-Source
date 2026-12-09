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

namespace Order {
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

    // Is the order of exported objects (and of imports) sorted by their ids in the game's own files?
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        foreach (string name in args.Skip(2)) {
            EbxAssetEntry entry = am.GetEbxEntry(name);
            byte[] file;
            using (Stream s = am.GetEbxStream(entry))
            using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); file = copy.ToArray(); }
            EbxAsset asset;
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(file), App.FileSystem)) asset = reader.ReadAsset<EbxAsset>();
            var ids = new List<Guid>();
            var kinds = new List<string>();
            foreach (object o in asset.Objects) {
                object id = o.GetType().GetProperty("__InstanceGuid").GetValue(o, null);
                if (!(bool)id.GetType().GetProperty("IsExported").GetValue(id, null)) continue;
                ids.Add((Guid)id.GetType().GetProperty("ExportedGuid").GetValue(id, null));
                kinds.Add(o.GetType().Name);
            }
            Func<List<byte[]>, int> breaks = list => {
                int n = 0;
                for (int i = 1; i < list.Count; i++) {
                    int c = 0;
                    for (int k = 0; k < 16 && c == 0; k++) c = list[i - 1][k].CompareTo(list[i][k]);
                    if (c > 0) n++;
                }
                return n;
            };
            Console.WriteLine("{0}: exported {1}, order breaks by raw id bytes {2}, by Guid compare {3}", entry.Filename, ids.Count, breaks(ids.Select(g => g.ToByteArray()).ToList()),
                Enumerable.Range(1, Math.Max(0, ids.Count - 1)).Count(i => ids[i - 1].CompareTo(ids[i]) > 0));
            for (int i = 1; i < Math.Min(ids.Count, 400); i++) { }
            int first = 0;
            for (int i = 0; i < Math.Min(ids.Count, 30); i++) Console.WriteLine("   {0} {1}", BitConverter.ToString(ids[i].ToByteArray(), 0, 6), kinds[i]);
        }
    }
}
}
