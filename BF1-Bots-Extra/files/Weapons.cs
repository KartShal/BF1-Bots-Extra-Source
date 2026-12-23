// Builds the weapon mod of the BF1 Bots Extra menu from files\weapons.txt, on the player's PC.
// It changes chosen values inside the game's ORIGINAL file bytes (nothing is re-serialized) and writes one .fbmod.
// Usage: Weapons.exe <frostyDir> <gameDir> <weapons.txt> <out.fbmod> [base.fbmod]
//   --free-tank-rifle (anywhere after weapons.txt): the elite Tank Hunter rifle needs no support (bipod) to shoot or zoom.
//   --ported <New.fbmod> (anywhere after weapons.txt): the seven ported guns, whose files are in that mod and not in the game.
//                        The mod is built from those files (no base mod then); only the weapons.txt lines of those guns count.
//   --unlimited (with --ported): endless reserve ammo for the seven ported guns.
//   weapons.txt (tabs):  W <weapon asset> <sway files a;b> key=value ...   keys: mag rof reload bolt recoil spread hip aim speed pellets heat blast radius fire fire2
//                        (blast and radius change the gun's explosive projectile, found through its firing data)
//                        (fire and fire2: fire mode 0 single, 2 automatic, 3 burst; fire2 is the second mode; a gun with one mode gets it added; fire2 without fire keeps the gun's own first mode)
//                        Z <zoom asset> <new magnification>
//                        F <flamethrower fire damage factor>
//                        A <flare rounds> <flare reload> <flare rockets> <active flares>   (1 or empty = as in the game)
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

namespace BotsExtraWeapons {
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

internal sealed class Weapon {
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
    static void Replace(string path, List<Weapon> weapons) {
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
            Weapon weapon = weapons.Single(w => w.File == file);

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

    // OwnFirst: the gun keeps its own first fire mode; functions whose first mode equals Number are left alone.
    static readonly EditCache cache = new EditCache();

    static readonly double Half55 = Math.Tan(27.5 * Math.PI / 180);
    static double Num(string text) { return double.Parse(text, CultureInfo.InvariantCulture); }

    static void Add(List<Rule> rules, string asset, string path, string how, double number) {
        rules.Add(new Rule { Asset = asset, Path = new Regex(path), How = how, Number = number });
    }

    static bool FirstModeIs(Dictionary<string, object> values, string function, double mode) {
        object own;
        return values.TryGetValue(function + ".FireLogic.FireLogicType", out own) && Convert.ToDouble(own) == mode;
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
            if (target != null && !found.Contains(target.Name) && Values(am, target.Name).Keys.Any(k => k.StartsWith("VeniceExplosionEntityData#")))
                found.Add(target.Name);
        }
        if (found.Count == 0) Console.WriteLine("no exploding projectile in " + asset.Split('/').Last() + ": blast and radius skipped");
        return found;
    }

    // Indices of the firing modes (FiringFunctionData#index) that fire the named projectile file.
    static List<int> FiringOf(AssetManager am, string asset, string projectile) {
        var found = new List<int>();
        EbxAssetEntry entry = am.GetEbxEntry(asset);
        Need(entry != null, "no such file: " + asset);
        byte[] data;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); data = copy.ToArray(); }
        IList a, b;
        int index = 0;
        foreach (object o in Parse(data, out a, out b).Objects) {
            int at = index++;
            if (o == null || o.GetType().Name != "FiringFunctionData") continue;
            object shot = o.GetType().GetProperty("Shot").GetValue(o, null);
            object link = shot.GetType().GetProperty("ProjectileData").GetValue(shot, null);
            if (!(link is PointerRef)) continue;
            PointerRef pr = (PointerRef)link;
            if (pr.Type != PointerRefType.External) continue;
            EbxAssetEntry target = am.GetEbxEntry(pr.External.FileGuid);
            if (target != null && target.Name.EndsWith("/" + projectile)) found.Add(at);
        }
        Need(found.Count > 0, "no firing mode with " + projectile);
        return found;
    }

    // The menu's choices -> exact value rules.
    // The seven ported guns: their files are in New.fbmod, not in the game.
    static bool IsPorted(string asset) {
        return asset.StartsWith("gameplay/weapons/ports/", StringComparison.OrdinalIgnoreCase) || asset.StartsWith("gameplay/weapons/smg/mp28_bfv/", StringComparison.OrdinalIgnoreCase);
    }

    // ported: the lines of the ported guns; otherwise the lines of the game's own guns.
    static List<Rule> Translate(AssetManager am, string file, bool ported) {
        var rules = new List<Rule>();
        if (!File.Exists(file)) return rules;
        const string Fire = @"^FiringFunctionData#\d+\.";
        const string AimSway = @"(\.Dispersion\[(4|5|6|12|13|14|20|21|22)\]|\.Zoom\.(BaseValue|Moving|Jumping))\.(MinAngle|MaxAngle|IncreasePerShot)$";
        const string HipSway = @"(\.Dispersion\[(0|1|2|3|7|8|9|10|11|15|16|17|18|19|23)\]|\.NoZoom\.\w+|\.Zoom\.Sprinting|\.StanceTransitionDispersion\[\d+\]\.MaxPenaltyValue|\.(Prone|Crouch|Stand)To\w+\.MaxPenaltyValue)\.(MinAngle|MaxAngle|IncreasePerShot)$";
        foreach (string raw in File.ReadAllLines(file, Encoding.UTF8)) {
            string line = raw.Trim('\uFEFF', ' ', '\r');
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] p = line.Split('\t');
            try {
                // The other kind of line is skipped without a word; Z, A and F belong to the game's own guns only.
                if (p[0] == "W" ? IsPorted(p[1]) != ported : ported) continue;
                if (cache.Restore(line, rules)) continue;
                int start = rules.Count;
                if (p[0] == "W") {
                    string asset = p[1];
                    string[] sways = p[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    double fireMode = double.NaN, secondMode = double.NaN;
                    // fire2 without a valid fire keeps the gun's own first mode (OwnFirst).
                    bool hasFire = false;
                    foreach (string pair in p.Skip(3)) {
                        double fv;
                        if (pair.StartsWith("fire=") && double.TryParse(pair.Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out fv) && (fv == 0 || fv == 2 || fv == 3)) hasFire = true;
                    }
                    foreach (string pair in p.Skip(3)) {
                        int at = pair.IndexOf('=');
                        if (at <= 0) continue;
                        string key = pair.Substring(0, at);
                        double v = Num(pair.Substring(at + 1));
                        switch (key) {
                            case "mag": Add(rules, asset, @"\.MagazineCapacity$", "mag", v); break;
                            case "rof":
                                Add(rules, asset, Fire + @"FireLogic\.(RateOfFire|RateOfFireForBurst)$", "set", v);
                                Add(rules, asset, @"\.AnimationSettings\.KickbackSpeedFactor$", "kick", v);
                                break;
                            case "reload":
                                if (v > 0) Add(rules, asset, Fire + @"FireLogic\.ReloadInfoArray\[\d+\]\.(ReloadTime|ReloadTimeBulletsLeft|ReloadTimerArray\[\d+\])$", "mulpos", 1 / v);
                                break;
                            case "bolt":
                                if (v > 0) Add(rules, asset, @"\.BoltAction\.(BoltActionTime|BoltActionDelay)$", "mulpos", 1 / v);
                                break;
                            case "speed":
                                if (v > 0) Add(rules, asset, @"\.InitialSpeed\.z$", "mulpos", v);
                                break;
                            case "recoil":
                                Add(rules, asset, Fire + @"FireLogic\.Recoil\.(Min|Max)RecoilAngle[XYZ]$", "mul", v);
                                foreach (string s in sways) Add(rules, s, @"\.(RecoilAmplitudeIncPerShot|HorizontalRecoilAmplitudeIncPerShotMin|HorizontalRecoilAmplitudeIncPerShotMax)$", "mul", v);
                                break;
                            case "spread":
                                Add(rules, asset, Fire + @"WeaponDispersion\.(.*\.(MinAngle|MaxAngle|IncreasePerShot)|MoveDispersionAngle|JumpDispersionAngle|MoveZoomedDispersionAngle|ProneTransitionDispersionAngle)$", "mul", v);
                                foreach (string s in sways) Add(rules, s, @"\.(MinAngle|MaxAngle|IncreasePerShot)$", "mul", v);
                                break;
                            // hip: spread from the hip (and the stance change penalty); aim: spread when aiming. hip=x aim=x is the same as spread=x.
                            case "hip":
                                Add(rules, asset, Fire + @"WeaponDispersion\.(.*\.(MinAngle|MaxAngle|IncreasePerShot)|MoveDispersionAngle|JumpDispersionAngle|ProneTransitionDispersionAngle)$", "mul", v);
                                foreach (string s in sways) Add(rules, s, HipSway, "mul", v);
                                break;
                            case "aim":
                                Add(rules, asset, Fire + @"WeaponDispersion\.MoveZoomedDispersionAngle$", "mul", v);
                                foreach (string s in sways) Add(rules, s, AimSway, "mul", v);
                                break;
                            // fire, fire2: 0 single, 2 automatic, 3 burst. A burst of fewer than 2 rounds becomes 3.
                            case "fire":
                            case "fire2":
                                if (key == "fire") fireMode = v; else secondMode = v;
                                if (v != 0 && v != 2 && v != 3) break;
                                Add(rules, asset, Fire + (key == "fire" ? @"FireLogic\.FireLogicType$" : @"FireLogic\.FireLogicTypeArray\[\d+\]$"), "set", v);
                                if (key == "fire2") rules[rules.Count - 1].OwnFirst = !hasFire;
                                if (v == 3) Add(rules, asset, Fire + @"Shot\.NumberOfBulletsPerBurst$", "atleast", 3);
                                break;
                            case "pellets": Add(rules, asset, @"\.Shot\.NumberOfBulletsPerShell$", "pellets", v); break;
                            // heat: 0 = no overheat; ×2 = half the heat per shot, so twice as many shots before it overheats.
                            case "heat":
                                if (v == 0) Add(rules, asset, @"\.OverHeat\.HeatPerBullet$", "set", 0);
                                else if (v > 0) Add(rules, asset, @"\.OverHeat\.HeatPerBullet$", "mulpos", 1 / v);
                                break;
                            case "blast":
                                foreach (string s in Projectiles(am, asset)) {
                                    Add(rules, s, @"^VeniceExplosionEntityData#\d+\.BlastDamage$", "mul", v);
                                    Add(rules, s, @"^(BulletEntityData|MissileEntityData)#\d+\.(StartDamage|EndDamage|Damage)$", "mul", v);
                                }
                                break;
                            case "radius":
                                if (v > 0) foreach (string s in Projectiles(am, asset))
                                    Add(rules, s, @"^VeniceExplosionEntityData#\d+\.(BlastRadius|InnerBlastRadius|ShockwaveRadius)$", "mulpos", v);
                                break;
                        }
                    }
                    // A valid second mode, different from a valid first one: a gun with one mode gets it too (grown in Run).
                    bool modes = (secondMode == 0 || secondMode == 2 || secondMode == 3) && (!hasFire || fireMode != secondMode);
                    if (modes) rules.Add(new Rule { Asset = asset, Path = new Regex(""), How = "grow", Number = secondMode, OwnFirst = !hasFire });
                }
                else if (p[0] == "Z") {
                    var values = Values(am, p[1]);
                    Need(values != null, "no such file: " + p[1]);
                    var fov = values.FirstOrDefault(x => x.Key.EndsWith(".FieldOfView") && x.Value is float);
                    Need(fov.Key != null, "no field of view in " + p[1]);
                    double oldX = Half55 / Math.Tan((float)fov.Value / 2 * Math.PI / 180);
                    double k = oldX / Num(p[2]);
                    Add(rules, p[1], @"\.(FieldOfView|FieldOfViewSP)$", "fov", k);
                    Add(rules, p[1], @"\.LookSpeedMultiplier$", "mul", k);
                }
                else if (p[0] == "A") {
                    // Signal flare: rounds per shot (DefaultValue 18), reload time and number of flares. 1 or empty = unchanged.
                    const string Flare = "Gameplay/Gadgets/Scout/FlareGun/FlareGun";
                    const string Signal = "Gameplay/Gadgets/Scout/FlareGun/Flare_Projectile_Signal";
                    double rounds = p.Length > 1 && p[1].Length > 0 ? Num(p[1]) : 1;
                    double reload = p.Length > 2 && p[2].Length > 0 ? Num(p[2]) : 1;
                    double rockets = p.Length > 3 && p[3].Length > 0 ? Num(p[3]) : 1;
                    double active = p.Length > 4 && p[4].Length > 0 ? Num(p[4]) : 0;
                    if (rounds != 1) rules.Add(new Rule { Asset = Signal, Path = new Regex(@"^IntEntityData#\d+\.DefaultValue$"), How = "mul", Number = rounds, Only = 18 });
                    if (rounds != 1) Add(rules, Signal, @"^FlareEntityData#\d+\.TimeToLive$", "mulpos", rounds);
                    if (active > 0) Add(rules, Signal, @"^FlareEntityData#\d+\.MaxCount$", "set", active);
                    if (reload != 1 || rockets != 1)
                        foreach (int i in FiringOf(am, Flare, "Runner_Flare_Unlit")) {
                            if (reload != 1) Add(rules, Flare, "^FiringFunctionData#" + i + @"\.Ammo\.AutoReplenishDelay$", "mulpos", 1 / reload);
                            if (rockets != 1) Add(rules, Flare, "^FiringFunctionData#" + i + @"\.Ammo\.NumberOfMagazines$", "mulpos", rockets);
                        }
                }
                else if (p[0] == "F") {
                    double v = Num(p[1]);
                    foreach (string s in new[] { "", "_SP_Player" })
                        Add(rules, "Gameplay/Weapons/FieldKits/FlameThrower/FlameThrower_projectile" + s, @"\.(DoTTickDamage|BlastDamage)$", "mul", v);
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
        if (rule.How == "pellets") chosen = matched.Any(x => x.Value > 1) ? matched.Where(x => x.Value > 1) : matched;
        if (rule.How == "endless") chosen = matched.Where(x => x.Value > 0);
        foreach (var x in chosen) {
            if (!double.IsNaN(rule.Only) && x.Value != rule.Only) continue;
            double now = x.Value, want;
            switch (rule.How) {
                case "mag": case "pellets": case "set": want = rule.Number; break;
                case "endless": want = -1; break;
                case "mul": want = now * rule.Number; break;
                case "mulpos": if (now <= 0) continue; want = now * rule.Number; break;
                case "atleast": if (now >= rule.Number) continue; want = rule.Number; break;
                case "kick": want = Math.Max(now, rule.Number / 600); break;
                case "fov": want = 2 * Math.Atan(Math.Tan(now / 2 * Math.PI / 180) * rule.Number) * 180 / Math.PI; break;
                default: continue;
            }
            result[x.Key] = want;
        }
        return result;
    }

    // Gives the second firing mode to every firing function whose list is empty (a gun with one mode, e.g. Automatico).
    // The list becomes a new array at the end of the array data; the field points to it. Other bytes do not move.
    // ownFirst: a function whose first mode is already `second` gets no list.
    static byte[] GrowFireModes(byte[] original, int second, bool ownFirst) {
        Ebx f = new Ebx(original);
        Need(f.Save().SequenceEqual(original), "save is not identical");
        IList a, b;
        Dictionary<string, object> before = Floats(Parse(original, out a, out b));
        List<int> starts = f.ObjectStarts();
        int added = 0;
        for (int n = 0; n < starts.Count - 1; n++) {
            int c = f.ClassOfObject(n);
            if (f.ClassName(c) != "FiringFunctionData") continue;
            dynamic logic = f.Field(c, "FireLogic");
            dynamic arr = f.Field((int)logic.ClassRef, "FireLogicTypeArray");
            int alignment = (int)((dynamic)f.ClassTypes[c]).Alignment;
            int at = starts[n] + (alignment == 4 ? -8 : 0) + (int)logic.DataOffset + (int)arr.DataOffset;
            int list = (int)f.ReadU32(at);
            if (f.Arrays[list][1] != 0) continue;
            if (ownFirst && FirstModeIs(before, "FiringFunctionData#" + n, second)) continue;
            f.Arrays.Add(new uint[] { 0, 0, (uint)(int)arr.ClassRef });
            f.Replace(f.Arrays.Count - 1, new List<byte[]> { BitConverter.GetBytes(second) });
            f.WriteBytes(at, BitConverter.GetBytes(f.Arrays.Count - 1));
            added++;
        }
        if (added == 0) return original;
        byte[] grown = f.Save();
        Dictionary<string, object> after = Floats(Parse(grown, out a, out b));
        var news = after.Keys.Where(k => !before.ContainsKey(k)).ToList();
        Need(news.Count == added, "new values: " + news.Count + ", lists added: " + added);
        foreach (var pair in before) Need(after.ContainsKey(pair.Key) && after[pair.Key].Equals(pair.Value), "old value changed: " + pair.Key);
        foreach (string k in news) Need(k.EndsWith("FireLogic.FireLogicTypeArray[0]") && Convert.ToInt64(after[k]) == second, "wrong new value: " + k);
        return grown;
    }

    // The new bytes of one file: the rules applied to its original bytes. Null when nothing changes.
    // Prints one line for the file. The file as it reads back comes in result.
    static byte[] Change(string name, byte[] original, IEnumerable<Rule> rules, out EbxAsset result) {
        result = null;
        // A gun with one firing mode gets the second one too: the original bytes are grown first.
        bool grown = false;
        Rule grow = rules.FirstOrDefault(r => r.How == "grow");
        if (grow != null) {
            byte[] more = GrowFireModes(original, (int)grow.Number, grow.OwnFirst);
            grown = !object.ReferenceEquals(more, original);
            original = more;
        }
        IList a, b;
        Dictionary<string, object> before = Floats(Parse(original, out a, out b));
        var target = new Dictionary<string, object>();
        foreach (Rule rule in rules) {
            if (rule.How == "grow") continue;
            var matched = before.Where(x => rule.Path.IsMatch(x.Key)).Select(x => new KeyValuePair<string, double>(x.Key, Convert.ToDouble(x.Value))).ToList();
            // OwnFirst: a list whose gun already has this mode as its first one is left alone.
            if (rule.OwnFirst) matched.RemoveAll(x => x.Key.Contains(".FireLogic.FireLogicTypeArray[") && FirstModeIs(before, x.Key.Substring(0, x.Key.IndexOf(".FireLogic.FireLogicTypeArray[")), rule.Number));
            foreach (var pair in Wanted(rule, matched)) {
                object old = before[pair.Key];
                double want = pair.Value;
                // Endless ammo is -1, so the clamp at 0 is left out for it.
                if (!(old is float) && rule.How != "endless") want = Math.Max(0, Math.Round(want));
                object value = old is bool ? (object)(want != 0) : old is int ? (object)(int)want : old is uint ? (object)(uint)want : (object)(float)want;
                if (!value.Equals(old)) target[pair.Key] = value; else target.Remove(pair.Key);
            }
        }
        if (target.Count == 0 && !grown) return null;
        // The places come from the file's own field tables; if that fails, the values are searched for.
        Dictionary<string, int> quick = QuickPlaces(original, before, target.Keys);
        byte[] patched = null;
        if (quick != null) {
            try { patched = Patched(original, before, target, quick, out result); }
            catch (Exception) { quick = null; }
        }
        if (quick == null) {
            Console.WriteLine("slow search: {0}", name.Split('/').Last());
            // Numbers are found by their values, bools (one byte each) by flipping bytes.
            var numbers = new HashSet<string>(target.Keys.Where(k => !(target[k] is bool)));
            var flags = new HashSet<string>(target.Keys.Where(k => target[k] is bool));
            Dictionary<string, int> places = Offsets(original, before, numbers);
            foreach (var kv in FlagOffsets(original, before, flags)) places[kv.Key] = kv.Value;
            patched = Patched(original, before, target, places, out result);
        }
        Console.WriteLine("{0}: {1} values", name.Split('/').Last(), target.Count);
        return patched;
    }

    internal static int Run(string[] args) {
        cache.Open(ref args, "Weapons");
        // --free-tank-rifle, --ported <New.fbmod> and --unlimited may come anywhere after weapons.txt; they are taken out, so args[4] stays the base mod.
        bool freeTankRifle = false, unlimited = false;
        string ported = null;
        var kept = args.Take(3).ToList();
        for (int i = 3; i < args.Length; i++) {
            if (args[i] == "--free-tank-rifle") freeTankRifle = true;
            else if (args[i] == "--unlimited") unlimited = true;
            else if (args[i] == "--ported") { Need(i + 1 < args.Length, "--ported needs the mod"); ported = args[++i]; }
            else kept.Add(args[i]);
        }
        args = kept.ToArray();
        Need(ported != null || !unlimited, "--unlimited needs --ported");
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.GetFullPath(args[3]);
        if (File.Exists(path)) File.Delete(path);
        if (ported != null) return RunPorted(am, args[2], path, Path.GetFullPath(ported), unlimited);
        var rules = Translate(am, args[2], false);
        if (freeTankRifle) Add(rules, "Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr", @"^SoldierWeaponData#\d+\.SupportIsRequiredFor(Shooting|Zooming)$", "set", 0);
        var files = new List<Weapon>();
        FrostyMod source = args.Length > 4 && File.Exists(args[4]) ? new FrostyMod(Path.GetFullPath(args[4])) : null;
        foreach (var byAsset in rules.GroupBy(r => r.Asset, StringComparer.OrdinalIgnoreCase)) {
            try {
                EbxAssetEntry entry = am.GetEbxEntry(byAsset.Key);
                Need(entry != null, "no such file");
                string key = cache.Key(byAsset);
                byte[] cached;
                if (cache.Get(key, out cached)) {
                    if (cached.Length == 0) continue;
                    files.Add(new Weapon { Entry = entry, Patched = cached });
                    continue;
                }
                byte[] original;
                var held = source == null ? null : source.Resources.SingleOrDefault(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
                if (held != null) {
                    using (CasReader cas = new CasReader(new MemoryStream(source.GetResourceData(held)))) original = cas.Read();
                } else {
                    using (Stream s = am.GetEbxStream(entry))
                    using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
                }
                EbxAsset result;
                byte[] patched = Change(entry.Name, original, byAsset, out result);
                if (patched == null) { cache.Put(key, new byte[0]); continue; }
                cache.Put(key, patched);
                files.Add(new Weapon { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid });
            }
            catch (Exception problem) { Console.WriteLine("skipped {0}: {1}", byAsset.Key.Split('/').Last(), problem.Message); }
        }
        if (files.Count == 0) { Console.WriteLine("nothing to change"); return 0; }

        if (!cache.Pack(path, files.Select(w => w.Entry.Name), files.ToDictionary(w => w.Entry.Name, w => w.Patched))) {
            foreach (Weapon w in files) {
                if (w.Asset == null) {
                    IList classes, fields;
                    w.Asset = Parse(w.Patched, out classes, out fields);
                    w.File = w.Asset.FileGuid;
                }
                am.ModifyEbx(w.Entry.Name, w.Asset);
            }
            ModSettings settings = new ModSettings { Title = "BF1 Bots Extra Weapons", Author = "BF1 Bots Extra", Category = "Gameplay", Version = "1.0",
                Description = "Weapon settings chosen in the menu. Bots too." };
            new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
            Replace(path, files);
        }

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == files.Count, "mod holds unexpected resources: " + stored.Count);
        foreach (Weapon w in files) {
            var file = stored.Single(r => String.Equals(r.Name, w.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(w.Patched), "stored bytes differ for " + w.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == w.Patched.Length, "resource record is wrong for " + w.Entry.Name);
        }
        cache.Save();
        Console.WriteLine("weapon mod: {0} files", stored.Count);
        return 0;
    }

    // The seven ported guns (the endless ammo list of --unlimited).
    static readonly string[] EndlessGuns = {
        "gameplay/weapons/ports/zk383/weapon", "gameplay/weapons/ports/suomi/weapon", "gameplay/weapons/ports/aek/weapon",
        "gameplay/weapons/ports/mg42/weapon", "gameplay/weapons/ports/m1928/weapon", "gameplay/weapons/ports/type2a/weapon",
        "gameplay/weapons/smg/mp28_bfv/mp28" };

    sealed class PortedFile { public string Name; public byte[] Patched; }

    // The ported guns are not in the game: their files are read from their own mod (New.fbmod) and the mod is written
    // again with only those files changed. The rules are the same as for the game's guns.
    static int RunPorted(AssetManager am, string weaponsFile, string path, string source, bool unlimited) {
        var rules = Translate(am, weaponsFile, true);
        if (unlimited) foreach (string asset in EndlessGuns) rules.Add(new Rule { Asset = asset, Path = new Regex(@"\.NumberOfMagazines$"), How = "endless" });
        FrostyMod mod = new FrostyMod(source);
        var files = new List<PortedFile>();
        foreach (var byAsset in rules.GroupBy(r => r.Asset, StringComparer.OrdinalIgnoreCase)) {
            try {
                var held = mod.Resources.SingleOrDefault(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, byAsset.Key, StringComparison.OrdinalIgnoreCase));
                Need(held != null, "no such file in " + Path.GetFileName(source));
                byte[] original;
                using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(held)))) original = cas.Read();
                EbxAsset result;
                byte[] patched = Change(held.Name, original, byAsset, out result);
                if (patched == null) continue;
                files.Add(new PortedFile { Name = held.Name, Patched = patched });
            }
            catch (Exception problem) { Console.WriteLine("skipped {0}: {1}", byAsset.Key.Split('/').Last(), problem.Message); }
        }
        if (files.Count == 0) { Console.WriteLine("nothing to change"); return 0; }
        WritePorted(source, path, files);

        // Read back: the same resources; the changed ones hold the new bytes, the others the same bytes and hashes.
        FrostyMod made = new FrostyMod(path);
        // The records are copied as they were, so they are compared by their place (a name can be in the mod twice).
        var olds = mod.Resources.ToList();
        var news = made.Resources.ToList();
        Need(news.Count == olds.Count, "resource count changed");
        for (int i = 0; i < olds.Count; i++) {
            var r = olds[i];
            var now = news[i];
            Need(now.Name == r.Name && now.Type == r.Type, "record moved: " + r.Name);
            byte[] was = mod.GetResourceData(r), is_ = made.GetResourceData(now);
            PortedFile changed = files.SingleOrDefault(f => String.Equals(f.Name, r.Name, StringComparison.OrdinalIgnoreCase));
            if (changed == null) {
                Need(SameBytes(is_, was) && now.Sha1 == r.Sha1 && now.Size == r.Size, "unexpected change of " + r.Name);
            } else {
                byte[] plain;
                using (CasReader cas = new CasReader(new MemoryStream(is_))) plain = cas.Read();
                Need(plain.SequenceEqual(changed.Patched), "stored bytes differ for " + r.Name);
                Need(now.Sha1 == Utils.GenerateSha1(is_) && now.Size == changed.Patched.Length, "resource record is wrong for " + r.Name);
            }
        }
        Console.WriteLine("ported weapons: {0} files, verified", files.Count);
        return 0;
    }

    // Embedded resources have no block to read: null on both sides counts as the same.
    static bool SameBytes(byte[] a, byte[] b) {
        return a == null || b == null ? a == b : a.SequenceEqual(b);
    }

    // Copies the mod with the given files replaced: only their blocks and their records (SHA-1, size) change, the other bytes stay.
    static void WritePorted(string source, string path, List<PortedFile> files) {
        byte[] mod = File.ReadAllBytes(source);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        int start = table + 16 * count;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        var blobs = new List<byte[]>();
        for (int i = 0; i < count; i++) {
            int offset = (int)BitConverter.ToInt64(mod, table + 16 * i), size = (int)BitConverter.ToInt64(mod, table + 16 * i + 8);
            byte[] blob = new byte[size];
            Array.Copy(mod, start + offset, blob, 0, size);
            blobs.Add(blob);
        }
        FrostyMod read = new FrostyMod(source);
        foreach (PortedFile f in files) {
            var res = read.Resources.Single(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, f.Name, StringComparison.OrdinalIgnoreCase));
            byte[] old = read.GetResourceData(res);
            byte[] sha = Utils.GenerateSha1(old).ToByteArray();
            Need(res.Sha1 == Utils.GenerateSha1(old), "stored hash differs for " + f.Name);
            // The record of the file in the header: type (1 byte), block number (int32), name, zero byte, SHA-1 (20 bytes), size (int64).
            var hits = new List<int>();
            for (int p = 0; p + 20 <= table; p++) {
                int k = 0;
                while (k < 20 && header[p + k] == sha[k]) k++;
                if (k == 20) hits.Add(p);
            }
            Need(hits.Count == 1, "record found " + hits.Count + " times for " + f.Name);
            int at = hits[0];
            byte[] name = Encoding.UTF8.GetBytes(f.Name);
            int nameAt = at - 1 - name.Length;
            Need(nameAt >= 5 && header[at - 1] == 0 && header.Skip(nameAt).Take(name.Length).SequenceEqual(name), "record name does not match " + f.Name);
            int block = BitConverter.ToInt32(header, nameAt - 4);
            Need(header[nameAt - 5] == 1 && block >= 0 && block < count, "record of " + f.Name + " is not a block of its own");
            byte[] plain;
            using (CasReader cas = new CasReader(new MemoryStream(old))) plain = cas.Read();
            Need(BitConverter.ToInt64(header, at + 20) == plain.Length, "record size differs for " + f.Name);

            blobs[block] = Utils.CompressFile(f.Patched);
            Utils.GenerateSha1(blobs[block]).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)f.Patched.Length).CopyTo(header, at + 20);
        }
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) { w.Write(offset); w.Write((long)blob.Length); offset += blob.Length; }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
    }
}
}
