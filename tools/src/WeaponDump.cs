// Changes chosen float values of any EBX files inside their ORIGINAL bytes and writes one .fbmod.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace WeaponDump {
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

internal sealed class Weapon {
    public EbxAssetEntry Entry;
    public byte[] Patched;
    public EbxAsset Asset;
    public Guid File;
}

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

    static EbxAsset Parse(byte[] data, out IList classes, out IList fields) {
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            EbxAsset asset = reader.ReadAsset<EbxAsset>();
            classes = (IList)typeof(EbxReader).GetField("classTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            fields = (IList)typeof(EbxReader).GetField("fieldTypes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(reader);
            return asset;
        }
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
    static void Replace(string path, List<Weapon> weapons) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == weapons.Count, "mod data table holds " + count + " entries");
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
            IList a, b;
            Guid file = Parse(plain, out a, out b).FileGuid;
            Weapon weapon = weapons.Single(w => w.File == file);

            byte[] blob = Utils.CompressFile(weapon.Patched);
            int at = IndexOf(header, Utils.GenerateSha1(old).ToByteArray(), header.Length);
            Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + weapon.Entry.Name);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
            BitConverter.GetBytes((long)weapon.Patched.Length).CopyTo(header, at + 20);
            blobs.Add(blob);
        }
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) { w.Write(offset); w.Write((long)blob.Length); offset += blob.Length; }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
    }


    // Every float of a file by its path, e.g. "GunSwayData#1.Stand.Zoom.BaseValue.MinAngle". Links are not followed.
    static Dictionary<string, float> Floats(EbxAsset asset) {
        var found = new Dictionary<string, float>();
        int index = 0;
        foreach (object o in asset.Objects) Walk(o, o.GetType().Name + "#" + index++, found, 0);
        return found;
    }

    static void Walk(object o, string path, Dictionary<string, float> found, int depth) {
        if (o == null || depth > 12) return;
        if (o is float) { found[path] = (float)o; return; }
        Type t = o.GetType();
        if (t.IsPrimitive || t.IsEnum || o is string || o is PointerRef || o is Guid || t.Name == "CString" || t.Name == "ResourceRef") return;
        IList list = o as IList;
        if (list != null) {
            for (int i = 0; i < list.Count; i++) Walk(list[i], path + "[" + i + "]", found, depth + 1);
            return;
        }
        foreach (PropertyInfo p in t.GetProperties()) {
            if (p.Name.StartsWith("__") || p.GetIndexParameters().Length > 0) continue;
            Walk(p.GetValue(o, null), path + "." + p.Name, found, depth + 1);
        }
    }

    // Writes a marker at every aligned place and notes which single value answered: path -> byte offset.
    static Dictionary<string, int> Offsets(byte[] original, Dictionary<string, float> values, HashSet<string> wanted) {
        const float Marker = 123456.75f;
        var found = new Dictionary<string, int>();
        for (int at = BitConverter.ToInt32(original, 4); at + 4 <= original.Length && found.Count < wanted.Count; at += 4) {
            byte[] test = (byte[])original.Clone();
            BitConverter.GetBytes(Marker).CopyTo(test, at);
            List<string> hits;
            try {
                IList a, b;
                hits = Floats(Parse(test, out a, out b)).Where(x => x.Value == Marker).Select(x => x.Key).ToList();
            }
            catch (Exception) { continue; }
            if (hits.Count != 1 || !wanted.Contains(hits[0])) continue;
            Need(!found.ContainsKey(hits[0]), "one value answers to two places: " + hits[0]);
            found[hits[0]] = at;
        }
        return found;
    }

    sealed class Rule { public string Asset; public Regex Path; public string How; public float Number; }

    // Read-only. Usage: WeaponDump.exe <frostyEditorDir> <gameDir> list <nameRegex>
    //                  WeaponDump.exe <frostyEditorDir> <gameDir> dump <asset> <pathRegex>
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        if (args[2] == "list") {
            var rx = new Regex(args[3], RegexOptions.IgnoreCase);
            foreach (var e in am.EnumerateEbx().Where(e => rx.IsMatch(e.Name)).OrderBy(e => e.Name)) Console.WriteLine(e.Name + "\t" + e.Type);
            return;
        }
        if (args[2] == "catalog") { Catalog(am, args[3]); return; }
        EbxAssetEntry entry = am.GetEbxEntry(args[3]);
        Need(entry != null, "no such file");
        EbxAsset asset = am.GetEbx(entry);
        var rx2 = new Regex(args.Length > 4 ? args[4] : ".");
        int index = 0;
        objs = asset.Objects.ToList();
        foreach (object o in objs) Dump(o, o.GetType().Name + "#" + index++, rx2, 0);
    }

    static List<object> objs = new List<object>();
    static List<KeyValuePair<string, string>> sink;
    static void Print(string path, string value) {
        if (sink != null) sink.Add(new KeyValuePair<string, string>(path, value)); else Console.WriteLine(path + " = " + value);
    }

    static string Mode(IEnumerable<string> values) {
        var list = values.Where(v => v != null).ToList();
        if (list.Count == 0) return "";
        return list.GroupBy(v => v).OrderByDescending(g => g.Count()).ThenByDescending(g => double.Parse(g.Key, CultureInfo.InvariantCulture)).First().Key;
    }

    // catalog <list.txt>: lines "class<TAB>name<TAB>asset" -> the same plus magazine, rate of fire, pellets, overheat, reload, sway files.
    static void Catalog(AssetManager am, string listFile) {
        foreach (string line in File.ReadAllLines(listFile, Encoding.UTF8).Where(l => l.Trim().Length > 0)) {
            string[] p = line.Split('	');
            EbxAssetEntry entry = am.GetEbxEntry(p[2]);
            if (entry == null) { Console.WriteLine(line + "	MISSING"); continue; }
            EbxAsset asset = am.GetEbx(entry);
            sink = new List<KeyValuePair<string, string>>();
            objs = asset.Objects.ToList();
            int index = 0;
            foreach (object o in objs) Dump(o, o.GetType().Name + "#" + index++, new Regex("."), 0);
            Func<string, IEnumerable<string>> pick = rx => sink.Where(x => Regex.IsMatch(x.Key, rx)).Select(x => x.Value);
            string mag = Mode(pick(@"^FiringFunctionData#\d+\.Ammo\.MagazineCapacity$").Where(v => v != "-1" && v != "0"));
            string rof = Mode(pick(@"^FiringFunctionData#\d+\.FireLogic\.RateOfFire$"));
            string pellets = pick(@"\.Shot\.NumberOfBulletsPerShell$").Select(v => int.Parse(v)).DefaultIfEmpty(1).Max().ToString();
            bool heat = pick(@"\.OverHeat\.HeatPerBullet$").Any(v => double.Parse(v, CultureInfo.InvariantCulture) > 0);
            string reload = Mode(pick(@"^FiringFunctionData#\d+\.FireLogic\.ReloadInfoArray\[0\]\.ReloadTime$"));
            string sway = string.Join(",", pick(@"\.WeaponSway$").Select(v => v.Replace("-> ", "")).Distinct().ToArray());
            string speed = Mode(pick(@"^FiringFunctionData#\d+\.Shot\.InitialSpeed\.z$"));
            Console.WriteLine(string.Join("	", new[] { p[0], p[1], p[2], mag, rof, pellets, heat ? "1" : "0", reload, sway, speed }));
            sink = null;
        }
    }
    static void Dump(object o, string path, Regex rx, int depth) {
        if (o == null || depth > 12) return;
        Type t = o.GetType();
        if (o is PointerRef) {
            PointerRef p = (PointerRef)o;
            if (p.Type == PointerRefType.External && rx.IsMatch(path)) {
                EbxAssetEntry e = App.AssetManager.GetEbxEntry(p.External.FileGuid);
                Print(path, "-> " + (e != null ? e.Name : p.External.FileGuid.ToString()));
            }
            else if (p.Type == PointerRefType.Internal && rx.IsMatch(path)) {
                int k = objs.IndexOf(p.Internal);
                Print(path, "#" + (k >= 0 ? p.Internal.GetType().Name + "#" + k : "?"));
            }
            return;
        }
        if (t.IsPrimitive || t.IsEnum || o is string || o is Guid || t.Name == "CString" || t.Name == "ResourceRef") {
            if (rx.IsMatch(path)) Print(path, Convert.ToString(o, CultureInfo.InvariantCulture));
            return;
        }
        IList list = o as IList;
        if (list != null) { for (int i = 0; i < list.Count; i++) Dump(list[i], path + "[" + i + "]", rx, depth + 1); return; }
        foreach (PropertyInfo p in t.GetProperties()) {
            if (p.Name.StartsWith("__") || p.GetIndexParameters().Length > 0) continue;
            Dump(p.GetValue(o, null), path + "." + p.Name, rx, depth + 1);
        }
    }
}
}
