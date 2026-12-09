// Builds a mod that lets a vehicle spawn point be picked again while its vehicle is alive. Two connections of the
// base spawner are pointed at inputs that do not exist: "OnSpawned -> switch off" and "has a vehicle -> not available".
// Only those two numbers change inside the ORIGINAL bytes. How many vehicles a point keeps is still decided by
// MaxCountSimultaneously (set by the More Vehicles mod). Usage: ExportSlots.exe <frostyEditorDir> <gameDir> <outputDir>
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

namespace ExportSlots {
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
    const string BaseSpawner = "Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab";
    const int HasVehicle = 154856772;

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

    // The objects whose value ends up in "can this spawn point be picked": the spawn point's Enabled and what feeds it.
    static HashSet<object> Feeding(EbxAsset asset) {
        List<object> links = List(asset, "PropertyConnections");
        var found = new HashSet<object>();
        var queue = new Queue<object>(links.Where(c => Kind(End(c, "Target")) == "BFSoldierSpawnEntityData" && (int)Get(c, "TargetFieldId") == Hash("Enabled"))
            .Select(c => End(c, "Source")));
        while (queue.Count > 0) {
            object o = queue.Dequeue();
            if (o == null || Kind(o) == "VehicleSpawnReferenceObjectData" || Kind(o) == "InterfaceDescriptorData" || !found.Add(o)) continue;
            foreach (object c in links.Where(c => Object.ReferenceEquals(End(c, "Target"), o))) queue.Enqueue(End(c, "Source"));
        }
        return found;
    }

    static int FindAvailability(EbxAsset asset) {
        HashSet<object> chain = Feeding(asset);
        List<object> links = List(asset, "PropertyConnections");
        return Enumerable.Range(0, links.Count).Single(i => Kind(End(links[i], "Source")) == "VehicleSpawnReferenceObjectData"
            && (int)Get(links[i], "SourceFieldId") == HasVehicle && Kind(End(links[i], "Target")) == "NotEntityData" && chain.Contains(End(links[i], "Target")));
    }

    static int FindSwitchOff(EbxAsset asset) {
        HashSet<object> chain = Feeding(asset);
        List<object> links = List(asset, "EventConnections");
        return Enumerable.Range(0, links.Count).Single(i => Kind(End(links[i], "Source")) == "VehicleSpawnReferenceObjectData"
            && Event(links[i], "SourceEvent") == Hash("OnSpawned") && Event(links[i], "TargetEvent") == Hash("SetFalse") && chain.Contains(End(links[i], "Target")));
    }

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
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Spawn-Again.fbmod");
        EbxAssetEntry entry = am.GetEbxEntry(BaseSpawner);
        byte[] original;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        EbxAsset asset = Parse(original);
        int availability = FindAvailability(asset), switchOff = FindSwitchOff(asset);
        byte[] patched = (byte[])original.Clone();
        Retarget(original, patched, "PropertyConnections", availability, HasVehicle, (int)Get(List(asset, "PropertyConnections")[availability], "TargetFieldId"));
        Retarget(original, patched, "EventConnections", switchOff, Hash("OnSpawned"), Hash("SetFalse"));

        EbxAsset result = Parse(patched);
        string[] was = Describe(asset).Split('\n'), now = Describe(result).Split('\n');
        Need(was.Length == now.Length, "connection count changed");
        var changed = Enumerable.Range(0, was.Length).Where(i => was[i] != now[i]).ToList();
        Need(changed.Count == 2, "expected two changed connections, got " + changed.Count);
        foreach (int i in changed) Console.WriteLine("  was: {0}\n  now: {1}", was[i], now[i]);
        Console.WriteLine("  bytes changed: {0}", Enumerable.Range(0, original.Length).Count(i => original[i] != patched[i]));

        am.ModifyEbx(entry.Name, result);
        ModSettings settings = new ModSettings { Title = "BF1 Spawn Again", Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "A vehicle spawn point stays selectable while its vehicle is alive." };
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
