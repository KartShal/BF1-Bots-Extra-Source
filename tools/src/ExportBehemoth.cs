// Trial mod: in Conquest both teams get their behemoth at the start of the match.
// Usage: ExportBehemoth.exe <frostyEditorDir> <gameDir> <outputDir>
// The Conquest rules send "Spawn" to one team's behemoth, late in the match, from one of two gates.
// Here the two connections that carry it start at the match-start signal instead (the one that already
// opens the rules' own timer). Only the source of those two connections changes in the ORIGINAL bytes.
// Game files are only read. The .fbmod is verified by reading it back.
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

namespace ExportBehemoth {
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
    const string Rules = "Gameplay/GameModes/Conquest/Conquest";
    const int Spawn = 230891742, GateOut = 193453899, MatchStart = -705175674;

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

    sealed class Link {
        public int Source, Target, SourceEvent, TargetEvent;
        public string Type;
        public override string ToString() { return Source + "." + SourceEvent + " -> " + Target + "." + TargetEvent + " " + Type; }
    }

    static List<Link> Links(byte[] data) {
        EbxAsset asset = Parse(data);
        List<object> objects = asset.Objects.ToList();
        Func<object, int> index = p => {
            PointerRef r = (PointerRef)p;
            return r.Type == PointerRefType.Internal ? objects.FindIndex(o => Object.ReferenceEquals(o, r.Internal)) : -1;
        };
        return ((IEnumerable)Get(asset.RootObject, "EventConnections")).Cast<object>().Select(c => new Link {
            Source = index(Get(c, "Source")), Target = index(Get(c, "Target")),
            SourceEvent = (int)Get(Get(c, "SourceEvent"), "Id"), TargetEvent = (int)Get(Get(c, "TargetEvent"), "Id"),
            Type = Get(c, "TargetType").ToString() }).ToList();
    }

    static List<int> Changed(List<Link> a, List<Link> b) {
        Need(a.Count == b.Count, "the number of connections changed");
        return Enumerable.Range(0, a.Count).Where(i => a[i].ToString() != b[i].ToString()).ToList();
    }

    // Where the SourceEvent of one connection is stored: found by changing candidates and reading back.
    static int EventOffset(byte[] original, List<Link> before, int link) {
        int value = before[link].SourceEvent;
        for (int p = 0; p + 4 <= original.Length; p += 4) {
            if (BitConverter.ToInt32(original, p) != value) continue;
            byte[] test = (byte[])original.Clone();
            BitConverter.GetBytes(value ^ 0x55555555).CopyTo(test, p);
            List<int> hit;
            try { hit = Changed(before, Links(test)); } catch (Exception) { continue; }
            if (hit.Count == 1 && hit[0] == link) return p;
        }
        throw new InvalidDataException("could not locate connection " + before[link]);
    }

    // Frosty's writer re-serialized the file. Put the patched original bytes in its place.
    static void Replace(string path, EbxAssetEntry entry, byte[] patched) {
        byte[] mod = File.ReadAllBytes(path);
        int table = (int)BitConverter.ToInt64(mod, 12), count = BitConverter.ToInt32(mod, 20);
        Need(count == 1, "mod data table holds " + count + " entries");
        int start = table + 16;
        byte[] header = new byte[table];
        Array.Copy(mod, header, table);
        int offset = (int)BitConverter.ToInt64(mod, table), size = (int)BitConverter.ToInt64(mod, table + 8);
        byte[] old = new byte[size];
        Array.Copy(mod, start + offset, old, 0, size);
        byte[] plain;
        using (CasReader cas = new CasReader(new MemoryStream(old))) plain = cas.Read();
        Need(Parse(plain).FileGuid == Parse(patched).FileGuid, "mod holds another file");

        byte[] blob = Utils.CompressFile(patched);
        byte[] sha = Utils.GenerateSha1(old).ToByteArray();
        int at = -1;
        for (int p = 0; p + sha.Length <= header.Length && at < 0; p++)
            if (header.Skip(p).Take(sha.Length).SequenceEqual(sha)) at = p;
        Need(at >= 0 && BitConverter.ToInt64(header, at + 20) == plain.Length, "resource record not found for " + entry.Name);
        Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, at);
        BitConverter.GetBytes((long)patched.Length).CopyTo(header, at + 20);
        using (BinaryWriter w = new BinaryWriter(File.Create(path))) {
            w.Write(header);
            w.Write(0L);
            w.Write((long)blob.Length);
            w.Write(blob);
        }
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Behemoth-Start.fbmod");
        EbxAssetEntry entry = am.GetEbxEntry(Rules);
        Need(entry != null, "not found: " + Rules);
        byte[] original;
        using (Stream s = am.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }

        List<object> objects = Parse(original).Objects.ToList();
        Func<int, string> kind = i => i < 0 ? "?" : objects[i].GetType().Name;
        Func<int, bool> behemoth = i => kind(i) == "LogicPrefabReferenceObjectData" &&
            ((PointerRef)Get(objects[i], "Blueprint")).Type == PointerRefType.External &&
            am.GetEbxEntry(((PointerRef)Get(objects[i], "Blueprint")).External.FileGuid).Name == "Gameplay/GameModes/Behemoth";

        List<Link> before = Links(original);
        List<int> spawns = Enumerable.Range(0, before.Count).Where(i => before[i].TargetEvent == Spawn && behemoth(before[i].Target)
            && before[i].SourceEvent == GateOut && kind(before[i].Source) == "EventGateEntityData").ToList();
        Need(spawns.Count == 2 && before[spawns[0]].Target != before[spawns[1]].Target, "expected one spawn connection for each team, got " + spawns.Count);
        List<int> starts = Enumerable.Range(0, before.Count).Where(i => before[i].SourceEvent == MatchStart
            && kind(before[i].Source) == "SchematicChannelEntityData" && kind(before[i].Target) == "EventGateEntityData").ToList();
        Need(starts.Count > 0 && starts.Select(i => before[i].Source).Distinct().Count() == 1,
            "expected one match-start signal, got " + starts.Count);
        int start = starts[0], startAt = EventOffset(original, before, start);

        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();
        foreach (int link in spawns) {
            int at = EventOffset(original, before, link);
            // The source pointer sits a fixed distance in front of the event; find that distance.
            byte[] done = null;
            for (int back = 4; back <= 32 && done == null; back += 4)
                foreach (int width in new[] { 4, 8 }) {
                    if (width > back) continue;
                    byte[] test = (byte[])patched.Clone();
                    Array.Copy(original, startAt - back, test, at - back, width);
                    BitConverter.GetBytes(MatchStart).CopyTo(test, at);
                    List<Link> now;
                    try { now = Links(test); } catch (Exception) { continue; }
                    Link l = now[link], o = before[link];
                    if (l.Source != before[start].Source || l.SourceEvent != MatchStart || l.Target != o.Target
                        || l.TargetEvent != o.TargetEvent || l.Type != o.Type) continue;
                    if (Changed(Links(patched), now).Any(i => i != link)) continue;
                    for (int b = 0; b < width; b++) written.Add(at - back + b);
                    for (int b = 0; b < 4; b++) written.Add(at + b);
                    done = test;
                    break;
                }
            Need(done != null, "could not rewire " + before[link]);
            patched = done;
        }

        List<Link> after = Links(patched);
        Need(Changed(before, after).OrderBy(i => i).SequenceEqual(spawns.OrderBy(i => i)), "wrong connections changed");
        Need(Enumerable.Range(0, original.Length).All(i => original[i] == patched[i] || written.Contains(i)), "unexpected byte change");
        foreach (int link in spawns) Console.WriteLine("  {0}\r\n    now {1}", before[link], after[link]);

        am.ModifyEbx(entry.Name, Parse(patched));
        ModSettings settings = new ModSettings { Title = "BF1 Behemoth From Start", Author = "local", Category = "Gameplay",
            Version = "0.1", Description = "Conquest: both teams get their behemoth at the start of the match. Trial." };
        new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
        Replace(path, entry, patched);

        FrostyMod mod = new FrostyMod(path);
        var files = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
        Need(files.Count == 1, "mod holds unexpected resources: " + files.Count);
        byte[] stored = mod.GetResourceData(files[0]);
        using (CasReader cas = new CasReader(new MemoryStream(stored)))
            Need(cas.Read().SequenceEqual(patched), "stored bytes differ");
        Need(files[0].Sha1 == Utils.GenerateSha1(stored) && files[0].Size == patched.Length, "resource record is wrong");
        Console.WriteLine("verified {0}: {1} bytes", Path.GetFileName(path), new FileInfo(path).Length);
    }
}
}
