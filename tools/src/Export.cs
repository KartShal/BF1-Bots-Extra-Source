// Builds an .fbmod that raises MaxCountSimultaneously on BF1 tank and plane spawner prefabs.
// Usage: Export.exe <frostyEditorDir> <gameDir> <outputDir> <count> [<count> ...]
// Game files are only read. The .fbmod is verified by reading it back.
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

namespace Export {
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
    static readonly string[] Targets = { "Tanker", "Tanker_MarkV", "Tanker_Putilov", "Tanker_Wheeled",
        "Pilot_Base", "Pilot_FightersOnly", "Pilot_NoBombers", "Pilot_NoHeavyBomber" };

    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }
    static readonly int Port = Hash("MaxCountSimultaneously");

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

    static List<object> Items(object list) { return ((IEnumerable)list).Cast<object>().ToList(); }
    static object Get(object o, string name) { return o.GetType().GetProperty(name).GetValue(o, null); }
    static void Set(object o, string name, object value) { o.GetType().GetProperty(name).SetValue(o, value, null); }

    static object Face(EbxAsset asset) {
        PointerRef p = (PointerRef)Get(asset.RootObject, "Interface");
        Need(p.Type == PointerRefType.Internal, "prefab has no interface");
        return p.Internal;
    }

    static object Inner(EbxAsset asset, Guid baseFile) {
        var found = asset.Objects.Where(o => {
            PropertyInfo p = o.GetType().GetProperty("Blueprint");
            if (p == null || p.PropertyType != typeof(PointerRef)) return false;
            PointerRef r = (PointerRef)p.GetValue(o, null);
            return r.Type == PointerRefType.External && r.External.FileGuid == baseFile;
        }).ToList();
        Need(found.Count == 1, "expected exactly one base spawner inside the prefab");
        return found[0];
    }

    static bool Points(object connection, string end, object target) {
        PointerRef r = (PointerRef)Get(connection, end);
        return r.Type == PointerRefType.Internal && Object.ReferenceEquals(r.Internal, target);
    }

    static readonly int In0 = Hash("In0");

    static object Clone(object source) {
        object copy = Activator.CreateInstance(source.GetType());
        foreach (PropertyInfo p in source.GetType().GetProperties().Where(p => p.CanWrite)) p.SetValue(copy, p.GetValue(source, null), null);
        return copy;
    }

    static List<object> LimitInputs(IList connections, object inner) {
        return Items(connections).Where(c => Points(c, "Target", inner) && (int)Get(c, "TargetFieldId") == Port).ToList();
    }

    // The level sends a team-wide cap ("2 tanks per team") into the prefab's selection mapping. That link is
    // cut and the cap is written into the mapping itself, so it holds on every map and mode.
    static readonly int[] CapPorts = { Hash("TotalCountSimultaneouslyOfSpawnType"),
        Hash("TotalCountSimultaneouslyOfSpawnTypeTeam1"), Hash("TotalCountSimultaneouslyOfSpawnTypeTeam2") };

    static int Cap(string prefab, int count) { return prefab.Contains("Pilot") ? count * 2 + 2 : count * 2; }

    static object Mapping(EbxAsset asset) {
        return asset.Objects.Single(o => o.GetType().Name == "SelectionMappingEntityData");
    }

    static List<object> CapInputs(IList connections, object mapping) {
        return Items(connections).Where(c => Points(c, "Target", mapping) && CapPorts.Contains((int)Get(c, "TargetFieldId"))).ToList();
    }

    static void RaiseTeamCap(EbxAsset asset, int cap) {
        object mapping = Mapping(asset);
        IList connections = (IList)Get(asset.RootObject, "PropertyConnections");
        int links = CapInputs(connections, mapping).Count;
        Need(links == 3, "expected three team cap links, found " + links);
        for (int i = connections.Count - 1; i >= 0; i--)
            if (Points(connections[i], "Target", mapping) && CapPorts.Contains((int)Get(connections[i], "TargetFieldId")))
                connections.RemoveAt(i);
        Set(mapping, "TotalCountSimultaneouslyOfSpawnTypeTeam1", cap);
        Set(mapping, "TotalCountSimultaneouslyOfSpawnTypeTeam2", cap);
    }

    static void VerifyTeamCap(EbxAsset asset, int cap) {
        object mapping = Mapping(asset);
        Need(CapInputs((IList)Get(asset.RootObject, "PropertyConnections"), mapping).Count == 0, "the level can still override the team cap");
        Need(Convert.ToInt32(Get(mapping, "TotalCountSimultaneouslyOfSpawnType")) == -1
            && Convert.ToInt32(Get(mapping, "TotalCountSimultaneouslyOfSpawnTypeTeam1")) == cap
            && Convert.ToInt32(Get(mapping, "TotalCountSimultaneouslyOfSpawnTypeTeam2")) == cap, "team cap did not survive");
    }

    static string Patch(EbxAsset asset, Guid baseFile, int count) {
        object root = asset.RootObject, face = Face(asset), inner = Inner(asset, baseFile);
        IList fields = (IList)Get(face, "Fields");
        IList connections = (IList)Get(root, "PropertyConnections");
        Need(!Items(fields).Any(f => (int)Get(f, "Id") == Port), "prefab already exposes the limit");

        List<object> existing = LimitInputs(connections, inner);
        object sample;
        string how;
        if (existing.Count == 0) {
            // Tanks: copy an existing interface -> inner spawner connection and retarget it.
            object link = Items(connections).First(c => Points(c, "Source", face) && Points(c, "Target", inner)
                && (int)Get(c, "SourceFieldId") == (int)Get(c, "TargetFieldId"));
            sample = Items(fields).Single(f => (int)Get(f, "Id") == (int)Get(link, "SourceFieldId"));
            object edge = Clone(link);
            Set(edge, "SourceFieldId", Port);
            Set(edge, "TargetFieldId", Port);
            connections.Add(edge);
            how = "new connection, flags 0x" + Convert.ToUInt32(Get(edge, "Flags")).ToString("x");
        } else {
            // Planes: a hub picks the limit. Input 0 is the normal-mode value 1; input 1 (air modes) stays untouched.
            Need(existing.Count == 1, "more than one limit connection");
            object hub = ((PointerRef)Get(existing[0], "Source")).Internal;
            Need(hub.GetType().Name == "IntHubEntityData", "limit is not driven by an int hub");
            object normal = Items(connections).Single(c => Points(c, "Target", hub) && (int)Get(c, "TargetFieldId") == In0);
            Need(Points(normal, "Source", face), "normal-mode limit does not come from the interface");
            sample = Items(fields).Single(f => (int)Get(f, "Id") == (int)Get(normal, "SourceFieldId"));
            Need(Get(sample, "Value").ToString() == "Int32 1", "normal-mode limit is not 1: " + Get(sample, "Value"));
            Set(normal, "SourceFieldId", Port);
            how = "rewired hub input 0";
        }

        object field = Clone(sample);
        Set(field, "Id", Port);
        Set(field, "Value", new CString("Int32 " + count.ToString(CultureInfo.InvariantCulture)));
        fields.Add(field);
        return how;
    }

    static void Verify(EbxAsset asset, Guid baseFile, int count) {
        object face = Face(asset), inner = Inner(asset, baseFile);
        IList connections = (IList)Get(asset.RootObject, "PropertyConnections");
        object field = Items(Get(face, "Fields")).Single(f => (int)Get(f, "Id") == Port);
        Need(Get(field, "Value").ToString() == "Int32 " + count, "limit value did not survive");
        object link = Items(connections).Single(c => Points(c, "Source", face) && (int)Get(c, "SourceFieldId") == Port);
        object target = ((PointerRef)Get(link, "Target")).Internal;
        if (Object.ReferenceEquals(target, inner)) {
            Need((int)Get(link, "TargetFieldId") == Port, "limit goes to the wrong input");
        } else {
            Need((int)Get(link, "TargetFieldId") == In0 && Points(LimitInputs(connections, inner).Single(), "Source", target), "hub wiring is wrong");
        }
        Need(LimitInputs(connections, inner).Count == 1, "spawner must have exactly one limit input");
    }

    // The base spawner must really feed its own limit port into the vehicle spawn entity.
    static void CheckBase(EbxAsset asset) {
        object face = Face(asset);
        Need(Items(Get(asset.RootObject, "PropertyConnections")).Any(c => Points(c, "Source", face)
            && (int)Get(c, "SourceFieldId") == Port && (int)Get(c, "TargetFieldId") == Port
            && ((PointerRef)Get(c, "Target")).Internal.GetType().Name == "VehicleSpawnReferenceObjectData"), "base spawner does not forward the limit");
    }

    // Frosty writes a type's fields in reflection order, and .NET lists members first looked up by name ahead
    // of the rest. Listing all of them before any lookup keeps the order the types were declared in.
    static void Prime(EbxAsset asset) {
        foreach (object o in asset.Objects)
            foreach (PropertyInfo p in o.GetType().GetProperties()) {
                IList list = p.GetValue(o, null) as IList;
                if (list != null) foreach (object item in list) if (item != null) item.GetType().GetProperties();
            }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        foreach (string name in new[] { "" }.Concat(Targets.Select(n => "_" + n))) Prime(am.GetEbx(am.GetEbxEntry(BaseSpawner + name), true));
        string outputDir = Directory.CreateDirectory(args[2]).FullName;
        EbxAssetEntry baseEntry = am.GetEbxEntry(BaseSpawner);
        Need(baseEntry != null, "base spawner not found");
        CheckBase(am.GetEbx(baseEntry, true));
        List<EbxAssetEntry> entries = Targets.Select(n => am.GetEbxEntry(BaseSpawner + "_" + n)).ToList();
        Need(entries.All(e => e != null), "a spawner prefab is missing");

        foreach (string argument in args.Skip(3)) {
            int count = int.Parse(argument, CultureInfo.InvariantCulture);
            Need(count >= 2 && count <= 4, "count must be 2..4");
            string path = Path.Combine(outputDir, "BF1-More-Vehicles-x" + count + ".fbmod");
            foreach (EbxAssetEntry entry in entries) {
                EbxAsset asset = am.GetEbx(entry, true);
                int cap = Cap(entry.Filename, count);
                Console.WriteLine("  {0}: {1}, team cap {2}", entry.Filename, Patch(asset, baseEntry.Guid, count), cap);
                RaiseTeamCap(asset, cap);
                Verify(asset, baseEntry.Guid, count);
                VerifyTeamCap(asset, cap);
                am.ModifyEbx(entry.Name, asset);
            }
            ModSettings settings = new ModSettings { Title = "BF1 More Vehicles x" + count, Author = "local", Category = "Gameplay",
                Version = "2.0", Description = "Team cap " + (count * 2) + " per tank type group and " + (count * 2 + 2) + " planes; each spawner keeps up to " + count + " vehicles." };
            new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
            foreach (EbxAssetEntry entry in entries) { am.RevertAsset(entry, dataOnly: true); entry.IsDirty = false; }

            FrostyMod mod = new FrostyMod(path);
            var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
            Need(files.Count == entries.Count && files.All(r => r.Type == ModResourceType.Ebx), "mod holds unexpected resources: " + files.Count);
            foreach (EbxAssetEntry entry in entries) {
                var file = files.Single(r => String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
                using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file))))
                using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(cas.Read()), App.FileSystem)) {
                    EbxAsset stored = reader.ReadAsset<EbxAsset>();
                    Verify(stored, baseEntry.Guid, count);
                    VerifyTeamCap(stored, Cap(entry.Filename, count));
                }
            }
            Console.WriteLine("verified {0}: {1} prefabs, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
        }
    }
}
}
