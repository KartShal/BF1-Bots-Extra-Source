// Builds one mod with a second copy of every plane spawn point AND of every elite kit point, and a shorter kit
// respawn delay. Both kinds of copy go into the same network registries, so they have to be built together.
// Usage: ExportAll.exe <frostyEditorDir> <gameDir> <outputDir> <kitDelaySeconds>      Game files are only read.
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

namespace ExportMore {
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

internal sealed class Change {
    public EbxAssetEntry Entry;
    public Dictionary<Guid, Guid> Added = new Dictionary<Guid, Guid>();   // original object -> its copy
    public int Objects;
    public byte[] Original;                                                // game bytes, read before any change
    public int[] Total = new int[3];                                      // connections per list afterwards
}

internal static class Tool {
    const string BaseSpawner = "Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab";
    static readonly string[] Vehicles = { "Pilot_Base", "Pilot_FightersOnly", "Pilot_NoBombers", "Pilot_NoHeavyBomber",
        "Tanker", "Tanker_MarkV", "Tanker_Putilov", "Tanker_Wheeled", "Cavalryman", "Cavalryman_GasMask" };
    static readonly string[] Lists = { "PropertyConnections", "EventConnections", "LinkConnections" };
    const float Side = 1.5f;

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }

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

    // Frosty writes a type's fields in reflection order; listing them before any lookup by name keeps it.
    static void Prime(EbxAsset asset) {
        foreach (object o in asset.Objects)
            foreach (PropertyInfo p in o.GetType().GetProperties()) {
                IList list = p.GetValue(o, null) as IList;
                if (list != null) foreach (object item in list) if (item != null) item.GetType().GetProperties();
            }
    }

    static IEnumerable<PropertyInfo> Writable(Type t) {
        return t.GetProperties().Where(p => p.CanWrite && p.GetSetMethod() != null && p.Name != "__Id" && p.Name != "__InstanceGuid" && p.GetIndexParameters().Length == 0);
    }

    // Copies a value; references to objects that are being copied are pointed at the copies.
    static object Deep(object v, Dictionary<object, object> map) {
        if (v == null) return null;
        if (v is PointerRef) {
            PointerRef p = (PointerRef)v;
            object other;
            return p.Type == PointerRefType.Internal && map.TryGetValue(p.Internal, out other) ? new PointerRef(other) : p;
        }
        Type t = v.GetType();
        if (t.IsValueType || v is string) return v;
        IList list = v as IList;
        if (list != null) {
            IList copy = (IList)Activator.CreateInstance(t);
            foreach (object item in list) copy.Add(Deep(item, map));
            return copy;
        }
        if (t.Namespace != "FrostySdk.Ebx") return v;
        object result = Activator.CreateInstance(t);
        foreach (PropertyInfo p in Writable(t)) p.SetValue(result, Deep(p.GetValue(v, null), map), null);
        return result;
    }

    static object Shallow(object source) {
        object copy = Activator.CreateInstance(source.GetType());
        foreach (PropertyInfo p in Writable(source.GetType())) p.SetValue(copy, p.GetValue(source, null), null);
        return copy;
    }

    static object End(object connection, string end) { PointerRef r = (PointerRef)Get(connection, end); return r.Type == PointerRefType.Internal ? r.Internal : null; }

    static bool Shift(object o, float side) {
        foreach (string name in new[] { "BlueprintTransform", "Transform" }) {
            PropertyInfo p = o.GetType().GetProperty(name);
            if (p == null) continue;
            object transform = p.GetValue(o, null);
            if (transform == null || transform.GetType().GetProperty("trans") == null) continue;
            object trans = Get(transform, "trans");
            Set(trans, "x", Convert.ToSingle(Get(trans, "x")) + side);
            return true;
        }
        return false;
    }

    // Copies the given objects of a prefab, with every connection that touches them.
    static Change Duplicate(EbxAssetEntry entry, EbxAsset asset, List<object> originals, HashSet<uint> flags, float side) {
        object root = asset.RootObject;
        var change = new Change { Entry = entry, Objects = originals.Count };
        var map = new Dictionary<object, object>(new Same());
        foreach (object original in originals) map[original] = Activator.CreateInstance(original.GetType());
        int moved = 0;
        foreach (object original in originals) {
            object copy = map[original];
            foreach (PropertyInfo p in Writable(original.GetType())) p.SetValue(copy, Deep(p.GetValue(original, null), map), null);
            Guid id = Guid.NewGuid();
            if (Exported(original)) { ((dynamic)copy).SetInstanceGuid(new AssetClassGuid(id, -1)); change.Added[Id(original)] = id; }
            else ((dynamic)copy).SetInstanceGuid(new AssetClassGuid(-1));
            PropertyInfo word = original.GetType().GetProperty("Flags");
            if (word != null) {
                // The flags word carries an id of the object; keep the top bits and take a free number below them.
                uint was = Convert.ToUInt32(word.GetValue(original, null)), now = was;
                do now = (was & 0xFE000000u) | ((now + 0x3571u) & 0x01FFFFFFu); while (!flags.Add(now));
                word.SetValue(copy, Convert.ChangeType(now, word.PropertyType), null);
            }
            if (side != 0 && Shift(copy, side)) moved++;
            asset.AddObject(copy);
            ((IList)Get(root, "Objects")).Add(new PointerRef(copy));
        }
        for (int n = 0; n < 3; n++) {
            IList list = (IList)Get(root, Lists[n]);
            foreach (object link in list.Cast<object>().ToList()) {
                object source = End(link, "Source"), target = End(link, "Target");
                bool a = source != null && map.ContainsKey(source), b = target != null && map.ContainsKey(target);
                if (!a && !b) continue;
                object edge = Shallow(link);
                if (a) Set(edge, "Source", new PointerRef(map[source]));
                if (b) Set(edge, "Target", new PointerRef(map[target]));
                list.Add(edge);
            }
            change.Total[n] = list.Count;
        }
        Need(side == 0 || moved > 0, "nothing could be moved aside in " + entry.Filename);
        return change;
    }

    // Number of separate groups of connected objects once the prefab's interface is taken out. Objects that are
    // connected to nothing do not count.
    static int Islands(EbxAsset asset) {
        object face = ((PointerRef)Get(asset.RootObject, "Interface")).Internal;
        var parent = new Dictionary<object, object>(new Same());
        Func<object, object> find = null;
        find = o => { object up; if (!parent.TryGetValue(o, out up)) { parent[o] = o; return o; } return Object.ReferenceEquals(up, o) ? o : find(up); };
        foreach (string name in Lists)
            foreach (object link in (IList)Get(asset.RootObject, name)) {
                object a = End(link, "Source"), b = End(link, "Target");
                if (a == null || b == null || Object.ReferenceEquals(a, face) || Object.ReferenceEquals(b, face)) continue;
                object x = find(a), y = find(b);
                if (!Object.ReferenceEquals(x, y)) parent[x] = y;
            }
        return parent.Keys.ToList().Select(find).Distinct(new Same()).Count();
    }

    static List<PointerRef> Registered(EbxAsset asset) { return ((IList)Get(asset.RootObject, "Objects")).Cast<PointerRef>().ToList(); }

    // ---- Frosty's type library lacks one field of this game build and drops it from the type table when it
    // rewrites a file. It is put back from the original file's table.
    const string LostClass = "GameComponentEntityData", LostField = "EnableOutOfBoundsCheck";

    sealed class Tables {
        public IList Classes, Fields;
        public int NamesAt, FieldsAt, ClassesAt, NamesLength;
        public int Class, First, Count;
    }

    static EbxAsset Parse(byte[] data, out Tables t) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            EbxAsset asset = reader.ReadAsset<EbxAsset>();
            t = new Tables {
                Classes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader),
                Fields = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader),
                NamesAt = 64 + BitConverter.ToInt32(data, 12) * 32,
                NamesLength = BitConverter.ToUInt16(data, 26)
            };
            t.FieldsAt = t.NamesAt + t.NamesLength;
            t.ClassesAt = t.FieldsAt + BitConverter.ToUInt16(data, 24) * 16;
            // The computed table positions must hold exactly what the reader read.
            for (int i = 0; i < t.Classes.Count; i++)
                Need(BitConverter.ToInt32(data, t.ClassesAt + 16 * i) == Hash((string)((dynamic)t.Classes[i]).Name), "type table is not where expected");
            for (int i = 0; i < t.Fields.Count; i++)
                Need(BitConverter.ToInt32(data, t.FieldsAt + 16 * i) == Hash((string)((dynamic)t.Fields[i]).Name), "field table is not where expected");
            t.Class = -1;
            for (int i = 0; i < t.Classes.Count; i++)
                if ((string)((dynamic)t.Classes[i]).Name == LostClass) { t.Class = i; t.First = (int)((dynamic)t.Classes[i]).FieldIndex; t.Count = (int)((dynamic)t.Classes[i]).FieldCount; }
            return asset;
        }
    }

    // Positions of the "Enabled" byte of every object that has the lost field; the lost byte follows it.
    static Dictionary<Guid, int> EnabledBytes(byte[] data, List<string> kinds) {
        Tables t;
        var before = Parse(data, out t).Objects.Where(o => kinds.Contains(o.GetType().Name)).Select(o => new { Id = Id(o), Value = (bool)Get(o, "Enabled") }).ToList();
        var found = new Dictionary<Guid, int>();
        for (int p = BitConverter.ToInt32(data, 4); p + 1 < data.Length && found.Count < before.Count; p += 4) {
            if (data[p] > 1) continue;
            byte[] test = (byte[])data.Clone();
            test[p] ^= 1;
            try {
                foreach (object o in Parse(test, out t).Objects.Where(o => kinds.Contains(o.GetType().Name))) {
                    var was = before.FirstOrDefault(b => b.Id == Id(o));
                    if (was != null && was.Value != (bool)Get(o, "Enabled") && !found.ContainsKey(was.Id)) found[was.Id] = p;
                }
            }
            catch (Exception) { }
        }
        Need(found.Count == before.Count, "could not locate the objects that carry the lost field");
        return found;
    }

    static byte[] Restore(byte[] mod, byte[] original, Change change) {
        Tables o, m;
        EbxAsset source = Parse(original, out o);
        Parse(mod, out m);
        if (o.Class < 0 || m.Class < 0 || o.Count == m.Count) return mod;
        Need(o.Count == m.Count + 1, "more than one field was lost");
        int lost = Enumerable.Range(o.First, o.Count).Single(i => (string)((dynamic)o.Fields[i]).Name == LostField);
        int insert = m.First + m.Count;
        for (int i = 0; i < m.Classes.Count; i++) {
            int first = (int)((dynamic)m.Classes[i]).FieldIndex, count = (int)((dynamic)m.Classes[i]).FieldCount;
            Need(i == m.Class || !(first < insert && insert < first + count), "another type shares these fields");
        }

        byte[] names = new byte[m.NamesLength];
        Array.Copy(mod, m.NamesAt, names, 0, names.Length);
        if (!Encoding.ASCII.GetString(names).Split('\0').Contains(LostField)) {
            byte[] extra = Encoding.ASCII.GetBytes(LostField + "\0");
            Array.Resize(ref names, names.Length + (extra.Length + 15) / 16 * 16);
            extra.CopyTo(names, m.NamesLength);
        }

        byte[] result;
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(stream)) {
            byte[] header = new byte[m.NamesAt];
            Array.Copy(mod, header, header.Length);
            BitConverter.GetBytes(BitConverter.ToInt32(mod, 4) + 16 + names.Length - m.NamesLength).CopyTo(header, 4);
            BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(mod, 24) + 1)).CopyTo(header, 24);
            BitConverter.GetBytes((ushort)names.Length).CopyTo(header, 26);
            w.Write(header);
            w.Write(names);
            w.Write(mod, m.FieldsAt, insert * 16);
            w.Write(original, o.FieldsAt + lost * 16, 16);
            w.Write(mod, m.FieldsAt + insert * 16, m.ClassesAt - m.FieldsAt - insert * 16);
            byte[] classes = new byte[m.Classes.Count * 16];
            Array.Copy(mod, m.ClassesAt, classes, 0, classes.Length);
            for (int i = 0; i < m.Classes.Count; i++) {
                int first = BitConverter.ToInt32(classes, 16 * i + 4);
                if (i != m.Class && first >= insert) BitConverter.GetBytes(first + 1).CopyTo(classes, 16 * i + 4);
            }
            classes[16 * m.Class + 8]++;
            w.Write(classes);
            w.Write(mod, m.ClassesAt + classes.Length, mod.Length - m.ClassesAt - classes.Length);
            w.Flush();
            result = stream.ToArray();
        }

        // Give the objects, and their copies, the value the original file stored for the lost field.
        var kinds = source.Objects.Where(x => x.GetType().GetProperty("Enabled") != null && x.GetType().Name.Contains("Pickup")).Select(x => x.GetType().Name).Distinct().ToList();
        Need(kinds.Count > 0, "no object carries the lost field");
        Dictionary<Guid, int> was = EnabledBytes(original, kinds), now = EnabledBytes(result, kinds);
        foreach (var pair in was) {
            byte value = original[pair.Value + 1];
            result[now[pair.Key] + 1] = value;
            Guid copy;
            if (change.Added.TryGetValue(pair.Key, out copy)) result[now[copy] + 1] = value;
        }
        Tables check;
        Parse(result, out check);
        Need(check.Count == o.Count, "the field was not restored");
        return result;
    }

    static int IndexOf(byte[] data, byte[] needle) {
        for (int p = 0; p + needle.Length <= data.Length; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) return p;
        }
        return -1;
    }

    // Swaps the repaired bytes into the finished mod file.
    static int Repair(string path, List<Change> changes) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20), start = table + 16 * count, repaired = 0;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        var blobs = new List<byte[]>();
        for (int i = 0; i < count; i++) {
            int offset = (int)BitConverter.ToInt64(mod, table + 16 * i), size = (int)BitConverter.ToInt64(mod, table + 16 * i + 8);
            byte[] blob = new byte[size];
            Array.Copy(mod, start + offset, blob, 0, size);
            byte[] plain;
            using (CasReader cas = new CasReader(new MemoryStream(blob))) plain = cas.Read();
            Tables t;
            Guid file = Parse(plain, out t).FileGuid;
            Change change = changes.FirstOrDefault(c => c.Entry.Guid == file);
            if (change != null && t.Class >= 0) {
                byte[] fixedBytes = change.Original == null ? plain : Restore(plain, change.Original, change);
                if (!Object.ReferenceEquals(fixedBytes, plain)) {
                    byte[] packed = Utils.CompressFile(fixedBytes);
                    int at = IndexOf(header, Utils.GenerateSha1(blob).ToByteArray());
                    Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found");
                    Utils.GenerateSha1(packed).ToByteArray().CopyTo(header, at);
                    BitConverter.GetBytes((long)fixedBytes.Length).CopyTo(header, at + 20);
                    blob = packed;
                    repaired++;
                }
            }
            blobs.Add(blob);
        }
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) { w.Write(offset); w.Write((long)blob.Length); offset += blob.Length; }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
        return repaired;
    }

    static object DelayField(EbxAsset asset) {
        object face = ((PointerRef)Get(asset.RootObject, "Interface")).Internal;
        return ((IEnumerable)Get(face, "Fields")).Cast<object>().Single(f => (int)Get(f, "Id") == Hash("SpawnDelay"));
    }

    static readonly Dictionary<Guid, int> partsBefore = new Dictionary<Guid, int>();

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        int delay = int.Parse(args[3]);
        string groups = args.Length > 4 ? args[4].ToUpperInvariant() : "PTCK";
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Points-" + groups + ".fbmod");
        EbxAssetEntry baseEntry = am.GetEbxEntry(BaseSpawner);
        EbxAssetEntry request = am.GetEbxEntry("Gameplay/Weapons/FieldKits/FieldKit_SpawnRequest");
        List<EbxAssetEntry> planes = Vehicles.Where(n => groups.Contains(n.StartsWith("Pilot") ? "P" : n.StartsWith("Tanker") ? "T" : "C")).Select(n => am.GetEbxEntry(BaseSpawner + "_" + n)).ToList();
        List<EbxAssetEntry> kits = am.EnumerateEbx().Where(e => e.Type == "SpatialPrefabBlueprint" && e.DependentAssets.Contains(request.Guid)
            && !e.Name.ToLowerInvariant().Contains("zonecontrol") && groups.Contains("K")).OrderBy(e => e.Name).ToList();
        var prefabs = planes.Concat(kits).ToList();
        var registries = am.EnumerateEbx().Where(e => e.Type == "NetworkRegistryAsset" && !e.Name.ToLowerInvariant().Contains("/sp/")
            && prefabs.Any(p => e.DependentAssets.Contains(p.Guid))).OrderBy(e => e.Name).ToList();
        Prime(am.GetEbx(baseEntry, true));
        foreach (EbxAssetEntry entry in prefabs) Prime(am.GetEbx(entry, true));
        Prime(am.GetEbx(registries[0], true));

        var flags = new HashSet<uint>();
        foreach (EbxAssetEntry entry in prefabs.Concat(new[] { baseEntry, request }))
            foreach (object o in am.GetEbx(entry).Objects)
                if (o.GetType().GetProperty("Flags") != null) flags.Add(Convert.ToUInt32(Get(o, "Flags")));

        var changes = new List<Change>();
        foreach (EbxAssetEntry entry in planes) {
            EbxAsset asset = am.GetEbx(entry, true);
            var spawner = asset.Objects.Where(o => {
                PropertyInfo p = o.GetType().GetProperty("Blueprint");
                if (p == null || p.PropertyType != typeof(PointerRef)) return false;
                PointerRef r = (PointerRef)p.GetValue(o, null);
                return r.Type == PointerRefType.External && r.External.FileGuid == baseEntry.Guid;
            }).ToList();
            Need(spawner.Count == 1, "expected one spawn point in " + entry.Filename);
            // args[5]: "T=3:7,P=2:30,C=3:2.5" = kind = extra copies : metres between neighbours
            string kind = entry.Filename.Contains("Pilot") ? "P" : entry.Filename.Contains("Tanker") ? "T" : "C";
            string[] plan = args[5].Split(',').Single(x => x.StartsWith(kind + "=")).Substring(2).Split(':');
            int count = int.Parse(plan[0]);
            float step = float.Parse(plan[1], System.Globalization.CultureInfo.InvariantCulture);
            object own = ((PointerRef)Get(asset.RootObject, "Interface")).Internal;
            var inside = ((IList)Get(asset.RootObject, "Objects")).Cast<PointerRef>().Where(p => p.Type == PointerRefType.Internal)
                .Select(p => (object)p.Internal).Where(o => !Object.ReferenceEquals(o, own)).ToList();
            partsBefore[entry.Guid] = Islands(asset);
            var made = new List<Change>();
            for (int k = 0; k < count; k++) made.Add(Duplicate(entry, asset, inside, flags, step * (k / 2 + 1) * (k % 2 == 0 ? 1 : -1)));
            foreach (Change c in made) c.Total = made.Last().Total;
            changes.AddRange(made);
            am.ModifyEbx(entry.Name, asset);
            Console.WriteLine("  spawn  {0}: {1} extra copies", entry.Filename, count);
        }
        foreach (EbxAssetEntry entry in kits) {
            EbxAsset asset = am.GetEbx(entry, true);
            object face = ((PointerRef)Get(asset.RootObject, "Interface")).Internal;
            var originals = ((IList)Get(asset.RootObject, "Objects")).Cast<PointerRef>().Where(p => p.Type == PointerRefType.Internal)
                .Select(p => (object)p.Internal).Where(o => !Object.ReferenceEquals(o, face)).ToList();
            byte[] game;
            using (Stream s = am.GetEbxStream(entry))
            using (MemoryStream bytes = new MemoryStream()) { s.CopyTo(bytes); game = bytes.ToArray(); }
            object field = DelayField(asset);
            string was = Get(field, "Value").ToString();
            Set(field, "Value", new CString("Float32 " + delay));
            // The crate on many maps is level scenery, so the copy stays in the same crate instead of hanging beside it.
            Change kit = Duplicate(entry, asset, originals, flags, 0);
            kit.Original = game;
            changes.Add(kit);
            am.ModifyEbx(entry.Name, asset);
            Console.WriteLine("  kit    {0}: {1} objects copied, delay {2} -> {3}", entry.Filename, originals.Count, was.Replace("Float32 ", ""), delay);
        }

        var expected = new Dictionary<EbxAssetEntry, List<PointerRef>>();
        int additions = 0;
        foreach (EbxAssetEntry registry in registries) {
            EbxAsset asset = am.GetEbx(registry, true);
            IList objects = (IList)Get(asset.RootObject, "Objects");
            var added = new List<PointerRef>();
            foreach (PointerRef p in Registered(asset).Where(p => p.Type == PointerRefType.External)) {
                foreach (Change change in changes.Where(c => c.Entry.Guid == p.External.FileGuid)) {
                    Guid copy;
                    if (change.Added.TryGetValue(p.External.ClassGuid, out copy))
                        added.Add(new PointerRef(new EbxImportReference { FileGuid = change.Entry.Guid, ClassGuid = copy }));
                }
            }
            if (added.Count == 0) continue;
            foreach (PointerRef p in added) objects.Add(p);
            expected[registry] = Registered(asset);
            am.ModifyEbx(registry.Name, asset);
            additions += added.Count;
        }
        Console.WriteLine("  network registries updated: {0} ({1} entries added)", expected.Count, additions);

        ModSettings settings = new ModSettings { Title = "BF1 Points " + groups, Author = "local", Category = "Gameplay",
            Version = "2.0", Description = "Second plane, tank and cavalry spawn points, second elite kit points, kits return after " + delay + " seconds." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Console.WriteLine("  files with the lost field put back: {0}", Repair(path, changes));

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == changes.Select(c => c.Entry.Guid).Distinct().Count() + expected.Count && files.All(r => r.Type == ModResourceType.Ebx), "mod holds unexpected resources: " + files.Count);
        Func<EbxAssetEntry, EbxAsset> stored = entry => {
            var file = files.Single(r => String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file))))
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(cas.Read()), App.FileSystem))
                return reader.ReadAsset<EbxAsset>();
        };
        foreach (Change c in changes) {
            EbxAsset asset = stored(c.Entry);
            Need(asset.Objects.Count() == am.GetEbx(c.Entry, false).Objects.Count() || asset.Objects.Count() > c.Objects, "objects missing in " + c.Entry.Filename);
            for (int n = 0; n < 3; n++) {
                IList list = (IList)Get(asset.RootObject, Lists[n]);
                Need(list.Count == c.Total[n] && list.Cast<object>().All(x => (Get(x, "Source") is PointerRef) && ((PointerRef)Get(x, "Source")).Type != PointerRefType.Null), Lists[n] + " are wrong in " + c.Entry.Filename);
            }
            var ids = new HashSet<Guid>(asset.Objects.Where(Exported).Select(Id));
            Need(c.Added.All(p => ids.Contains(p.Key) && ids.Contains(p.Value)), "copied objects are missing in " + c.Entry.Filename);
        }
        foreach (var group in changes.Where(c => c.Original == null).GroupBy(c => c.Entry)) {
            var places = stored(group.Key).Objects.Where(o => {
                PropertyInfo p = o.GetType().GetProperty("Blueprint");
                if (p == null || p.PropertyType != typeof(PointerRef)) return false;
                PointerRef r = (PointerRef)p.GetValue(o, null);
                return r.Type == PointerRefType.External && r.External.FileGuid == baseEntry.Guid;
            }).Select(o => Convert.ToString(Get(Get(Get(o, "BlueprintTransform"), "trans"), "x"), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Need(places.Length == group.Count() + 1, "wrong number of points in " + group.Key.Filename);
            int before = partsBefore[group.Key.Guid];
            int after = Islands(stored(group.Key));
            Console.WriteLine("  {0}: separate parts {1} -> {2}", group.Key.Filename, before, after);
            Need(after == before * (group.Count() + 1), "points still share objects in " + group.Key.Filename);
            Console.WriteLine("  {0}: {1} points, sideways at {2}", group.Key.Filename, places.Length, string.Join(" / ", places));
        }
        foreach (var pair in expected) {
            List<PointerRef> list = Registered(stored(pair.Key));
            Need(list.Count == pair.Value.Count && Enumerable.Range(0, list.Count).All(i => list[i].Type == pair.Value[i].Type
                && (list[i].Type != PointerRefType.External || (list[i].External.FileGuid == pair.Value[i].External.FileGuid && list[i].External.ClassGuid == pair.Value[i].External.ClassGuid))),
                "registry differs: " + pair.Key.Name);
        }
        Console.WriteLine("verified {0}: {1} prefabs, {2} registries, {3} bytes", Path.GetFileName(path), changes.Count, expected.Count, new FileInfo(path).Length);
    }
}
}
