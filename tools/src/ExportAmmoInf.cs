// Builds the unlimited (-1) reserve ammo mod by changing only the magazine counts inside the ORIGINAL bytes of each
// weapon file (no re-serialization by Frosty). Usage: ExportAmmoRaw.exe <frostyEditorDir> <gameDir> <outputDir>
// Game files are only read. The .fbmod is verified by reading it back.
using System;
using System.Collections;
using System.Collections.Generic;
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

namespace ExportAmmoInf {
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
    const int Magazines = -1;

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

    static IEnumerable<object> Holders(EbxAsset asset) {
        foreach (object o in asset.Objects) {
            PropertyInfo p = o.GetType().GetProperty("Ammo");
            object ammo = p == null ? null : p.GetValue(o, null);
            if (ammo != null && ammo.GetType().GetProperty("NumberOfMagazines") != null) yield return ammo;
            if (o.GetType().GetProperty("NumberOfMagazines") != null) yield return o;
        }
    }

    static int Count(object holder) { return Convert.ToInt32(holder.GetType().GetProperty("NumberOfMagazines").GetValue(holder, null)); }

    static EbxAsset Parse(byte[] data, out IList classes, out IList fields) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            EbxAsset asset = reader.ReadAsset<EbxAsset>();
            classes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            fields = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            return asset;
        }
    }

    sealed class Slot { public string Name; public int Offset; public byte[] Value; }

    // The bytes a holder must have in the file: every plain value of its own fields, at its offset.
    static List<Slot> Signature(object holder, object type, IList fields) {
        dynamic c = type;
        var slots = new List<Slot>();
        for (int i = 0; i < (int)c.FieldCount; i++) {
            dynamic f = fields[(int)c.FieldIndex + i];
            string kind = f.DebugType.ToString();
            PropertyInfo p = holder.GetType().GetProperty((string)f.Name);
            if (p == null) continue;
            object v = p.GetValue(holder, null);
            byte[] bytes = null;
            if (kind == "Int32") bytes = BitConverter.GetBytes(Convert.ToInt32(v));
            else if (kind == "UInt32") bytes = BitConverter.GetBytes(Convert.ToUInt32(v));
            else if (kind == "Float32") bytes = BitConverter.GetBytes(Convert.ToSingle(v));
            else if (kind == "Boolean") bytes = new[] { (byte)((bool)v ? 1 : 0) };
            else if (kind == "Enum") bytes = BitConverter.GetBytes(Convert.ToInt32(v));
            if (bytes != null) slots.Add(new Slot { Name = (string)f.Name, Offset = (int)f.DataOffset, Value = bytes });
        }
        return slots;
    }

    static List<int> Find(byte[] data, List<Slot> slots) {
        var found = new List<int>();
        int span = slots.Max(s => s.Offset + s.Value.Length);
        for (int p = 0; p + span <= data.Length; p += 4) {
            bool all = true;
            foreach (Slot s in slots) {
                for (int i = 0; i < s.Value.Length && all; i++) all = data[p + s.Offset + i] == s.Value[i];
                if (!all) break;
            }
            if (all) found.Add(p);
        }
        return found;
    }

    // Writes a marker at one place and returns the index of the only block whose magazine count became it.
    static int Probe(byte[] original, List<object> holders, int at) {
        const int Marker = 123456789;
        byte[] test = (byte[])original.Clone();
        BitConverter.GetBytes(Marker).CopyTo(test, at);
        try {
            IList a, b;
            List<object> after = Holders(Parse(test, out a, out b)).ToList();
            if (after.Count != holders.Count) return -1;
            var changed = Enumerable.Range(0, after.Count).Where(i => Count(after[i]) == Marker).ToList();
            return changed.Count == 1 ? changed[0] : -1;
        }
        catch (Exception) { return -1; }
    }

    static Weapon Patch(EbxAssetEntry entry, Dictionary<string, int> totals) {
        byte[] original;
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        IList classes, fields;
        EbxAsset asset = Parse(original, out classes, out fields);
        List<object> holders = Holders(asset).ToList();
        if (!holders.Any(h => Count(h) > 0)) return null;

        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();
        foreach (var byType in holders.GroupBy(h => h.GetType().Name)) {
            object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == byType.Key);
            Need(type != null, "no type description for " + byType.Key + " in " + entry.Name);
            var groups = byType.GroupBy(h => {
                var sig = Signature(h, type, fields);
                return string.Join(";", sig.Select(x => x.Offset + ":" + BitConverter.ToString(x.Value)).ToArray());
            });
            foreach (var group in groups) {
                if (Count(group.First()) <= 0) continue;
                List<Slot> slots = Signature(group.First(), type, fields);
                Slot magazines = slots.Single(x => x.Name == "NumberOfMagazines");
                // Several places can look alike, so try each one and see which block really changes.
                // The generated struct types compare by value, so blocks are told apart by reference.
                var targets = new HashSet<int>(group.Select(h => Enumerable.Range(0, holders.Count).First(i => Object.ReferenceEquals(holders[i], h))));
                var hit = new HashSet<int>();
                foreach (int place in Find(original, slots)) {
                    int at = place + magazines.Offset;
                    int index = Probe(original, holders, at);
                    if (!targets.Contains(index)) continue;
                    Need(hit.Add(index), "one block answers to two places in " + entry.Name);
                    Need(written.Add(at), "two blocks resolved to the same place in " + entry.Name);
                    BitConverter.GetBytes(Magazines).CopyTo(patched, at);
                }
                Need(hit.Count == targets.Count, string.Format("{0}: found {1} of {2} blocks of {3}", entry.Name, hit.Count, targets.Count, byType.Key));
                int n; totals.TryGetValue(byType.Key, out n); totals[byType.Key] = n + hit.Count;
            }
        }

        IList unused1, unused2;
        EbxAsset result = Parse(patched, out unused1, out unused2);
        List<object> after = Holders(result).ToList();
        Need(after.Count == holders.Count, "block count changed in " + entry.Name);
        for (int i = 0; i < holders.Count; i++) {
            int expected = Count(holders[i]) > 0 ? Magazines : Count(holders[i]);
            Need(Count(after[i]) == expected, "wrong block patched in " + entry.Name);
        }
        for (int i = 0; i < original.Length; i++)
            Need(original[i] == patched[i] || written.Contains(i & ~3), "unexpected byte change in " + entry.Name);
        return new Weapon { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid };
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

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Unlimited-Reserve-Ammo.fbmod");
        var entries = am.EnumerateEbx().Where(e => e.Type == "SoldierWeaponBlueprint" && !e.Name.ToLowerInvariant().Contains("/sp/")).OrderBy(e => e.Name).ToList();
        var weapons = new List<Weapon>();
        var totals = new Dictionary<string, int>();
        var problems = new List<string>();
        foreach (EbxAssetEntry entry in entries) {
            try { Weapon w = Patch(entry, totals); if (w != null) weapons.Add(w); }
            catch (InvalidDataException e) { problems.Add(e.Message); }
        }
        Console.WriteLine("weapons: {0}, patched: {1}, problems: {2}", entries.Count, weapons.Count, problems.Count);
        foreach (var pair in totals) Console.WriteLine("  {0} values set to {1} in {2}", pair.Value, Magazines, pair.Key);
        foreach (string problem in problems.Take(12)) Console.WriteLine("  problem: " + problem);
        Need(problems.Count == 0, "some weapons could not be patched exactly");

        foreach (Weapon w in weapons) am.ModifyEbx(w.Entry.Name, w.Asset);
        ModSettings settings = new ModSettings { Title = "BF1 Unlimited Reserve Ammo", Author = "local", Category = "Gameplay",
            Version = "3.0", Description = "Unlimited reserve magazines (NumberOfMagazines = -1, the value the game itself uses for infinite): the HUD hides the reserve number, reloading stays. Soldier weapons, grenades and gadgets. Bots get it too." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, weapons);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == weapons.Count, "mod holds unexpected resources: " + files.Count);
        foreach (Weapon w in weapons) {
            var file = files.Single(r => String.Equals(r.Name, w.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob)))
                Need(cas.Read().SequenceEqual(w.Patched), "stored bytes differ for " + w.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == w.Patched.Length, "resource record is wrong for " + w.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} weapons, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
