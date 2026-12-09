// Changes the Team Deathmatch score limit (a constant 100 in the mode's formula) inside the ORIGINAL bytes.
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

namespace ExportScore {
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

    static object Get(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(o, null);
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


    // The limit is "constant x multiplier"; the constant is a float stored as the raw bits of an instruction parameter.
    // Returns every number-like constant of every formula in the file: "object.instruction" -> bits.
    static Dictionary<string, int> Constants(EbxAsset asset) {
        var found = new Dictionary<string, int>();
        int index = 0;
        foreach (object o in asset.Objects) {
            int at = index++;
            object assembly = Get(o, "Assembly");
            IList instructions = assembly == null ? null : Get(assembly, "Instructions") as IList;
            if (instructions == null) continue;
            for (int i = 0; i < instructions.Count; i++)
                if (Convert.ToString(Get(instructions[i], "Code")).EndsWith("ConstF"))
                    found[at + "." + i] = Convert.ToInt32(Get(instructions[i], "Param1"));
        }
        return found;
    }

    // Usage: ExportScore.exe <frostyEditorDir> <gameDir> <out.fbmod> <points>
    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.GetFullPath(args[2]);
        int points = int.Parse(args[3]);
        Need(points >= 10 && points <= 5000, "points must be between 10 and 5000");
        EbxAssetEntry entry = am.GetEbxEntry("Gameplay/GameModes/TeamDeathMatch/TeamDeathMatch");
        Need(entry != null, "no Team Deathmatch file");
        byte[] original;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        IList a, b;
        Dictionary<string, int> before = Constants(Parse(original, out a, out b));
        int hundred = BitConverter.ToInt32(BitConverter.GetBytes(100f), 0);
        var targets = before.Where(x => x.Value == hundred).Select(x => x.Key).ToList();
        Need(targets.Count == 1, "expected one constant 100, found " + targets.Count);

        const int Marker = 123456789;
        var places = new List<int>();
        for (int at = BitConverter.ToInt32(original, 4); at + 4 <= original.Length; at += 4) {
            if (BitConverter.ToInt32(original, at) != hundred) continue;
            byte[] test = (byte[])original.Clone();
            BitConverter.GetBytes(Marker).CopyTo(test, at);
            try { if (Constants(Parse(test, out a, out b))[targets[0]] == Marker) places.Add(at); }
            catch (Exception) { continue; }
        }
        Need(places.Count == 1, "the constant was found at " + places.Count + " places");

        byte[] patched = (byte[])original.Clone();
        BitConverter.GetBytes((float)points).CopyTo(patched, places[0]);
        EbxAsset result = Parse(patched, out a, out b);
        Dictionary<string, int> after = Constants(result);
        foreach (var pair in before) {
            int expected = pair.Key == targets[0] ? BitConverter.ToInt32(BitConverter.GetBytes((float)points), 0) : pair.Value;
            Need(after[pair.Key] == expected, "wrong constant " + pair.Key);
        }
        Console.WriteLine("{0}: formula {1}, constant 100 -> {2}", entry.Name.Split('/').Last(), targets[0], points);

        var files = new List<Weapon> { new Weapon { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid } };
        am.ModifyEbx(entry.Name, result);
        ModSettings settings = new ModSettings { Title = "BF1 TDM " + points + " points", Author = "local", Category = "Gameplay", Version = "1.0",
            Description = "Team Deathmatch is played to " + points + " points." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, files);

        FrostyMod mod = new FrostyMod(path);
        var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(stored.Count == 1, "mod holds unexpected resources: " + stored.Count);
        byte[] blob = mod.GetResourceData(stored[0]);
        using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(patched), "stored bytes differ");
        Need(stored[0].Sha1 == Utils.GenerateSha1(blob) && stored[0].Size == patched.Length, "resource record is wrong");
        Console.WriteLine("verified {0}: {1} bytes", Path.GetFileName(path), new FileInfo(path).Length);
    }
}
}
