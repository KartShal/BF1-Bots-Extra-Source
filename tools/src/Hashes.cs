// Read-only: resolves Frostbite field-name hashes (djb2-xor: h = h*33 ^ c, seed 5381) against
// identifier-like ASCII strings found in the given files. Usage: Hashes.exe <hash,hash,...> <file> [file...]
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal static class Hashes {
    static int Hash(string s) { uint h = 5381; foreach (char c in s) h = unchecked(h * 33 ^ c); return unchecked((int)h); }
    static int Main(string[] args) {
        var want = new HashSet<int>();
        foreach (string t in args[0].Split(',')) want.Add(t.StartsWith("0x") ? unchecked((int)Convert.ToUInt32(t.Substring(2), 16)) : int.Parse(t));
        var found = new Dictionary<int, HashSet<string>>();
        for (int a = 1; a < args.Length; a++) {
            byte[] data = File.ReadAllBytes(args[a]);
            var sb = new StringBuilder();
            for (int i = 0; i <= data.Length; i++) {
                byte b = i < data.Length ? data[i] : (byte)0;
                bool ok = (b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') || (b >= '0' && b <= '9') || b == '_';
                if (ok) { sb.Append((char)b); continue; }
                if (sb.Length >= 2 && sb.Length <= 80) {
                    string s = sb.ToString();
                    int h = Hash(s);
                    if (want.Contains(h)) { if (!found.ContainsKey(h)) found[h] = new HashSet<string>(); found[h].Add(s); }
                }
                sb.Length = 0;
            }
        }
        foreach (int w in want) Console.WriteLine("{0} (0x{1:x8}) = {2}", w, w, found.ContainsKey(w) ? string.Join(" | ", new List<string>(found[w]).ToArray()) : "?");
        return 0;
    }
}
