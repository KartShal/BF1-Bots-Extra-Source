// Read-only: compares the binary layout (type table, object order, sections) of every EBX in an .fbmod
// with the game's original. Usage: StructDiff.exe <frostyEditorDir> <gameDir> <mod.fbmod>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Managers;

namespace StructDiff {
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
    static void Load(string game) {
        Logger logger = new Logger();
        App.Logger = logger;
        App.PluginManager = new PluginManager(logger, PluginManagerType.Editor);
        ProfilesLibrary.Initialize(App.PluginManager.Profiles);
        if (!ProfilesLibrary.Initialize("bf1")) throw new InvalidDataException("BF1 profile did not load");
        File.WriteAllText("scan-config.json", "{}");
        Config.Load("scan-config.json");
        App.FileSystem = new FileSystem(game);
        foreach (var source in ProfilesLibrary.Sources) App.FileSystem.AddSource(source.Path, source.SubDirs);
        App.FileSystem.Initialize();
        App.ResourceManager = new ResourceManager(App.FileSystem);
        App.ResourceManager.SetLogger(logger);
        App.ResourceManager.Initialize();
        App.AssetManager = new AssetManager(App.FileSystem, App.ResourceManager);
        TypeLibrary.Initialize();
        App.AssetManager.SetLogger(logger);
        App.AssetManager.Initialize(true);
    }

    sealed class Layout {
        public int Length;
        public Dictionary<string, int> Classes = new Dictionary<string, int>();
        public List<string> Instances = new List<string>();
        public Dictionary<string, string> Sections = new Dictionary<string, string>();
    }

    static object Private(object o, string name) { return typeof(EbxReader).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }

    static Layout Read(byte[] data) {
        var layout = new Layout { Length = data.Length };
        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), App.FileSystem)) {
            reader.ReadAsset<EbxAsset>();
            IList classes = (IList)Private(reader, "classTypes"), fields = (IList)Private(reader, "fieldTypes"), instances = (IList)Private(reader, "instances");
            // Several types share a name ("array"), so whole descriptions are counted.
            foreach (dynamic c in classes) {
                var text = new StringBuilder();
                text.AppendFormat("{0} size={1} align={2} type={3}:", (string)c.Name, (int)c.Size, (int)c.Alignment, (int)c.Type);
                for (int i = 0; i < (int)c.FieldCount; i++) {
                    dynamic f = fields[(int)c.FieldIndex + i];
                    int reference = (int)f.ClassRef;
                    string target = reference > 0 && reference < classes.Count ? (string)((dynamic)classes[reference]).Name : "";
                    text.AppendFormat(" {0}@{1}/{2}{3}", (string)f.Name, (int)f.DataOffset, (int)f.Type, target.Length > 0 ? "<" + target + ">" : "");
                }
                string key = text.ToString();
                int n; layout.Classes.TryGetValue(key, out n); layout.Classes[key] = n + 1;
            }
            foreach (dynamic i in instances) {
                dynamic c = classes[(int)i.ClassRef];
                layout.Instances.Add((string)c.Name + "x" + (int)i.Count + ((bool)i.IsExported ? "*" : ""));
            }
            foreach (FieldInfo f in typeof(EbxReader).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)) {
                object v = f.GetValue(reader);
                if (v is ICollection) layout.Sections[f.Name] = ((ICollection)v).Count.ToString();
                else if (v is int || v is uint || v is ushort || v is long || v is bool) layout.Sections[f.Name] = v.ToString();
                else if (v != null && v.GetType().IsEnum) layout.Sections[f.Name] = v.ToString();
            }
        }
        return layout;
    }

    static readonly Dictionary<string, int> totals = new Dictionary<string, int>();
    static readonly Dictionary<string, string> examples = new Dictionary<string, string>();

    static void Note(string key, string example) {
        int n; totals.TryGetValue(key, out n); totals[key] = n + 1;
        if (!examples.ContainsKey(key)) examples[key] = example;
    }

    internal static void Run(string[] args) {
        Load(args[1]);
        FrostyMod mod = new FrostyMod(args[2]);
        var files = mod.Resources.Where(r => r.Type == ModResourceType.Ebx).ToList();
        foreach (var file in files) {
            EbxAssetEntry entry = App.AssetManager.GetEbxEntry(file.Name);
            // A file the mod adds has no game original; a handler resource (added text) holds no EBX.
            if (entry == null) { Note("file added by the mod (no game original)", file.Name); continue; }
            if (file.HasHandler) { Note("handler resource (not EBX)", file.Name); continue; }
            // A game asset the mod only adds to a bundle holds no data of its own.
            if (file.ResourceIndex < 0) { Note("bundle reference only (no data)", file.Name); continue; }
            byte[] original, changed;
            using (Stream s = App.AssetManager.GetEbxStream(entry))
            using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
            using (CasReader cas = new CasReader(new MemoryStream(mod.GetResourceData(file)))) changed = cas.Read();
            Layout a = Read(original), b = Read(changed);
            string where = entry.Filename;
            if (a.Length != b.Length) Note("file length differs", where + " " + a.Length + " -> " + b.Length);
            foreach (string name in a.Classes.Keys.Union(b.Classes.Keys)) {
                int x, y;
                a.Classes.TryGetValue(name, out x); b.Classes.TryGetValue(name, out y);
                string kind = name.Split(' ')[0];
                if (x > y) Note("type only in GAME file: " + kind, where + " " + name);
                if (y > x) Note("type only in MOD file: " + kind, where + " " + name);
            }
            if (!a.Instances.SequenceEqual(b.Instances)) {
                if (a.Instances.OrderBy(v => v).SequenceEqual(b.Instances.OrderBy(v => v))) Note("objects written in another order", where);
                else Note("object list differs", where + " " + a.Instances.Count + " -> " + b.Instances.Count);
            }
            foreach (string name in a.Sections.Keys) {
                string y;
                if (b.Sections.TryGetValue(name, out y) && y != a.Sections[name]) Note("section " + name, where + " " + a.Sections[name] + " -> " + y);
            }
        }
        Console.WriteLine("files: {0}", files.Count);
        foreach (var pair in totals.OrderByDescending(p => p.Value))
            Console.WriteLine("  {0,5}  {1}   e.g. {2}", pair.Value, pair.Key, examples[pair.Key]);
    }
}
}
