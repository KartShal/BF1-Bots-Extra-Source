using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using FrostySdk;
using System.Text.RegularExpressions;

internal sealed class Rule {
    public string Asset;
    public Regex Path;
    public string How;
    public double Number;
    public double Only = double.NaN;
    public bool OwnFirst = false;

    public void Write(BinaryWriter w) {
        w.Write(Asset);
        w.Write(Path.ToString());
        w.Write(How);
        w.Write(Number);
        w.Write(Only);
        w.Write(OwnFirst);
    }

    public static Rule Read(BinaryReader r) {
        return new Rule { Asset = r.ReadString(), Path = new Regex(r.ReadString()),
            How = r.ReadString(), Number = r.ReadDouble(), Only = r.ReadDouble(), OwnFirst = r.ReadBoolean() };
    }
}

// Keep one generation. Lines translate independently, but multiple lines may
// affect the same EBX. Always regroup in current order before reusing its bytes.
internal sealed class EditCache {
    readonly Dictionary<string, Rule[]> lines = new Dictionary<string, Rule[]>();
    readonly Dictionary<string, byte[]> patches = new Dictionary<string, byte[]>();
    readonly HashSet<string> usedLines = new HashSet<string>();
    readonly HashSet<string> usedPatches = new HashSet<string>();
    string path, stamp;
    int hits;
    byte[] header;
    string[] order;
    readonly List<string> blocks = new List<string>();
    readonly List<int> offsets = new List<int>();

    static byte[] Hash(byte[] data) {
        using (var hash = SHA256.Create()) return hash.ComputeHash(data);
    }

    public void Open(ref string[] args, string name) {
        int n = args.Length;
        if (n < 6 || args[n - 2] != "--cache") return;
        stamp = args[n - 1];
        Array.Resize(ref args, n - 2);
        path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".edits");
        if (!File.Exists(path)) return;
        try {
            using (var input = new BinaryReader(File.OpenRead(path))) {
                byte[] digest = input.ReadBytes(32);
                byte[] data = input.ReadBytes(checked((int)input.BaseStream.Length));
                if (!digest.SequenceEqual(Hash(data))) return;
                using (var r = new BinaryReader(new MemoryStream(data))) {
                    if (r.ReadString() != stamp) return;
                    int count = r.ReadInt32();
                    for (int i = 0; i < count; i++) {
                        string line = r.ReadString();
                        lines.Add(line, Enumerable.Range(0, r.ReadInt32()).Select(x => Rule.Read(r)).ToArray());
                    }
                    count = r.ReadInt32();
                    for (int i = 0; i < count; i++) patches.Add(r.ReadString(), r.ReadBytes(r.ReadInt32()));
                    header = r.ReadBytes(r.ReadInt32());
                    order = new string[r.ReadInt32()];
                    for (int i = 0; i < order.Length; i++) {
                        order[i] = r.ReadString();
                        blocks.Add(r.ReadString());
                        offsets.Add(r.ReadInt32());
                    }
                }
            }
        } catch (Exception e) {
            lines.Clear();
            patches.Clear();
            header = null;
            Console.WriteLine("Ignoring edit cache: " + e.Message);
        }
    }

    public bool Restore(string line, List<Rule> rules) {
        if (path == null) return false;
        usedLines.Add(line);
        Rule[] found;
        if (!lines.TryGetValue(line, out found)) return false;
        rules.AddRange(found);
        return true;
    }

    public void Remember(string line, List<Rule> rules, int start) {
        if (path != null) lines[line] = rules.Skip(start).ToArray();
    }

    public string Key(IEnumerable<Rule> rules) {
        if (path == null) return null;
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream)) {
            foreach (Rule rule in rules) rule.Write(w);
            return Convert.ToBase64String(Hash(stream.ToArray()));
        }
    }

    public bool Get(string key, out byte[] bytes) {
        bytes = null;
        if (key == null || !patches.TryGetValue(key, out bytes)) return false;
        usedPatches.Add(key);
        hits++;
        return true;
    }

    public void Put(string key, byte[] bytes) {
        if (key == null) return;
        patches[key] = bytes;
        usedPatches.Add(key);
    }

    // These mods only replace existing EBX entries. Frosty's metadata stays
    // constant for the same ordered entries. Capture actual block order during
    // Replace, which may differ from the order of the settings.
    public void Begin(byte[] template, IEnumerable<string> names) {
        header = template;
        order = names.ToArray();
        blocks.Clear();
        offsets.Clear();
    }

    public void Block(string name, int offset) {
        blocks.Add(name);
        offsets.Add(offset);
    }

    public bool Pack(string output, IEnumerable<string> names, Dictionary<string, byte[]> files) {
        if (header == null || !order.SequenceEqual(names) || blocks.Count != files.Count) return false;
        var blobs = new List<byte[]>();
        for (int i = 0; i < blocks.Count; i++) {
            byte[] plain = files[blocks[i]];
            byte[] blob = Utils.CompressFile(plain);
            Utils.GenerateSha1(blob).ToByteArray().CopyTo(header, offsets[i]);
            BitConverter.GetBytes((long)plain.Length).CopyTo(header, offsets[i] + 20);
            blobs.Add(blob);
        }
        using (var w = new BinaryWriter(File.Create(output))) {
            w.Write(header);
            long offset = 0;
            foreach (byte[] blob in blobs) {
                w.Write(offset);
                w.Write((long)blob.Length);
                offset += blob.Length;
            }
            foreach (byte[] blob in blobs) w.Write(blob);
        }
        Console.WriteLine("edit cache: reused mod header");
        return true;
    }

    public void Save() {
        if (path == null) return;
        Console.WriteLine("edit cache: {0} reused, {1} rebuilt", hits, usedPatches.Count - hits);
        try {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream)) {
                w.Write(stamp);
                w.Write(usedLines.Count);
                foreach (string line in usedLines) {
                    Rule[] group = lines[line];
                    w.Write(line);
                    w.Write(group.Length);
                    foreach (Rule rule in group) rule.Write(w);
                }
                w.Write(usedPatches.Count);
                foreach (string key in usedPatches) {
                    w.Write(key);
                    w.Write(patches[key].Length);
                    w.Write(patches[key]);
                }
                w.Write(header.Length);
                w.Write(header);
                w.Write(order.Length);
                for (int i = 0; i < order.Length; i++) {
                    w.Write(order[i]);
                    w.Write(blocks[i]);
                    w.Write(offsets[i]);
                }
                byte[] data = stream.ToArray();
                using (var output = new BinaryWriter(File.Create(path))) {
                    output.Write(Hash(data));
                    output.Write(data);
                }
            }
        } catch (Exception e) { Console.WriteLine("Cannot save edit cache: " + e.Message); }
    }
}
