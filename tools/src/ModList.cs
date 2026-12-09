// Read-only: lists every resource of an .fbmod (type, name, size, flags, added bundles).
// Usage: ModList.exe <frostyEditorDir> <mod.fbmod>
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Frosty.Core.Mod;
using FrostySdk.IO;

internal static class ModList {
    static string frosty;
    static int Main(string[] args) {
        frosty = args[0];
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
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
    sealed class L : FrostySdk.Interfaces.ILogger { public void Log(string t, params object[] a) { } public void LogWarning(string t, params object[] a) { } public void LogError(string t, params object[] a) { } }
    static int Run(string[] args) {
        Frosty.Core.App.Logger = new L();
        Frosty.Core.App.PluginManager = new Frosty.Core.PluginManager(new L(), Frosty.Core.PluginManagerType.Editor);
        FrostySdk.ProfilesLibrary.Initialize(Frosty.Core.App.PluginManager.Profiles);
        if (!FrostySdk.ProfilesLibrary.Initialize("bf1")) throw new Exception("profile");
        FrostyMod m = new FrostyMod(args[1]);
        Console.WriteLine("{0} v{1} by {2}: {3}", m.ModDetails.Title, m.ModDetails.Version, m.ModDetails.Author, m.ModDetails.Description);
        foreach (BaseModResource r in m.Resources.OrderBy(r => r.Type.ToString()).ThenBy(r => r.Name)) {
            string extra = "";
            foreach (PropertyInfo p in r.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
                if (p.Name == "Name" || p.Name == "Type" || p.Name == "Sha1" || p.Name == "UserData") continue;
                object v; try { v = p.GetValue(r, null); } catch { continue; }
                if (v is System.Collections.IEnumerable && !(v is string)) v = string.Join(",", ((System.Collections.IEnumerable)v).Cast<object>().Select(o => o.ToString()).Take(6));
                extra += " " + p.Name + "=" + v;
            }
            Console.WriteLine("{0,-9} {1}{2}", r.Type, r.Name, extra);
        }
        return 0;
    }
}
