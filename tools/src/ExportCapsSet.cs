// Builds a mod that multiplies the team-wide tank and plane limits of the Conquest levels. Only digits inside the
// ORIGINAL bytes of each level file are changed (no re-serialization by Frosty). Game files are only read.
// Usage: ExportCaps.exe <frostyEditorDir> <gameDir> <outputDir> <factor 2|3> <caps.tsv>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace ExportCapsSet {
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

internal sealed class Level {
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

    static object Get(object o, string name) { return o.GetType().GetProperty(name).GetValue(o, null); }

    static EbxAsset Parse(byte[] data) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem))
            return reader.ReadAsset<EbxAsset>();
    }

    // Interface values of the level, by field id.
    static Dictionary<int, string> Values(EbxAsset asset) {
        object face = ((PointerRef)Get(asset.RootObject, "Interface")).Internal;
        return ((IEnumerable)Get(face, "Fields")).Cast<object>().ToDictionary(f => (int)Get(f, "Id"), f => Get(f, "Value").ToString());
    }

    // Writes a marker over one digit and returns the ids of the interface values that changed with it.
    static List<int> Probe(byte[] original, int at, Dictionary<int, string> before) {
        byte[] test = (byte[])original.Clone();
        test[at] = (byte)'Q';
        try {
            Dictionary<int, string> after = Values(Parse(test));
            return before.Keys.Where(k => after[k] != before[k]).ToList();
        }
        catch (Exception) { return new List<int>(); }
    }

    // Paired spawners: while one holds a vehicle (or is on) its partner is switched off, so a pair is one slot.
    static readonly int[] PairOutputs = { 154856772, -1904222386, -1904222387 };
    static readonly int[] PairInputs = { -562945526, -562945527 };
    static readonly int EnabledPort = Hash("Enabled");
    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }

    static readonly Dictionary<Guid, Dictionary<Guid, object>> cache = new Dictionary<Guid, Dictionary<Guid, object>>();

    static object Resolve(PointerRef p) {
        if (p.Type == PointerRefType.Internal) return p.Internal;
        if (p.Type != PointerRefType.External) return null;
        Dictionary<Guid, object> map;
        if (!cache.TryGetValue(p.External.FileGuid, out map)) {
            map = new Dictionary<Guid, object>();
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            if (entry != null)
                foreach (object o in App.AssetManager.GetEbx(entry).Objects) {
                    object id = Get(o, "__InstanceGuid");
                    if ((bool)Get(id, "IsExported")) map[(Guid)Get(id, "ExportedGuid")] = o;
                }
            cache[p.External.FileGuid] = map;
        }
        object found;
        return map.TryGetValue(p.External.ClassGuid, out found) ? found : null;
    }

    // Tank or plane spawner prefab behind a reference, or null.
    static string Spawner(PointerRef p) {
        object o = Resolve(p);
        PropertyInfo b = o == null ? null : o.GetType().GetProperty("Blueprint");
        if (b == null || b.PropertyType != typeof(PointerRef)) return null;
        PointerRef r = (PointerRef)b.GetValue(o, null);
        if (r.Type != PointerRefType.External) return null;
        EbxAssetEntry e = App.AssetManager.GetEbxEntry(r.External.FileGuid);
        return e != null && Regex.IsMatch(e.Filename, "^SpawnerPrefab_(Tanker|Pilot|Cavalryman)") ? e.Filename : null;
    }

    static string Key(PointerRef p) { return p.Type == PointerRefType.External ? p.External.ClassGuid.ToString() : null; }

    static List<object> Connections(EbxAsset asset) { return ((IEnumerable)Get(asset.RootObject, "PropertyConnections")).Cast<object>().ToList(); }

    static List<int> PairLinks(EbxAsset asset, Dictionary<string, int> kinds) {
        List<object> all = Connections(asset);
        var switches = new HashSet<string>(all.Where(c => (int)Get(c, "TargetFieldId") == EnabledPort && Spawner((PointerRef)Get(c, "Target")) != null)
            .Select(c => Key((PointerRef)Get(c, "Source"))).Where(k => k != null));
        var links = new List<int>();
        for (int i = 0; i < all.Count; i++) {
            if (!PairOutputs.Contains((int)Get(all[i], "SourceFieldId"))) continue;
            string from = Spawner((PointerRef)Get(all[i], "Source"));
            if (from == null) continue;
            PointerRef target = (PointerRef)Get(all[i], "Target");
            bool partner = PairInputs.Contains((int)Get(all[i], "TargetFieldId")) && Spawner(target) != null;
            bool gate = Key(target) != null && switches.Contains(Key(target));
            if (!partner && !gate) continue;
            links.Add(i);
            string kind = from.Contains("Pilot") ? "plane" : from.Contains("Caval") ? "cavalry" : "tank";
            int n; kinds.TryGetValue(kind, out n); kinds[kind] = n + 1;
        }
        return links;
    }

    // Points each pair link at an input that does not exist, so the partner is never told to switch off.
    static void Unpair(string name, byte[] original, byte[] patched, HashSet<int> written, List<int> links) {
        List<object> all = Connections(Parse(original));
        foreach (var group in links.GroupBy(i => (int)Get(all[i], "SourceFieldId") + "|" + (int)Get(all[i], "TargetFieldId"))) {
            object sample = all[group.First()];
            byte[] needle = BitConverter.GetBytes((int)Get(sample, "SourceFieldId")).Concat(BitConverter.GetBytes((int)Get(sample, "TargetFieldId"))).ToArray();
            int dummy = (int)Get(sample, "TargetFieldId") ^ 0x55555555;
            var left = new HashSet<int>(group);
            for (int p = 0; p + needle.Length <= original.Length && left.Count > 0; p += 4) {
                int i = 0;
                while (i < needle.Length && original[p + i] == needle[i]) i++;
                if (i < needle.Length) continue;
                byte[] test = (byte[])original.Clone();
                BitConverter.GetBytes(dummy).CopyTo(test, p + 4);
                List<object> after = Connections(Parse(test));
                var hit = Enumerable.Range(0, after.Count).Where(k => (int)Get(after[k], "TargetFieldId") != (int)Get(all[k], "TargetFieldId")).ToList();
                if (hit.Count != 1 || !left.Remove(hit[0])) continue;
                BitConverter.GetBytes(dummy).CopyTo(patched, p + 4);
                for (int b = 0; b < 4; b++) written.Add(p + 4 + b);
            }
            Need(left.Count == 0, name + ": could not locate " + left.Count + " pair links");
        }
    }

    static bool keepPairs;   // leave the game's own base/flag switching of the stands as it is

    static Level Patch(EbxAssetEntry entry, HashSet<int> targets, Dictionary<int, int> limits, List<string> report) {
        byte[] original;
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        Dictionary<int, string> before = Values(Parse(original));
        byte[] patched = (byte[])original.Clone();
        var expected = new Dictionary<int, string>(before);
        var changes = new List<string>();
        var written = new HashSet<int>();

        var wanted = targets.Where(id => before.ContainsKey(id) && Regex.IsMatch(before[id], "^Int32 [1-8]$")).ToList();
        foreach (var group in wanted.GroupBy(id => before[id])) {
            string value = group.Key;
            int now = value[value.Length - 1] - '0';
            Need(group.Select(id => limits[id]).Distinct().Count() == 1, "one text, different limits");
            int then = limits[group.First()];
            Need(then >= 1 && then <= 9, "a limit must be 1 to 9");
            byte[] needle = Encoding.ASCII.GetBytes(value + "\0");
            var left = new HashSet<int>(group);
            for (int p = 0; p + needle.Length <= original.Length; p++) {
                int i = 0;
                while (i < needle.Length && original[p + i] == needle[i]) i++;
                if (i < needle.Length) continue;
                int at = p + needle.Length - 2;
                List<int> hit = Probe(original, at, before);
                if (!hit.Any(left.Contains)) continue;
                // One stored text can serve several fields: all of them must be tank or plane limits.
                Need(hit.All(wanted.Contains) && hit.All(id => limits[id] == then), string.Format("{0}: the text '{1}' is shared with a value that is not a vehicle limit", entry.Name, value));
                patched[at] = (byte)('0' + then);
                written.Add(at);
                foreach (int id in hit) { expected[id] = "Int32 " + then; left.Remove(id); changes.Add(now + "->" + then); }
            }
            Need(left.Count == 0, entry.Name + ": could not locate " + value);
        }
        Dictionary<string, int> kinds = new Dictionary<string, int>();
        List<int> links = keepPairs ? new List<int>() : PairLinks(Parse(original), kinds);
        Unpair(entry.Name, original, patched, written, links);
        if (written.Count == 0) return null;
        foreach (var kind in kinds) changes.Add(kind.Value + " " + kind.Key + " pair links cut");

        EbxAsset result = Parse(patched);
        List<object> was = Connections(Parse(original)), now2 = Connections(result);
        for (int i = 0; i < was.Count; i++)
            Need(((int)Get(was[i], "TargetFieldId") != (int)Get(now2[i], "TargetFieldId")) == links.Contains(i)
                && (int)Get(was[i], "SourceFieldId") == (int)Get(now2[i], "SourceFieldId"), entry.Name + ": wrong connection changed");
        Dictionary<int, string> after = Values(result);
        Need(after.Count == expected.Count && expected.All(p => after[p.Key] == p.Value), entry.Name + ": values after patching are wrong");
        Need(Enumerable.Range(0, original.Length).All(i => original[i] == patched[i] || written.Contains(i)), entry.Name + ": unexpected byte change");
        report.Add(string.Format("  {0}: {1}", entry.Name, string.Join(", ", changes.ToArray())));
        return new Level { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid };
    }

    static int IndexOf(byte[] data, byte[] needle) {
        for (int p = 0; p + needle.Length <= data.Length; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) return p;
        }
        return -1;
    }

    // Frosty's writer re-serialized every file. Put the patched original bytes in their place.
    static void Replace(string path, List<Level> levels) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == levels.Count, "mod data table holds " + count + " entries");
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
            Guid file = Parse(plain).FileGuid;
            Level level = levels.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(level.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray());
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + level.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)level.Patched.Length).CopyTo(header, at + 20);
            blobs.Add(blob);
        }
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) { w.Write(offset); w.Write((long)blob.Length); offset += blob.Length; }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        // Usage: ExportCapsSet.exe <frostyEditorDir> <gameDir> <outputDir> <levelAsset> <fieldId=limit,...>
        keepPairs = args.Length > 5 && args[5] == "keeppairs";
        var limits = args[4].Split(',').Select(x => x.Split('=')).ToDictionary(x => int.Parse(x[0]), x => int.Parse(x[1]));
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Caps-Sinai.fbmod");

        var levels = new List<Level>();
        var report = new List<string>();
        var problems = new List<string>();
        var targets = new Dictionary<string, HashSet<int>> { { args[3], new HashSet<int>(limits.Keys) } };
        EbxAssetEntry entry = am.GetEbxEntry(args[3]);
        Need(entry != null, "level not found");
        try { Level level = Patch(entry, targets[args[3]], limits, report); if (level != null) levels.Add(level); }
        catch (InvalidDataException e) { problems.Add(e.Message); }
        Console.WriteLine("conquest levels with limits: {0}, patched: {1}, problems: {2}", targets.Count, levels.Count, problems.Count);
        foreach (string line in report) Console.WriteLine(line);
        foreach (string problem in problems) Console.WriteLine("  problem: " + problem);
        Need(problems.Count == 0, "some levels could not be patched exactly");

        foreach (Level l in levels) am.ModifyEbx(l.Entry.Name, l.Asset);
        ModSettings settings = new ModSettings { Title = "BF1 Sinai Vehicle Limits", Author = "local", Category = "Gameplay",
            Version = "2.0", Description = "Sinai Conquest: exact tank and plane limits per team; paired spawn points work independently." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, levels);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == levels.Count, "mod holds unexpected resources: " + files.Count);
        foreach (Level l in levels) {
            var file = files.Single(r => String.Equals(r.Name, l.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob)))
                Need(cas.Read().SequenceEqual(l.Patched), "stored bytes differ for " + l.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == l.Patched.Length, "resource record is wrong for " + l.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} levels, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
