// Changes how much damage the elite classes take, inside the ORIGINAL bytes of every level's material grid.
// The armor of the elite classes is not health: it is a damage protection multiplier (below 1) between the
// elite character materials and the materials of bullets, melee and so on. This tool divides it by <factor>.
// Usage: ExportArmor.exe <frostyEditorDir> <gameDir> <outputDir> <modFileName> <factor>
//   factor 2 = elite classes take half of the damage they take now, 0.5 = twice as much (never above 1: no armor).
// Only relations that no other material uses are changed. Game files are only read.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace ExportArmor {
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

internal sealed class Same : IEqualityComparer<object> {
    public new bool Equals(object a, object b) { return Object.ReferenceEquals(a, b); }
    public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
}

internal sealed class Item {
    public EbxAssetEntry Entry;
    public byte[] Original, Patched;
    public EbxAsset Asset;
    public Guid File;
}

internal static class Tool {
    // Material ids of the character materials (the byte repeated in the packed id of CharacterMaterial).
    static readonly int[] EliteIds = { 0x75, 0x91, 0x89 };   // Sentry, Tank Hunter / Trench Raider / Infiltrator, Flamethrower
    const string Type = "MaterialRelationDamageData", Field = "DamageProtectionMultiplier";

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int Up(int value, int step) { return (value + step - 1) / step * step; }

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

    static object Get(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        Need(p != null, o.GetType().Name + " has no " + name);
        return p.GetValue(o, null);
    }

    // Where every object starts in the file, in the order the reader lists them.
    static List<int> Starts(byte[] file, IList classes, out List<int> classOf) {
        int stringsAt = BitConverter.ToInt32(file, 4), imports = BitConverter.ToInt32(file, 12);
        int groupCount = BitConverter.ToUInt16(file, 16), exportedGroups = BitConverter.ToUInt16(file, 18);
        int classCount = BitConverter.ToUInt16(file, 22), fieldCount = BitConverter.ToUInt16(file, 24), namesLength = BitConverter.ToUInt16(file, 26);
        int stringsLength = BitConverter.ToInt32(file, 28);
        int at = 64 + imports * 32 + namesLength + fieldCount * 16 + classCount * 16;
        var groups = new List<int[]>();
        for (int i = 0; i < groupCount; i++, at += 4) groups.Add(new[] { (int)BitConverter.ToUInt16(file, at), (int)BitConverter.ToUInt16(file, at + 2) });
        int dataStart = stringsAt + stringsLength;
        var starts = new List<int>();
        classOf = new List<int>();
        int pos = 0, group = 0;
        foreach (int[] g in groups) {
            dynamic type = classes[g[0]];
            int alignment = (int)type.Alignment, size = (int)type.Size;
            for (int i = 0; i < g[1]; i++) {
                pos = Up(dataStart + pos, alignment) - dataStart;
                starts.Add(dataStart + pos);
                classOf.Add(g[0]);
                if (group < exportedGroups) pos += 16;
                if (alignment != 4) pos += 8;
                pos += size - 8;
            }
            group++;
        }
        return starts;
    }

    // The offset of the float field inside an object of this type, counted from where the object starts.
    static int FieldOffset(IList classes, IList fields, string type, string field, out int classIndex) {
        for (int c = 0; c < classes.Count; c++) {
            dynamic cls = classes[c];
            if ((string)cls.Name != type) continue;
            for (int i = 0; i < (int)cls.FieldCount; i++) {
                dynamic f = fields[(int)cls.FieldIndex + i];
                if ((string)f.Name == field) { classIndex = c; return (int)f.DataOffset; }
            }
        }
        throw new InvalidDataException("no field " + type + "." + field);
    }

    sealed class Plan { public int Elites, Cells, Objects, Skipped; public Dictionary<int, float> Change = new Dictionary<int, float>(); }

    static Item Patch(EbxAssetEntry entry, float factor, out Plan plan) {
        byte[] original;
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        IList classes, fields;
        EbxAsset asset = Parse(original, out classes, out fields);
        dynamic root = asset.RootObject;
        List<object> objects = asset.Objects.ToList();
        var index = new Dictionary<object, int>(new Same());
        for (int i = 0; i < objects.Count; i++) index[objects[i]] = i;

        var map = ((IEnumerable)root.MaterialIndexMap).Cast<object>().Select(Convert.ToInt32).ToList();
        var elite = new HashSet<int>(EliteIds.Select(id => map[id]));
        plan = new Plan();
        if (elite.Count != EliteIds.Length || elite.Contains(0)) return null;   // single player levels have no elite materials

        // every cell of the interaction grid that holds a damage relation
        var users = new Dictionary<int, List<int[]>>();
        int row = 0;
        foreach (object r in (IEnumerable)root.InteractionGrid) {
            int col = 0;
            foreach (object cell in (IEnumerable)Get(r, "Items")) {
                foreach (object p in (IEnumerable)Get(cell, "PhysicsPropertyProperties")) {
                    object target = Get(p, "Internal");
                    if (target == null || target.GetType().Name != Type) continue;
                    int k = index[target];
                    List<int[]> list;
                    if (!users.TryGetValue(k, out list)) users[k] = list = new List<int[]>();
                    list.Add(new[] { row, col });
                }
                col++;
            }
            row++;
        }

        plan.Elites = elite.Count;
        foreach (var pair in users) {
            float old = Convert.ToSingle(Get(objects[pair.Key], Field));
            if (!(old > 0f && old < 1f)) continue;
            bool involves = pair.Value.Any(c => elite.Contains(c[0]) || elite.Contains(c[1]));
            if (!involves) continue;
            if (pair.Value.Any(c => !elite.Contains(c[0]) && !elite.Contains(c[1]))) { plan.Skipped++; continue; }   // other materials use it too
            float now = Math.Min(1f, old / factor);
            if (now == old) continue;
            plan.Change[pair.Key] = now;
            plan.Cells += pair.Value.Count;
        }
        plan.Objects = plan.Change.Count;
        if (plan.Change.Count == 0) return null;

        // find the bytes: objects are laid out in the order the reader lists them
        int classIndex;
        int off = FieldOffset(classes, fields, Type, Field, out classIndex);
        List<int> classOf;
        List<int> starts = Starts(original, classes, out classOf);
        Need(starts.Count == objects.Count, "object count differs in " + entry.Name);
        for (int i = 0; i < objects.Count; i++)
            Need((string)((dynamic)classes[classOf[i]]).Name == objects[i].GetType().Name, "object order differs in " + entry.Name);
        // the fields begin a little behind the object start; take the distance that reads back every relation correctly
        int shift = -1;
        for (int d = 0; d <= 32 && shift < 0; d += 4) {
            bool all = true;
            for (int i = 0; i < objects.Count && all; i++) {
                if (classOf[i] != classIndex) continue;
                int at = starts[i] + d + off;
                all = at + 4 <= original.Length && BitConverter.ToSingle(original, at) == Convert.ToSingle(Get(objects[i], Field));
            }
            if (all) shift = d;
        }
        Need(shift >= 0, "could not match field offsets in " + entry.Name);

        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();
        foreach (var pair in plan.Change) {
            int at = starts[pair.Key] + shift + off;
            BitConverter.GetBytes(pair.Value).CopyTo(patched, at);
            for (int i = 0; i < 4; i++) written.Add(at + i);
        }

        // read it back: every relation has the value it should, nothing else changed
        IList c2, f2;
        EbxAsset result = Parse(patched, out c2, out f2);
        List<object> after = result.Objects.ToList();
        Need(after.Count == objects.Count, "object count changed in " + entry.Name);
        for (int i = 0; i < objects.Count; i++) {
            if (objects[i].GetType().Name != Type) continue;
            float expected;
            if (!plan.Change.TryGetValue(i, out expected)) expected = Convert.ToSingle(Get(objects[i], Field));
            Need(Convert.ToSingle(Get(after[i], Field)) == expected, "wrong value read back in " + entry.Name);
        }
        for (int i = 0; i < original.Length; i++)
            Need(original[i] == patched[i] || written.Contains(i), "unexpected byte change in " + entry.Name);
        return new Item { Entry = entry, Original = original, Patched = patched, Asset = result, File = result.FileGuid };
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
    static void Replace(string path, List<Item> items) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == items.Count, "mod data table holds " + count + " entries");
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
            Item item = items.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(item.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray(), header.Length);
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + item.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)item.Patched.Length).CopyTo(header, at + 20);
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
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, args[3]);
        float factor = float.Parse(args[4], CultureInfo.InvariantCulture);
        Need(factor > 0f, "factor must be above 0");
        var items = new List<Item>();
        foreach (EbxAssetEntry entry in am.EnumerateEbx().Where(e => e.Type == "MaterialGridData").OrderBy(e => e.Name)) {
            Plan plan;
            Item item = Patch(entry, factor, out plan);
            if (item == null) { Console.WriteLine("  {0}: nothing to change", entry.Name); continue; }
            Console.WriteLine("  {0}: {1} relations changed ({2} cells), {3} shared ones left alone", entry.Name, plan.Objects, plan.Cells, plan.Skipped);
            items.Add(item);
        }
        Need(items.Count > 0, "no grid changed");

        foreach (Item w in items) am.ModifyEbx(w.Entry.Name, w.Asset);
        ModSettings settings = new ModSettings { Title = Path.GetFileNameWithoutExtension(path), Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "Elite classes take damage divided by " + factor.ToString(CultureInfo.InvariantCulture) + " relative to the game." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, items);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == items.Count, "mod holds unexpected resources: " + files.Count);
        foreach (Item w in items) {
            var file = files.Single(r => String.Equals(r.Name, w.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob)))
                Need(cas.Read().SequenceEqual(w.Patched), "stored bytes differ for " + w.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == w.Patched.Length, "resource record is wrong for " + w.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
