// Read-only scan for unlimited ammo settings in BF1 EBX (Frosty 1.0.6.3).
// Usage: InfScan.exe <frostyEditorDir> <gameDir> types <nameRegex>
//        InfScan.exe <frostyEditorDir> <gameDir> scan <assetTypeRegex> [nameRegex]
//        InfScan.exe <frostyEditorDir> <gameDir> props <assetTypeRegex> <propertyRegex> [nameRegex]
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
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace InfScan {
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
    public void LogError(string text, params object[] args) { }
}

internal static class Tool {
    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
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

    static string V(object v) {
        if (v == null) return "null";
        if (v is PointerRef) {
            PointerRef p = (PointerRef)v;
            if (p.Type == PointerRefType.Null) return "null";
            if (p.Type == PointerRefType.Internal) return "->" + p.Internal.GetType().Name;
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            return "=>" + (e == null ? p.External.FileGuid.ToString() : e.Name);
        }
        Type t = v.GetType();
        if (t.IsPrimitive || t.IsEnum) return Convert.ToString(v, CultureInfo.InvariantCulture);
        if (v is IList) return "[" + ((IList)v).Count + "]";
        return v.ToString();
    }

    // Walks an object and its nested (non-pointer) structs.
    static IEnumerable<KeyValuePair<string, object>> Walk(object o, string path, int depth) {
        if (o == null || depth > 4) yield break;
        foreach (PropertyInfo p in o.GetType().GetProperties()) {
            if (p.Name.StartsWith("__") || p.GetIndexParameters().Length > 0) continue;
            object v;
            try { v = p.GetValue(o, null); } catch { continue; }
            string here = path + "." + p.Name;
            yield return new KeyValuePair<string, object>(here, v);
            if (v is IList) {
                IList list = (IList)v;
                for (int i = 0; i < list.Count && i < 200; i++) {
                    object item = list[i];
                    yield return new KeyValuePair<string, object>(here + "[" + i + "]", item);
                    if (item == null || item is PointerRef || item is string) continue;
                    Type it = item.GetType();
                    if (it.IsPrimitive || it.IsEnum || it.Name == "CString" || it.Name == "Guid") continue;
                    foreach (var kv in Walk(item, here + "[" + i + "]", depth + 1)) yield return kv;
                }
                continue;
            }
            if (v == null || v is PointerRef || v is string) continue;
            Type t = v.GetType();
            if (t.IsPrimitive || t.IsEnum || t.Name == "CString" || t.Name == "Guid" || t.Name == "Vec3" || t.Name == "LinearTransform") continue;
            foreach (var kv in Walk(v, here, depth + 1)) yield return kv;
        }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string mode = args[2];
        if (mode == "types") {
            Regex re = new Regex(args[3], RegexOptions.IgnoreCase);
            foreach (var g in am.EnumerateEbx().Where(e => re.IsMatch(e.Name)).GroupBy(e => e.Type).OrderByDescending(g => g.Count()).Take(60))
                Console.WriteLine("{0} x{1} e.g. {2}", g.Key, g.Count(), g.First().Name);
            return;
        }
        Regex types = new Regex(args[3], RegexOptions.IgnoreCase);
        Regex props = mode == "props" ? new Regex(args[4], RegexOptions.IgnoreCase) : null;
        Regex names = new Regex(mode == "props" ? (args.Length > 5 ? args[5] : ".") : (args.Length > 4 ? args[4] : "."), RegexOptions.IgnoreCase);
        var entries = am.EnumerateEbx().Where(e => types.IsMatch(e.Type) && names.IsMatch(e.Name)).OrderBy(e => e.Name).ToList();
        Console.WriteLine("assets: {0}", entries.Count);
        var ammo = new Dictionary<string, List<string>>(); var counts = new Dictionary<string, int>();
        int failed = 0;
        foreach (EbxAssetEntry entry in entries) {
            EbxAsset asset;
            try { asset = am.GetEbx(entry); } catch { failed++; continue; }
            foreach (object o in asset.Objects) {
                string tn = o.GetType().Name;
                if (mode == "props") {
                    foreach (var kv in Walk(o, tn, 0))
                        if (props.IsMatch(kv.Key)) Console.WriteLine("{0} | {1} = {2}", entry.Name, kv.Key, V(kv.Value));
                    continue;
                }
                // scan mode: ammo blocks and unlimited flags
                foreach (var kv in Walk(o, tn, 0)) {
                    if (kv.Key.EndsWith(".NumberOfMagazines")) {
                        object holder = null;
                        // find MagazineCapacity sibling
                        string capKey = kv.Key.Substring(0, kv.Key.Length - "NumberOfMagazines".Length) + "MagazineCapacity";
                        int cap = -999;
                        foreach (var kv2 in Walk(o, tn, 0)) if (kv2.Key == capKey) { cap = Convert.ToInt32(kv2.Value); break; }
                        string key = string.Format("{0} | {1} | mags={2} | cap{3}", entry.Type, kv.Key, kv.Value, cap > 0 ? ">0" : "=" + cap);
                        if (!ammo.ContainsKey(key)) { ammo[key] = new List<string>(); counts[key] = 0; } counts[key]++;
                        if (ammo[key].Count < 6) ammo[key].Add(entry.Name + (cap > 0 ? "(" + cap + ")" : ""));
                        else if (ammo[key].Count == 6) ammo[key].Add("...");
                        holder = null;
                    }
                    if (Regex.IsMatch(kv.Key, @"\.(UnlimitedAmmo|UnlimitedMags|HasUnlimitedAmmo|HasUnlimitedMags|UnlimitedAmmoForAI|ReloadWholeMags|ForceReloadWholeMags|IsOwnedByAI|AmmoPickupUnlimited|UnlimitedAmmoPickup)$")) {
                        string key = string.Format("{0} | {1} = {2}", entry.Type, kv.Key, V(kv.Value));
                        if (!ammo.ContainsKey(key)) { ammo[key] = new List<string>(); counts[key] = 0; } counts[key]++;
                        if (ammo[key].Count < 6) ammo[key].Add(entry.Name);
                        else if (ammo[key].Count == 6) ammo[key].Add("...");
                    }
                }
            }
        }
        Console.WriteLine("unreadable: {0}", failed);
        foreach (var kv in ammo.OrderBy(k => k.Key)) Console.WriteLine("{0}  x{1}: {2}", kv.Key, counts[kv.Key], string.Join(", ", kv.Value.ToArray()));
    }
}
}
