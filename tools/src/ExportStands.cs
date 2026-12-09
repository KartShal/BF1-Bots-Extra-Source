// Adds one vehicle stand to a map by changing the original bytes of its three files.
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

namespace ExportStands {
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


    sealed class Layer {
        public EbxAssetEntry Entry;
        public EbxAsset Asset;
        public Ebx File;
        public List<object> Objects;
        public HashSet<uint> Flags;
        public int RootArray, Added;
        public List<byte[]> Root;
        public List<KeyValuePair<Guid, float[]>> Places = new List<KeyValuePair<Guid, float[]>>();
    }

    // Usage: ExportStands.exe <frostyEditorDir> <gameDir> <out.fbmod> <mode> <stands.txt> [earlier.fbmod ...]
    //   stands.txt: <layer> <x> <z> <new x> <new y> <new z> per line, separated by spaces: a new vehicle stand like
    //   the one at x,z of that layer. Each gets the same wiring except the "switched off by a partner" input, and a
    //   network registry entry. Only additions are made to the original bytes. Game files are only read.
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        CultureInfo dot = CultureInfo.InvariantCulture;
        string path = Path.GetFullPath(args[2]);
        EbxAssetEntry modeEntry = am.GetEbxEntry(args[3]), registryEntry = am.GetEbxEntry(args[3] + "_networkregistry_Win32");
        Need(modeEntry != null && registryEntry != null, "level files not found");
        var specs = File.ReadAllLines(args[4]).Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).Select(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToList();
        var names = args.Skip(5).Select(Path.GetFileName).ToList();
        var bases = args.Skip(5).Select(f => new FrostyMod(Path.GetFullPath(f))).ToList();

        var originals = new Dictionary<EbxAssetEntry, byte[]>();
        originals[modeEntry] = Current(modeEntry, bases, names);
        originals[registryEntry] = Current(registryEntry, bases, names);
        EbxAsset mode = Read(originals[modeEntry]), registry = Read(originals[registryEntry]);
        Ebx modeFile = new Ebx(originals[modeEntry]), registryFile = new Ebx(originals[registryEntry]);

        var layers = new Dictionary<string, Layer>();
        var wires = new Dictionary<int, List<byte[]>>();       // array of the mode file -> its elements, growing
        var registered = (IList)Get(registry.RootObject, "Objects");
        int registryArray = -1;
        List<byte[]> entries = null;
        int number = 0, added = 0;

        foreach (string[] spec in specs) {
            Layer layer;
            if (!layers.TryGetValue(spec[0], out layer)) {
                EbxAssetEntry entry = am.GetEbxEntry(spec[0]);
                Need(entry != null, "no such layer: " + spec[0]);
                originals[entry] = Current(entry, bases, names);
                layer = layers[spec[0]] = new Layer { Entry = entry, Asset = Read(originals[entry]), File = new Ebx(originals[entry]) };
                layer.Objects = layer.Asset.Objects.ToList();
                layer.Flags = new HashSet<uint>(layer.Objects.Where(o => o.GetType().GetProperty("Flags") != null).Select(o => Convert.ToUInt32(Get(o, "Flags"))));
                var refs = ((IList)Get(layer.Asset.RootObject, "Objects")).Cast<PointerRef>().Select(p => (uint)(layer.Objects.FindIndex(x => Object.ReferenceEquals(x, p.Internal)) + 1)).ToList();
                Layer found = layer;
                layer.RootArray = Enumerable.Range(0, layer.File.Arrays.Count).Single(i => found.File.Arrays[i][1] == refs.Count
                    && found.File.Elements(i, 4).Select(e => BitConverter.ToUInt32(e, 0)).SequenceEqual(refs));
                layer.Root = layer.File.Elements(layer.RootArray, 4);
            }
            float[] near = { float.Parse(spec[1], dot), float.Parse(spec[2], dot) };
            float[] to = { float.Parse(spec[3], dot), float.Parse(spec[4], dot), float.Parse(spec[5], dot) };
            var stands = layer.Objects.Where(o => o.GetType().GetProperty("BlueprintTransform") != null).Where(o => {
                object t = Get(Get(o, "BlueprintTransform"), "trans");
                return Math.Abs(Single(t, "x") - near[0]) < 1f && Math.Abs(Single(t, "z") - near[1]) < 1f;
            }).ToList();
            Need(stands.Count == 1, "expected one stand at " + spec[1] + "," + spec[2] + ", found " + stands.Count);
            object stand = stands[0];
            Need(Exported(stand), "the stand has no exported id");

            // The game keeps exported objects in the order of their id bytes: each new one is stored last, so ids rise.
            byte[] fresh = Guid.NewGuid().ToByteArray();
            number++;
            fresh[0] = 0xFF; fresh[1] = 0xFF; fresh[2] = (byte)(number >> 8); fresh[3] = (byte)number;
            Guid oldId = Id(stand), newId = new Guid(fresh);
            object oldPlace = Get(Get(stand, "BlueprintTransform"), "trans");
            byte[] oldSpot = new[] { "x", "y", "z" }.SelectMany(axis => BitConverter.GetBytes(Single(oldPlace, axis))).ToArray();
            uint was = Convert.ToUInt32(Get(stand, "Flags")), now = was;
            do now = (was & 0xFE000000u) | ((now + 0x3571u) & 0x01FFFFFFu); while (!layer.Flags.Add(now));

            // 1. the new placement
            layer.File.CopyObject(oldId, newId, item => {
                int spot = IndexOf(item, oldSpot, item.Length), word = IndexOf(item, BitConverter.GetBytes(was), item.Length);
                Need(spot >= 0 && word >= 0, "place or flags not found in the stand's bytes");
                for (int i = 0; i < 3; i++) BitConverter.GetBytes(to[i]).CopyTo(item, spot + 4 * i);
                BitConverter.GetBytes(now).CopyTo(item, word);
                return item;
            });
            layer.Root.Add(BitConverter.GetBytes((uint)(layer.Objects.Count + layer.Added + 1)));
            layer.Added++;
            layer.Places.Add(new KeyValuePair<Guid, float[]>(newId, to));

            // 2. the same wiring in the mode file
            Guid file = layer.Asset.FileGuid;
            uint oldRef = Ebx.External(modeFile.Import(file, oldId)), newRef = Ebx.External(modeFile.Import(file, newId));
            Func<object, bool> isOld = r => { PointerRef p = (PointerRef)r; return p.Type == PointerRefType.External && p.External.FileGuid == file && p.External.ClassGuid == oldId; };
            int copied = 0;
            for (int n = 0; n < 3; n++) {
                IList links = Links(mode, Lists[n]);
                var named = Enumerable.Range(0, links.Count).Where(i => isOld(Get(links[i], "Source")) || isOld(Get(links[i], "Target"))).ToList();
                // Connections: only what the mode itself gives the stand. The switching between a base stand and its flag
                // stand (and what the stand reports into it) stays with the original pair alone. Links: all of them.
                var picked = n == 2 ? named : named.Where(i => {
                    PointerRef from = (PointerRef)Get(links[i], "Source");
                    return isOld(Get(links[i], "Target")) && from.Type == PointerRefType.Internal && from.Internal.GetType().Name == "InterfaceDescriptorData";
                }).ToList();
                if (picked.Count == 0) continue;
                string kind = Lists[n].TrimEnd('s');
                int size = (int)((dynamic)modeFile.ClassTypes.Cast<object>().Single(c => (string)((dynamic)c).Name == kind)).Size;
                int list = Enumerable.Range(0, modeFile.Arrays.Count).Single(k => modeFile.Arrays[k][1] == links.Count && Matches(modeFile, k, size, oldRef, named));
                if (!wires.ContainsKey(list)) wires[list] = modeFile.Elements(list, size);
                foreach (int i in picked) {
                    byte[] edge = (byte[])wires[list][i].Clone();
                    int swapped = 0;
                    foreach (int at in new[] { 0, 4 })
                        if (BitConverter.ToUInt32(edge, at) == oldRef) { BitConverter.GetBytes(newRef).CopyTo(edge, at); swapped++; }
                    Need(swapped == 1, "unexpected layout of " + kind);
                    wires[list].Add(edge);
                    copied++;
                }
            }
            Need(copied >= 2, "too little wiring was found for " + spec[1] + "," + spec[2]);
            added += copied;

            // 3. the network registry
            uint oldEntry = Ebx.External(registryFile.Import(file, oldId)), newEntry = Ebx.External(registryFile.Import(file, newId));
            if (registryArray < 0) {
                registryArray = Enumerable.Range(0, registryFile.Arrays.Count).Single(i => registryFile.Arrays[i][1] == registered.Count
                    && registryFile.Elements(i, 4).Count(e => BitConverter.ToUInt32(e, 0) == oldEntry) == 1);
                entries = registryFile.Elements(registryArray, 4);
            }
            Need(entries.Count(e => BitConverter.ToUInt32(e, 0) == oldEntry) == 1, "the stand is not listed once in the registry");
            entries.Add(BitConverter.GetBytes(newEntry));
            Console.WriteLine("  {0} at {1},{2}: new at {3} {4} {5}, {6} wires", spec[0].Split('/').Last(), spec[1], spec[2], spec[3], spec[4], spec[5], copied);
        }

        foreach (var pair in wires) modeFile.Replace(pair.Key, pair.Value);
        registryFile.Replace(registryArray, entries);
        foreach (Layer layer in layers.Values) layer.File.Replace(layer.RootArray, layer.Root);

        // nothing but additions
        var files = new List<Built>();
        var results = layers.Values.Select(l => new { l.Entry, Bytes = l.File.Save() }).ToList();
        results.Add(new { Entry = modeEntry, Bytes = modeFile.Save() });
        results.Add(new { Entry = registryEntry, Bytes = registryFile.Save() });
        foreach (var pair in results) {
            EbxAsset result = Read(pair.Bytes);
            Dictionary<string, string> before = Values(Read(originals[pair.Entry])), after = Values(result);
            var changed = before.Keys.Where(k => !after.ContainsKey(k) || after[k] != before[k]).ToList();
            Need(changed.Count == 0, pair.Entry.Filename + ": existing values changed, e.g. " + changed.FirstOrDefault());
            Console.WriteLine("  {0}: {1} values kept, {2} added", pair.Entry.Filename, before.Count, after.Count - before.Count);
            files.Add(new Built { Entry = pair.Entry, Patched = pair.Bytes, Asset = result, File = result.FileGuid });
        }
        Func<EbxAsset, int> outOfOrder = a => {
            var ids = a.Objects.Where(Exported).Select(o => BitConverter.ToString(Id(o).ToByteArray())).ToList();
            return Enumerable.Range(1, ids.Count - 1).Count(i => String.CompareOrdinal(ids[i - 1], ids[i]) > 0);
        };
        foreach (Layer layer in layers.Values) {
            Built built = files.Single(b => b.Entry == layer.Entry);
            Need(outOfOrder(built.Asset) == outOfOrder(Read(originals[layer.Entry])), "the ids are out of order in " + layer.Entry.Name);
            var listed = ((IList)Get(built.Asset.RootObject, "Objects")).Cast<PointerRef>().ToList();
            foreach (var wanted in layer.Places) {
                object copy = built.Asset.Objects.Single(o => Exported(o) && Id(o) == wanted.Key);
                object place = Get(Get(copy, "BlueprintTransform"), "trans");
                Need(Single(place, "x") == wanted.Value[0] && Single(place, "y") == wanted.Value[1] && Single(place, "z") == wanted.Value[2], "a new stand is in the wrong place");
                Need(listed.Count(p => Object.ReferenceEquals(p.Internal, copy)) == 1, "a new stand is not in the layer's list");
            }
        }

        foreach (Built b in files) am.ModifyEbx(b.Entry.Name, b.Asset);
        ModSettings settings = new ModSettings { Title = "BF1 More Stands", Author = "local", Category = "Gameplay", Version = "1.0",
            Description = specs.Count + " more vehicle stands on " + args[3] + "." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, files);

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == files.Count, "mod holds unexpected resources: " + stored.Count);
        foreach (Built b in files) {
            var file = stored.Single(r => String.Equals(r.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(b.Patched), "stored bytes differ for " + b.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == b.Patched.Length, "resource record is wrong for " + b.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} new stands, {2} wires, {3} bytes", Path.GetFileName(path), specs.Count, added, new FileInfo(path).Length);
    }
}
}
