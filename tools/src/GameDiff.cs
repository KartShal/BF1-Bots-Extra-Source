// Read-only: what a game update changed, and which mods it touches.
// Usage: GameDiff.exe <frostyEditorDir> sums <gameDir> <out.tsv>
//          every EBX, RES and chunk of the game: type, name, SHA-1, number of bundles
//        GameDiff.exe <frostyEditorDir> mods <old.tsv> <new.tsv> <modsDir>
//          for every .fbmod: its resources whose original is another one in the new game
// Frosty keeps its file list in Caches\ of the current folder: run "sums" for two games from two folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.Managers;

namespace GameDiff {
internal static class Program {
    static string frosty;

    [STAThread]
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Console.OutputEncoding = new UTF8Encoding(false);
        try {
            if (args[1] == "sums") Tool.Sums(args[2], args[3]);
            else if (args[1] == "mods") Tool.Mods(args[2], args[3], args[4]);
            else throw new ArgumentException("unknown mode " + args[1]);
            return 0;
        }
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
    static void Profile() {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
    }

    static void Load(string game) {
        Profile();
        ILogger logger = App.Logger;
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

    internal static void Sums(string game, string output) {
        Load(game);
        Console.WriteLine("game head: {0}", App.FileSystem.Head);
        var lines = new List<string>();
        foreach (EbxAssetEntry e in App.AssetManager.EnumerateEbx()) lines.Add(Line("Ebx", e.Name, e));
        int ebx = lines.Count;
        foreach (ResAssetEntry e in App.AssetManager.EnumerateRes()) lines.Add(Line("Res", e.Name, e));
        int res = lines.Count - ebx;
        foreach (ChunkAssetEntry e in App.AssetManager.EnumerateChunks()) lines.Add(Line("Chunk", e.Id.ToString(), e));
        File.WriteAllLines(output, lines.OrderBy(l => l, StringComparer.Ordinal).ToArray());
        Console.WriteLine("ebx {0}, res {1}, chunks {2}", ebx, res, lines.Count - ebx - res);
    }

    static string Line(string type, string name, AssetEntry e) {
        return type + "\t" + name.ToLowerInvariant() + "\t" + e.Sha1 + "\t" + e.Bundles.Count;
    }

    static Dictionary<string, string[]> Read(string path) {
        var all = new Dictionary<string, string[]>();
        foreach (string line in File.ReadAllLines(path)) {
            string[] p = line.Split('\t');
            all[p[0] + "\t" + p[1]] = p;
        }
        return all;
    }

    internal static void Mods(string oldPath, string newPath, string dir) {
        Profile();
        Dictionary<string, string[]> before = Read(oldPath), after = Read(newPath);
        foreach (string type in new[] { "Ebx", "Res", "Chunk" }) {
            string head = type + "\t";
            Console.WriteLine("{0}: same {1}, changed {2}, gone {3}, new {4}", type,
                before.Count(p => p.Key.StartsWith(head) && after.ContainsKey(p.Key) && after[p.Key][2] == p.Value[2]),
                before.Count(p => p.Key.StartsWith(head) && after.ContainsKey(p.Key) && after[p.Key][2] != p.Value[2]),
                before.Count(p => p.Key.StartsWith(head) && !after.ContainsKey(p.Key)),
                after.Count(p => p.Key.StartsWith(head) && !before.ContainsKey(p.Key)));
        }
        foreach (string file in Directory.GetFiles(dir, "*.fbmod").OrderBy(f => f)) {
            FrostyMod mod = new FrostyMod(file);
            int same = 0, added = 0;
            var notes = new List<string>();
            foreach (BaseModResource r in mod.Resources) {
                string type = r.Type.ToString();
                if (type != "Ebx" && type != "Res" && type != "Chunk") continue;
                string key = type + "\t" + r.Name.ToLowerInvariant();
                string[] a, b;
                bool inOld = before.TryGetValue(key, out a), inNew = after.TryGetValue(key, out b);
                if (!inOld && !inNew) added++;
                else if (!inNew) notes.Add("GONE    " + type + " " + r.Name);
                else if (!inOld) notes.Add("NEW     " + type + " " + r.Name);
                else if (a[2] != b[2]) notes.Add("CHANGED " + type + " " + r.Name);
                else if (a[3] != b[3]) notes.Add("bundles " + type + " " + r.Name + " " + a[3] + " -> " + b[3]);
                else same++;
            }
            Console.WriteLine("{0}: same {1}, added by the mod {2}, touched {3}", Path.GetFileName(file), same, added, notes.Count);
            foreach (string note in notes) Console.WriteLine("    " + note);
        }
    }
}
}
