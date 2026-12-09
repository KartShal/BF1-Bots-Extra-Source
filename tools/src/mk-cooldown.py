import io,re,sys
src=io.open(r'C:/Users/User/Downloads/BF1-More-Vehicles/tool/src/ExportAmmo.cs',encoding='utf-8-sig').read()
def rep(old,new,count=1):
    global src
    assert src.count(old)==count,(old,src.count(old))
    src=src.replace(old,new)
start=src.index('// Builds the unlimited'); end=src.index('using System;')
src=src[:start]+'''// Builds the grenade/gadget cooldown mods by changing only a few values inside the ORIGINAL bytes of each file.
// Usage: ExportCooldown.exe <frostyEditorDir> <gameDir> <outputDir> only|guns
//   only: grenades and gadgets refill by themselves after a timer; guns stay as in the game.
//   guns: the same, plus unlimited reserve magazines (-1) for every other soldier weapon.
// Game files are only read. The .fbmod is verified by reading it back.
'''+src[end:]
rep('namespace ExportAmmoInf {','namespace ExportCooldown {')
rep('    const int Magazines = -1;\n','''    // Timers shorter than this are the pace of an ammo crate, not a cooldown.
    const float ShortDelay = 15f, Cooldown = 30f;
    static bool guns;
''')
a=src.index('    static Weapon Patch('); b=src.index('    static int IndexOf(')
patch='''    static bool IsGadget(string name) {
        string n = name.ToLowerInvariant();
        if (n.Contains("/melee/")) return false;
        return n.Contains("/gadgets/") || n.EndsWith("/martinigrenadelauncher");
    }

    static object Get(object o, string name) {
        PropertyInfo p = o.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(o, null);
    }

    // The values this block must get; empty when it stays as it is.
    static Dictionary<string, object> Wanted(object holder, bool gadget) {
        var change = new Dictionary<string, object>();
        if (Count(holder) <= 0) return change;
        if (!gadget) {
            if (guns) change["NumberOfMagazines"] = -1;
            return change;
        }
        if (Get(holder, "AutoReplenishDelay") == null) return change;   // magazine modifiers keep the game's counts
        bool self = (bool)Get(holder, "AutoReplenishMagazine");
        int passive = Convert.ToInt32(Get(holder, "AutoReplenishMagazinesForPassiveReplenish"));
        if (self && passive == -1) return change;                       // already refills by itself (syringe, mortar...)
        float delay = Convert.ToSingle(Get(holder, "AutoReplenishDelay"));
        if (!self) change["AutoReplenishMagazine"] = true;
        if (passive != -1) change["AutoReplenishMagazinesForPassiveReplenish"] = -1;
        if (delay < ShortDelay) change["AutoReplenishDelay"] = Cooldown;
        return change;
    }

    static byte[] Bytes(object v) {
        if (v is bool) return new[] { (byte)((bool)v ? 1 : 0) };
        if (v is float) return BitConverter.GetBytes((float)v);
        return BitConverter.GetBytes((int)v);
    }

    static Weapon Patch(EbxAssetEntry entry, Dictionary<string, int> totals, List<string> report) {
        byte[] original;
        using (Stream s = App.AssetManager.GetEbxStream(entry))
        using (MemoryStream copy = new MemoryStream()) { s.CopyTo(copy); original = copy.ToArray(); }
        IList classes, fields;
        EbxAsset asset = Parse(original, out classes, out fields);
        List<object> holders = Holders(asset).ToList();
        bool gadget = IsGadget(entry.Name);
        var wanted = holders.Select(h => Wanted(h, gadget)).ToList();
        if (!wanted.Any(w => w.Count > 0)) return null;

        byte[] patched = (byte[])original.Clone();
        var written = new HashSet<int>();   // every byte that may differ
        var starts = new HashSet<int>();
        foreach (var byType in holders.GroupBy(h => h.GetType().Name)) {
            object type = classes.Cast<object>().FirstOrDefault(c => (string)((dynamic)c).Name == byType.Key);
            Need(type != null, "no type description for " + byType.Key + " in " + entry.Name);
            var groups = byType.GroupBy(h => {
                var sig = Signature(h, type, fields);
                return string.Join(";", sig.Select(x => x.Offset + ":" + BitConverter.ToString(x.Value)).ToArray());
            });
            foreach (var group in groups) {
                var targets = new HashSet<int>(group.Select(h => Enumerable.Range(0, holders.Count).First(i => Object.ReferenceEquals(holders[i], h))));
                Dictionary<string, object> change = wanted[targets.First()];
                if (change.Count == 0) continue;
                List<Slot> slots = Signature(group.First(), type, fields);
                Slot magazines = slots.Single(x => x.Name == "NumberOfMagazines");
                // Several places can look alike, so try each one and see which block really changes.
                var hit = new HashSet<int>();
                foreach (int place in Find(original, slots)) {
                    int index = Probe(original, holders, place + magazines.Offset);
                    if (!targets.Contains(index)) continue;
                    Need(hit.Add(index), "one block answers to two places in " + entry.Name);
                    Need(starts.Add(place), "two blocks resolved to the same place in " + entry.Name);
                    foreach (var pair in change) {
                        Slot slot = slots.Single(x => x.Name == pair.Key);
                        byte[] value = Bytes(pair.Value);
                        Need(value.Length == slot.Value.Length, "unexpected size of " + pair.Key + " in " + entry.Name);
                        value.CopyTo(patched, place + slot.Offset);
                        for (int i = 0; i < value.Length; i++) written.Add(place + slot.Offset + i);
                        int n; totals.TryGetValue(pair.Key, out n); totals[pair.Key] = n + 1;
                    }
                }
                Need(hit.Count == targets.Count, string.Format("{0}: found {1} of {2} blocks of {3}", entry.Name, hit.Count, targets.Count, byType.Key));
            }
        }

        IList unused1, unused2;
        EbxAsset result = Parse(patched, out unused1, out unused2);
        List<object> after = Holders(result).ToList();
        Need(after.Count == holders.Count, "block count changed in " + entry.Name);
        string[] plain = { "MagazineCapacity", "NumberOfMagazines", "AutoReplenishDelay", "AutoReplenishSpeedupFactor", "AutoReplenishMagazinesForPassiveReplenish",
            "AutoReplenishMagazine", "AutoReplenishWhenInactive", "AmmoBagPickupDelayMultiplier", "AutoReplenishSuppressionFactor", "AmmoBagPickupAmount" };
        for (int i = 0; i < holders.Count; i++)
            foreach (string name in plain) {
                object before = Get(holders[i], name), now = Get(after[i], name), set;
                object expected = wanted[i].TryGetValue(name, out set) ? set : before;
                Need(Object.Equals(Convert.ToString(expected), Convert.ToString(now)), "wrong value of " + name + " in " + entry.Name);
            }
        for (int i = 0; i < original.Length; i++)
            Need(original[i] == patched[i] || written.Contains(i), "unexpected byte change in " + entry.Name);
        if (gadget)
            for (int i = 0; i < holders.Count; i++)
                if (Get(after[i], "AutoReplenishDelay") != null && Count(after[i]) > 0)
                    report.Add(string.Format("  {0}: count {1}, refill {2} s{3}", entry.Name.Split('/').Last(), Count(after[i]), Get(after[i], "AutoReplenishDelay"), wanted[i].Count > 0 ? "" : " (game's own)"));
        return new Weapon { Entry = entry, Patched = patched, Asset = result, File = result.FileGuid };
    }

'''
src=src[:a]+patch+src[b:]
a=src.index('    internal static void Run(string[] args) {'); b=src.index('        foreach (Weapon w in weapons) am.ModifyEbx')
src=src[:a]+'''    internal static void Run(string[] args) {
        Load(args[1]);
        AssetManager am = App.AssetManager;
        Need(args[3] == "only" || args[3] == "guns", "mode must be only or guns");
        guns = args[3] == "guns";
        string modName = guns ? "BF1-Unlimited-Ammo-Cooldown.fbmod" : "BF1-Cooldown.fbmod";
        string path = Path.Combine(Directory.CreateDirectory(args[2]).FullName, modName);
        // The medic's rifle grenades keep their ammo in separate firing files.
        var rifle = new[] { "frag", "he", "smoke" }.Select(x => "gameplay/gadgets/medic/riflelauncher/" + x + "_firing").ToList();
        var entries = am.EnumerateEbx().Where(e => (e.Type == "SoldierWeaponBlueprint" && !e.Name.ToLowerInvariant().Contains("/sp/"))
            || rifle.Contains(e.Name.ToLowerInvariant())).OrderBy(e => e.Name).ToList();
        var weapons = new List<Weapon>();
        var totals = new Dictionary<string, int>();
        var problems = new List<string>();
        var report = new List<string>();
        foreach (EbxAssetEntry entry in entries) {
            try { Weapon w = Patch(entry, totals, report); if (w != null) weapons.Add(w); }
            catch (InvalidDataException e) { problems.Add(e.Message); }
        }
        Console.WriteLine("files: {0}, patched: {1}, gadgets among them: {2}, problems: {3}", entries.Count, weapons.Count, weapons.Count(w => IsGadget(w.Entry.Name)), problems.Count);
        foreach (var pair in totals) Console.WriteLine("  {0} changed {1} times", pair.Key, pair.Value);
        foreach (string line in report.Distinct()) Console.WriteLine(line);
        foreach (string problem in problems.Take(12)) Console.WriteLine("  problem: " + problem);
        Need(problems.Count == 0, "some files could not be patched exactly");

'''+src[b:]
a=src.index('        ModSettings settings = new ModSettings'); b=src.index('        new FrostyProject()')
src=src[:a]+'''        ModSettings settings = new ModSettings { Title = guns ? "BF1 Unlimited Ammo with Gadget Cooldown" : "BF1 Grenade and Gadget Cooldown", Author = "local", Category = "Gameplay",
            Version = "1.0", Description = "Grenades and gadgets keep the game's counts and refill by themselves after a timer." + (guns ? " Guns have unlimited reserve magazines." : "") + " Bots too." };
'''+src[b:]
rep('"verified {0}: {1} weapons, {2} bytes"','"verified {0}: {1} files, {2} bytes"')
io.open('ExportCooldown.cs','w',encoding='utf-8',newline='').write(src)
