// Weapon settings of the BF1 Bots Extra menu: the list of guns, the file the menu writes (weapons.txt) and its window.
// install.ps1 turns weapons.txt into one mod with Weapons.cs. Values are the game's own, read from its files.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

internal sealed class WeaponInfo {
    public readonly string Kind, Name, Asset, Sway, Magazine, Rate, Speed;
    public readonly int Pellets;
    public readonly bool Heat, Bolt;
    // Explosive projectile in the game, "damage|radius in metres" ("" = the gun does not explode).
    public readonly string Blast;
    // Fire modes in the game, "main|second" ("" = no data): 0 single, 1 single with bolt, 2 automatic, 3 burst, 4 hold and release.
    public readonly string Fire;
    // The fire mode key (V) already changes the sight distance of this gun in the game (WeaponZeroingModifier).
    public readonly bool Zeroing;
    public WeaponInfo(string kind, string name, string asset, string sway, string magazine, string rate, int pellets, bool heat, string speed, bool bolt = false, string blast = "", string fire = "", bool zeroing = false) {
        Kind = kind; Name = name; Asset = asset; Sway = sway; Magazine = magazine; Rate = rate; Pellets = pellets; Heat = heat; Speed = speed;
        Bolt = bolt || kind == "bolt"; Blast = blast; Fire = fire; Zeroing = zeroing;
    }
}

internal sealed class ZoomInfo {
    public readonly string Asset;
    public readonly double Power;          // magnification in the game
    public readonly string[] Label;        // Russian, English, Spanish
    public ZoomInfo(string asset, double power, string ru, string en, string es) { Asset = asset; Power = power; Label = new[] { ru, en, es }; }
}

internal static class WeaponCatalog {
    // Kinds: elite, lmg, smg, semi, bolt, shotgun, pistol, vehicle (tanker and pilot guns), gadget (medic rifle grenades), ported (the seven new guns, last).
    public static readonly string[] Kinds = { "elite", "lmg", "smg", "semi", "bolt", "shotgun", "pistol", "vehicle", "gadget", "ported" };
    public static readonly string[][] KindNames = {
        new[] { "Элитные классы", "Elite classes", "Clases de élite" },
        new[] { "Пулемёты", "Light machine guns", "Ametralladoras ligeras" },
        new[] { "Пистолеты-пулемёты", "Submachine guns", "Subfusiles" },
        new[] { "Самозарядные винтовки", "Self-loading rifles", "Fusiles semiautomáticos" },
        new[] { "Винтовки с затвором", "Bolt-action rifles", "Fusiles de cerrojo" },
        new[] { "Дробовики", "Shotguns", "Escopetas" },
        new[] { "Пистолеты", "Sidearms", "Pistolas" },
        new[] { "Оружие танкиста и пилота", "Tanker and pilot guns", "Armas de tanquista y piloto" },
        new[] { "Гаджеты", "Gadgets", "Gadgets" },
        new[] { "Новые пушки", "New weapons", "Armas nuevas" },
    };

    public static readonly WeaponInfo[] Weapons = {
        new WeaponInfo("elite", "MG 08/15 (часовой)", "Gameplay/Weapons/FieldKits/ArmoredLMG/MaximMG0815", "Gameplay/Weapons/FieldKits/ArmoredLMG/MaximMG0815_GunSway_Arditi;Gameplay/Weapons/FieldKits/ArmoredLMG/MaximMG0815_GunSway", "200", "430", 1, true, "870", fire: "2|"),
        new WeaponInfo("elite", "Villar Perosa (часовой)", "Gameplay/Weapons/FieldKits/VillarPerosa/VillarPerosa", "Gameplay/Weapons/FieldKits/VillarPerosa/VillarPerosa_Gunsway", "25", "900", 2, false, "380", fire: "2|"),
        new WeaponInfo("elite", "Tankgewehr M1918", "Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr", "Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr_GunSway", "1", "320", 1, false, "780", fire: "0|", zeroing: true),
        new WeaponInfo("elite", "Wex (огнемёт)", "Gameplay/Weapons/FieldKits/FlameThrower/FlameThrower", "Gameplay/Weapons/FieldKits/FlameThrower/FlameThrower_GunSway", "", "900", 1, true, "60", fire: "2|"),
        new WeaponInfo("elite", "Гранатомёт инфильтратора", "XPack3/Gameplay/Weapons/MartiniGrenadeLauncher/MartiniGrenadeLauncher", "Xpack3/Gameplay/Weapons/MartiniGrenadeLauncher/MartiniGrenadeLauncher_Gunsway", "1", "150", 1, false, "50", true, "112|5"),
        new WeaponInfo("lmg", "Lewis Gun", "Gameplay/Weapons/LMG/LewisMG/LewisMG", "Gameplay/Weapons/LMG/LewisMG/LewisMG_GunSway", "47", "550", 1, true, "800", fire: "2|"),
        new WeaponInfo("lmg", "Madsen MG", "Gameplay/Weapons/LMG/MadsenMG/MadsenMG", "Gameplay/Weapons/LMG/MadsenMG/MadsenMG_GunSway", "31", "540", 1, true, "800", fire: "2|0"),
        new WeaponInfo("lmg", "Benet-Mercié (Hotchkiss M1909)", "Gameplay/Weapons/LMG/HotchkissM1909/HotchkissM1909", "Gameplay/Weapons/LMG/HotchkissM1909/HotchkissM1909_Gunsway", "30", "450", 1, true, "820", fire: "2|0"),
        new WeaponInfo("lmg", "MG15 n.A. (Bergmann 1915)", "Gameplay/Weapons/LMG/Bergmann1915MG/Bergmann1915MG", "Gameplay/Weapons/LMG/Bergmann1915MG/Bergmann1915MG_GunSway", "100", "500", 1, true, "870", fire: "2|"),
        new WeaponInfo("lmg", "BAR M1918", "Gameplay/Weapons/LMG/BARM1918/BARM1918", "Gameplay/Weapons/LMG/BARM1918/BARM1918_Gunsway", "20", "600", 1, true, "820", fire: "2|0"),
        new WeaponInfo("lmg", "Huot Automatic", "Gameplay/Weapons/LMG/HuotAutoRifle/HuotAutoRifle", "Gameplay/Weapons/LMG/HuotAutoRifle/HuotAutoRifle_GunSway", "26", "550", 1, true, "800", fire: "2|"),
        new WeaponInfo("lmg", "Chauchat", "Xpack1/Gameplay/Weapons/Chauchat/Chauchat2", "Xpack1/Gameplay/Weapons/Chauchat/Chauchat_Gunsway", "20", "359", 1, true, "720", fire: "2|0"),
        new WeaponInfo("lmg", "Parabellum MG14/17", "Xpack2/Gameplay/Weapons/ParabellumLMG/ParabellumLMG", "Xpack2/Gameplay/Weapons/ParabellumLMG/ParabellumLMG_GunSway", "100", "700", 1, true, "870", fire: "2|"),
        new WeaponInfo("lmg", "Perino Model 1908", "Xpack2/Gameplay/Weapons/PerinoM1908/PerinoM1908", "Xpack2/Gameplay/Weapons/PerinoM1908/PerinoM1908_Gunsway", "120", "450", 1, true, "800", fire: "2|0"),
        new WeaponInfo("lmg", "M1917 MG (Browning)", "XPack3/Gameplay/Weapons/BrowningM1917/BrowningM1917", "Xpack3/Gameplay/Weapons/BrowningM1917/BrowningM1917_GunSway", "250", "500", 1, true, "820", fire: "2|"),
        new WeaponInfo("lmg", "MG 08/18", "XPack4/Gameplay/Weapons/MG0818/MG0818", "XPack4/Gameplay/Weapons/MG0818/MG0818_Gunsway", "100", "600", 1, true, "870", fire: "2|"),
        new WeaponInfo("lmg", "BAR M1918A2", "Y201/Gameplay/Weapons/BARM1918A2A2/BARM1918A2", "Y201/Gameplay/Weapons/BARM1918A2A2/BARM1918A2_Gunsway", "20", "600", 1, true, "820", fire: "2|"),
        new WeaponInfo("lmg", "Lewis (Winchester Burton)", "Y201/Gameplay/Weapons/WinchesterBurtonLMG/WinchesterBurton", "Y201/Gameplay/Weapons/WinchesterBurtonLMG/WinchesterBurton_Gunsway", "20", "830", 1, true, "520", fire: "2|"),
        new WeaponInfo("smg", "MP 18", "Gameplay/Weapons/SMG/MP18/MP18", "Gameplay/Weapons/SMG/MP18/MP18_GunSway", "32", "550", 1, false, "420", fire: "2|"),
        new WeaponInfo("smg", "Automatico M1918", "Gameplay/Weapons/SMG/BerettaM1918/BerettaM1918", "Gameplay/Weapons/SMG/BerettaM1918/BerettaM1918_Gunsway", "25", "900", 1, false, "380", fire: "2|"),
        new WeaponInfo("smg", "Hellriegel 1915", "Gameplay/Weapons/SMG/Hellriegel1915/Hellriegel1915", "Gameplay/Weapons/SMG/Hellriegel1915/Hellriegel1915_GunSway", "60", "650", 1, true, "380", fire: "2|"),
        new WeaponInfo("smg", "Ribeyrolles 1918", "Xpack1/Gameplay/Weapons/Ribeyrolles/Ribeyrolles", "Xpack1/Gameplay/Weapons/Ribeyrolles/Ribeyrolles_GunSway", "25", "550", 1, false, "520", fire: "2|0"),
        new WeaponInfo("smg", "Fedorov Avtomat", "Xpack2/Gameplay/Weapons/FedorovAvtomat/FedorovAvtomat", "Xpack2/Gameplay/Weapons/FedorovAvtomat/FedorovAvtomat_GunSway", "21", "299", 1, false, "570", fire: "2|0"),
        new WeaponInfo("smg", "Maxim SMG", "Xpack2/Gameplay/Weapons/MaximSMG/MaximSMG", "Xpack2/Gameplay/Weapons/MaximSMG/MaximSMG_GunSway", "81", "770", 1, true, "380", fire: "2|"),
        new WeaponInfo("smg", "M1917 Trench Carbine", "XPack3/Gameplay/Weapons/Mauser1917Trench/Mauser1917Trench", "Xpack3/Gameplay/Weapons/Mauser1917Trench/Mauser1917Trench_Gunsway", "20", "299", 1, false, "460", fire: "0|"),
        new WeaponInfo("smg", "SMG 08/18 (Chauchat SMG)", "XPack4/Gameplay/Weapons/ChauchatSMG/ChauchatSMGNew", "XPack4/Gameplay/Weapons/ChauchatSMG/ChauchatSMG_Gunsway", "9", "449", 1, false, "570", fire: "2|0"),
        new WeaponInfo("smg", "Fedorov-Degtyarev", "Y201/Gameplay/Weapons/FedorovDegtyarev/FedorovDegtyarev", "Y201/Gameplay/Weapons/FedorovDegtyarev/FedorovDegtyarev_GunSway", "21", "299", 1, false, "570", fire: "0|0"),
        new WeaponInfo("smg", "M1919 Thompson", "Y201/Gameplay/Weapons/M1919Thompson/M1919Thompson", "Y201/Gameplay/Weapons/M1919Thompson/M1919Thompson_Gunsway", "25", "830", 1, false, "380", fire: "2|"),
        new WeaponInfo("smg", "Annihilator", "Y201/Gameplay/Weapons/M1919Thompson/M1919ThompsonAnnihilator", "Y201/Gameplay/Weapons/M1919Thompson/M1919Thompson_Gunsway", "25", "830", 1, false, "380", fire: "2|"),
        new WeaponInfo("semi", "Cei-Rigotti", "Gameplay/Weapons/SemiAuto/CeiRigottiM1895/CeiRigottiM1895", "Gameplay/Weapons/SemiAuto/CeiRigottiM1895/CeiRigottiM1895_GunSway", "10", "299", 1, false, "700", fire: "0|2"),
        new WeaponInfo("semi", "Selbstlader 1906 (Luger 1906)", "Gameplay/Weapons/SemiAuto/Luger1906/Luger1906", "Gameplay/Weapons/SemiAuto/Luger1906/Luger1906_GunSway", "5", "299", 1, false, "800", fire: "0|"),
        new WeaponInfo("semi", "Selbstlader M1916 (Mauser SL1916)", "Gameplay/Weapons/SemiAuto/MauserSL1916/MauserSL1916", "Gameplay/Weapons/SemiAuto/MauserSL1916/MauserSL1916_Gunsway", "26", "224.5", 1, false, "800", fire: "0|"),
        new WeaponInfo("semi", "Mondragón", "Gameplay/Weapons/SemiAuto/Mondragon/Mondragon", "Gameplay/Weapons/SemiAuto/Mondragon/Mondragon_GunSway", "10", "257", 1, false, "800", fire: "0|"),
        new WeaponInfo("semi", "Autoloading 8 (Remington Model 8)", "Gameplay/Weapons/SemiAuto/RemingtonModel8/RemingtonModel8", "Gameplay/Weapons/SemiAuto/RemingtonModel8/RemingtonModel8_GunSway", "5", "359", 1, false, "660", fire: "0|"),
        new WeaponInfo("semi", "Model 10-A / M1907 SL (Winchester M1907)", "Gameplay/Weapons/SemiAuto/WinchesterM1907/WinchesterM1907", "Gameplay/Weapons/SemiAuto/WinchesterM1907/WinchesterM1907_GunSway", "21", "299", 1, false, "570", fire: "0|0"),
        new WeaponInfo("semi", "RSC 1917", "Xpack1/Gameplay/Weapons/RSC1917/RSC1917", "Xpack1/Gameplay/Weapons/RSC1917/RSC1917_Gunsway", "6", "179.9", 1, false, "720", fire: "0|"),
        new WeaponInfo("semi", "General Liu Rifle", "Xpack2/Gameplay/Weapons/GeneralLiuRifle/GeneralLiuRifle", "Xpack2/Gameplay/Weapons/GeneralLiuRifle/GeneralLiuRifle_GunSway;Xpack2/Gameplay/Weapons/GeneralLiuRifle/GeneralLiuRifle_GunSway_SPB", "6", "299", 1, false, "800", fire: "0|"),
        new WeaponInfo("semi", "Farquhar-Hill", "XPack3/Gameplay/Weapons/FarquharHill/FarquharHill", "XPack3/Gameplay/Weapons/FarquharHill/FarquharHill_Gunsway", "26", "224.5", 1, false, "800", fire: "0|"),
        new WeaponInfo("semi", "Howell Automatic", "XPack4/Gameplay/Weapons/BSAHowellM1916/BSAHowellM1916", "XPack4/Gameplay/Weapons/BSAHowellM1916/BSAHowellM1916_Gunsway", "21", "257", 1, false, "740", fire: "0|"),
        new WeaponInfo("bolt", "Gewehr 98", "Gameplay/Weapons/SingleAction/Gewehr98/Gewehr98", "Gameplay/Weapons/SingleAction/Gewehr98/Gewehr98_GunSway", "5", "900", 1, false, "880", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "SMLE MKIII", "Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/LeeEnfieldSMLE", "Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/LeeEnfieldSMLE_GunSway", "10", "900", 1, false, "740", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Martini-Henry", "Gameplay/Weapons/SingleAction/MartiniHenry/MartiniHenry", "Gameplay/Weapons/SingleAction/MartiniHenry/MartiniHenry_GunSway", "1", "900", 1, false, "440", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "M1903 (Springfield)", "Gameplay/Weapons/SingleAction/SpringfieldM1903/SpringfieldM1903", "Gameplay/Weapons/SingleAction/SpringfieldM1903/SpringfieldM1903_GunSway;Gameplay/Weapons/SingleAction/SpringfieldM1903/SpringfieldM1903_GunSway_Pedersen", "5", "900", 1, false, "820", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Gewehr M.95 (Steyr-Mannlicher)", "Gameplay/Weapons/SingleAction/SteyrManM1895/SteyrManM1895", "Gameplay/Weapons/SingleAction/SteyrManM1895/SteyrManM1895_GunSway", "5", "900", 1, false, "620", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Russian 1895 (Winchester M1895)", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895_GunSway", "5", "900", 1, false, "820", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Russian 1895 (кавалерия)", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895_Horse", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895_GunSway", "5", "1800", 1, false, "610", fire: "1|"),
        new WeaponInfo("bolt", "Lebel Model 1886", "Xpack1/Gameplay/Weapons/Lebel1886/Lebel1886", "Xpack1/Gameplay/Weapons/Lebel1886/Lebel1886_GunSway", "1", "900", 1, false, "720", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Mosin-Nagant M91", "Xpack2/Gameplay/Weapons/MosinNagant1891/MosinNagant1891", "Xpack2/Gameplay/Weapons/MosinNagant1891/MosinNagant1891_GunSway", "5", "900", 1, false, "820", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Vetterli-Vitali M1870/87", "Xpack2/Gameplay/Weapons/VetterliVitaliM1870/VetterliVitaliM1870", "Xpack2/Gameplay/Weapons/VetterliVitaliM1870/VetterliVitaliM1870_GunSway", "10", "900", 1, false, "800", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Carcano M91 Carbine", "XPack3/Gameplay/Weapons/CarcanoCarbineM1891/CarcanoCarbineM1891", "Xpack3/Gameplay/Weapons/CarcanoCarbineM1891/CarcanoCarbine_GunSway", "5", "900", 1, false, "700", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Type 38 Arisaka", "XPack3/Gameplay/Weapons/Type38Arisaka/Type38Arisaka", "Xpack3/Gameplay/Weapons/Type38Arisaka/Type38Arisaka_GunSway", "5", "900", 1, false, "770", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "M1917 Enfield", "XPack4/Gameplay/Weapons/Enfield1917/Enfield1917", "XPack4/Gameplay/Weapons/Enfield1917/Enfield1917_GunSway", "1", "900", 1, false, "820", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Ross MKIII", "XPack4/Gameplay/Weapons/RossMkIII/RossMkIII", "XPack4/Gameplay/Weapons/RossMkIII/RossMkIII_GunSway", "1", "900", 1, false, "740", fire: "1|", zeroing: true),
        new WeaponInfo("bolt", "Mosin-Nagant M38", "Y201/Gameplay/Weapons/MosinNagantM38/MosinNagantM38", "Y201/Gameplay/Weapons/MosinNagantM38/MosinNagantM38_GunSway", "5", "900", 1, false, "820", fire: "1|", zeroing: true),
        new WeaponInfo("shotgun", "M97 Trench Gun (Winchester 1897)", "Gameplay/Weapons/Shotguns/Winchester1897/Winchester1897", "Gameplay/Weapons/Shotguns/Winchester1897/Winchester1897_GunSway", "5", "138", 15, false, "333", fire: "2|"),
        new WeaponInfo("shotgun", "Model 10-A (Remington M10)", "Gameplay/Weapons/Shotguns/RemingtonM10/RemingtonM10", "Gameplay/Weapons/Shotguns/RemingtonM10/RemingtonM10_GunSway;Gameplay/Weapons/Shotguns/RemingtonM10/RemingtonM10_GunSway_Slug", "6", "900", 20, false, "333", fire: "1|"),
        new WeaponInfo("shotgun", "12g Automatic (Browning A5)", "Gameplay/Weapons/Shotguns/BrowningA5/BrowningA5", "Gameplay/Weapons/Shotguns/BrowningA5/BrowningA5_GunSway", "5", "257", 12, false, "333", fire: "0|"),
        new WeaponInfo("shotgun", "Sjögren Inertial", "Gameplay/Weapons/Shotguns/SjogrenShotgun/SjogrenShotgun", "Gameplay/Weapons/Shotguns/SjogrenShotgun/SjogrenShotgun_GunSway_Slug;Gameplay/Weapons/Shotguns/SjogrenShotgun/SjogrenShotgun_GunSway", "5", "163", 13, false, "333", fire: "0|"),
        new WeaponInfo("shotgun", "Model 1900 (Remington)", "Gameplay/Weapons/Shotguns/RemingtonModel1900/RemingtonModel1900", "Gameplay/Weapons/Shotguns/RemingtonModel1900/RemingtonModel1900_GunSway_Slug;Gameplay/Weapons/Shotguns/RemingtonModel1900/RemingtonModel1900_GunSway", "2", "299", 12, false, "420", fire: "0|3"),
        new WeaponInfo("pistol", "M1911", "Gameplay/Weapons/SideArms/ColtM1911/M1911", "Gameplay/Weapons/SideArms/ColtM1911/M1911_Gunsway", "8", "299", 1, false, "250", fire: "0|"),
        new WeaponInfo("pistol", "P08 Pistol (Luger)", "Gameplay/Weapons/SideArms/LugerP08/LugerP08", "Gameplay/Weapons/SideArms/LugerP08/LugerP08_Gunsway", "9", "299", 1, false, "350", fire: "0|"),
        new WeaponInfo("pistol", "Mle 1903 Hammerless", "Gameplay/Weapons/SideArms/ColtPocket1903/Hammerless", "Gameplay/Weapons/SideArms/ColtPocket1903/Hammerless_GunSway", "9", "449", 1, false, "320", fire: "0|"),
        new WeaponInfo("pistol", "No. 3 Revolver (Smith & Wesson)", "Gameplay/Weapons/SideArms/SmithWesson/SmithWesson", "Gameplay/Weapons/SideArms/SmithWesson/SmithWesson_Gunsway", "6", "163", 1, false, "210", fire: "0|3"),
        new WeaponInfo("pistol", "C96 (Mauser)", "Gameplay/Weapons/SideArms/MauserC96/MauserC96", "Gameplay/Weapons/SideArms/MauserC96/MauserC96_Gunsway", "10", "299", 1, false, "440", fire: "0|"),
        new WeaponInfo("pistol", "Repetierpistole M1912", "Gameplay/Weapons/SideArms/SteyrM1912/SteyrM1912", "Gameplay/Weapons/SideArms/SteyrM1912/SteyrM1912_Gunsway", "8", "359", 1, false, "350", fire: "0|"),
        new WeaponInfo("pistol", "Modello 1915 (Beretta)", "Gameplay/Weapons/SideArms/Beretta1915/BerettaM1915", "Gameplay/Weapons/SideArms/Beretta1915/BerettaM1915_GunSway", "9", "449", 1, false, "320", fire: "0|"),
        new WeaponInfo("pistol", "Bodeo 1889", "Gameplay/Weapons/SideArms/Bodeo1889/Bodeo1889", "Gameplay/Weapons/SideArms/Bodeo1889/Bodeo1889_Gunsway", "6", "224", 1, false, "255", fire: "0|"),
        new WeaponInfo("pistol", "Borchardt C93", "Gameplay/Weapons/SideArms/BorchardtC93/BorchardtC93", "Gameplay/Weapons/SideArms/BorchardtC93/BorchardtC93_Gunsway", "9", "359", 1, false, "390", fire: "0|"),
        new WeaponInfo("pistol", "Bull Dog", "Gameplay/Weapons/SideArms/Bulldog/Bulldog", "Gameplay/Weapons/SideArms/Bulldog/Bulldog_Gunsway", "6", "257", 1, false, "215", fire: "0|"),
        new WeaponInfo("pistol", "Frommer Stop", "Gameplay/Weapons/SideArms/FrommerStop/FrommerStop", "Gameplay/Weapons/SideArms/FrommerStop/FrommerStop_GunSway", "8", "449", 1, false, "320", fire: "0|"),
        new WeaponInfo("pistol", "Gasser M1870", "Gameplay/Weapons/SideArms/GasserM1870/GasserM1870", "Gameplay/Weapons/SideArms/GasserM1870/GasserM1870_Gunsway", "6", "179", 1, false, "230", fire: "2|3"),
        new WeaponInfo("pistol", "Kolibri", "Gameplay/Weapons/SideArms/Kolibri/Kolibri", "Gameplay/Weapons/SideArms/Kolibri/Kolibri_GunSway", "8", "449", 1, false, "200", fire: "0|"),
        new WeaponInfo("pistol", "Howdah Pistol (Lancaster)", "Gameplay/Weapons/SideArms/LancasterHowdah/LancasterHowdah", "Gameplay/Weapons/SideArms/LancasterHowdah/LancasterHowdah_Gunsway", "4", "257", 13, false, "333", fire: "0|"),
        new WeaponInfo("pistol", "Mars Automatic", "Gameplay/Weapons/SideArms/MarsAutoPistol/MarsAutoPistol", "Gameplay/Weapons/SideArms/MarsAutoPistol/MarsAutoPistol_Gunsway", "11", "199", 1, false, "530", fire: "0|"),
        new WeaponInfo("pistol", "Taschenpistole M1914 (Mauser)", "Gameplay/Weapons/SideArms/Mauser1914/Mauser1914", "Gameplay/Weapons/SideArms/Mauser1914/Mauser1914_GunSway", "9", "449", 1, false, "320", fire: "0|"),
        new WeaponInfo("pistol", "Auto Revolver (Webley-Fosbery)", "Gameplay/Weapons/SideArms/WebFosAutoRev/WebFosAutoRev", "Gameplay/Weapons/SideArms/WebFosAutoRev/WebFosAutoRev_Gunsway_455Webley", "6", "224", 1, false, "230", fire: "0|"),
        new WeaponInfo("pistol", "Mle 1903 (FN)", "Gameplay/Weapons/SideArms/FN1903/FN1903", "Gameplay/Weapons/SideArms/FN1903/FN1903_Gunsway", "8", "359", 1, false, "350", fire: "0|"),
        new WeaponInfo("pistol", "Nagant Revolver", "Xpack2/Gameplay/Weapons/NagantM1895/NagantM1895", "XPack2/Gameplay/Weapons/NagantM1895/NagantM1895_Gunsway", "7", "199", 1, false, "335", fire: "0|3"),
        new WeaponInfo("pistol", "Obrez Pistol", "Xpack2/Gameplay/Weapons/Obrez/Obrez", "Xpack2/Gameplay/Weapons/Obrez/Obrez_Gunsway", "5", "900", 1, false, "390", fire: "1|"),
        new WeaponInfo("pistol", "Webley Mk VI", "XPack4/Gameplay/Weapons/Webley_MK6/Webley_Mk6", "XPack4/Gameplay/Weapons/Webley_MK6/Webley_MK6_Gunsway", "6", "199", 1, false, "230", fire: "0|"),
        new WeaponInfo("pistol", "Peacekeeper (Single Action Army)", "Y201/Gameplay/Weapons/SingleActionArmyRevolver/SingleActionArmy", "Y201/Gameplay/Weapons/SingleActionArmyRevolver/SingleActionArmy_Gunsway", "6", "224", 1, false, "320", fire: "2|3"),
        new WeaponInfo("vehicle", "M1911 Extended", "Gameplay/Weapons/VehicleKits/1911Stock/M1911_Stock", "Gameplay/Weapons/VehicleKits/1911Stock/M1911_Stock_Gunsway", "15", "299", 1, false, "250", fire: "0|"),
        new WeaponInfo("vehicle", "C93 Carbine", "Gameplay/Weapons/VehicleKits/C93Carbine/C93Carbine", "Gameplay/Weapons/VehicleKits/C93Carbine/C93Carbine_Gunsway", "9", "359", 1, false, "390", fire: "0|"),
        new WeaponInfo("vehicle", "Mle 1903 Extended", "Gameplay/Weapons/VehicleKits/FN1903stock/FN1903stock", "Gameplay/Weapons/VehicleKits/FN1903stock/FN1903stock_Gunsway", "11", "359", 1, false, "350", fire: "0|"),
        new WeaponInfo("vehicle", "Frommer Stop Auto", "Gameplay/Weapons/VehicleKits/FrommerStopAuto/FrommerStopAuto", "Gameplay/Weapons/VehicleKits/FrommerStopAuto/FrommerStopAuto_Gunsway", "16", "900", 1, false, "350", fire: "2|0"),
        new WeaponInfo("vehicle", "P08 Artillerie", "Gameplay/Weapons/VehicleKits/LugerArtillery/LugerArtillery", "Gameplay/Weapons/VehicleKits/LugerArtillery/LugerArtillery_GunSway", "33", "299", 1, false, "370", fire: "0|"),
        new WeaponInfo("vehicle", "C96 Carbine (Mauser)", "Gameplay/Weapons/VehicleKits/MauserC96AutoPistol/MauserC96AutoPistol", "Gameplay/Weapons/VehicleKits/MauserC96AutoPistol/MauserC96AutoPistol_Gunsway", "20", "299", 1, false, "460", fire: "0|"),
        new WeaponInfo("vehicle", "Pieper M1893", "Gameplay/Weapons/VehicleKits/PieperCarbine/PieperCarbine", "Gameplay/Weapons/VehicleKits/PieperCarbine/PieperCarbine_GunSway", "9", "224", 1, false, "420", fire: "0|"),
        new WeaponInfo("vehicle", "Sawn Off (и инфильтратор)", "Gameplay/Weapons/VehicleKits/SawedOffShotgun/SawnOffShotgun", "Gameplay/Weapons/VehicleKits/SawedOffShotgun/SawnOffShotgun_GunSway", "2", "299", 12, false, "333", fire: "0|3"),
        new WeaponInfo("vehicle", "Repetierpistole M1912/P.16", "Gameplay/Weapons/VehicleKits/SteyrM1912_P16/SteyrM1912_P16", "Gameplay/Weapons/VehicleKits/SteyrM1912_P16/SteyrM1912_P16_Gunsway", "16", "900", 1, false, "350", fire: "3|0"),
        // Medic rifle grenade launcher: firing files only (no sway file); mag, rate, reload and fire mode only.
        new WeaponInfo("gadget", "Винтовочная граната медика: осколочная", "Gameplay/Gadgets/Medic/RifleLauncher/Frag_Firing", "", "1", "299", 1, false, "", fire: "0|"),
        new WeaponInfo("gadget", "Винтовочная граната медика: фугасная", "Gameplay/Gadgets/Medic/RifleLauncher/HE_Firing", "", "1", "299", 1, false, "", fire: "0|"),
        new WeaponInfo("gadget", "Винтовочная граната медика: дымовая", "Gameplay/Gadgets/Medic/RifleLauncher/Smoke_Firing", "", "1", "299", 1, false, "", fire: "0|"),
        // Seven new guns: one bullet, no bolt, no blast. Listed only when their files are there (see WeaponsWindow.sevenReady).
        new WeaponInfo("ported", "ZK-383", "gameplay/weapons/ports/zk383/weapon", "gameplay/weapons/ports/zk383/gunsway", "30", "720", 1, false, "495", fire: "2|0"),
        new WeaponInfo("ported", "Suomi KP/-31", "gameplay/weapons/ports/suomi/weapon", "gameplay/weapons/ports/suomi/gunsway", "50", "770", 1, false, "330", fire: "2|"),
        new WeaponInfo("ported", "MP 28", "gameplay/weapons/smg/mp28_bfv/mp28", "gameplay/weapons/smg/mp28_bfv/mp28_gunsway", "30", "670", 1, false, "345", fire: "2|"),
        new WeaponInfo("ported", "M1928A1", "gameplay/weapons/ports/m1928/weapon", "gameplay/weapons/ports/m1928/gunsway", "50", "720", 1, false, "330", fire: "2|"),
        new WeaponInfo("ported", "Type 2A", "gameplay/weapons/ports/type2a/weapon", "gameplay/weapons/ports/type2a/gunsway", "50", "1028", 1, false, "315", fire: "2|"),
        new WeaponInfo("ported", "AEK-971", "gameplay/weapons/ports/aek/weapon", "gameplay/weapons/ports/aek/gunsway", "31", "900", 1, false, "580", fire: "2|0"),
        new WeaponInfo("ported", "MG 42", "gameplay/weapons/ports/mg42/weapon", "gameplay/weapons/ports/mg42/gunsway", "250", "981", 1, true, "740", fire: "2|"),
    };

    const string Z = "Gameplay/Weapons/Common/ZoomLevels/";
    public static readonly ZoomInfo[] Zooms = {
        new ZoomInfo(Z + "DefaultIronSights", 1.25, "Механический прицел (1,25×)", "Iron sights (1.25×)", "Mira de hierro (1,25×)"),
        new ZoomInfo(Z + "1_25xZoom", 1.25, "Прицел 1,25×", "1.25× sight", "Mira 1,25×"),
        new ZoomInfo(Z + "1_5xZoom", 1.5, "Прицел 1,5×", "1.5× sight", "Mira 1,5×"),
        new ZoomInfo(Z + "2_0xZoom", 2, "Прицел 2×", "2× sight", "Mira 2×"),
        new ZoomInfo(Z + "2_5xZoom", 2.5, "Прицел 2,5×", "2.5× sight", "Mira 2,5×"),
        new ZoomInfo(Z + "3_0xZoom", 3, "Прицел 3×", "3× sight", "Mira 3×"),
        new ZoomInfo(Z + "3_5xZoom", 3.5, "Прицел 3,5×", "3.5× sight", "Mira 3,5×"),
        new ZoomInfo(Z + "4_0xZoom", 4, "Прицел 4×", "4× sight", "Mira 4×"),
        new ZoomInfo(Z + "5_0xZoom", 5, "Прицел 5×", "5× sight", "Mira 5×"),
        new ZoomInfo(Z + "6_0xZoom", 6, "Прицел 6×", "6× sight", "Mira 6×"),
        new ZoomInfo(Z + "8_0xZoom", 8, "Прицел 8×", "8× sight", "Mira 8×"),
        new ZoomInfo(Z + "10_0xZoom", 10, "Прицел 10×", "10× sight", "Mira 10×"),
        new ZoomInfo(Z + "AntiTank_IronSights", 2, "Tankgewehr и противотанковое (2×)", "Tankgewehr and anti-tank (2×)", "Tankgewehr y antitanque (2×)"),
    };
    // Choices for a sight's new magnification.
    public static readonly double[] Powers = { 1, 1.25, 1.5, 2, 2.5, 3, 3.5, 4, 5, 6, 8, 10, 12, 15, 20, 25, 30 };
}

// What the player chose. Stored in files\weapons.txt (tabs), the file install.ps1 reads:
//   W <weapon asset> <sway files a;b> key=value ...   keys: mag rof reload bolt recoil spread hip aim speed pellets heat blast radius fire fire2
//   Z <zoom asset> <new magnification>
//   F <flamethrower fire damage factor>
//   A <infiltrator artillery shells factor> <replenish factor> <flares factor> <at once>   ("" = as in the game)
internal sealed class WeaponSettings {
    // weapon asset -> key -> value as typed (invariant culture)
    public readonly Dictionary<string, Dictionary<string, string>> Weapons = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, string> Zooms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string Flame = "";
    // Infiltrator artillery: shells, replenish time, flares, at once ("" = as in the game)
    public string[] Artillery = { "", "", "", "" };

    public static string FileOf(string files) { return Path.Combine(files, "weapons.txt"); }

    public static WeaponSettings Load(string files) {
        var s = new WeaponSettings();
        string path = FileOf(files);
        if (!File.Exists(path)) return s;
        foreach (string raw in File.ReadAllLines(path, Encoding.UTF8)) {
            string[] p = raw.Trim('\uFEFF', '\r').Split('\t');
            if (p[0] == "W" && p.Length >= 3) {
                var values = new Dictionary<string, string>();
                foreach (string pair in p.Skip(3)) {
                    int at = pair.IndexOf('=');
                    if (at > 0) values[pair.Substring(0, at)] = pair.Substring(at + 1);
                }
                // An old file: spread=x is the same as hip=x and aim=x.
                string spread;
                if (values.TryGetValue("spread", out spread)) {
                    if (!values.ContainsKey("hip")) values["hip"] = spread;
                    if (!values.ContainsKey("aim")) values["aim"] = spread;
                    values.Remove("spread");
                }
                if (values.Count > 0) s.Weapons[p[1]] = values;
            }
            else if (p[0] == "Z" && p.Length >= 3) s.Zooms[p[1]] = p[2];
            else if (p[0] == "F" && p.Length >= 2) s.Flame = p[1];
            else if (p[0] == "A" && p.Length >= 4) s.Artillery = new[] { p[1], p[2], p[3], p.Length > 4 ? p[4] : "" };
        }
        return s;
    }

    public void Save(string files) {
        var lines = new List<string> { "# BF1 Bots Extra: weapon settings, written by the menu" };
        foreach (WeaponInfo w in WeaponCatalog.Weapons) {
            Dictionary<string, string> values;
            if (!Weapons.TryGetValue(w.Asset, out values) || values.Count == 0) continue;
            lines.Add("W\t" + w.Asset + "\t" + w.Sway + "\t" + string.Join("\t", values.OrderBy(v => v.Key).Select(v => v.Key + "=" + v.Value).ToArray()));
        }
        foreach (ZoomInfo z in WeaponCatalog.Zooms) {
            string power;
            if (Zooms.TryGetValue(z.Asset, out power) && power.Length > 0) lines.Add("Z\t" + z.Asset + "\t" + power);
        }
        if (Flame.Length > 0) lines.Add("F\t" + Flame);
        if (Artillery.Any(a => a.Length > 0)) lines.Add("A\t" + string.Join("\t", Artillery));
        File.WriteAllLines(FileOf(files), lines.ToArray(), new UTF8Encoding(false));
    }

    public bool Empty { get { return Weapons.Count == 0 && Zooms.Count == 0 && Flame.Length == 0 && Artillery.All(a => a.Length == 0); } }

    // Short fingerprint of the chosen settings ("" when none): a change means the mods must be installed again.
    public static string Signature(string files) {
        string path = FileOf(files);
        if (!File.Exists(path)) return "";
        string text = string.Join("\n", File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Length > 1 && (l[0] == 'W' || l[0] == 'Z' || l[0] == 'F' || l[0] == 'A') && l[1] == '\t').ToArray());
        if (text.Length == 0) return "";
        using (SHA1 sha = SHA1.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(3).Select(b => b.ToString("x2")).ToArray());
    }
}

// The window: a "Weapons" tab (the table of guns and the flamethrower factor) and a "Sights" tab. The rules are the
// same as before: a valid number is stored at once, a wrong one turns its cell red and is not stored.
internal sealed class WeaponsWindow : DarkWindow {
    // Table columns: the key of each column (ColKeys) is also the column name.
    const int ColName = 0, ColMag = 1, ColRof = 2, ColReload = 3, ColBolt = 4, ColRecoil = 5, ColHip = 6, ColAim = 7, ColSpeed = 8, ColPellets = 9, ColHeat = 10, ColBlast = 11, ColRadius = 12, ColFire = 13, ColFire2 = 14;
    static readonly string[] ColKeys = { "name", "mag", "rof", "reload", "bolt", "recoil", "hip", "aim", "speed", "pellets", "heat", "blast", "radius", "fire", "fire2" };
    static readonly double[] ColWidths = { 182, 60, 72, 76, 60, 68, 76, 76, 76, 60, 76, 80, 80, 112, 128 };
    static readonly Thickness CellMargin = new Thickness(3, 2, 3, 2);
    static readonly Brush BandA = Ui.Hex("#18191C"), BandB = Ui.Hex("#1C1E22"), HeadStrip = Ui.Hex("#24272C");

    private readonly string files;
    // The seven new guns are listed only when their mods are in files\mods.
    private readonly bool sevenReady;
    private readonly int language;
    private readonly string title;
    private readonly WeaponSettings settings;
    // "asset|key" -> the text typed in a red cell (not stored until it is valid)
    private readonly Dictionary<string, string> invalidText = new Dictionary<string, string>();
    private bool flameBad;
    private bool loading;
    private bool fireSyncing;

    private TabControl tabs;
    private ComboBox kindBox;
    private StackPanel rows;
    private TextBlock statusText;
    private TextBox flameBox;
    private StackPanel zoomRows;
    private ComboBox[] artilleryBoxes;

    public WeaponsWindow(string files, int language) : base(false, true) {
        this.files = files;
        sevenReady = Options.SevenReady(files);
        this.language = language;
        settings = WeaponSettings.Load(files);
        title = Say("Настройки оружия", "Weapon settings", "Ajustes de armas");
        Heading = title;

        tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = Say("Оружие", "Weapons", "Armas"), Content = BuildWeapons() });
        tabs.Items.Add(new TabItem { Header = Say("Прицелы", "Sights", "Miras"), Content = BuildSights() });

        Body = new GrowStack { Width = 1282, Margin = new Thickness(24, 18, 24, 20) }.Add(tabs, true).Add(BuildButtons());
    }

    // Selects a tab (0 weapons, 1 sights); used for screenshots.
    public void ShowTab(int index) {
        tabs.SelectedIndex = index;
    }

    private string Say(string ru, string en, string es) {
        return language == 0 ? ru : language == 1 ? en : es;
    }

    // ---- weapons tab ----------------------------------------------------------------------------------

    private GrowStack BuildWeapons() {
        List<string> kinds = new List<string> { Say("Все", "All", "Todas") };
        for (int i = 0; i < WeaponCatalog.Kinds.Length; i++) {
            if (WeaponCatalog.Kinds[i] == "ported" && !sevenReady) continue;
            kinds.Add(WeaponCatalog.KindNames[i][language]);
        }
        kindBox = Ui.Combo(kinds, 0);
        kindBox.Width = 260;
        TextBlock kindLabel = Ui.Label(Say("Класс:", "Class:", "Clase:"));
        kindLabel.Margin = new Thickness(0, 0, 10, 0);
        TextBlock hint = Ui.Note(Say("Пустая клетка — как в игре. Перезарядка, затвор и скорость пули: ×2 — вдвое быстрее. Отдача и разброс: ×0,5 — вдвое меньше, 0 — нет совсем. Разброс от бедра — когда стреляете не целясь, в прицеле — с правой кнопкой мыши. Перегрев: ×2 — вдвое больше выстрелов до перегрева, ×0,5 — вдвое меньше, 0 — без перегрева. Взрыв и радиус: только у взрывных снарядов.",
                                     "Empty cell = as in the game. Reload, bolt and bullet speed: ×2 = twice as fast. Recoil and spread: ×0.5 = half, 0 = none. Hip spread: firing without aiming; aimed spread: with the right mouse button. Overheat: ×2 = twice as many shots before it overheats, ×0.5 = half, 0 = no overheat. Blast and radius: explosive rounds only.",
                                     "Celda vacía = como el juego. Recarga, cerrojo y velocidad de bala: ×2 = el doble de rápido. Retroceso y dispersión: ×0,5 = la mitad, 0 = nada. Sin apuntar: disparando sin apuntar; apuntando: con el botón derecho del ratón. Sobrecalentamiento: ×2 = el doble de disparos antes de sobrecalentarse, ×0,5 = la mitad, 0 = sin sobrecalentar. Explosión y radio: solo proyectiles explosivos."));
        hint.Margin = new Thickness(24, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        DockPanel top = new DockPanel();
        foreach (UIElement e in new UIElement[] { kindLabel, kindBox, hint }) top.Children.Add(e);

        rows = new StackPanel();
        ScrollViewer scroll = new ScrollViewer {
            Margin = new Thickness(0, 8, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = rows
        };

        statusText = Ui.Note("");
        statusText.Margin = new Thickness(0, 10, 0, 0);
        statusText.MinHeight = 34;

        TextBlock flameLabel = Ui.Label(Say("Урон огня огнемёта ×", "Flamethrower fire damage ×", "Daño del fuego del lanzallamas ×"));
        flameLabel.Width = 330;
        flameLabel.Margin = new Thickness(0, 0, 10, 0);
        flameBox = new TextBox { Width = 90, Text = settings.Flame };
        ValidateFlame();
        flameBox.TextChanged += delegate { ValidateFlame(); };
        StackPanel flame = Ui.Row(flameLabel, flameBox);
        flame.Margin = new Thickness(0, 12, 0, 0);

        // Infiltrator artillery: three lists of ×1..×5 (shells, replenish time, flares) and "at once" (2 = as in the game). Empty = as in the game.
        string[] artilleryText = {
            Say("Артобстрел инфильтратора: снарядов", "Infiltrator artillery: shells", "Artillería del infiltrado: proyectiles"),
            Say("перезарядка", "replenish", "recarga"),
            Say("ракет", "flares", "bengalas"),
            Say("одновременно", "at once", "a la vez")
        };
        artilleryBoxes = new ComboBox[4];
        List<UIElement> artilleryItems = new List<UIElement>();
        for (int i = 0; i < 4; i++) {
            int k = i;
            TextBlock artilleryLabel = Ui.Label(artilleryText[i]);
            artilleryLabel.Margin = new Thickness(0, 0, 10, 0);
            string[] choices = i < 3 ? new[] { "×1", "×2", "×3", "×4", "×5" } : new[] { "2", "3", "4", "5", "6", "8", "10" };
            int artilleryIndex = 0;
            if (i < 3) {
                int value;
                artilleryIndex = int.TryParse(settings.Artillery[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 1 && value <= 5 ? value - 1 : 0;
            } else {
                int found = Array.IndexOf(choices, settings.Artillery[i]);
                artilleryIndex = found >= 0 ? found : 0;
            }
            ComboBox artilleryBox = Ui.Combo(choices, artilleryIndex);
            artilleryBox.Width = 70;
            artilleryBox.Margin = new Thickness(0, 0, 24, 0);
            artilleryBox.SelectionChanged += delegate {
                int at = artilleryBox.SelectedIndex;
                if (at == 0) settings.Artillery[k] = "";
                else settings.Artillery[k] = k < 3 ? (at + 1).ToString(CultureInfo.InvariantCulture) : choices[at];
            };
            artilleryBoxes[i] = artilleryBox;
            artilleryItems.Add(artilleryLabel);
            artilleryItems.Add(artilleryBox);
        }
        StackPanel artillery = Ui.Row(artilleryItems.ToArray());
        artillery.Margin = new Thickness(0, 12, 0, 0);
        TextBlock artilleryHint = Ui.Note(Say("×2: вдвое больше снарядов в залпе (18 → 36), ракета восстанавливается вдвое быстрее (60 → 30 с), вдвое больше ракет. Боты тоже. «Одновременно» — сколько обстрелов идут сразу (в игре 2, лишний гасит самый старый).",
                                              "×2: twice the shells per strike (18 → 36), the flare comes back twice as fast (60 → 30 s), twice the flares. Bots too. 'At once': how many strikes run together (2 in the game; one more cancels the oldest).",
                                              "×2: el doble de proyectiles (18 → 36), la bengala vuelve el doble de rápido (60 → 30 s), el doble de bengalas. También los bots. «A la vez»: cuántos bombardeos a la vez (2 en el juego; uno más cancela el más antiguo)."));
        artilleryHint.Margin = new Thickness(0, 4, 0, 0);

        kindBox.SelectionChanged += delegate { FillRows(); };
        FillRows();
        return new GrowStack().Add(top).Add(BuildHeader()).Add(scroll, true, 388).Add(statusText).Add(flame).Add(artillery).Add(artilleryHint);
    }

    private Grid ColumnGrid() {
        Grid g = new Grid();
        foreach (double width in ColWidths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return g;
    }

    private Border BuildHeader() {
        string[] headers = {
            Say("Оружие", "Weapon", "Arma"),
            Say("Магазин", "Magazine", "Cargador"),
            Say("Выстр./мин", "Rounds/min", "Disparos/min"),
            Say("Перезарядка ×", "Reload ×", "Recarga ×"),
            Say("Затвор ×", "Bolt ×", "Cerrojo ×"),
            Say("Отдача ×", "Recoil ×", "Retroceso ×"),
            Say("Разброс от бедра ×", "Hip spread ×", "Dispersión sin apuntar ×"),
            Say("Разброс в прицеле ×", "Aimed spread ×", "Dispersión apuntando ×"),
            Say("Скорость пули ×", "Bullet speed ×", "Velocidad bala ×"),
            Say("Дробь", "Pellets", "Perdigones"),
            Say("Перегрев ×", "Overheat ×", "Sobrecalentamiento ×"),
            Say("Урон взрыва ×", "Blast damage ×", "Daño explosión ×"),
            Say("Радиус взрыва ×", "Blast radius ×", "Radio explosión ×"),
            Say("1-й режим огня", "Fire mode 1", "Modo de fuego 1"),
            Say("2-й режим огня", "Fire mode 2", "Modo de fuego 2"),
        };
        Grid g = ColumnGrid();
        for (int c = 0; c < headers.Length; c++) {
            TextBlock t = new TextBlock {
                Text = headers[c], TextWrapping = TextWrapping.Wrap, FontFamily = Ui.Display, FontSize = 11,
                Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = c == 0 ? TextAlignment.Left : TextAlignment.Center, Margin = new Thickness(6, 6, 6, 6)
            };
            g.Children.Add(Ui.At(t, c));
        }
        g.Margin = new Thickness(0, 0, 10, 0);    // above the scroll bar of the rows
        return new Border { Background = HeadStrip, CornerRadius = new CornerRadius(4), Child = g };
    }

    // Refills the table with the class chosen in kindBox, showing the stored values.
    private void FillRows() {
        loading = true;
        WeaponInfo first = null;
        try {
            rows.Children.Clear();
            int kind = kindBox.SelectedIndex;
            foreach (WeaponInfo w in WeaponCatalog.Weapons) {
                if (w.Kind == "ported" && !sevenReady) continue;
                if (kind > 0 && w.Kind != WeaponCatalog.Kinds[kind - 1]) continue;
                if (first == null) first = w;
                Brush band = rows.Children.Count % 2 == 0 ? BandA : BandB;
                rows.Children.Add(BuildRow(w, band));
            }
        } finally {
            loading = false;
        }
        ShowStatus(first);
    }

    private Border BuildRow(WeaponInfo w, Brush band) {
        Grid g = ColumnGrid();
        TextBlock name = Ui.Label(w.Name);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(6, 0, 6, 0);
        name.ToolTip = w.Name;
        g.Children.Add(Ui.At(name, ColName));
        for (int c = ColMag; c <= ColPellets; c++) {
            string key = ColKeys[c];
            bool editable = (key != "pellets" || w.Pellets > 1) && (key != "bolt" || w.Bolt) && (w.Kind != "gadget" || key == "mag" || key == "rof" || key == "reload");
            g.Children.Add(Ui.At(CellBox(w, key, editable), c));
        }
        g.Children.Add(Ui.At(CellBox(w, "heat", w.Heat), ColHeat));
        for (int c = ColBlast; c <= ColRadius; c++) {
            string key = ColKeys[c];
            g.Children.Add(Ui.At(CellBox(w, key, w.Blast.Length > 0), c));
        }
        AddFireBoxes(g, w);
        return new Border { Background = band, Child = g };
    }

    // A number cell. Not editable: an empty dim block.
    private TextBox CellBox(WeaponInfo w, string key, bool editable) {
        TextBox box = new TextBox { Margin = CellMargin };
        string tip = TipFor(w, key);
        if (tip.Length > 0) box.ToolTip = tip;
        if (!editable) {
            box.IsEnabled = false;
            box.Background = Ui.Disabled;
            ToolTipService.SetShowOnDisabled(box, true);
            return box;
        }
        box.Text = ShownText(w.Asset, key);
        Paint(box, invalidText.ContainsKey(w.Asset + "|" + key));
        box.TextChanged += delegate { if (!loading) Typed(w, key, box); };
        box.GotKeyboardFocus += delegate { ShowStatus(w); };
        return box;
    }

    // Name of a fire mode code (see tools/weapons/fire.txt).
    private string ModeName(int code) {
        switch (code) {
            case 0: return Say("одиночный", "single", "tiro a tiro");
            case 1: return Say("затвор", "bolt", "cerrojo");
            case 2: return Say("автомат", "automatic", "automático");
            case 3: return Say("очередь", "burst", "ráfaga");
            default: return "?";
        }
    }

    // A fire mode code from a stored value; -1 = no key.
    private static int CodeOf(string s) {
        int v;
        if (s == null || !int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return -1;
        return v;
    }

    // The text of a fire mode list entry: a mode name, or "none" for -1.
    private string FireLabel(int code) {
        return code < 0 ? Say("нет", "none", "ninguno") : ModeName(code);
    }

    // The keys to store for the two picked entries: a from the first list, b from the second (-1 = none).
    // Result: fire and fire2, -1 = no key (the game's own mode). Stored keys are read back by FireShown.
    internal static Tuple<int, int> FireToStore(int main, int second, int a, int b) {
        // The first entry of both lists on a gun with the same mode twice in the game: no keys at all.
        if (main == second && a == main && b == second) return Tuple.Create(-1, -1);
        // The same mode in both lists counts as "none" in the second one.
        if (b == a) b = -1;
        // "none" in the second list of a gun with two modes in the game: both keys take the first mode.
        if (b == -1 && second >= 0) return Tuple.Create(a, a);
        int fire = a == main ? -1 : a;
        int fire2 = b == second ? -1 : b;
        return Tuple.Create(fire, fire2);
    }

    // The entries shown for the stored keys f and f2 (-1 = no key): the first list and the second (-1 = none).
    // Without any stored key the game's own pair is shown, even when both modes are the same.
    internal static Tuple<int, int> FireShown(int main, int second, int f, int f2) {
        int first = f < 0 ? main : f;
        int shown = f2 < 0 ? second : f2;
        // With a stored key, a second mode equal to the first one is shown as "none".
        if ((f >= 0 || f2 >= 0) && shown == first) shown = -1;
        return Tuple.Create(first, shown);
    }

    // The two fire mode lists of a gun, in columns ColFire and ColFire2. Their picks set the fire and fire2 keys
    // (see FireToStore). Pairs are offered to every gun, the installer adds the missing second mode.
    private void AddFireBoxes(Grid g, WeaponInfo w) {
        if (w.Fire.Length == 0) {
            g.Children.Add(Ui.At(new ComboBox { IsEnabled = false, Background = Ui.Disabled }, ColFire));
            g.Children.Add(Ui.At(new ComboBox { IsEnabled = false, Background = Ui.Disabled }, ColFire2));
            return;
        }
        string[] parts = w.Fire.Split('|');
        int main = int.Parse(parts[0], CultureInfo.InvariantCulture);
        bool dual = parts.Length > 1 && parts[1].Length > 0;
        int second = dual ? int.Parse(parts[1], CultureInfo.InvariantCulture) : -1;
        string gameModes = ModeName(main) + (dual ? " ⇄ " + ModeName(second) : "");
        string gameNote = Say("В игре: ", "In the game: ", "En el juego: ") + gameModes + ". " + Say(
            "Второй режим включается кнопкой режима огня из настроек управления игры (обычно V). Затвор и звук остаются прежними. Боты в игре не проверены.",
            "The second mode is switched with the fire mode key from the game's controls settings (usually V). Bolt animation and sound stay as before. Bots are not tested in the game.",
            "El segundo modo se cambia con la tecla de modo de fuego de los controles del juego (normalmente V). La animación del cerrojo y el sonido siguen siendo los mismos. Los bots no se han probado en el juego.");

        // First list: the game's mode, then the other single modes. Second list: the game's second mode (-1 = none),
        // then the other single modes, and "none" last when the game has a second mode.
        List<int> firstCodes = new List<int> { main };
        List<int> secondCodes = new List<int> { second };
        foreach (int code in new[] { 0, 2, 3 }) {
            if (code != main) firstCodes.Add(code);
            if (code != second) secondCodes.Add(code);
        }
        if (second >= 0) secondCodes.Add(-1);
        List<string> firstLabels = firstCodes.Select(c => FireLabel(c)).ToList();
        // On a gun whose V key also changes the sight distance, each mode in the second list gets a warning sign (not "none").
        List<string> secondLabels = secondCodes.Select(c => w.Zeroing && c >= 0 ? "⚠ " + FireLabel(c) : FireLabel(c)).ToList();

        Tuple<int, int> shown = FireShown(main, second, CodeOf(Stored(w.Asset, "fire")), CodeOf(Stored(w.Asset, "fire2")));
        ComboBox firstBox = Ui.Combo(firstLabels, Math.Max(0, firstCodes.IndexOf(shown.Item1)));
        ComboBox secondBox = Ui.Combo(secondLabels, Math.Max(0, secondCodes.IndexOf(shown.Item2)));
        firstBox.Margin = CellMargin;
        secondBox.Margin = CellMargin;
        string tip = w.Zeroing ? gameNote + "\n" + ZeroingNote() : gameNote;
        firstBox.ToolTip = tip;
        secondBox.ToolTip = tip;
        PaintMode(firstBox, shown.Item1 == main);
        PaintMode(secondBox, shown.Item2 == second);

        // A pick in either list: store the keys, and show the second list as "none" when the pick made it equal to the first.
        Action pick = delegate {
            if (loading || fireSyncing || firstBox.SelectedIndex < 0 || secondBox.SelectedIndex < 0) return;
            Tuple<int, int> keys = FireToStore(main, second, firstCodes[firstBox.SelectedIndex], secondCodes[secondBox.SelectedIndex]);
            SetStored(w.Asset, "fire", keys.Item1 < 0 ? null : keys.Item1.ToString(CultureInfo.InvariantCulture));
            SetStored(w.Asset, "fire2", keys.Item2 < 0 ? null : keys.Item2.ToString(CultureInfo.InvariantCulture));
            Tuple<int, int> now = FireShown(main, second, keys.Item1, keys.Item2);
            fireSyncing = true;
            try {
                secondBox.SelectedIndex = Math.Max(0, secondCodes.IndexOf(now.Item2));
            } finally {
                fireSyncing = false;
            }
            PaintMode(firstBox, now.Item1 == main);
            PaintMode(secondBox, now.Item2 == second);
            ShowStatus(w);
        };
        firstBox.SelectionChanged += delegate { pick(); };
        secondBox.SelectionChanged += delegate { pick(); };
        firstBox.GotKeyboardFocus += delegate { ShowStatus(w); };
        secondBox.GotKeyboardFocus += delegate { ShowStatus(w); };
        g.Children.Add(Ui.At(firstBox, ColFire));
        g.Children.Add(Ui.At(secondBox, ColFire2));
    }

    // A fire mode list shows its text in the accent colour when its entry is not the game's mode.
    private static void PaintMode(ComboBox box, bool game) {
        box.Foreground = game ? Ui.Text : Ui.Accent;
    }

    // Paints a cell: red when its text is wrong, orange when it holds a value.
    private static void Paint(TextBox box, bool bad) {
        box.Background = bad ? Ui.Bad : Ui.FieldBack;
        box.Foreground = !bad && box.Text.Trim().Length > 0 ? Ui.Accent : Ui.Text;
    }

    // The text of a cell changed: store a valid value at once, or mark the cell red.
    private void Typed(WeaponInfo w, string key, TextBox box) {
        string id = w.Asset + "|" + key;
        string raw = box.Text.Trim();
        if (raw.Length == 0) {
            invalidText.Remove(id);
            SetStored(w.Asset, key, null);
            Paint(box, false);
            return;
        }
        string stored;
        if (CheckValue(key, raw, out stored)) {
            invalidText.Remove(id);
            SetStored(w.Asset, key, stored);
            Paint(box, false);
        } else {
            invalidText[id] = raw;
            Paint(box, true);
        }
    }

    private string ShownText(string asset, string key) {
        string raw;
        if (invalidText.TryGetValue(asset + "|" + key, out raw)) return raw;
        return Stored(asset, key);
    }

    private string TipFor(WeaponInfo w, string key) {
        string game = Say("В игре: ", "In the game: ", "En el juego: ");
        switch (key) {
            case "mag": return game + (w.Magazine.Length == 0 ? "—" : w.Magazine);
            case "rof": return game + w.Rate;
            case "pellets": return game + w.Pellets.ToString(CultureInfo.InvariantCulture);
            case "speed": return game + (w.Speed.Length == 0 ? "—" : w.Speed + Say(" м/с", " m/s", " m/s"));
            case "blast": return w.Blast.Length == 0 ? "" : game + w.Blast.Split('|')[0];
            case "radius": return w.Blast.Length == 0 ? "" : game + w.Blast.Split('|')[1] + Say(" м", " m", " m");
            default: return "×1";
        }
    }

    // Warning for a gun whose V key also changes the sight distance (WeaponInfo.Zeroing).
    private string ZeroingNote() {
        return Say("⚠ Кнопка V у этого ствола уже меняет дальность прицела (75, 150, 300 м). Второй режим огня будет на той же кнопке.",
                   "⚠ The V key already changes this gun's sight distance (75, 150, 300 m). The second fire mode will share that key.",
                   "⚠ La tecla V ya cambia la distancia de la mira de esta arma (75, 150, 300 m). El segundo modo de fuego usará la misma tecla.");
    }

    // The line under the table: the chosen gun (null = none).
    private void ShowStatus(WeaponInfo w) {
        if (w == null) {
            statusText.Text = "";
            return;
        }
        string text = w.Name + " — " + Say("в игре: магазин ", "in the game: magazine ", "en el juego: cargador ")
            + (w.Magazine.Length == 0 ? "—" : w.Magazine) + ", " + w.Rate
            + Say(" выстр./мин", " rounds/min", " disparos/min");
        if (w.Pellets > 1) text += ", " + Say("дробь ", "pellets ", "perdigones ") + w.Pellets.ToString(CultureInfo.InvariantCulture);
        if (w.Speed.Length > 0) text += ", " + Say("пуля ", "bullet ", "bala ") + w.Speed + Say(" м/с", " m/s", " m/s");
        if (w.Blast.Length > 0) {
            string[] b = w.Blast.Split('|');
            text += ", " + Say("взрыв ", "blast ", "explosión ") + b[0] + Say(" урона в радиусе ", " damage within ", " de daño en un radio de ") + b[1] + Say(" м", " m", " m");
        }
        if (!w.Zeroing) {
            statusText.Text = text;
            return;
        }
        // The warning goes on its own line in the accent colour.
        statusText.Inlines.Clear();
        statusText.Inlines.Add(new Run(text));
        statusText.Inlines.Add(new LineBreak());
        statusText.Inlines.Add(new Run(ZeroingNote()) { Foreground = Ui.Accent });
    }

    private string Stored(string asset, string key) {
        Dictionary<string, string> values;
        string v = null;
        if (settings.Weapons.TryGetValue(asset, out values)) values.TryGetValue(key, out v);
        return v;
    }

    private void SetStored(string asset, string key, string value) {
        Dictionary<string, string> values;
        if (value == null) {
            if (settings.Weapons.TryGetValue(asset, out values)) {
                values.Remove(key);
                if (values.Count == 0) settings.Weapons.Remove(asset);
            }
            return;
        }
        if (!settings.Weapons.TryGetValue(asset, out values)) {
            values = new Dictionary<string, string>();
            settings.Weapons[asset] = values;
        }
        values[key] = value;
    }

    // Parses a number typed with "," or "." and checks its range; stored is the invariant text to save.
    private static bool CheckValue(string key, string text, out string stored) {
        stored = null;
        double v;
        if (!double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
        double lo, hi;
        bool whole = false;
        switch (key) {
            case "mag": lo = 1; hi = 1000; whole = true; break;
            case "rof": lo = 1; hi = 3000; whole = true; break;
            case "pellets": lo = 1; hi = 100; whole = true; break;
            case "reload": case "bolt": case "flame": lo = 0.1; hi = 10; break;
            case "speed": lo = 0.25; hi = 5; break;
            case "radius": lo = 0.1; hi = 5; break;
            default: lo = 0; hi = 10; break;
        }
        if (double.IsNaN(v) || v < lo || v > hi) return false;
        if (whole) {
            if (v != Math.Floor(v)) return false;
            stored = ((int)v).ToString(CultureInfo.InvariantCulture);
        } else {
            stored = v.ToString("0.###", CultureInfo.InvariantCulture);
        }
        return true;
    }

    private void ValidateFlame() {
        string raw = flameBox.Text.Trim();
        string stored;
        if (raw.Length == 0) {
            settings.Flame = "";
            flameBad = false;
        } else if (CheckValue("flame", raw, out stored)) {
            settings.Flame = stored;
            flameBad = false;
        } else {
            flameBad = true;
        }
        Paint(flameBox, flameBad);
    }

    // ---- sights tab -----------------------------------------------------------------------------------

    private GrowStack BuildSights() {
        TextBlock hint = Ui.Note(Say("Новая кратность действует на все стволы с таким прицелом. Чувствительность мыши в прицеле пересчитывается сама.",
                                     "The new magnification applies to every gun with that sight. Mouse sensitivity in the sight is adjusted for you.",
                                     "El nuevo aumento vale para todas las armas con esa mira. La sensibilidad del ratón se ajusta sola."));
        zoomRows = new StackPanel();
        FillZooms();
        ScrollViewer scroll = new ScrollViewer {
            Margin = new Thickness(0, 8, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = zoomRows
        };
        return new GrowStack().Add(hint).Add(scroll, true, 592);
    }

    private void FillZooms() {
        zoomRows.Children.Clear();
        CultureInfo culture = CultureInfo.GetCultureInfo(language == 1 ? "en-US" : "ru-RU");
        List<string> choices = new List<string> { Say("как в игре", "as in the game", "como el juego") };
        foreach (double p in WeaponCatalog.Powers) choices.Add(p.ToString("0.##", culture) + "×");
        foreach (ZoomInfo z in WeaponCatalog.Zooms) {
            TextBlock label = Ui.Label(z.Label[language]);
            label.Width = 440;
            label.Margin = new Thickness(0, 0, 12, 0);
            ComboBox box = Ui.Combo(choices, PowerIndex(z.Asset));
            box.Width = 200;
            box.SelectionChanged += delegate { SetZoom(z, box.SelectedIndex); };
            StackPanel row = Ui.Row(label, box);
            row.Margin = new Thickness(0, 3, 0, 3);
            zoomRows.Children.Add(row);
        }
    }

    // Index in the sight's combo: 0 = as in the game, n = Powers[n - 1].
    private int PowerIndex(string asset) {
        string s;
        if (!settings.Zooms.TryGetValue(asset, out s) || string.IsNullOrEmpty(s)) return 0;
        double v;
        if (!double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return 0;
        for (int i = 0; i < WeaponCatalog.Powers.Length; i++)
            if (Math.Abs(WeaponCatalog.Powers[i] - v) < 1e-9) return i + 1;
        return 0;
    }

    private void SetZoom(ZoomInfo z, int index) {
        if (index <= 0) settings.Zooms.Remove(z.Asset);
        else settings.Zooms[z.Asset] = WeaponCatalog.Powers[index - 1].ToString(CultureInfo.InvariantCulture);
    }

    // ---- buttons --------------------------------------------------------------------------------------

    private Grid BuildButtons() {
        Grid bar = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Button reset = Ui.Button(Say("Сбросить всё", "Reset all", "Restablecer todo"), ResetAll);
        reset.Width = 180;
        bar.Children.Add(Ui.At(reset, 0));

        Button save = Ui.Primary(Say("Сохранить", "Save", "Guardar"), SaveAll);
        save.Width = 170;
        save.Height = 40;
        save.FontSize = 16;
        save.IsDefault = true;
        Button cancel = Ui.Button(Say("Отмена", "Cancel", "Cancelar"), null);
        cancel.Width = 130;
        cancel.IsCancel = true;
        cancel.Click += delegate { DialogResult = false; };

        bar.Children.Add(Ui.At(Ui.Row(save, cancel), 2));
        return bar;
    }

    private void ResetAll() {
        string question = Say("Сбросить все настройки оружия и прицелов?", "Reset all weapon and sight settings?", "¿Restablecer todos los ajustes de armas y miras?");
        if (!Dialog.Show(this, question, title, DialogKind.YesNo)) return;
        settings.Weapons.Clear();
        settings.Zooms.Clear();
        settings.Flame = "";
        for (int i = 0; i < settings.Artillery.Length; i++) settings.Artillery[i] = "";
        foreach (ComboBox box in artilleryBoxes) box.SelectedIndex = 0;
        invalidText.Clear();
        flameBox.Text = "";
        ValidateFlame();
        FillRows();
        FillZooms();
    }

    private void SaveAll() {
        if (invalidText.Count > 0 || flameBad) {
            Dialog.Show(this, Say("Исправьте красные клетки.", "Fix the red cells.", "Corrige las celdas rojas."), title, DialogKind.Warning);
            return;
        }
        try {
            settings.Save(files);
        } catch (Exception ex) {
            Dialog.Show(this, ex.Message, title, DialogKind.Warning);
            return;
        }
        DialogResult = true;
    }
}
