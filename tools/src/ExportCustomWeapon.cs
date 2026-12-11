// Trial of a custom weapon: a copy of the C96 with its own name in the menu, a 20-round magazine and 600 rounds a minute.
// New files: blueprint .../MauserC96/CustomC96 and unlock .../MauserC96/U_CustomC96. In the ORIGINAL bytes. Usage:
//   ExportCustomWeapon.exe <frostyEditorDir> <gameDir> <out.fbmod> [earlier.fbmod ...]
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

namespace ExportCustomWeapon {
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


    // Version 1.0 also had the campaign M1903 (silenced, scope), SMLE scope, long-range Gewehr 98, Martini-Henry and
    // Gewehr M.95, hero C96 and burst Automatico; seen in game on 10 December 2026, the player kept only this one.
    static readonly string[] Slots = { "ID_M_SOLDIER_PRIMARY", "ID_M_SOLDIER_SECONDARY" };

    static string Short(AssetManager am, PointerRef p) { EbxAssetEntry e = am.GetEbxEntry(p.External.FileGuid); return e == null ? "?" : e.Filename; }


    // The C96 is copied: the blueprint and the unlock get new files, new root objects and new names; the originals stay.
    const string SourceBlueprint = "Gameplay/Weapons/SideArms/MauserC96/MauserC96";
    const string SourceUnlock = "Gameplay/Weapons/SideArms/MauserC96/U_MauserC96";
    const string NewBlueprint = "Gameplay/Weapons/SideArms/MauserC96/CustomC96";
    const string NewUnlock = "Gameplay/Weapons/SideArms/MauserC96/U_CustomC96";
    static readonly Guid BlueprintFile = new Guid("d1cf86ad-6afa-43da-932e-680a376c4ed4");
    static readonly Guid BlueprintRoot = new Guid("4e904b4a-74d9-4d04-a1d0-b33d13e9b478");
    static readonly Guid UnlockFile = new Guid("aec94332-0beb-4f74-b5d9-9835647a4c47");
    static readonly Guid UnlockRoot = new Guid("1ce8939f-1e5c-41db-96a2-a91378ff312f");
    const uint NewIdentifier = 1496726800u, NewWeaponIdentifier = 2685952390u;
    const int Magazine = 20;
    const float Rate = 600f;
    const string NameId = "ID_P_WNAME_CUSTOMC96", NameText = "C96 \u041e\u0441\u043e\u0431\u044b\u0439";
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

    static object GetOrNull(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(o, null);
    }

    // Where each setting lives: the ammo block or the fire logic block of the weapon's firing functions.
    static List<object> Blocks(EbxAsset asset, string part) {
        var list = new List<object>();
        foreach (object o in asset.Objects) {
            object inner = GetOrNull(o, part);
            if (inner != null) list.Add(inner);
            if (part == "Ammo" && GetOrNull(o, "MagazineCapacity") != null) list.Add(o);   // magazine modifiers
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
                    bool isFloat = GetOrNull(group.First(), name) is float;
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
                            changed = Enumerable.Range(0, after.Count).Where(i => Text(GetOrNull(after[i], name)) == expected).ToList();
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

    // The new blueprint: the C96 blueprint in the game's bytes, with 20 rounds, 600 rounds a minute, its own name, file guid and root id.
    static Built Blueprint(AssetManager am) {
        EbxAssetEntry entry = am.GetEbxEntry(SourceBlueprint);
        Need(am.GetEbxEntry(NewBlueprint) == null && am.GetEbxEntry(BlueprintFile) == null, "the new blueprint already exists in the game");
        byte[] original = Current(entry, new List<FrostyMod>(), new List<string>());
        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();
        PatchPart(original, patched, written, "Ammo", new[] { "MagazineCapacity" }, Magazine);
        PatchPart(original, patched, written, "FireLogic", new[] { "RateOfFire", "RateOfFireForBurst" }, Rate);
        Ebx file = new Ebx(patched);
        Need(file.FileGuid == entry.Guid, "file guid differs from the entry");
        Guid root = Id(Read(original).RootObject);
        file.ReplaceInData(root.ToByteArray(), BlueprintRoot.ToByteArray());
        file.ReplaceString(SourceBlueprint, NewBlueprint);
        file.FileGuid = BlueprintFile;
        byte[] result = file.Save();

        EbxAsset before = Read(original);
        EbxAsset after = Read(result);
        Need(after.FileGuid == BlueprintFile && Id(after.RootObject) == BlueprintRoot, "new guids are not in the file");
        Need(Convert.ToString(Get(after.RootObject, "Name")) == NewBlueprint, "name is not " + NewBlueprint);
        Need(before.Objects.Count() == after.Objects.Count(), "object count differs");
        Dictionary<string, string> was = Values(before), now = Values(after);
        var keys = was.Keys.Union(now.Keys)
            .Where(k => !was.ContainsKey(k) || !now.ContainsKey(k) || was[k] != now[k])
            .OrderBy(k => k, StringComparer.Ordinal).ToList();
        foreach (string k in keys) {
            string a = was.ContainsKey(k) ? was[k] : "(none)";
            string b = now.ContainsKey(k) ? now[k] : "(none)";
            Console.WriteLine("  blueprint {0}: {1} -> {2}", k, a, b);
            Need(k == "o0.Name" || k.EndsWith(".MagazineCapacity") || k.EndsWith(".RateOfFire") || k.EndsWith(".RateOfFireForBurst"), "unexpected change: " + k);
        }
        return new Built { Entry = entry, Patched = result, Asset = after, File = BlueprintFile };
    }

    // The new unlock: the C96 unlock in the game's bytes, with its own name, ids and file guid, pointing to the new blueprint.
    static Built Unlock(AssetManager am, Guid sourceBlueprintFile) {
        EbxAssetEntry entry = am.GetEbxEntry(SourceUnlock);
        Need(am.GetEbxEntry(NewUnlock) == null && am.GetEbxEntry(UnlockFile) == null, "the new unlock already exists in the game");
        int checkedCount = 0;
        foreach (var e in am.EnumerateEbx().Where(x => x.Type == "SoldierWeaponUnlockAsset")) {
            object root = am.GetEbx(e).RootObject;
            uint identifier = Convert.ToUInt32(Get(root, "Identifier")), weapon = Convert.ToUInt32(Get(root, "WeaponIdentifier"));
            Need(identifier != NewIdentifier && weapon != NewWeaponIdentifier, "the new ids are already used by " + e.Name);
            checkedCount++;
        }
        Console.WriteLine("unlocks checked: {0}", checkedCount);

        byte[] original = Current(entry, new List<FrostyMod>(), new List<string>());
        EbxAsset before = Read(original);
        uint oldId = Convert.ToUInt32(Get(before.RootObject, "Identifier"));
        uint oldWeapon = Convert.ToUInt32(Get(before.RootObject, "WeaponIdentifier"));
        Ebx file = new Ebx(original);
        Need(file.ReplaceImports(sourceBlueprintFile, BlueprintFile, BlueprintRoot) == 1, "expected one reference to the blueprint");
        file.ReplaceInData(Id(before.RootObject).ToByteArray(), UnlockRoot.ToByteArray());
        file.ReplaceInData(BitConverter.GetBytes(oldId), BitConverter.GetBytes(NewIdentifier));
        file.ReplaceInData(BitConverter.GetBytes(oldWeapon), BitConverter.GetBytes(NewWeaponIdentifier));
        file.ReplaceString(SourceUnlock, NewUnlock);
        file.ReplaceString("U_MauserC96", "U_CustomC96");
        file.FileGuid = UnlockFile;
        byte[] result = file.Save();

        EbxAsset after = Read(result);
        Need(after.FileGuid == UnlockFile && Id(after.RootObject) == UnlockRoot, "new guids are not in the file");
        Need(before.Objects.Count() == after.Objects.Count(), "object count differs");
        Dictionary<string, string> was = Values(before), now = Values(after);
        var expected = new Dictionary<string, string> {
            { "o0.Name", NewUnlock },
            { "o0.DebugUnlockId", "U_CustomC96" },
            { "o0.Identifier", NewIdentifier.ToString(CultureInfo.InvariantCulture) },
            { "o0.WeaponIdentifier", NewWeaponIdentifier.ToString(CultureInfo.InvariantCulture) },
            { "o0.NonStreamedBlueprint", "ext " + BlueprintFile + " " + BlueprintRoot },
        };
        var keys = was.Keys.Union(now.Keys)
            .Where(k => !was.ContainsKey(k) || !now.ContainsKey(k) || was[k] != now[k])
            .OrderBy(k => k, StringComparer.Ordinal).ToList();
        foreach (string k in keys) {
            string a = was.ContainsKey(k) ? was[k] : "(none)";
            string b = now.ContainsKey(k) ? now[k] : "(none)";
            Console.WriteLine("  unlock {0}: {1} -> {2}", k, a, b);
            Need(expected.ContainsKey(k), "unexpected change: " + k);
        }
        foreach (var pair in expected)
            Need(now.ContainsKey(pair.Key) && now[pair.Key] == pair.Value, "value of " + pair.Key + " is " + (now.ContainsKey(pair.Key) ? now[pair.Key] : "(none)") + ", not " + pair.Value);
        return new Built { Entry = entry, Patched = result, Asset = after, File = UnlockFile };
    }

    // Each list in prefixes grew by one external reference at its end (the new unlock); nothing else of the file changed.
    static void CheckAppended(string what, List<string> prefixes, Dictionary<string, string> was, Dictionary<string, string> now) {
        var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).Concat(now.Keys.Where(k => !was.ContainsKey(k))).ToList();
        string outside = changed.FirstOrDefault(k => !prefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal)));
        Need(outside == null, what + ": a value outside the changed lists changed: " + outside);
        foreach (string prefix in prefixes) {
            var old = was.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            foreach (string k in old) Need(now.ContainsKey(k) && now[k] == was[k], what + ": an old entry changed: " + k);
            Need(now.Keys.Count(k => k.StartsWith(prefix, StringComparison.Ordinal)) == old.Count + 1, what + ": the list did not grow by one: " + prefix);
            string last = prefix + old.Count + "]";
            Need(now.ContainsKey(last) && now[last] == "ext " + UnlockFile + " " + UnlockRoot, what + ": the new entry is " + (now.ContainsKey(last) ? now[last] : "(none)"));
        }
    }

    // Adds the new unlock to the end of the Objects list of the two network registries that list the source unlock.
    static List<Built> Registries(AssetManager am, List<FrostyMod> bases, List<string> names, Guid sourceUnlockFile) {
        EbxAssetEntry source = am.GetEbxEntry(SourceUnlock);
        var targets = new List<EbxAssetEntry>();
        foreach (EbxAssetEntry e in am.EnumerateEbx().Where(x => x.Type == "NetworkRegistryAsset" && x.Bundles.Intersect(source.Bundles).Any())) {
            IList listed = (IList)Get(am.GetEbx(e).RootObject, "Objects");
            if (listed.Cast<PointerRef>().Any(p => p.Type == PointerRefType.External && p.External.FileGuid == sourceUnlockFile)) targets.Add(e);
        }
        Need(targets.Count == 2, "expected 2 network registries, found " + targets.Count);

        var files = new List<Built>();
        foreach (EbxAssetEntry reg in targets) {
            byte[] original = Current(reg, bases, names);
            EbxAsset before = Read(original);
            Ebx file = new Ebx(original);
            List<object> objects = before.Objects.ToList();
            int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, before.RootObject));
            Need(rootIndex >= 0, reg.Name + ": root object not found");

            IList options = (IList)Get(before.RootObject, "Objects");
            var current = new List<uint>();
            foreach (object o in options) {
                PointerRef p = (PointerRef)o;
                Need(p.Type == PointerRefType.External, reg.Name + ": a list entry is not an external reference");
                current.Add(Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid)));
            }
            var found = new List<int>();
            for (int i = 0; i < file.Arrays.Count; i++) {
                if (file.Arrays[i][1] != current.Count) continue;
                try { var e = file.Elements(i, 4); if (Enumerable.Range(0, e.Count).All(k => BitConverter.ToUInt32(e[k], 0) == current[k])) found.Add(i); } catch (Exception) { }
            }
            Need(found.Count == 1, reg.Name + ": expected one stored Objects list, found " + found.Count);

            var order = new List<uint>(current);
            order.Add(Ebx.External(file.Import(UnlockFile, UnlockRoot)));
            file.Replace(found[0], order.Select(v => BitConverter.GetBytes(v)).ToList());
            byte[] patched = file.Save();

            EbxAsset result = Read(patched);
            List<object> after = result.Objects.ToList();
            Need(after.Count == objects.Count, reg.Name + ": object count changed");
            Need(after.FindIndex(o => Object.ReferenceEquals(o, result.RootObject)) == rootIndex, reg.Name + ": root object moved");
            string prefix = "o" + rootIndex + ".Objects[";
            CheckAppended(reg.Name, new List<string> { prefix }, Values(before), Values(result));
            Console.WriteLine("  {0}: +U_CustomC96 (Objects)", reg.Filename);
            files.Add(new Built { Entry = reg, Patched = patched, Asset = result, File = result.FileGuid });
        }
        return files;
    }

    // Adds the new unlock to the end of the sidearm lists of the ordinary class kits that hold the source unlock.
    static List<Built> Kits(AssetManager am, List<FrostyMod> bases, List<string> names, Guid sourceUnlockFile) {
        var kitRule = new System.Text.RegularExpressions.Regex("^Gameplay/Kits/(USA|UK|UKM|UKG|RUS|OTT|OTM|ITA|GER|FRA|BOL|AHU)(Assault|Medic|Support|Scout|Tanker|Pilot|Cavalry)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var kits = am.EnumerateEbx().Where(e => e.Type == "VeniceSoldierCustomizationAsset" && kitRule.IsMatch(e.Name)).OrderBy(e => e.Name).ToList();
        Need(kits.Count == 84, "expected 84 class kits, found " + kits.Count);

        var files = new List<Built>();
        foreach (EbxAssetEntry kit in kits) {
            byte[] original = Current(kit, bases, names);
            EbxAsset before = Read(original);
            Ebx file = new Ebx(original);
            List<object> objects = before.Objects.ToList();
            var planned = new Dictionary<int, string>();   // index of the changed part -> its slot

            foreach (string slot in Slots) {
                var parts = objects.Where(o => o.GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(o, "UICategorySid")) == slot).ToList();
                Need(parts.Count == 1, kit.Name + ": expected one " + slot + " part, found " + parts.Count);
                IList options = (IList)Get(parts[0], "SelectableUnlocks");
                var current = new List<uint>();
                bool holds = false;
                foreach (object o in options) {
                    PointerRef p = (PointerRef)o;
                    Need(p.Type == PointerRefType.External, kit.Name + ": a list entry is not an external reference");
                    current.Add(Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid)));
                    if (p.External.FileGuid == sourceUnlockFile) holds = true;
                }
                if (!holds) continue;

                var found = new List<int>();
                for (int i = 0; i < file.Arrays.Count; i++) {
                    if (file.Arrays[i][1] != current.Count) continue;
                    try { var e = file.Elements(i, 4); if (Enumerable.Range(0, e.Count).All(k => BitConverter.ToUInt32(e[k], 0) == current[k])) found.Add(i); } catch (Exception) { }
                }
                Need(found.Count == 1, kit.Name + ": expected one stored " + slot + " list, found " + found.Count);

                var order = new List<uint>(current);
                order.Add(Ebx.External(file.Import(UnlockFile, UnlockRoot)));
                file.Replace(found[0], order.Select(v => BitConverter.GetBytes(v)).ToList());
                planned[objects.FindIndex(o => Object.ReferenceEquals(o, parts[0]))] = slot;
            }
            if (planned.Count == 0) continue;
            byte[] patched = file.Save();

            EbxAsset result = Read(patched);
            List<object> after = result.Objects.ToList();
            Need(after.Count == objects.Count, kit.Name + ": object count changed");
            var prefixes = planned.Keys.Select(i => "o" + i + ".SelectableUnlocks[").ToList();
            CheckAppended(kit.Name, prefixes, Values(before), Values(result));
            foreach (var kv in planned) Console.WriteLine("  {0}: +U_CustomC96 ({1})", kit.Filename, kv.Value);
            files.Add(new Built { Entry = kit, Patched = patched, Asset = result, File = result.FileGuid });
        }
        Need(files.Count > 0, "no class kit holds the source unlock");
        return files;
    }

    static List<uint> ItemIdsOf(object o) { return ((IList)Get(o, "ItemIds")).Cast<object>().Select(v => Convert.ToUInt32(v)).ToList(); }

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

    // The new weapon's description in the menu: a copy of the C96 description (the last object of the file) with its own name, id, magazine and rate;
    // it is added to the end of the Items list of the root.
    static Built Metadata(AssetManager am, List<FrostyMod> bases, List<string> names, uint sourceIdentifier) {
        EbxAssetEntry entry = am.GetEbxEntry("UI/Metadata/UIWeaponMetaData");
        Need(entry != null, "UI/Metadata/UIWeaponMetaData not found");
        byte[] original = Current(entry, bases, names);
        IList classes, fields;
        EbxAsset before = Parse(original, out classes, out fields);
        List<object> objects = before.Objects.ToList();
        int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, before.RootObject));
        Need(rootIndex >= 0, "root object not found");

        var weapons = objects.Where(o => o.GetType().Name == "UIWeaponDescription" && ItemIdsOf(o).Contains(sourceIdentifier)).ToList();
        Need(weapons.Count == 1, "expected one UIWeaponDescription with the C96 id, found " + weapons.Count);
        object source = weapons[0];
        int c96 = objects.FindIndex(o => Object.ReferenceEquals(o, source));
        Console.WriteLine("  source description: object {0} {1}", c96, Convert.ToString(Get(source, "Name")));
        Need(objects.All(o => o.GetType().Name != "UIWeaponDescription" || !ItemIdsOf(o).Contains(NewIdentifier)), "the new identifier is already in the menu");

        object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == "UIWeaponDescription");
        Need(type != null, "no type description for UIWeaponDescription");
        Need((int)((dynamic)type).Alignment == 4, "UIWeaponDescription alignment is not 4");
        int offName = FieldAt(classes, fields, type, "Name"), offIds = FieldAt(classes, fields, type, "ItemIds");
        int offMagazine = FieldAt(classes, fields, type, "MagazineCapacity"), offRate = FieldAt(classes, fields, type, "RateOfFire");
        Console.WriteLine("  offsets: Name {0}, ItemIds {1}, MagazineCapacity {2}, RateOfFire {3}", offName, offIds, offMagazine, offRate);

        // Check the offsets against the values Frosty reads from the source object.
        Ebx file = new Ebx(original);
        List<int> starts = file.ObjectStarts();
        Need(starts.Count == objects.Count + 1, "object starts: " + starts.Count + ", objects: " + objects.Count);
        int s = starts[c96];
        string storedName = file.StringAt((int)file.ReadU32(s + offName));
        Need(storedName == Convert.ToString(Get(source, "Name")), "Name at offset is " + storedName + ", Frosty has " + Convert.ToString(Get(source, "Name")));
        uint storedMagazine = file.ReadU32(s + offMagazine);
        Need(storedMagazine == Convert.ToUInt32(Get(source, "MagazineCapacity")), "MagazineCapacity at offset is " + storedMagazine + ", Frosty has " + Convert.ToString(Get(source, "MagazineCapacity")));
        float storedRate = BitConverter.ToSingle(BitConverter.GetBytes(file.ReadU32(s + offRate)), 0);
        Need(storedRate == Convert.ToSingle(Get(source, "RateOfFire")), "RateOfFire at offset is " + storedRate + ", Frosty has " + Convert.ToString(Get(source, "RateOfFire")));
        int a = (int)file.ReadU32(s + offIds);
        List<uint> storedIds = file.Elements(a, 4).Select(e => BitConverter.ToUInt32(e, 0)).ToList();
        Need(storedIds.SequenceEqual(ItemIdsOf(source)), "ItemIds at offset are " + string.Join(",", storedIds) + ", Frosty has " + string.Join(",", ItemIdsOf(source)));

        // The copy goes after the last object; its fields are then replaced.
        int n = file.CopyLastGroupObject(c96);
        Need(n == objects.Count, "new object is " + n + ", expected " + objects.Count);
        int t = file.ObjectStarts()[n];
        file.WriteBytes(t + offName, BitConverter.GetBytes(file.AddString(NameId)));
        file.WriteBytes(t + offIds, BitConverter.GetBytes(file.AddArray(a, new List<byte[]> { BitConverter.GetBytes(NewIdentifier) })));
        file.WriteBytes(t + offMagazine, BitConverter.GetBytes(Magazine));
        file.WriteBytes(t + offRate, BitConverter.GetBytes(Rate));

        // The root's Items: the internal pointer stores the object's number + 1.
        IList rootItems = (IList)Get(before.RootObject, "Items");
        var items = new List<uint>();
        foreach (object o in rootItems) {
            PointerRef p = (PointerRef)o;
            Need(p.Type == PointerRefType.Internal, "an Items entry is not an internal reference");
            int index = objects.FindIndex(x => Object.ReferenceEquals(x, p.Internal));
            Need(index >= 0, "an Items entry points to no object");
            items.Add((uint)(index + 1));
        }
        var found = new List<int>();
        for (int i = 0; i < file.Arrays.Count; i++) {
            if (file.Arrays[i][1] != items.Count) continue;
            try { var e = file.Elements(i, 4); if (Enumerable.Range(0, e.Count).All(k => BitConverter.ToUInt32(e[k], 0) == items[k])) found.Add(i); } catch (Exception) { }
        }
        Need(found.Count == 1, "expected one stored Items list, found " + found.Count);
        var order = new List<byte[]>();
        foreach (uint v in items) order.Add(BitConverter.GetBytes(v));
        order.Add(BitConverter.GetBytes((uint)(n + 1)));
        file.Replace(found[0], order);
        byte[] patched = file.Save();

        EbxAsset result = Read(patched);
        List<object> after = result.Objects.ToList();
        Need(after.Count == objects.Count + 1, "object count is " + after.Count);
        Need(after.FindIndex(o => Object.ReferenceEquals(o, result.RootObject)) == rootIndex, "root object moved");
        Dictionary<string, string> was = Values(before), now = Values(result);
        string itemsPrefix = "o" + rootIndex + ".Items[", newPrefix = "o" + n + ".", sourcePrefix = "o" + c96 + ".";

        var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).ToList();
        Need(changed.Count == 0, "old values changed: " + string.Join(", ", changed.Take(5).ToArray()));
        string itemsLast = itemsPrefix + items.Count + "]";
        foreach (string k in now.Keys.Where(k => !was.ContainsKey(k)))
            Need(k == itemsLast || k.StartsWith(newPrefix, StringComparison.Ordinal), "unexpected new value: " + k);
        Need(now.ContainsKey(itemsLast) && now[itemsLast] == "int " + n, "new Items entry is " + (now.ContainsKey(itemsLast) ? now[itemsLast] : "(none)"));

        var sourceSuffixes = was.Keys.Where(k => k.StartsWith(sourcePrefix, StringComparison.Ordinal)).Select(k => k.Substring(sourcePrefix.Length)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var newSuffixes = now.Keys.Where(k => k.StartsWith(newPrefix, StringComparison.Ordinal)).Select(k => k.Substring(newPrefix.Length)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Need(sourceSuffixes.SequenceEqual(newSuffixes), "the new object has other fields than the C96 description");
        var expected = new Dictionary<string, string> {
            { "Name", NameId },
            { "ItemIds[0]", NewIdentifier.ToString(CultureInfo.InvariantCulture) },
            { "MagazineCapacity", Magazine.ToString(CultureInfo.InvariantCulture) },
            { "RateOfFire", Text(Rate) },
        };
        var differs = new List<string>();
        foreach (string suffix in sourceSuffixes) {
            string want = expected.ContainsKey(suffix) ? expected[suffix] : was[sourcePrefix + suffix];
            if (now[newPrefix + suffix] != want) differs.Add(suffix + " = " + now[newPrefix + suffix] + " (want " + want + ")");
        }
        Need(differs.Count == 0, "the new description differs from the C96 in: " + string.Join("; ", differs.ToArray()));

        Console.WriteLine("  metadata: object {0} {1} ids={2} magazine={3} rate={4}", n, now[newPrefix + "Name"], now[newPrefix + "ItemIds[0]"], now[newPrefix + "MagazineCapacity"], now[newPrefix + "RateOfFire"]);
        return new Built { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid };
    }

    // The name of the new weapon in Russian: the localization plugin registers its text handler (the same way as in Apply.cs), then the string is added.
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
        uint id = db.AddString(NameId, NameText);
        Need((string)db.GetString(id) == NameText, "the new name does not read back");
        Need((string)db.GetString("ID_P_WNAME_C96") == "C96", "the Russian language did not load");
        Console.WriteLine("text: {0:x8} = {1}", id, NameText);
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        Console.WriteLine("loaded");
        Text(args[0], args[1]);
        AssetManager am = App.AssetManager;
        Built blueprint = Blueprint(am);
        Console.WriteLine("blueprint ok");
        Built unlock = Unlock(am, blueprint.Entry.Guid);
        Console.WriteLine("unlock ok");
        var names = args.Skip(3).Select(Path.GetFileName).ToList();
        var bases = args.Skip(3).Select(f => new FrostyMod(Path.GetFullPath(f))).ToList();
        var registries = Registries(am, bases, names, unlock.Entry.Guid);
        var kits = Kits(am, bases, names, unlock.Entry.Guid);
        Console.WriteLine("registries: {0}", registries.Count);
        Console.WriteLine("kits: {0}", kits.Count);
        Built metadata = Metadata(am, bases, names, Convert.ToUInt32(Get(am.GetEbx(am.GetEbxEntry(SourceUnlock)).RootObject, "Identifier")));
        Console.WriteLine("metadata ok");

        // the two new files are added to the game's list of assets; the changed ones are modified
        blueprint.Entry = am.AddEbx(NewBlueprint, blueprint.Asset, blueprint.Entry.Bundles.ToArray());
        unlock.Entry = am.AddEbx(NewUnlock, unlock.Asset, unlock.Entry.Bundles.ToArray());
        var changed = registries.Concat(kits).Concat(new[] { metadata }).ToList();
        foreach (Built b in changed) am.ModifyEbx(b.Entry.Name, b.Asset);
        var files = new List<Built> { blueprint, unlock };
        files.AddRange(changed);

        string path = Path.GetFullPath(args[2]);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        ModSettings settings = new ModSettings { Title = "BF1 Custom C96", Author = "local", Category = "Gameplay", Version = "0.1",
            Description = "Trial: a copy of the C96 named C96 Особый, 20 rounds, 600 rpm, in the class kits that carry the C96." };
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
        foreach (Built b in new[] { blueprint, unlock }) {
            var held = stored.Single(r => String.Equals(r.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase));
            Need(held.IsAdded && held.AddedBundles.Any(), "a new file is not added: " + b.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, text, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
