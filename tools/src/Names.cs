// Read-only: finds the names behind field hashes by hashing every identifier-like string in some files.
// Usage: Names.exe <hash,hash,...> <file> [<file> ...]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal static class Names {
    static int Hash(string name) { uint h = 5381; foreach (char c in name) h = unchecked(h * 33 ^ c); return unchecked((int)h); }

    static void Main(string[] args) {
        var wanted = args[0].Split(',').Select(int.Parse).ToDictionary(h => h, h => new SortedSet<string>(StringComparer.Ordinal));
        foreach (string file in args.Skip(1)) {
            byte[] data = File.ReadAllBytes(file);
            var word = new StringBuilder();
            for (int i = 0; i <= data.Length; i++) {
                char c = i < data.Length ? (char)data[i] : '\0';
                if (c == '_' || (c < 128 && char.IsLetterOrDigit(c))) { word.Append(c); continue; }
                if (word.Length > 1 && word.Length < 64) {
                    string text = word.ToString();
                    foreach (string candidate in new[] { text, "Is" + text, "Has" + text, "On" + text, "Out" + text }) {
                        SortedSet<string> found;
                        if (wanted.TryGetValue(Hash(candidate), out found)) found.Add(candidate);
                    }
                }
                word.Length = 0;
            }
        }
        foreach (var pair in wanted) Console.WriteLine("{0}: {1}", pair.Key, pair.Value.Count == 0 ? "(unknown)" : string.Join(", ", pair.Value.Take(6).ToArray()));
    }
}
