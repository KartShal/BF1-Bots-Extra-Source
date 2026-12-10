// Trial mod: in Conquest both teams get their behemoth at the start of the match.
// Usage: ExportBehemoth.exe <frostyEditorDir> <gameDir> <outputDir>
// The Conquest rules send "Spawn" to one team's behemoth, late in the match, from one of two gates. Here:
//  - team 1's spawn starts at the match-start signal (the one that already opens the rules' own timer);
//  - team 2's spawn starts when team 1's behemoth has appeared. Not both at once: the spawners read the team
//    from the last message, so only the last team got a behemoth.
//  - a spawn message no longer removes a behemoth that is already on the map (it never could in the game,
//    which spawns only one; now the second team's message would remove the first team's).
//  - the armored trains' spawners allow two trains on the map instead of one (TotalCountSimultaneouslyOfType 1 -> 2),
//    so the second team's spot can fill too.
// Only these three connections and the six train limits change, in the ORIGINAL bytes.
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
    const string Request = "Gameplay/GameModes/BehemothSpawn";
    const int Appeared = -1961960385, OnTrue = -1433512622, Remove = -869833435;
    static readonly string[] Trains = { "Desert", "Amiens", "Forest", "Suez", "Giant", "Giant_Snow" };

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

    // Gives one connection the source (object and event) of connection 'from'; nothing else changes.
    static void Rewire(Change file, int link, int from, int sourceEvent) {
        List<Link> before = Links(file.Original), current = Links(file.Patched);
        int at = EventOffset(file.Original, before, link), fromAt = EventOffset(file.Original, before, from);
        // The source pointer sits a fixed distance in front of the event; find that distance.
        for (int back = 4; back <= 32; back += 4)
            foreach (int width in new[] { 4, 8 }) {
                if (width > back) continue;
                byte[] test = (byte[])file.Patched.Clone();
                Array.Copy(file.Original, fromAt - back, test, at - back, width);
                BitConverter.GetBytes(sourceEvent).CopyTo(test, at);
                List<Link> now;
                try { now = Links(test); } catch (Exception) { continue; }
                Link l = now[link], o = before[link];
                if (l.Source != before[from].Source || l.SourceEvent != sourceEvent || l.Target != o.Target
                    || l.TargetEvent != o.TargetEvent || l.Type != o.Type) continue;
                if (Changed(current, now).Any(i => i != link)) continue;
                file.Patched = test;
                return;
            }
        throw new InvalidDataException("could not rewire " + before[link]);
    }

    static void Check(Change file, params int[] links) {
        List<Link> before = Links(file.Original), after = Links(file.Patched);
        Need(Changed(before, after).OrderBy(i => i).SequenceEqual(links.OrderBy(i => i)), file.Entry.Name + ": wrong connections changed");
        int differs = Enumerable.Range(0, file.Original.Length).Count(i => file.Original[i] != file.Patched[i]);
        Need(file.Original.Length == file.Patched.Length && differs <= 12 * links.Length, file.Entry.Name + ": too many bytes changed");
        Console.WriteLine(file.Entry.Name);
        foreach (int link in links) Console.WriteLine("  {0}\r\n    now {1}", before[link], after[link]);
    }

    // The limits of the one vehicle spot of a spawner file: map-wide, per spot, per team 1, per team 2.
    static string Limits(EbxAsset asset) {
        List<object> spots = asset.Objects.Where(o => o.GetType().Name == "VehicleSpawnReferenceObjectData").ToList();
        Need(spots.Count == 1, "expected one vehicle spot, got " + spots.Count);
        object s = spots[0];
        return Get(s, "TotalCountSimultaneouslyOfType") + "/" + Get(s, "MaxCountSimultaneously") + "/"
            + Get(s, "TotalCountSimultaneouslyOfTypeTeam1") + "/" + Get(s, "TotalCountSimultaneouslyOfTypeTeam2");
    }

    // Two trains of this kind on the map instead of one: the stored 1 of TotalCountSimultaneouslyOfType becomes 2.
    static Change PatchTrainLimit(string name) {
        Change file = Open(name);
        Need(Limits(Parse(file.Original)) == "1/1/-1/-1", name + ": unexpected limits " + Limits(Parse(file.Original)));
        var hits = new List<int>();
        for (int p = 0; p + 4 <= file.Original.Length; p += 4) {
            // Only where the spot's fields lie in a row: MaxCountSimultaneously=1, this field=1, Team1=-1, Team2=-1.
            // Trying other places can wreck the type tables in front, and the reader then overflows the stack.
            if (p < 4 || p + 12 > file.Original.Length || BitConverter.ToInt32(file.Original, p - 4) != 1 || BitConverter.ToInt32(file.Original, p) != 1
                || BitConverter.ToInt32(file.Original, p + 4) != -1 || BitConverter.ToInt32(file.Original, p + 8) != -1) continue;
            byte[] test = (byte[])file.Original.Clone();
            BitConverter.GetBytes(2).CopyTo(test, p);
            string now;
            try { now = Limits(Parse(test)); } catch (Exception) { continue; }
            if (now == "2/1/-1/-1") hits.Add(p);
        }
        Need(hits.Count == 1, name + ": the limit is stored at " + hits.Count + " places");
        BitConverter.GetBytes(2).CopyTo(file.Patched, hits[0]);
        Need(Changed(Links(file.Original), Links(file.Patched)).Count == 0, name + ": connections changed");
        int differs = Enumerable.Range(0, file.Original.Length).Count(i => file.Original[i] != file.Patched[i]);
        Need(file.Original.Length == file.Patched.Length && differs == 1, name + ": " + differs + " bytes changed");
        Console.WriteLine("{0}\r\n  TotalCountSimultaneouslyOfType 1 -> 2", name);
        return file;
    }

    // Which team a behemoth block of the rules belongs to: the interface value that feeds its Team.
    static string TeamOf(EbxAsset asset, object block) {
        const int Team = 2089309528;
        object link = ((IEnumerable)Get(asset.RootObject, "PropertyConnections")).Cast<object>().Single(c =>
            Object.ReferenceEquals(((PointerRef)Get(c, "Target")).Internal, block) && (int)Get(c, "TargetFieldId") == Team);
        object face = ((PointerRef)Get(link, "Source")).Internal;
        return Get(((IEnumerable)Get(face, "Fields")).Cast<object>().Single(f => (int)Get(f, "Id") == (int)Get(link, "SourceFieldId")), "Value").ToString();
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
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, "BF1-Behemoth-Start.fbmod");

        Change rules = Open(Rules);
        EbxAsset asset = Parse(rules.Original);
        List<object> objects = asset.Objects.ToList();
        Func<List<object>, int, string> kind = (list, i) => i < 0 ? "?" : list[i].GetType().Name;
        Func<int, bool> behemoth = i => kind(objects, i) == "LogicPrefabReferenceObjectData" &&
            ((PointerRef)Get(objects[i], "Blueprint")).Type == PointerRefType.External &&
            am.GetEbxEntry(((PointerRef)Get(objects[i], "Blueprint")).External.FileGuid).Name == "Gameplay/GameModes/Behemoth";

        List<Link> before = Links(rules.Original);
        List<int> spawns = Enumerable.Range(0, before.Count).Where(i => before[i].TargetEvent == Spawn && behemoth(before[i].Target)
            && before[i].SourceEvent == GateOut && kind(objects, before[i].Source) == "EventGateEntityData").ToList();
        Need(spawns.Count == 2, "expected one spawn connection for each team, got " + spawns.Count);
        int first = spawns.Single(i => TeamOf(asset, objects[before[i].Target]).EndsWith("Team1"));
        int second = spawns.Single(i => TeamOf(asset, objects[before[i].Target]).EndsWith("Team2"));
        List<int> starts = Enumerable.Range(0, before.Count).Where(i => before[i].SourceEvent == MatchStart
            && kind(objects, before[i].Source) == "SchematicChannelEntityData" && kind(objects, before[i].Target) == "EventGateEntityData").ToList();
        Need(starts.Count > 0 && starts.Select(i => before[i].Source).Distinct().Count() == 1, "expected one match-start signal");
        // Any connection that carries "my behemoth has appeared" out of team 1's block.
        int appeared = Enumerable.Range(0, before.Count).First(i => before[i].Source == before[first].Target && before[i].SourceEvent == Appeared);

        Rewire(rules, first, starts[0], MatchStart);
        Rewire(rules, second, appeared, Appeared);
        Check(rules, first, second);

        Change request = Open(Request);
        List<object> parts = Parse(request.Original).Objects.ToList();
        List<Link> asks = Links(request.Original);
        int remove = Enumerable.Range(0, asks.Count).Single(i => asks[i].SourceEvent == OnTrue && asks[i].TargetEvent == Remove
            && kind(parts, asks[i].Source) == "CompareBoolEntityData" && kind(parts, asks[i].Target) == "InterfaceDescriptorData");
        // An event that nothing fires: the connection stays, but never runs.
        byte[] dead = (byte[])request.Original.Clone();
        BitConverter.GetBytes(OnTrue ^ 0x55555555).CopyTo(dead, EventOffset(request.Original, asks, remove));
        request.Patched = dead;
        Check(request, remove);

        var changes = new List<Change> { rules, request };
        foreach (string map in Trains) changes.Add(PatchTrainLimit("Gameplay/VehicleSpawnerPrefabs/SpawnerPrefab_ArmoredTrain_" + map));
        foreach (Change c in changes) am.ModifyEbx(c.Entry.Name, Parse(c.Patched));
        ModSettings settings = new ModSettings { Title = "BF1 Behemoth From Start", Author = "local", Category = "Gameplay",
            Version = "0.3", Description = "Conquest: both teams get their behemoth at the start of the match; two armored trains allowed on the map. Trial." };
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
