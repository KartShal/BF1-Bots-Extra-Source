// Read-only explorer of BF1 EBX data (Frosty 1.0.6.3).
// Usage: Explore.exe <frostyEditorDir> <gameDir> refs <targetRegex>
//        Explore.exe <frostyEditorDir> <gameDir> dump <assetName> [objectTypeRegex]
//        Explore.exe <frostyEditorDir> <gameDir> dumpall <assetNameRegex> [objectTypeRegex]
//        Explore.exe <frostyEditorDir> <gameDir> users <assetName>
//        Explore.exe <frostyEditorDir> <gameDir> usersall <assetNameRegex>
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace Explore {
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

    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
        File.WriteAllText("scan-config.json", "{}");
        Config.Load("scan-config.json");
        App.FileSystem = new FileSystem(game);
        // A mod profile keeps a link to an Update folder the game does not have.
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

    static List<object> all = new List<object>();

    static string Short(object o) {
        int position = all.FindIndex(x => Object.ReferenceEquals(x, o));
        if (position >= 0) return o.GetType().Name + "@" + position;
        PropertyInfo p = o.GetType().GetProperty("__InstanceGuid");
        if (p == null) return o.GetType().Name;
        string id = p.GetValue(o, null).ToString();
        return o.GetType().Name + "#" + (id.Length > 8 ? id.Substring(0, 8) : id);
    }

    static string Value(object v) {
        if (v == null) return "null";
        if (v is PointerRef) {
            PointerRef p = (PointerRef)v;
            if (p.Type == PointerRefType.Null) return null;
            if (p.Type == PointerRefType.Internal) return "->" + Short(p.Internal);
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            return "=>" + (e == null ? p.External.FileGuid.ToString() : e.Name) + "#" + p.External.ClassGuid.ToString().Substring(0, 8);
        }
        Type t = v.GetType();
        if (t.IsPrimitive || t.IsEnum || v is decimal) return Convert.ToString(v, CultureInfo.InvariantCulture);
        if (v is string || t.Name == "CString" || t.Name == "Guid") return v.ToString();
        bool deep = Environment.GetEnvironmentVariable("EXPLORE_DEEP") == "1";
        if (deep && t.Name == "LinearTransform") {
            dynamic at = ((dynamic)v).trans;
            return string.Format(CultureInfo.InvariantCulture, "pos({0:0.0}, {1:0.0}, {2:0.0})", (float)at.x, (float)at.y, (float)at.z);
        }
        if (deep && t.Name == "Vec3") {
            dynamic vv = v;
            return string.Format(CultureInfo.InvariantCulture, "({0:0.###},{1:0.###},{2:0.###})", (float)vv.x, (float)vv.y, (float)vv.z);
        }
        if (deep && v is IList && ((IList)v).Count > 0)
            return "[\r\n      " + string.Join("\r\n      ", ((IList)v).Cast<object>().Select(x => Value(x) ?? "-").ToArray()) + " ]";
        if (deep && !(v is string) && !t.IsPrimitive && !t.IsEnum && !(v is IList) && t.Name != "CString" && t.Name != "Guid" && t.Name != "Vec3" && t.Name != "LinearTransform" && !(v is decimal))
            return "{" + string.Join(" ", t.GetProperties().Where(p => !p.Name.StartsWith("__")).Select(p => new { p.Name, Text = Value(p.GetValue(v, null)) }).Where(p => p.Text != null).Select(p => p.Name + "=" + p.Text).ToArray()) + "}";
        if (v is IList) {
            IList list = (IList)v;
            if (list.Count == 0) return null;
            if (list[0] != null && (list[0] is string || list[0].GetType().Name == "CString" || list[0].GetType().IsEnum))
                return "[" + string.Join(", ", list.Cast<object>().Select(x => x.ToString()).ToArray()) + "]";
            return "[" + list.Count + "]";
        }
        if (t.Name == "Vec3" || t.Name == "LinearTransform") return null;
        return t.Name;
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string mode = args[2];
        if (mode == "refs") {
            Regex wanted = new Regex(args[3], RegexOptions.IgnoreCase);
            HashSet<Guid> targets = new HashSet<Guid>(am.EnumerateEbx().Where(e => wanted.IsMatch(e.Name) && e.Type == "VehicleBlueprint").Select(e => e.Guid));
            Console.WriteLine("vehicle blueprints: {0}", targets.Count);
            var users = am.EnumerateEbx().Where(e => e.DependentAssets.Any(g => targets.Contains(g))).ToList();
            Console.WriteLine("assets referencing them: {0}", users.Count);
            foreach (var group in users.GroupBy(e => string.Join("/", e.Name.ToLowerInvariant().Split('/').Take(3).ToArray())).OrderByDescending(g => g.Count()).Take(45))
                Console.WriteLine("{0}  x{1}  e.g. {2} [{3}]", group.Key, group.Count(), group.First().Name, group.First().Type);
            return;
        }
        if (mode == "find") {
            Regex find = new Regex(args[3], RegexOptions.IgnoreCase);
            var hits = am.EnumerateEbx().Where(e => find.IsMatch(e.Name) && e.Type != "NetworkRegistryAsset" && !e.Name.ToLowerInvariant().Contains("/sp/")).OrderBy(e => e.Name).ToList();
            Console.WriteLine("hits: {0}", hits.Count);
            foreach (var e in hits.Take(args.Length > 4 ? int.Parse(args[4]) : 60)) Console.WriteLine("{0} [{1}]", e.Name, e.Type);
            return;
        }
        if (mode == "dumpall") {
            // dumpall <nameRegex> [objectTypeRegex]: dump of every asset whose name matches, meshes, textures and sounds left out.
            Regex many = new Regex(args[3], RegexOptions.IgnoreCase);
            Regex skip = new Regex("Mesh|Texture|Sound|Emitter|MovieTexture|MeshVariationDatabase", RegexOptions.IgnoreCase);
            foreach (var e in am.EnumerateEbx().Where(e => many.IsMatch(e.Name) && !skip.IsMatch(e.Type)).OrderBy(e => e.Name).ToList()) {
                Console.WriteLine("==== {0} [{1}]", e.Name, e.Type);
                Dump(am, e, args.Length > 4 ? args[4] : ".");
            }
            return;
        }
        if (mode == "usersall") {
            // usersall <nameRegex>: for every matching asset, the assets that depend on it.
            Regex many = new Regex(args[3], RegexOptions.IgnoreCase);
            var all = am.EnumerateEbx().ToList();
            foreach (var t in all.Where(e => many.IsMatch(e.Name)).OrderBy(e => e.Name).ToList()) {
                Console.WriteLine("==== {0} [{1}]", t.Name, t.Type);
                foreach (var e in all.Where(e => e.DependentAssets.Contains(t.Guid)).OrderBy(e => e.Name))
                    Console.WriteLine("  {0} [{1}]", e.Name, e.Type);
            }
            return;
        }
        EbxAssetEntry entry = am.GetEbxEntry(args[3]);
        if (entry == null) { Console.WriteLine("no such asset"); return; }
        if (mode == "users") {
            foreach (var e in am.EnumerateEbx().Where(e => e.DependentAssets.Contains(entry.Guid)).OrderBy(e => e.Name))
                Console.WriteLine("{0} [{1}]", e.Name, e.Type);
            return;
        }
        if (mode == "ids") {
            // Exported id, type and plain settings of chosen objects: ids <asset> <id,id,...>
            foreach (object o in am.GetEbx(entry).Objects) {
                object id = o.GetType().GetProperty("__InstanceGuid").GetValue(o, null);
                string text = id.ToString();
                if (!args[4].Split(',').Any(wantedId => text.StartsWith(wantedId, StringComparison.OrdinalIgnoreCase))) continue;
                Console.WriteLine("{0} {1} {2}", text.Substring(0, 8), o.GetType().Name, string.Join(" ", o.GetType().GetProperties()
                    .Where(p => !p.Name.StartsWith("__") && p.Name != "Flags").Select(p => new { p.Name, Text = Value(p.GetValue(o, null)) })
                    .Where(p => p.Text != null).Select(p => p.Name + "=" + p.Text).ToArray()));
            }
            return;
        }
        Dump(am, entry, args.Length > 4 ? args[4] : ".");
    }

    static void Dump(AssetManager am, EbxAssetEntry entry, string typeRegex) {
        Regex types = new Regex(typeRegex, RegexOptions.IgnoreCase);
        bool deep = Environment.GetEnvironmentVariable("EXPLORE_DEEP") == "1";
        EbxAsset asset = am.GetEbx(entry);
        all = asset.Objects.ToList();
        foreach (object o in asset.Objects)
            foreach (PropertyInfo p in o.GetType().GetProperties()) names[Hash(p.Name)] = p.Name;
        foreach (string extra in new[] { "TargetScore", "Team", "TeamId", "MaxCount", "MaxCountSimultaneously", "TotalCountSimultaneouslyOfType",
                "TotalCountSimultaneouslyOfTypeTeam1", "TotalCountSimultaneouslyOfTypeTeam2", "SpawnDelay", "InitialSpawnDelay", "Enabled", "AutoSpawn", "VehicleType", "Count", "MaxVehicles" })
            names[Hash(extra)] = extra;
        foreach (object o in asset.Objects) {
            if (!types.IsMatch(o.GetType().Name)) continue;
            StringBuilder line = new StringBuilder(Short(o));
            // The first 8 characters of an exported object's guid: what "name#xxxxxxxx" in other files points at.
            if (deep && ((dynamic)o).GetInstanceGuid().IsExported) line.Append(" #").Append(((Guid)((dynamic)o).GetInstanceGuid().ExportedGuid).ToString().Substring(0, 8));
            foreach (PropertyInfo p in o.GetType().GetProperties()) {
                if (p.Name.StartsWith("__") || p.Name == "Flags" || p.Name.Contains("Enlighten") || p.Name.Contains("Cast") || p.Name.Contains("Lightmap") || p.Name.Contains("Radiosity")) continue;
                object v = p.GetValue(o, null);
                if (v is IList && (p.Name == "PropertyConnections" || p.Name == "Fields" || p.Name == "EventConnections" || p.Name == "LinkConnections")) {
                    foreach (object item in (IList)v) {
                        line.Append("\r\n    ").Append(p.Name).Append(": ");
                        foreach (PropertyInfo q in item.GetType().GetProperties()) {
                            if (q.Name == "Flags") continue;
                            object w = q.GetValue(item, null);
                            string s = Value(w), known; if (w != null && (w.GetType().Name == "EventSpec")) s = Value(w.GetType().GetProperty("Id").GetValue(w, null)); int number; if (s != null && int.TryParse(s, out number) && names.TryGetValue(number, out known)) s = known;
                            if (w is int && names.TryGetValue((int)w, out known)) s = known;
                            if (s != null) line.Append(q.Name).Append('=').Append(s).Append(' ');
                        }
                    }
                    continue;
                }
                string text = Value(v);
                if (text != null) line.Append(' ').Append(p.Name).Append('=').Append(text);
            }
            Console.WriteLine(line.ToString());
        }
    }
}
}
