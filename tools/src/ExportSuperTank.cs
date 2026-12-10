// Trial mod: the French super tank (Char 2C) takes the place of the assault tank (Saint-Chamond) in the
// tank choice of the deploy screen, for every side.
// Usage: ExportSuperTank.exe <frostyEditorDir> <gameDir> <outputDir>
//  - the super tank gets the assault tank's loadout file, which carries the tank class the menu offers;
//  - its five weapon groups are switched on when their own unlocks are NOT equipped (that file does not
//    hold them, so they would stay off);
//  - the tank spawn points and both vehicle lists load the super tank's bundle where they loaded the Saint-Chamond's.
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
    const string Tank = "Xpack1/Gameplay/Vehicles/FRA_Char_2c/FRA_Char-2C";
    const string Replaced = "Xpack1/Gameplay/Vehicles/FRA_Saint-Chamond/FRA_Saint-Chamond";
    const string TankBundle = "XPack1/Gameplay/BlueprintBundles/Vehicle_SuperHeavyTank_Char2c";
    const string ReplacedBundle = "XPack1/Gameplay/BlueprintBundles/Vehicle_AssaultTank_FRA_StChamond";
    static readonly string[] Lists = { "Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_Tanker", "Gameplay/BlueprintBundles/Vehicles_Tank_Class",
        "Gameplay/BlueprintBundles/Vehicles_Spawnable_All" };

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

    static PointerRef Customization(string vehicle) {
        EbxAssetEntry entry = App.AssetManager.GetEbxEntry(vehicle);
        Need(entry != null, "not found: " + vehicle);
        foreach (object o in App.AssetManager.GetEbx(entry).Objects) {
            PropertyInfo hud = o.GetType().GetProperty("HudData");
            if (hud == null) continue;
            object data = hud.GetValue(o, null);
            PropertyInfo p = data == null ? null : data.GetType().GetProperty("Customization");
            if (p == null) continue;
            PointerRef r = (PointerRef)p.GetValue(data, null);
            if (r.Type == PointerRefType.External) return r;
        }
        throw new InvalidDataException("no loadout file in " + vehicle);
    }

    static Change PatchTank() {
        Change file = Open(Tank);
        PointerRef own = Customization(Tank), other = Customization(Replaced);
        byte[] from = own.External.FileGuid.ToByteArray().Concat(own.External.ClassGuid.ToByteArray()).ToArray();
        byte[] to = other.External.FileGuid.ToByteArray().Concat(other.External.ClassGuid.ToByteArray()).ToArray();
        List<int> imports = Find(file.Original, from);
        Need(imports.Count == 1, "loadout reference stored " + imports.Count + " times");
        to.CopyTo(file.Patched, imports[0]);
        List<string> was = Flat(file.Original), now = Flat(file.Patched);
        Need(Differences(was, Flat(file.Original)).Count == 0, "the same file does not read the same twice");
        List<string> moved = Differences(was, now);
        string target = other.External.FileGuid + "/" + other.External.ClassGuid;
        Need(moved.Count > 0 && moved.All(l => l.EndsWith("=" + target)), "the loadout reference did not move cleanly: target " + target +
            ", " + moved.Count + " differences: " + string.Join(" | ", moved.Take(6).ToArray()));

        List<object> objects = Parse(file.Original).Objects.ToList();
        var parts = objects.Select((o, i) => new { Object = o, Index = i })
            .Where(x => x.Object.GetType().Name == "BFUnlockComponentData").ToList();
        Need(parts.Count == 5, "expected five weapon groups, got " + parts.Count);
        foreach (var part in parts) {
            Need(!(bool)Get(part.Object, "InvertUnlockTest"), "weapon group already inverted");
            string wanted = part.Index + " BFUnlockComponentData.InvertUnlockTest=True";
            List<int> ids = Find(file.Original, ((Guid)Get(part.Object, "UnlockAssetGuid")).ToByteArray());
            Need(ids.Count == 1, "weapon group id stored " + ids.Count + " times");
            List<string> current = Flat(file.Patched);
            bool done = false;
            for (int p = Math.Max(0, ids[0] - 32); p < ids[0] + 48 && p < file.Patched.Length && !done; p++) {
                if (p >= ids[0] && p < ids[0] + 16 || file.Patched[p] != 0) continue;
                byte[] test = (byte[])file.Patched.Clone();
                test[p] = 1;
                List<string> changed;
                try { changed = Differences(current, Flat(test)); } catch (Exception) { continue; }
                if (changed.Count == 1 && changed[0] == wanted) { file.Patched = test; done = true; }
            }
            Need(done, "could not find the switch of weapon group " + part.Index);
        }
        List<string> all = Differences(was, Flat(file.Patched));
        Need(all.Count == moved.Count + 5, "unexpected changes in the tank file");
        Console.WriteLine("{0}\r\n  loadout file replaced in {1} places, 5 weapon groups switched on", Tank, moved.Count);
        return file;
    }

    static Change PatchList(string name) {
        Change file = Open(name);
        byte[] old = Encoding.ASCII.GetBytes(ReplacedBundle + "\0"), now = Encoding.ASCII.GetBytes(TankBundle);
        Need(now.Length < old.Length, "the new bundle name does not fit");
        List<int> at = Find(file.Original, old);
        Need(at.Count == 1, name + ": bundle name stored " + at.Count + " times");
        Array.Clear(file.Patched, at[0], old.Length);
        now.CopyTo(file.Patched, at[0]);
        List<string> changed = Differences(Flat(file.Original), Flat(file.Patched));
        Need(changed.Count > 0 && changed.All(l => l.EndsWith("=" + TankBundle)), name + ": wrong change");
        Console.WriteLine("{0}\r\n  loads the super tank bundle ({1} value)", name, changed.Count);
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
        var changes = new List<Change> { PatchTank() };
        changes.AddRange(Lists.Select(PatchList));

        foreach (Change c in changes) am.ModifyEbx(c.Entry.Name, Parse(c.Patched));
        ModSettings settings = new ModSettings { Title = "BF1 Super Tank", Author = "local", Category = "Gameplay",
            Version = "0.2", Description = "The Char 2C replaces the Saint-Chamond in the tank choice. Trial." };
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
