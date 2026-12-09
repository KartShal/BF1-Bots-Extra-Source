// Read-only: byte diff of two .fbmod files resource by resource. Usage: ModDiff.exe <frostyEditorDir> <a.fbmod> <b.fbmod>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Frosty.Core.Mod;
using FrostySdk.IO;

internal static class ModDiff {
    static string frosty;
    static int Main(string[] args) {
        frosty = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            string name = new AssemblyName(e.Name).Name;
            if (name == "EbxClasses") return Assembly.LoadFrom(Path.Combine(frosty, "Profiles", "BF1SDK.dll"));
            foreach (string dir in new[] { frosty, Path.Combine(frosty, "ThirdParty"), Path.Combine(frosty, "Plugins") }) {
                string path = Path.Combine(dir, name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        return Run(args);
    }
    static byte[] Data(FrostyMod mod, BaseModResource r) {
        using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(r)))) return cas.Read();
    }
    sealed class L : FrostySdk.Interfaces.ILogger { public void Log(string t, params object[] a) { } public void LogWarning(string t, params object[] a) { } public void LogError(string t, params object[] a) { } }
    static int Run(string[] args) {
        Frosty.Core.App.Logger = new L();
        Frosty.Core.App.PluginManager = new Frosty.Core.PluginManager(new L(), Frosty.Core.PluginManagerType.Editor);
        FrostySdk.ProfilesLibrary.Initialize(Frosty.Core.App.PluginManager.Profiles);
        if (!FrostySdk.ProfilesLibrary.Initialize("bf1")) throw new Exception("profile");
        FrostyMod a = new FrostyMod(args[1]), b = new FrostyMod(args[2]);
        Console.WriteLine("A: {0} v{1}  B: {2} v{3}", a.ModDetails.Title, a.ModDetails.Version, b.ModDetails.Title, b.ModDetails.Version);
        var ra = a.Resources.Where(r => r.Type != ModResourceType.Embedded).ToDictionary(r => r.Name.ToLowerInvariant());
        var rb = b.Resources.Where(r => r.Type != ModResourceType.Embedded).ToDictionary(r => r.Name.ToLowerInvariant());
        Console.WriteLine("resources A {0}, B {1}, same names {2}", ra.Count, rb.Count, ra.Keys.Count(k => rb.ContainsKey(k)));
        int sameLen = 0, onlyExpected = 0; var pairs = new Dictionary<string, int>();
        foreach (var k in ra.Keys.Where(rb.ContainsKey)) {
            byte[] x = Data(a, ra[k]), y = Data(b, rb[k]);
            if (x.Length != y.Length) { Console.WriteLine("length differs: " + k); continue; }
            sameLen++;
            bool ok = true;
            for (int i = 0; i < x.Length; i += 4) {
                if (x[i] == y[i] && x[i + 1] == y[i + 1] && x[i + 2] == y[i + 2] && x[i + 3] == y[i + 3]) continue;
                if (i + 4 > x.Length) { ok = false; break; }
                string p = BitConverter.ToInt32(x, i) + "->" + BitConverter.ToInt32(y, i);
                int n; pairs.TryGetValue(p, out n); pairs[p] = n + 1;
                if (BitConverter.ToInt32(x, i) != 99 || BitConverter.ToInt32(y, i) != -1) ok = false;
            }
            if (x.Length % 4 != 0) for (int i = x.Length & ~3; i < x.Length; i++) if (x[i] != y[i]) ok = false;
            if (ok) onlyExpected++; else Console.WriteLine("unexpected change in " + k);
        }
        Console.WriteLine("same length: {0}, only 99 -> -1 at aligned int32 slots: {1}", sameLen, onlyExpected);
        foreach (var p in pairs) Console.WriteLine("  {0}: {1}", p.Key, p.Value);
        return 0;
    }
}
