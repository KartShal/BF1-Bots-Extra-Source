// Campaign-only weapon variants (silencers, burst fire, campaign scopes) in the multiplayer class kits: each variant
// is added at the end of the primary and secondary lists of every normal kit (12 factions x Assault, Medic, Support,
// Scout, Tanker, Pilot, Cavalry) whose list already holds a variant of the same weapon. Elite kits are not touched.
// Existing entries keep their places, so the default choice stays. In the ORIGINAL bytes of the kits. Usage:
//   ExportVariants.exe <frostyEditorDir> <gameDir> <out.fbmod> [earlier.fbmod ...]
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Globalization;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace ExportVariants {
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


// Adds things to an EBX file without re-writing it with Frosty (which drops fields of this game build):
// new external references, new elements of an existing array, and a copy of an exported object.
internal sealed class Ebx {
    byte[] header;                                          // the first 64 bytes
    public List<byte[]> Imports = new List<byte[]>();       // 32 bytes: file guid, object guid
    byte[] names, fields, classes, strings, data, arrayData;
    List<ushort[]> groups = new List<ushort[]>();           // class, number of objects
    public List<uint[]> Arrays = new List<uint[]>();        // offset, count, class
    int exportedGroups;
    public IList ClassTypes;

    static byte[] Part(byte[] source, int at, int length) { byte[] part = new byte[length]; Array.Copy(source, at, part, 0, length); return part; }
    static int Up(int value, int step) { return (value + step - 1) / step * step; }
    static byte[] Join(params byte[][] parts) { var all = new MemoryStream(); foreach (byte[] p in parts) all.Write(p, 0, p.Length); return all.ToArray(); }

    public int ClassSize(int index) { return (int)((dynamic)ClassTypes[index]).Size; }
    public string ClassName(int index) { return (string)((dynamic)ClassTypes[index]).Name; }

    public Ebx(byte[] file) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(file), App.FileSystem)) {
            reader.ReadAsset<EbxAsset>();
            ClassTypes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
        }
        header = Part(file, 0, 64);
        int stringsAt = BitConverter.ToInt32(file, 4), rest = BitConverter.ToInt32(file, 8), imports = BitConverter.ToInt32(file, 12);
        int groupCount = BitConverter.ToUInt16(file, 16);
        exportedGroups = BitConverter.ToUInt16(file, 18);
        int classCount = BitConverter.ToUInt16(file, 22), fieldCount = BitConverter.ToUInt16(file, 24), namesLength = BitConverter.ToUInt16(file, 26);
        int stringsLength = BitConverter.ToInt32(file, 28), arrayCount = BitConverter.ToInt32(file, 32), dataLength = BitConverter.ToInt32(file, 36);
        int at = 64;
        for (int i = 0; i < imports; i++, at += 32) Imports.Add(Part(file, at, 32));
        names = Part(file, at, namesLength); at += namesLength;
        fields = Part(file, at, fieldCount * 16); at += fieldCount * 16;
        classes = Part(file, at, classCount * 16); at += classCount * 16;
        for (int i = 0; i < groupCount; i++, at += 4) groups.Add(new[] { BitConverter.ToUInt16(file, at), BitConverter.ToUInt16(file, at + 2) });
        at = Up(at, 16);
        for (int i = 0; i < arrayCount; i++, at += 12) Arrays.Add(new[] { BitConverter.ToUInt32(file, at), BitConverter.ToUInt32(file, at + 4), BitConverter.ToUInt32(file, at + 8) });
        at = Up(at, 16);
        if (at != stringsAt) throw new InvalidDataException("tables do not end where the strings begin");
        strings = Part(file, stringsAt, stringsLength);
        data = Part(file, stringsAt + stringsLength, dataLength);
        int arraysAt = stringsAt + stringsLength + dataLength;
        arrayData = Part(file, arraysAt, file.Length - arraysAt);
        if (rest != file.Length - stringsAt) throw new InvalidDataException("unexpected length field");
    }

    public byte[] Save() {
        var tables = new MemoryStream();
        foreach (byte[] import in Imports) tables.Write(import, 0, 32);
        tables.Write(names, 0, names.Length);
        tables.Write(fields, 0, fields.Length);
        tables.Write(classes, 0, classes.Length);
        foreach (ushort[] g in groups) { tables.Write(BitConverter.GetBytes(g[0]), 0, 2); tables.Write(BitConverter.GetBytes(g[1]), 0, 2); }
        tables.Write(new byte[Up(64 + (int)tables.Length, 16) - 64 - (int)tables.Length], 0, Up(64 + (int)tables.Length, 16) - 64 - (int)tables.Length);
        foreach (uint[] a in Arrays) foreach (uint v in a) tables.Write(BitConverter.GetBytes(v), 0, 4);
        tables.Write(new byte[Up(64 + (int)tables.Length, 16) - 64 - (int)tables.Length], 0, Up(64 + (int)tables.Length, 16) - 64 - (int)tables.Length);
        byte[] head = (byte[])header.Clone();
        int stringsAt = 64 + (int)tables.Length;
        BitConverter.GetBytes(stringsAt).CopyTo(head, 4);
        BitConverter.GetBytes(strings.Length + data.Length + arrayData.Length).CopyTo(head, 8);
        BitConverter.GetBytes(Imports.Count).CopyTo(head, 12);
        BitConverter.GetBytes((ushort)groups.Count).CopyTo(head, 16);
        BitConverter.GetBytes((ushort)exportedGroups).CopyTo(head, 18);
        BitConverter.GetBytes(data.Length).CopyTo(head, 36);
        return Join(head, tables.ToArray(), strings, data, arrayData);
    }

    public int Import(Guid file, Guid item) {
        byte[] wanted = Join(file.ToByteArray(), item.ToByteArray());
        int at = Imports.FindIndex(i => i.SequenceEqual(wanted));
        if (at >= 0) return at;
        Imports.Add(wanted);
        return Imports.Count - 1;
    }

    public static uint External(int import) { return 0x80000000u | (uint)import; }

    // The elements of an array as they are stored. Each array is preceded by its count.
    public List<byte[]> Elements(int array, int size) {
        uint[] a = Arrays[array];
        if (a[1] > 0 && BitConverter.ToUInt32(arrayData, (int)a[0] - 4) != a[1]) throw new InvalidDataException("array count is not where expected");
        return Enumerable.Range(0, (int)a[1]).Select(i => Part(arrayData, (int)a[0] + i * size, size)).ToList();
    }

    // The array moves to the end of the array data with its new elements; nothing else has to shift.
    public void Replace(int array, List<byte[]> elements) {
        int start = Up(arrayData.Length + 4, 16);
        int length = elements.Sum(e => e.Length);
        byte[] grown = new byte[Up(start + length, 16)];
        arrayData.CopyTo(grown, 0);
        BitConverter.GetBytes(elements.Count).CopyTo(grown, start - 4);
        int at = start;
        foreach (byte[] e in elements) { e.CopyTo(grown, at); at += e.Length; }
        arrayData = grown;
        Arrays[array][0] = (uint)start;
        Arrays[array][1] = (uint)elements.Count;
    }

    // Stored bytes of the exported object with this id: id, then the object.
    // Also gives where the last object ends: the next one is read from there, not from the end of the section.
    byte[] ObjectBytes(Guid id, out int classIndex, out int end) {
        int dataStart = BitConverter.ToInt32(header, 4) + strings.Length;   // positions are aligned within the file
        int at = 0, group = 0;
        byte[] found = null;
        classIndex = -1;
        foreach (ushort[] g in groups) {
            dynamic type = ClassTypes[g[0]];
            int alignment = (int)type.Alignment, size = (int)type.Size;
            for (int i = 0; i < g[1]; i++) {
                at = Up(dataStart + at, alignment) - dataStart;
                int begin = at;
                if (group < exportedGroups) at += 16;
                if (alignment != 4) at += 8;
                at += size - 8;
                if (group < exportedGroups && new Guid(Part(data, begin, 16)) == id) { classIndex = g[0]; found = Part(data, begin, at - begin); }
            }
            group++;
        }
        end = at;
        if (found == null) throw new InvalidDataException("object not found");
        return found;
    }

    // A copy of an exported object, as the last exported one. Only for files whose objects are all exported,
    // so that no internal reference has to be renumbered.
    public void CopyObject(Guid source, Guid id, Func<byte[], byte[]> change) {
        if (exportedGroups != groups.Count) throw new InvalidDataException("the file has unexported objects");
        int classIndex, end;
        byte[] item = change(ObjectBytes(source, out classIndex, out end));
        id.ToByteArray().CopyTo(item, 0);
        int dataStart = BitConverter.ToInt32(header, 4) + strings.Length;
        int begin = Up(dataStart + end, (int)((dynamic)ClassTypes[classIndex]).Alignment) - dataStart;
        // the section grows by whole steps of 16 so that the arrays behind it stay aligned
        byte[] grown = new byte[data.Length + Up(Math.Max(0, begin + item.Length - data.Length), 16)];
        data.CopyTo(grown, 0);
        item.CopyTo(grown, begin);
        data = grown;
        groups.Add(new ushort[] { (ushort)classIndex, 1 });
        exportedGroups++;
    }
}

internal sealed class Built {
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
    static void Set(object o, string name, object value) { o.GetType().GetProperty(name).SetValue(o, value, null); }
    static bool Exported(object o) { return (bool)Get(Get(o, "__InstanceGuid"), "IsExported"); }
    static Guid Id(object o) { return (Guid)Get(Get(o, "__InstanceGuid"), "ExportedGuid"); }

    static readonly string[] Lists = { "PropertyConnections", "EventConnections", "LinkConnections" };
    static int IndexOf(byte[] data, byte[] needle, int limit) {
        for (int p = 0; p + needle.Length <= limit; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) return p;
        }
        return -1;
    }

    // Frosty's writer re-serialized every file. Put the patched original bytes in their place.
    static void Replace(string path, List<Built> weapons) {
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
            Guid file = Read(plain).FileGuid;
            Built weapon = weapons.Single(w => w.File == file);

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


    // Bytes of an asset as the mods before this one leave it: the last of them that holds it, else the game's.
    static byte[] Current(EbxAssetEntry entry, List<FrostyMod> bases, List<string> names) {
        for (int i = bases.Count - 1; i >= 0; i--) {
            var held = bases[i].Resources.SingleOrDefault(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            if (held == null) continue;
            Console.WriteLine("  {0}: starting from {1}", entry.Filename, names[i]);
            using (CasReader cas = new CasReader(new MemoryStream(bases[i].GetResourceData(held)))) return cas.Read();
        }
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); return copy.ToArray(); }
    }

    static EbxAsset Read(byte[] data) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) return reader.ReadAsset<EbxAsset>();
    }

    // Every stored value of a file as "path=value", to prove that nothing but the additions changed.
    static Dictionary<string, string> Values(EbxAsset asset) {
        var all = asset.Objects.ToList();
        var found = new Dictionary<string, string>();
        for (int i = 0; i < all.Count; i++) Walk(all[i], "o" + i, found, all, 0);
        return found;
    }

    static void Walk(object v, string path, Dictionary<string, string> found, List<object> all, int depth) {
        if (v == null) { found[path] = "null"; return; }
        if (v is PointerRef) {
            PointerRef p = (PointerRef)v;
            found[path] = p.Type == PointerRefType.External ? "ext " + p.External.FileGuid + " " + p.External.ClassGuid
                : p.Type == PointerRefType.Internal ? "int " + all.FindIndex(x => Object.ReferenceEquals(x, p.Internal)) : "null";
            return;
        }
        Type t = v.GetType();
        if (t.IsPrimitive || t.IsEnum || v is string || v is Guid || t.Name == "CString" || t.Name == "ResourceRef" || depth > 10) { found[path] = Convert.ToString(v, CultureInfo.InvariantCulture); return; }
        IList list = v as IList;
        if (list != null) { for (int i = 0; i < list.Count; i++) Walk(list[i], path + "[" + i + "]", found, all, depth + 1); return; }
        foreach (PropertyInfo p in t.GetProperties())
            if (!p.Name.StartsWith("__") && p.GetIndexParameters().Length == 0) Walk(p.GetValue(v, null), path + "." + p.Name, found, all, depth + 1);
    }

    static bool Matches(Ebx file, int array, int size, uint reference, List<int> expected) {
        List<byte[]> elements;
        try { elements = file.Elements(array, size); }
        catch (Exception) { return false; }
        return Enumerable.Range(0, elements.Count).Where(i => BitConverter.ToUInt32(elements[i], 0) == reference || BitConverter.ToUInt32(elements[i], 4) == reference).SequenceEqual(expected);
    }

    static float Single(object trans, string axis) { return Convert.ToSingle(Get(trans, axis)); }

    static IList Links(EbxAsset asset, string name) { return (IList)Get(asset.RootObject, name); }


    static readonly string[] Variants = {
        "Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPSilencer",
        "Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPScope",
        "Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/U_LeeEnfieldSMLE_Wep_SPScope",
        "Gameplay/Weapons/SingleAction/Gewehr98/U_Gewehr98_Wep_SPLongRange",
        "Gameplay/Weapons/SingleAction/MartiniHenry/U_MartiniHenry_Wep_SPLongRange",
        "Gameplay/Weapons/SingleAction/SteyrManM1895/U_SteyrManM1895_Wep_SPLongRange",
        "Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_SPpickup",
        "Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_Hero",
        "Gameplay/Weapons/SMG/BerettaM1918/U_BerettaM1918_Wep_Burst" };

    static readonly string[] Slots = { "ID_M_SOLDIER_PRIMARY", "ID_M_SOLDIER_SECONDARY" };

    // The weapon file an unlock gives (its NonStreamedBlueprint); Guid.Empty for other unlocks.
    static Guid WeaponOf(AssetManager am, Guid unlockFile, Dictionary<Guid, Guid> cache) {
        Guid weapon;
        if (cache.TryGetValue(unlockFile, out weapon)) return weapon;
        weapon = Guid.Empty;
        EbxAssetEntry e = am.GetEbxEntry(unlockFile);
        if (e != null && e.Type == "SoldierWeaponUnlockAsset") {
            PointerRef p = (PointerRef)Get(am.GetEbx(e).RootObject, "NonStreamedBlueprint");
            if (p.Type == PointerRefType.External) weapon = p.External.FileGuid;
        }
        cache[unlockFile] = weapon;
        return weapon;
    }

    static string Short(AssetManager am, PointerRef p) { EbxAssetEntry e = am.GetEbxEntry(p.External.FileGuid); return e == null ? "?" : e.Filename; }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.GetFullPath(args[2]);
        var names = args.Skip(3).Select(Path.GetFileName).ToList();
        var bases = args.Skip(3).Select(f => new FrostyMod(Path.GetFullPath(f))).ToList();
        var cache = new Dictionary<Guid, Guid>();

        // each variant: its file, the id of its root object, the weapon it gives
        var variants = new List<Tuple<EbxAssetEntry, Guid, Guid>>();
        foreach (string name in Variants) {
            EbxAssetEntry e = am.GetEbxEntry(name);
            Need(e != null && e.Type == "SoldierWeaponUnlockAsset", "variant not found: " + name);
            Guid weapon = WeaponOf(am, e.Guid, cache);
            Need(weapon != Guid.Empty, name + ": gives no weapon");
            variants.Add(Tuple.Create(e, Id(am.GetEbx(e).RootObject), weapon));
        }
        var placed = variants.ToDictionary(v => v.Item1.Filename, v => 0);

        var kitRule = new System.Text.RegularExpressions.Regex("^Gameplay/Kits/(USA|UK|UKM|UKG|RUS|OTT|OTM|ITA|GER|FRA|BOL|AHU)(Assault|Medic|Support|Scout|Tanker|Pilot|Cavalry)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var kits = am.EnumerateEbx().Where(e => e.Type == "VeniceSoldierCustomizationAsset" && kitRule.IsMatch(e.Name)).OrderBy(e => e.Name).ToList();
        Need(kits.Count == 84, "expected 84 class kits, found " + kits.Count);

        var files = new List<Built>();
        foreach (EbxAssetEntry kit in kits) {
            byte[] original = Current(kit, bases, names);
            EbxAsset before = Read(original);
            Ebx file = new Ebx(original);
            List<object> objects = before.Objects.ToList();
            var planned = new Dictionary<int, List<string>>();   // index of the changed part -> its list afterwards

            foreach (string slot in Slots) {
                var parts = objects.Where(o => o.GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(o, "UICategorySid")) == slot).ToList();
                Need(parts.Count == 1, kit.Name + ": expected one " + slot + " part, found " + parts.Count);
                IList options = (IList)Get(parts[0], "SelectableUnlocks");
                var current = new List<uint>();
                var have = new List<string>();
                var weapons = new HashSet<Guid>();
                foreach (object o in options) {
                    PointerRef p = (PointerRef)o;
                    Need(p.Type == PointerRefType.External, kit.Name + ": a list entry is not an external reference");
                    current.Add(Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid)));
                    have.Add(Short(am, p));
                    // every kit ends with special "_SI" rifles; they must not pull the rifle variants into every kit
                    if (!have[have.Count - 1].EndsWith("_SI", StringComparison.OrdinalIgnoreCase)) weapons.Add(WeaponOf(am, p.External.FileGuid, cache));
                }
                var add = variants.Where(v => weapons.Contains(v.Item3) && !have.Contains(v.Item1.Filename)).ToList();
                if (add.Count == 0) continue;

                var found = new List<int>();
                for (int i = 0; i < file.Arrays.Count; i++) {
                    if (file.Arrays[i][1] != current.Count) continue;
                    try { var e = file.Elements(i, 4); if (Enumerable.Range(0, e.Count).All(k => BitConverter.ToUInt32(e[k], 0) == current[k])) found.Add(i); } catch (Exception) { }
                }
                Need(found.Count == 1, kit.Name + ": expected one stored " + slot + " list, found " + found.Count);

                var order = new List<uint>(current);
                var finalNames = new List<string>(have);
                foreach (var v in add) {
                    order.Add(Ebx.External(file.Import(v.Item1.Guid, v.Item2)));
                    finalNames.Add(v.Item1.Filename);
                    placed[v.Item1.Filename]++;
                }
                file.Replace(found[0], order.Select(v => BitConverter.GetBytes(v)).ToList());
                planned[objects.FindIndex(o => Object.ReferenceEquals(o, parts[0]))] = finalNames;
            }
            if (planned.Count == 0) { Console.WriteLine("  {0}: nothing to add", kit.Filename); continue; }
            byte[] patched = file.Save();

            // nothing but those lists changed, and they read as planned
            EbxAsset result = Read(patched);
            List<object> after = result.Objects.ToList();
            Need(after.Count == objects.Count, kit.Name + ": object count changed");
            var prefixes = planned.Keys.Select(i => "o" + i + ".SelectableUnlocks[").ToList();
            Dictionary<string, string> was = Values(before), now = Values(result);
            var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).Concat(now.Keys.Where(k => !was.ContainsKey(k))).ToList();
            var outside = changed.FirstOrDefault(k => !prefixes.Any(p => k.StartsWith(p)));
            Need(outside == null, kit.Name + ": a value outside the changed lists changed: " + outside);
            foreach (var kv in planned) {
                object a = after[kv.Key], b = objects[kv.Key];
                Need(Convert.ToString(Get(a, "UICategorySid")) == Convert.ToString(Get(b, "UICategorySid")), kit.Name + ": a changed part moved");
                var list = ((IList)Get(a, "SelectableUnlocks")).Cast<PointerRef>().Select(p => Short(am, p)).ToList();
                Need(list.SequenceEqual(kv.Value), kit.Name + ": the list does not read as planned: " + string.Join(",", list.ToArray()));
                Need(Convert.ToInt32(Get(a, "DefaultSelectionIndex")) == Convert.ToInt32(Get(b, "DefaultSelectionIndex")), kit.Name + ": default choice changed");
                Console.WriteLine("  {0} {1}: +{2}", kit.Filename, Get(a, "UICategorySid"), string.Join(", ", kv.Value.Skip(((IList)Get(b, "SelectableUnlocks")).Count).ToArray()));
            }
            files.Add(new Built { Entry = kit, Patched = patched, Asset = result, File = result.FileGuid });
        }
        foreach (var kv in placed) { Need(kv.Value > 0, kv.Key + ": no kit carries this weapon"); Console.WriteLine("{0}: {1} lists", kv.Key, kv.Value); }

        foreach (Built b in files) am.ModifyEbx(b.Entry.Name, b.Asset);
        ModSettings settings = new ModSettings { Title = "BF1 Campaign Variants", Author = "local", Category = "Gameplay", Version = "1.0",
            Description = "Campaign-only weapon variants (silencers, burst fire, campaign scopes) in the multiplayer class kits." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, files);

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == files.Count, "mod holds unexpected resources: " + stored.Count);
        foreach (Built b in files) {
            var held = stored.Single(r => String.Equals(r.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(held);
            using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(b.Patched), "stored bytes differ for " + b.Entry.Name);
            Need(held.Sha1 == Utils.GenerateSha1(blob) && held.Size == b.Patched.Length, "resource record is wrong for " + b.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} kits, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
