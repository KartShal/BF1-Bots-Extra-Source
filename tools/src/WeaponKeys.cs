// Read-only: animation keys (WeaponStates.Weapon / Weapon3p) of every weapon blueprint of the game, and which files use the chosen unlocks.
// Usage: WeaponKeys.exe <frostyEditorDir> <gameDir> <unlockNameRegex>      lines: KEY <blueprint> <1p key> <3p key> | USE <unlock> <type> <file>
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

namespace ModDump {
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
    static Dictionary<Guid, string> modNames = new Dictionary<Guid, string>();
    static List<object> all = new List<object>();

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

    static string Short(object o) {
        int position = all.FindIndex(x => Object.ReferenceEquals(x, o));
        if (position >= 0) return o.GetType().Name + "@" + position;
        return o.GetType().Name;
    }

    static string Value(object v, int depth) {
        if (v == null) return "null";
        if (v is PointerRef) {
            PointerRef p = (PointerRef)v;
            if (p.Type == PointerRefType.Null) return null;
            if (p.Type == PointerRefType.Internal) return "->" + Short(p.Internal);
            string name;
            EbxAssetEntry e = App.AssetManager.GetEbxEntry(p.External.FileGuid);
            if (e != null) name = e.Name; else if (!modNames.TryGetValue(p.External.FileGuid, out name)) name = p.External.FileGuid.ToString();
            return "=>" + name + "#" + p.External.ClassGuid.ToString().Substring(0, 8);
        }
        Type t = v.GetType();
        if (t.IsPrimitive || t.IsEnum || v is decimal) return Convert.ToString(v, CultureInfo.InvariantCulture);
        if (v is string || t.Name == "CString" || t.Name == "Guid") return v.ToString();
        if (t.Name == "ResourceRef" || t.Name == "FileRef" || t.Name == "TypeRef") return t.Name + ":" + v;
        if (v is IList) {
            IList list = (IList)v;
            if (list.Count == 0) return null;
            if (depth > 4) return "[" + list.Count + "]";
            return "[" + string.Join(" | ", list.Cast<object>().Take(40).Select(x => Value(x, depth + 1) ?? "-").ToArray()) + (list.Count > 40 ? " …" + list.Count : "") + "]";
        }
        if (depth > 4) return t.Name;
        return "{" + string.Join(" ", t.GetProperties().Where(p => !p.Name.StartsWith("__") && p.Name != "Flags" && p.GetIndexParameters().Length == 0)
            .Select(p => new { p.Name, Text = Value(p.GetValue(v, null), depth + 1) }).Where(p => p.Text != null).Select(p => p.Name + "=" + p.Text).ToArray()) + "}";
    }


    internal static void Run(string[] args) {
        Load(args[1]);
        Regex want = new Regex(args[2], RegexOptions.IgnoreCase);
        var targets = new Dictionary<Guid, string>();
        foreach (EbxAssetEntry e in App.AssetManager.EnumerateEbx("SoldierWeaponUnlockAsset")) if (want.IsMatch(e.Name)) targets[e.Guid] = e.Name;
        foreach (EbxAssetEntry e in App.AssetManager.EnumerateEbx("SoldierWeaponBlueprint")) {
            string line = e.Name;
            try {
                EbxAsset asset = App.AssetManager.GetEbx(e);
                foreach (dynamic o in asset.Objects) if (((object)o).GetType().Name == "SoldierWeaponData") foreach (dynamic st in o.WeaponStates) line += "\t" + Value((object)st.Weapon, 0) + "\t" + Value((object)st.Weapon3p, 0);
            } catch (Exception x) { line += "\terror " + x.Message; }
            Console.WriteLine("KEY\t" + line);
        }
        foreach (EbxAssetEntry e in App.AssetManager.EnumerateEbx()) foreach (Guid d in e.EnumerateDependencies()) if (targets.ContainsKey(d)) Console.WriteLine("USE\t" + targets[d] + "\t" + e.Type + "\t" + e.Name);
    }
}
}
