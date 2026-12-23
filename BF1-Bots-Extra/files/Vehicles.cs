// Builds the vehicle mod of the BF1 Bots Extra menu from files\vehicles.txt, on the player's PC.
// It changes chosen values inside the game's ORIGINAL file bytes (nothing is re-serialized) and writes one .fbmod.
// Usage: Vehicles.exe <frostyDir> <gameDir> <vehicles.txt> <out.fbmod>
//   vehicles.txt (tabs, one kind per line; the 2nd field is the game's files separated by ';'; key=value pairs after it; a missing key = as in the game):
//     V <vehicle files>  hp parts repair regen power gear turn turret boost boosttime crash
//     G <gun files>      mag rof reload bolt heat cool penalty damage radius speed
//     E <ability file>   cooldown charges
//     P <wing files>     turn
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace BotsExtraVehicles {
internal static class Program {
    static string frosty;

    [STAThread]
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Console.OutputEncoding = new UTF8Encoding(false);
        try { return Tool.Run(args); }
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

internal sealed class Patch1 {
    public EbxAssetEntry Entry;
    public byte[] Patched;
    public EbxAsset Asset;
    public Guid File;
}

// The parts of an EBX file that the second firing mode needs. Save() gives back the original bytes when nothing changed.
internal sealed class Ebx {
    byte[] header;                                          // the first 64 bytes
    public List<byte[]> Imports = new List<byte[]>();       // 32 bytes: file guid, object guid
    byte[] names, fields, classes, strings, data, arrayData;
    List<ushort[]> groups = new List<ushort[]>();           // class, number of objects
    public List<uint[]> Arrays = new List<uint[]>();        // offset, count, class
    int exportedGroups;
    public IList ClassTypes, FieldTypes;

    static byte[] Part(byte[] source, int at, int length) { byte[] part = new byte[length]; Array.Copy(source, at, part, 0, length); return part; }
    static int Up(int value, int step) { return (value + step - 1) / step * step; }
    static byte[] Join(params byte[][] parts) { var all = new MemoryStream(); foreach (byte[] p in parts) all.Write(p, 0, p.Length); return all.ToArray(); }

    public string ClassName(int index) { return (string)((dynamic)ClassTypes[index]).Name; }

    public Ebx(byte[] file) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(file), App.FileSystem)) {
            reader.ReadAsset<EbxAsset>();
            ClassTypes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            FieldTypes = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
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
        int pad = Up(64 + (int)tables.Length, 16) - 64 - (int)tables.Length;
        tables.Write(new byte[pad], 0, pad);
        foreach (uint[] a in Arrays) foreach (uint v in a) tables.Write(BitConverter.GetBytes(v), 0, 4);
        pad = Up(64 + (int)tables.Length, 16) - 64 - (int)tables.Length;
        tables.Write(new byte[pad], 0, pad);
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

    // Where each number, enum and flag of the file is stored: the same paths as Tool.Floats -> offset in the file.
    // Read from the file's own field tables, so nothing has to be searched for.
    public Dictionary<string, int> Places() {
        var found = new Dictionary<string, int>();
        List<int> starts = ObjectStarts();
        int dataAt = BitConverter.ToInt32(header, 4) + strings.Length;
        for (int n = 0; n < starts.Count - 1; n++) {
            int c = ClassOfObject(n);
            int start = starts[n] + ((int)((dynamic)ClassTypes[c]).Alignment == 4 ? -8 : 0);
            PlacesOf(c, data, dataAt, start, ClassName(c) + "#" + n, found);
        }
        return found;
    }

    void PlacesOf(int cls, byte[] part, int partAt, int start, string path, Dictionary<string, int> found) {
        dynamic c = ClassTypes[cls];
        for (int i = 0; i < (int)c.FieldCount; i++) {
            dynamic x = FieldTypes[(int)c.FieldIndex + i];
            EbxFieldType type = (EbxFieldType)x.DebugType;
            Place(type, (int)x.ClassRef, part, partAt, start + (type == EbxFieldType.Inherited ? 0 : (int)x.DataOffset), path, "." + (string)x.Name, found);
        }
    }

    void Place(EbxFieldType type, int cls, byte[] part, int partAt, int at, string path, string name, Dictionary<string, int> found) {
        switch (type) {
            case EbxFieldType.Inherited: PlacesOf(cls, part, partAt, at, path, found); break;      // the base class, same object
            case EbxFieldType.Struct: PlacesOf(cls, part, partAt, at, path + name, found); break;
            case EbxFieldType.Float32: case EbxFieldType.Int32: case EbxFieldType.UInt32: case EbxFieldType.Enum: case EbxFieldType.Boolean:
                found[path + name] = partAt + at;
                break;
            case EbxFieldType.Array:
                uint[] array = Arrays[(int)BitConverter.ToUInt32(part, at)];
                if (array[1] == 0) break;
                dynamic element = FieldTypes[(int)((dynamic)ClassTypes[(int)array[2]]).FieldIndex];
                EbxFieldType kind = (EbxFieldType)element.DebugType;
                int size = 4;
                if (kind == EbxFieldType.Boolean) size = 1;
                else if (kind == EbxFieldType.Struct) { dynamic s = ClassTypes[(int)element.ClassRef]; size = Up((int)s.Size, (int)s.Alignment); }
                int arraysAt = BitConverter.ToInt32(header, 4) + strings.Length + data.Length;
                for (int i = 0; i < array[1]; i++)
                    Place(kind, (int)element.ClassRef, arrayData, arraysAt, (int)array[0] + i * size, path, name + "[" + i + "]", found);
                break;
        }
    }

    public uint ReadU32(int at) { return BitConverter.ToUInt32(data, at); }
    public void WriteBytes(int at, byte[] value) { value.CopyTo(data, at); }

    // The field of a class by its name, from the reader's own field table.
    public dynamic Field(int cls, string name) {
        dynamic c = ClassTypes[cls];
        for (int i = 0; i < (int)c.FieldCount; i++) { dynamic x = FieldTypes[(int)c.FieldIndex + i]; if ((string)x.Name == name) return x; }
        throw new InvalidDataException("no field " + name + " in class " + cls);
    }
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

    static int IndexOf(byte[] data, byte[] needle, int limit) {
        for (int p = 0; p + needle.Length <= limit; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) return p;
        }
        return -1;
    }

    // Frosty's writer re-serialized every file. Put the patched original bytes in their place.
    static void Replace(string path, List<Patch1> weapons) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == weapons.Count, "mod data table holds " + count + " entries");
        int start = table + 16 * count;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        cache.Begin(header, weapons.Select(w => w.Entry.Name));
        var blobs = new List<byte[]>();
        for (int i = 0; i < count; i++) {
            int offset = (int)BitConverter.ToInt64(mod, table + 16 * i), size = (int)BitConverter.ToInt64(mod, table + 16 * i + 8);
            byte[] old = new byte[size];
            Array.Copy(mod, start + offset, old, 0, size);
            byte[] plain;
            using (CasReader cas = new CasReader(new MemoryStream(old))) plain = cas.Read();
            IList a, b;
            Guid file = Parse(plain, out a, out b).FileGuid;
            Patch1 weapon = weapons.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(weapon.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray(), header.Length);
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + weapon.Entry.Name);
            cache.Block(weapon.Entry.Name, at);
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


    // Every float of a file by its path, e.g. "GunSwayData#1.Stand.Zoom.BaseValue.MinAngle". Links are not followed.
    static Dictionary<string, object> Floats(EbxAsset asset) {
        var found = new Dictionary<string, object>();
        int index = 0;
        foreach (object o in asset.Objects) Walk(o, o.GetType().Name + "#" + index++, found, 0);
        return found;
    }

    static void Walk(object o, string path, Dictionary<string, object> found, int depth) {
        if (o == null || depth > 12) return;
        if (o is float || o is int || o is uint || o is bool) { found[path] = o; return; }
        Type t = o.GetType();
        if (t.IsEnum) { found[path] = Convert.ToInt32(o); return; }      // enums (FireLogicType) are 4-byte numbers in the file
        if (t.IsPrimitive || t.IsEnum || o is string || o is PointerRef || o is Guid || t.Name == "CString" || t.Name == "ResourceRef") return;
        IList list = o as IList;
        if (list != null) {
            for (int i = 0; i < list.Count; i++) Walk(list[i], path + "[" + i + "]", found, depth + 1);
            return;
        }
        foreach (PropertyInfo p in t.GetProperties()) {
            if (p.Name.StartsWith("__") || p.GetIndexParameters().Length > 0) continue;
            Walk(p.GetValue(o, null), path + "." + p.Name, found, depth + 1);
        }
    }

    // Writes a marker at every aligned place and notes which single value answered: path -> byte offset.
    static Dictionary<string, int> Offsets(byte[] original, Dictionary<string, object> values, HashSet<string> wanted) {
        const float Marker = 123456.75f;
        const int IntMarker = 987654321;
        bool ints = wanted.Any(k => values[k] is int || values[k] is uint), floats = wanted.Any(k => values[k] is float);
        var patterns = new HashSet<int>(wanted.Select(k => values[k] is float ? BitConverter.ToInt32(BitConverter.GetBytes((float)values[k]), 0) : unchecked((int)Convert.ToInt64(values[k]))));
        var found = new Dictionary<string, int>();
        for (int at = BitConverter.ToInt32(original, 4); at + 4 <= original.Length && found.Count < wanted.Count; at += 4) {
            int raw = BitConverter.ToInt32(original, at);
            if (!patterns.Contains(raw)) continue;          // only places that hold one of the wanted current values
            foreach (bool asInt in new[] { false, true }) {
                if (asInt ? !ints : !floats) continue;
                byte[] test = (byte[])original.Clone();
                if (asInt) BitConverter.GetBytes(IntMarker).CopyTo(test, at); else BitConverter.GetBytes(Marker).CopyTo(test, at);
                List<string> hits;
                try {
                    IList a, b;
                    hits = Floats(Parse(test, out a, out b)).Where(x => asInt ? ((x.Value is int || x.Value is uint) && Convert.ToInt64(x.Value) == IntMarker) : (x.Value is float && (float)x.Value == Marker)).Select(x => x.Key).ToList();
                }
                catch (Exception) { continue; }
                if (hits.Count != 1 || !wanted.Contains(hits[0])) continue;
                Need(!found.ContainsKey(hits[0]), "one value answers to two places: " + hits[0]);
                found[hits[0]] = at;
                break;
            }
        }
        return found;
    }

    // Bool values are one byte (0 or 1). Each candidate byte is flipped in a copy: it is the place if that changes exactly one value, a wanted one.
    static Dictionary<string, int> FlagOffsets(byte[] original, Dictionary<string, object> values, HashSet<string> wanted) {
        var found = new Dictionary<string, int>();
        var current = new HashSet<byte>(wanted.Select(k => (byte)((bool)values[k] ? 1 : 0)));
        for (int at = BitConverter.ToInt32(original, 4); at < original.Length && found.Count < wanted.Count; at++) {
            if (!current.Contains(original[at])) continue;
            byte[] test = (byte[])original.Clone();
            test[at] = (byte)(1 - test[at]);
            Dictionary<string, object> after;
            try {
                IList a, b;
                after = Floats(Parse(test, out a, out b));
            }
            catch (Exception) { continue; }
            if (after.Count != values.Count || !values.Keys.All(after.ContainsKey)) continue;
            var changed = values.Keys.Where(k => !after[k].Equals(values[k])).ToList();
            if (changed.Count != 1 || !wanted.Contains(changed[0])) continue;
            Need(!found.ContainsKey(changed[0]), "one value answers to two places: " + changed[0]);
            found[changed[0]] = at;
        }
        return found;
    }

    // The places of the wanted values from the file's own field tables, without a search.
    // Null when a place is missing, does not hold the current value, two values share it, or anything fails.
    static Dictionary<string, int> QuickPlaces(byte[] original, Dictionary<string, object> before, ICollection<string> wanted) {
        try {
            Dictionary<string, int> all = new Ebx(original).Places();
            var found = new Dictionary<string, int>();
            var used = new HashSet<int>();
            foreach (string path in wanted) {
                int at;
                if (!before.ContainsKey(path) || !all.TryGetValue(path, out at)) return null;
                byte[] now = Bytes(before[path]);
                if (at < 0 || at + now.Length > original.Length) return null;
                if (!original.Skip(at).Take(now.Length).SequenceEqual(now)) return null;
                if (!used.Add(at)) return null;
                found[path] = at;
            }
            return found;
        }
        catch (Exception) { return null; }
    }

    // Writes the new values into a copy of the original bytes, parses it again and checks both. Returns the new bytes.
    static byte[] Patched(byte[] original, Dictionary<string, object> before, Dictionary<string, object> target, Dictionary<string, int> places, out EbxAsset result) {
        Need(places.Count == target.Count, string.Format("found {0} of {1} values", places.Count, target.Count));
        byte[] patched = (byte[])original.Clone();
        foreach (var pair in target) Bytes(pair.Value).CopyTo(patched, places[pair.Key]);
        IList a, b;
        result = Parse(patched, out a, out b);
        Dictionary<string, object> after = Floats(result);
        Need(after.Count == before.Count, "value count changed");
        object expected;
        foreach (var pair in before)
            Need(after[pair.Key].Equals(target.TryGetValue(pair.Key, out expected) ? expected : pair.Value), "wrong value of " + pair.Key);
        return patched;
    }

    static byte[] Bytes(object v) {
        if (v is bool) return new[] { (byte)((bool)v ? 1 : 0) };
        if (v is int) return BitConverter.GetBytes((int)v);
        if (v is uint) return BitConverter.GetBytes((uint)v);
        return BitConverter.GetBytes((float)v);
    }

    static readonly EditCache cache = new EditCache();

    static double Num(string text) { return double.Parse(text, CultureInfo.InvariantCulture); }

    static void Add(List<Rule> rules, string asset, string path, string how, double number) {
        rules.Add(new Rule { Asset = asset, Path = new Regex(path), How = how, Number = number });
    }

    static Dictionary<string, object> Values(AssetManager am, string asset) {
        EbxAssetEntry entry = am.GetEbxEntry(asset);
        if (entry == null) return null;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) {
            s.CopyTo(copy);
            IList a, b;
            return Floats(Parse(copy.ToArray(), out a, out b));
        }
    }

    // The projectile files a gun fires (FiringFunctionData.Shot.ProjectileData), e.g. a grenade with its explosion.
    static List<string> Projectiles(AssetManager am, string asset) {
        var found = new List<string>();
        EbxAssetEntry entry = am.GetEbxEntry(asset);
        Need(entry != null, "no such file: " + asset);
        byte[] data;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); data = copy.ToArray(); }
        IList a, b;
        foreach (object o in Parse(data, out a, out b).Objects) {
            if (o == null || o.GetType().Name != "FiringFunctionData") continue;
            object shot = o.GetType().GetProperty("Shot").GetValue(o, null);
            object link = shot.GetType().GetProperty("ProjectileData").GetValue(shot, null);
            if (!(link is PointerRef)) continue;
            PointerRef pr = (PointerRef)link;
            if (pr.Type != PointerRefType.External) continue;
            EbxAssetEntry target = am.GetEbxEntry(pr.External.FileGuid);
            // Only exploding projectiles: plain bullets are shared by many guns.
            // Never outside the vehicle folders: the cavalry throws the infantry's own AT grenade.
            if (target != null && target.Name.IndexOf("/Vehicles/", StringComparison.OrdinalIgnoreCase) >= 0 && !found.Contains(target.Name) && Values(am, target.Name).Keys.Any(k => k.StartsWith("VeniceExplosionEntityData#")))
                found.Add(target.Name);
        }
        return found;
    }

    static void AddAll(List<Rule> rules, IEnumerable<string> assets, string path, string how, double number) {
        foreach (string s in assets) Add(rules, s, path, how, number);
    }

    // The files of a line plus the projectiles its guns fire (Projectiles), without repeats.
    static List<string> WithProjectiles(AssetManager am, string[] assets) {
        var all = new List<string>(assets);
        foreach (string s in assets) all.AddRange(Projectiles(am, s));
        return all.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // vehicles.txt -> exact value rules. Line kinds: V vehicle, G gun, E ability, P plane wing.
    static List<Rule> Translate(AssetManager am, string file) {
        var rules = new List<Rule>();
        if (!File.Exists(file)) return rules;
        foreach (string raw in File.ReadAllLines(file, Encoding.UTF8)) {
            string line = raw.Trim('﻿', ' ', '\r');
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] p = line.Split('\t');
            try {
                if (cache.Restore(line, rules)) continue;
                int start = rules.Count;
                string kind = p[0];
                string[] assets = p[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                Need(assets.Length > 0, "no file in line");
                foreach (string pair in p.Skip(2)) {
                    int at = pair.IndexOf('=');
                    if (at <= 0) continue;
                    string key = pair.Substring(0, at);
                    double v = Num(pair.Substring(at + 1));
                    switch (kind + key) {
                        case "Vhp": {
                            // The factor comes from the first file's front health; every health value of every file gets it.
                            var values = Values(am, assets[0]);
                            Need(values != null, "no such file: " + assets[0]);
                            var front = values.FirstOrDefault(x => Regex.IsMatch(x.Key, @"^VehicleEntityData#\d+\.FrontHealthZone\.MaxHealth$"));
                            Need(front.Key != null && Convert.ToDouble(front.Value) > 0 && v > 0, "no front health in " + assets[0]);
                            double factor = v / Convert.ToDouble(front.Value);
                            AddAll(rules, assets, @"^VehicleEntityData#\d+\.((Front|Rear|Left|Right|Top)HealthZone\.MaxHealth|DisabledDamageThreshold|ClearDisabledDamageThreshold|LowHealthThreshold)$", "mul", factor);
                            AddAll(rules, assets, @"^HorseHealthComponentData#\d+\.MaxHealth$", "mul", factor);
                            break;
                        }
                        case "Vparts": AddAll(rules, assets, @"^AngleDamageEntityData#\d+\.MaxHealth$", "mul", v); break;
                        case "Vrepair": AddAll(rules, assets, @"^VehicleEntityData#\d+\.RepairRateModifier$", "mul", v); break;
                        case "Vregen": AddAll(rules, assets, @"^VehicleEntityData#\d+\.RegenerationRate$", "set", v); break;
                        case "Vcrash": AddAll(rules, assets, @"^VehicleEntityData#\d+\.VelocityDamageMagnifier$", "mul", v); break;
                        case "Vpower":
                            AddAll(rules, assets, @"^CombustionEngineConfigData#\d+\.EnginePowerMultiplier$", "mulpos", v);
                            AddAll(rules, assets, @"^(JetEngineConfigData|PropellerEngineConfigData)#\d+\.ForceMagnitudeMultiplier$", "mulpos", v);
                            break;
                        case "Vgear":
                            if (v > 0) {
                                AddAll(rules, assets, @"^GearboxConfigData#\d+\.(ForwardGearRatios|ReverseGearRatios)\[\d+\]$", "mul", 1 / v);
                                AddAll(rules, assets, @"^GearboxConfigData#\d+\.(ForwardGearSpeeds|ReverseGearSpeeds)\[\d+\]$", "mulpos", v);
                                AddAll(rules, assets, @"^CombustionEngineConfigData#\d+\.MaxReverseSpeed$", "mulpos", v);
                            }
                            break;
                        case "Vturn":
                            if (v > 0) {
                                AddAll(rules, assets, @"^WheelConfig(Tracked)?Data#\d+\.SteeringSensitivity\[\d+\]\.SteeringSensitivity$", "mul", v);
                                AddAll(rules, assets, @"^VehicleConfigData#\d+\.Input\.Yaw(InertiaInDuration|InertiaOutDuration)$", "mulpos", 1 / v);
                                AddAll(rules, assets, @"^TrackedSteeringConfig#\d+\.YawAsThrottleScale$", "mul", v);
                            }
                            break;
                        case "Vturret": AddAll(rules, assets, @"^AimingAngularSpeedConstraintDataProviderEntityData#\d+\.AimingAngularSpeedConstraints\.(YawSpeed|PitchSpeed)$", "mulpos", v); break;
                        case "Vboost": AddAll(rules, assets, @"^JetEngineConfigData#\d+\.Boost\.ForwardStrength$", "boost", v); break;
                        case "Vboosttime": AddAll(rules, assets, @"^JetEngineConfigData#\d+\.Boost\.DissipationTime$", "mulpos", v); break;
                        case "Gmag": AddAll(rules, assets, @"\.MagazineCapacity$", "mag", v); break;
                        case "Grof": AddAll(rules, assets, @"^FiringFunctionData#\d+\.FireLogic\.(RateOfFire|RateOfFireForBurst)$", "set", v); break;
                        case "Greload":
                            if (v > 0) AddAll(rules, assets, @"^FiringFunctionData#\d+\..*\.(ReloadTime|ReloadTimeBulletsLeft|ReloadTimerArray\[\d+\])$", "mulpos", 1 / v);
                            break;
                        case "Gbolt":
                            if (v > 0) AddAll(rules, assets, @"\.BoltAction\.(BoltActionTime|BoltActionDelay)$", "mulpos", 1 / v);
                            break;
                        case "Gheat":
                            if (v == 0) AddAll(rules, assets, @"\.OverHeat\.HeatPerBullet$", "set", 0);
                            else if (v > 0) AddAll(rules, assets, @"\.OverHeat\.HeatPerBullet$", "mulpos", 1 / v);
                            break;
                        case "Gcool": AddAll(rules, assets, @"\.OverHeat\.HeatDropPerSecond$", "mulpos", v); break;
                        case "Gpenalty": AddAll(rules, assets, @"\.OverHeat\.OverHeatPenaltyTime$", "mul", v); break;
                        case "Gspeed":
                            if (v > 0) AddAll(rules, assets, @"\.InitialSpeed\.z$", "mulpos", v);
                            break;
                        case "Gdamage":
                            foreach (string f in WithProjectiles(am, assets)) {
                                Add(rules, f, @"^VeniceExplosionEntityData#\d+\.BlastDamage$", "mul", v);
                                Add(rules, f, @"^(BulletEntityData|MissileEntityData|GrenadeEntityData)#\d+\..*(StartDamage|EndDamage)$", "mul", v);
                                Add(rules, f, @"^(MissileEntityData|GrenadeEntityData)#\d+\.Damage$", "mul", v);
                            }
                            break;
                        case "Gradius":
                            // Only explosions that do damage: the blast radii of each such explosion object.
                            if (v > 0) foreach (string f in WithProjectiles(am, assets)) {
                                var values = Values(am, f);
                                Need(values != null, "no such file: " + f);
                                foreach (var x in values) {
                                    Match m = Regex.Match(x.Key, @"^VeniceExplosionEntityData#(\d+)\.BlastDamage$");
                                    if (m.Success && Convert.ToDouble(x.Value) > 0)
                                        Add(rules, f, @"^VeniceExplosionEntityData#" + m.Groups[1].Value + @"\.(BlastRadius|InnerBlastRadius|ShockwaveRadius)$", "mulpos", v);
                                }
                            }
                            break;
                        case "Ecooldown": AddAll(rules, assets, @"^FiringFunctionData#\d+\..*\.ReloadTime$", "setpos", v); break;
                        case "Echarges": AddAll(rules, assets, @"\.MagazineCapacity$", "mag", v); break;
                        case "Pturn": AddAll(rules, assets, @"^WingPhysicsData#\d+\.FlapLift$", "mul", v); break;
                    }
                }
                cache.Remember(line, rules, start);
            }
            catch (Exception problem) { Console.WriteLine("skipped line: " + line + " (" + problem.Message + ")"); }
        }
        return rules;
    }

    // What one rule makes of the values it matched. Returns path -> new value.
    static Dictionary<string, double> Wanted(Rule rule, List<KeyValuePair<string, double>> matched) {
        var result = new Dictionary<string, double>();
        IEnumerable<KeyValuePair<string, double>> chosen = matched;
        if (rule.How == "mag") {
            // The real magazine sizes; 1 only if the gun has nothing bigger (single shot), never -1 or 0.
            chosen = matched.Any(x => x.Value > 1) ? matched.Where(x => x.Value > 1) : matched.Where(x => x.Value == 1);
        }
        foreach (var x in chosen) {
            if (!double.IsNaN(rule.Only) && x.Value != rule.Only) continue;
            double now = x.Value, want;
            switch (rule.How) {
                case "mag": case "set": want = rule.Number; break;
                case "mul": want = now * rule.Number; break;
                case "mulpos": if (now <= 0) continue; want = now * rule.Number; break;
                case "boost": want = 1 + (now - 1) * rule.Number; break;
                case "setpos": if (now <= 0) continue; want = rule.Number; break;
                default: continue;
            }
            result[x.Key] = want;
        }
        return result;
    }

    internal static int Run(string[] args) {
        cache.Open(ref args, "Vehicles");
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.GetFullPath(args[3]);
        if (File.Exists(path)) File.Delete(path);
        var rules = Translate(am, args[2]);
        var files = new List<Patch1>();
        foreach (var byAsset in rules.GroupBy(r => r.Asset, StringComparer.OrdinalIgnoreCase)) {
            try {
                EbxAssetEntry entry = am.GetEbxEntry(byAsset.Key);
                Need(entry != null, "no such file");
                string key = cache.Key(byAsset);
                byte[] cached;
                if (cache.Get(key, out cached)) {
                    if (cached.Length == 0) continue;
                    files.Add(new Patch1 { Entry = entry, Patched = cached });
                    continue;
                }
                byte[] original;
                using (Stream s = am.GetEbxStream(entry))
                using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
                IList a, b;
                Dictionary<string, object> before = Floats(Parse(original, out a, out b));
                var target = new Dictionary<string, object>();
                foreach (Rule rule in byAsset) {
                    var matched = before.Where(x => rule.Path.IsMatch(x.Key)).Select(x => new KeyValuePair<string, double>(x.Key, Convert.ToDouble(x.Value))).ToList();
                    foreach (var pair in Wanted(rule, matched)) {
                        object old = before[pair.Key];
                        double want = pair.Value;
                        if (!(old is float)) want = Math.Max(0, Math.Round(want));
                        object value = old is bool ? (object)(want != 0) : old is int ? (object)(int)want : old is uint ? (object)(uint)want : (object)(float)want;
                        if (!value.Equals(old)) target[pair.Key] = value; else target.Remove(pair.Key);
                    }
                }
                if (target.Count == 0) { cache.Put(key, new byte[0]); continue; }
                // The places come from the file's own field tables; if that fails, the values are searched for.
                Dictionary<string, int> quick = QuickPlaces(original, before, target.Keys);
                byte[] patched = null;
                EbxAsset result = null;
                if (quick != null) {
                    try { patched = Patched(original, before, target, quick, out result); }
                    catch (Exception) { quick = null; }
                }
                if (quick == null) {
                    Console.WriteLine("slow search: {0}", entry.Name.Split('/').Last());
                    // Numbers are found by their values, bools (one byte each) by flipping bytes.
                    var numbers = new HashSet<string>(target.Keys.Where(k => !(target[k] is bool)));
                    var flags = new HashSet<string>(target.Keys.Where(k => target[k] is bool));
                    Dictionary<string, int> places = Offsets(original, before, numbers);
                    foreach (var kv in FlagOffsets(original, before, flags)) places[kv.Key] = kv.Value;
                    patched = Patched(original, before, target, places, out result);
                }
                Console.WriteLine("{0}: {1} values", entry.Name.Split('/').Last(), target.Count);
                cache.Put(key, patched);
                files.Add(new Patch1 { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid });
            }
            catch (Exception problem) { Console.WriteLine("skipped {0}: {1}", byAsset.Key.Split('/').Last(), problem.Message); }
        }
        if (files.Count == 0) { Console.WriteLine("nothing to change"); return 0; }

        if (!cache.Pack(path, files.Select(w => w.Entry.Name), files.ToDictionary(w => w.Entry.Name, w => w.Patched))) {
            foreach (Patch1 w in files) {
                if (w.Asset == null) {
                    IList classes, fields;
                    w.Asset = Parse(w.Patched, out classes, out fields);
                    w.File = w.Asset.FileGuid;
                }
                am.ModifyEbx(w.Entry.Name, w.Asset);
            }
            ModSettings settings = new ModSettings { Title = "BF1 Bots Extra Vehicles", Author = "BF1 Bots Extra", Category = "Gameplay", Version = "1.0",
                Description = "Vehicle settings chosen in the menu. Bots too." };
            new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
            Replace(path, files);
        }

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == files.Count, "mod holds unexpected resources: " + stored.Count);
        foreach (Patch1 w in files) {
            var file = stored.Single(r => String.Equals(r.Name, w.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(w.Patched), "stored bytes differ for " + w.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == w.Patched.Length, "resource record is wrong for " + w.Entry.Name);
        }
        cache.Save();
        Console.WriteLine("vehicle mod: {0} files", stored.Count);
        return 0;
    }
}
}
