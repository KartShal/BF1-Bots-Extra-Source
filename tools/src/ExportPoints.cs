// Builds a mod that gives every plane spawn point a second, identical one: the inner spawner of each plane prefab
// is copied with all its connections, and the copy is added to every network registry that lists the original.
// Usage: ExportPoints.exe <frostyEditorDir> <gameDir> <outputDir>      Game files are only read.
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

namespace ExportPoints {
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

internal sealed class Copy {
    public EbxAssetEntry Entry;
    public Guid Original, Added;
    public int Property, Event, Link;
}

internal static class Tool {
    const string BaseSpawner = "Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab";
    static readonly string[] Targets = { "Pilot_Base", "Pilot_FightersOnly", "Pilot_NoBombers", "Pilot_NoHeavyBomber" };
    static readonly string[] Lists = { "PropertyConnections", "EventConnections", "LinkConnections" };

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
    static Guid Id(object o) { return (Guid)Get(Get(o, "__InstanceGuid"), "ExportedGuid"); }

    // Frosty writes a type's fields in reflection order; listing them before any lookup by name keeps it.
    static void Prime(EbxAsset asset) {
        foreach (object o in asset.Objects)
            foreach (PropertyInfo p in o.GetType().GetProperties()) {
                IList list = p.GetValue(o, null) as IList;
                if (list != null) foreach (object item in list) if (item != null) item.GetType().GetProperties();
            }
    }

    static object Shallow(object source) {
        object copy = Activator.CreateInstance(source.GetType());
        foreach (PropertyInfo p in source.GetType().GetProperties().Where(p => p.CanWrite && p.GetSetMethod() != null && p.Name != "__Id"))
            p.SetValue(copy, p.GetValue(source, null), null);
        return copy;
    }

    static bool Is(object connection, string end, object target) {
        PointerRef r = (PointerRef)Get(connection, end);
        return r.Type == PointerRefType.Internal && Object.ReferenceEquals(r.Internal, target);
    }

    static bool Spawns(object o, Guid baseFile) {
        PropertyInfo p = o.GetType().GetProperty("Blueprint");
        if (p == null || p.PropertyType != typeof(PointerRef)) return false;
        PointerRef r = (PointerRef)p.GetValue(o, null);
        return r.Type == PointerRefType.External && r.External.FileGuid == baseFile;
    }

    static Copy Duplicate(EbxAssetEntry entry, EbxAsset asset, Guid baseFile, HashSet<uint> flags) {
        object root = asset.RootObject;
        object original = asset.Objects.Single(o => Spawns(o, baseFile));
        object copy = Shallow(original);
        Guid id = Guid.NewGuid();
        ((dynamic)copy).SetInstanceGuid(new AssetClassGuid(id, -1));
        // The flags word carries an id of the object; keep the top bits and take a free number below them.
        uint was = Convert.ToUInt32(Get(original, "Flags")), now = was;
        do now = (was & 0xFE000000u) | ((now + 0x3571u) & 0x01FFFFFFu); while (!flags.Add(now));
        Set(copy, "Flags", Convert.ChangeType(now, original.GetType().GetProperty("Flags").PropertyType));
        asset.AddObject(copy);
        ((IList)Get(root, "Objects")).Add(new PointerRef(copy));

        var counts = new int[3];
        for (int n = 0; n < 3; n++) {
            IList list = (IList)Get(root, Lists[n]);
            foreach (object link in list.Cast<object>().Where(c => Is(c, "Source", original) || Is(c, "Target", original)).ToList()) {
                object edge = Shallow(link);
                foreach (string end in new[] { "Source", "Target" })
                    if (Is(link, end, original)) Set(edge, end, new PointerRef(copy));
                list.Add(edge);
                counts[n]++;
            }
        }
        return new Copy { Entry = entry, Original = Id(original), Added = id, Property = counts[0], Event = counts[1], Link = counts[2] };
    }

    static void Verify(EbxAsset asset, Guid baseFile, Copy c) {
        var spawners = asset.Objects.Where(o => Spawns(o, baseFile)).ToList();
        Need(spawners.Count == 2, "expected two spawn points in " + c.Entry.Filename);
        object a = spawners.Single(o => Id(o) == c.Original), b = spawners.Single(o => Id(o) == c.Added);
        Need(Convert.ToUInt32(Get(a, "Flags")) != Convert.ToUInt32(Get(b, "Flags")), "the copy has the same id");
        var objects = ((IList)Get(asset.RootObject, "Objects")).Cast<PointerRef>().ToList();
        Need(objects.Any(p => p.Type == PointerRefType.Internal && Object.ReferenceEquals(p.Internal, b)), "the copy is not part of the prefab");
        int[] expected = { c.Property, c.Event, c.Link };
        for (int n = 0; n < 3; n++) {
            IList list = (IList)Get(asset.RootObject, Lists[n]);
            Need(list.Cast<object>().Count(x => Is(x, "Source", a) || Is(x, "Target", a)) == expected[n]
                && list.Cast<object>().Count(x => Is(x, "Source", b) || Is(x, "Target", b)) == expected[n], Lists[n] + " of the copy differ in " + c.Entry.Filename);
        }
    }

    static List<PointerRef> Registered(EbxAsset asset) { return ((IList)Get(asset.RootObject, "Objects")).Cast<PointerRef>().ToList(); }
    static bool Names(PointerRef p, Guid file, Guid item) { return p.Type == PointerRefType.External && p.External.FileGuid == file && p.External.ClassGuid == item; }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Plane-Points-x2.fbmod");
        EbxAssetEntry baseEntry = am.GetEbxEntry(BaseSpawner);
        List<EbxAssetEntry> prefabs = Targets.Select(n => am.GetEbxEntry(BaseSpawner + "_" + n)).ToList();
        var registries = am.EnumerateEbx().Where(e => e.Type == "NetworkRegistryAsset" && !e.Name.ToLowerInvariant().Contains("/sp/")
            && prefabs.Any(p => e.DependentAssets.Contains(p.Guid))).OrderBy(e => e.Name).ToList();
        Prime(am.GetEbx(baseEntry, true));
        foreach (EbxAssetEntry entry in prefabs) Prime(am.GetEbx(entry, true));
        if (registries.Count > 0) Prime(am.GetEbx(registries[0], true));

        var flags = new HashSet<uint>();
        foreach (EbxAssetEntry entry in prefabs.Concat(new[] { baseEntry }))
            foreach (object o in am.GetEbx(entry).Objects)
                if (o.GetType().GetProperty("Flags") != null) flags.Add(Convert.ToUInt32(Get(o, "Flags")));

        var copies = new List<Copy>();
        foreach (EbxAssetEntry entry in prefabs) {
            EbxAsset asset = am.GetEbx(entry, true);
            Copy c = Duplicate(entry, asset, baseEntry.Guid, flags);
            Verify(asset, baseEntry.Guid, c);
            am.ModifyEbx(entry.Name, asset);
            copies.Add(c);
            Console.WriteLine("  {0}: copied with {1} property, {2} event, {3} link connections", entry.Filename, c.Property, c.Event, c.Link);
        }

        var changed = new Dictionary<EbxAssetEntry, List<Copy>>();
        var sizes = new Dictionary<EbxAssetEntry, int>();
        foreach (EbxAssetEntry registry in registries) {
            EbxAsset asset = am.GetEbx(registry, true);
            IList objects = (IList)Get(asset.RootObject, "Objects");
            var listed = copies.Where(c => Registered(asset).Any(p => Names(p, c.Entry.Guid, c.Original))).ToList();
            if (listed.Count == 0) continue;
            sizes[registry] = objects.Count;
            foreach (Copy c in listed) objects.Add(new PointerRef(new EbxImportReference { FileGuid = c.Entry.Guid, ClassGuid = c.Added }));
            am.ModifyEbx(registry.Name, asset);
            changed[registry] = listed;
        }
        Console.WriteLine("  network registries updated: {0}", changed.Count);
        Need(changed.Count > 0, "no registry lists the plane spawners");

        ModSettings settings = new ModSettings { Title = "BF1 Plane Points x2", Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "Every plane spawn point has a second one." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == prefabs.Count + changed.Count && files.All(r => r.Type == ModResourceType.Ebx), "mod holds unexpected resources: " + files.Count);
        Func<EbxAssetEntry, EbxAsset> stored = entry => {
            var file = files.Single(r => String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file))))
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(cas.Read()), App.FileSystem))
                return reader.ReadAsset<EbxAsset>();
        };
        foreach (Copy c in copies) Verify(stored(c.Entry), baseEntry.Guid, c);
        foreach (var pair in changed) {
            List<PointerRef> list = Registered(stored(pair.Key));
            Need(list.Count == sizes[pair.Key] + pair.Value.Count, "registry size is wrong: " + pair.Key.Name);
            foreach (Copy c in pair.Value)
                Need(list.Count(p => Names(p, c.Entry.Guid, c.Added)) == 1 && list.Count(p => Names(p, c.Entry.Guid, c.Original)) == 1, "registry entry is wrong: " + pair.Key.Name);
        }
        Console.WriteLine("verified {0}: {1} prefabs, {2} registries, {3} bytes", Path.GetFileName(path), copies.Count, changed.Count, new FileInfo(path).Length);
    }
}
}
