// Menu entries for the ported weapons: each one a new weapon next to its source weapon, not a replacement of it. Usage:
//   ExportPortWeapon.exe <frostyEditorDir> <gameDir> <out.fbmod> <port-weapons.txt> <mod with the changed U_* unlocks> [earlier.fbmod ...]
// For every row of the table makes: the new unlock (bytes of the source mod), 2 network registries, 12 class kits
// (the class of the row) and the menu description. Files changed by several rows are written once, in their last version.
// The blueprint is not made here: the source mod already holds it (its reference is kept as it is).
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

namespace ExportPortWeapon {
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
    static Guid Id(object o) { return (Guid)Get(Get(o, "__InstanceGuid"), "ExportedGuid"); }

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


    // The files changed by the rows before the current one, in their last version (plain Ebx bytes, by resource name).
    static readonly Dictionary<string, byte[]> working = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    // Bytes of an asset as the mods before this one leave it: the last of them that holds it, else the game's.
    // With useWorking, the files changed by the earlier rows come first.
    static byte[] Current(EbxAssetEntry entry, List<FrostyMod> bases, List<string> names, bool useWorking) {
        byte[] done;
        if (useWorking && working.TryGetValue(entry.Name, out done)) {
            Console.WriteLine("  {0}: starting from the earlier rows", entry.Filename);
            return (byte[])done.Clone();
        }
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

    // Only the Assault kits, and only their primary weapon list.
    static readonly string[] Slots = { "ID_M_SOLDIER_PRIMARY" };

    // One row of the table (see tools/recipes/port-weapons.txt for the columns).
    internal sealed class Weapon {
        public string Animation;      // column 1
        public string Id;             // column 7: the ids and guids are made from it
        public string SourceUnlock;   // column 9: the game's unlock the row copies
        public string NewUnlockName;  // column 10: the name of the new unlock in the folder of the source
        public string Class;          // column 11: Assault, Medic or Support
        public int Magazine, Magazines;   // columns 12, 13
        public float Rate;            // column 14
        public string MenuName;       // column 15: to the end of the line
        public string NameId;         // the text id of the menu name
        public Guid UnlockFile, UnlockRoot;
        public uint Identifier, WeaponIdentifier;
    }

    static string Md5Hex(string text) {
        using (var md5 = System.Security.Cryptography.MD5.Create()) return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
    }

    // The rows of the table, in their order. Columns are separated by spaces; '#' starts a comment; the menu name may hold spaces.
    static List<Weapon> ReadTable(string path) {
        var list = new List<Weapon>();
        foreach (string raw in File.ReadAllLines(path, Encoding.UTF8)) {
            string line = raw;
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line.Substring(0, hash);
            line = line.Trim();
            if (line.Length == 0) continue;
            string[] f = line.Split(new[] { ' ' }, 15);
            Need(f.Length == 15, "table row has " + f.Length + " columns, not 15: " + line);
            var w = new Weapon {
                Animation = f[0], Id = f[6], SourceUnlock = f[8], NewUnlockName = f[9], Class = f[10],
                Magazine = int.Parse(f[11], CultureInfo.InvariantCulture), Magazines = int.Parse(f[12], CultureInfo.InvariantCulture),
                Rate = float.Parse(f[13], CultureInfo.InvariantCulture), MenuName = f[14],
            };
            Need(System.Text.RegularExpressions.Regex.IsMatch(w.Id, "^[a-z0-9]+$"), "bad id in row " + w.Animation + ": " + w.Id);
            Need(w.Class == "Assault" || w.Class == "Medic" || w.Class == "Support", "bad class in row " + w.Animation + ": " + w.Class);
            w.NameId = "ID_P_WNAME_PORT_" + System.Text.RegularExpressions.Regex.Replace(w.Id.ToUpperInvariant(), "([A-Z])(\\d)", "$1_$2");
            w.UnlockFile = new Guid(Md5Hex("bf1-extra/" + w.Id + "/unlock-file"));
            w.UnlockRoot = new Guid(Md5Hex("bf1-extra/" + w.Id + "/unlock-root"));
            w.Identifier = uint.Parse(Md5Hex("bf1-extra/" + w.Id + "/identifier").Substring(0, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            w.WeaponIdentifier = uint.Parse(Md5Hex("bf1-extra/" + w.Id + "/weapon-identifier").Substring(0, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            list.Add(w);
        }
        Need(list.Count > 0, "the table has no rows: " + path);
        return list;
    }

    // The values of the row being made. Every step below reads them.
    static string SourceUnlock, NewUnlock, ShortSource, ShortNew, KitClass, NameId, NameText;
    static Guid UnlockFile, UnlockRoot;
    static uint NewIdentifier, NewWeaponIdentifier;
    static Guid BlueprintFile;   // the NonStreamedBlueprint of the last unlock made (printed per row)
    static int Magazine, Magazines;
    static float Rate;

    static void Use(Weapon w) {
        SourceUnlock = w.SourceUnlock;
        int slash = SourceUnlock.LastIndexOf('/');
        ShortSource = SourceUnlock.Substring(slash + 1);
        ShortNew = w.NewUnlockName;
        Need(ShortSource.Length == ShortNew.Length, "the new unlock name is not as long as the old one: " + ShortNew + " / " + ShortSource);
        NewUnlock = SourceUnlock.Substring(0, slash + 1) + ShortNew;
        UnlockFile = w.UnlockFile;
        UnlockRoot = w.UnlockRoot;
        NewIdentifier = w.Identifier;
        NewWeaponIdentifier = w.WeaponIdentifier;
        KitClass = w.Class;
        Magazine = w.Magazine;
        Magazines = w.Magazines;
        Rate = w.Rate;
        NameId = w.NameId;
        NameText = w.MenuName;
    }

    static EbxAsset Parse(byte[] data, out IList classes, out IList fields) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            EbxAsset asset = reader.ReadAsset<EbxAsset>();
            classes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            fields = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            return asset;
        }
    }

    static string Text(object v) { return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture); }

    // The new unlock: the Ribeyrolles unlock in the bytes of the source mod, with its own name, ids and file guid.
    // Its NonStreamedBlueprint keeps the reference of the source mod (the blueprint is in that mod, not in the game).
    static Built Unlock(AssetManager am, FrostyMod source, string sourceName) {
        EbxAssetEntry entry = am.GetEbxEntry(SourceUnlock);
        Need(entry != null, SourceUnlock + " not found in the game");
        Need(am.GetEbxEntry(NewUnlock) == null && am.GetEbxEntry(UnlockFile) == null, "the new unlock already exists in the game");
        Need(source.Resources.Any(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase)), sourceName + " does not hold " + entry.Name);
        int checkedCount = 0;
        foreach (var e in am.EnumerateEbx().Where(x => x.Type == "SoldierWeaponUnlockAsset")) {
            object root = am.GetEbx(e).RootObject;
            uint identifier = Convert.ToUInt32(Get(root, "Identifier")), weapon = Convert.ToUInt32(Get(root, "WeaponIdentifier"));
            Need(identifier != NewIdentifier && weapon != NewWeaponIdentifier, "the new ids are already used by " + e.Name);
            checkedCount++;
        }
        Console.WriteLine("unlocks checked: {0}", checkedCount);

        // the bytes come from the changed U_* mod only, not from the earlier rows
        byte[] original = Current(entry, new List<FrostyMod> { source }, new List<string> { sourceName }, false);
        EbxAsset before = Read(original);
        uint oldId = Convert.ToUInt32(Get(before.RootObject, "Identifier"));
        uint oldWeapon = Convert.ToUInt32(Get(before.RootObject, "WeaponIdentifier"));
        Ebx file = new Ebx(original);
        file.ReplaceInData(Id(before.RootObject).ToByteArray(), UnlockRoot.ToByteArray());
        file.ReplaceInData(BitConverter.GetBytes(oldId), BitConverter.GetBytes(NewIdentifier));
        file.ReplaceInData(BitConverter.GetBytes(oldWeapon), BitConverter.GetBytes(NewWeaponIdentifier));
        file.ReplaceString(SourceUnlock, NewUnlock);
        file.ReplaceString(ShortSource, ShortNew);
        file.FileGuid = UnlockFile;
        byte[] result = file.Save();

        EbxAsset after = Read(result);
        Need(after.FileGuid == UnlockFile && Id(after.RootObject) == UnlockRoot, "new guids are not in the file");
        Need(before.Objects.Count() == after.Objects.Count(), "object count differs");
        Dictionary<string, string> was = Values(before), now = Values(after);
        var expected = new Dictionary<string, string> {
            { "o0.Name", NewUnlock },
            { "o0.DebugUnlockId", ShortNew },
            { "o0.Identifier", NewIdentifier.ToString(CultureInfo.InvariantCulture) },
            { "o0.WeaponIdentifier", NewWeaponIdentifier.ToString(CultureInfo.InvariantCulture) },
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

        // the blueprint reference must lead to a file that is not in the game
        object blueprintValue = Get(after.RootObject, "NonStreamedBlueprint");
        Need(blueprintValue is PointerRef, "NonStreamedBlueprint is not a reference");
        PointerRef blueprint = (PointerRef)blueprintValue;
        Need(blueprint.Type == PointerRefType.External, "NonStreamedBlueprint is not an external reference");
        Console.WriteLine("  NonStreamedBlueprint file: {0}", blueprint.External.FileGuid);
        Need(am.GetEbxEntry(blueprint.External.FileGuid) == null, "NonStreamedBlueprint points to a game file");
        BlueprintFile = blueprint.External.FileGuid;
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
            byte[] original = Current(reg, bases, names, true);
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
            Console.WriteLine("  {0}: +{1} (Objects)", reg.Filename, ShortNew);
            files.Add(new Built { Entry = reg, Patched = patched, Asset = result, File = result.FileGuid });
        }
        return files;
    }

    // Adds the new unlock to the end of the primary weapon lists of the assault class kits that hold the source unlock.
    static List<Built> Kits(AssetManager am, List<FrostyMod> bases, List<string> names, Guid sourceUnlockFile) {
        var kitRule = new System.Text.RegularExpressions.Regex("^Gameplay/Kits/(USA|UK|UKM|UKG|RUS|OTT|OTM|ITA|GER|FRA|BOL|AHU)" + KitClass + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var kits = am.EnumerateEbx().Where(e => e.Type == "VeniceSoldierCustomizationAsset" && kitRule.IsMatch(e.Name)).OrderBy(e => e.Name).ToList();
        Need(kits.Count == 12, "expected 12 assault class kits, found " + kits.Count);

        var files = new List<Built>();
        foreach (EbxAssetEntry kit in kits) {
            byte[] original = Current(kit, bases, names, true);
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
            foreach (var kv in planned) Console.WriteLine("  {0}: +{1} ({2})", kit.Filename, ShortNew, kv.Value);
            files.Add(new Built { Entry = kit, Patched = patched, Asset = result, File = result.FileGuid });
        }
        Need(files.Count == 12, "expected 12 class kits to change, got " + files.Count);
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

    // The new weapon's description in the menu: a copy of the Ribeyrolles description (the object with the game's identifier) with its own name, id,
    // magazine, rate and the number of magazines; it is added to the end of the Items list of the root.
    static Built Metadata(AssetManager am, List<FrostyMod> bases, List<string> names, uint sourceIdentifier) {
        EbxAssetEntry entry = am.GetEbxEntry("UI/Metadata/UIWeaponMetaData");
        Need(entry != null, "UI/Metadata/UIWeaponMetaData not found");
        byte[] original = Current(entry, bases, names, true);
        IList classes, fields;
        EbxAsset before = Parse(original, out classes, out fields);
        List<object> objects = before.Objects.ToList();
        int rootIndex = objects.FindIndex(o => Object.ReferenceEquals(o, before.RootObject));
        Need(rootIndex >= 0, "root object not found");

        var weapons = objects.Where(o => o.GetType().Name == "UIWeaponDescription" && ItemIdsOf(o).Contains(sourceIdentifier)).ToList();
        Need(weapons.Count == 1, "expected one UIWeaponDescription with the Ribeyrolles id, found " + weapons.Count);
        object source = weapons[0];
        int ribeyrolles = objects.FindIndex(o => Object.ReferenceEquals(o, source));
        Console.WriteLine("  source description: object {0} {1}", ribeyrolles, Convert.ToString(Get(source, "Name")));
        Need(objects.All(o => o.GetType().Name != "UIWeaponDescription" || !ItemIdsOf(o).Contains(NewIdentifier)), "the new identifier is already in the menu");
        Console.WriteLine("  source identifier {0}, new identifier {1}", sourceIdentifier, NewIdentifier);

        object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == "UIWeaponDescription");
        Need(type != null, "no type description for UIWeaponDescription");
        Need((int)((dynamic)type).Alignment == 4, "UIWeaponDescription alignment is not 4");
        int offName = FieldAt(classes, fields, type, "Name"), offIds = FieldAt(classes, fields, type, "ItemIds");
        int offMagazine = FieldAt(classes, fields, type, "MagazineCapacity"), offRate = FieldAt(classes, fields, type, "RateOfFire");
        int offUnlockName = FieldAt(classes, fields, type, "UnlockName"), offMagazines = FieldAt(classes, fields, type, "NumberOfMagazines");
        int offStatRate = FieldAt(classes, fields, type, "StatFireRate");
        Console.WriteLine("  offsets: Name {0}, ItemIds {1}, MagazineCapacity {2}, RateOfFire {3}, UnlockName {4}, NumberOfMagazines {5}, StatFireRate {6}",
            offName, offIds, offMagazine, offRate, offUnlockName, offMagazines, offStatRate);

        // Check the offsets against the values Frosty reads from the source object.
        Ebx file = new Ebx(original);
        List<int> starts = file.ObjectStarts();
        Need(starts.Count == objects.Count + 1, "object starts: " + starts.Count + ", objects: " + objects.Count);
        int s = starts[ribeyrolles];
        string storedName = file.StringAt((int)file.ReadU32(s + offName));
        Need(storedName == Convert.ToString(Get(source, "Name")), "Name at offset is " + storedName + ", Frosty has " + Convert.ToString(Get(source, "Name")));
        string storedUnlock = file.StringAt((int)file.ReadU32(s + offUnlockName));
        Need(storedUnlock == Convert.ToString(Get(source, "UnlockName")), "UnlockName at offset is " + storedUnlock + ", Frosty has " + Convert.ToString(Get(source, "UnlockName")));
        uint storedMagazine = file.ReadU32(s + offMagazine);
        Need(storedMagazine == Convert.ToUInt32(Get(source, "MagazineCapacity")), "MagazineCapacity at offset is " + storedMagazine + ", Frosty has " + Convert.ToString(Get(source, "MagazineCapacity")));
        uint storedMagazines = file.ReadU32(s + offMagazines);
        Need(storedMagazines == Convert.ToUInt32(Get(source, "NumberOfMagazines")), "NumberOfMagazines at offset is " + storedMagazines + ", Frosty has " + Convert.ToString(Get(source, "NumberOfMagazines")));
        float storedRate = BitConverter.ToSingle(BitConverter.GetBytes(file.ReadU32(s + offRate)), 0);
        Need(storedRate == Convert.ToSingle(Get(source, "RateOfFire")), "RateOfFire at offset is " + storedRate + ", Frosty has " + Convert.ToString(Get(source, "RateOfFire")));
        float storedStatRate = BitConverter.ToSingle(BitConverter.GetBytes(file.ReadU32(s + offStatRate)), 0);
        Need(storedStatRate == Convert.ToSingle(Get(source, "StatFireRate")), "StatFireRate at offset is " + storedStatRate + ", Frosty has " + Convert.ToString(Get(source, "StatFireRate")));
        int a = (int)file.ReadU32(s + offIds);
        List<uint> storedIds = file.Elements(a, 4).Select(e => BitConverter.ToUInt32(e, 0)).ToList();
        Need(storedIds.SequenceEqual(ItemIdsOf(source)), "ItemIds at offset are " + string.Join(",", storedIds) + ", Frosty has " + string.Join(",", ItemIdsOf(source)));

        // The copy goes after the last object; its fields are then replaced.
        int n = file.CopyLastGroupObject(ribeyrolles);
        Need(n == objects.Count, "new object is " + n + ", expected " + objects.Count);
        int t = file.ObjectStarts()[n];
        file.WriteBytes(t + offName, BitConverter.GetBytes(file.AddString(NameId)));
        file.WriteBytes(t + offUnlockName, BitConverter.GetBytes(file.AddString(NameId)));
        file.WriteBytes(t + offIds, BitConverter.GetBytes(file.AddArray(a, new List<byte[]> { BitConverter.GetBytes(NewIdentifier) })));
        file.WriteBytes(t + offMagazine, BitConverter.GetBytes(Magazine));
        file.WriteBytes(t + offMagazines, BitConverter.GetBytes(Magazines));
        file.WriteBytes(t + offRate, BitConverter.GetBytes(Rate));
        file.WriteBytes(t + offStatRate, BitConverter.GetBytes(Rate));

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
        string itemsPrefix = "o" + rootIndex + ".Items[", newPrefix = "o" + n + ".", sourcePrefix = "o" + ribeyrolles + ".";

        var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).ToList();
        Need(changed.Count == 0, "old values changed: " + string.Join(", ", changed.Take(5).ToArray()));
        string itemsLast = itemsPrefix + items.Count + "]";
        foreach (string k in now.Keys.Where(k => !was.ContainsKey(k)))
            Need(k == itemsLast || k.StartsWith(newPrefix, StringComparison.Ordinal), "unexpected new value: " + k);
        Need(now.ContainsKey(itemsLast) && now[itemsLast] == "int " + n, "new Items entry is " + (now.ContainsKey(itemsLast) ? now[itemsLast] : "(none)"));

        var sourceSuffixes = was.Keys.Where(k => k.StartsWith(sourcePrefix, StringComparison.Ordinal)).Select(k => k.Substring(sourcePrefix.Length)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var newSuffixes = now.Keys.Where(k => k.StartsWith(newPrefix, StringComparison.Ordinal)).Select(k => k.Substring(newPrefix.Length)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Need(sourceSuffixes.SequenceEqual(newSuffixes), "the new object has other fields than the Ribeyrolles description");
        var expected = new Dictionary<string, string> {
            { "Name", NameId },
            { "UnlockName", NameId },
            { "ItemIds[0]", NewIdentifier.ToString(CultureInfo.InvariantCulture) },
            { "MagazineCapacity", Magazine.ToString(CultureInfo.InvariantCulture) },
            { "NumberOfMagazines", Magazines.ToString(CultureInfo.InvariantCulture) },
            { "RateOfFire", Text(Rate) },
            { "StatFireRate", Text(Rate) },
        };
        var differs = new List<string>();
        foreach (string suffix in sourceSuffixes) {
            string want = expected.ContainsKey(suffix) ? expected[suffix] : was[sourcePrefix + suffix];
            if (now[newPrefix + suffix] != want) differs.Add(suffix + " = " + now[newPrefix + suffix] + " (want " + want + ")");
        }
        Need(differs.Count == 0, "the new description differs from the Ribeyrolles in: " + string.Join("; ", differs.ToArray()));

        Console.WriteLine("  metadata: object {0} {1} ids={2} magazine={3} magazines={4} rate={5}", n, now[newPrefix + "Name"], now[newPrefix + "ItemIds[0]"], now[newPrefix + "MagazineCapacity"], now[newPrefix + "NumberOfMagazines"], now[newPrefix + "RateOfFire"]);
        return new Built { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid };
    }

    // The names of the new weapons in Russian: the localization plugin registers its text handler (the same way as in Apply.cs), then the strings are added.
    static void Text(string frosty, string game, List<Weapon> weapons) {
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
        foreach (Weapon w in weapons) {
            uint id = db.AddString(w.NameId, w.MenuName);
            Need((string)db.GetString(id) == w.MenuName, "the new name " + w.MenuName + " does not read back");
            Console.WriteLine("text: {0:x8} = {1} ({2})", id, w.MenuName, w.NameId);
        }
        Need((string)db.GetString("ID_P_WNAME_C96") == "C96", "the Russian language did not load");
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        Console.WriteLine("loaded");
        List<Weapon> weapons = ReadTable(args[3]);
        Console.WriteLine("rows: {0}", weapons.Count);
        Text(args[0], args[1], weapons);
        AssetManager am = App.AssetManager;
        var names = args.Skip(4).Select(Path.GetFileName).ToList();
        var bases = args.Skip(4).Select(f => new FrostyMod(Path.GetFullPath(f))).ToList();
        Need(bases.Count > 0, "the mod with the changed U_* unlocks is the fifth argument");

        // the new unlocks (added to the game's list of assets at the end) and, per file, the last version of each changed file
        var unlocks = new List<Tuple<string, Built>>();
        var changedFiles = new Dictionary<string, Built>(StringComparer.OrdinalIgnoreCase);
        foreach (Weapon w in weapons) {
            Use(w);
            Console.WriteLine("== {0} ({1}) \"{2}\"", w.Animation, w.Id, w.MenuName);
            Built unlock = Unlock(am, bases[0], names[0]);
            Console.WriteLine("unlock ok");
            var registries = Registries(am, bases, names, unlock.Entry.Guid);
            var kits = Kits(am, bases, names, unlock.Entry.Guid);
            Console.WriteLine("registries: {0}", registries.Count);
            Console.WriteLine("kits: {0}", kits.Count);
            Built metadata = Metadata(am, bases, names, Convert.ToUInt32(Get(am.GetEbx(am.GetEbxEntry(SourceUnlock)).RootObject, "Identifier")));
            Console.WriteLine("metadata ok");

            // the next row starts from these versions
            var changed = registries.Concat(kits).Concat(new[] { metadata }).ToList();
            foreach (Built b in changed) {
                working[b.Entry.Name] = b.Patched;
                changedFiles[b.Entry.Name] = b;
            }
            unlocks.Add(Tuple.Create(NewUnlock, unlock));
            Console.WriteLine("row {0}: unlock {1}, file {2}, identifier {3}, weapon identifier {4}, NonStreamedBlueprint {5}, kits {6}, menu name {7} ({8}) magazine={9} magazines={10} rate={11}",
                w.Animation, NewUnlock, unlock.File, NewIdentifier, NewWeaponIdentifier, BlueprintFile, kits.Count, NameText, NameId, Magazine, Magazines, Rate);
        }

        // the new unlocks are added to the game's list of assets; the changed files are modified (last versions only)
        var files = new List<Built>();
        foreach (var u in unlocks) {
            u.Item2.Entry = am.AddEbx(u.Item1, u.Item2.Asset, u.Item2.Entry.Bundles.ToArray());
            files.Add(u.Item2);
        }
        foreach (Built b in changedFiles.Values) am.ModifyEbx(b.Entry.Name, b.Asset);
        files.AddRange(changedFiles.Values);
        int distinctClasses = weapons.Select(w => w.Class).Distinct().Count();
        Need(files.Count == weapons.Count + 2 + 12 * distinctClasses + 1, "expected " + (weapons.Count + 2 + 12 * distinctClasses + 1) + " files, got " + files.Count);

        string path = Path.GetFullPath(args[2]);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        ModSettings settings = new ModSettings { Title = "BF1 seven ported weapons (menu)", Author = "local", Category = "Weapons", Version = "0.1",
            Description = "Menu entries for the seven ported weapons: each a new weapon next to its source (unlock, 2 registries, assault/medic/support kits, menu description). Needs the Small mod of the ported weapons." };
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
        foreach (var u in unlocks) {
            var held = stored.Single(r => String.Equals(r.Name, u.Item2.Entry.Name, StringComparison.OrdinalIgnoreCase));
            Need(held.IsAdded && held.AddedBundles.Any(), "a new file is not added: " + u.Item2.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, text, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
