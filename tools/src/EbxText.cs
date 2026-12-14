// Read-only search in the raw EBX files of BF1: setting names, type names and field names are plain text in them (Frosty 1.0.6.3).
// Usage: EbxText.exe <frostyEditorDir> <gameDir> <textRegex> [assetNameRegex]
// Prints: <asset> [type] <- matching strings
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

namespace EbxText {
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

    internal static void Run(string[] args) {
        Load(args[1]);
        Regex text = new Regex(args[2]), name = new Regex(args.Length > 3 ? args[3] : ".", RegexOptions.IgnoreCase);
        int seen = 0, hits = 0, bad = 0;
        foreach (EbxAssetEntry e in App.AssetManager.EnumerateEbx().OrderBy(x => x.Name)) {
            if (!name.IsMatch(e.Name)) continue;
            seen++;
            byte[] data;
            try {
                using (Stream s = App.AssetManager.GetEbxStream(e))
                using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); data = m.ToArray(); }
            }
            catch (Exception) { bad++; continue; }
            SortedSet<string> found = new SortedSet<string>();
            int start = 0;
            for (int i = 0; i <= data.Length; i++) {
                if (i < data.Length && data[i] >= 32 && data[i] < 127) continue;
                if (i - start >= 4) { string s = Encoding.ASCII.GetString(data, start, i - start); if (text.IsMatch(s)) found.Add(s); }
                start = i + 1;
            }
            if (found.Count == 0) continue;
            hits++;
            Console.WriteLine("{0} [{1}] <- {2}", e.Name, e.Type, string.Join(" | ", found.ToArray()));
        }
        Console.WriteLine("searched {0}, hits {1}, unreadable {2}", seen, hits, bad);
    }
}
}