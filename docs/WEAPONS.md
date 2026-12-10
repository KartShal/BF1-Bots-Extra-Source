# Всё оружие BF1: сеть и кампания (сборка 17371042, 10 декабря 2026)

Источник: данные игры, прочитаны `tools/src/WeaponAll.cs` (только чтение). Повторить:

```powershell
.\WeaponAll.exe <run> "<папка игры>" > weapons-all.txt
```

Строки вывода: `B` чертёж оружия и его наборы, `U` разблокировка (вариант) и её чертёж, `R` кто ссылается на оружие, `F` файлы стрельбы и их владельцы, `A` оружие ИИ.

## Главное

- В игре **178 чертежей оружия солдата** (`SoldierWeaponBlueprint`): 89 огнестрельных и 89 гаджетов, гранат и холодного оружия.
- **Все 89 огнестрельных уже есть в каталоге мода** (`tools/weapons/list.txt`): 13 пулемётов, 11 ПП, 10 самозарядных, 15 винтовок, 5 дробовиков, 22 пистолета, 9 карабинов танкиста и пилота, 4 элитных (MG 08/15, Villar Perosa, Tankgewehr, огнемёт).
- **Своего оружия у кампании нет.** Всё, что встречается в кампании, это 34 образца базовой игры, те же файлы, что в сети. Единственный чертёж только кампании — `Gameplay/Gadgets/SP/YourFriend/YourFriendBlueprint` (переноска раненого в «Друзья в высших кругах»), для мода бесполезен.
- Всё пехотное оружие лежит в одном наборе `win32/gameplay/weapons/bundling/weaponsbundlecommon` и загружается на любой карте. Поэтому оружие кампании можно выдавать в сети без переноса файлов.
- Варианты (заводской, траншейный, снайперский и т. п.) это разблокировки `U_*` одного чертежа (426 штук). Отдельного файла стрельбы у варианта нет: стрельба пехотного оружия записана в самом чертеже. Правка чертежа действует на все варианты сразу.
- 170 файлов `WeaponFiringDataAsset`: 159 принадлежат технике, остальные 11 — винтовочному гранатомёту, миномёту и голубю.

## Где кампания берёт оружие

- `Gameplay/SP/Pickups/SP_Pickup_*` (44 шт.) — оружие, которое лежит на земле.
- `Gameplay/Characters/Soldiers/SP/SP_SpawnCustomization_EP*` — набор героя в начале главы.
- `AI/Archetypes/Customizations/Derived/<страна>/AI_*` и `AI/Templates/Archetypes/*` — оружие противников и союзников.
- `Gameplay/Kits/SP/*` — наборы кампании.

Огнестрельное оружие кампании (34): MG 08/15, огнемёт, Tankgewehr, Villar Perosa; Bergmann, Benet-Mercié, Huot, Lewis, Madsen; Cei-Rigotti, Selbstlader 1916, Mondragón, M1907 SL; 12g Automatic, Model 10-A, M97; Modello 1915, M1911, Howdah, P08, C96, Webley-Fosbery; Gewehr 98, SMLE, Martini-Henry, M1903, Gewehr M.95, Russian 1895 (и кавалерийская); Automatico, Hellriegel, MP 18; P08 Artillerie, C96 Carbine.

### Варианты только кампании (интересны для мода)

Это разблокировки того же чертежа, на экране снаряжения сети их нет:

| Вариант | Файл |
|---|---|
| M1903 с глушителем | `Gameplay/Weapons/SingleAction/SpringfieldM1903/U_SpringfieldM1903_Wep_SPSilencer` |
| C96 с глушителем | `Gameplay/Weapons/SideArms/MauserC96/U_MauserC96_Wep_SPpickup` |
| M1903, SMLE, Russian 1895 с прицелом кампании | `U_*_Wep_SPScope` |
| Gewehr 98, Martini-Henry, Gewehr M.95 дальнобойные | `U_*_Wep_SPLongRange` |
| Automatico очередями | `Gameplay/Weapons/SMG/BerettaM1918/U_BerettaM1918_Wep_Burst` |
| C96 «герой» | `U_MauserC96_Wep_Hero` |

Мод `BF1-Campaign-Variants.fbmod` (`tools/src/ExportVariants.cs`) v1.0 добавлял в сетевые наборы все 9 (в игре видны). По выбору пользователя в v1.1 остался только C96 с глушителем, в пистолетах четырёх классов; чтобы вернуть остальные, дописать их в `Variants`.

Набор `soldierpresentationsublevel` не признак «нет в сети»: `U_MP18_Wep_Burst` и `U_SteyrM1912_P16_Wep_Burst` в нём нет, а в сетевых наборах штурмовика они стоят. Есть ли вариант в сети, решают только списки наборов `Gameplay/Kits/<страна><класс>`. В конце каждого списка основного оружия стоит особая `U_SteyrManM1895_SI` (у винтовок есть ещё `_SI`), даже у танкиста и пилота.

### Изменённая стрельба для кампании и ИИ

Только у гаджетов и техники: `RifleLauncher/Frag_SP`, `RifleLauncher/HE_AI`, `Mortar/Mortar_Airburst_SP`, `Mortar/Mortar_Airburst_AI` и около 30 файлов стрельбы техники с `_SP`, `_AI`, `_Prologue` (Mark V, A7V, FT-17, Bristol, бронепоезд, Vickers, FK 96).

## Чего нет в каталоге мода (89 чертежей)

Все из сети, кроме отмеченных.

**Гранаты (10):** осколочная `Grenades/Fragmented/FragGrenade`, колотушка `GermanStick`, ударная `Impact`, зажигательная `Incendiary`, мини `Mini`, газовая `Gas`, дымовая `Smoke`, противотанковая №2 `No2Grenade_AT`, «русская коробка» `RussianBox`, самодельная `XPack4/.../ImprovisedGrenade`.

**Штурмовик (5):** ПТ-граната `Assault/ATGrenade`, ПТ-мина `ATMine`, динамит `Dynamite`, ПТ-ружьё AT Rocket Gun `BreechGun_Supported`, ПВО-вариант `BreechGun_Supported_AA`.

**Медик (7):** винтовочный гранатомёт осколочный, фугасный, дымовой `Medic/RifleLauncher/RifleGrenadeLauncher_Frag|HE|Smoke`; шприц `Syringe`, сумка `Medicbag`, бинты `Bandages`, ремонтный ключ `Wrench`.

**Поддержка (8):** ящик и подсумок патронов `AmmoCrate`, `AmmoPouch`; миномёт `Mortar`, `Mortar_HE`; растяжки `TripWireBomb|Burn|Gas`; арбалетный гранатомёт `Xpack0/.../Crossbow/CrossbowGrenadeLauncher`.

**Разведчик (6):** ракетница `Scout/FlareGun`, приманка-каска `HelmetDecoy`, мина-липучка `LimpetMine`, щит `Shield`, перископ `TrPeriscope`, маяк `XPack3/Gameplay/FieldKits/SpawnBeacon`.

**Прочее (7):** противогаз `Common/GasMask`; гранатомёт Мартини `XPack3/.../MartiniGrenadeLauncher`; голубь-разведчик `XPack4/.../CameraPigeon` (ни один набор на него не ссылается); пустое оружие `BlankWeapon`; бинокль и гильза кампании `Gadgets/SP/Binoculars`, `Gadgets/SP/Shellcasing`; переноска раненого `Gadgets/SP/YourFriend` (только кампания).

**Холодное (46):** базовая игра `Gameplay/Gadgets/Melee/*` (19: нож, лопата, кирка, топорик, сабля, булава, дубинки, кинжалы Ардити и бедуинский, ножи США и др.), `Xpack1/.../Melee/*` (7), `Xpack2/.../Melee/*` (9, в том числе пика кавалерии `Lance`), `Xpack3/.../Melee/*` (5), `XPack4/.../Melee/*` (5), `Y201/.../Sickle`.

## Чего нет среди чертежей солдата

- Стационарное оружие (пулемёт Vickers, зенитка QF1, полевое орудие FK 96, крепостная пушка) и вооружение техники: это техника (`VehicleBlueprint`), а не оружие солдата.
- `AIWeaponData` (50 шт.): настройки стрельбы ИИ по типам оружия (`BoltActionRifle`, `SMG`, `LMG`, `Shotgun`, `Flamethrower` и т. д., с вариантами `_Fog`, `_Avanti`). Не оружие, но ими можно менять меткость ботов.
