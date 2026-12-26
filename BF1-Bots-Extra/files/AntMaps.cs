// Animations of ported weapons for every map, without whole copies of the maps' antstate files.
// Usage: AntMaps.exe <frostyEditorDir> <gameDir> <mode> ...
//   @pack  <full.fbmod> <out.anim>     one shared tail plus small corrections per map; checks itself ("verified N of N maps")
//   @test  <full.fbmod> <file.anim>    builds the base + delta records in memory, compares what Frosty reads from them with the mod
//   @apply <profileDir> <file.anim>    after Frosty: adds the records to a profile in ModData (new cas file, cas.cat, .sb)
//   @check <profileDir> <full.fbmod>   reads the maps back from the profile and compares them with the mod
//   @ready <file.anim>                 reads only the game folder: each map's game file is the one the .anim was made for and its records are there
// The game folder is only read. Files of a profile may be links to the game's own files, so an existing file is never
// opened for writing: the new one is written next to it and takes its place. Exit code 2: some maps were skipped.
// Formats: docs/PORTED-WEAPONS.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace AntMaps {
internal static class Program {
    static string frosty;

    [STAThread]
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Console.OutputEncoding = new UTF8Encoding(false);
        try { Tool.Run(args); return Tool.ExitCode; }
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

// Where a stored file lies: a cas file and a range inside it.
internal sealed class CasPlace { public string Cas; public long Offset; public int Size; }

// A patch-catalog link: Result = Base + Delta.
internal sealed class Link { public string Cat; public string Result; public string Base; public string Delta; }

// Src = -1 means literal bytes (taken from the insert part of the patch).
internal struct Seg { public int Dst; public int Src; public int Len; }

// Byte range of the mod file that differs from the segments; bytes are in FixBytes, in order.
internal struct Fix { public int Start; public int Len; }

internal sealed class MapPatch {
    public int Length;
    public List<Seg> Segs;
    public byte[] Insert;
    public List<Fix> Fixes;
    public byte[] FixBytes;
}

internal sealed class AnimMap {
    public string Name;
    public string GameSha1;
    public int GameLength;
    public int ModLength;
    public MapPatch Patch;
}

internal sealed class AnimFile {
    public byte[] Tail;
    public List<AnimMap> Maps = new List<AnimMap>();
}

internal static class Tool {
    const int TailLength = 14113160;
    const int MinOriginalSize = 10000000;

    static Dictionary<string, CasPlace> places = new Dictionary<string, CasPlace>();
    static Dictionary<string, Link> links = new Dictionary<string, Link>();

    static int exitCode;
    internal static int ExitCode { get { return exitCode; } }

    internal static void Run(string[] args) {
        if (args.Length == 4 && args[2] == "@ready") { Ready(args[1], args[3]); return; }
        if (args.Length < 5) throw new ArgumentException("usage: AntMaps.exe <run> <game> @pack <full.fbmod> <out.anim> | @test <full.fbmod> <file.anim> | @ready <file.anim>");
        if (args[2] == "@pack") { Pack(args[1], args[3], args[4]); return; }
        if (args[2] == "@test") { Test(args[1], args[3], args[4]); return; }
        if (args[2] == "@apply") { Apply(args[1], args[3], args[4]); return; }
        if (args[2] == "@check") { Check(args[1], args[3], args[4]); return; }
        throw new ArgumentException("unknown command " + args[2]);
    }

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
    }

    // The maps, and the main menu: new weapons need their animation keys there too.
    static bool IsMapName(string name) {
        if (name == "animations/antanimations/levels/frontend/frontend_win32_antstate") return true;
        return name.IndexOf("/levels/", StringComparison.Ordinal) >= 0
            && name.EndsWith("_win32_antstate", StringComparison.Ordinal)
            && name.IndexOf("mp_", StringComparison.Ordinal) >= 0;
    }

    static string BytesToHex(byte[] b) {
        return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
    }

    static byte[] HexToBytes(string hex) {
        byte[] b = new byte[hex.Length / 2];
        for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return b;
    }

    static string Hex(byte[] d, int pos, int len) {
        byte[] b = new byte[len];
        Array.Copy(d, pos, b, 0, len);
        return BytesToHex(b);
    }

    static string LatinHex(string s, int pos, int len) {
        byte[] b = new byte[len];
        for (int k = 0; k < len; k++) b[k] = (byte)s[pos + k];
        return BytesToHex(b);
    }

    static long LatinI64(string s, int pos) {
        long v = 0;
        for (int k = 0; k < 8; k++) v |= (long)(byte)s[pos + k] << (8 * k);
        return v;
    }

    // Avoid LINQ's per-byte enumerators on large map buffers in .NET Framework.
    internal static bool SameBytes(byte[] a, byte[] b) {
        if (a.Length != b.Length) return false;
        int i = 0;
        for (; i <= a.Length - 8; i += 8)
            if (BitConverter.ToInt64(a, i) != BitConverter.ToInt64(b, i)) return false;
        for (; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    static int IndexOfBytes(byte[] d, byte[] pattern) {
        for (int i = 0; i + pattern.Length <= d.Length; i++) {
            if (d[i] != pattern[0]) continue;
            int j = 1; while (j < pattern.Length && d[i + j] == pattern[j]) j++;
            if (j == pattern.Length) return i;
        }
        return -1;
    }

    // Reads every cas.cat under <root>: records (stored file -> place) and links (result -> base, delta).
    // Layout: "NyanNyanNyanNyan" (16), u32 n @+16, u32 k @+20; n records of 36 bytes, then k links of 60 bytes, ending at the file end.
    static void LoadCats(string root, Dictionary<string, CasPlace> files, Dictionary<string, Link> linkMap) {
        byte[] sig = Encoding.ASCII.GetBytes("NyanNyanNyanNyan");
        foreach (string cat in Directory.GetFiles(root, "cas.cat", SearchOption.AllDirectories)) {
            byte[] d = File.ReadAllBytes(cat);
            int sigAt = IndexOfBytes(d, sig);
            if (sigAt < 0) throw new InvalidDataException("no catalog signature: " + cat);
            int n = BitConverter.ToInt32(d, sigAt + 16);
            int k = BitConverter.ToInt32(d, sigAt + 20);
            int rec = d.Length - n * 36 - k * 60;
            if (rec != sigAt + 24) throw new InvalidDataException("unexpected catalog layout: " + cat);
            string dir = Path.GetDirectoryName(cat);
            for (int i = 0; i < n; i++, rec += 36) {
                string key = Hex(d, rec, 20);
                if (files.ContainsKey(key)) continue;
                uint casNo = BitConverter.ToUInt32(d, rec + 32);
                files[key] = new CasPlace {
                    Cas = Path.Combine(dir, "cas_" + casNo.ToString("00") + ".cas"),
                    Offset = BitConverter.ToUInt32(d, rec + 20),
                    Size = (int)BitConverter.ToUInt32(d, rec + 24)
                };
            }
            int lk = rec;
            for (int i = 0; i < k; i++, lk += 60) {
                string result = Hex(d, lk, 20);
                if (linkMap.ContainsKey(result)) continue;
                linkMap[result] = new Link { Cat = cat, Result = result, Base = Hex(d, lk + 20, 20), Delta = Hex(d, lk + 40, 20) };
            }
        }
    }

    // The stored bytes of one place, read only.
    // casFrom/casTo: when a cas file is missing under casFrom (the profile copy has no .cas), read the same file under casTo.
    static string casFrom, casTo;

    static byte[] ReadPlace(CasPlace p) {
        byte[] b = new byte[p.Size];
        string path = p.Cas;
        if (!File.Exists(path) && casFrom != null && path.StartsWith(casFrom, StringComparison.OrdinalIgnoreCase))
            path = casTo + path.Substring(casFrom.Length);
        using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            f.Seek(p.Offset, SeekOrigin.Begin);
            int got = 0;
            while (got < p.Size) {
                int r = f.Read(b, got, p.Size - got);
                if (r <= 0) throw new EndOfStreamException(p.Cas);
                got += r;
            }
        }
        return b;
    }

    // Game's own plain bytes of the file with this sha1 (base + delta, as the game reads them).
    static byte[] GamePlain(string sha1) {
        Link l;
        if (!links.TryGetValue(sha1, out l)) throw new InvalidDataException("no patch link for " + sha1);
        CasPlace b, d;
        if (!places.TryGetValue(l.Base, out b) || !places.TryGetValue(l.Delta, out d)) throw new InvalidDataException("base or delta missing for " + sha1);
        using (CasReader cas = new CasReader(new MemoryStream(ReadPlace(b)), new MemoryStream(ReadPlace(d)))) return cas.Read();
    }

    // Level antstate names -> sha1 of the game's file, from the .sb files under <game>\Patch (only the large entries).
    static readonly Regex SbHead = new Regex(@"\x07name\x00([\x80-\xff]*[\x00-\x7f])([a-z0-9_/\-]*antstate)\x00", RegexOptions.CultureInvariant);

    // One antstate entry of a .sb. Offsets are indexes into the text (one char per file byte); -1 when the field is absent.
    internal sealed class SbEntry {
        public string Name;
        public string Sha1;      // hex, null if absent
        public int Sha1At = -1;
        public long Size;
        public int SizeAt = -1;
        public long OrigSize;
        public int OrigAt = -1;
    }

    // The map's own entry (the large one), as opposed to smaller entries of the same name.
    static bool IsLarge(SbEntry e) { return e.OrigAt >= 0 && e.OrigSize >= MinOriginalSize; }

    // Every antstate entry of one .sb (text read as Latin-1).
    static List<SbEntry> ScanSb(string text) {
        var list = new List<SbEntry>();
        foreach (Match m in SbHead.Matches(text)) {
            int at = m.Index + m.Length;
            string tail = text.Substring(at, Math.Min(260, text.Length - at));
            var e = new SbEntry { Name = m.Groups[2].Value };
            int si = tail.IndexOf("\u0010sha1\u0000", StringComparison.Ordinal);
            if (si >= 0 && si < 200 && si + 26 <= tail.Length) { e.Sha1 = LatinHex(tail, si + 6, 20); e.Sha1At = at + si + 6; }
            int zi = tail.IndexOf("\u0009size\u0000", StringComparison.Ordinal);
            if (zi >= 0 && zi + 14 <= tail.Length) { e.Size = LatinI64(tail, zi + 6); e.SizeAt = at + zi + 6; }
            int oi = tail.IndexOf("\u0009originalSize\u0000", StringComparison.Ordinal);
            if (oi >= 0 && oi + 22 <= tail.Length) { e.OrigSize = LatinI64(tail, oi + 14); e.OrigAt = at + oi + 14; }
            list.Add(e);
        }
        return list;
    }

    // Level antstate names -> sha1 of the game's file, from the .sb files under <game>\Patch (only the large entries).
    static Dictionary<string, string> FindMaps(string patchRoot) {
        Encoding latin = Encoding.GetEncoding(28591);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string sb in Directory.GetFiles(patchRoot, "*.sb", SearchOption.AllDirectories)) {
            string text = latin.GetString(File.ReadAllBytes(sb));
            foreach (SbEntry e in ScanSb(text)) {
                if (!IsMapName(e.Name) || e.Sha1 == null || e.OrigAt < 0) continue;
                if (e.OrigSize < MinOriginalSize) continue;
                string old;
                if (!found.TryGetValue(e.Name, out old)) found[e.Name] = e.Sha1;
                else if (old != e.Sha1) Console.WriteLine("warning: two game files for " + e.Name + " (first kept)");
            }
        }
        Console.WriteLine("game files found in Patch: {0}", found.Count);
        return found;
    }

    static byte[] ModPlain(FrostyMod mod, BaseModResource r) {
        using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(r)))) return cas.Read();
    }

    static byte[] Concat(byte[] a, byte[] b) {
        byte[] r = new byte[a.Length + b.Length];
        Array.Copy(a, 0, r, 0, a.Length);
        Array.Copy(b, 0, r, a.Length, b.Length);
        return r;
    }

    static int SrcAt(byte[] g, int idx) {
        return (idx >= 0 && idx < g.Length) ? g[idx] : -1;
    }

    static bool Varied(byte[] g, int q) {
        bool[] seen = new bool[256];
        int n = 0;
        for (int i = 0; i < 48; i++) {
            if (seen[g[q + i]]) continue;
            seen[g[q + i]] = true;
            if (++n >= 10) return true;
        }
        return false;
    }

    static int FindKey(byte[] m, byte[] g, int q, int from, int to) {
        for (int f = from; f + 48 <= to; f++) {
            if (m[f] != g[q]) continue;
            int j = 1;
            while (j < 48 && m[f + j] == g[q + j]) j++;
            if (j == 48) return f;
        }
        return -1;
    }

    static void Emit(List<Seg> o, int dst, int src, int len, int gLen) {
        if (len <= 0) return;
        if (src >= 0 && src + len <= gLen) o.Add(new Seg { Dst = dst, Src = src, Len = len });
        else o.Add(new Seg { Dst = dst, Src = -1, Len = len });
    }

    // Segments that cover wanted from start to end: copies from source, or literals (Src = -1).
    // Port of segs() in ant-work/delta.py.
    static List<Seg> FindSegs(byte[] g, byte[] m) {
        const int W = 256;
        var output = new List<Seg>();
        int s = 0, p = 0, start = 0;
        int loopP = -1, repeats = 0;
        while (p < m.Length) {
            int n = Math.Min(W, m.Length - p);
            if (p == loopP) { if (++repeats > 16) { p += n; repeats = 0; continue; } }
            else { loopP = p; repeats = 0; }
            int bs = p - s;
            int bl = bs >= 0 ? Math.Max(0, Math.Min(n, g.Length - bs)) : 0;
            if (bl == n) {
                int diff = 0;
                for (int x = 0; x < n; x++) if (m[p + x] != g[bs + x]) diff++;
                if (diff <= n / 3) { p += n; continue; }
            }
            if (bl < n && s == m.Length - g.Length) break;

            // where does the game's text continue in the mod?
            int bestF = -1, bestNs = 0;
            int qEnd = Math.Min(bs + 8192, g.Length - 48);
            for (int q = bs; q < qEnd; q += 16) {
                if (q < 0) continue;
                if (!Varied(g, q)) continue;
                int f = FindKey(m, g, q, Math.Max(0, p - 64), Math.Min(p + 16384, m.Length));
                if (f >= 0 && f - q != s) { bestF = f; bestNs = f - q; break; }
            }
            if (bestF < 0) { p += n; continue; }

            int fm = bestF, ns = bestNs;
            int ins = ns - s;
            int lo = Math.Max(start, p - W);
            if (ins < 0 || fm < lo) { p += n; continue; }
            int w = fm - lo;

            // A[k]: mismatches in m[lo..lo+k) under the old shift.
            int[] A = new int[w + 1];
            for (int k = 0; k < w; k++) A[k + 1] = A[k] + (m[lo + k] != SrcAt(g, lo + k - s) ? 1 : 0);
            // Bc[j]: mismatches in m[lo+j..fm) under the new shift.
            int[] Bc = new int[w + 1];
            for (int j = w - 1; j >= 0; j--) Bc[j] = Bc[j + 1] + (m[lo + j] != SrcAt(g, lo + j - ns) ? 1 : 0);

            int bestCost = int.MaxValue, bestIdx = 0;
            int limit = Math.Max(1, w - ins + 1);
            for (int idx = 0; idx < limit; idx++) {
                int cost = A[idx] + Bc[Math.Min(idx + ins, w)];
                if (cost < bestCost) { bestCost = cost; bestIdx = idx; }
            }
            int c = lo + bestIdx;
            Emit(output, start, start - s, c - start, g.Length);
            if (ins > 0) output.Add(new Seg { Dst = c, Src = -1, Len = ins });
            start = c + ins;
            s = ns;
            p = start;
        }
        int srcStart = start - s;
        int rest = Math.Min(m.Length - start, g.Length - srcStart);
        if (srcStart < 0 || rest < 0) rest = 0;
        if (rest > 0) Emit(output, start, srcStart, rest, g.Length);
        if (start + rest < m.Length) output.Add(new Seg { Dst = start + rest, Src = -1, Len = m.Length - start - rest });
        return output;
    }

    // Builds the patch: the insert bytes for literal segments, and the runs where the segments differ from the mod.
    static MapPatch BuildPatch(byte[] source, byte[] wanted, List<Seg> segs) {
        byte[] pred = new byte[wanted.Length];
        var insert = new MemoryStream();
        foreach (Seg s in segs) {
            if (s.Src < 0) {
                Array.Copy(wanted, s.Dst, pred, s.Dst, s.Len);
                insert.Write(wanted, s.Dst, s.Len);
            } else {
                Array.Copy(source, s.Src, pred, s.Dst, s.Len);
            }
        }
        var fixes = new List<Fix>();
        var fixBytes = new MemoryStream();
        int runStart = -1, runEnd = -1;
        for (int x = 0; x <= wanted.Length; x++) {
            bool diff = x < wanted.Length && pred[x] != wanted[x];
            if (diff) {
                if (runStart < 0) { runStart = x; runEnd = x + 1; }
                else if (x - runEnd <= 1) runEnd = x + 1;   // at most one equal byte between differences
                else { AddFix(fixes, fixBytes, wanted, runStart, runEnd); runStart = x; runEnd = x + 1; }
            }
        }
        if (runStart >= 0) AddFix(fixes, fixBytes, wanted, runStart, runEnd);
        return new MapPatch { Length = wanted.Length, Segs = segs, Insert = insert.ToArray(), Fixes = fixes, FixBytes = fixBytes.ToArray() };
    }

    static void AddFix(List<Fix> fixes, MemoryStream fixBytes, byte[] wanted, int start, int end) {
        fixes.Add(new Fix { Start = start, Len = end - start });
        fixBytes.Write(wanted, start, end - start);
    }

    // Rebuilds the mod's plain bytes from the source and the patch.
    static byte[] Rebuild(byte[] source, MapPatch patch) {
        byte[] o = new byte[patch.Length];
        int ip = 0;
        foreach (Seg s in patch.Segs) {
            if (s.Src < 0) { Array.Copy(patch.Insert, ip, o, s.Dst, s.Len); ip += s.Len; }
            else Array.Copy(source, s.Src, o, s.Dst, s.Len);
        }
        int fp = 0;
        foreach (Fix f in patch.Fixes) { Array.Copy(patch.FixBytes, fp, o, f.Start, f.Len); fp += f.Len; }
        return o;
    }

    static void WriteVarint(BinaryWriter w, int v) {
        while (v >= 128) { w.Write((byte)((v & 127) | 128)); v >>= 7; }
        w.Write((byte)v);
    }

    static int ReadVarint(BinaryReader r) {
        int v = 0, shift = 0;
        while (true) {
            byte b = r.ReadByte();
            v |= (b & 127) << shift;
            if (b < 128) return v;
            shift += 7;
        }
    }

    static byte[] PatchBody(MapPatch p) {
        using (MemoryStream ms = new MemoryStream()) {
            using (BinaryWriter w = new BinaryWriter(ms)) {
                w.Write(p.Segs.Count);
                foreach (Seg s in p.Segs) { w.Write(s.Dst); w.Write(s.Src); w.Write(s.Len); }
                w.Write(p.Insert.Length);
                w.Write(p.Insert);
                w.Write(p.Fixes.Count);
                int prevEnd = 0;
                foreach (Fix f in p.Fixes) {
                    WriteVarint(w, f.Start - prevEnd);
                    WriteVarint(w, f.Len);
                    prevEnd = f.Start + f.Len;
                }
                w.Write(p.FixBytes);
                w.Flush();
            }
            return ms.ToArray();
        }
    }

    static MapPatch ParseBody(byte[] body, int modLen) {
        using (BinaryReader r = new BinaryReader(new MemoryStream(body))) {
            var p = new MapPatch { Length = modLen, Segs = new List<Seg>(), Fixes = new List<Fix>() };
            int segCount = r.ReadInt32();
            for (int i = 0; i < segCount; i++) {
                Seg s = new Seg();
                s.Dst = r.ReadInt32(); s.Src = r.ReadInt32(); s.Len = r.ReadInt32();
                p.Segs.Add(s);
            }
            int insLen = r.ReadInt32();
            p.Insert = r.ReadBytes(insLen);
            int fixCount = r.ReadInt32();
            int prevEnd = 0, total = 0;
            for (int i = 0; i < fixCount; i++) {
                int start = prevEnd + ReadVarint(r);
                int len = ReadVarint(r);
                p.Fixes.Add(new Fix { Start = start, Len = len });
                prevEnd = start + len;
                total += len;
            }
            p.FixBytes = r.ReadBytes(total);
            return p;
        }
    }

    static byte[] Deflate(byte[] data) {
        using (MemoryStream ms = new MemoryStream()) {
            using (DeflateStream z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(data, 0, data.Length);
            return ms.ToArray();
        }
    }

    static byte[] Inflate(byte[] data) {
        using (DeflateStream z = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
        using (MemoryStream ms = new MemoryStream()) {
            z.CopyTo(ms);
            return ms.ToArray();
        }
    }

    // .anim: "BF1ANIM1", int tailLen, int tailZ, tail (deflate), int mapCount, per map:
    // name (string), sha1 of the game file (20), int gameLen, int modLen, int bodyZ, body (deflate).
    static void WriteAnim(string path, AnimFile anim) {
        byte[] tailZ = Deflate(anim.Tail);
        using (FileStream fs = File.Create(path))
        using (BinaryWriter w = new BinaryWriter(fs)) {
            w.Write(Encoding.ASCII.GetBytes("BF1ANIM1"));
            w.Write(anim.Tail.Length);
            w.Write(tailZ.Length);
            w.Write(tailZ);
            w.Write(anim.Maps.Count);
            foreach (AnimMap m in anim.Maps) {
                w.Write(m.Name);
                w.Write(HexToBytes(m.GameSha1));
                w.Write(m.GameLength);
                w.Write(m.ModLength);
                byte[] body = Deflate(PatchBody(m.Patch));
                w.Write(body.Length);
                w.Write(body);
            }
        }
    }

    static AnimFile ReadAnim(string path) {
        using (FileStream fs = File.OpenRead(path))
        using (BinaryReader r = new BinaryReader(fs)) {
            if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "BF1ANIM1") throw new InvalidDataException("not an .anim file");
            int tailLen = r.ReadInt32();
            int tailZ = r.ReadInt32();
            var anim = new AnimFile();
            anim.Tail = Inflate(r.ReadBytes(tailZ));
            if (anim.Tail.Length != tailLen) throw new InvalidDataException("tail length differs");
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++) {
                var m = new AnimMap();
                m.Name = r.ReadString();
                m.GameSha1 = BytesToHex(r.ReadBytes(20));
                m.GameLength = r.ReadInt32();
                m.ModLength = r.ReadInt32();
                int bodyZ = r.ReadInt32();
                m.Patch = ParseBody(Inflate(r.ReadBytes(bodyZ)), m.ModLength);
                anim.Maps.Add(m);
            }
            return anim;
        }
    }

    static void Pack(string game, string modPath, string outPath) {
        Load(game);
        string patchRoot = Path.Combine(game, "Patch");
        LoadCats(patchRoot, places, links);
        LoadCats(Path.Combine(game, "Data"), places, links);
        Dictionary<string, string> gameSha = FindMaps(patchRoot);

        FrostyMod mod = new FrostyMod(modPath);
        List<BaseModResource> maps = mod.Resources
            .Where(r => r.Type == ModResourceType.Res && IsMapName(r.Name))
            .OrderBy(r => r.Name, StringComparer.Ordinal).ToList();
        Console.WriteLine("maps in mod: {0}", maps.Count);
        BaseModResource reference = maps.FirstOrDefault(r => r.Name.EndsWith("/mp_amiens_win32_antstate", StringComparison.Ordinal));
        if (reference == null) throw new InvalidDataException("mp_amiens is not in the mod");
        byte[] refPlain = ModPlain(mod, reference);
        if (refPlain.Length < TailLength) throw new InvalidDataException("mp_amiens is shorter than the tail");
        byte[] tail = new byte[TailLength];
        Array.Copy(refPlain, refPlain.Length - TailLength, tail, 0, TailLength);
        refPlain = null;

        var anim = new AnimFile { Tail = tail };
        foreach (BaseModResource r in maps) {
            string sha;
            if (!gameSha.TryGetValue(r.Name, out sha)) throw new InvalidDataException("no game file in Patch for " + r.Name);
            byte[] gameFile = GamePlain(sha);
            byte[] wanted = ModPlain(mod, r);
            byte[] source = Concat(gameFile, tail);
            List<Seg> segs = FindSegs(source, wanted);
            MapPatch patch = BuildPatch(source, wanted, segs);
            anim.Maps.Add(new AnimMap { Name = r.Name, GameSha1 = sha, GameLength = gameFile.Length, ModLength = wanted.Length, Patch = patch });
            Console.WriteLine("{0}: segs {1}, fixes {2}, insert {3}", r.Name.Split('/').Last(), segs.Count, patch.Fixes.Count, patch.Insert.Length);
        }
        WriteAnim(outPath, anim);
        Console.WriteLine("written {0}: {1} bytes", outPath, new FileInfo(outPath).Length);

        AnimFile back = ReadAnim(outPath);
        var modByName = maps.ToDictionary(r => r.Name, r => r, StringComparer.Ordinal);
        int ok = 0;
        foreach (AnimMap m in back.Maps) {
            byte[] source = Concat(GamePlain(m.GameSha1), back.Tail);
            byte[] plain = Rebuild(source, m.Patch);
            byte[] wanted = ModPlain(mod, modByName[m.Name]);
            if (SameBytes(plain, wanted)) ok++;
            else Console.WriteLine("mismatch: {0}", m.Name);
        }
        Console.WriteLine("verified {0} of {1} maps", ok, back.Maps.Count);
    }

    // ---- B2: delta of each map against the game's own delta ----

    internal sealed class Unit {
        public int Op;        // operation of the game's delta record
        public int GStart;    // place in the game's plain file
        public int GLen;
        public int BaseOff;   // offset of the base block this unit uses (-1 if none)
        public byte[] Raw;    // original bytes: op1/op2 whole record incl. op word; op3 one block
    }

    // Output items in order. Kind 0 and 4: K; kind 3: K blocks in Bytes; kind 9: raw bytes with their op word.
    internal sealed class Item { public int Kind; public int K; public MemoryStream Bytes; }

    internal sealed class DeltaOut {
        public List<Item> Items = new List<Item>();
        Item Last(int kind) {
            if (Items.Count == 0) return null;
            Item l = Items[Items.Count - 1];
            return l.Kind == kind ? l : null;
        }
        public void Add(int kind, int k) {
            Item l = Last(kind);
            if (l != null) l.K += k; else Items.Add(new Item { Kind = kind, K = k });
        }
        public void AddBlock(byte[] block) {
            Item l = Last(3);
            if (l == null) { l = new Item { Kind = 3, K = 0, Bytes = new MemoryStream() }; Items.Add(l); }
            l.K++;
            l.Bytes.Write(block, 0, block.Length);
        }
        public void AddRaw(byte[] raw) {
            Items.Add(new Item { Kind = 9, Bytes = new MemoryStream(raw) });
        }
        public byte[] ToBytes() {
            using (MemoryStream ms = new MemoryStream()) {
                foreach (Item it in Items) {
                    if (it.Kind == 0 || it.Kind == 4 || it.Kind == 3) WriteBE32(ms, ((uint)it.Kind << 28) | (uint)it.K);
                    if (it.Kind == 3 || it.Kind == 9) { byte[] b = it.Bytes.ToArray(); ms.Write(b, 0, b.Length); }
                }
                return ms.ToArray();
            }
        }
    }

    static int fallbacks;

    static void WriteBE32(MemoryStream ms, uint v) {
        ms.WriteByte((byte)(v >> 24)); ms.WriteByte((byte)(v >> 16)); ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)v);
    }

    static uint BE32(byte[] b, int o) { return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3]; }
    static int BE16(byte[] b, int o) { return (b[o] << 8) | b[o + 1]; }
    static int BlockLen(byte[] b, int o) { int code = BE16(b, o + 4); return BE16(b, o + 6) | ((code & 15) << 16); }
    static int BlockEnd(byte[] b, int o) { return o + 8 + BlockLen(b, o); }

    static byte[] Slice(byte[] d, int from, int to) {
        byte[] r = new byte[to - from];
        Array.Copy(d, from, r, 0, r.Length);
        return r;
    }

    static byte[] Lz4(byte[] s, int off, int len, int n) {
        byte[] o = new byte[n];
        int op = 0, i = off, end = off + len;
        while (i < end) {
            int t = s[i++];
            int l = t >> 4;
            if (l == 15) { int c; do { c = s[i++]; l += c; } while (c == 255); }
            Array.Copy(s, i, o, op, l); i += l; op += l;
            if (i >= end) break;
            int d = s[i] | (s[i + 1] << 8); i += 2;
            int ml = t & 15;
            if (ml == 15) { int c; do { c = s[i++]; ml += c; } while (c == 255); }
            ml += 4;
            int p = op - d;
            for (int k = 0; k < ml; k++) o[op++] = o[p + k];
        }
        if (op != n) throw new InvalidDataException("lz4 length");
        return o;
    }

    // Plain bytes of the block at o (u32 BE length, u16 BE code, u16 BE length, data).
    static byte[] DecodeBlock(byte[] b, int o) {
        int ul = (int)BE32(b, o);
        int code = BE16(b, o + 4);
        int cl = BlockLen(b, o);
        if ((code & 0xfff0) == 0x70) return Slice(b, o + 8, o + 8 + cl);
        return Lz4(b, o + 8, cl, ul);
    }

    // Splits the game's delta into units: one per base block (op 0), per record (op 1, 2), per new block (op 3), per skipped block (op 4).
    static List<Unit> ParseUnits(byte[] B, byte[] D) {
        var units = new List<Unit>();
        int i = 0, p = 0, g = 0;
        while (i < D.Length) {
            int rs = i;
            uint v = BE32(D, i);
            int t = (int)(v >> 28), k = (int)(v & 0x0fffffff);
            i += 4;
            if (t == 0) {
                for (int c = 0; c < k; c++) {
                    int ul = (int)BE32(B, p);
                    units.Add(new Unit { Op = 0, GStart = g, GLen = ul, BaseOff = p });
                    g += ul; p = BlockEnd(B, p);
                }
            } else if (t == 1) {
                int x = p, ulx = (int)BE32(B, x), q = 0, len = 0;
                for (int c = 0; c < k; c++) {
                    int a = BE16(D, i), s = BE16(D, i + 2);
                    i += 4;
                    int ulY = (int)BE32(D, i);
                    len += a - q + ulY;
                    q = a + s;
                    i = BlockEnd(D, i);
                }
                len += ulx - q;
                units.Add(new Unit { Op = 1, GStart = g, GLen = len, BaseOff = x, Raw = Slice(D, rs, i) });
                g += len; p = BlockEnd(B, x);
            } else if (t == 2) {
                int x = p, sz = BE16(D, i) + 1;
                i += 2;
                int e = i + k;
                units.Add(new Unit { Op = 2, GStart = g, GLen = sz, BaseOff = x, Raw = Slice(D, rs, e) });
                i = e; g += sz; p = BlockEnd(B, x);
            } else if (t == 3) {
                for (int c = 0; c < k; c++) {
                    int end = BlockEnd(D, i);
                    int ulY = (int)BE32(D, i);
                    units.Add(new Unit { Op = 3, GStart = g, GLen = ulY, BaseOff = -1, Raw = Slice(D, i, end) });
                    g += ulY; i = end;
                }
            } else if (t == 4) {
                for (int c = 0; c < k; c++) {
                    units.Add(new Unit { Op = 4, GStart = g, GLen = 0, BaseOff = p });
                    p = BlockEnd(B, p);
                }
            } else throw new InvalidDataException("bad delta operation " + t);
        }
        return units;
    }

    // Source segments split at the end of the game's part, so that the game part and the tail never share a segment.
    static List<Seg> Pieces(List<Seg> segs, int gLen) {
        var r = new List<Seg>();
        foreach (Seg s in segs) {
            if (s.Src >= 0 && s.Src < gLen && s.Src + s.Len > gLen) {
                int a = gLen - s.Src;
                r.Add(new Seg { Dst = s.Dst, Src = s.Src, Len = a });
                r.Add(new Seg { Dst = s.Dst + a, Src = gLen, Len = s.Len - a });
            } else r.Add(s);
        }
        return r;
    }

    // Position in the mod of the source byte x: its copy, or (if x is not copied) the next copied byte, or the end.
    static int PosOf(Seg[] copies, int wLen, int x) {
        int lo = 0, hi = copies.Length;
        while (lo < hi) { int mid = (lo + hi) >> 1; if (copies[mid].Src <= x) lo = mid + 1; else hi = mid; }
        if (lo > 0) { Seg c = copies[lo - 1]; if (x < c.Src + c.Len) return c.Dst + (x - c.Src); }
        if (lo < copies.Length) return copies[lo].Dst;
        return wLen;
    }

    static bool RegionEquals(byte[] W, int ws, byte[] G, int gs, int len) {
        for (int t = 0; t < len; t++) if (W[ws + t] != G[gs + t]) return false;
        return true;
    }

    // Base-block offset of every byte of the unit's game output: -1 for bytes that the record adds.
    static int[] OldOrigin(Unit u, int xLen) {
        int[] o = new int[u.GLen];
        if (u.Op == 0) { for (int t = 0; t < u.GLen; t++) o[t] = t; return o; }
        byte[] r = u.Raw;
        int i = 6, n = 0, q = 0;
        while (i < r.Length) {
            int a = BE16(r, i), s = r[i + 2], ad = r[i + 3];
            i += 4;
            for (int t = q; t < a; t++) o[n++] = t;
            for (int t = 0; t < ad; t++) o[n++] = -1;
            i += ad;
            q = a + s;
        }
        for (int t = q; t < xLen; t++) o[n++] = t;
        if (n != u.GLen) throw new InvalidDataException("op2 length differs");
        return o;
    }

    // Origin of every byte of the new region [ws, we) of the mod: an offset in the base block, or -1 for new bytes.
    static int[] RegionOrigin(Seg[] pieces, int ws, int we, int gs, int gl, int[] old, byte[] x, byte[] W) {
        int R = we - ws;
        int[] o = new int[R];
        for (int t = 0; t < R; t++) o[t] = -1;
        int lo = 0, hi = pieces.Length;
        while (lo < hi) { int mid = (lo + hi) >> 1; if (pieces[mid].Dst <= ws) lo = mid + 1; else hi = mid; }
        for (int pi = Math.Max(0, lo - 1); pi < pieces.Length && pieces[pi].Dst < we; pi++) {
            Seg pc = pieces[pi];
            if (pc.Src < 0) continue;
            int from = Math.Max(pc.Dst, ws), to = Math.Min(pc.Dst + pc.Len, we);
            for (int w = from; w < to; w++) {
                int y = pc.Src + (w - pc.Dst);
                if (y < gs || y >= gs + gl) continue;
                int oo = old[y - gs];
                if (oo >= 0 && oo < x.Length && x[oo] == W[w]) o[w - ws] = oo;
            }
        }
        // copies shorter than 4 bytes between two edits are cheaper as new bytes
        int t2 = 0;
        while (t2 < R) {
            if (o[t2] < 0) { t2++; continue; }
            int e = t2 + 1;
            while (e < R && o[e] == o[e - 1] + 1) e++;
            if (e - t2 < 4 && t2 > 0 && e < R && o[t2 - 1] < 0 && o[e] < 0)
                for (int z = t2; z < e; z++) o[z] = -1;
            t2 = e;
        }
        return o;
    }

    static void WriteRec(MemoryStream ms, int a, int s, byte[] data, int dataAt, int ad) {
        ms.WriteByte((byte)(a >> 8)); ms.WriteByte((byte)a);
        ms.WriteByte((byte)s); ms.WriteByte((byte)ad);
        if (ad > 0) ms.Write(data, dataAt, ad);
    }

    // Records of an op2 (edits of block x) that make the region W[ws..ws+R). Checked by simulating them.
    static bool EncodeOp2(byte[] x, int[] origin, byte[] W, int ws, int R, out byte[] body) {
        body = null;
        int L = x.Length;
        var ms = new MemoryStream();
        int cur = 0, j = 0;
        // One record both skips and adds, as the game writes it: a replaced value is (place, n, n, bytes), not two records.
        while (j < R || cur < L) {
            if (j < R && origin[j] == cur) { cur++; j++; continue; }
            int n = 0;
            while (j + n < R && origin[j + n] < cur) n++;
            int skip = (j + n < R ? origin[j + n] : L) - cur;
            while (n > 0 || skip > 0) {
                if (cur > 65535) return false;
                int s = Math.Min(skip, 255), ad = Math.Min(n, 255);
                WriteRec(ms, cur, s, W, ws + j, ad);
                cur += s; skip -= s;
                j += ad; n -= ad;
            }
        }
        if (ms.Length > 40000) return false;
        byte[] b = ms.ToArray();

        byte[] res = new byte[R];
        int op = 0, q = 0, i = 0;
        while (i < b.Length) {
            int a = BE16(b, i), s = b[i + 2], ad = b[i + 3];
            i += 4;
            if (a < q || op + (a - q) + ad > R) return false;
            Array.Copy(x, q, res, op, a - q); op += a - q;
            Array.Copy(b, i, res, op, ad); op += ad;
            i += ad;
            q = a + s;
        }
        if (q > L || op + (L - q) != R) return false;
        Array.Copy(x, q, res, op, L - q);
        for (int t = 0; t < R; t++) if (res[t] != W[ws + t]) return false;
        body = b;
        return true;
    }

    // One block of at most 65536 plain bytes: LZ4 when it is smaller, else stored (code 0x0070).
    static byte[] MakeBlock(byte[] W, int off, int len) {
        byte[] data = new byte[len];
        Array.Copy(W, off, data, 0, len);
        byte[] c = Utils.CompressFile(data, null, ResourceType.Invalid, CompressionType.LZ4, 0);
        if (c.Length >= 8 && BE32(c, 0) == (uint)len && (BE16(c, 4) & 0xfff0) == 0x0970 && c.Length == BlockEnd(c, 0)) return c;
        byte[] raw = new byte[8 + len];
        raw[0] = (byte)(len >> 24); raw[1] = (byte)(len >> 16); raw[2] = (byte)(len >> 8); raw[3] = (byte)len;
        int code = 0x0070 | ((len >> 16) & 15);
        raw[4] = (byte)(code >> 8); raw[5] = (byte)code;
        raw[6] = (byte)(len >> 8); raw[7] = (byte)len;
        Array.Copy(data, 0, raw, 8, len);
        return raw;
    }

    // Returns the total size of the blocks written (their stored bytes).
    static long EmitBlocks(DeltaOut o, byte[] W, int ws, int we) {
        long total = 0;
        for (int p = ws; p < we; p += 65536) {
            int len = Math.Min(65536, we - p);
            byte[] blk = MakeBlock(W, p, len);
            o.AddBlock(blk);
            total += blk.Length;
        }
        return total;
    }

    // Delta stream for the mod's plain bytes W, using the game's base B and delta D (plain file G), and the map's segments.
    // tailSize = stored size of the blocks for the part after the game's file (the tail).
    static byte[] BuildDelta(byte[] B, byte[] D, byte[] G, byte[] W, List<Seg> segs, out long tailSize) {
        List<Unit> units = ParseUnits(B, D);
        Seg[] pieces = Pieces(segs, G.Length).OrderBy(s => s.Dst).ToArray();
        Seg[] copies = pieces.Where(s => s.Src >= 0).OrderBy(s => s.Src).ToArray();
        int n = units.Count;
        int[] rs = new int[n];
        for (int i = 0; i < n; i++) rs[i] = i == 0 ? 0 : Math.Max(rs[i - 1], PosOf(copies, W.Length, units[i].GStart));
        int endPos = PosOf(copies, W.Length, G.Length);
        if (n > 0) endPos = Math.Max(endPos, rs[n - 1]);
        endPos = Math.Min(endPos, W.Length);

        DeltaOut o = new DeltaOut();
        for (int i = 0; i < n; i++) {
            Unit u = units[i];
            int ws = rs[i], we = i + 1 < n ? rs[i + 1] : endPos;
            if (u.Op == 4) { o.Add(4, 1); continue; }
            int R = we - ws;
            if (u.GLen == R && RegionEquals(W, ws, G, u.GStart, R)) {
                if (u.Op == 0) o.Add(0, 1);
                else if (u.Op == 3) o.AddBlock(u.Raw);
                else o.AddRaw(u.Raw);
                continue;
            }
            if (u.Op == 3) { EmitBlocks(o, W, ws, we); continue; }
            if (R == 0) { o.Add(4, 1); continue; }
            if ((u.Op == 0 || u.Op == 2) && R <= 65536) {
                byte[] x = DecodeBlock(B, u.BaseOff);
                int[] origin = RegionOrigin(pieces, ws, we, u.GStart, u.GLen, OldOrigin(u, x.Length), x, W);
                byte[] body;
                if (EncodeOp2(x, origin, W, ws, R, out body)) {
                    var rec = new MemoryStream();
                    WriteBE32(rec, (2u << 28) | (uint)body.Length);
                    rec.WriteByte((byte)((R - 1) >> 8)); rec.WriteByte((byte)(R - 1));
                    rec.Write(body, 0, body.Length);
                    o.AddRaw(rec.ToArray());
                    continue;
                }
                fallbacks++;
            }
            o.Add(4, 1);
            EmitBlocks(o, W, ws, we);
        }
        tailSize = EmitBlocks(o, W, endPos, W.Length);
        return o.ToBytes();
    }

    static byte[] CasOf(byte[] b, byte[] d) {
        using (CasReader cas = new CasReader(new MemoryStream(b), new MemoryStream(d))) return cas.Read();
    }

    static void GameStreams(string sha1, out byte[] b, out byte[] d) {
        Link l;
        if (!links.TryGetValue(sha1, out l)) throw new InvalidDataException("no patch link for " + sha1);
        b = ReadPlace(places[l.Base]);
        d = ReadPlace(places[l.Delta]);
    }

    static void Test(string game, string modPath, string animPath) {
        Load(game);
        LoadCats(Path.Combine(game, "Patch"), places, links);
        LoadCats(Path.Combine(game, "Data"), places, links);
        AnimFile anim = ReadAnim(animPath);
        FrostyMod mod = new FrostyMod(modPath);
        var modByName = mod.Resources
            .Where(r => r.Type == ModResourceType.Res && IsMapName(r.Name))
            .ToDictionary(r => r.Name, r => r, StringComparer.Ordinal);
        int ok = 0;
        long total = 0;
        foreach (AnimMap m in anim.Maps) {
            string shortName = m.Name.Split('/').Last();
            byte[] G = GamePlain(m.GameSha1);
            byte[] W = Rebuild(Concat(G, anim.Tail), m.Patch);
            byte[] modPlain = ModPlain(mod, modByName[m.Name]);
            if (!SameBytes(W, modPlain)) { Console.WriteLine("{0}: anim differs from the mod", shortName); continue; }
            byte[] B, D;
            GameStreams(m.GameSha1, out B, out D);
            var identity = new List<Seg> { new Seg { Dst = 0, Src = 0, Len = G.Length } };
            long tailTmp;
            bool selfOk = SameBytes(CasOf(B, BuildDelta(B, D, G, G, identity, out tailTmp)), G);
            byte[] ours = BuildDelta(B, D, G, W, m.Patch.Segs, out tailTmp);
            bool same = SameBytes(CasOf(B, ours), W);
            total += ours.Length;
            if (same) ok++;
            Console.WriteLine("{0}: game delta {1} B, ours {2} B, {3}, {4}", shortName, D.Length, ours.Length,
                selfOk ? "self ok" : "self FAIL", same ? "identical" : "DIFFERENT");
        }
        Console.WriteLine("op2 fallbacks to op3: {0}", fallbacks);
        Console.WriteLine("identical {0} of {1}, deltas {2} MB", ok, anim.Maps.Count, total / 1048576);
    }

    // ---- B3: writing the maps into a profile (a copy of Patch, never the game) ----

    // Refuses anything that is not a profile: the path must contain \ModData\, the Patch\layout.toc must exist,
    // and no folder under the profile's Patch may be a link. Returns the profile's Patch folder.
    static string CheckProfile(string profile, string game) {
        string full = Path.GetFullPath(profile).TrimEnd('\\');
        if ((full + "\\").IndexOf("\\ModData\\", StringComparison.OrdinalIgnoreCase) < 0)
            throw new InvalidOperationException("refused: the profile path has no \\ModData\\: " + full);
        string gfull = Path.GetFullPath(game).TrimEnd('\\');
        if (string.Equals(full, gfull, StringComparison.OrdinalIgnoreCase) || string.Equals(full, gfull + "\\Patch", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("refused: the profile path is the game folder or its Patch");
        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("refused: the profile folder is a link: " + full);
        string pPatch = Path.Combine(full, "Patch");
        if (!File.Exists(Path.Combine(pPatch, "layout.toc")))
            throw new InvalidOperationException("refused: no Patch\\layout.toc in the profile: " + full);
        CheckTree(pPatch);
        return pPatch;
    }

    static void CheckTree(string dir) {
        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("refused: a folder of the profile is a link: " + dir);
        foreach (string sub in Directory.GetDirectories(dir)) CheckTree(sub);
    }

    static void CheckFree(string path) {
        DriveInfo di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
        if (di.AvailableFreeSpace < (1L << 30))
            throw new IOException("stopped: less than 1 GB free on " + di.Name);
    }

    static byte[] Sha1Of(byte[] d) {
        using (var sha = System.Security.Cryptography.SHA1.Create()) return sha.ComputeHash(d);
    }

    static void WriteLE32(MemoryStream ms, uint v) {
        byte[] b = BitConverter.GetBytes(v);
        ms.Write(b, 0, 4);
    }

    // A parsed cas.cat: records (stored file) and links (result = base + delta). Layout as in LoadCats.
    internal sealed class CatFile {
        public string Full;
        public string Dir;
        public byte[] Bytes;
        public int N, K;
        public string[] RecSha;
        public uint[] RecCas;
        public string[] LinkResult, LinkBase, LinkDelta;
    }

    static CatFile ParseCat(string path) {
        return ParseCatBytes(path, File.ReadAllBytes(path));
    }

    static CatFile ParseCatBytes(string path, byte[] d) {
        if (IndexOfBytes(d, Encoding.ASCII.GetBytes("NyanNyanNyanNyan")) != 556)
            throw new InvalidDataException("catalog header is not at 556: " + path);
        int n = BitConverter.ToInt32(d, 572), k = BitConverter.ToInt32(d, 576);
        if (d.Length != 580 + 36 * n + 60 * k) throw new InvalidDataException("catalog length is not 580 + 36n + 60k: " + path);
        var c = new CatFile {
            Full = path, Dir = Path.GetDirectoryName(path), Bytes = d, N = n, K = k,
            RecSha = new string[n], RecCas = new uint[n],
            LinkResult = new string[k], LinkBase = new string[k], LinkDelta = new string[k]
        };
        for (int i = 0; i < n; i++) {
            int rec = 580 + 36 * i;
            c.RecSha[i] = Hex(d, rec, 20);
            c.RecCas[i] = BitConverter.ToUInt32(d, rec + 32);
        }
        for (int j = 0; j < k; j++) {
            int lk = 580 + 36 * n + 60 * j;
            c.LinkResult[j] = Hex(d, lk, 20);
            c.LinkBase[j] = Hex(d, lk + 20, 20);
            c.LinkDelta[j] = Hex(d, lk + 40, 20);
        }
        return c;
    }

    static byte[] RecordBytes(string sha, long off, int size, int cas) {
        var ms = new MemoryStream();
        byte[] s = HexToBytes(sha);
        ms.Write(s, 0, 20);
        WriteLE32(ms, (uint)off);
        WriteLE32(ms, (uint)size);
        WriteLE32(ms, 0);
        WriteLE32(ms, (uint)cas);
        return ms.ToArray();
    }

    static byte[] LinkBytes(string result, string baseSha, string deltaSha) {
        var ms = new MemoryStream();
        byte[] a = HexToBytes(result), b = HexToBytes(baseSha), c = HexToBytes(deltaSha);
        ms.Write(a, 0, 20); ms.Write(b, 0, 20); ms.Write(c, 0, 20);
        return ms.ToArray();
    }

    // New cas.cat with records and links appended; the old ones keep their bytes and order.
    static byte[] NewCat(CatFile c, CatAdd ca) {
        int n2 = c.N + ca.Recs.Count, k2 = c.K + ca.Links.Count;
        byte[] head = new byte[580];
        Array.Copy(c.Bytes, head, 580);
        Array.Copy(BitConverter.GetBytes(n2), 0, head, 572, 4);
        Array.Copy(BitConverter.GetBytes(k2), 0, head, 576, 4);
        var ms = new MemoryStream();
        ms.Write(head, 0, 580);
        ms.Write(c.Bytes, 580, 36 * c.N);
        foreach (byte[] r in ca.Recs) ms.Write(r, 0, r.Length);
        ms.Write(c.Bytes, 580 + 36 * c.N, 60 * c.K);
        foreach (byte[] l in ca.Links) ms.Write(l, 0, l.Length);
        byte[] res = ms.ToArray();
        VerifyCat(c, res, ca.Recs.Count, ca.Links.Count);
        return res;
    }

    // The new catalog must parse, have the expected counts, and keep every old entry in its place.
    static void VerifyCat(CatFile old, byte[] neu, int addRecs, int addLinks) {
        CatFile tmp = ParseCatBytes(old.Full, neu);
        if (tmp.N != old.N + addRecs || tmp.K != old.K + addLinks)
            throw new InvalidDataException("new catalog counts are wrong: " + old.Full);
        for (int i = 0; i < old.N; i++)
            if (tmp.RecSha[i] != old.RecSha[i] || tmp.RecCas[i] != old.RecCas[i])
                throw new InvalidDataException("old record moved: " + old.Full);
        for (int j = 0; j < old.K; j++)
            if (tmp.LinkResult[j] != old.LinkResult[j] || tmp.LinkBase[j] != old.LinkBase[j] || tmp.LinkDelta[j] != old.LinkDelta[j])
                throw new InvalidDataException("old link moved: " + old.Full);
        for (int i = 0; i < 36 * old.N; i++)
            if (neu[580 + i] != old.Bytes[580 + i]) throw new InvalidDataException("old record bytes differ: " + old.Full);
        for (int i = 0; i < 60 * old.K; i++)
            if (neu[580 + 36 * tmp.N + i] != old.Bytes[580 + 36 * old.N + i]) throw new InvalidDataException("old link bytes differ: " + old.Full);
    }

    static void WriteReplace(string path, byte[] data) {
        string tmp = path + ".new";
        if (File.Exists(tmp)) throw new IOException("leftover file, stopped: " + tmp);
        using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write)) fs.Write(data, 0, data.Length);
        File.Delete(path);
        File.Move(tmp, path);
    }

    sealed class MapApply {
        public AnimMap M;
        public string GameSha;
        public string N;
        public string Base;
        public byte[] D;
        public string DSha;
        public long TailSize;
    }

    // What one catalog gets: new records and links.
    sealed class CatAdd {
        public List<byte[]> Recs = new List<byte[]>();
        public List<byte[]> Links = new List<byte[]>();
        public HashSet<string> RecSha = new HashSet<string>();
        public HashSet<string> LinkN = new HashSet<string>();
    }

    // The new cas.cat of one folder: all delta blobs of this folder, appended in one file.
    sealed class DirPlan {
        public string Dir;
        public string Full;
        public int CasNo;
        public MemoryStream Blob = new MemoryStream();
        public Dictionary<string, long> Off = new Dictionary<string, long>();
        public long Add(string dsha, byte[] d) {
            long off;
            if (Off.TryGetValue(dsha, out off)) return off;
            off = Blob.Position;
            Off[dsha] = off;
            Blob.Write(d, 0, d.Length);
            return off;
        }
    }

    static int NextCasNo(string dir, List<CatFile> cats) {
        int max = 0;
        foreach (CatFile c in cats)
            if (string.Equals(c.Dir, dir, StringComparison.OrdinalIgnoreCase))
                foreach (uint v in c.RecCas) if (v > max) max = (int)v;
        foreach (string f in Directory.GetFiles(dir, "cas_*.cas")) {
            int v;
            if (int.TryParse(Path.GetFileNameWithoutExtension(f).Substring(4), out v) && v > max) max = v;
        }
        int next = max + 1;
        if (next > 99) throw new InvalidOperationException("cas number above 99 in " + dir);
        return next;
    }

    static DirPlan PlanFor(Dictionary<string, DirPlan> plans, string dir, List<CatFile> cats) {
        DirPlan dp;
        if (plans.TryGetValue(dir, out dp)) return dp;
        dp = new DirPlan { Dir = dir, CasNo = NextCasNo(dir, cats) };
        dp.Full = Path.Combine(dir, "cas_" + dp.CasNo.ToString("00") + ".cas");
        plans[dir] = dp;
        return dp;
    }

    // Writes the maps of the .anim into the profile: new cas files, then catalogs, then .sb files.
    static void Apply(string game, string profile, string animPath) {
        string pPatch = CheckProfile(profile, game);
        CheckFree(pPatch);
        string gPatch = Path.Combine(game, "Patch");
        Load(game);
        LoadCats(gPatch, places, links);
        LoadCats(Path.Combine(game, "Data"), places, links);
        AnimFile anim = ReadAnim(animPath);
        Dictionary<string, string> gameSha = FindMaps(gPatch);

        var pLinks = new Dictionary<string, Link>();
        LoadCats(pPatch, new Dictionary<string, CasPlace>(), pLinks);
        var cats = Directory.GetFiles(pPatch, "cas.cat", SearchOption.AllDirectories)
            .OrderBy(x => x, StringComparer.Ordinal).Select(ParseCat).ToList();

        Encoding latin = Encoding.GetEncoding(28591);
        string[] sbFiles = Directory.GetFiles(pPatch, "*.sb", SearchOption.AllDirectories);
        var profileSha = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string sb in sbFiles) {
            foreach (SbEntry e in ScanSb(latin.GetString(File.ReadAllBytes(sb)))) {
                if (!IsMapName(e.Name) || e.Sha1 == null || !IsLarge(e)) continue;
                HashSet<string> set;
                if (!profileSha.TryGetValue(e.Name, out set)) { set = new HashSet<string>(); profileSha[e.Name] = set; }
                set.Add(e.Sha1);
            }
        }

        // Each map: the game file (must be the one in the .anim), and the profile's state.
        var toApply = new List<AnimMap>();
        int skipped = 0;
        foreach (AnimMap m in anim.Maps) {
            string shortName = m.Name.Split('/').Last();
            string gs;
            if (!gameSha.TryGetValue(m.Name, out gs) || gs != m.GameSha1) {
                Console.WriteLine("skipped {0}: the game file is different", shortName);
                skipped++;
                continue;
            }
            HashSet<string> set;
            if (!profileSha.TryGetValue(m.Name, out set) || set.Count != 1) {
                Console.WriteLine("skipped {0}: the profile has no single entry", shortName);
                skipped++;
                continue;
            }
            string cur = set.First();
            if (cur == gs) toApply.Add(m);
            else if (pLinks.ContainsKey(cur)) Console.WriteLine("already done {0}", shortName);
            else { Console.WriteLine("skipped {0}: the profile differs", shortName); skipped++; }
        }

        // All new data first: the delta of each map, its result sha1 and tail size.
        var applies = new List<MapApply>();
        foreach (AnimMap m in toApply) {
            byte[] G = GamePlain(m.GameSha1);
            byte[] W = Rebuild(Concat(G, anim.Tail), m.Patch);
            byte[] B, D0;
            GameStreams(m.GameSha1, out B, out D0);
            long tail;
            byte[] dn = BuildDelta(B, D0, G, W, m.Patch.Segs, out tail);
            if (!SameBytes(CasOf(B, dn), W)) throw new InvalidDataException("self check failed: " + m.Name);
            byte[] dsha = Sha1Of(dn);
            string baseHex = links[m.GameSha1].Base;
            applies.Add(new MapApply {
                M = m, GameSha = m.GameSha1, Base = baseHex, D = dn, DSha = BytesToHex(dsha), TailSize = tail,
                N = BytesToHex(Sha1Of(Concat(HexToBytes(baseHex), dsha)))
            });
        }

        // Catalogs: every catalog that has a link to the game's file gets the record and the link.
        var plans = new Dictionary<string, DirPlan>(StringComparer.OrdinalIgnoreCase);
        var adds = new Dictionary<CatFile, CatAdd>();
        foreach (MapApply a in applies) {
            foreach (CatFile c in cats) {
                bool has = false;
                for (int j = 0; j < c.K; j++) if (c.LinkResult[j] == a.GameSha) { has = true; break; }
                if (!has) continue;
                bool linkHere = false;
                for (int j = 0; j < c.K; j++) if (c.LinkResult[j] == a.N) { linkHere = true; break; }
                if (linkHere) continue;
                CatAdd ca;
                if (!adds.TryGetValue(c, out ca)) { ca = new CatAdd(); adds[c] = ca; }
                if (ca.LinkN.Contains(a.N)) continue;
                ca.LinkN.Add(a.N);
                ca.Links.Add(LinkBytes(a.N, a.Base, a.DSha));
                if (c.RecSha.Contains(a.DSha) || ca.RecSha.Contains(a.DSha)) continue;
                DirPlan dp = PlanFor(plans, c.Dir, cats);
                long off = dp.Add(a.DSha, a.D);
                ca.RecSha.Add(a.DSha);
                ca.Recs.Add(RecordBytes(a.DSha, off, a.D.Length, dp.CasNo));
            }
        }
        var catBytes = new List<KeyValuePair<string, byte[]>>();
        foreach (KeyValuePair<CatFile, CatAdd> kv in adds)
            catBytes.Add(new KeyValuePair<string, byte[]>(kv.Key.Full, NewCat(kv.Key, kv.Value)));

        // .sb files: the map's entry gets the new sha1, size (old + tail) and originalSize (mod length).
        var byName = new Dictionary<string, MapApply>(StringComparer.Ordinal);
        foreach (MapApply a in applies) byName[a.M.Name] = a;
        var sbBytes = new List<KeyValuePair<string, byte[]>>();
        foreach (string sb in sbFiles) {
            byte[] raw = File.ReadAllBytes(sb);
            string text = latin.GetString(raw);
            bool changed = false;
            foreach (SbEntry e in ScanSb(text)) {
                MapApply a;
                if (!IsMapName(e.Name) || e.Sha1 == null || !IsLarge(e) || !byName.TryGetValue(e.Name, out a) || e.Sha1 != a.GameSha) continue;
                if (e.SizeAt < 0 || e.OrigAt < 0) throw new InvalidDataException("unexpected .sb layout: " + sb);
                byte[] nsha = HexToBytes(a.N);
                Array.Copy(nsha, 0, raw, e.Sha1At, 20);
                Array.Copy(BitConverter.GetBytes(e.Size + a.TailSize), 0, raw, e.SizeAt, 8);
                Array.Copy(BitConverter.GetBytes((long)a.M.ModLength), 0, raw, e.OrigAt, 8);
                changed = true;
            }
            if (changed) sbBytes.Add(new KeyValuePair<string, byte[]>(sb, raw));
        }

        // Writing: new cas files (create only), then catalogs, then .sb files.
        foreach (DirPlan dp in plans.Values) {
            if (dp.Blob.Length == 0) continue;
            byte[] blob = dp.Blob.ToArray();
            using (FileStream fs = new FileStream(dp.Full, FileMode.CreateNew, FileAccess.Write)) fs.Write(blob, 0, blob.Length);
            Console.WriteLine("new cas {0}: {1} bytes", dp.Full, blob.Length);
        }
        foreach (var kv in catBytes) WriteReplace(kv.Key, kv.Value);
        foreach (var kv in sbBytes) WriteReplace(kv.Key, kv.Value);

        Console.WriteLine("applied {0} of {1} maps", applies.Count, anim.Maps.Count);
        if (skipped > 0) exitCode = 2;
    }

    // Reads the profile the way the game would: records and links from the profile's catalogs (cas files
    // missing there are read from the game's Patch), then the game's catalogs for the base files.
    static void Check(string game, string profile, string fbmod) {
        string pPatch = CheckProfile(profile, game);
        Load(game);
        string gPatch = Path.Combine(game, "Patch");
        casFrom = pPatch;
        casTo = gPatch;
        LoadCats(pPatch, places, links);
        LoadCats(gPatch, places, links);
        LoadCats(Path.Combine(game, "Data"), places, links);

        Encoding latin = Encoding.GetEncoding(28591);
        var profSha = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string sb in Directory.GetFiles(pPatch, "*.sb", SearchOption.AllDirectories)) {
            foreach (SbEntry e in ScanSb(latin.GetString(File.ReadAllBytes(sb)))) {
                if (!IsMapName(e.Name) || e.Sha1 == null || !IsLarge(e)) continue;
                if (!profSha.ContainsKey(e.Name)) profSha[e.Name] = e.Sha1;
            }
        }

        FrostyMod mod = new FrostyMod(fbmod);
        var maps = mod.Resources.Where(r => r.Type == ModResourceType.Res && IsMapName(r.Name)).ToList();
        int ok = 0;
        foreach (BaseModResource r in maps) {
            string shortName = r.Name.Split('/').Last();
            string sha;
            if (!profSha.TryGetValue(r.Name, out sha)) { Console.WriteLine("missing in profile: {0}", shortName); continue; }
            Link l;
            if (!links.TryGetValue(sha, out l)) { Console.WriteLine("no link in profile: {0}", shortName); continue; }
            byte[] B, D;
            GameStreams(sha, out B, out D);
            bool shaOk = BytesToHex(Sha1Of(Concat(HexToBytes(l.Base), Sha1Of(D)))) == sha;
            bool same = SameBytes(CasOf(B, D), ModPlain(mod, r));
            if (shaOk && same) ok++;
            else Console.WriteLine("DIFFERENT {0}: sha ok {1}, bytes ok {2}", shortName, shaOk, same);
        }
        Console.WriteLine("profile verified {0} of {1}", ok, maps.Count);
    }

    // ---- B4: checks an .anim against the game folder only (nothing is written) ----

    // Each map: the game's file must be the one the .anim was made for, and its base and delta must be in the game.
    static void Ready(string game, string animPath) {
        Load(game);
        string gPatch = Path.Combine(game, "Patch");
        LoadCats(gPatch, places, links);
        LoadCats(Path.Combine(game, "Data"), places, links);
        AnimFile anim = ReadAnim(animPath);
        Dictionary<string, string> gameSha = FindMaps(gPatch);
        int ready = 0;
        foreach (AnimMap m in anim.Maps) {
            string shortName = m.Name.Split('/').Last();
            string gs;
            if (!gameSha.TryGetValue(m.Name, out gs) || gs != m.GameSha1) {
                Console.WriteLine("skipped {0}: the game file is different", shortName);
                continue;
            }
            Link l;
            if (!links.TryGetValue(m.GameSha1, out l)) {
                Console.WriteLine("skipped {0}: no patch link in the game", shortName);
                continue;
            }
            CasPlace b, d;
            if (!places.TryGetValue(l.Base, out b) || !places.TryGetValue(l.Delta, out d)) {
                Console.WriteLine("skipped {0}: base or delta missing in the game", shortName);
                continue;
            }
            if (!File.Exists(b.Cas) || !File.Exists(d.Cas)) {
                Console.WriteLine("skipped {0}: cas file missing in the game", shortName);
                continue;
            }
            ready++;
        }
        Console.WriteLine("maps ready: {0} of {1}", ready, anim.Maps.Count);
        if (ready < anim.Maps.Count) exitCode = 2;
    }
}
}
