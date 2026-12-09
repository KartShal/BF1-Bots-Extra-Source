// Test mod for one weapon: bigger magazine and faster fire, patched inside the original bytes.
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

namespace ExportWeapon {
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

    static object Get(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(o, null);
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
            // a single weapon: no need to read Frosty's version of the file (it may not be readable)
            Weapon weapon;
            if (weapons.Count == 1) weapon = weapons[0];
            else { Guid file = Parse(plain, out a, out b).FileGuid; weapon = weapons.Single(w => w.File == file); }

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


    // Where each setting lives: the ammo block or the fire logic block of the weapon's firing functions.
    static List<object> Blocks(EbxAsset asset, string part) {
        var list = new List<object>();
        foreach (object o in asset.Objects) {
            object inner = Get(o, part);
            if (inner != null) list.Add(inner);
            if (part == "Ammo" && Get(o, "MagazineCapacity") != null) list.Add(o);   // magazine modifiers
        }
        return list;
    }

    static string Text(object v) { return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture); }

    static void PatchPart(byte[] original, byte[] patched, HashSet<int> written, string part, string[] names, float number) {
        IList classes, fields;
        EbxAsset asset = Parse(original, out classes, out fields);
        List<object> holders = Blocks(asset, part);
        Need(holders.Count > 0, "no " + part + " block");
        foreach (var byType in holders.GroupBy(h => h.GetType().Name)) {
            object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == byType.Key);
            Need(type != null, "no type description for " + byType.Key);
            var groups = byType.GroupBy(h => string.Join(";", Signature(h, type, fields).Select(x => x.Offset + ":" + BitConverter.ToString(x.Value)).ToArray()));
            foreach (var group in groups) {
                var targets = new HashSet<int>(group.Select(h => Enumerable.Range(0, holders.Count).First(i => Object.ReferenceEquals(holders[i], h))));
                List<Slot> slots = Signature(group.First(), type, fields);
                foreach (string name in names) {
                    Slot slot = slots.Single(x => x.Name == name);
                    bool isFloat = Get(group.First(), name) is float;
                    byte[] marker = isFloat ? BitConverter.GetBytes(123456.75f) : BitConverter.GetBytes(123456789);
                    string expected = isFloat ? Text(123456.75f) : Text(123456789);
                    byte[] value = isFloat ? BitConverter.GetBytes(number) : BitConverter.GetBytes((int)number);
                    var hit = new HashSet<int>();
                    foreach (int place in Find(original, slots)) {
                        byte[] test = (byte[])original.Clone();
                        marker.CopyTo(test, place + slot.Offset);
                        List<int> changed;
                        try {
                            IList a, b;
                            List<object> after = Blocks(Parse(test, out a, out b), part);
                            if (after.Count != holders.Count) continue;
                            changed = Enumerable.Range(0, after.Count).Where(i => Text(Get(after[i], name)) == expected).ToList();
                        }
                        catch (Exception) { continue; }
                        if (changed.Count != 1 || !targets.Contains(changed[0])) continue;
                        Need(hit.Add(changed[0]), "one block answers to two places: " + name);
                        value.CopyTo(patched, place + slot.Offset);
                        for (int i = 0; i < value.Length; i++) written.Add(place + slot.Offset + i);
                    }
                    Need(hit.Count == targets.Count, string.Format("{0}: found {1} of {2} blocks of {3}", name, hit.Count, targets.Count, byType.Key));
                }
            }
        }
    }

    // Usage: ExportWeapon.exe <frostyEditorDir> <gameDir> <out.fbmod> <base.fbmod> <weaponAsset> <magazine> <rateOfFire>
    //   base: the installed ammo mod, so the test file keeps unlimited ammo and cooldown ("-" for the game's file).
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.GetFullPath(args[2]);
        EbxAssetEntry entry = am.GetEbxEntry(args[4]);
        Need(entry != null, "no such weapon");
        float magazine = float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture);
        float rate = float.Parse(args[6], System.Globalization.CultureInfo.InvariantCulture);

        byte[] original = null;
        if (args[3] != "-") {
            FrostyMod source = new FrostyMod(Path.GetFullPath(args[3]));
            var found = source.Resources.SingleOrDefault(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            Need(found != null, "the base mod does not hold this weapon");
            using (CasReader cas = new CasReader(new MemoryStream(source.GetResourceData(found)))) original = cas.Read();
        } else {
            using (Stream s = App.AssetManager.GetEbxStream(entry))
            using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        }

        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();
        PatchPart(original, patched, written, "Ammo", new[] { "MagazineCapacity" }, magazine);
        if (rate > 0) PatchPart(original, patched, written, "FireLogic", new[] { "RateOfFire", "RateOfFireForBurst" }, rate);   // rate 0 or less: leave the rate of fire alone
        for (int i = 0; i < original.Length; i++) Need(original[i] == patched[i] || written.Contains(i), "unexpected byte change");

        IList a, b;
        EbxAsset before = Parse(original, out a, out b), result = Parse(patched, out a, out b);
        foreach (string part in new[] { "Ammo", "FireLogic" }) {
            List<object> was = Blocks(before, part), now = Blocks(result, part);
            for (int i = 0; i < was.Count; i++)
                foreach (PropertyInfo p in was[i].GetType().GetProperties()) {
                    if (!(p.PropertyType.IsPrimitive || p.PropertyType.IsEnum)) continue;
                    object x = p.GetValue(was[i], null), y = p.GetValue(now[i], null);
                    if (Text(x) != Text(y)) Console.WriteLine("  {0} {1}: {2} {3} -> {4}", part, i, p.Name, Text(x), Text(y));
                }
        }

        var weapons = new List<Weapon> { new Weapon { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid } };
        am.ModifyEbx(entry.Name, result);
        ModSettings settings = new ModSettings { Title = "BF1 Weapon Test", Author = "local", Category = "Gameplay", Version = "1.0",
            Description = entry.Name.Split('/').Last() + ": magazine " + magazine + ", rate of fire " + rate };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, weapons);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == 1, "mod holds unexpected resources: " + files.Count);
        byte[] blob = mod.GetResourceData(files[0]);
        using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(patched), "stored bytes differ");
        Need(files[0].Sha1 == Utils.GenerateSha1(blob) && files[0].Size == patched.Length, "resource record is wrong");
        Console.WriteLine("verified {0}: {1} bytes", Path.GetFileName(path), new FileInfo(path).Length);
    }
}
}
