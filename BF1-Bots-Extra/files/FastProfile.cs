// Fast path for a single changed EBX in a menu-generated BF1 mod.
// No Frosty launch. Only private, regular files under the profile Patch are eligible.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal sealed class FastProfile {
    static readonly Encoding Latin = Encoding.GetEncoding(28591);
    static void Require(bool ok, string why) {
        if (!ok) throw new InvalidDataException(why);
    }

    // BF1 .fbmod v5: the header is identical except for one block digest.
    // A changed resource set, metadata, original size or ordering requires Frosty.
    sealed class Mod {
        public byte[] Bytes;
        public int Table, Count;
        public Mod(string path) {
            Bytes = File.ReadAllBytes(path);
            Table = checked((int)BitConverter.ToInt64(Bytes, 12));
            Count = BitConverter.ToInt32(Bytes, 20);
            Require(BitConverter.ToInt32(Bytes, 8) == 5 && Table > 24 && Count > 0 &&
                Table + 16L * Count < Bytes.Length, "mod format");
        }
        public byte[] Block(int i) {
            int record = Table + 16 * i;
            int pos = checked(Table + 16 * Count + (int)BitConverter.ToInt64(Bytes, record));
            int size = checked((int)BitConverter.ToInt64(Bytes, record + 8));
            Require(size > 0 && pos >= Table + 16 * Count && pos <= Bytes.Length - size, "block range");
            byte[] result = new byte[size];
            Buffer.BlockCopy(Bytes, pos, result, 0, size);
            return result;
        }
    }

    byte[] before, after, oldHash, newHash;
    string name;
    long originalSize;
    int references, copies;
    readonly Dictionary<string,string> staged = new Dictionary<string,string>();
    readonly string suffix = "." + Guid.NewGuid().ToString("N");

    void Compare(string oldPath, string newPath) {
        var a = new Mod(oldPath);
        var b = new Mod(newPath);
        Require(a.Table == b.Table && a.Count == b.Count, "changed resource set");
        int changed = -1;
        for (int i = 0; i < a.Count; i++) {
            byte[] x = a.Block(i), y = b.Block(i);
            if (x.SequenceEqual(y)) continue;
            Require(changed < 0, "multiple changes");
            changed = i;
            before = x;
            after = y;
        }
        Require(changed >= 0, "no single change");
        using (var hash = SHA1.Create()) {
            oldHash = hash.ComputeHash(before);
            newHash = hash.ComputeHash(after);
        }
        string header = Latin.GetString(a.Bytes, 0, a.Table);
        string digest = Latin.GetString(oldHash);
        int at = header.IndexOf(digest, StringComparison.Ordinal);
        Require(at > 6 && header.LastIndexOf(digest, StringComparison.Ordinal) == at &&
            header[at-1] == 0 && at + 28 <= a.Table, "resource digest");
        int start = at - 1;
        while (start > 0 && header[start-1] >= 32 && header[start-1] < 127) start--;
        name = header.Substring(start, at - 1 - start);
        Require(name.Length > 0 && start >= 5 && a.Bytes[start-5] == 1 &&
            BitConverter.ToInt32(a.Bytes, start-4) == changed, "not a single EBX");
        originalSize = BitConverter.ToInt64(a.Bytes, at+20);
        newHash.CopyTo(a.Bytes, at);
        Require(a.Bytes.Take(a.Table).SequenceEqual(b.Bytes.Take(b.Table)), "changed mod metadata");
    }

    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, [Out] uint[] info);

    static void Private(string file) {
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("linked file");
        using (var input = File.OpenRead(file)) {
            uint[] info = new uint[13];
            if (!GetFileInformationByHandle(input.SafeFileHandle, info) || info[10] != 1) throw new IOException("shared file");
        }
    }

    static IEnumerable<string> Files(string dir) {
        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new IOException("linked directory");
        foreach (string f in Directory.GetFiles(dir))
            if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0) yield return f;
        foreach (string sub in Directory.GetDirectories(dir))
            foreach (string f in Files(sub)) yield return f;
    }

    void Stage(string file, byte[] data) {
        Private(file);
        string temp = file + suffix;
        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) {
            staged.Add(file, temp);
            output.Write(data, 0, data.Length);
            output.Flush(true);
        }
    }

    void Bundle(string file, byte[] data, string text, int pos) {
        string prefix = name + "\0\x10sha1\0";
        while (pos >= 0) {
            Require(pos >= prefix.Length && pos + 56 <= data.Length &&
                String.CompareOrdinal(text, pos-prefix.Length, prefix, 0, prefix.Length) == 0 &&
                String.CompareOrdinal(text, pos+20, "\x09size\0", 0, 6) == 0 &&
                BitConverter.ToInt64(data, pos+26) == before.Length &&
                String.CompareOrdinal(text, pos+34, "\x09originalSize\0", 0, 14) == 0 &&
                BitConverter.ToInt64(data, pos+48) == originalSize, "unexpected bundle entry");
            newHash.CopyTo(data, pos);
            BitConverter.GetBytes((long)after.Length).CopyTo(data, pos+26);
            references++;
            pos = text.IndexOf(Latin.GetString(oldHash), pos+20, StringComparison.Ordinal);
        }
        Stage(file, data);
    }

    void Catalog(string file, byte[] data, string text, int pos) {
        int count = BitConverter.ToInt32(data,572);
        int links = BitConverter.ToInt32(data,576);
        Require(count > 0 && links >= 0 && data.Length == 580 + 36L*count + 60L*links &&
            pos >= 580 && (pos-580)%36 == 0 && pos < 580 + 36*count &&
            text.LastIndexOf(Latin.GetString(oldHash), StringComparison.Ordinal) == pos &&
            !text.Contains(Latin.GetString(newHash)), "catalog references");
        int offset = BitConverter.ToInt32(data,pos+20);
        int number = BitConverter.ToInt32(data,pos+32);
        Require(number > 0 && number < 100 && BitConverter.ToInt32(data,pos+24) == before.Length, "CAS record");
        string cas = Path.Combine(Path.GetDirectoryName(file), "cas_" + number.ToString("D2") + ".cas");
        Private(cas);
        var records = new List<int>();
        for (int r = 580; r < 580 + 36*count; r += 36)
            if (BitConverter.ToInt32(data,r+32) == number) records.Add(r);
        int end = 0;
        foreach (int r in records.OrderBy(r => BitConverter.ToInt32(data,r+20))) {
            int size = BitConverter.ToInt32(data,r+24);
            Require(BitConverter.ToInt32(data,r+20) == end && size > 0 &&
                BitConverter.ToInt32(data,r+28) == 0, "non-contiguous archive");
            if (end > offset) BitConverter.GetBytes(checked(end+after.Length-before.Length)).CopyTo(data,r+20);
            end = checked(end+size);
        }
        Require(end == new FileInfo(cas).Length && end < 512*1024*1024, "archive size");
        // Keep the original open while validating and staging. Stream both
        // unchanged ranges instead of allocating two whole CAS archives.
        string temp = cas + suffix;
        using (var input = File.OpenRead(cas)) {
            input.Position = offset;
            byte[] check = new BinaryReader(input).ReadBytes(before.Length);
            Require(check.SequenceEqual(before), "old CAS bytes");
            input.Position = 0;
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) {
                staged.Add(cas, temp);
                byte[] buffer = new byte[1024 * 1024];
                while (input.Position < offset) {
                    int n = input.Read(buffer, 0, Math.Min(buffer.Length, offset - (int)input.Position));
                    if (n == 0) throw new EndOfStreamException();
                    output.Write(buffer, 0, n);
                }
                input.Position += before.Length;
                output.Write(after, 0, after.Length);
                input.CopyTo(output, buffer.Length);
                Require(output.Length == end + after.Length - before.Length, "changed CAS length");
                output.Flush(true);
            }
        }
        newHash.CopyTo(data,pos);
        BitConverter.GetBytes(after.Length).CopyTo(data,pos+24);
        Stage(file,data);
        copies++;
    }

    void Update(string profile, string key) {
        var root = new DirectoryInfo(Path.GetFullPath(profile));
        if (!(root.Parent.Name == "ModData" && root.Name.StartsWith("BF1_Extra", StringComparison.Ordinal) &&
            (root.Attributes & FileAttributes.ReparsePoint) == 0 &&
            (root.Parent.Attributes & FileAttributes.ReparsePoint) == 0)) throw new IOException("profile path");
        string patch = Path.Combine(root.FullName,"Patch");
        Require(File.Exists(Path.Combine(patch,"layout.toc")), "missing layout");
        // Search the binary digest directly, without expanding every bundle
        // into a UTF-16 string. Only decode files that actually contain it.
        int[] skip = Enumerable.Repeat(20, 256).ToArray();
        for (int i = 0; i < 19; i++) skip[oldHash[i]] = 19-i;
        foreach (string file in Files(patch)) {
            bool catalog = Path.GetFileName(file) == "cas.cat";
            if (!catalog && Path.GetExtension(file) != ".sb") continue;
            byte[] data = File.ReadAllBytes(file);
            int pos = 0;
            while (pos <= data.Length-20) {
                int i = 19;
                while (i >= 0 && data[pos+i] == oldHash[i]) i--;
                if (i < 0) break;
                pos += skip[data[pos+19]];
            }
            if (pos > data.Length-20) continue;
            string text = Latin.GetString(data);
            if (catalog) Catalog(file,data,text,pos);
            else Bundle(file,data,text,pos);
        }
        Require(copies > 0 && references > 0, "resource not active");
        // An interrupted commit must never pass the installer's reuse check.
        Require(Path.GetFileName(key) == "Profile-" + root.Name + ".key" &&
            Path.GetDirectoryName(Path.GetFullPath(key)) == AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), "profile key");
        Private(key);
        File.Delete(key);
        var done = new Stack<string>();
        try {
            foreach (var pair in staged) {
                File.Replace(pair.Value, pair.Key, pair.Value + ".bak");
                done.Push(pair.Key);
            }
        } catch {
            while (done.Count > 0) {
                string path = done.Pop();
                File.Replace(staged[path]+".bak", path, null);
            }
            throw;
        }
        foreach (string temp in staged.Values) File.Delete(temp+".bak");
        Console.WriteLine("partial install: {0}, {1} CAS, {2} bundle entries", name,copies,references);
    }

    static int Main(string[] args) {
        var job = new FastProfile();
        try {
            job.Compare(args[0],args[1]);
            // Juggernaut.Current reads base data only for EBX names also
            // present in its output (registries, teams, prefab and soldier).
            if (args[2] == "--independent") {
                var other = new Mod(args[3]);
                string header = Latin.GetString(other.Bytes, 0, other.Table);
                return header.IndexOf(job.name + "\0", StringComparison.OrdinalIgnoreCase) < 0 ? 0 : 1;
            }
            job.Update(args[2],args[3]);
            return 0;
        } catch (InvalidDataException e) {
            Console.WriteLine("Full install required: " + e.Message);
            return 1;
        } catch (Exception e) {
            Console.WriteLine("Partial install stopped: " + e.Message);
            return 2;
        } finally {
            foreach (string temp in job.staged.Values) if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
