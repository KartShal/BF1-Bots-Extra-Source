# План: варианты оружия из кампании в сетевых наборах

Что выяснено (данные игры, 10 декабря, см. `docs/WEAPONS.md`):
- Варианты кампании это разблокировки `SoldierWeaponUnlockAsset` того же чертежа, что и сетевые. Глушитель, очереди и прицел сидят в их собственном `Customization` (пакет насадок выбран по умолчанию), так что разблокировка самодостаточна, как сетевая.
- В меню снаряжения сети их нет: их не перечисляет ни один набор класса. Подписи (`UnlockUserData`) у них нет; как меню покажет такой вариант, проверит только игра.
- Набор класса `Gameplay/Kits/<страна><класс>` (`VeniceSoldierCustomizationAsset`) держит списки `CustomizationUnlockParts`: `ID_M_SOLDIER_PRIMARY` (основное) и `ID_M_SOLDIER_SECONDARY` (пистолет). Наши моды меняют только 60 элитных наборов; 84 обычных (12 стран × Assault, Medic, Support, Scout, Tanker, Pilot, Cavalry) не трогает никто.
- Дописывать в такой список в исходных байтах уже умеет `tools/src/ExportEliteSwap.cs` (мод `BF1-Elite-Swap.fbmod` в работе).

Решение: инструмент `ExportVariants.cs` дописывает в конец списков основного и запасного оружия каждого из 84 обычных наборов те варианты кампании, чьё оружие (`NonStreamedBlueprint`) в этом списке уже есть. Выбор по умолчанию и прежние места не меняются. Мод `BF1-Campaign-Variants.fbmod`, проба через `test-trial.ps1 -Trial variants`. В меню `START.bat` добавлять после проверки в игре.

Варианты (9; MP 18 и M1912/P.16 очередями оказались уже в сетевых наборах штурмовика):
| Вариант | Разблокировка |
|---|---|
| M1903 с глушителем | `Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPSilencer` |
| M1903 с прицелом кампании | `Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPScope` |
| SMLE с прицелом кампании | `Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/U_LeeEnfieldSMLE_Wep_SPScope` |
| Gewehr 98 дальнобойная | `Gameplay/Weapons/SingleAction/Gewehr98/U_Gewehr98_Wep_SPLongRange` |
| Martini-Henry дальнобойная | `Gameplay/Weapons/SingleAction/MartiniHenry/U_MartiniHenry_Wep_SPLongRange` |
| Gewehr M.95 дальнобойная | `Gameplay/Weapons/SingleAction/SteyrManM1895/U_SteyrManM1895_Wep_SPLongRange` |
| C96 с глушителем | `Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_SPpickup` |
| C96 «герой» | `Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_Hero` |
| Automatico очередями | `Gameplay/Weapons/SMG/BerettaM1918/U_BerettaM1918_Wep_Burst` |

## [x] 1. Инструмент ExportVariants
- Файл: `tools/src/ExportVariants.cs` (создать).
- Шаги:
  1) Скопировать `tools/src/ExportEliteSwap.cs` целиком в `tools/src/ExportVariants.cs`.
  2) Заменить первые 4 строки комментария на:
     ```csharp
     // Campaign-only weapon variants (silencers, burst fire, campaign scopes) in the multiplayer class kits: each variant
     // is added at the end of the primary and secondary lists of every normal kit (12 factions x Assault, Medic, Support,
     // Scout, Tanker, Pilot, Cavalry) whose list already holds a variant of the same weapon. Elite kits are not touched.
     // Existing entries keep their places, so the default choice stays. In the ORIGINAL bytes of the kits. Usage:
     //   ExportVariants.exe <frostyEditorDir> <gameDir> <out.fbmod> [earlier.fbmod ...]
     ```
  3) `namespace ExportEliteSwap {` → `namespace ExportVariants {`.
  4) В класс `Tool` удалить: поле `Secondary`, массив `Pool`, метод `OwnPrimary` и весь метод `Run`. Всё остальное (классы `Ebx`, `Built`, методы `Load`, `Get`, `Set`, `Exported`, `Id`, `IndexOf`, `Replace`, `Current`, `Read`, `Values`, `Walk`, `Matches`, `Single`, `Links`) оставить без изменений.
  5) На место удалённого вставить:
     ```csharp
     static readonly string[] Variants = {
         "Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPSilencer",
         "Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPScope",
         "Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/U_LeeEnfieldSMLE_Wep_SPScope",
         "Gameplay/Weapons/SingleAction/Gewehr98/U_Gewehr98_Wep_SPLongRange",
         "Gameplay/Weapons/SingleAction/MartiniHenry/U_MartiniHenry_Wep_SPLongRange",
         "Gameplay/Weapons/SingleAction/SteyrManM1895/U_SteyrManM1895_Wep_SPLongRange",
         "Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_SPpickup",
         "Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_Hero",
         "Gameplay/Weapons/SMG/MP18/U_MP18_Wep_Burst",
         "Gameplay/Weapons/SMG/BerettaM1918/U_BerettaM1918_Wep_Burst",
         "Gameplay/Weapons/VehicleKits/SteyrM1912_P16/U_SteyrM1912_P16_Wep_Burst" };

     static readonly string[] Slots = { "ID_M_SOLDIER_PRIMARY", "ID_M_SOLDIER_SECONDARY" };

     // The weapon file an unlock gives (its NonStreamedBlueprint); Guid.Empty for other unlocks.
     static Guid WeaponOf(AssetManager am, Guid unlockFile, Dictionary<Guid, Guid> cache) {
         Guid weapon;
         if (cache.TryGetValue(unlockFile, out weapon)) return weapon;
         weapon = Guid.Empty;
         EbxAssetEntry e = am.GetEbxEntry(unlockFile);
         if (e != null && e.Type == "SoldierWeaponUnlockAsset") {
             PointerRef p = (PointerRef)Get(am.GetEbx(e).RootObject, "NonStreamedBlueprint");
             if (p.Type == PointerRefType.External) weapon = p.External.FileGuid;
         }
         cache[unlockFile] = weapon;
         return weapon;
     }

     static string Short(AssetManager am, PointerRef p) { EbxAssetEntry e = am.GetEbxEntry(p.External.FileGuid); return e == null ? "?" : e.Filename; }

     internal static void Run(string[] args) {
         Load(args[1]);
         AssetManager am = App.AssetManager;
         string path = Path.GetFullPath(args[2]);
         var names = args.Skip(3).Select(Path.GetFileName).ToList();
         var bases = args.Skip(3).Select(f => new FrostyMod(Path.GetFullPath(f))).ToList();
         var cache = new Dictionary<Guid, Guid>();

         // each variant: its file, the id of its root object, the weapon it gives
         var variants = new List<Tuple<EbxAssetEntry, Guid, Guid>>();
         foreach (string name in Variants) {
             EbxAssetEntry e = am.GetEbxEntry(name);
             Need(e != null && e.Type == "SoldierWeaponUnlockAsset", "variant not found: " + name);
             Guid weapon = WeaponOf(am, e.Guid, cache);
             Need(weapon != Guid.Empty, name + ": gives no weapon");
             variants.Add(Tuple.Create(e, Id(am.GetEbx(e).RootObject), weapon));
         }
         var placed = variants.ToDictionary(v => v.Item1.Filename, v => 0);

         var kitRule = new System.Text.RegularExpressions.Regex("^Gameplay/Kits/(USA|UK|UKM|UKG|RUS|OTT|OTM|ITA|GER|FRA|BOL|AHU)(Assault|Medic|Support|Scout|Tanker|Pilot|Cavalry)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
         var kits = am.EnumerateEbx().Where(e => e.Type == "VeniceSoldierCustomizationAsset" && kitRule.IsMatch(e.Name)).OrderBy(e => e.Name).ToList();
         Need(kits.Count == 84, "expected 84 class kits, found " + kits.Count);

         var files = new List<Built>();
         foreach (EbxAssetEntry kit in kits) {
             byte[] original = Current(kit, bases, names);
             EbxAsset before = Read(original);
             Ebx file = new Ebx(original);
             List<object> objects = before.Objects.ToList();
             var planned = new Dictionary<int, List<string>>();   // index of the changed part -> its list afterwards

             foreach (string slot in Slots) {
                 var parts = objects.Where(o => o.GetType().Name == "CustomizationUnlockParts" && Convert.ToString(Get(o, "UICategorySid")) == slot).ToList();
                 Need(parts.Count == 1, kit.Name + ": expected one " + slot + " part, found " + parts.Count);
                 IList options = (IList)Get(parts[0], "SelectableUnlocks");
                 var current = new List<uint>();
                 var have = new List<string>();
                 var weapons = new HashSet<Guid>();
                 foreach (object o in options) {
                     PointerRef p = (PointerRef)o;
                     Need(p.Type == PointerRefType.External, kit.Name + ": a list entry is not an external reference");
                     current.Add(Ebx.External(file.Import(p.External.FileGuid, p.External.ClassGuid)));
                     have.Add(Short(am, p));
                     weapons.Add(WeaponOf(am, p.External.FileGuid, cache));
                 }
                 var add = variants.Where(v => weapons.Contains(v.Item3) && !have.Contains(v.Item1.Filename)).ToList();
                 if (add.Count == 0) continue;

                 var found = new List<int>();
                 for (int i = 0; i < file.Arrays.Count; i++) {
                     if (file.Arrays[i][1] != current.Count) continue;
                     try { var e = file.Elements(i, 4); if (Enumerable.Range(0, e.Count).All(k => BitConverter.ToUInt32(e[k], 0) == current[k])) found.Add(i); } catch (Exception) { }
                 }
                 Need(found.Count == 1, kit.Name + ": expected one stored " + slot + " list, found " + found.Count);

                 var order = new List<uint>(current);
                 var finalNames = new List<string>(have);
                 foreach (var v in add) {
                     order.Add(Ebx.External(file.Import(v.Item1.Guid, v.Item2)));
                     finalNames.Add(v.Item1.Filename);
                     placed[v.Item1.Filename]++;
                 }
                 file.Replace(found[0], order.Select(v => BitConverter.GetBytes(v)).ToList());
                 planned[objects.FindIndex(o => Object.ReferenceEquals(o, parts[0]))] = finalNames;
             }
             if (planned.Count == 0) { Console.WriteLine("  {0}: nothing to add", kit.Filename); continue; }
             byte[] patched = file.Save();

             // nothing but those lists changed, and they read as planned
             EbxAsset result = Read(patched);
             List<object> after = result.Objects.ToList();
             Need(after.Count == objects.Count, kit.Name + ": object count changed");
             var prefixes = planned.Keys.Select(i => "o" + i + ".SelectableUnlocks[").ToList();
             Dictionary<string, string> was = Values(before), now = Values(result);
             var changed = was.Keys.Where(k => !now.ContainsKey(k) || now[k] != was[k]).Concat(now.Keys.Where(k => !was.ContainsKey(k))).ToList();
             var outside = changed.FirstOrDefault(k => !prefixes.Any(p => k.StartsWith(p)));
             Need(outside == null, kit.Name + ": a value outside the changed lists changed: " + outside);
             foreach (var kv in planned) {
                 object a = after[kv.Key], b = objects[kv.Key];
                 Need(Convert.ToString(Get(a, "UICategorySid")) == Convert.ToString(Get(b, "UICategorySid")), kit.Name + ": a changed part moved");
                 var list = ((IList)Get(a, "SelectableUnlocks")).Cast<PointerRef>().Select(p => Short(am, p)).ToList();
                 Need(list.SequenceEqual(kv.Value), kit.Name + ": the list does not read as planned: " + string.Join(",", list.ToArray()));
                 Need(Convert.ToInt32(Get(a, "DefaultSelectionIndex")) == Convert.ToInt32(Get(b, "DefaultSelectionIndex")), kit.Name + ": default choice changed");
                 Console.WriteLine("  {0} {1}: +{2}", kit.Filename, Get(a, "UICategorySid"), string.Join(", ", kv.Value.Skip(((IList)Get(b, "SelectableUnlocks")).Count).ToArray()));
             }
             files.Add(new Built { Entry = kit, Patched = patched, Asset = result, File = result.FileGuid });
         }
         foreach (var kv in placed) { Need(kv.Value > 0, kv.Key + ": no kit carries this weapon"); Console.WriteLine("{0}: {1} lists", kv.Key, kv.Value); }

         foreach (Built b in files) am.ModifyEbx(b.Entry.Name, b.Asset);
         ModSettings settings = new ModSettings { Title = "BF1 Campaign Variants", Author = "local", Category = "Gameplay", Version = "1.0",
             Description = "Campaign-only weapon variants (silencers, burst fire, campaign scopes) in the multiplayer class kits." };
         new FrostyProject().WriteToMod(path, settings, false, CancellationToken.None);
         Replace(path, files);

         FrostyMod mod = new FrostyMod(path);
         var stored = mod.Resources.Where(r => r.Type != ModResourceType.Embedded).ToList();
         Need(stored.Count == files.Count, "mod holds unexpected resources: " + stored.Count);
         foreach (Built b in files) {
             var held = stored.Single(r => String.Equals(r.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase));
             byte[] blob = mod.GetResourceData(held);
             using (CasReader cas = new CasReader(new MemoryStream(blob))) Need(cas.Read().SequenceEqual(b.Patched), "stored bytes differ for " + b.Entry.Name);
             Need(held.Sha1 == Utils.GenerateSha1(blob) && held.Size == b.Patched.Length, "resource record is wrong for " + b.Entry.Name);
         }
         Console.WriteLine("verified {0}: {1} kits, {2} bytes", Path.GetFileName(path), files.Count, new FileInfo(path).Length);
     }
     ```
- Не трогать: `ExportEliteSwap.cs` и остальные файлы.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1` → последняя строка `compiled 50, failed:` (после `failed:` пусто).
- Готово, когда: сборка прошла, `<run>\ExportVariants.exe` появился.

## [x] 2. Сделать мод и проверить
- Поправка архитектора после первого запуска: из `Variants` убраны `U_MP18_Wep_Burst` и `U_SteyrM1912_P16_Wep_Burst` (уже в сетевых наборах, инструмент падал на «no kit carries»); разблокировки `*_SI` (особые винтовки в конце каждого списка) больше не учитываются при сопоставлении, иначе снайперские варианты попадали танкисту и пилоту.
- Файлы: `BF1-Bots-Extra/files/mods/BF1-Campaign-Variants.fbmod` (создать запуском).
- Шаги (из папки `<run>`, `$G` = папка игры, `$M` = полный путь к `BF1-Bots-Extra\files\mods` репозитория):
  1) `.\ExportVariants.exe <run> $G "$M\BF1-Campaign-Variants.fbmod"` → в конце 9 строк `U_...: N lists` (каждое N > 0) и `verified BF1-Campaign-Variants.fbmod: ... kits`.
  2) `.\StructDiff.exe <run> $G "$M\BF1-Campaign-Variants.fbmod"` → привести итог (без ошибок строения).
  3) `.\ModList.exe <run> "$M\BF1-Campaign-Variants.fbmod"` → только файлы `Gameplay/Kits/...`.
- Не трогать: другие моды, папку игры.
- Готово, когда: все три команды прошли; в отчёте привести строки `U_...: N lists`, строку `verified`, итог StructDiff и число файлов в ModList.

## [x] 3. Проба в отдельном профиле (DryRun не прогнан: на этом ПК нет menu.ini)
- Файл: `tools/scripts/test-trial.ps1` (изменить).
- Шаги:
  1) В шапку после строки про `-Trial supertank` добавить:
     `#   -Trial variants   campaign weapon variants in the class kits      (BF1_test_variants.bat)`
  2) `[ValidateSet('behemoth', 'supertank')]` → `[ValidateSet('behemoth', 'supertank', 'variants')]`.
  3) В хеш-таблицу `$mods` добавить элемент: `variants = @('BF1-Campaign-Variants.fbmod')`.
- Не трогать: остальную логику скрипта.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial variants -DryRun` → строка `check ok`; затем `Invoke-ScriptAnalyzer -Path tools\scripts\test-trial.ps1 -Severity Error,Warning` → без новых замечаний.
- Готово, когда: обе проверки прошли.

## После задач (делает архитектор)
- Проверить diff и вывод, закоммитить, дописать `docs/NOTES.md` и `docs/WEAPONS.md`.
- Пользователь проверяет в игре: `test-trial.ps1 -Trial variants` (от администратора). Смотреть: видны ли варианты в меню снаряжения разведчика, штурмовика, в пистолетах; есть ли у них название и значок; стреляет ли M1903 с глушителем тихо, MP 18 очередями; не падает ли меню. До этого — «не проверено в игре».
