// Sets single fields (float, bool or enum name) of the objects of one type inside the ORIGINAL bytes of game files.
// Usage: ExportAi.exe <frostyEditorDir> <gameDir> <outputDir> <modFileName> "asset|Type|Field|value" ...
// Every object of that type in the file gets the value. Object positions are computed from the EBX layout and the
// result is read back: the changed fields have the new value, no other byte of the file differs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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

namespace ExportAi {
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

internal sealed class Item {
    public EbxAssetEntry Entry;
    public byte[] Original, Patched;
    public EbxAsset Asset;
    public Guid File;
}

internal sealed class Change { public string Asset, Type, Field, Value; }

internal static class Tool {
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int Up(int value, int step) { return (value + step - 1) / step * step; }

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

    static PropertyInfo Prop(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        Need(p != null, o.GetType().Name + " has no " + name);
        return p;
    }

    // The bytes a value takes in the file, and the bytes it has now.
    static byte[] Bytes(object value) {
        if (value is bool) return new[] { (byte)((bool)value ? 1 : 0) };
        if (value is float) return BitConverter.GetBytes((float)value);
        if (value.GetType().IsEnum) return BitConverter.GetBytes(Convert.ToInt32(value));
        throw new InvalidDataException("unsupported field type " + value.GetType().Name);
    }

    static object Make(Type type, string text) {
        if (type == typeof(bool)) return bool.Parse(text);
        if (type == typeof(float)) return float.Parse(text, CultureInfo.InvariantCulture);
        if (type.IsEnum) return Enum.Parse(type, text);
        throw new InvalidDataException("unsupported field type " + type.Name);
    }

    // Where every object starts in the file, in the order the reader lists them.
    static List<int> Starts(byte[] file, IList classes, out List<int> classOf) {
        int stringsAt = BitConverter.ToInt32(file, 4), imports = BitConverter.ToInt32(file, 12);
        int groupCount = BitConverter.ToUInt16(file, 16), exportedGroups = BitConverter.ToUInt16(file, 18);
        int classCount = BitConverter.ToUInt16(file, 22), fieldCount = BitConverter.ToUInt16(file, 24), namesLength = BitConverter.ToUInt16(file, 26);
        int stringsLength = BitConverter.ToInt32(file, 28);
        int at = 64 + imports * 32 + namesLength + fieldCount * 16 + classCount * 16;
        var groups = new List<int[]>();
        for (int i = 0; i < groupCount; i++, at += 4) groups.Add(new[] { (int)BitConverter.ToUInt16(file, at), (int)BitConverter.ToUInt16(file, at + 2) });
        int dataStart = stringsAt + stringsLength;
        var starts = new List<int>();
        classOf = new List<int>();
        int pos = 0, group = 0;
        foreach (int[] g in groups) {
            dynamic type = classes[g[0]];
            int alignment = (int)type.Alignment, size = (int)type.Size;
            for (int i = 0; i < g[1]; i++) {
                pos = Up(dataStart + pos, alignment) - dataStart;
                starts.Add(dataStart + pos);
                classOf.Add(g[0]);
                if (group < exportedGroups) pos += 16;
                if (alignment != 4) pos += 8;
                pos += size - 8;
            }
            group++;
        }
        return starts;
    }

    static int FieldOffset(IList classes, IList fields, string type, string field, out int classIndex) {
        for (int c = 0; c < classes.Count; c++) {
            dynamic cls = classes[c];
            if ((string)cls.Name != type) continue;
            for (int i = 0; i < (int)cls.FieldCount; i++) {
                dynamic f = fields[(int)cls.FieldIndex + i];
                if ((string)f.Name == field) { classIndex = c; return (int)f.DataOffset; }
            }
        }
        throw new InvalidDataException("no field " + type + "." + field);
    }

    static bool Same(byte[] data, int at, byte[] value) {
        if (at < 0 || at + value.Length > data.Length) return false;
        for (int i = 0; i < value.Length; i++) if (data[at + i] != value[i]) return false;
        return true;
    }

    static Item Patch(EbxAssetEntry entry, List<Change> changes) {
        byte[] original;
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        IList classes, fields;
        EbxAsset asset = Parse(original, out classes, out fields);
        List<object> objects = asset.Objects.ToList();
        List<int> classOf;
        List<int> starts = Starts(original, classes, out classOf);
        Need(starts.Count == objects.Count, "object count differs in " + entry.Name);
        for (int i = 0; i < objects.Count; i++)
            Need((string)((dynamic)classes[classOf[i]]).Name == objects[i].GetType().Name, "object order differs in " + entry.Name);

        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();
        var expect = new List<Tuple<int, string, object>>();
        foreach (Change c in changes) {
            int classIndex;
            int off = FieldOffset(classes, fields, c.Type, c.Field, out classIndex);
            var targets = Enumerable.Range(0, objects.Count).Where(i => classOf[i] == classIndex).ToList();
            Need(targets.Count > 0, entry.Name + ": no object of type " + c.Type);
            // the fields begin a little behind the object start; take the distance that reads back every object correctly
            int shift = -1;
            for (int d = 0; d <= 32 && shift < 0; d += 4) {
                bool all = targets.All(i => Same(original, starts[i] + d + off, Bytes(Prop(objects[i], c.Field).GetValue(objects[i], null))));
                if (all) shift = d;
            }
            Need(shift >= 0, entry.Name + ": could not match offsets of " + c.Type + "." + c.Field);
            foreach (int i in targets) {
                PropertyInfo p = Prop(objects[i], c.Field);
                object now = p.GetValue(objects[i], null), wanted = Make(p.PropertyType, c.Value);
                byte[] bytes = Bytes(wanted);
                int at = starts[i] + shift + off;
                bytes.CopyTo(patched, at);
                for (int k = 0; k < bytes.Length; k++) written.Add(at + k);
                expect.Add(Tuple.Create(i, c.Field, wanted));
                Console.WriteLine("  {0}: {1}.{2} {3} -> {4}", entry.Name, c.Type, c.Field, now, wanted);
            }
        }

        IList c2, f2;
        EbxAsset result = Parse(patched, out c2, out f2);
        List<object> after = result.Objects.ToList();
        Need(after.Count == objects.Count, "object count changed in " + entry.Name);
        foreach (var e in expect)
            Need(Object.Equals(Prop(after[e.Item1], e.Item2).GetValue(after[e.Item1], null), e.Item3), "wrong value read back in " + entry.Name + " " + e.Item2);
        for (int i = 0; i < original.Length; i++)
            Need(original[i] == patched[i] || written.Contains(i), "unexpected byte change in " + entry.Name);
        return new Item { Entry = entry, Original = original, Patched = patched, Asset = result, File = result.FileGuid };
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
    static void Replace(string path, List<Item> items) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == items.Count, "mod data table holds " + count + " entries");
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
            Item item = items.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(item.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray(), header.Length);
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + item.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)item.Patched.Length).CopyTo(header, at + 20);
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
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, args[3]);
        var changes = args.Skip(4).Select(a => {
            string[] p = a.Split('|');
            Need(p.Length == 4, "bad change: " + a);
            return new Change { Asset = p[0], Type = p[1], Field = p[2], Value = p[3] };
        }).ToList();
        var items = new List<Item>();
        foreach (var group in changes.GroupBy(c => c.Asset)) {
            EbxAssetEntry entry = am.GetEbxEntry(group.Key);
            Need(entry != null, "asset not found: " + group.Key);
            items.Add(Patch(entry, group.ToList()));
        }

        foreach (Item w in items) am.ModifyEbx(w.Entry.Name, w.Asset);
        ModSettings settings = new ModSettings { Title = Path.GetFileNameWithoutExtension(path), Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "AI data of weapons." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, items);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == items.Count, "mod holds unexpected resources: " + files.Count);
        foreach (Item w in items) {
            var file = files.Single(r => String.Equals(r.Name, w.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] blob = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(blob)))
                Need(cas.Read().SequenceEqual(w.Patched), "stored bytes differ for " + w.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == w.Patched.Length, "resource record is wrong for " + w.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
