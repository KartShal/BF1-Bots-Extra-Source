// Read-only string search. Usage: Strings.exe <regex> <file> [file...]
// Prints ASCII and UTF-16LE strings (length >= 4) that match the regex, with file offset.
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

internal static class Strings {
    static int Main(string[] args) {
        Console.OutputEncoding = new UTF8Encoding(false);
        Regex re = new Regex(args[0], RegexOptions.IgnoreCase);
        for (int a = 1; a < args.Length; a++) {
            string name = Path.GetFileName(args[a]);
            byte[] data = File.ReadAllBytes(args[a]);
            StringBuilder sb = new StringBuilder();
            int start = 0;
            for (int i = 0; i <= data.Length; i++) {
                byte b = i < data.Length ? data[i] : (byte)0;
                if (b >= 0x20 && b < 0x7f) { if (sb.Length == 0) start = i; sb.Append((char)b); continue; }
                if (sb.Length >= 4 && re.IsMatch(sb.ToString())) Console.WriteLine("{0} A {1:X8} {2}", name, start, Trim(sb.ToString()));
                sb.Length = 0;
            }
            for (int phase = 0; phase < 2; phase++) {
                sb.Length = 0;
                for (int i = phase; i + 1 <= data.Length; i += 2) {
                    char c = i + 1 < data.Length ? (char)(data[i] | data[i + 1] << 8) : '\0';
                    bool ok = (c >= 0x20 && c < 0x7f) || c == '∞' || (c >= 0x400 && c < 0x500) || (c >= 0x4e00 && c < 0x9fff);
                    if (ok) { if (sb.Length == 0) start = i; sb.Append(c); continue; }
                    if (sb.Length >= 4 && re.IsMatch(sb.ToString())) Console.WriteLine("{0} W {1:X8} {2}", name, start, Trim(sb.ToString()));
                    sb.Length = 0;
                }
            }
        }
        return 0;
    }
    static string Trim(string s) { return s.Length > 200 ? s.Substring(0, 200) + "..." : s; }
}
