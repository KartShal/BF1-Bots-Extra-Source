# План: проба своего оружия, копия C96 («C96 Особый»)

Что выяснено (11 декабря, данные игры):
- Копия оружия = два новых файла: чертёж `Gameplay/Weapons/SideArms/MauserC96/CustomC96` (копия `.../MauserC96`) и разблокировка `.../MauserC96/U_CustomC96` (копия `.../U_MauserC96`). В чертеже экспортируется только корневой объект, поэтому у копии меняются только GUID файла (байты 40..55 заголовка) и id корня. Оба файла кладутся в пакеты оригиналов (`AssetManager.AddEbx(name, asset, entry.Bundles.ToArray())`).
- Разблокировку перечисляют два сетевых реестра: `levels/frontend/soldierpresentationsublevel_networkregistry_Win32` и `gameplay/weapons/bundling/weaponsbundlecommon_networkregistry_Win32` (поле `Objects`, внешние ссылки). Чертёж в реестрах не стоит.
- Название в меню: `UI/Metadata/UIWeaponMetaData`, корень `Items` = 231 внутренний указатель на `UIWeaponDescription` (последняя группа объектов, не экспортируется, класс size 152 align 4). Внутренний указатель = номер объекта + 1. У объекта с выравниванием 4 поле с `DataOffset` X лежит на X-8 от начала его байтов. C96: объект 78, `Name=ID_P_WNAME_C96`, `ItemIds=[3705072255]`, `MagazineCapacity=10`, `RateOfFire=300`.
- Текст названия: `FsLocalizationStringDatabase.AddString(id, text)` меняет `Localization/fs_ru_loc` (язык игры русский: `Config.Add("Language", "Russian", ...)`). Обработчик плагина надо зарегистрировать вручную: закрытый `PluginManager.LoadDefinitionsFromAssembly(PluginLoadType, Assembly)` для сборки `FsLocalizationPlugin`, после `TypeLibrary.Initialize()`. В моде получается ресурс `Ebx localization/fs_ru_loc` с `HasHandler`. Без регистрации `Apply.exe` не поставит такой мод (исполнитель берёт обработчик через `PluginManager.GetCustomHandler`).
- Другие моды меню эти файлы не трогают, кроме `BF1-Campaign-Variants.fbmod` (обычные наборы классов): он идёт базой.

Постоянные значения пробы:
| Что | Значение |
|---|---|
| Новый чертёж | `Gameplay/Weapons/SideArms/MauserC96/CustomC96`, файл `d1cf86ad-6afa-43da-932e-680a376c4ed4`, корень `4e904b4a-74d9-4d04-a1d0-b33d13e9b478` |
| Новая разблокировка | `Gameplay/Weapons/SideArms/MauserC96/U_CustomC96`, файл `aec94332-0beb-4f74-b5d9-9835647a4c47`, корень `1ce8939f-1e5c-41db-96a2-a91378ff312f` |
| Identifier / WeaponIdentifier | `1496726800u` / `2685952390u` |
| Магазин / скорострельность | 20 / 600 |
| Строка | id `ID_P_WNAME_CUSTOMC96`, текст `"C96 \u041e\u0441\u043e\u0431\u044b\u0439"` («C96 Особый») |

Пути в командах ниже: `run` = `%USERPROFILE%\Downloads\BF1-tools\run`, игра = `C:\Games\Steam\steamapps\common\Battlefield 1`, вывод = `%USERPROFILE%\Downloads\BF1-tools\out-custom`.

Общая проверка сборки (во всех задачах с кодом; ожидается `compiled N, failed:` с пустым списком):
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 -Run "$env:USERPROFILE\Downloads\BF1-tools\run"
```
Запуск инструмента (из папки run, до 15 минут):
```powershell
cd "$env:USERPROFILE\Downloads\BF1-tools\run"; .\ExportCustomWeapon.exe . "C:\Games\Steam\steamapps\common\Battlefield 1" "$env:USERPROFILE\Downloads\BF1-tools\out-custom\BF1-Custom-C96.fbmod" "$env:USERPROFILE\Desktop\BF1-git\BF1-Bots-Extra\files\mods\BF1-Campaign-Variants.fbmod"
```

## [x] 1. Установщик регистрирует обработчик строк
- Файл: `tools/src/Apply.cs` (изменить). Тот же файл копией лежит в `BF1-Bots-Extra/files/Apply.cs`, если он там есть: правку повторить в нём один в один (сравнить `git diff --no-index` двух файлов до и после).
- Шаги: сразу после строки `TypeLibrary.Initialize();` в `Run` вставить:
```csharp
        // Mods that add text carry a resource of the localization plugin; the mod manager registers its handler only with the UI.
        Assembly text = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "FsLocalizationPlugin");
        string textPath = Path.Combine(Path.Combine(frosty, "Plugins"), "FsLocalizationPlugin.dll");
        if (text == null && File.Exists(textPath)) text = Assembly.LoadFrom(textPath);
        if (text != null) {
            MethodInfo define = typeof(PluginManager).GetMethod("LoadDefinitionsFromAssembly", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (object kind in Enum.GetValues(define.GetParameters()[0].ParameterType)) define.Invoke(App.PluginManager, new object[] { kind, text });
        }
        Console.WriteLine("text handler: " + (App.PluginManager.GetCustomHandler("FsUITextDatabase") != null));
```
  Переменная с папкой Frosty в `Apply.cs` может называться иначе: взять ту, в которой лежит `args[0]` (папка Frosty). Если такой нет в `Tool.Run`, объявить `string frosty = args[0];` (проверить, что `args[0]` и есть папка Frosty, по `install.ps1`: `& "$work\Apply.exe" $Frosty $Game ...`).
- Не трогать: остальной `Apply.cs`, `install.ps1`.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial variants -DryRun`; ожидаются строки `text handler: True` и `check ok`.
- Готово, когда: обе строки есть.

## [x] 2. Заготовка инструмента ExportCustomWeapon
- Файл: `tools/src/ExportCustomWeapon.cs` (создать).
- Шаги:
  1) Скопировать `tools/src/ExportVariants.cs` целиком в `ExportCustomWeapon.cs`. Заменить `namespace ExportVariants` на `namespace ExportCustomWeapon`. Первые строки-комментарии заменить на:
     `// Trial of a custom weapon: a copy of the C96 with its own name in the menu, a 20-round magazine and 600 rounds a minute.`
     `// New files: blueprint .../MauserC96/CustomC96 and unlock .../MauserC96/U_CustomC96. In the ORIGINAL bytes. Usage:`
     `//   ExportCustomWeapon.exe <frostyEditorDir> <gameDir> <out.fbmod> [earlier.fbmod ...]`
  2) В `Tool` удалить `Variants`, `WeaponOf` и тело `Run` (оставить `internal static void Run(string[] args) { Load(args[1]); Console.WriteLine("loaded"); }`). `Slots`, `Short`, `Links`, `Single`, `Matches`, `Lists` оставить, если на них что-то ссылается, иначе удалить.
  3) Перенести из `tools/src/ExportWeapon.cs` в класс `Tool` без изменений: `Parse`, класс `Slot`, `Signature`, `Find`, `Blocks`, `Text`, `PatchPart`. Если имя `Get` в `ExportWeapon` ведёт себя иначе (возвращает null, если свойства нет), добавить его как `GetOrNull` и в перенесённых функциях звать `GetOrNull` вместо `Get`.
  4) В класс `Ebx` добавить (код ниже) и в `Save()` перед `return` две строки:
     `BitConverter.GetBytes(strings.Length).CopyTo(head, 28);` и `BitConverter.GetBytes(Arrays.Count).CopyTo(head, 32);`
```csharp
    public Guid FileGuid { get { return new Guid(Part(header, 40, 16)); } set { value.ToByteArray().CopyTo(header, 40); } }

    static List<int> All(byte[] where, byte[] needle) {
        var found = new List<int>();
        for (int p = 0; p + needle.Length <= where.Length; p++) {
            int i = 0;
            while (i < needle.Length && where[p + i] == needle[i]) i++;
            if (i == needle.Length) found.Add(p);
        }
        return found;
    }

    // The only place of a byte sequence in the object data gets new bytes of the same length.
    public void ReplaceInData(byte[] old, byte[] now) {
        if (old.Length != now.Length) throw new InvalidDataException("lengths differ");
        List<int> at = All(data, old);
        if (at.Count != 1) throw new InvalidDataException("expected one place in the data, found " + at.Count);
        now.CopyTo(data, at[0]);
    }

    // A whole string of the string table (not the end of a longer one) gets a new text of the same length.
    public void ReplaceString(string old, string now) {
        if (old.Length != now.Length) throw new InvalidDataException("lengths differ");
        List<int> at = All(strings, Encoding.ASCII.GetBytes(old + "\0")).Where(p => p == 0 || strings[p - 1] == 0).ToList();
        if (at.Count != 1) throw new InvalidDataException("expected one string " + old + ", found " + at.Count);
        Encoding.ASCII.GetBytes(now).CopyTo(strings, at[0]);
    }

    // Every reference to an object of one file now goes to another object of another file.
    public int ReplaceImports(Guid oldFile, Guid newFile, Guid newItem) {
        int count = 0;
        for (int i = 0; i < Imports.Count; i++)
            if (new Guid(Part(Imports[i], 0, 16)) == oldFile) { Imports[i] = Join(newFile.ToByteArray(), newItem.ToByteArray()); count++; }
        return count;
    }

    // Where the stored fields of each object begin in the data section, in file order (after the id of an exported one).
    // A field with DataOffset X of an object whose class has alignment 4 lies at start + X - 8.
    public List<int> ObjectStarts() {
        int dataStart = BitConverter.ToInt32(header, 4) + strings.Length;
        var starts = new List<int>();
        int at = 0, group = 0;
        foreach (ushort[] g in groups) {
            dynamic type = ClassTypes[g[0]];
            int alignment = (int)type.Alignment, size = (int)type.Size;
            for (int i = 0; i < g[1]; i++) {
                at = Up(dataStart + at, alignment) - dataStart;
                if (group < exportedGroups) at += 16;
                starts.Add(at);
                if (alignment != 4) at += 8;
                at += size - 8;
            }
            group++;
        }
        starts.Add(at);   // the last entry: where the last object ends
        return starts;
    }

    public int ClassOfObject(int index) {
        int seen = 0;
        foreach (ushort[] g in groups) { if (index < seen + g[1]) return g[0]; seen += g[1]; }
        throw new InvalidDataException("no object " + index);
    }

    // A copy of an object of the last group (not exported, alignment 4) after the last object; returns the new object's number.
    public int CopyLastGroupObject(int index) {
        ushort[] last = groups[groups.Count - 1];
        int total = groups.Sum(g => (int)g[1]);
        if (exportedGroups == groups.Count || index < total - last[1] || index >= total) throw new InvalidDataException("not an object of the last, unexported group");
        int size = ClassSize(last[0]);
        if ((int)((dynamic)ClassTypes[last[0]]).Alignment != 4) throw new InvalidDataException("alignment is not 4");
        List<int> starts = ObjectStarts();
        int length = size - 8, begin = starts[total];   // alignment 4: the next object follows at once
        byte[] item = Part(data, starts[index], length);
        byte[] grown = new byte[data.Length + Up(Math.Max(0, begin + length - data.Length), 16)];
        data.CopyTo(grown, 0);
        item.CopyTo(grown, begin);
        data = grown;
        last[1]++;
        return total;
    }

    public uint ReadU32(int at) { return BitConverter.ToUInt32(data, at); }
    public void WriteBytes(int at, byte[] value) { value.CopyTo(data, at); }

    // A new string at the end of the string table, which stays a whole number of 16-byte steps; returns its offset.
    public int AddString(string text) {
        int at = strings.Length;
        byte[] bytes = Encoding.ASCII.GetBytes(text + "\0");
        byte[] grown = new byte[Up(at + bytes.Length, 16)];
        strings.CopyTo(grown, 0);
        bytes.CopyTo(grown, at);
        strings = grown;
        return at;
    }

    // A new array of the same kind as an existing one; returns its number.
    public int AddArray(int like, List<byte[]> elements) {
        Arrays.Add(new uint[] { 0, 0, Arrays[like][2] });
        Replace(Arrays.Count - 1, elements);
        return Arrays.Count - 1;
    }

    public string StringAt(int offset) {
        int end = offset;
        while (strings[end] != 0) end++;
        return Encoding.ASCII.GetString(strings, offset, end - offset);
    }
```
  5) В `Tool` добавить постоянные значения из таблицы выше: `SourceBlueprint = "Gameplay/Weapons/SideArms/MauserC96/MauserC96"`, `SourceUnlock = "Gameplay/Weapons/SideArms/MauserC96/U_MauserC96"`, `NewBlueprint`, `NewUnlock`, четыре `static readonly Guid` (`BlueprintFile`, `BlueprintRoot`, `UnlockFile`, `UnlockRoot`), `const uint NewIdentifier = 1496726800u, NewWeaponIdentifier = 2685952390u;`, `const int Magazine = 20; const float Rate = 600f;`, `const string NameId = "ID_P_WNAME_CUSTOMC96", NameText = "C96 \u041e\u0441\u043e\u0431\u044b\u0439";`.
- Не трогать: `ExportVariants.cs`, `ExportWeapon.cs`.
- Проверка: общая проверка сборки; затем запуск инструмента — ожидается строка `loaded`.
- Готово, когда: сборка без ошибок, `loaded` выведено.

## [x] 3. Чертёж CustomC96
- Файл: `tools/src/ExportCustomWeapon.cs` (изменить).
- Функция: `static Built Blueprint(AssetManager am)` — новый файл чертежа: байты игры (не базовых модов), магазин 20, скорострельность 600, новые имя, GUID файла и id корня.
- Шаги: 1) `entry = am.GetEbxEntry(SourceBlueprint)`; `Need(am.GetEbxEntry(NewBlueprint) == null && am.GetEbxEntry(BlueprintFile) == null, ...)`. 2) `original` = байты игры (`GetEbxStream`, как в `Current` без модов). 3) `patched = clone`; `written = new HashSet<int>()`; `PatchPart(original, patched, written, "Ammo", new[] { "MagazineCapacity" }, Magazine)`; `PatchPart(original, patched, written, "FireLogic", new[] { "RateOfFire", "RateOfFireForBurst" }, Rate)`. 4) `Ebx file = new Ebx(patched)`; `Need(file.FileGuid == entry.Guid)`; `Guid root = Id(Read(original).RootObject)`; `file.ReplaceInData(root.ToByteArray(), BlueprintRoot.ToByteArray())`; `file.ReplaceString(SourceBlueprint, NewBlueprint)`; `file.FileGuid = BlueprintFile`; `byte[] result = file.Save()`. 5) Проверка: `EbxAsset after = Read(result)`; `Need(after.FileGuid == BlueprintFile && Id(after.RootObject) == BlueprintRoot)`; `Need(Convert.ToString(Get(after.RootObject, "Name")) == NewBlueprint)`; через `Values(Read(original))` и `Values(after)`: каждый изменившийся ключ должен быть `o0.Name` или кончаться на `.MagazineCapacity`, `.RateOfFire`, `.RateOfFireForBurst`; число объектов одинаково. Вывести каждый изменившийся ключ строкой `  blueprint <ключ>: <было> -> <стало>`. 6) Вернуть `new Built { Entry = entry, Patched = result, Asset = after, File = BlueprintFile }`.
- В `Run` после `Load`: `Built blueprint = Blueprint(am);` и `Console.WriteLine("blueprint ok");`.
- Не трогать: класс `Ebx`, перенесённые функции.
- Проверка: сборка; запуск инструмента; ожидаются строки `blueprint ... MagazineCapacity: 10 -> 20`, строки `RateOfFire ... -> 600` и `blueprint ok`.
- Готово, когда: так и есть, других изменившихся ключей нет (иначе инструмент сам остановится).

## [x] 4. Разблокировка U_CustomC96
- Файл: `tools/src/ExportCustomWeapon.cs` (изменить).
- Функция: `static Built Unlock(AssetManager am, Guid sourceBlueprintFile)` — новый файл разблокировки, ссылается на новый чертёж.
- Шаги: 1) `entry = am.GetEbxEntry(SourceUnlock)`; новых имени и GUID в игре нет (как в задаче 3). 2) Уникальность: перебрать `am.EnumerateEbx().Where(e => e.Type == "SoldierWeaponUnlockAsset")`, у каждого корня прочитать `Identifier` и `WeaponIdentifier` (`Convert.ToUInt32`); `Need`, что `NewIdentifier` и `NewWeaponIdentifier` не встречаются ни в одном из этих двух полей; вывести `unlocks checked: N`. 3) `original` = байты игры; `before = Read(original)`; `oldId = Convert.ToUInt32(Get(before.RootObject, "Identifier"))`, `oldWeapon = Convert.ToUInt32(Get(before.RootObject, "WeaponIdentifier"))`. 4) `Ebx file = new Ebx(original)`; `Need(file.ReplaceImports(sourceBlueprintFile, BlueprintFile, BlueprintRoot) == 1, ...)`; `file.ReplaceInData(Id(before.RootObject).ToByteArray(), UnlockRoot.ToByteArray())`; `file.ReplaceInData(BitConverter.GetBytes(oldId), BitConverter.GetBytes(NewIdentifier))`; `file.ReplaceInData(BitConverter.GetBytes(oldWeapon), BitConverter.GetBytes(NewWeaponIdentifier))`; `file.ReplaceString(SourceUnlock, NewUnlock)`; затем `file.ReplaceString("U_MauserC96", "U_CustomC96")` (это `DebugUnlockId`); `file.FileGuid = UnlockFile`; `result = file.Save()`. 5) Проверка через `Values`: изменились только `o0.Name`, `o0.DebugUnlockId`, `o0.Identifier`, `o0.WeaponIdentifier`, `o0.NonStreamedBlueprint`; новые значения: `NewUnlock`, `U_CustomC96`, `NewIdentifier`, `NewWeaponIdentifier`, `"ext " + BlueprintFile + " " + BlueprintRoot`; `FileGuid` и id корня новые. Вывести изменения строками `  unlock <ключ>: <было> -> <стало>`. 6) Вернуть `Built` с `File = UnlockFile`.
- В `Run`: `Built unlock = Unlock(am, blueprint.Entry.Guid);` и `Console.WriteLine("unlock ok");`.
- Проверка: сборка; запуск; ожидаются 5 строк `unlock ...`, `unlocks checked: N` и `unlock ok`.
- Готово, когда: так и есть.

## [x] 5. Реестры и наборы классов
- Файл: `tools/src/ExportCustomWeapon.cs` (изменить).
- Функции:
  - `static List<Built> Registries(AssetManager am, List<FrostyMod> bases, List<string> names, Guid sourceUnlockFile)` — в каждый `NetworkRegistryAsset`, чьи пакеты пересекаются с пакетами исходной разблокировки и чей список `Objects` ссылается на файл `sourceUnlockFile`, дописать в конец `Objects` внешнюю ссылку `(UnlockFile, UnlockRoot)`. Ожидается ровно 2 таких реестра (`Need`).
  - `static List<Built> Kits(AssetManager am, List<FrostyMod> bases, List<string> names, Guid sourceUnlockFile)` — в каждом из 84 обычных наборов (`kitRule` и выбор наборов как в старом `Run` из `ExportVariants.cs`) в каждом списке `SelectableUnlocks` частей `CustomizationUnlockParts` с `UICategorySid` из `Slots`, где есть ссылка на файл `sourceUnlockFile`, дописать в конец `(UnlockFile, UnlockRoot)`. Хотя бы один список должен измениться (`Need`).
- Шаги для обеих: байты `Current(entry, bases, names)`; хранимый массив искать как в старом `Run` (`current` = список `Ebx.External(file.Import(...))` по ссылкам Frosty; массив с тем же числом и теми же значениями, ровно один); новый элемент `Ebx.External(file.Import(UnlockFile, UnlockRoot))`; `file.Replace(найденный, новый список)`; `Save`. Проверка каждого файла через `Values`: изменились только ключи с префиксом изменённого списка (`o0.Objects[` для реестра, `oN.SelectableUnlocks[` для набора), новый последний элемент читается как `"ext " + UnlockFile + " " + UnlockRoot`, прежние элементы на месте, `DefaultSelectionIndex` не изменился. Вывести по строке на файл: `  <имя файла>: +U_CustomC96 (<список>)`.
- В `Run`: `names`, `bases` как в старом `Run`; `var registries = Registries(...)`, `var kits = Kits(...)`; вывести `registries: 2` и `kits: N`.
- Проверка: сборка; запуск (с базовым модом Campaign-Variants, как в общей команде); ожидаются `registries: 2`, `kits: N` с N > 0 и строки `starting from BF1-Campaign-Variants.fbmod` у наборов.
- Готово, когда: так и есть.

## [x] 6. Описание оружия в меню (UIWeaponMetaData)
- Файл: `tools/src/ExportCustomWeapon.cs` (изменить).
- Функция: `static Built Metadata(AssetManager am, List<FrostyMod> bases, List<string> names, uint sourceIdentifier)` — копия описания C96 с новым `Name`, `ItemIds`, магазином и скорострельностью, дописанная в `Items`.
- Шаги: 1) `entry = am.GetEbxEntry("UI/Metadata/UIWeaponMetaData")`; `original = Current(...)`; `IList classes, fields; EbxAsset before = Parse(original, out classes, out fields)`; `objects = before.Objects.ToList()`. 2) `c96` = номер единственного объекта типа `UIWeaponDescription`, у которого `ItemIds` содержит `sourceIdentifier` (`Need` ровно один; вывести его `Name`). Проверить, что `NewIdentifier` нет ни в одном `ItemIds`. 3) Смещения полей: класс `UIWeaponDescription` в `classes`, поля `fields[FieldIndex + i]` до `FieldCount`; взять `DataOffset` полей `Name`, `ItemIds`, `MagazineCapacity`, `RateOfFire`; `off(x) = DataOffset - 8`. 4) `Ebx file = new Ebx(original)`; `starts = file.ObjectStarts()`; `Need(starts.Count == objects.Count + 1)`; `s = starts[c96]`; сверить с прочитанным Frosty: `file.StringAt((int)file.ReadU32(s + off(Name)))` равно `Name`; `ReadU32(s + off(MagazineCapacity))` равно `MagazineCapacity`; `BitConverter.ToSingle(BitConverter.GetBytes(file.ReadU32(s + off(RateOfFire))), 0)` равно `RateOfFire`; массив `a = (int)file.ReadU32(s + off(ItemIds))`, `file.Elements(a, 4)` даёт ровно `ItemIds`. Если что-то не сходится — `Need` с выводом обоих значений (тогда смещение не X-8, остановиться). 5) `int n = file.CopyLastGroupObject(c96)`; `Need(n == objects.Count)`; `int t = file.ObjectStarts()[n]`; записать: `Name` ← `BitConverter.GetBytes(file.AddString(NameId))`; `ItemIds` ← `BitConverter.GetBytes(file.AddArray(a, new List<byte[]> { BitConverter.GetBytes(NewIdentifier) }))`; `MagazineCapacity` ← `BitConverter.GetBytes(Magazine)`; `RateOfFire` ← `BitConverter.GetBytes(Rate)`. 6) `Items` корня: `items` = значения `objects.IndexOf(p.Internal) + 1` по ссылкам `Items`; найти хранимый массив так же, как списки в задаче 5 (ровно один), дописать `(uint)(n + 1)`, `file.Replace(...)`. 7) `result = file.Save()`; проверка: `after = Read(result)`; объектов на 1 больше; `Values`: все прежние ключи с теми же значениями, кроме добавленного `o0.Items[231]` = `int <n>`; ключи нового объекта `o<n>.*` равны ключам `o<c96>.*`, кроме `Name` (= `NameId`), `ItemIds[0]` (= `NewIdentifier`), `MagazineCapacity` (= 20), `RateOfFire` (= 600). Вывести эти 4 значения строкой `  metadata: object <n> <Name> ids=<..> magazine=<..> rate=<..>`.
- В `Run`: `Built metadata = Metadata(am, bases, names, Convert.ToUInt32(Get(am.GetEbx(am.GetEbxEntry(SourceUnlock)).RootObject, "Identifier")));` и `Console.WriteLine("metadata ok");`.
- Проверка: сборка; запуск; ожидаются `metadata: object 233 ID_P_WNAME_CUSTOMC96 ids=1496726800 magazine=20 rate=600` и `metadata ok`.
- Готово, когда: так и есть.

## [x] 7. Строка названия и запись мода
- Файл: `tools/src/ExportCustomWeapon.cs` (изменить).
- Функции:
  - `static void Text()` — после `Load`: `try { Config.AddGame(ProfilesLibrary.ProfileName, game); } catch (Exception) { }`; для каждого значения `ConfigScope`: `try { Config.Add("Language", "Russian", scope, ProfilesLibrary.ProfileName); } catch (Exception) { }`; сборку `FsLocalizationPlugin` взять из `AppDomain.CurrentDomain.GetAssemblies()` (иначе `Assembly.LoadFrom(<frosty>\Plugins\FsLocalizationPlugin.dll)`); зарегистрировать обработчик тем же кодом, что в задаче 1, и `Need(App.PluginManager.GetCustomHandler("FsUITextDatabase") != null)`; `dynamic db = Activator.CreateInstance(plugin.GetType("FsLocalizationPlugin.FsLocalizationStringDatabase")); db.Initialize();`; `uint id = db.AddString(NameId, NameText)`; `Need((string)db.GetString(id) == NameText)`; `Need((string)db.GetString("ID_P_WNAME_C96") == "C96")` (язык русский загрузился); вывести `text: <id в hex> = <NameText>`. Если `game` не виден в `Tool`, передать параметром.
  - `Replace(path, files)`: изменить. Перед циклом: `FrostyMod held = new FrostyMod(path)`; `var ebx = new HashSet<Sha1>(held.Resources.Where(r => r.Type == ModResourceType.Ebx && !r.HasHandler).Select(r => r.Sha1))`. Убрать `Need(count == weapons.Count)`. В цикле: если `Utils.GenerateSha1(old)` нет в `ebx` — `blobs.Add(old)` и `continue` (блоб остаётся как был, запись в заголовке не трогается). Иначе как было. После цикла `Need`, что каждый `Built` был заменён ровно один раз. Тип `Sha1`: какой отдаёт `r.Sha1` (посмотреть в `ModList.cs` или по ошибке сборки).
- Шаги `Run` после задачи 6: 1) `Text(...)`. 2) `am.AddEbx(NewBlueprint, blueprint.Asset, blueprint.Entry.Bundles.ToArray())` и `am.AddEbx(NewUnlock, unlock.Asset, unlock.Entry.Bundles.ToArray())`; в обоих `Built` заменить `Entry` на возвращённую запись. 3) `am.ModifyEbx` для реестров, наборов и `metadata`. 4) `ModSettings { Title = "BF1 Custom C96", Author = "local", Category = "Gameplay", Version = "0.1", Description = "Trial: a copy of the C96 named C96 Особый (in \\u escapes), 20 rounds, 600 rpm, in the class kits that carry the C96." }`; `WriteToMod`; `Replace(path, files)` (files = все `Built`). 5) Проверка, как в старом `Run`: каждый `Built` лежит в моде своими байтами и записью; ресурсов не-Embedded = `files.Count + 1`; ровно один ресурс с `HasHandler` и именем, содержащим `fs_ru_loc`; у двух новых `IsAdded == true` и непустые `AddedBundles`. 6) `Console.WriteLine("verified {0}: {1} files, text, {2} bytes", ...)`.
- Проверка: сборка; запуск; ожидается `verified BF1-Custom-C96.fbmod: N files, text, ... bytes`. Затем из папки run: `.\ModList.exe . "$env:USERPROFILE\Downloads\BF1-tools\out-custom\BF1-Custom-C96.fbmod"` — в выводе две строки с `IsAdded=True` (customc96, u_customc96) и строка `localization/fs_ru_loc`. И `.\StructDiff.exe . "C:\Games\Steam\steamapps\common\Battlefield 1" "$env:USERPROFILE\Downloads\BF1-tools\out-custom\BF1-Custom-C96.fbmod"` — привести последние 15 строк вывода.
- Готово, когда: `verified` выведено, ModList показывает новые файлы и строку.

## [x] 8. Проба через test-trial
- Файлы: `tools/scripts/test-trial.ps1` (изменить); мод скопировать в `BF1-Bots-Extra/files/mods/BF1-Custom-C96.fbmod`.
- Шаги: в `ValidateSet` добавить `'custom'`; в таблицу `$mods` добавить `custom = @('BF1-Campaign-Variants.fbmod', 'BF1-Custom-C96.fbmod')`; в шапку строку `#   -Trial custom     copy of the C96 with its own name, 20 rounds, 600 rpm (no .bat yet: run this script as administrator)`.
- Не трогать: остальной скрипт.
- Проверка: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-trial.ps1 -Trial custom -DryRun`; ожидаются `text handler: True` и `check ok`. `Invoke-ScriptAnalyzer -Path tools\scripts\test-trial.ps1 -Severity Error,Warning` — новых замечаний нет.
- Готово, когда: так и есть.
