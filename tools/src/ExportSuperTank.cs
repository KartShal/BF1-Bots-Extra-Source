// Trial mod: the French super tank (Char 2C) gets its own parking spot at both bases of Sinai Desert.
// Usage: ExportSuperTank.exe <frostyEditorDir> <gameDir> <outputDir>   (used together with ExportBehemoth's mod)
//  - Sinai's armored-train spawner file gets the CONTENT of the super tank's spawner, under the train's own ids:
//    the map and its network list stay as they are, and the tank's files load the way they do on Soissons;
//  - the two train spots are moved from the rails to flat ground at the two bases;
//  - the spawner's "one of this vehicle on the map" limit becomes two, so that both teams get one (also on Soissons).
// Choosing the Char 2C from the deploy screen instead of another tank crashed the game, hence a parking spot.
// Everything is changed in the ORIGINAL bytes. Game files are only read. The .fbmod is verified by reading it back.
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

namespace ExportSuperTank {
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
    const string Tank = "Xpack1/Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_SuperHeavyTank_Conquest";
    const string Train = "Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_ArmoredTrain_Desert";
    const string Map = "levels/mp/mp_desert/conquest0/";
    const string Layer = Map + "layer0_conquest0_layer";

    // The train spot of a team (start of its id), where its tank goes, and a tank spawn of that team to face the same way.
    sealed class Spot {
        public string Id, TeamLayer;
        public float[] At;
        public int Like;
    }
    static readonly Spot[] Spots = {
        new Spot { Id = "293343b2", TeamLayer = Map + "layer2_conquest0_team1", At = new[] { -501f, 123.3f, 90f }, Like = 25 },
        new Spot { Id = "1047e075", TeamLayer = Map + "layer3_conquest0_team2", At = new[] { 290f, 142.4f, -492f }, Like = 23 },
    };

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
        foreach (var source in ProfilesLibrary.Sources)
            try { App.FileSystem.AddSource(source.Path, source.SubDirs); } catch (DirectoryNotFoundException) { }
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

    sealed class Change {
        public EbxAssetEntry Entry;
        public byte[] Original, Patched;
    }

    static Change Open(string name) {
        EbxAssetEntry entry = App.AssetManager.GetEbxEntry(name);
        Need(entry != null, "not found: " + name);
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) {
            s.CopyTo(copy);
            return new Change { Entry = entry, Original = copy.ToArray(), Patched = copy.ToArray() };
        }
    }

    // Every plain value of the file as "path=value", to see exactly what a change did.
    static List<string> Flat(byte[] data) {
        List<object> objects = Parse(data).Objects.ToList();
        var lines = new List<string>();
        for (int i = 0; i < objects.Count; i++) Walk(objects[i], i + " " + objects[i].GetType().Name, objects, lines, 0);
        return lines;
    }

    static void Walk(object value, string path, List<object> objects, List<string> lines, int depth) {
        if (value == null) { lines.Add(path + "=null"); return; }
        if (value is PointerRef) {
            PointerRef r = (PointerRef)value;
            lines.Add(path + "=" + (r.Type == PointerRefType.Internal ? "@" + objects.FindIndex(o => Object.ReferenceEquals(o, r.Internal))
                : r.Type == PointerRefType.External ? r.External.FileGuid + "/" + r.External.ClassGuid : "none"));
            return;
        }
        Type type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is string || value is Guid || value is decimal || type.Name == "CString") {
            lines.Add(path + "=" + Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        if (value is IList) {
            IList list = (IList)value;
            for (int i = 0; i < list.Count; i++) Walk(list[i], path + "[" + i + "]", objects, lines, depth + 1);
            return;
        }
        if (depth > 6) return;
        // Sorted: reflection does not return the properties in the same order every time.
        foreach (PropertyInfo p in type.GetProperties().OrderBy(q => q.Name, StringComparer.Ordinal))
            // "Flags" is not stored in the file: the reader fills it with whatever it likes.
            if (!p.Name.StartsWith("__") && p.Name != "Flags" && p.GetIndexParameters().Length == 0)
                Walk(p.GetValue(value, null), path + "." + p.Name, objects, lines, depth + 1);
    }

    static List<string> Differences(List<string> a, List<string> b) {
        Need(a.Count == b.Count, "the file's structure changed");
        return Enumerable.Range(0, a.Count).Where(i => a[i] != b[i]).Select(i => b[i]).ToList();
    }

    static List<int> Find(byte[] data, byte[] needle) {
        var found = new List<int>();
        for (int p = 0; p + needle.Length <= data.Length; p++) {
            int i = 0;
            while (i < needle.Length && data[p + i] == needle[i]) i++;
            if (i == needle.Length) found.Add(p);
        }
        return found;
    }

    static void Swap(byte[] data, byte[] from, byte[] to, string what) {
        List<int> at = Find(data, from);
        Need(at.Count == 1, what + " is stored " + at.Count + " times");
        to.CopyTo(data, at[0]);
    }

    static byte[] Import(PointerRef r) { return r.External.FileGuid.ToByteArray().Concat(r.External.ClassGuid.ToByteArray()).ToArray(); }

    // The reference to the named asset that the file already holds somewhere.
    static PointerRef Reference(string file, string target) {
        EbxAssetEntry wanted = App.AssetManager.GetEbxEntry(target);
        Need(wanted != null, "not found: " + target);
        foreach (object o in Parse(Open(file).Original).Objects)
            foreach (PropertyInfo p in o.GetType().GetProperties()) {
                if (p.PropertyType != typeof(PointerRef)) continue;
                PointerRef r = (PointerRef)p.GetValue(o, null);
                if (r.Type == PointerRefType.External && r.External.FileGuid == wanted.Guid) return r;
            }
        throw new InvalidDataException(file + " does not use " + target);
    }

    // The tank spawner with two changes, still under its own name.
    static Change PatchSpawner() {
        Change file = Open(Tank);

        // Two camera settings of the intro shot are not loaded on Sinai; the intro already uses these two.
        string[,] cameras = {
            { "Levels/MP/MP_MountainFort/Lighting/Cameras/PhotoReal_35mm_Body", "UI/Ingame/Cinematics/Cinematics_20mm_Body" },
            { "UI/Ingame/SquadScreen/SquadPresentationLens", "UI/Ingame/Cinematics/Cinematics_20mm" },
        };
        for (int i = 0; i < 2; i++)
            Swap(file.Patched, Import(Reference(Tank, cameras[i, 0])), Import(Reference(Tank, cameras[i, 1])), "camera setting " + i);
        int cameraLines = Differences(Flat(file.Original), Flat(file.Patched)).Count;
        Need(cameraLines >= 2, "the camera settings did not change");

        // The value of the interface field that becomes TotalCountSimultaneouslyOfType.
        List<string> before = Flat(file.Patched);
        Swap(file.Patched, Encoding.ASCII.GetBytes("Int32 1\0"), Encoding.ASCII.GetBytes("Int32 2\0"), "the limit");
        List<string> limit = Differences(before, Flat(file.Patched));
        Need(limit.Count == 1 && limit[0].Contains("InterfaceDescriptorData") && limit[0].EndsWith("=Int32 2"),
            "wrong change for the limit: " + string.Join(" | ", limit.Take(6).ToArray()));
        Console.WriteLine("{0}\r\n  limit 1 -> 2; {1} camera values replaced", Tank, cameraLines);
        return file;
    }

    // Exported objects by type: these are what other files and the map's network list point at.
    static Dictionary<string, Guid> Ids(byte[] data) {
        var ids = new Dictionary<string, Guid>();
        foreach (object o in Parse(data).Objects) {
            var id = ((dynamic)o).GetInstanceGuid();
            if (id.IsExported) ids.Add(o.GetType().Name, (Guid)id.ExportedGuid);
        }
        return ids;
    }

    // The patched tank spawner's content as the train spawner's file.
    static Change PutOnTrainSpot(Change tank) {
        Change train = Open(Train);
        byte[] data = (byte[])tank.Patched.Clone();
        EbxAsset from = Parse(tank.Patched), to = Parse(train.Original);
        Swap(data, from.FileGuid.ToByteArray(), to.FileGuid.ToByteArray(), "the file id");

        // Both spawners list five objects on the network. Which tank object takes which train id does not matter,
        // except for the blueprint (the map points at it) and, for tidiness, the equal types.
        string[,] pairs = {
            { "SpatialPrefabBlueprint", "SpatialPrefabBlueprint" },
            { "VehicleSpawnReferenceObjectData", "VehicleSpawnReferenceObjectData" },
            { "LogicPrefabReferenceObjectData", "LogicPrefabReferenceObjectData" },
            { "BlueprintBundleCollectionEntityData", "SyncedBoolEntityData" },
            { "SpatialPrefabReferenceObjectData", "SyncedFloatEntityData" },
        };
        Dictionary<string, Guid> mine = Ids(tank.Patched), theirs = Ids(train.Original);
        Need(mine.Count == 5 && theirs.Count == 5, "expected five networked objects in each spawner");
        for (int i = 0; i < 5; i++)
            Swap(data, mine[pairs[i, 0]].ToByteArray(), theirs[pairs[i, 1]].ToByteArray(), "the id of " + pairs[i, 0]);

        byte[] old = Encoding.ASCII.GetBytes(tank.Entry.Name + "\0"), now = new byte[old.Length];
        Need(train.Entry.Name.Length < tank.Entry.Name.Length, "the train spawner's name does not fit");
        Encoding.ASCII.GetBytes(train.Entry.Name).CopyTo(now, 0);
        List<int> at = Find(data, old);
        Need(at.Count > 0, "the spawner's own name was not found");
        foreach (int p in at) now.CopyTo(data, p);

        train.Patched = data;
        Need(Parse(data).FileGuid == to.FileGuid, "the file id did not change");
        var ids = Ids(data);
        Need(ids.Values.OrderBy(g => g).SequenceEqual(theirs.Values.OrderBy(g => g)), "the object ids are not the train's");
        Need(ids["SpatialPrefabBlueprint"] == theirs["SpatialPrefabBlueprint"], "the blueprint id differs");
        List<string> renamed = Differences(Flat(tank.Patched), Flat(data));
        Need(renamed.All(l => l.EndsWith("=" + train.Entry.Name)), "unexpected changes: " + string.Join(" | ", renamed.Take(6).ToArray()));
        Console.WriteLine("{0}\r\n  now holds the tank spawner, under the train's ids", Train);
        return train;
    }

    static float[] Vector(object transform, string part) {
        dynamic v = ((dynamic)transform).GetType().GetProperty(part).GetValue(transform, null);
        return new float[] { (float)v.x, (float)v.y, (float)v.z };
    }

    static byte[] Bytes(float[] v) { return v.SelectMany(f => BitConverter.GetBytes(f)).ToArray(); }

    static Change PatchLayer() {
        Change file = Open(Layer);
        List<object> objects = Parse(file.Original).Objects.ToList();
        var parts = new[] { "right", "up", "forward", "trans" };
        List<string> was = Flat(file.Original);
        var moved = new List<int>();
        foreach (Spot spot in Spots) {
            int index = Enumerable.Range(0, objects.Count).Single(i => objects[i].GetType().Name == "SpatialPrefabReferenceObjectData"
                && ((dynamic)objects[i]).GetInstanceGuid().ToString().StartsWith(spot.Id));
            Need(Parse(file.Original).Objects.Count() == objects.Count, "the map layer reads differently");
            object own = Get(objects[index], "BlueprintTransform");
            object like = Get(Parse(Open(spot.TeamLayer).Original).Objects.ElementAt(spot.Like), "BlueprintTransform");

            // Where this object's transform is: the stored position whose change shows up on this object and no other.
            float[] at = Vector(own, "trans");
            int found = -1;
            foreach (int p in Find(file.Patched, Bytes(at))) {
                if (p < 48) continue;
                byte[] test = (byte[])file.Patched.Clone();
                BitConverter.GetBytes(12345f).CopyTo(test, p);
                List<string> changed;
                try { changed = Differences(Flat(file.Patched), Flat(test)); } catch (Exception) { continue; }
                if (changed.Count == 1 && changed[0].StartsWith(index + " SpatialPrefabReferenceObjectData.BlueprintTransform.trans.x=")) { found = p; break; }
            }
            Need(found >= 0, "position of train spot " + spot.Id + " not found");
            for (int k = 0; k < 4; k++) {
                int p = found - 48 + 16 * k;
                Need(file.Patched.Skip(p).Take(12).SequenceEqual(Bytes(Vector(own, parts[k]))), "unexpected transform layout");
                Bytes(k == 3 ? spot.At : Vector(like, parts[k])).CopyTo(file.Patched, p);
            }
            object result = Get(Parse(file.Patched).Objects.ElementAt(index), "BlueprintTransform");
            Need(Vector(result, "trans").SequenceEqual(spot.At) && Vector(result, "forward").SequenceEqual(Vector(like, "forward")),
                "the spot did not move to the right place");
            moved.Add(index);
            Console.WriteLine("{0}\r\n  train spot {1} -> ({2}, {3}, {4})", Layer, spot.Id, spot.At[0], spot.At[1], spot.At[2]);
        }
        List<string> all = Differences(was, Flat(file.Patched));
        Need(all.All(l => moved.Any(i => l.StartsWith(i + " SpatialPrefabReferenceObjectData.BlueprintTransform."))), "something else moved");
        return file;
    }

    // Frosty's writer re-serialized the files. Put the patched original bytes in their place.
    static void Replace(string path, List<Change> changes) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == changes.Count, "mod data table holds " + count + " entries");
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
            Change change = changes.Single(c => Parse(c.Patched).FileGuid == file);

            byte[] blob = Utils.CompressFile(change.Patched);
            byte[] sha = Utils.GenerateSha1(old).ToByteArray();
            int at = -1;
            for (int p = 0; p + sha.Length <= header.Length && at < 0; p++)
                if (header.Skip(p).Take(sha.Length).SequenceEqual(sha)) at = p;
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + change.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)change.Patched.Length).CopyTo(header, at + 20);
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
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-SuperTank.fbmod");
        Change spawner = PatchSpawner();
        var changes = new List<Change> { spawner, PutOnTrainSpot(spawner), PatchLayer() };

        foreach (Change c in changes) am.ModifyEbx(c.Entry.Name, Parse(c.Patched));
        ModSettings settings = new ModSettings { Title = "BF1 Super Tank", Author = "local", Category = "Gameplay",
            Version = "0.3", Description = "A Char 2C parking spot at both bases of Sinai Desert. Trial." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, changes);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == changes.Count, "mod holds unexpected resources: " + files.Count);
        foreach (Change c in changes) {
            var file = files.Single(r => String.Equals(r.Name, c.Entry.Name, StringComparison.OrdinalIgnoreCase));
            byte[] stored = mod.GetResourceData(file);
            using (CasReader cas = new CasReader(new MemoryStream(stored)))
                Need(cas.Read().SequenceEqual(c.Patched), "stored bytes differ for " + c.Entry.Name);
            Need(file.Sha1 == Utils.GenerateSha1(stored) && file.Size == c.Patched.Length, "resource record is wrong for " + c.Entry.Name);
        }
        Console.WriteLine("verified {0}: {1} files, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
    }
}
}
