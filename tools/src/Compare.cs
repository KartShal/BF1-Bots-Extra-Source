// Read-only: compares every EBX in an .fbmod with the game's original, value by value.
// Usage: Compare.exe <frostyEditorDir> <gameDir> <mod.fbmod>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace Compare {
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
    static Dictionary<object, string> left, right;
    static List<string> differences;

    sealed class Same : IEqualityComparer<object> {
        public new bool Equals(object a, object b) { return Object.ReferenceEquals(a, b); }
        public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
    }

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

    // Names an object by its exported id, or by its position among objects of the same type.
    static Dictionary<object, string> Keys(EbxAsset asset) {
        var keys = new Dictionary<object, string>(new Same());
        var seen = new Dictionary<string, int>();
        foreach (object o in asset.Objects) {
            string type = o.GetType().Name;
            PropertyInfo p = o.GetType().GetProperty("__InstanceGuid");
            string id = p == null ? "" : p.GetValue(o, null).ToString();
            int n; seen.TryGetValue(type, out n); seen[type] = n + 1;
            keys[o] = type + (id.Length == 0 || id.StartsWith("00000000-") ? "#" + n : "#" + id);
        }
        return keys;
    }

    static void Diff(string path, string a, string b) { differences.Add(path + ": " + a + " -> " + b); }

    static Dictionary<object, object> pairs, reverse;
    static Queue<object> queue;

    // Objects are matched by following the same references from the root in both files.
    static void Pair(object a, object b, string path) {
        object known;
        if (pairs.TryGetValue(a, out known)) { if (!Object.ReferenceEquals(known, b)) Diff(path, "reference", "points to another object"); return; }
        if (reverse.ContainsKey(b)) { Diff(path, "own object", "shares another object"); return; }
        pairs[a] = b; reverse[b] = a; queue.Enqueue(a);
    }

    static void Drain() {
        while (queue.Count > 0) {
            object a = queue.Dequeue(), b = pairs[a];
            if (a.GetType() != b.GetType()) { Diff(a.GetType().Name, a.GetType().Name, b.GetType().Name); continue; }
            foreach (PropertyInfo p in a.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
                if (p.GetIndexParameters().Length > 0 || p.Name == "__Id") continue;
                Walk(p.GetValue(a, null), p.GetValue(b, null), a.GetType().Name + "." + p.Name, 1);
            }
        }
    }

    static void Walk(object a, object b, string path, int depth) {
        if (a == null || b == null) { if (a != null || b != null) Diff(path, a == null ? "null" : "value", b == null ? "null" : "value"); return; }
        Type t = a.GetType();
        if (t != b.GetType()) { Diff(path, t.Name, b.GetType().Name); return; }
        if (a is PointerRef) {
            PointerRef x = (PointerRef)a, y = (PointerRef)b;
            if (x.Type != y.Type) { Diff(path, x.Type.ToString(), y.Type.ToString()); return; }
            if (x.Type == PointerRefType.External && (x.External.FileGuid != y.External.FileGuid || x.External.ClassGuid != y.External.ClassGuid))
                Diff(path, "external " + x.External.ClassGuid, "external " + y.External.ClassGuid);
            if (x.Type == PointerRefType.Internal) Pair(x.Internal, y.Internal, path);
            return;
        }
        // Instance ids: only exported ones are an identity; the others are renumbered on every write.
        if (t.Name == "AssetClassGuid") {
            bool exported = (bool)t.GetProperty("IsExported").GetValue(a, null);
            if (exported != (bool)t.GetProperty("IsExported").GetValue(b, null)) Diff(path, "exported=" + exported, "exported=" + !exported);
            else if (exported && !t.GetProperty("ExportedGuid").GetValue(a, null).Equals(t.GetProperty("ExportedGuid").GetValue(b, null))) Diff(path, a.ToString(), b.ToString());
            return;
        }
        if (t.IsPrimitive || t.IsEnum || a is string || a is decimal || t.Name == "Guid" || t.Name == "CString" || t.Name == "ResourceRef" || t.Name == "FileRef" || t.Name == "TypeRef" || t.Name == "AssetClassGuid") {
            if (!a.Equals(b) && a.ToString() != b.ToString()) Diff(path, a.ToString(), b.ToString());
            return;
        }
        if (a is IList) {
            IList x = (IList)a, y = (IList)b;
            if (x.Count != y.Count) { Diff(path, x.Count + " items", y.Count + " items"); return; }
            for (int i = 0; i < x.Count; i++) Walk(x[i], y[i], path + "[" + i + "]", depth + 1);
            return;
        }
        if (depth > 12) return;
        foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
            if (p.GetIndexParameters().Length > 0 || p.Name == "__Id") continue;
            Walk(p.GetValue(a, null), p.GetValue(b, null), path + "." + p.Name, depth + 1);
        }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        FrostyMod mod = new FrostyMod(args[2]);
        var files = mod.Resources.Where(r => r.Type == ModResourceType.Ebx).ToList();
        var totals = new Dictionary<string, int>();
        var examples = new Dictionary<string, string>();
        int unchangedOutside = 0;
        foreach (var file in files) {
            EbxAssetEntry entry = am.GetEbxEntry(file.Name);
            EbxAsset before = am.GetEbx(entry), after;
            using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file))))
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(cas.Read()), App.FileSystem))
                after = reader.ReadAsset<EbxAsset>();
            differences = new List<string>();
            pairs = new Dictionary<object, object>(new Same());
            reverse = new Dictionary<object, object>(new Same());
            queue = new Queue<object>();
            if (before.FileGuid != after.FileGuid) Diff("FileGuid", before.FileGuid.ToString(), after.FileGuid.ToString());
            if (before.Objects.Count() != after.Objects.Count()) Diff("objects", before.Objects.Count().ToString(), after.Objects.Count().ToString());
            Pair(before.RootObject, after.RootObject, "root");
            Drain();
            if (pairs.Count != before.Objects.Count()) Diff("unreached objects", (before.Objects.Count() - pairs.Count).ToString(), "not compared");
            var unexpected = differences.Where(d => !Regex.IsMatch(d.Split(':')[0], @"\.NumberOfMagazines$")).ToList();
            if (unexpected.Count == 0) unchangedOutside++;
            foreach (string d in differences) {
                string key = Regex.Replace(d.Split(':')[0], @"\[\d+\]", "[]");
                int n; totals.TryGetValue(key, out n); totals[key] = n + 1;
                if (!examples.ContainsKey(key)) examples[key] = entry.Filename + " " + d.Substring(d.IndexOf(':') + 2);
            }
        }
        Console.WriteLine("files: {0}, with nothing changed besides magazine counts: {1}", files.Count, unchangedOutside);
        foreach (var pair in totals.OrderByDescending(p => p.Value).Take(40))
            Console.WriteLine("  {0,5}  {1}   e.g. {2}", pair.Value, pair.Key, examples[pair.Key]);
    }
}
}
