// Changes chosen float values of any EBX files inside their ORIGINAL bytes and writes one .fbmod.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace ExportValues {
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

internal sealed class Weapon {
    public EbxAssetEntry Entry;
    public byte[] Patched;
    public EbxAsset Asset;
    public Guid File;
}

internal static class Tool {
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }

    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        Need(ProfilesLibrary.Initialize("bf1"), "BF1 profile did not load");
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

    static EbxAsset Parse(byte[] data, out IList classes, out IList fields) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            EbxAsset asset = reader.ReadAsset<EbxAsset>();
            classes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            fields = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            return asset;
        }
    }

    static int IndexOf(byte[] data, byte[] needle, int limit) {
        for (int p = 0; p + needle.Length <= limit; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) return p;
        }
        return -1;
    }

    // Frosty's writer re-serialized every file. Put the patched original bytes in their place.
    static void Replace(string path, List<Weapon> weapons) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == weapons.Count, "mod data table holds " + count + " entries");
        int start = table + 16 * count;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        var blobs = new List<byte[]>();
        for (int i = 0; i < count; i++) {
            int offset = (int)BitConverter.ToInt64(mod, table + 16 * i), size = (int)BitConverter.ToInt64(mod, table + 16 * i + 8);
            byte[] old = new byte[size];
            Array.Copy(mod, start + offset, old, 0, size);
            byte[] plain;
            using (CasReader cas = new CasReader(new MemoryStream(old))) plain = cas.Read();
            IList a, b;
            Guid file = Parse(plain, out a, out b).FileGuid;
            Weapon weapon = weapons.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(weapon.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray(), header.Length);
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + weapon.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)weapon.Patched.Length).CopyTo(header, at + 20);
            blobs.Add(blob);
        }
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) { w.Write(offset); w.Write((long)blob.Length); offset += blob.Length; }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
    }


    // Every float of a file by its path, e.g. "GunSwayData#1.Stand.Zoom.BaseValue.MinAngle". Links are not followed.
    static Dictionary<string, object> Floats(EbxAsset asset) {
        var found = new Dictionary<string, object>();
        int index = 0;
        foreach (object o in asset.Objects) Walk(o, o.GetType().Name + "#" + index++, found, 0);
        return found;
    }

    static void Walk(object o, string path, Dictionary<string, object> found, int depth) {
        if (o == null || depth > 12) return;
        Type t = o.GetType();
        if (o is float || o is int || o is uint || o is bool || t.IsEnum) { found[path] = o; return; }
        if (t.IsPrimitive || t.IsEnum || o is string || o is PointerRef || o is Guid || t.Name == "CString" || t.Name == "ResourceRef") return;
        IList list = o as IList;
        if (list != null) {
            for (int i = 0; i < list.Count; i++) Walk(list[i], path + "[" + i + "]", found, depth + 1);
            return;
        }
        foreach (PropertyInfo p in t.GetProperties()) {
            if (p.Name.StartsWith("__") || p.GetIndexParameters().Length > 0) continue;
            Walk(p.GetValue(o, null), path + "." + p.Name, found, depth + 1);
        }
    }

    // Writes a marker at every aligned place and notes which single value answered: path -> byte offset.
    static Dictionary<string, int> Offsets(byte[] original, Dictionary<string, object> values, HashSet<string> wanted) {
        const float Marker = 123456.75f;
        const int IntMarker = 987654321;
        Func<object, bool> intLike = v => v is int || v is uint || v is Enum;
        bool ints = wanted.Any(k => intLike(values[k])), floats = wanted.Any(k => values[k] is float);
        var patterns = new HashSet<int>(wanted.Where(k => !(values[k] is bool)).Select(k => values[k] is float ? BitConverter.ToInt32(BitConverter.GetBytes((float)values[k]), 0) : unchecked((int)Convert.ToInt64(values[k]))));
        var found = new Dictionary<string, int>();
        // A flag is one byte: flip each byte that holds its value and see which single flag answered.
        var flags = new HashSet<string>(wanted.Where(k => values[k] is bool));
        for (int at = BitConverter.ToInt32(original, 4); flags.Count > 0 && at < original.Length; at++) {
            if (original[at] > 1) continue;
            byte[] test = (byte[])original.Clone();
            test[at] = (byte)(original[at] == 0 ? 1 : 0);
            List<string> hits;
            try {
                IList a, b;
                hits = Floats(Parse(test, out a, out b)).Where(x => x.Value is bool && values.ContainsKey(x.Key) && !x.Value.Equals(values[x.Key])).Select(x => x.Key).ToList();
            }
            catch (Exception) { continue; }
            if (hits.Count != 1 || !flags.Contains(hits[0])) continue;
            found[hits[0]] = at;
            flags.Remove(hits[0]);
        }
        for (int at = BitConverter.ToInt32(original, 4); at + 4 <= original.Length && found.Count < wanted.Count; at += 4) {
            int raw = BitConverter.ToInt32(original, at);
            if (!patterns.Contains(raw)) continue;          // only places that hold one of the wanted current values
            foreach (bool asInt in new[] { false, true }) {
                if (asInt ? !ints : !floats) continue;
                byte[] test = (byte[])original.Clone();
                if (asInt) BitConverter.GetBytes(IntMarker).CopyTo(test, at); else BitConverter.GetBytes(Marker).CopyTo(test, at);
                List<string> hits;
                try {
                    IList a, b;
                    hits = Floats(Parse(test, out a, out b)).Where(x => asInt ? (intLike(x.Value) && Convert.ToInt64(x.Value) == IntMarker) : (x.Value is float && (float)x.Value == Marker)).Select(x => x.Key).ToList();
                }
                catch (Exception) { continue; }
                if (hits.Count != 1 || !wanted.Contains(hits[0])) continue;
                Need(!found.ContainsKey(hits[0]), "one value answers to two places: " + hits[0]);
                found[hits[0]] = at;
                break;
            }
        }
        return found;
    }

    sealed class Rule { public string Asset; public Regex Path; public string How; public double Number; public double? Only; }

    // Usage: ExportValues.exe <frostyEditorDir> <gameDir> <out.fbmod> <rules.txt> [base.fbmod]
    //   rules.txt lines: <asset> <regex on value path> <set|mul> <number> [only if the value is now this]   (tabs)
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.GetFullPath(args[2]);
        var rules = File.ReadAllLines(args[3]).Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).Select(l => l.Split('\t'))
            .Select(p => new Rule { Asset = p[0], Path = new Regex(p[1]), How = p[2], Number = double.Parse(p[3], CultureInfo.InvariantCulture), Only = p.Length > 4 && p[4].Trim().Length > 0 ? double.Parse(p[4], CultureInfo.InvariantCulture) : (double?)null }).ToList();
        var files = new List<Weapon>();
        FrostyMod source = args.Length > 4 ? new FrostyMod(Path.GetFullPath(args[4])) : null;
        foreach (var byAsset in rules.GroupBy(r => r.Asset)) {
            EbxAssetEntry entry = am.GetEbxEntry(byAsset.Key);
            Need(entry != null, "no such file: " + byAsset.Key);
            byte[] original;
            var held = source == null ? null : source.Resources.SingleOrDefault(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            if (held != null) {
                using (CasReader cas = new CasReader(new MemoryStream(source.GetResourceData(held)))) original = cas.Read();
                Console.WriteLine("{0}: starting from {1}", entry.Name.Split('/').Last(), Path.GetFileName(args[4]));
            } else {
                using (Stream s = am.GetEbxStream(entry))
                using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
            }
            IList a, b;
            Dictionary<string, object> before = Floats(Parse(original, out a, out b));
            var target = new Dictionary<string, object>();
            foreach (Rule rule in byAsset) {
                var matched = before.Keys.Where(k => rule.Path.IsMatch(k)).ToList();
                Need(matched.Count > 0, "rule matches nothing: " + rule.Path);
                foreach (string key in matched) {
                    Need(rule.How == "mul" || rule.How == "set", "unknown operation " + rule.How);
                    double now = Convert.ToDouble(before[key]);
                    double want = rule.How == "mul" ? now * (float)rule.Number : rule.Number;   // set: a double, so that big whole numbers (event ids) stay exact
                    if (rule.Only.HasValue && now != rule.Only.Value) continue;
                    object old = before[key];
                    object value = old is int ? (object)(int)Math.Round(want) : old is uint ? (object)(uint)Math.Round(want)
                        : old is bool ? (object)(want != 0) : old is Enum ? Enum.ToObject(old.GetType(), (int)Math.Round(want)) : (object)(float)want;
                    if (!value.Equals(before[key])) target[key] = value;
                }
            }
            Dictionary<string, int> places = Offsets(original, before, new HashSet<string>(target.Keys));
            Need(places.Count == target.Count, string.Format("{0}: found {1} of {2} values, e.g. missing {3}", entry.Name, places.Count, target.Count, target.Keys.FirstOrDefault(k => !places.ContainsKey(k))));

            byte[] patched = (byte[])original.Clone();
            foreach (var pair in target) {
                byte[] bytes = pair.Value is bool ? new[] { (byte)((bool)pair.Value ? 1 : 0) } : pair.Value is int ? BitConverter.GetBytes((int)pair.Value)
                    : pair.Value is uint ? BitConverter.GetBytes((uint)pair.Value) : pair.Value is Enum ? BitConverter.GetBytes(Convert.ToInt32(pair.Value)) : BitConverter.GetBytes((float)pair.Value);
                bytes.CopyTo(patched, places[pair.Key]);
            }
            EbxAsset result = Parse(patched, out a, out b);
            Dictionary<string, object> after = Floats(result);
            Need(after.Count == before.Count, "value count changed in " + entry.Name);
            object expected;
            foreach (var pair in before)
                Need(after[pair.Key].Equals(target.TryGetValue(pair.Key, out expected) ? expected : pair.Value), "wrong value of " + pair.Key);
            Console.WriteLine("{0}: {1} values changed", entry.Name.Split('/').Last(), target.Count);
            foreach (var group in target.GroupBy(x => Regex.Replace(x.Key, @"^.*\.", "")))
                Console.WriteLine("    {0} x{1}: {2} -> {3}", group.Key, group.Count(),
                    string.Join("/", group.Select(x => Convert.ToString(before[x.Key], CultureInfo.InvariantCulture)).Distinct().ToArray()),
                    string.Join("/", group.Select(x => Convert.ToString(x.Value, CultureInfo.InvariantCulture)).Distinct().ToArray()));
            files.Add(new Weapon { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid });
        }

        foreach (Weapon w in files) am.ModifyEbx(w.Entry.Name, w.Asset);
        ModSettings settings = new ModSettings { Title = Path.GetFileNameWithoutExtension(path), Author = "local", Category = "Gameplay", Version = "1.0",
            Description = "Chosen weapon values changed. Bots too." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, files);

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == files.Count, "mod holds unexpected resources: " + stored.Count);
        foreach (Weapon w in files) {
            var file = stored.Single(r => String.Equals(r.Name, w.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(w.Patched), "stored bytes differ for " + w.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == w.Patched.Length, "resource record is wrong for " + w.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, {2} bytes", Path.GetFileName(path), stored.Count, new FileInfo(path).Length);
    }
}
}
