// Builds the Juggernaut mod of the BF1 Bots Extra menu on the player's PC: a new class, a copy of each side's Sentry kit (12 sides), with gadgets, melee weapons and a set of perks to choose from.
// Its weapon lists also offer the main weapons of the other elite classes. It takes 20 times less damage than the Sentry while it holds an elite first weapon and a gadget other than the medical crate and the flare gun (MPSoldier_GameplayPrefab, MpSoldier).
// New files: Gameplay/Kits/<side>Juggernaut. In the ORIGINAL bytes. Usage:
//   Juggernaut.exe <frostyDir> <gameDir> <out.fbmod> [earlier.fbmod ...]
// Writes the mod: the 12 new kits, the registries and teams that list a Sentry, and the text. The base mods are read, not changed.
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

namespace BotsExtraJuggernaut {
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
        BitConverter.GetBytes(strings.Length).CopyTo(head, 28);
        BitConverter.GetBytes(Arrays.Count).CopyTo(head, 32);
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

    public Guid FileGuid { get { return new Guid(Part(header, 40, 16)); } set { value.ToByteArray().CopyTo(header, 40); } }

    static List<int> All(byte[] where, byte[] needle) {
        var found = new List<int>();
        for (int p = 0; p + needle.Length <= where.Length; p++) {
            int i = 0;
            while (i < needle.Length && where[p + i] == needle[i]) i++;
            if (i == needle.Length) found.Add(p);
        }
        return found;
    }

    // The only place of a byte sequence in the object data gets new bytes of the same length.
    public void ReplaceInData(byte[] old, byte[] now) {
        if (old.Length != now.Length) throw new InvalidDataException("lengths differ");
        List<int> at = All(data, old);
        if (at.Count != 1) throw new InvalidDataException("expected one place in the data, found " + at.Count);
        now.CopyTo(data, at[0]);
    }

    // A whole string of the string table (not the end of a longer one) gets a new text of the same length.
    public void ReplaceString(string old, string now) {
        if (old.Length != now.Length) throw new InvalidDataException("lengths differ");
        List<int> at = All(strings, Encoding.ASCII.GetBytes(old + "\0")).Where(p => p == 0 || strings[p - 1] == 0).ToList();
        if (at.Count != 1) throw new InvalidDataException("expected one string " + old + ", found " + at.Count);
        Encoding.ASCII.GetBytes(now).CopyTo(strings, at[0]);
    }

    // Every reference to an object of one file now goes to another object of another file.
    public int ReplaceImports(Guid oldFile, Guid newFile, Guid newItem) {
        int count = 0;
        for (int i = 0; i < Imports.Count; i++)
            if (new Guid(Part(Imports[i], 0, 16)) == oldFile) { Imports[i] = Join(newFile.ToByteArray(), newItem.ToByteArray()); count++; }
        return count;
    }

    // Where the stored fields of each object begin in the data section, in file order (after the id of an exported one).
    // A field with DataOffset X of an object whose class has alignment 4 lies at start + X - 8.
    public List<int> ObjectStarts() {
        int dataStart = BitConverter.ToInt32(header, 4) + strings.Length;
        var starts = new List<int>();
        int at = 0, group = 0;
        foreach (ushort[] g in groups) {
            dynamic type = ClassTypes[g[0]];
            int alignment = (int)type.Alignment, size = (int)type.Size;
            for (int i = 0; i < g[1]; i++) {
                at = Up(dataStart + at, alignment) - dataStart;
                if (group < exportedGroups) at += 16;
                starts.Add(at);
                if (alignment != 4) at += 8;
                at += size - 8;
            }
            group++;
        }
        starts.Add(at);   // the last entry: where the last object ends
        return starts;
    }

    public int ClassOfObject(int index) {
        int seen = 0;
        foreach (ushort[] g in groups) { if (index < seen + g[1]) return g[0]; seen += g[1]; }
        throw new InvalidDataException("no object " + index);
    }

    // A copy of an object of the last group (not exported, alignment 4) after the last object; returns the new object's number.
    public int CopyLastGroupObject(int index) {
        ushort[] last = groups[groups.Count - 1];
        int total = groups.Sum(g => (int)g[1]);
        if (exportedGroups == groups.Count || index < total - last[1] || index >= total) throw new InvalidDataException("not an object of the last, unexported group");
        int size = ClassSize(last[0]);
        if ((int)((dynamic)ClassTypes[last[0]]).Alignment != 4) throw new InvalidDataException("alignment is not 4");
        List<int> starts = ObjectStarts();
        int length = size - 8, begin = starts[total];   // alignment 4: the next object follows at once
        byte[] item = Part(data, starts[index], length);
        byte[] grown = new byte[data.Length + Up(Math.Max(0, begin + length - data.Length), 16)];
        data.CopyTo(grown, 0);
        item.CopyTo(grown, begin);
        data = grown;
        last[1]++;
        return total;
    }

    public uint ReadU32(int at) { return BitConverter.ToUInt32(data, at); }
    public void WriteBytes(int at, byte[] value) { value.CopyTo(data, at); }

    // A new string at the end of the string table, which stays a whole number of 16-byte steps; returns its offset.
    public int AddString(string text) {
        int at = strings.Length;
        byte[] bytes = Encoding.ASCII.GetBytes(text + "\0");
        byte[] grown = new byte[Up(at + bytes.Length, 16)];
        strings.CopyTo(grown, 0);
        bytes.CopyTo(grown, at);
        strings = grown;
        return at;
    }

    // A new array of the same kind as an existing one; returns its number.
    public int AddArray(int like, List<byte[]> elements) {
        Arrays.Add(new uint[] { 0, 0, Arrays[like][2] });
        Replace(Arrays.Count - 1, elements);
        return Arrays.Count - 1;
    }

    // A copy of an object that is not exported (its group comes after the exported ones), as a new group after the last object.
    // Returns the new object's number; the numbers of the old objects do not change.
    public int AppendCopy(int index) {
        int total = groups.Sum(g => (int)g[1]);
        int seen = 0, group = 0, classIndex = -1;
        foreach (ushort[] g in groups) {
            if (index < seen + g[1]) { classIndex = g[0]; break; }
            seen += g[1];
            group++;
        }
        if (index < 0 || index >= total || classIndex < 0) throw new InvalidDataException("no object " + index);
        if (group < exportedGroups) throw new InvalidDataException("object " + index + " is exported");
        int alignment = (int)((dynamic)ClassTypes[classIndex]).Alignment, size = ClassSize(classIndex);
        int length = alignment == 4 ? size - 8 : size;
        List<int> starts = ObjectStarts();
        int dataStart = BitConverter.ToInt32(header, 4) + strings.Length;
        byte[] item = Part(data, starts[index], length);
        int begin = Up(dataStart + starts[total], alignment) - dataStart;
        byte[] grown = new byte[data.Length + Up(Math.Max(0, begin + length - data.Length), 16)];
        data.CopyTo(grown, 0);
        item.CopyTo(grown, begin);
        data = grown;
        groups.Add(new ushort[] { (ushort)classIndex, 1 });
        return total;
    }

    // Writes one element of an array on its old place; the array keeps its size.
    public void SetElement(int array, int index, byte[] element) {
        if (index < 0 || index >= (int)Arrays[array][1]) throw new InvalidDataException("no element " + index + " in the array");
        element.CopyTo(arrayData, (int)Arrays[array][0] + index * element.Length);
    }

    public string StringAt(int offset) {
        int end = offset;
        while (strings[end] != 0) end++;
        return Encoding.ASCII.GetString(strings, offset, end - offset);
    }
}

internal sealed class Built {
    public EbxAssetEntry Entry;
    public byte[] Patched;
    public EbxAsset Asset;
    public Guid File;
    public string Name;
    public Guid Root;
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
    static Guid Id(object o) { return (Guid)Get(Get(o, "__InstanceGuid"), "ExportedGuid"); }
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
    static EbxAsset Parse(byte[] data, out IList classes, out IList fields) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            EbxAsset asset = reader.ReadAsset<EbxAsset>();
            classes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            fields = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            return asset;
        }
    }

    static readonly string[] Sides = { "AHU", "BOL", "FRA", "GER", "ITA", "OTM", "OTT", "RUS", "UK", "UKG", "UKM", "USA" };

    // The three slots that a Sentry kit leaves empty: gadget 1, gadget 2, second weapon. Each part holds one "no item" entry
    // in the game; the new items come after it.
    static readonly string[] Free = {
        "Gameplay/Weapons/Common/NoGadget1",
        "Gameplay/Weapons/Common/NoGadget2",
        "Gameplay/Weapons/Common/NoSecondaryWeapon",
    };
    const string MaximMG = "Gameplay/Weapons/FieldKits/ArmoredLMG/U_MaximMG0815";
    const string MedicBag = "Gameplay/Gadgets/Medic/Medicbag/U_MedicBag";
    const string FlareGun = "Gameplay/Gadgets/Scout/FlareGun/U_FlareGun_Elite";
    // Both gadget lists offer all of these. The first two are the defaults of the first and the second gadget.
    static readonly string[] Gadgets = {
        MedicBag,
        "Gameplay/Gadgets/Support/AmmoCrate/U_AmmoCrate",
        FlareGun,
        "Gameplay/Gadgets/Medic/Syringe/U_Syringe",
        "Gameplay/Gadgets/Medic/Wrench/U_Wrench",
        "Xpack0/Gameplay/Weapons/Gadgets/Support/Crossbow/U_Crossbow",
        "Xpack0/Gameplay/Weapons/Gadgets/Support/Crossbow/U_Crossbow_HE",
        "Gameplay/Gadgets/Assault/BreechGun/U_BreechGun",
        "Gameplay/Gadgets/Assault/BreechGun/U_BreechGun_Flak",
        "Gameplay/Gadgets/Assault/ATMine/U_ATMine",
        "Gameplay/Gadgets/Support/TripWireBomb/U_TripWireBomb",
        "Gameplay/Gadgets/Scout/LimpetMine/U_LimpetMine",
        "Gameplay/Gadgets/Assault/Dynamite/U_Dynamite",
    };
    // One set of perks: the Assault's (it holds the perk called Juggernaut).
    const string Specialization = "Gameplay/Kits/AssaultSpec";

    // The main weapons of the elite classes. The first weapon list of the kit gets those it has not got (the default, the
    // MG 08/15, stays); the second weapon list gets them after the flare gun, so two of them can be carried at once.
    static readonly string[] MainWeapons = {
        "Gameplay/Weapons/FieldKits/VillarPerosa/U_VillarPerosa",
        "Gameplay/Weapons/FieldKits/Flamethrower/U_FlameThrower",
        "Gameplay/Weapons/FieldKits/TankGewehr/U_TankGewehr",
        "Xpack3/Gameplay/Weapons/MartiniGrenadeLauncher/U_MartiniGrenadeLauncher",
    };
    // The Trench Raider's main weapon is a club: only in the first weapon list.
    const string RaiderClub = "Xpack1/Gameplay/Weapons/Gadgets/Melee/SteelClub/U_RoyalClub";

    // A GUID that is the same in every build: the first 16 bytes of MD5 of the text.
    static Guid NewGuid(string text) {
        using (var md5 = System.Security.Cryptography.MD5.Create())
            return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes("BF1-Bots-Extra|" + text)));
    }

    // Where a field of an object lies in the data section. FieldAt gives DataOffset - 8: for alignment 4 the field lies at
    // starts[index] + FieldAt; otherwise 8 bytes further (DataOffset counts from the start of the object's own header).
    static int FieldPlace(Ebx file, List<int> starts, int index, IList classes, IList fields, object o, string name) {
        object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == o.GetType().Name);
        Need(type != null, "no type description for " + o.GetType().Name);
        int x = FieldAt(classes, fields, type, name);
        return (int)((dynamic)type).Alignment == 4 ? starts[index] + x : starts[index] + x + 8;
    }

    // The stored string (its offset in the string table) must be the text Frosty reads.
    static void CheckString(Ebx file, int at, object o, string name) {
        string stored = file.StringAt((int)file.ReadU32(at));
        string frosty = Convert.ToString(Get(o, name));
        Need(stored == frosty, name + " at its place is " + stored + ", Frosty has " + frosty);
    }

    // True if the list item is an external reference to the asset with this name.
    static bool Refers(AssetManager am, object item, string name) {
        if (!(item is PointerRef)) return false;
        PointerRef p = (PointerRef)item;
        if (p.Type != PointerRefType.External) return false;
        EbxAssetEntry e = am.GetEbxEntry(p.External.FileGuid);
        return e != null && e.Name == name;
    }

    // The stored reference to an item for a list of the kit, and the value that Frosty reads back for it.
    static uint Item(AssetManager am, Ebx file, string name, out string value) {
        EbxAssetEntry item = am.GetEbxEntry(name);
        Need(item != null, name + " not found");
        Guid itemRoot = Id(am.GetEbx(item).RootObject);
        value = "ext " + item.Guid + " " + itemRoot;
        return Ebx.External(file.Import(item.Guid, itemRoot));
    }

    // The names of the items in the melee list of the side's Assault kit.
    static List<string> Melee(AssetManager am, string side) {
        EbxAssetEntry e = am.GetEbxEntry("Gameplay/Kits/" + side + "Assault");
        Need(e != null, side + "Assault not found");
        var parts = am.GetEbx(e).Objects.Where(o => o.GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(o, "UICategorySid")) == "ID_M_SOLDIER_MELEE").ToList();
        Need(parts.Count == 1, side + "Assault: expected one melee part, found " + parts.Count);
        return ((IList)Get(parts[0], "SelectableUnlocks")).Cast<PointerRef>().Select(p => am.GetEbxEntry(p.External.FileGuid).Name)
            .Where(n => n != "Gameplay/Weapons/Common/NoMeleeWeapon").ToList();
    }

    // Adds the items that the list of part `index` does not hold yet to its end. Nothing in the list moves.
    static void Extend(AssetManager am, Ebx file, List<int> starts, IList classes, IList fields, List<object> objects, int index, IEnumerable<string> items, List<int> arrays, Dictionary<string, string> expected, string source) {
        object part = objects[index];
        int array = (int)file.ReadU32(FieldPlace(file, starts, index, classes, fields, part, "SelectableUnlocks"));
        Need(!arrays.Contains(array), source + ": two parts share one list");
        arrays.Add(array);
        var have = ((IList)Get(part, "SelectableUnlocks")).Cast<PointerRef>().ToList();
        Need(have.Count > 0 && have.All(p => p.Type == PointerRefType.External), source + ": a list is empty or not external");
        List<uint> kept = have.Select(p => Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid))).ToList();
        List<byte[]> held = file.Elements(array, 4);
        Need(held.Count == kept.Count && Enumerable.Range(0, kept.Count).All(i => BitConverter.ToUInt32(held[i], 0) == kept[i]), source + ": a stored list is not the one Frosty reads");
        var listed = have.Select(p => am.GetEbxEntry(p.External.FileGuid)).Where(e => e != null).Select(e => e.Name).ToList();
        foreach (string item in items.Where(n => !listed.Contains(n, StringComparer.OrdinalIgnoreCase))) {
            string value;
            kept.Add(Item(am, file, item, out value));
            expected["o" + index + ".SelectableUnlocks[" + (kept.Count - 1) + "]"] = value;
        }
        file.Replace(array, kept.Select(v => BitConverter.GetBytes(v)).ToList());
    }

    // The Juggernaut kit of one side: a copy of the side's Sentry kit in its game bytes, with its own name, ids and file guid,
    // gadgets in the two gadget slots, the main weapons in the second weapon slot, the melee weapons and the perks of the Assault.
    static Built Kit(AssetManager am, string side) {
        string source = "Gameplay/Kits/" + side + "Sentry", name = "Gameplay/Kits/" + side + "Juggernaut";
        EbxAssetEntry entry = am.GetEbxEntry(source);
        Need(entry != null, source + " not found");
        Need(am.GetEbxEntry(name) == null, name + " already exists in the game");
        Guid newFile = NewGuid("file|" + name), newRoot = NewGuid("root|" + name);
        Need(am.GetEbxEntry(newFile) == null, name + ": the new file guid is taken");

        byte[] original = Current(entry, new List<FrostyMod>(), new List<string>());
        IList classes, fields;
        EbxAsset before = Parse(original, out classes, out fields);
        List<object> objects = before.Objects.ToList();
        object root = before.RootObject;
        int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, root));
        Need(rootIndex >= 0, source + ": root object not found");
        Guid oldRoot = Id(root);
        Ebx file = new Ebx(original);
        List<int> starts = file.ObjectStarts();
        Need(starts.Count == objects.Count + 1, source + ": object starts: " + starts.Count + ", objects: " + objects.Count);

        // Names: the new texts are added at the end of the string table; the old ones stay.
        string[][] texts = {
            new[] { "Name", name },
            new[] { "ShortName", "ID_M_JUGGERNAUT" },
            new[] { "LabelSid", "ID_M_JUGGERNAUT" },
            new[] { "LongName", "JUGGERNAUT SOLDIER" },
            new[] { "KitId", "juggernaut" },
        };
        Need(Convert.ToString(Get(root, "KitId")) == "sentry", source + ": KitId is not sentry");
        foreach (string[] t in texts) {
            int place = FieldPlace(file, starts, rootIndex, classes, fields, root, t[0]);
            CheckString(file, place, root, t[0]);
            file.WriteBytes(place, BitConverter.GetBytes((uint)file.AddString(t[1])));
        }

        // Category 1 (the Sentry) becomes 0; AllowedAsClientAuthorative 0 becomes 1 (one byte).
        int category = FieldPlace(file, starts, rootIndex, classes, fields, root, "Category");
        Need(Convert.ToUInt32(Get(root, "Category")) == 1 && file.ReadU32(category) == 1, source + ": Category is not 1");
        file.WriteBytes(category, BitConverter.GetBytes(0u));
        int client = FieldPlace(file, starts, rootIndex, classes, fields, root, "AllowedAsClientAuthorative");
        Need(!Convert.ToBoolean(Get(root, "AllowedAsClientAuthorative")) && (file.ReadU32(client) & 0xFF) == 0, source + ": AllowedAsClientAuthorative is not 0");
        file.WriteBytes(client, new byte[] { 1 });

        var expected = new Dictionary<string, string> {
            { "o" + rootIndex + ".Name", name },
            { "o" + rootIndex + ".ShortName", "ID_M_JUGGERNAUT" },
            { "o" + rootIndex + ".LabelSid", "ID_M_JUGGERNAUT" },
            { "o" + rootIndex + ".LongName", "JUGGERNAUT SOLDIER" },
            { "o" + rootIndex + ".KitId", "juggernaut" },
            { "o" + rootIndex + ".Category", Convert.ToString(Enum.ToObject(root.GetType().GetProperty("Category").PropertyType, 0), CultureInfo.InvariantCulture) },
            { "o" + rootIndex + ".AllowedAsClientAuthorative", "True" },
        };

        // The three free slots: each part holds exactly one "no item" entry; its list gets the new items at its end.
        var arrays = new List<int>();
        var slots = new int[3];
        for (int k = 0; k < 3; k++) {
            var found = new List<int>();
            for (int i = 0; i < objects.Count; i++) {
                if (objects[i].GetType().Name != "CustomizationUnlockParts") continue;
                IList slotList = (IList)Get(objects[i], "SelectableUnlocks");
                if (slotList.Count == 1 && Refers(am, slotList[0], Free[k])) found.Add(i);
            }
            Need(found.Count == 1, source + ": expected one part with " + Free[k] + ", found " + found.Count);
            slots[k] = found[0];
        }
        Extend(am, file, starts, classes, fields, objects, slots[0], Gadgets, arrays, expected, source);
        Extend(am, file, starts, classes, fields, objects, slots[1], Gadgets, arrays, expected, source);
        Extend(am, file, starts, classes, fields, objects, slots[2], MainWeapons, arrays, expected, source);

        // The first weapon: the elite weapons and the Raider's club go to the end of its list; the default stays.
        var primary = Enumerable.Range(0, objects.Count).Where(i => objects[i].GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(objects[i], "UICategorySid")) == "ID_M_SOLDIER_PRIMARY").ToList();
        Need(primary.Count == 1, source + ": expected one first weapon part, found " + primary.Count);
        Extend(am, file, starts, classes, fields, objects, primary[0], MainWeapons.Concat(new[] { RaiderClub }), arrays, expected, source);

        // The melee weapon: the items of the side's Assault kit go to the end of its list; the default stays.
        var melee = Enumerable.Range(0, objects.Count).Where(i => objects[i].GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(objects[i], "UICategorySid")) == "ID_M_SOLDIER_MELEE").ToList();
        Need(melee.Count == 1, source + ": expected one melee part, found " + melee.Count);
        Extend(am, file, starts, classes, fields, objects, melee[0], Melee(am, side), arrays, expected, source);

        // The perks: the Assault's set goes to the end of its list; the default stays.
        var specs = Enumerable.Range(0, objects.Count).Where(i => objects[i].GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(objects[i], "UICategorySid")) == "ID_M_SOLDIER_SPECIALIZATION").ToList();
        Need(specs.Count == 1, source + ": expected one specialization part, found " + specs.Count);
        Extend(am, file, starts, classes, fields, objects, specs[0], new[] { Specialization }, arrays, expected, source);

        // The defaults: the first gadget is the medical crate, the second gadget the ammo crate, the perks the Assault's set.
        var defaults = new Dictionary<int, int> { { slots[0], 1 }, { slots[1], 2 }, { specs[0], 1 } };
        foreach (var d in defaults) {
            int at = FieldPlace(file, starts, d.Key, classes, fields, objects[d.Key], "DefaultSelectionIndex");
            Need(Convert.ToInt32(Get(objects[d.Key], "DefaultSelectionIndex")) == 0 && file.ReadU32(at) == 0, source + ": DefaultSelectionIndex is not 0");
            file.WriteBytes(at, BitConverter.GetBytes(d.Value));
            expected["o" + d.Key + ".DefaultSelectionIndex"] = d.Value.ToString(CultureInfo.InvariantCulture);
        }

        // The second gadget part has no category, so the menu does not show it: it gets the gadget 2 category.
        int gadget2 = slots[1];
        Need(Convert.ToString(Get(objects[gadget2], "UICategorySid")) == "", source + ": the second gadget part has a category");
        int categoryAt = FieldPlace(file, starts, gadget2, classes, fields, objects[gadget2], "UICategorySid");
        Need(file.ReadU32(categoryAt) == 0xFFFFFFFFu, source + ": the stored second gadget category is not the empty one Frosty reads");
        file.WriteBytes(categoryAt, BitConverter.GetBytes((uint)file.AddString("ID_M_SOLDIER_GADGET2")));
        expected["o" + gadget2 + ".UICategorySid"] = "ID_M_SOLDIER_GADGET2";

        // The root's id (the same 16 bytes in the data) and the file guid get the new values.
        file.ReplaceInData(oldRoot.ToByteArray(), newRoot.ToByteArray());
        file.FileGuid = newFile;
        byte[] patched = file.Save();

        EbxAsset after = Read(patched);
        Need(after.FileGuid == newFile && Id(after.RootObject) == newRoot, name + ": new guids are not in the file");
        List<object> afterObjects = after.Objects.ToList();
        Need(afterObjects.Count == objects.Count, name + ": object count differs");
        Need(afterObjects.FindIndex(o => Object.ReferenceEquals(o, after.RootObject)) == rootIndex, name + ": root object moved");

        Dictionary<string, string> was = Values(before), now = Values(after);
        var changed = was.Keys.Union(now.Keys)
            .Where(k => !was.ContainsKey(k) || !now.ContainsKey(k) || was[k] != now[k])
            .OrderBy(k => k, StringComparer.Ordinal).ToList();
        foreach (string k in changed) {
            Need(expected.ContainsKey(k), name + ": unexpected change: " + k);
            string got = now.ContainsKey(k) ? now[k] : "(none)";
            Need(got == expected[k], name + ": " + k + " is " + got + ", not " + expected[k]);
        }
        Need(changed.Count == expected.Count, name + ": " + changed.Count + " changes, expected " + expected.Count);
        Console.WriteLine("  {0}: ok ({1} changes)", side + "Juggernaut", changed.Count);
        return new Built { Entry = entry, Patched = patched, Asset = after, File = newFile, Name = name, Root = newRoot };
    }

    // The 12 Juggernaut kits, in the order of Sides. Nothing is written to the game.
    static List<Built> Kits(AssetManager am) {
        var kits = new List<Built>();
        foreach (string side in Sides) kits.Add(Kit(am, side));
        Need(kits.Count == 12, "expected 12 kits, made " + kits.Count);
        return kits;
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
    static void Replace(string path, List<Built> weapons) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        int start = table + 16 * count;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        // the Ebx resources of this mod that Frosty wrote itself (not the ones with a handler, such as the text)
        FrostyMod held = new FrostyMod(path);
        var ebx = held.Resources.Where(r => r.Type == ModResourceType.Ebx && !r.HasHandler).Select(r => r.Sha1).ToList();
        var replaced = new Dictionary<Built, int>();
        var blobs = new List<byte[]>();
        for (int i = 0; i < count; i++) {
            int offset = (int)BitConverter.ToInt64(mod, table + 16 * i), size = (int)BitConverter.ToInt64(mod, table + 16 * i + 8);
            byte[] old = new byte[size];
            Array.Copy(mod, start + offset, old, 0, size);
            if (!ebx.Contains(Utils.GenerateSha1(old))) { blobs.Add(old); continue; }
            byte[] plain;
            using (CasReader cas = new CasReader(new MemoryStream(old))) plain = cas.Read();
            Guid file = Read(plain).FileGuid;
            Built weapon = weapons.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(weapon.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray(), header.Length);
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + weapon.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)weapon.Patched.Length).CopyTo(header, at + 20);
            replaced[weapon] = replaced.ContainsKey(weapon) ? replaced[weapon] + 1 : 1;
            blobs.Add(blob);
        }
        foreach (Built w in weapons) Need(replaced.ContainsKey(w) && replaced[w] == 1, "replaced " + (replaced.ContainsKey(w) ? replaced[w] : 0) + " times: " + w.Entry.Name);
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) { w.Write(offset); w.Write((long)blob.Length); offset += blob.Length; }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
    }

    // The Sentry file of each side; its GUID is the one that the lists hold.
    static Dictionary<string, Guid> SentryOf(AssetManager am) {
        var found = new Dictionary<string, Guid>();
        foreach (string side in Sides) {
            EbxAssetEntry e = am.GetEbxEntry("Gameplay/Kits/" + side + "Sentry");
            Need(e != null, side + "Sentry not found");
            found[side] = e.Guid;
        }
        return found;
    }

    // Adds the kits to the end of the list `field` of the root object (a list of external references stored as one array).
    // Nothing else of the file may change.
    static Built Append(EbxAssetEntry entry, string field, List<Built> added, List<FrostyMod> bases, List<string> names) {
        byte[] original = Current(entry, bases, names);
        EbxAsset before = Read(original);
        Ebx file = new Ebx(original);
        List<object> objects = before.Objects.ToList();
        int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, before.RootObject));
        Need(rootIndex >= 0, entry.Name + ": root object not found");

        IList listed = (IList)Get(before.RootObject, field);
        var current = new List<uint>();
        foreach (object o in listed) {
            PointerRef p = (PointerRef)o;
            Need(p.Type == PointerRefType.External, entry.Name + ": a list entry is not an external reference");
            current.Add(Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid)));
        }
        Need(current.Count > 0, entry.Name + ": the list " + field + " is empty");
        var found = new List<int>();
        for (int i = 0; i < file.Arrays.Count; i++) {
            if (file.Arrays[i][1] != current.Count) continue;
            try { var e = file.Elements(i, 4); if (Enumerable.Range(0, e.Count).All(k => BitConverter.ToUInt32(e[k], 0) == current[k])) found.Add(i); } catch (Exception) { }
        }
        Need(found.Count == 1, entry.Name + ": expected one stored " + field + " list, found " + found.Count);

        var order = new List<uint>(current);
        foreach (Built a in added) order.Add(Ebx.External(file.Import(a.File, a.Root)));
        file.Replace(found[0], order.Select(v => BitConverter.GetBytes(v)).ToList());
        byte[] patched = file.Save();

        EbxAsset result = Read(patched);
        List<object> after = result.Objects.ToList();
        Need(after.Count == objects.Count, entry.Name + ": object count changed");
        Need(after.FindIndex(o => Object.ReferenceEquals(o, result.RootObject)) == rootIndex, entry.Name + ": root object moved");
        CheckAppended(entry.Name, "o" + rootIndex + "." + field + "[", added, Values(before), Values(result));
        Console.WriteLine("  {0}: +{1} ({2})", entry.Filename, String.Join(", ", added.Select(a => a.Name).ToArray()), field);
        return new Built { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid };
    }

    // The list with the prefix grew by the added references at its end; the old entries and everything else stayed.
    static void CheckAppended(string what, string prefix, List<Built> added, Dictionary<string, string> was, Dictionary<string, string> now) {
        var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).Concat(now.Keys.Where(k => !was.ContainsKey(k))).ToList();
        string outside = changed.FirstOrDefault(k => !k.StartsWith(prefix, StringComparison.Ordinal));
        Need(outside == null, what + ": a value outside the changed list changed: " + outside);
        var old = was.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        foreach (string k in old) Need(now.ContainsKey(k) && now[k] == was[k], what + ": an old entry changed: " + k);
        Need(now.Keys.Count(k => k.StartsWith(prefix, StringComparison.Ordinal)) == old.Count + added.Count, what + ": the list did not grow by " + added.Count);
        for (int i = 0; i < added.Count; i++) {
            string last = prefix + (old.Count + i) + "]";
            string want = "ext " + added[i].File + " " + added[i].Root;
            Need(now.ContainsKey(last) && now[last] == want, what + ": the new entry " + last + " is " + (now.ContainsKey(last) ? now[last] : "(none)") + ", not " + want);
        }
    }

    // Every network registry that lists a Sentry gets the Juggernaut of that side after each such entry (sides in the order of Sides).
    // The number of entries must equal the number of bundles of the Sentry file.
    static List<Built> Registries(AssetManager am, List<FrostyMod> bases, List<string> names, List<Built> kits) {
        Dictionary<string, Guid> sentry = SentryOf(am);
        var occurrences = Sides.ToDictionary(s => s, s => 0);
        var targets = new List<Tuple<EbxAssetEntry, List<string>>>();
        foreach (EbxAssetEntry e in am.EnumerateEbx().Where(x => x.Type == "NetworkRegistryAsset")) {
            object root = am.GetEbx(e).RootObject;
            if (root.GetType().GetProperty("Objects") == null) continue;
            var listed = ((IList)Get(root, "Objects")).Cast<PointerRef>()
                .Where(p => p.Type == PointerRefType.External).Select(p => p.External.FileGuid).ToList();
            var here = new List<string>();
            foreach (string side in Sides) {
                int n = listed.Count(g => g == sentry[side]);
                for (int i = 0; i < n; i++) here.Add(side);
                occurrences[side] += n;
            }
            if (here.Count > 0) targets.Add(Tuple.Create(e, here));
        }
        foreach (string side in Sides) {
            int bundles = am.GetEbxEntry("Gameplay/Kits/" + side + "Sentry").Bundles.Count();
            Console.WriteLine("  {0}Sentry: {1} registry entries, {2} bundles", side, occurrences[side], bundles);
            Need(occurrences[side] == bundles, side + "Sentry: " + occurrences[side] + " registry entries, " + bundles + " bundles");
        }

        var files = new List<Built>();
        foreach (var t in targets) {
            var added = t.Item2.Select(side => kits.Single(k => k.Name == "Gameplay/Kits/" + side + "Juggernaut")).ToList();
            files.Add(Append(t.Item1, "Objects", added, bases, names));
        }
        return files;
    }

    // The Juggernaut of a side is added to the end of the soldier list of each team whose list holds the Sentry of that side.
    static List<Built> Teams(AssetManager am, List<FrostyMod> bases, List<string> names, List<Built> kits) {
        Dictionary<string, Guid> sentry = SentryOf(am);
        var sides = Sides.ToDictionary(s => s, s => 0);
        var files = new List<Built>();
        foreach (EbxAssetEntry e in am.EnumerateEbx().Where(x => x.Name.StartsWith("Gameplay/Teams/BFTeamData_", StringComparison.Ordinal))) {
            object root = am.GetEbx(e).RootObject;
            if (root.GetType().GetProperty("SoldierCustomization") == null) continue;
            var listed = ((IList)Get(root, "SoldierCustomization")).Cast<PointerRef>()
                .Where(p => p.Type == PointerRefType.External).Select(p => p.External.FileGuid).ToList();
            List<string> here = Sides.Where(s => listed.Contains(sentry[s])).ToList();
            if (here.Count == 0) continue;
            Need(here.Count == 1, e.Name + ": " + here.Count + " Sentry kits, expected one");
            string side = here[0];
            Built kit = kits.Single(k => k.Name == "Gameplay/Kits/" + side + "Juggernaut");
            Built b = Append(e, "SoldierCustomization", new List<Built> { kit }, bases, names);
            int after = ((IList)Get(b.Asset.RootObject, "SoldierCustomization")).Count;
            Console.WriteLine("  {0}: {1} -> {2}", side, after - 1, after);
            sides[side]++;
            files.Add(b);
        }
        foreach (string side in Sides) Need(sides[side] > 0, side + ": no team holds the Juggernaut");
        return files;
    }

    // Protection: the Juggernaut takes DamageFactor of the damage while it holds an elite first weapon and a gadget other than
    // the medical crate and the flare gun.
    const float DamageFactor = 0.05f;
    const string PrefabName = "Gameplay/Characters/Soldiers/MPSoldier_GameplayPrefab", SoldierName = "Gameplay/Characters/Soldiers/MpSoldier";
    const int UnlockOutputId = -1001694132, RecheckEventId = 223744783, ConditionId = 0x6b535a76, FactorOutputId = -1399230854, DamageMultiplierId = -1358903451;
    const int In1Id = 0x0b87d373, In2Id = 0x0b87d370, AndOutputId = 0x0b87df4b;

    static byte[] U32(int value) { return BitConverter.GetBytes(unchecked((uint)value)); }

    // The root object of an asset by its name, as the id that the unlock lists hold.
    static Guid RootId(AssetManager am, string name) {
        EbxAssetEntry e = am.GetEbxEntry(name);
        Need(e != null, name + " not found");
        return Id(am.GetEbx(e).RootObject);
    }

    // The object that an internal reference points to (null for an external one).
    static object Pointed(object pointer) {
        PointerRef p = (PointerRef)pointer;
        return p.Type == PointerRefType.Internal ? p.Internal : null;
    }

    // The stored value of an internal reference: the object's number + 1.
    static uint PointerTo(List<object> objects, object target) {
        int i = objects.FindIndex(o => Object.ReferenceEquals(o, target));
        Need(i >= 0, "the object is not in the file");
        return (uint)(i + 1);
    }

    static object ClassNamed(IList classes, string name) {
        object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == name);
        Need(type != null, "no type description for " + name);
        return type;
    }

    // Where a field lies inside an element of an array of structs: its DataOffset (FieldAt gives DataOffset - 8).
    static int ElementAt(IList classes, IList fields, object type, string name) { return FieldAt(classes, fields, type, name) + 8; }

    // The class of the elements of an array: the array's own class (Arrays[n][2]) has a field member whose ClassRef is the element class.
    static int ElementClass(IList classes, IList fields, int arrayClass) {
        dynamic arr = classes[arrayClass];
        for (int i = 0; i < (int)arr.FieldCount; i++) {
            dynamic f = fields[(int)arr.FieldIndex + i];
            if ((string)f.Name == "member") return (int)f.ClassRef;
        }
        throw new InvalidDataException("no member field in the array class " + (string)arr.Name);
    }

    // The elements of an array of structs, checked against the class name and the count that Frosty reads.
    static List<byte[]> StructElements(Ebx file, IList classes, IList fields, int array, string className, int count, out int size) {
        int element = ElementClass(classes, fields, (int)file.Arrays[array][2]);
        Need(file.ClassName(element) == className, "the array is not of " + className + " but of " + file.ClassName(element));
        size = file.ClassSize(element);
        List<byte[]> list = file.Elements(array, size);
        Need(list.Count == count, className + " array has " + list.Count + " elements, Frosty has " + count);
        return list;
    }

    // True if the connection goes from an object of one class to an object of another, with these flags.
    static bool Connects(object item, string sourceType, string targetType, int flags) {
        object s = Pointed(Get(item, "Source")), t = Pointed(Get(item, "Target"));
        return s != null && t != null && s.GetType().Name == sourceType && t.GetType().Name == targetType && Convert.ToInt32(Get(item, "Flags")) == flags;
    }

    // The stored bytes of a connection must hold the same objects and field ids that Frosty reads.
    static void CheckRecord(byte[] stored, int source, int target, int sourceField, int targetField, object item, List<object> objects) {
        Need(BitConverter.ToUInt32(stored, source) == PointerTo(objects, Pointed(Get(item, "Source"))), "Source at its place is not the one Frosty reads");
        Need(BitConverter.ToUInt32(stored, target) == PointerTo(objects, Pointed(Get(item, "Target"))), "Target at its place is not the one Frosty reads");
        Need(BitConverter.ToInt32(stored, sourceField) == Convert.ToInt32(Get(item, "SourceFieldId")), "SourceFieldId at its place is not the one Frosty reads");
        Need(BitConverter.ToInt32(stored, targetField) == Convert.ToInt32(Get(item, "TargetFieldId")), "TargetFieldId at its place is not the one Frosty reads");
    }

    static bool OfFile(PointerRef p, Guid file) { return p != null && p.Type == PointerRefType.External && p.External.FileGuid == file; }

    // The health of the soldier takes DamageFactor of the damage while an elite first weapon and another gadget are in hand. In the
    // prefab: two new unlocks (the weapons and the gadgets), an AND of them, a new float (the factor), the connections between them
    // and the interface that exposes DamageMultiplier.
    static Built Prefab(AssetManager am, List<FrostyMod> bases, List<string> names) {
        EbxAssetEntry entry = am.GetEbxEntry(PrefabName);
        Need(entry != null, PrefabName + " not found");
        byte[] original = Current(entry, bases, names);
        IList classes, fields;
        EbxAsset before = Parse(original, out classes, out fields);
        List<object> objects = before.Objects.ToList();
        object root = before.RootObject;
        int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, root));
        Need(rootIndex >= 0, PrefabName + ": root object not found");
        Ebx file = new Ebx(original);
        List<int> starts = file.ObjectStarts();
        Need(starts.Count == objects.Count + 1, PrefabName + ": object starts: " + starts.Count + ", objects: " + objects.Count);

        // The samples: the unlock of the Maxim and the Villar Perosa field kits, the first float, the one interface.
        Guid maxim = RootId(am, "Gameplay/Weapons/FieldKits/ArmoredLMG/U_MaximMG0815"), villar = RootId(am, "Gameplay/Weapons/FieldKits/VillarPerosa/U_VillarPerosa");
        var unlocks = new List<int>();
        for (int i = 0; i < objects.Count; i++) {
            if (objects[i].GetType().Name != "UnlockEntityData") continue;
            IList ids = (IList)Get(objects[i], "UnlockGuids");
            if (ids.Count == 2 && (Guid)ids[0] == maxim && (Guid)ids[1] == villar) unlocks.Add(i);
        }
        Need(unlocks.Count == 1, PrefabName + ": expected one unlock with the two field kits, found " + unlocks.Count);
        int sampleUnlock = unlocks[0];
        Console.WriteLine("  unlock sample: object {0}", sampleUnlock);
        int sampleFloat = objects.FindIndex(o => o.GetType().Name == "ConditionalFloatEntityData");
        Need(sampleFloat >= 0, PrefabName + ": no ConditionalFloatEntityData");
        var ifaces = Enumerable.Range(0, objects.Count).Where(i => objects[i].GetType().Name == "InterfaceDescriptorData").ToList();
        Need(ifaces.Count == 1, PrefabName + ": expected one InterfaceDescriptorData, found " + ifaces.Count);
        int iface = ifaces[0];
        Need(((IList)Get(objects[iface], "Fields")).Cast<object>().All(f => Convert.ToInt32(Get(f, "Id")) != DamageMultiplierId), PrefabName + ": the interface has DamageMultiplier already");

        object sample = objects[sampleUnlock];
        Need(Convert.ToString(Get(sample, "Realm")) == "Realm_ClientAndServer", PrefabName + ": the unlock sample is not Realm_ClientAndServer");
        Need(Convert.ToString(Get(sample, "ContextPlayerQueryType")) == "UnlockEntityPlayerQueryType_AllWeaponUnlocks", PrefabName + ": the unlock sample is not AllWeaponUnlocks");
        Need(Convert.ToBoolean(Get(sample, "ContextPlayer")), PrefabName + ": the unlock sample is not ContextPlayer");
        int sampleLogic = FieldPlace(file, starts, sampleUnlock, classes, fields, sample, "Logic");
        Need(file.ReadU32(sampleLogic) == Convert.ToUInt32(Get(sample, "Logic")), PrefabName + ": Logic at its place is not the one Frosty reads");
        uint realm = file.ReadU32(FieldPlace(file, starts, sampleUnlock, classes, fields, sample, "Realm"));
        int sampleGuids = (int)file.ReadU32(FieldPlace(file, starts, sampleUnlock, classes, fields, sample, "UnlockGuids"));

        // The AND of the two unlocks: the connection that feeds the first input of an AND (In1Id) from the unlock output of the sample
        // unlock; its target is the sample AND (the AND with 2 inputs, in the same realm).
        IList props = (IList)Get(root, "PropertyConnections");
        var andLinks = Enumerable.Range(0, props.Count).Where(i => {
            object s = Pointed(Get(props[i], "Source")), t = Pointed(Get(props[i], "Target"));
            return s != null && t != null && s.GetType().Name == "UnlockEntityData" && t.GetType().Name == "AndEntityData"
                && Convert.ToString(Get(t, "Realm")) == "Realm_ClientAndServer" && Convert.ToInt32(Get(t, "InputCount")) == 2
                && Convert.ToInt32(Get(props[i], "TargetFieldId")) == In1Id;
        }).ToList();
        Need(andLinks.Count >= 1, PrefabName + ": no unlock -> AND connection to the first input");
        int andLink = andLinks[0];
        Need(Convert.ToInt32(Get(props[andLink], "SourceFieldId")) == UnlockOutputId, PrefabName + ": the unlock output of the AND connection is not " + UnlockOutputId);
        object sampleAndObject = Pointed(Get(props[andLink], "Target"));
        int sampleAnd = objects.FindIndex(o => Object.ReferenceEquals(o, sampleAndObject));
        Need(sampleAnd >= 0, PrefabName + ": the AND of the connection is not in the file");

        // Four new objects after the last one: the weapon unlock, the gadget unlock, the AND (copies of the samples), the float (factor).
        int unlockA = file.AppendCopy(sampleUnlock);
        int unlockB = file.AppendCopy(sampleUnlock);
        int andNew = file.AppendCopy(sampleAnd);
        int factor = file.AppendCopy(sampleFloat);
        Need(unlockA == objects.Count && unlockB == objects.Count + 1 && andNew == objects.Count + 2 && factor == objects.Count + 3,
            PrefabName + ": new objects are " + unlockA + ", " + unlockB + ", " + andNew + " and " + factor);
        starts = file.ObjectStarts();
        Need(starts.Count == objects.Count + 5, PrefabName + ": object starts after the copies: " + starts.Count);

        // The two new unlocks, both OR: the weapon one holds the elite first weapons (the Maxim, the Raider's club, the main weapons),
        // the gadget one the gadgets except the medical crate and the flare gun. Each has its own array and flags.
        var weaponGuids = new[] { MaximMG, RaiderClub }.Concat(MainWeapons).Select(n => RootId(am, n).ToByteArray()).ToList();
        var gadgetGuids = Gadgets.Where(n => n != MedicBag && n != FlareGun).Select(n => RootId(am, n).ToByteArray()).ToList();
        uint orLogic = Convert.ToUInt32(Enum.Parse(Get(sample, "Logic").GetType(), "UnlockEntityLogic_OR"));
        uint weaponFlags = 0x06000000u | (BitConverter.ToUInt32(NewGuid("flags|juggernaut weapons").ToByteArray(), 0) & 0x1FFFFFFu);
        uint gadgetFlags = 0x06000000u | (BitConverter.ToUInt32(NewGuid("flags|juggernaut gadgets").ToByteArray(), 0) & 0x1FFFFFFu);
        int weaponArray = file.AddArray(sampleGuids, weaponGuids);
        file.WriteBytes(FieldPlace(file, starts, unlockA, classes, fields, sample, "UnlockGuids"), BitConverter.GetBytes((uint)weaponArray));
        file.WriteBytes(FieldPlace(file, starts, unlockA, classes, fields, sample, "Logic"), BitConverter.GetBytes(orLogic));
        file.WriteBytes(FieldPlace(file, starts, unlockA, classes, fields, sample, "Flags"), BitConverter.GetBytes(weaponFlags));
        int gadgetArray = file.AddArray(sampleGuids, gadgetGuids);
        file.WriteBytes(FieldPlace(file, starts, unlockB, classes, fields, sample, "UnlockGuids"), BitConverter.GetBytes((uint)gadgetArray));
        file.WriteBytes(FieldPlace(file, starts, unlockB, classes, fields, sample, "Logic"), BitConverter.GetBytes(orLogic));
        file.WriteBytes(FieldPlace(file, starts, unlockB, classes, fields, sample, "Flags"), BitConverter.GetBytes(gadgetFlags));

        // The new AND: the realm of the unlocks, its own flags; its inputs are set by the connections below.
        object andSample = objects[sampleAnd];
        uint andFlags = 0x18000000u | (BitConverter.ToUInt32(NewGuid("flags|juggernaut and").ToByteArray(), 0) & 0x1FFFFFFu);
        file.WriteBytes(FieldPlace(file, starts, andNew, classes, fields, andSample, "Realm"), BitConverter.GetBytes(realm));
        file.WriteBytes(FieldPlace(file, starts, andNew, classes, fields, andSample, "Flags"), BitConverter.GetBytes(andFlags));

        // The new float: DamageFactor when the condition holds, 1 otherwise; the realm of the unlock.
        object floatSample = objects[sampleFloat];
        uint factorFlags = 0x18000000u | (BitConverter.ToUInt32(NewGuid("flags|juggernaut factor").ToByteArray(), 0) & 0x1FFFFFFu);
        file.WriteBytes(FieldPlace(file, starts, factor, classes, fields, floatSample, "ValueIfTrue"), BitConverter.GetBytes(DamageFactor));
        file.WriteBytes(FieldPlace(file, starts, factor, classes, fields, floatSample, "ValueIfFalse"), BitConverter.GetBytes(1f));
        file.WriteBytes(FieldPlace(file, starts, factor, classes, fields, floatSample, "Realm"), BitConverter.GetBytes(realm));
        file.WriteBytes(FieldPlace(file, starts, factor, classes, fields, floatSample, "Flags"), BitConverter.GetBytes(factorFlags));

        // The root's Objects: the two new objects go to the end of the list.
        int objectsArray = (int)file.ReadU32(FieldPlace(file, starts, rootIndex, classes, fields, root, "Objects"));
        IList rootObjects = (IList)Get(root, "Objects");
        List<byte[]> listed = file.Elements(objectsArray, 4);
        Need(listed.Count == rootObjects.Count, "Objects array has " + listed.Count + " elements, Frosty has " + rootObjects.Count);
        for (int i = 0; i < listed.Count; i++) Need(BitConverter.ToUInt32(listed[i], 0) == PointerTo(objects, Pointed(rootObjects[i])), "Objects entry " + i + " is not the one Frosty reads");
        listed.Add(U32(unlockA + 1));
        listed.Add(U32(unlockB + 1));
        listed.Add(U32(andNew + 1));
        listed.Add(U32(factor + 1));
        file.Replace(objectsArray, listed);

        // The event connection to the unlock (the recheck event): a copy with only its Target changed.
        int eventsArray = (int)file.ReadU32(FieldPlace(file, starts, rootIndex, classes, fields, root, "EventConnections"));
        IList events = (IList)Get(root, "EventConnections");
        int eventSize;
        List<byte[]> eventBytes = StructElements(file, classes, fields, eventsArray, "EventConnection", events.Count, out eventSize);
        int eventTarget = ElementAt(classes, fields, ClassNamed(classes, "EventConnection"), "Target");
        var fromSample = new List<int>();
        for (int i = 0; i < events.Count; i++) if (Object.ReferenceEquals(Pointed(Get(events[i], "Target")), sample)) fromSample.Add(i);
        Need(fromSample.Count == 1, PrefabName + ": expected one event connection to the unlock sample, found " + fromSample.Count);
        int ev = fromSample[0];
        Need(Convert.ToInt32(Get(Get(events[ev], "TargetEvent"), "Id")) == RecheckEventId, PrefabName + ": the event connection to the unlock is not the recheck event");
        Need(BitConverter.ToUInt32(eventBytes[ev], eventTarget) == PointerTo(objects, sample), "EventConnection Target at its place is not the one Frosty reads");
        byte[] evCopyA = (byte[])eventBytes[ev].Clone();
        U32(unlockA + 1).CopyTo(evCopyA, eventTarget);
        byte[] evCopyB = (byte[])eventBytes[ev].Clone();
        U32(unlockB + 1).CopyTo(evCopyB, eventTarget);
        eventBytes.Add(evCopyA);
        eventBytes.Add(evCopyB);
        file.Replace(eventsArray, eventBytes);

        // The property connections: the weapon unlock and the gadget unlock -> the AND (copies of the sample AND link, the second one to
        // In2Id), the AND -> Condition of the new float (a copy of the unlock -> CompareBool record, Flags 1), and the new float ->
        // DamageMultiplier of the interface (a copy of the Or -> interface record, Flags 17).
        int propsArray = (int)file.ReadU32(FieldPlace(file, starts, rootIndex, classes, fields, root, "PropertyConnections"));
        int propSize;
        List<byte[]> propBytes = StructElements(file, classes, fields, propsArray, "PropertyConnection", props.Count, out propSize);
        object propType = ClassNamed(classes, "PropertyConnection");
        int pSource = ElementAt(classes, fields, propType, "Source"), pTarget = ElementAt(classes, fields, propType, "Target");
        int pSourceField = ElementAt(classes, fields, propType, "SourceFieldId"), pTargetField = ElementAt(classes, fields, propType, "TargetFieldId");
        var compare = Enumerable.Range(0, props.Count).Where(i => Connects(props[i], "UnlockEntityData", "CompareBoolEntityData", 1) && Object.ReferenceEquals(Pointed(Get(props[i], "Source")), sample)).ToList();
        Need(compare.Count == 1, PrefabName + ": expected one unlock -> CompareBool record with Flags 1, found " + compare.Count);
        var orLink = Enumerable.Range(0, props.Count).Where(i => Connects(props[i], "OrEntityData", "InterfaceDescriptorData", 17)).ToList();
        Need(orLink.Count == 1, PrefabName + ": expected one Or -> interface record with Flags 17, found " + orLink.Count);
        CheckRecord(propBytes[compare[0]], pSource, pTarget, pSourceField, pTargetField, props[compare[0]], objects);
        CheckRecord(propBytes[orLink[0]], pSource, pTarget, pSourceField, pTargetField, props[orLink[0]], objects);
        CheckRecord(propBytes[andLink], pSource, pTarget, pSourceField, pTargetField, props[andLink], objects);
        Need(Convert.ToInt32(Get(props[compare[0]], "SourceFieldId")) == UnlockOutputId, PrefabName + ": the unlock output of the CompareBool record is not " + UnlockOutputId);
        byte[] andCopyA = (byte[])propBytes[andLink].Clone();
        U32(unlockA + 1).CopyTo(andCopyA, pSource);
        U32(andNew + 1).CopyTo(andCopyA, pTarget);
        byte[] andCopyB = (byte[])propBytes[andLink].Clone();
        U32(unlockB + 1).CopyTo(andCopyB, pSource);
        U32(andNew + 1).CopyTo(andCopyB, pTarget);
        U32(In2Id).CopyTo(andCopyB, pTargetField);
        byte[] conditionCopy = (byte[])propBytes[compare[0]].Clone();
        U32(andNew + 1).CopyTo(conditionCopy, pSource);
        U32(AndOutputId).CopyTo(conditionCopy, pSourceField);
        U32(factor + 1).CopyTo(conditionCopy, pTarget);
        U32(ConditionId).CopyTo(conditionCopy, pTargetField);
        byte[] damageCopy = (byte[])propBytes[orLink[0]].Clone();
        U32(factor + 1).CopyTo(damageCopy, pSource);
        U32(FactorOutputId).CopyTo(damageCopy, pSourceField);
        U32(DamageMultiplierId).CopyTo(damageCopy, pTargetField);
        propBytes.Add(andCopyA);
        propBytes.Add(andCopyB);
        propBytes.Add(conditionCopy);
        propBytes.Add(damageCopy);
        file.Replace(propsArray, propBytes);

        // The interface: a copy of the last source field with an empty value, now with the id DamageMultiplier.
        int fieldsArray = (int)file.ReadU32(FieldPlace(file, starts, iface, classes, fields, objects[iface], "Fields"));
        IList dataFields = (IList)Get(objects[iface], "Fields");
        int fieldSize;
        List<byte[]> fieldBytes = StructElements(file, classes, fields, fieldsArray, "DataField", dataFields.Count, out fieldSize);
        int idAt = ElementAt(classes, fields, ClassNamed(classes, "DataField"), "Id");
        var empty = Enumerable.Range(0, dataFields.Count).Where(i => Convert.ToString(Get(dataFields[i], "AccessType")) == "FieldAccessType_Source" && String.IsNullOrEmpty(Convert.ToString(Get(dataFields[i], "Value")))).ToList();
        Need(empty.Count > 0, PrefabName + ": no source field with an empty value in the interface");
        int lastEmpty = empty[empty.Count - 1];
        Need(BitConverter.ToInt32(fieldBytes[lastEmpty], idAt) == Convert.ToInt32(Get(dataFields[lastEmpty], "Id")), "DataField Id at its place is not the one Frosty reads");
        byte[] fieldCopy = (byte[])fieldBytes[lastEmpty].Clone();
        U32(DamageMultiplierId).CopyTo(fieldCopy, idAt);
        fieldBytes.Add(fieldCopy);
        file.Replace(fieldsArray, fieldBytes);

        byte[] patched = file.Save();
        EbxAsset result = Read(patched);
        List<object> after = result.Objects.ToList();
        Need(after.Count == objects.Count + 4, PrefabName + ": object count is " + after.Count + ", expected " + (objects.Count + 4));
        Need(after.FindIndex(o => Object.ReferenceEquals(o, result.RootObject)) == rootIndex, PrefabName + ": root object moved");
        Need(result.FileGuid == before.FileGuid, PrefabName + ": the file guid changed");

        // Nothing old changed; the new values are only in the new objects and in the new ends of the lists.
        Dictionary<string, string> was = Values(before), now = Values(result);
        var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).ToList();
        Need(changed.Count == 0, PrefabName + ": old values changed: " + String.Join(", ", changed.Take(5).ToArray()));
        string[] allowed = {
            "o" + unlockA + ".", "o" + unlockB + ".", "o" + andNew + ".", "o" + factor + ".", "o" + rootIndex + ".Objects[", "o" + rootIndex + ".EventConnections[",
            "o" + rootIndex + ".PropertyConnections[", "o" + iface + ".Fields[",
        };
        foreach (string added in now.Keys.Where(key => !was.ContainsKey(key)))
            Need(allowed.Any(p => added.StartsWith(p, StringComparison.Ordinal)), PrefabName + ": unexpected new value: " + added);

        // The new values, read back by Frosty.
        object nuA = after[unlockA], nuB = after[unlockB], nAnd = after[andNew], nf = after[factor];
        Need(Convert.ToString(Get(nuA, "Logic")) == "UnlockEntityLogic_OR", PrefabName + ": the weapon unlock Logic is " + Convert.ToString(Get(nuA, "Logic")));
        Need(Convert.ToUInt32(Get(nuA, "Flags")) == weaponFlags, PrefabName + ": the weapon unlock Flags differ");
        IList guidsA = (IList)Get(nuA, "UnlockGuids");
        Need(guidsA.Count == weaponGuids.Count && Enumerable.Range(0, guidsA.Count).All(k => (Guid)guidsA[k] == new Guid(weaponGuids[k])), PrefabName + ": the weapon unlock guids differ");
        Need(Convert.ToString(Get(nuA, "Realm")) == "Realm_ClientAndServer", PrefabName + ": the weapon unlock Realm differs");
        Need(Convert.ToString(Get(nuB, "Logic")) == "UnlockEntityLogic_OR", PrefabName + ": the gadget unlock Logic is " + Convert.ToString(Get(nuB, "Logic")));
        Need(Convert.ToUInt32(Get(nuB, "Flags")) == gadgetFlags, PrefabName + ": the gadget unlock Flags differ");
        IList guidsB = (IList)Get(nuB, "UnlockGuids");
        Need(guidsB.Count == gadgetGuids.Count && Enumerable.Range(0, guidsB.Count).All(k => (Guid)guidsB[k] == new Guid(gadgetGuids[k])), PrefabName + ": the gadget unlock guids differ");
        Need(Convert.ToString(Get(nuB, "Realm")) == "Realm_ClientAndServer", PrefabName + ": the gadget unlock Realm differs");
        Need(Convert.ToString(Get(nAnd, "Realm")) == "Realm_ClientAndServer", PrefabName + ": the new AND Realm differs");
        Need(Convert.ToInt32(Get(nAnd, "InputCount")) == 2, PrefabName + ": the new AND InputCount is " + Convert.ToString(Get(nAnd, "InputCount")));
        Need(Convert.ToUInt32(Get(nAnd, "Flags")) == andFlags, PrefabName + ": the new AND Flags differ");
        Need(Convert.ToSingle(Get(nf, "ValueIfTrue")) == DamageFactor, PrefabName + ": the new float ValueIfTrue is " + Convert.ToString(Get(nf, "ValueIfTrue")));
        Need(Convert.ToSingle(Get(nf, "ValueIfFalse")) == 1f, PrefabName + ": the new float ValueIfFalse is " + Convert.ToString(Get(nf, "ValueIfFalse")));
        Need(Convert.ToUInt32(Get(nf, "Flags")) == factorFlags, PrefabName + ": the new float Flags differ");
        Need(Convert.ToString(Get(nf, "Realm")) == "Realm_ClientAndServer", PrefabName + ": the new float Realm differs");
        IList ro = (IList)Get(result.RootObject, "Objects");
        Need(ro.Count == rootObjects.Count + 4 && Object.ReferenceEquals(Pointed(ro[ro.Count - 4]), nuA) && Object.ReferenceEquals(Pointed(ro[ro.Count - 3]), nuB)
            && Object.ReferenceEquals(Pointed(ro[ro.Count - 2]), nAnd) && Object.ReferenceEquals(Pointed(ro[ro.Count - 1]), nf), PrefabName + ": the root Objects do not end with the four new objects");
        IList evAfter = (IList)Get(result.RootObject, "EventConnections");
        Need(evAfter.Count == events.Count + 2 && Object.ReferenceEquals(Pointed(Get(evAfter[evAfter.Count - 2], "Target")), nuA)
            && Object.ReferenceEquals(Pointed(Get(evAfter[evAfter.Count - 1], "Target")), nuB), PrefabName + ": the new event connections are wrong");
        IList propAfter = (IList)Get(result.RootObject, "PropertyConnections");
        Need(propAfter.Count == props.Count + 4, PrefabName + ": property connections did not grow by four");
        object pa = propAfter[propAfter.Count - 4], pb = propAfter[propAfter.Count - 3], pc = propAfter[propAfter.Count - 2], pd = propAfter[propAfter.Count - 1];
        Need(Object.ReferenceEquals(Pointed(Get(pa, "Source")), nuA) && Object.ReferenceEquals(Pointed(Get(pa, "Target")), nAnd) && Convert.ToInt32(Get(pa, "SourceFieldId")) == UnlockOutputId && Convert.ToInt32(Get(pa, "TargetFieldId")) == In1Id, PrefabName + ": the weapon unlock -> AND connection is wrong");
        Need(Object.ReferenceEquals(Pointed(Get(pb, "Source")), nuB) && Object.ReferenceEquals(Pointed(Get(pb, "Target")), nAnd) && Convert.ToInt32(Get(pb, "SourceFieldId")) == UnlockOutputId && Convert.ToInt32(Get(pb, "TargetFieldId")) == In2Id, PrefabName + ": the gadget unlock -> AND connection is wrong");
        Need(Object.ReferenceEquals(Pointed(Get(pc, "Source")), nAnd) && Object.ReferenceEquals(Pointed(Get(pc, "Target")), nf) && Convert.ToInt32(Get(pc, "SourceFieldId")) == AndOutputId && Convert.ToInt32(Get(pc, "TargetFieldId")) == ConditionId && Convert.ToInt32(Get(pc, "Flags")) == 1, PrefabName + ": the AND -> Condition connection is wrong");
        Need(Object.ReferenceEquals(Pointed(Get(pd, "Source")), nf) && Convert.ToInt32(Get(pd, "SourceFieldId")) == FactorOutputId && Convert.ToInt32(Get(pd, "TargetFieldId")) == DamageMultiplierId && Convert.ToInt32(Get(pd, "Flags")) == 17, PrefabName + ": the factor -> DamageMultiplier connection is wrong");
        IList fieldsAfter = (IList)Get(after[iface], "Fields");
        object lastField = fieldsAfter[fieldsAfter.Count - 1];
        Need(fieldsAfter.Count == dataFields.Count + 1 && Convert.ToInt32(Get(lastField, "Id")) == DamageMultiplierId && Convert.ToString(Get(lastField, "AccessType")) == "FieldAccessType_Source", PrefabName + ": the interface does not end with DamageMultiplier");
        Console.WriteLine("  {0}: +4 objects, {1} new values", PrefabName, now.Count - was.Count);
        return new Built { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid, Name = entry.Name, Root = Id(result.RootObject) };
    }

    // The soldier: the damage multiplier comes from the prefab's output (the reference to the prefab) instead of the constant 1.
    // Only the Source of that one connection changes.
    static Built Soldier(AssetManager am, List<FrostyMod> bases, List<string> names, Guid prefab) {
        EbxAssetEntry entry = am.GetEbxEntry(SoldierName);
        Need(entry != null, SoldierName + " not found");
        byte[] original = Current(entry, bases, names);
        IList classes, fields;
        EbxAsset before = Parse(original, out classes, out fields);
        List<object> objects = before.Objects.ToList();
        object root = before.RootObject;
        int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, root));
        Need(rootIndex >= 0, SoldierName + ": root object not found");
        Ebx file = new Ebx(original);
        List<int> starts = file.ObjectStarts();
        Need(starts.Count == objects.Count + 1, SoldierName + ": object starts: " + starts.Count + ", objects: " + objects.Count);

        var refs = Enumerable.Range(0, objects.Count).Where(i => objects[i].GetType().Name == "LogicPrefabReferenceObjectData" && OfFile((PointerRef)Get(objects[i], "Blueprint"), prefab)).ToList();
        Need(refs.Count == 1, SoldierName + ": expected one reference to the prefab, found " + refs.Count);
        int reference = refs[0];

        IList props = (IList)Get(root, "PropertyConnections");
        var damage = Enumerable.Range(0, props.Count).Where(i => {
            object t = Pointed(Get(props[i], "Target"));
            return t != null && t.GetType().Name == "BFSoldierHealthComponentData" && Convert.ToInt32(Get(props[i], "TargetFieldId")) == DamageMultiplierId;
        }).ToList();
        Need(damage.Count == 1, SoldierName + ": expected one connection of DamageMultiplier, found " + damage.Count);
        int link = damage[0];
        object source = Pointed(Get(props[link], "Source"));
        Need(source != null && source.GetType().Name == "LogicPrefabReferenceObjectData", SoldierName + ": the source of DamageMultiplier is not a reference");
        Need(Convert.ToInt32(Get(props[link], "SourceFieldId")) == DamageMultiplierId, SoldierName + ": the source field of DamageMultiplier is not DamageMultiplier");

        int propsArray = (int)file.ReadU32(FieldPlace(file, starts, rootIndex, classes, fields, root, "PropertyConnections"));
        int size;
        List<byte[]> bytes = StructElements(file, classes, fields, propsArray, "PropertyConnection", props.Count, out size);
        object propType = ClassNamed(classes, "PropertyConnection");
        int sourceAt = ElementAt(classes, fields, propType, "Source");
        CheckRecord(bytes[link], sourceAt, ElementAt(classes, fields, propType, "Target"), ElementAt(classes, fields, propType, "SourceFieldId"), ElementAt(classes, fields, propType, "TargetFieldId"), props[link], objects);
        byte[] changedRecord = (byte[])bytes[link].Clone();
        U32(reference + 1).CopyTo(changedRecord, sourceAt);
        file.SetElement(propsArray, link, changedRecord);

        byte[] patched = file.Save();
        EbxAsset result = Read(patched);
        List<object> after = result.Objects.ToList();
        Need(after.Count == objects.Count, SoldierName + ": object count changed");
        Need(after.FindIndex(o => Object.ReferenceEquals(o, result.RootObject)) == rootIndex, SoldierName + ": root object moved");
        Need(result.FileGuid == before.FileGuid, SoldierName + ": the file guid changed");
        Dictionary<string, string> was = Values(before), now = Values(result);
        string key = "o" + rootIndex + ".PropertyConnections[" + link + "].Source";
        var diff = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).ToList();
        Need(diff.Count == 1 && diff[0] == key, SoldierName + ": changed values are " + String.Join(", ", diff.Take(5).ToArray()));
        Need(now.Count == was.Count, SoldierName + ": the number of values changed");
        Need(now[key] == "int " + reference, SoldierName + ": the new Source is " + now[key]);
        Console.WriteLine("  {0}: 1 change", SoldierName);
        return new Built { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid, Name = entry.Name, Root = Id(result.RootObject) };
    }

    // The name of the new class in Russian: the localization plugin registers its text handler (the same way as in Apply.cs), then the string is added.
    static void Text(string frosty, string game) {
        try { Config.AddGame(ProfilesLibrary.ProfileName, game); } catch (Exception) { }
        foreach (object scope in Enum.GetValues(typeof(ConfigScope)))
            try { Config.Add("Language", "Russian", (ConfigScope)scope, ProfilesLibrary.ProfileName); } catch (Exception) { }
        Assembly plugin = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "FsLocalizationPlugin");
        string textPath = Path.Combine(Path.Combine(frosty, "Plugins"), "FsLocalizationPlugin.dll");
        if (plugin == null && File.Exists(textPath)) plugin = Assembly.LoadFrom(textPath);
        Need(plugin != null, "FsLocalizationPlugin not found");
        MethodInfo define = typeof(PluginManager).GetMethod("LoadDefinitionsFromAssembly", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (object kind in Enum.GetValues(define.GetParameters()[0].ParameterType)) define.Invoke(App.PluginManager, new object[] { kind, plugin });
        Need(App.PluginManager.GetCustomHandler("FsUITextDatabase") != null, "text handler is not registered");
        dynamic db = Activator.CreateInstance(plugin.GetType("FsLocalizationPlugin.FsLocalizationStringDatabase"));
        db.Initialize();
        string sentry = (string)db.GetString("ID_M_SENTRY");
        Need(!String.IsNullOrEmpty(sentry), "ID_M_SENTRY has no text");
        Console.WriteLine("ID_M_SENTRY: {0}", sentry);
        uint id = db.AddString(NameId, NameText);
        Need((string)db.GetString(id) == NameText, "the new name does not read back");
        Need((string)db.GetString("ID_P_WNAME_C96") == "C96", "the Russian language did not load");
        Console.WriteLine("text: {0:x8} = {1}", id, NameText);
    }

    const string NameId = "ID_M_JUGGERNAUT", NameText = "ДЖАГГЕРНАУТ";

    internal static void Run(string[] args) {
        Load(args[1]);
        Console.WriteLine("loaded");
        Text(args[0], args[1]);
        AssetManager am = App.AssetManager;
        List<Built> kits = Kits(am);
        Console.WriteLine("kits: {0}", kits.Count);
        var names = args.Skip(3).Select(Path.GetFileName).ToList();
        var bases = args.Skip(3).Select(f => new FrostyMod(Path.GetFullPath(f))).ToList();
        List<Built> registries = Registries(am, bases, names, kits);
        Console.WriteLine("registries: {0}", registries.Count);
        List<Built> teams = Teams(am, bases, names, kits);
        Console.WriteLine("teams: {0}", teams.Count);

        // the 12 new files are added to the game's list of assets, with the bundles of their Sentry; the changed lists are modified
        var sourceBundles = new List<int>();
        for (int i = 0; i < kits.Count; i++) {
            sourceBundles.Add(kits[i].Entry.Bundles.Count());
            kits[i].Entry = am.AddEbx(kits[i].Name, kits[i].Asset, kits[i].Entry.Bundles.ToArray());
        }
        Built prefab = Prefab(am, bases, names);
        Built soldier = Soldier(am, bases, names, prefab.Entry.Guid);
        Console.WriteLine("protection: MPSoldier_GameplayPrefab +4 objects, MpSoldier 1 change, factor {0}", DamageFactor.ToString(CultureInfo.InvariantCulture));
        var changed = registries.Concat(teams).Concat(new[] { prefab, soldier }).ToList();
        foreach (Built b in changed) am.ModifyEbx(b.Entry.Name, b.Asset);
        var files = new List<Built>(kits);
        files.AddRange(changed);

        string path = Path.GetFullPath(args[2]);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        ModSettings settings = new ModSettings { Title = "BF1 Juggernaut", Author = "local", Category = "Gameplay", Version = "1.2",
            Description = "A new class, the Juggernaut: a copy of each side's Sentry with gadgets, melee weapons and a set of perks to choose, offers the weapons of the other elite classes, and takes 20 times less damage than the Sentry while it holds an elite first weapon and a gadget other than the medical crate and the flare gun." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, files);

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == files.Count + 1, "mod holds unexpected resources: " + stored.Count);
        Need(stored.Count(r => r.HasHandler && r.Name.Contains("fs_ru_loc")) == 1, "the text resource is not in the mod");
        foreach (Built b in files) {
            var held = stored.Single(r => String.Equals(r.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(held);
            using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(b.Patched), "stored bytes differ for " + b.Entry.Name);
            Need(held.Sha1 == Utils.GenerateSha1(blob) && held.Size == b.Patched.Length, "resource record is wrong for " + b.Entry.Name);
        }
        for (int i = 0; i < kits.Count; i++) {
            var held = stored.Single(r => String.Equals(r.Name, kits[i].Entry.Name, StringComparison.OrdinalIgnoreCase));
            Need(held.IsAdded && held.AddedBundles.Count() == sourceBundles[i], "a new file has the wrong bundles: " + kits[i].Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, text, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }

    // Where a field of a class starts in the data of an object: its DataOffset minus 8 (the class has alignment 4).
    // Fields of the base class (an Inherited field whose ClassRef is the base's index) are looked up in the base class.
    static int FieldAt(IList classes, IList fields, object type, string name) {
        dynamic c = type;
        for (int i = 0; i < (int)c.FieldCount; i++) {
            dynamic f = fields[(int)c.FieldIndex + i];
            if ((string)f.Name == name) return (int)f.DataOffset - 8;
        }
        for (int i = 0; i < (int)c.FieldCount; i++) {
            dynamic f = fields[(int)c.FieldIndex + i];
            if (f.DebugType.ToString() == "Inherited") return FieldAt(classes, fields, classes[(int)f.ClassRef], name);
        }
        throw new InvalidDataException("no field " + name + " in " + (string)c.Name + " or its base classes");
    }
}
}
