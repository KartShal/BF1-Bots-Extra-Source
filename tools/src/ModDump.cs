// Read-only: prints the objects of chosen EBX files stored inside an .fbmod (not the game's copy).
// Usage: ModDump.exe <frostyEditorDir> <gameDir> <mod.fbmod> <assetNameRegex> [objectTypeRegex]
// External references to assets the mod adds are shown by the mod's own names; to the game's, by the game's.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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

namespace ModDump {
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
    static Dictionary<Guid, string> modNames = new Dictionary<Guid, string>();
    static List<object> all = new List<object>();

    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
        File.WriteAllText("scan-config.json", "{}");
        Config.Load("scan-config.json");
        App.FileSystem = new FileSystem(game);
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

    static Dictionary<string, List<Guid>> depsOf = new Dictionary<string, List<Guid>>();
    static EbxAsset Read(FrostyMod mod, BaseModResource file) {
        using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file))))
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(cas.Read()), App.FileSystem)) {
            EbxAsset a = reader.ReadAsset<EbxAsset>();
            depsOf[file.Name] = reader.Dependencies.ToList();
            return a;
        }
    }

    static string Short(object o) {
        int position = all.FindIndex(x => Object.ReferenceEquals(x, o));
        if (position >= 0) return o.GetType().Name + "@" + position;
        return o.GetType().Name;
    }

    static string Value(object v, int depth) {
        if (v == null) return "null";
        if (v is PointerRef) {
            PointerRef p = (PointerRef)v;
            if (p.Type == PointerRefType.Null) return null;
            if (p.Type == PointerRefType.Internal) return "->" + Short(p.Internal);
            string name;
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            if (e != null) name = e.Name; else if (!modNames.TryGetValue(p.External.FileGuid, out name)) name = p.External.FileGuid.ToString();
            return "=>" + name + "#" + p.External.ClassGuid.ToString().Substring(0, 8);
        }
        Type t = v.GetType();
        if (t.IsPrimitive || t.IsEnum || v is decimal) return Convert.ToString(v, CultureInfo.InvariantCulture);
        if (v is string || t.Name == "CString" || t.Name == "Guid") return v.ToString();
        if (t.Name == "ResourceRef" || t.Name == "FileRef" || t.Name == "TypeRef") return t.Name + ":" + v;
        if (v is IList) {
            IList list = (IList)v;
            if (list.Count == 0) return null;
            if (depth > 4) return "[" + list.Count + "]";
            return "[" + string.Join(" | ", list.Cast<object>().Take(40).Select(x => Value(x, depth + 1) ?? "-").ToArray()) + (list.Count > 40 ? " …" + list.Count : "") + "]";
        }
        if (depth > 4) return t.Name;
        return "{" + string.Join(" ", t.GetProperties().Where(p => !p.Name.StartsWith("__") && p.Name != "Flags" && p.GetIndexParameters().Length == 0)
            .Select(p => new { p.Name, Text = Value(p.GetValue(v, null), depth + 1) }).Where(p => p.Text != null).Select(p => p.Name + "=" + p.Text).ToArray()) + "}";
    }

    // For each MeshVariationDatabase in the mod: entries by where their mesh lives (game, or which mod folder).
    static void DbReport(List<BaseModResource> files, Dictionary<string, EbxAsset> cache, FrostyMod mod) {
        foreach (var f in files.Where(x => x.Name.EndsWith("meshvariationdb_win32")).OrderBy(x => x.Name)) {
            if (!cache.ContainsKey(f.Name)) continue;
            dynamic root = cache[f.Name].RootObject;
            var tally = new SortedDictionary<string, int>();
            foreach (dynamic e in root.Entries) {
                PointerRef p = e.Mesh; string where = "?";
                if (p.Type == PointerRefType.External) {
                    EbxAssetEntry g = App.AssetManager.GetEbxEntry(p.External.FileGuid);
                    string name; if (g != null) where = "game"; else if (modNames.TryGetValue(p.External.FileGuid, out name)) where = "mod:" + string.Join("/", name.Split('/').Take(4)); else where = "missing";
                }
                int n; tally.TryGetValue(where, out n); tally[where] = n + 1;
            }
            Console.WriteLine("{0}: {1} entries, game-has-it={2}", f.Name, ((IList)root.Entries).Count, App.AssetManager.GetEbxEntry(f.Name) != null);
            foreach (var t in tally) Console.WriteLine("    {0} x{1}", t.Key, t.Value);
        }
    }

    static byte[] WriteEbx(EbxAsset asset) {
        using (MemoryStream ms = new MemoryStream()) {
            EbxBaseWriter w = EbxBaseWriter.CreateWriter(ms, EbxWriteFlags.None, true);
            w.WriteAsset(asset);
            w.Flush();
            return ms.ToArray();
        }
    }

    // The two shared MeshVariationDatabases of the mod, rewritten without entries of meshes that are mod-only and not under <keepPrefix>.
    // Writes <outDir>/<n>.blob (stored form), <n>.sha1, <n>.size (plain length) and <n>.name. Prints whether an unchanged rewrite equals the original.
    static void DbOut(List<BaseModResource> files, FrostyMod mod, string keepPrefix, string outDir) {
        Directory.CreateDirectory(outDir);
        int n = 0;
        foreach (string name in new[] { "gameplay/weapons/bundling/weaponsbundlecommon/meshvariationdb_win32", "levels/frontend/soldierpresentationsublevel/meshvariationdb_win32" }) {
            var file = files.First(f => f.Name == name);
            byte[] plain; using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file)))) plain = cas.Read();
            EbxAsset asset; using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(plain), App.FileSystem)) asset = reader.ReadAsset<EbxAsset>();
            byte[] again = WriteEbx(asset);
            Console.WriteLine("{0}: rewrite unchanged equals original: {1} ({2} vs {3} bytes)", name, again.SequenceEqual(plain), again.Length, plain.Length);
            dynamic root = asset.RootObject;
            IList entries = root.Entries; int removed = 0;
            for (int i = entries.Count - 1; i >= 0; i--) {
                dynamic e = entries[i]; PointerRef p = e.Mesh; string owner;
                if (p.Type == PointerRefType.External && App.AssetManager.GetEbxEntry(p.External.FileGuid) == null && modNames.TryGetValue(p.External.FileGuid, out owner)
                    && !owner.StartsWith(keepPrefix, StringComparison.OrdinalIgnoreCase)) { entries.RemoveAt(i); removed++; }
            }
            byte[] output = WriteEbx(asset);
            byte[] blob = Utils.CompressFile(output);
            Console.WriteLine("  removed {0} entries, kept {1}; plain {2} bytes, stored {3}", removed, entries.Count, output.Length, blob.Length);
            File.WriteAllBytes(Path.Combine(outDir, n + ".blob"), blob);
            File.WriteAllText(Path.Combine(outDir, n + ".sha1"), BitConverter.ToString(Utils.GenerateSha1(blob).ToByteArray()).Replace("-", "").ToLowerInvariant());
            File.WriteAllText(Path.Combine(outDir, n + ".size"), output.Length.ToString());
            File.WriteAllText(Path.Combine(outDir, n + ".name"), name);
            n++;
        }
    }

    // Everything the mod holds that the assets matching <seedRegex> need: EBX by references between the mod's own files,
    // RES of the same names, chunks by their guid found in the decoded bytes. Lines: "E name", "R name", "C guid".
    static void Plan(FrostyMod mod, List<BaseModResource> files, string seedRegex) {
        Regex seed = new Regex(seedRegex, RegexOptions.IgnoreCase);
        var byName = files.ToDictionary(f => f.Name, f => f);
        var guidName = new Dictionary<Guid, string>(); foreach (var p in modNames) guidName[p.Key] = p.Value;
        var need = new HashSet<string>(); var queue = new Queue<string>();
        foreach (var f in files) if (seed.IsMatch(f.Name)) { need.Add(f.Name); queue.Enqueue(f.Name); }
        while (queue.Count > 0) {
            string n = queue.Dequeue(); List<Guid> deps;
            if (!depsOf.TryGetValue(n, out deps)) continue;
            foreach (Guid g in deps) { string m; if (guidName.TryGetValue(g, out m) && need.Add(m)) queue.Enqueue(m); }
        }
        var resources = mod.Resources.Where(r => r.Type == ModResourceType.Res).ToDictionary(r => r.Name, r => r);
        var chunks = mod.Resources.Where(r => r.Type == ModResourceType.Chunk).ToList();
        var patterns = chunks.Select(c => new { c.Name, Bytes = Guid.Parse(c.Name).ToByteArray() }).ToList();
        var chunkNeed = new SortedSet<string>();
        Action<string, byte[]> scan = (owner, data) => {
            foreach (var c in patterns) if (IndexOf(data, c.Bytes) >= 0 && chunkNeed.Add(c.Name)) Console.WriteLine("# chunk {0} used by {1}", c.Name, owner);
        };
        foreach (string n in need.OrderBy(x => x)) {
            Console.WriteLine("E " + n);
            using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(byName[n])))) scan(n, cas.Read());
            BaseModResource r;
            if (resources.TryGetValue(n, out r)) {
                Console.WriteLine("R " + n);
                using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(r)))) scan(n, cas.Read());
            }
        }
        foreach (string c in chunkNeed) Console.WriteLine("C " + c);
    }

    static int IndexOf(byte[] data, byte[] pattern) {
        for (int i = 0; i + pattern.Length <= data.Length; i++) {
            if (data[i] != pattern[0]) continue;
            int j = 1; while (j < pattern.Length && data[i + j] == pattern[j]) j++;
            if (j == pattern.Length) return i;
        }
        return -1;
    }

    // For every level antstate RES of the mod: game size, mod size, the appended part's size and a hash of it (are the appended blocks alike?),
    // and how many bytes differ in the part both share.
    static void Tails(FrostyMod mod) {
        foreach (var file in mod.Resources.Where(r => r.Type == ModResourceType.Res && r.Name.EndsWith("_win32_antstate") && r.Name.Contains("/levels/")).OrderBy(r => r.Name)) {
            ResAssetEntry entry = App.AssetManager.GetResEntry(file.Name);
            byte[] a; using (Stream s = App.AssetManager.GetRes(entry)) using (var ms = new MemoryStream()) { s.CopyTo(ms); a = ms.ToArray(); }
            byte[] b; using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file)))) b = cas.Read();
            int n = Math.Min(a.Length, b.Length); long diff = 0;
            for (int i = 0; i < n; i++) if (a[i] != b[i]) diff++;
            int tail = b.Length - a.Length;
            string hash = "-";
            if (tail > 0) using (var sha = System.Security.Cryptography.SHA1.Create()) hash = BitConverter.ToString(sha.ComputeHash(b, a.Length, tail)).Replace("-", "").Substring(0, 12);
            Console.WriteLine("{0}\tgame={1}\tmod={2}\ttail={3}\ttailsha={4}\tdiffInShared={5}", file.Name.Split('/').Last(), a.Length, b.Length, tail, hash, diff);
        }
    }

    // Writes the part of a mod RES that lies beyond the game's length, and the first 600 bytes of the mod's RES, for comparing maps.
    static void TailSave(FrostyMod mod, string name, string outFile) {
        var file = mod.Resources.First(r => r.Type == ModResourceType.Res && r.Name == name);
        ResAssetEntry entry = App.AssetManager.GetResEntry(name);
        long gameLength; using (Stream s = App.AssetManager.GetRes(entry)) gameLength = s.Length;
        byte[] b; using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file)))) b = cas.Read();
        using (var o = File.Create(outFile)) o.Write(b, (int)gameLength, b.Length - (int)gameLength);
        Console.WriteLine("saved {0} bytes from offset {1}", b.Length - gameLength, gameLength);
    }

    // Writes every mod RES matching the regex as <dir>/<short name>.mod and the game's copy as .game (plain bytes), for comparing outside.
    static void ResOut(FrostyMod mod, string regex, string dir) {
        Directory.CreateDirectory(dir);
        Regex wanted = new Regex(regex, RegexOptions.IgnoreCase);
        foreach (var file in mod.Resources.Where(r => r.Type == ModResourceType.Res && wanted.IsMatch(r.Name)).OrderBy(r => r.Name)) {
            string path = Path.Combine(dir, file.Name.Split('/').Last());
            byte[] stored = mod.GetResourceData(file); byte[] b; long g = -1, gameStored = -1;
            using (CasReader cas = new CasReader(new MemoryStream(stored))) b = cas.Read();
            File.WriteAllBytes(path + ".mod", b);
            ResAssetEntry entry = App.AssetManager.GetResEntry(file.Name);
            if (entry != null) { using (Stream s = App.AssetManager.GetRes(entry)) using (var o = File.Create(path + ".game")) { s.CopyTo(o); g = s.Length; } gameStored = entry.Size; }
            Console.WriteLine("{0}\tmod={1} stored={2} method={3}\tgame={4} stored={5}\tmeta={6}", file.Name, b.Length, stored.Length, BitConverter.ToString(stored, 4, 4), g, gameStored,
                entry == null || entry.ResMeta == null ? "-" : BitConverter.ToString(entry.ResMeta));
        }
    }

    // Compares one RES of the mod with the game's: size, first/last differing byte, share of differing bytes.
    static void ResDiff(FrostyMod mod, string name) {
        var file = mod.Resources.First(r => r.Type == ModResourceType.Res && r.Name == name);
        ResAssetEntry entry = App.AssetManager.GetResEntry(name);
        byte[] a; using (Stream s = App.AssetManager.GetRes(entry)) using (var ms = new MemoryStream()) { s.CopyTo(ms); a = ms.ToArray(); }
        byte[] b; using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file)))) b = cas.Read();
        Console.WriteLine("game {0} bytes, mod {1} bytes", a.Length, b.Length);
        long diff = 0, first = -1, last = -1; int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++) if (a[i] != b[i]) { diff++; if (first < 0) first = i; last = i; }
        Console.WriteLine("differing bytes in common part: {0}, first at {1}, last at {2}", diff, first, last);
        // Strings present only in the mod (ASCII runs of 5+): names of what was added.
        Func<byte[], HashSet<string>> runs = d => { var set = new HashSet<string>(); var sb = new StringBuilder();
            foreach (byte c in d) { if (c >= 32 && c < 127) sb.Append((char)c); else { if (sb.Length >= 5) set.Add(sb.ToString()); sb.Clear(); } } return set; };
        var ra = runs(a); var rb = runs(b);
        foreach (string x in rb.Where(x => !ra.Contains(x)).Take(120)) Console.WriteLine("  new: " + x);
        Console.WriteLine("strings only in game: " + ra.Count(x => !rb.Contains(x)));
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        FrostyMod mod = new FrostyMod(args[2]);
        if (args[3] == "@resout") { ResOut(mod, args[4], args[5]); return; }
        var files = mod.Resources.Where(r => r.Type == ModResourceType.Ebx).ToList();
        // File guid of every EBX the mod holds, so references between added files get names.
        var cache = new Dictionary<string, EbxAsset>();
        foreach (var f in files) {
            try { EbxAsset a = Read(mod, f); modNames[a.FileGuid] = f.Name; cache[f.Name] = a; } catch (Exception e) { Console.WriteLine("unreadable " + f.Name + ": " + e.GetType().Name); }
        }
        if (args[3] == "@res") { ResDiff(mod, args[4]); return; }
        if (args[3] == "@plan") { Plan(mod, files, args[4]); return; }
        if (args[3] == "@tailsave") { TailSave(mod, args[4], args[5]); return; }
        if (args[3] == "@tails") { Tails(mod); return; }
        if (args[3] == "@dbout") { DbOut(files, mod, args[4], args[5]); return; }
        if (args[3] == "@db") { DbReport(files, cache, mod); return; }
        Regex wanted = new Regex(args[3], RegexOptions.IgnoreCase);
        Regex types = new Regex(args.Length > 4 ? args[4] : ".", RegexOptions.IgnoreCase);
        foreach (var f in files.OrderBy(x => x.Name)) {
            if (!wanted.IsMatch(f.Name) || !cache.ContainsKey(f.Name)) continue;
            EbxAsset asset = cache[f.Name];
            all = asset.Objects.ToList();
            Console.WriteLine("=== {0}  root={1}  objects={2}  game-has-it={3}", f.Name, asset.RootObject.GetType().Name, all.Count, App.AssetManager.GetEbxEntry(f.Name) != null);
            foreach (object o in all) {
                if (!types.IsMatch(o.GetType().Name)) continue;
                StringBuilder line = new StringBuilder(Short(o));
                foreach (PropertyInfo p in o.GetType().GetProperties()) {
                    if (p.Name.StartsWith("__") || p.Name == "Flags" || p.GetIndexParameters().Length > 0) continue;
                    string text = Value(p.GetValue(o, null), 0);
                    if (text != null) line.Append(' ').Append(p.Name).Append('=').Append(text);
                }
                Console.WriteLine(line.ToString());
            }
        }
    }
}
}
