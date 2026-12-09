// Read-only: where does the "Enabled" of each tank stand of a mode file come from, in the game's file and in a mod's.
// Usage: Gate.exe <frostyEditorDir> <gameDir> <modeAsset> [mod.fbmod] [depth]
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace Gate {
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
    static readonly Dictionary<int, string> names = new Dictionary<int, string>();
    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }
    static object Get(object o, string name) { PropertyInfo p = o.GetType().GetProperty(name); return p == null ? null : p.GetValue(o, null); }
    static string Name(int id) { string n; return names.TryGetValue(id, out n) ? n : "#" + id; }

    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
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

    static EbxAsset mode;
    static readonly Dictionary<Guid, Dictionary<Guid, object>> cache = new Dictionary<Guid, Dictionary<Guid, object>>();

    static object Target(PointerRef p) {
        if (p.Type == PointerRefType.Internal) return p.Internal;
        if (p.Type != PointerRefType.External) return null;
        Dictionary<Guid, object> map;
        if (!cache.TryGetValue(p.External.FileGuid, out map)) {
            map = new Dictionary<Guid, object>();
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            if (e != null)
                foreach (object o in App.AssetManager.GetEbx(e).Objects) {
                    object id = Get(o, "__InstanceGuid");
                    if ((bool)Get(id, "IsExported")) map[(Guid)Get(id, "ExportedGuid")] = o;
                }
            cache[p.External.FileGuid] = map;
        }
        object found;
        return map.TryGetValue(p.External.ClassGuid, out found) ? found : null;
    }

    static List<object> ids = new List<object>();
    static string Label(object o) {
        if (o == null) return "?";
        int at = ids.FindIndex(x => Object.ReferenceEquals(x, o));
        if (at < 0) { ids.Add(o); at = ids.Count - 1; }
        string extra = "";
        object blueprint = Get(o, "Blueprint");
        if (blueprint is PointerRef && ((PointerRef)blueprint).Type == PointerRefType.External) {
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(((PointerRef)blueprint).External.FileGuid);
            if (e != null) extra = "(" + e.Filename + ")";
            object t = Get(o, "BlueprintTransform");
            if (t != null) { object v = Get(t, "trans"); extra += " @" + Math.Round(Convert.ToSingle(Get(v, "x"))) + "," + Math.Round(Convert.ToSingle(Get(v, "z"))); }
        }
        return o.GetType().Name.Replace("EntityData", "").Replace("ReferenceObjectData", "Ref") + extra + " [" + at + "]";
    }

    static string Settings(object o) {
        if (o.GetType().GetProperty("Blueprint") != null) return "";
        var parts = new List<string>();
        foreach (PropertyInfo p in o.GetType().GetProperties()) {
            if (p.Name.StartsWith("__") || p.Name == "Flags" || p.Name == "Realm") continue;
            object v = p.GetValue(o, null);
            if (v == null) continue;
            if (v.GetType().IsPrimitive || v.GetType().IsEnum) parts.Add(p.Name + "=" + Convert.ToString(v, CultureInfo.InvariantCulture));
            else if (v is IList && ((IList)v).Count > 0) parts.Add(p.Name + "[" + ((IList)v).Count + "]");
        }
        return parts.Count == 0 ? "" : " {" + string.Join(" ", parts.ToArray()) + "}";
    }

    static readonly HashSet<object> expanded = new HashSet<object>();

    static void Inputs(object node, int depth, int max, string indent) {
        object root = mode.RootObject;
        foreach (string list in new[] { "PropertyConnections", "EventConnections" }) {
            foreach (object link in (IList)Get(root, list)) {
                object target = Target((PointerRef)Get(link, "Target"));
                if (!Object.ReferenceEquals(target, node)) continue;
                object source = Target((PointerRef)Get(link, "Source"));
                string what = list == "PropertyConnections"
                    ? Name((int)Get(link, "SourceFieldId")) + " -> " + Name((int)Get(link, "TargetFieldId"))
                    : "event " + Name((int)Get(Get(link, "SourceEvent"), "Id")) + " -> " + Name((int)Get(Get(link, "TargetEvent"), "Id"));
                bool again = source != null && expanded.Contains(source);
                Console.WriteLine("{0}{1}  from {2}{3}{4}", indent, what, Label(source), source == null || again ? "" : Settings(source), again ? " (see above)" : "");
                if (source != null && !again && depth < max && source.GetType().GetProperty("Blueprint") == null) {
                    expanded.Add(source);
                    Inputs(source, depth + 1, max, indent + "    ");
                }
            }
        }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        EbxAssetEntry entry = am.GetEbxEntry(args[2]);
        if (args.Length > 3 && args[3] != "-") {
            FrostyMod mod = new FrostyMod(Path.GetFullPath(args[3]));
            var held = mod.Resources.Single(r => r.Type != ModResourceType.Embedded && String.Equals(r.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(held))))
            using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(cas.Read()), App.FileSystem))
                mode = reader.ReadAsset<EbxAsset>();
        }
        else mode = am.GetEbx(entry);
        int max = args.Length > 4 ? int.Parse(args[4]) : 4;
        foreach (string n in new[] { "Enabled", "Disabled", "In", "Out", "Value", "A", "B", "SetTrue", "SetFalse", "Toggle", "OnTrue", "OnFalse", "OnSetTrue", "OnSetFalse", "OnChanged",
                "Enable", "Disable", "Team", "TeamId", "Reset", "Impulse", "Input", "Output", "Result", "InputA", "InputB", "Input1", "Input2", "Input3", "Input4", "In1", "In2",
                "InValue", "OutValue", "BoolValue", "IsEnabled", "OnSpawned", "OnUnspawned", "OnCaptured", "OnLost", "Captured", "Open", "Close", "Start", "Stop", "Fire", "Triggered" })
            names[Hash(n)] = n;
        var objects = mode.Objects.ToList();
        var tanks = new List<object>();
        foreach (object link in (IList)Get(mode.RootObject, "PropertyConnections")) {
            object target = Target((PointerRef)Get(link, "Target"));
            if (target == null || tanks.Any(t => Object.ReferenceEquals(t, target))) continue;
            object blueprint = Get(target, "Blueprint");
            if (!(blueprint is PointerRef) || ((PointerRef)blueprint).Type != PointerRefType.External) continue;
            EbxAssetEntry b = am.GetEbxEntry(((PointerRef)blueprint).External.FileGuid);
            if (b != null && b.Filename.StartsWith("SpawnerPrefab_Tanker")) tanks.Add(target);
        }
        Console.WriteLine("tank stands wired in this mode: {0}", tanks.Count);
        foreach (object tank in tanks) {
            Console.WriteLine("== {0}", Label(tank));
            Inputs(tank, 1, max, "   ");
        }
    }
}
}
