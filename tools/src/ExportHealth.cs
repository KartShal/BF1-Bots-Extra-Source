// Changes single float values (health) inside the ORIGINAL bytes of game files.
// Usage: ExportHealth.exe <frostyEditorDir> <gameDir> <outputDir> <modFileName> "asset|Type|Field|value" ...
// Each change is located by trying a marker value at every place that holds the old value
// and reading the file back: only the place that really changes the named field is used.
// Game files are only read. The .fbmod is verified by reading it back.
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

namespace ExportHealth {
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

internal sealed class Change { public string Asset, Type, Field; public float Value; }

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

    static EbxAsset Parse(byte[] data) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem))
            return reader.ReadAsset<EbxAsset>();
    }

    static List<object> Of(EbxAsset asset, string type) {
        return asset.Objects.Where(o => o.GetType().Name == type).ToList();
    }

    static float Read(object o, string field) {
        PropertyInfo p = o.GetType().GetProperty(field);
        Need(p != null, o.GetType().Name + " has no field " + field);
        return Convert.ToSingle(p.GetValue(o, null));
    }

    // Marker values are exact in float, and nothing in the game uses them.
    const float Marker = 12345.5f;

    static int Locate(byte[] data, string type, string field, float old, string name) {
        EbxAsset asset = Parse(data);
        List<object> blocks = Of(asset, type);
        Need(blocks.Count == 1, string.Format("{0}: expected one {1}, found {2}", name, type, blocks.Count));
        Need(Read(blocks[0], field) == old, name + ": field is not " + old);
        byte[] oldBytes = BitConverter.GetBytes(old);
        var found = new List<int>();
        for (int p = 0; p + 4 <= data.Length; p += 4) {
            if (data[p] != oldBytes[0] || data[p + 1] != oldBytes[1] || data[p + 2] != oldBytes[2] || data[p + 3] != oldBytes[3]) continue;
            byte[] test = (byte[])data.Clone();
            BitConverter.GetBytes(Marker).CopyTo(test, p);
            try {
                List<object> after = Of(Parse(test), type);
                if (after.Count == 1 && Read(after[0], field) == Marker) found.Add(p);
            }
            catch (Exception) { }
        }
        Need(found.Count == 1, string.Format("{0}: {1}.{2} found in {3} places", name, type, field, found.Count));
        return found[0];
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
            Guid file = Parse(plain).FileGuid;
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
            return new Change { Asset = p[0], Type = p[1], Field = p[2], Value = float.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture) };
        }).ToList();
        var items = new List<Item>();
        foreach (var group in changes.GroupBy(c => c.Asset)) {
            EbxAssetEntry entry = am.GetEbxEntry(group.Key);
            Need(entry != null, "asset not found: " + group.Key);
            byte[] original;
            using (Stream s = am.GetEbxStream(entry))
            using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
            byte[] patched = (byte[])original.Clone();
            var written = new HashSet<int>();
            foreach (Change c in group) {
                float old = Read(Of(Parse(patched), c.Type).Single(), c.Field);
                int at = Locate(patched, c.Type, c.Field, old, c.Asset);
                BitConverter.GetBytes(c.Value).CopyTo(patched, at);
                for (int i = 0; i < 4; i++) written.Add(at + i);
                Console.WriteLine("  {0}: {1}.{2} {3} -> {4} (byte {5})", c.Asset, c.Type, c.Field, old, c.Value, at);
            }
            EbxAsset result = Parse(patched);
            foreach (Change c in group) Need(Read(Of(result, c.Type).Single(), c.Field) == c.Value, "read-back differs in " + c.Asset);
            for (int i = 0; i < original.Length; i++)
                Need(original[i] == patched[i] || written.Contains(i), "unexpected byte change in " + group.Key);
            items.Add(new Item { Entry = entry, Original = original, Patched = patched, Asset = result, File = result.FileGuid });
        }

        foreach (Item w in items) am.ModifyEbx(w.Entry.Name, w.Asset);
        ModSettings settings = new ModSettings { Title = Path.GetFileNameWithoutExtension(path), Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "Health of soldier classes." };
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
