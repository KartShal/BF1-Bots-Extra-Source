// Lets several elite kits of one type exist at once: the two "already exists" inputs of the kit approval are
// pointed at inputs that do not exist. Only those numbers change inside the ORIGINAL bytes.
// Usage: ExportKitLimit.exe <frostyEditorDir> <gameDir> <outputDir>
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

namespace ExportKitLimit {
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

internal static class Tool {

    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }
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

    static EbxAsset Parse(byte[] data) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem))
            return reader.ReadAsset<EbxAsset>();
    }

    static List<object> List(EbxAsset asset, string name) { return ((IEnumerable)Get(asset.RootObject, name)).Cast<object>().ToList(); }
    static object End(object connection, string end) { PointerRef r = (PointerRef)Get(connection, end); return r.Type == PointerRefType.Internal ? r.Internal : null; }
    static string Kind(object o) { return o == null ? "" : o.GetType().Name; }
    static int Event(object connection, string end) { return Convert.ToInt32(Get(Get(connection, end), "Id")); }

    static string Describe(EbxAsset asset) {
        return string.Join("\n", List(asset, "PropertyConnections").Select(c => "P " + Kind(End(c, "Source")) + " " + Kind(End(c, "Target")) + " " + Get(c, "SourceFieldId") + " " + Get(c, "TargetFieldId"))
            .Concat(List(asset, "EventConnections").Select(c => "E " + Kind(End(c, "Source")) + " " + Kind(End(c, "Target")) + " " + Event(c, "SourceEvent") + " " + Event(c, "TargetEvent"))).ToArray());
    }

    // Changes the one stored number that makes connection <index> of <list> read a different target.
    static void Retarget(byte[] original, byte[] patched, string list, int index, int first, int second) {
        byte[] needle = BitConverter.GetBytes(first).Concat(BitConverter.GetBytes(second)).ToArray();
        int dummy = second ^ 0x55555555;
        for (int p = 0; p + needle.Length <= original.Length; p += 4) {
            int i = 0;
            while (i < needle.Length && original[p + i] == needle[i]) i++;
            if (i < needle.Length) continue;
            byte[] test = (byte[])original.Clone();
            BitConverter.GetBytes(dummy).CopyTo(test, p + 4);
            List<object> before = List(Parse(original), list), after = List(Parse(test), list);
            var hit = Enumerable.Range(0, after.Count).Where(k => list == "EventConnections"
                ? Event(after[k], "TargetEvent") != Event(before[k], "TargetEvent")
                : (int)Get(after[k], "TargetFieldId") != (int)Get(before[k], "TargetFieldId")).ToList();
            if (hit.Count != 1 || hit[0] != index) continue;
            BitConverter.GetBytes(dummy).CopyTo(patched, p + 4);
            return;
        }
        throw new InvalidDataException("could not locate connection " + index + " of " + list);
    }

    static int IndexOf(byte[] data, byte[] needle) {
        for (int p = 0; p + needle.Length <= data.Length; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) return p;
        }
        return -1;
    }

    // Frosty's writer re-serialized the file. Put the patched original bytes in its place.
    static void Replace(string path, byte[] patched) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == 1, "mod data table holds " + count + " entries");
        int start = table + 16;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        int size = (int)BitConverter.ToInt64(mod, table + 8);
        byte[] old = new byte[size];
        Array.Copy(mod, start + (int)BitConverter.ToInt64(mod, table), old, 0, size);
        byte[] plain;
        using (CasReader cas = new CasReader(new MemoryStream(old))) plain = cas.Read();
        byte[] blob = Utils.CompressFile(patched);
        int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray());
        Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found");
        Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
        BitConverter.GetBytes((long)patched.Length).CopyTo(header, at + 20);
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            w.Write(0L);
            w.Write((long)blob.Length);
            w.Write(blob);
        }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Kits-No-Limit.fbmod");
        EbxAssetEntry entry = am.GetEbxEntry("Gameplay/Weapons/FieldKits/FieldKit_ValidityCheck");
        byte[] original;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        EbxAsset asset = Parse(original);
        // "A kit of this type is waiting" and "a kit of this type is held" each feed a Not gate of the approval.
        List<object> links = List(asset, "PropertyConnections");
        var blockers = Enumerable.Range(0, links.Count).Where(i => Kind(End(links[i], "Source")) == "BoolEntityData" && Kind(End(links[i], "Target")) == "NotEntityData").ToList();
        Need(blockers.Count == 2, "expected two blocking links, found " + blockers.Count);
        byte[] patched = (byte[])original.Clone();
        foreach (int i in blockers)
            Retarget(original, patched, "PropertyConnections", i, (int)Get(links[i], "SourceFieldId"), (int)Get(links[i], "TargetFieldId"));

        EbxAsset result = Parse(patched);
        string[] was = Describe(asset).Split('\n'), now = Describe(result).Split('\n');
        Need(was.Length == now.Length, "connection count changed");
        var changed = Enumerable.Range(0, was.Length).Where(i => was[i] != now[i]).ToList();
        Need(changed.Count == 2, "expected two changed connections, got " + changed.Count);
        foreach (int i in changed) Console.WriteLine("  was: {0}\n  now: {1}", was[i], now[i]);
        Console.WriteLine("  bytes changed: {0}", Enumerable.Range(0, original.Length).Count(i => original[i] != patched[i]));

        am.ModifyEbx(entry.Name, result);
        ModSettings settings = new ModSettings { Title = "BF1 Elite Kits No Limit", Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "Several elite kits of the same type may exist at once." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, patched);

        FrostyMod mod = new FrostyMod(path);
        var file = mod.Resources.Single(r => r.Type != ModResourceType.Embedded);
        byte[] blob = mod.GetResourceData(file);
        using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(patched), "stored bytes differ");
        Need(file.Sha1 == Utils.GenerateSha1(blob) && file.Size == patched.Length, "resource record is wrong");
        Console.WriteLine("verified {0}: {1} bytes", Path.GetFileName(path), new FileInfo(path).Length);
    }
}
}