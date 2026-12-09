// Weapon settings of the BF1 Bots Extra menu: the list of guns, the file the menu writes (weapons.txt) and its window.
// install.ps1 turns weapons.txt into one mod with Weapons.cs. Values are the game's own, read from its files.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal sealed class WeaponInfo {
    public readonly string Kind, Name, Asset, Sway, Magazine, Rate;
    public readonly int Pellets;
    public readonly bool Heat;
    public WeaponInfo(string kind, string name, string asset, string sway, string magazine, string rate, int pellets, bool heat) {
        Kind = kind; Name = name; Asset = asset; Sway = sway; Magazine = magazine; Rate = rate; Pellets = pellets; Heat = heat;
    }
}

internal sealed class ZoomInfo {
    public readonly string Asset;
    public readonly double Power;          // magnification in the game
    public readonly string[] Label;        // Russian, English, Spanish
    public ZoomInfo(string asset, double power, string ru, string en, string es) { Asset = asset; Power = power; Label = new[] { ru, en, es }; }
}

internal static class WeaponCatalog {
    // Kinds: elite, lmg, smg, semi, bolt, shotgun, pistol, vehicle (tanker and pilot guns).
    public static readonly string[] Kinds = { "elite", "lmg", "smg", "semi", "bolt", "shotgun", "pistol", "vehicle" };
    public static readonly string[][] KindNames = {
        new[] { "Элитные классы", "Elite classes", "Clases de élite" },
        new[] { "Пулемёты", "Light machine guns", "Ametralladoras ligeras" },
        new[] { "Пистолеты-пулемёты", "Submachine guns", "Subfusiles" },
        new[] { "Самозарядные винтовки", "Self-loading rifles", "Fusiles semiautomáticos" },
        new[] { "Винтовки с затвором", "Bolt-action rifles", "Fusiles de cerrojo" },
        new[] { "Дробовики", "Shotguns", "Escopetas" },
        new[] { "Пистолеты", "Sidearms", "Pistolas" },
        new[] { "Оружие танкиста и пилота", "Tanker and pilot guns", "Armas de tanquista y piloto" },
    };

    public static readonly WeaponInfo[] Weapons = {
        new WeaponInfo("elite", "MG 08/15 (часовой)", "Gameplay/Weapons/FieldKits/ArmoredLMG/MaximMG0815", "Gameplay/Weapons/FieldKits/ArmoredLMG/MaximMG0815_GunSway_Arditi;Gameplay/Weapons/FieldKits/ArmoredLMG/MaximMG0815_GunSway", "200", "430", 1, true),
        new WeaponInfo("elite", "Villar Perosa (часовой)", "Gameplay/Weapons/FieldKits/VillarPerosa/VillarPerosa", "Gameplay/Weapons/FieldKits/VillarPerosa/VillarPerosa_Gunsway", "25", "900", 2, false),
        new WeaponInfo("elite", "Tankgewehr M1918", "Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr", "Gameplay/Weapons/FieldKits/TankGewehr/TankGewehr_GunSway", "1", "320", 1, false),
        new WeaponInfo("elite", "Wex (огнемёт)", "Gameplay/Weapons/FieldKits/FlameThrower/FlameThrower", "Gameplay/Weapons/FieldKits/FlameThrower/FlameThrower_GunSway", "", "900", 1, true),
        new WeaponInfo("lmg", "Lewis Gun", "Gameplay/Weapons/LMG/LewisMG/LewisMG", "Gameplay/Weapons/LMG/LewisMG/LewisMG_GunSway", "47", "550", 1, true),
        new WeaponInfo("lmg", "Madsen MG", "Gameplay/Weapons/LMG/MadsenMG/MadsenMG", "Gameplay/Weapons/LMG/MadsenMG/MadsenMG_GunSway", "31", "540", 1, true),
        new WeaponInfo("lmg", "Benet-Mercié (Hotchkiss M1909)", "Gameplay/Weapons/LMG/HotchkissM1909/HotchkissM1909", "Gameplay/Weapons/LMG/HotchkissM1909/HotchkissM1909_Gunsway", "30", "450", 1, true),
        new WeaponInfo("lmg", "MG15 n.A. (Bergmann 1915)", "Gameplay/Weapons/LMG/Bergmann1915MG/Bergmann1915MG", "Gameplay/Weapons/LMG/Bergmann1915MG/Bergmann1915MG_GunSway", "100", "500", 1, true),
        new WeaponInfo("lmg", "BAR M1918", "Gameplay/Weapons/LMG/BARM1918/BARM1918", "Gameplay/Weapons/LMG/BARM1918/BARM1918_Gunsway", "20", "600", 1, true),
        new WeaponInfo("lmg", "Huot Automatic", "Gameplay/Weapons/LMG/HuotAutoRifle/HuotAutoRifle", "Gameplay/Weapons/LMG/HuotAutoRifle/HuotAutoRifle_GunSway", "26", "550", 1, true),
        new WeaponInfo("lmg", "Chauchat", "Xpack1/Gameplay/Weapons/Chauchat/Chauchat2", "Xpack1/Gameplay/Weapons/Chauchat/Chauchat_Gunsway", "20", "359", 1, true),
        new WeaponInfo("lmg", "Parabellum MG14/17", "Xpack2/Gameplay/Weapons/ParabellumLMG/ParabellumLMG", "Xpack2/Gameplay/Weapons/ParabellumLMG/ParabellumLMG_GunSway", "100", "700", 1, true),
        new WeaponInfo("lmg", "Perino Model 1908", "Xpack2/Gameplay/Weapons/PerinoM1908/PerinoM1908", "Xpack2/Gameplay/Weapons/PerinoM1908/PerinoM1908_Gunsway", "120", "450", 1, true),
        new WeaponInfo("lmg", "M1917 MG (Browning)", "XPack3/Gameplay/Weapons/BrowningM1917/BrowningM1917", "Xpack3/Gameplay/Weapons/BrowningM1917/BrowningM1917_GunSway", "250", "500", 1, true),
        new WeaponInfo("lmg", "MG 08/18", "XPack4/Gameplay/Weapons/MG0818/MG0818", "XPack4/Gameplay/Weapons/MG0818/MG0818_Gunsway", "100", "600", 1, true),
        new WeaponInfo("lmg", "BAR M1918A2", "Y201/Gameplay/Weapons/BARM1918A2A2/BARM1918A2", "Y201/Gameplay/Weapons/BARM1918A2A2/BARM1918A2_Gunsway", "20", "600", 1, true),
        new WeaponInfo("lmg", "Lewis (Winchester Burton)", "Y201/Gameplay/Weapons/WinchesterBurtonLMG/WinchesterBurton", "Y201/Gameplay/Weapons/WinchesterBurtonLMG/WinchesterBurton_Gunsway", "20", "830", 1, true),
        new WeaponInfo("smg", "MP 18", "Gameplay/Weapons/SMG/MP18/MP18", "Gameplay/Weapons/SMG/MP18/MP18_GunSway", "32", "550", 1, false),
        new WeaponInfo("smg", "Automatico M1918", "Gameplay/Weapons/SMG/BerettaM1918/BerettaM1918", "Gameplay/Weapons/SMG/BerettaM1918/BerettaM1918_Gunsway", "25", "900", 1, false),
        new WeaponInfo("smg", "Hellriegel 1915", "Gameplay/Weapons/SMG/Hellriegel1915/Hellriegel1915", "Gameplay/Weapons/SMG/Hellriegel1915/Hellriegel1915_GunSway", "60", "650", 1, true),
        new WeaponInfo("smg", "Ribeyrolles 1918", "Xpack1/Gameplay/Weapons/Ribeyrolles/Ribeyrolles", "Xpack1/Gameplay/Weapons/Ribeyrolles/Ribeyrolles_GunSway", "25", "550", 1, false),
        new WeaponInfo("smg", "Fedorov Avtomat", "Xpack2/Gameplay/Weapons/FedorovAvtomat/FedorovAvtomat", "Xpack2/Gameplay/Weapons/FedorovAvtomat/FedorovAvtomat_GunSway", "21", "299", 1, false),
        new WeaponInfo("smg", "Maxim SMG", "Xpack2/Gameplay/Weapons/MaximSMG/MaximSMG", "Xpack2/Gameplay/Weapons/MaximSMG/MaximSMG_GunSway", "81", "770", 1, true),
        new WeaponInfo("smg", "M1917 Trench Carbine", "XPack3/Gameplay/Weapons/Mauser1917Trench/Mauser1917Trench", "Xpack3/Gameplay/Weapons/Mauser1917Trench/Mauser1917Trench_Gunsway", "20", "299", 1, false),
        new WeaponInfo("smg", "SMG 08/18 (Chauchat SMG)", "XPack4/Gameplay/Weapons/ChauchatSMG/ChauchatSMGNew", "XPack4/Gameplay/Weapons/ChauchatSMG/ChauchatSMG_Gunsway", "9", "449", 1, false),
        new WeaponInfo("smg", "Fedorov-Degtyarev", "Y201/Gameplay/Weapons/FedorovDegtyarev/FedorovDegtyarev", "Y201/Gameplay/Weapons/FedorovDegtyarev/FedorovDegtyarev_GunSway", "21", "299", 1, false),
        new WeaponInfo("smg", "M1919 Thompson", "Y201/Gameplay/Weapons/M1919Thompson/M1919Thompson", "Y201/Gameplay/Weapons/M1919Thompson/M1919Thompson_Gunsway", "25", "830", 1, false),
        new WeaponInfo("smg", "Annihilator", "Y201/Gameplay/Weapons/M1919Thompson/M1919ThompsonAnnihilator", "Y201/Gameplay/Weapons/M1919Thompson/M1919Thompson_Gunsway", "25", "830", 1, false),
        new WeaponInfo("semi", "Cei-Rigotti", "Gameplay/Weapons/SemiAuto/CeiRigottiM1895/CeiRigottiM1895", "Gameplay/Weapons/SemiAuto/CeiRigottiM1895/CeiRigottiM1895_GunSway", "10", "299", 1, false),
        new WeaponInfo("semi", "Selbstlader 1906 (Luger 1906)", "Gameplay/Weapons/SemiAuto/Luger1906/Luger1906", "Gameplay/Weapons/SemiAuto/Luger1906/Luger1906_GunSway", "5", "299", 1, false),
        new WeaponInfo("semi", "Selbstlader M1916 (Mauser SL1916)", "Gameplay/Weapons/SemiAuto/MauserSL1916/MauserSL1916", "Gameplay/Weapons/SemiAuto/MauserSL1916/MauserSL1916_Gunsway", "26", "224.5", 1, false),
        new WeaponInfo("semi", "Mondragón", "Gameplay/Weapons/SemiAuto/Mondragon/Mondragon", "Gameplay/Weapons/SemiAuto/Mondragon/Mondragon_GunSway", "10", "257", 1, false),
        new WeaponInfo("semi", "Autoloading 8 (Remington Model 8)", "Gameplay/Weapons/SemiAuto/RemingtonModel8/RemingtonModel8", "Gameplay/Weapons/SemiAuto/RemingtonModel8/RemingtonModel8_GunSway", "5", "359", 1, false),
        new WeaponInfo("semi", "Model 10-A / M1907 SL (Winchester M1907)", "Gameplay/Weapons/SemiAuto/WinchesterM1907/WinchesterM1907", "Gameplay/Weapons/SemiAuto/WinchesterM1907/WinchesterM1907_GunSway", "21", "299", 1, false),
        new WeaponInfo("semi", "RSC 1917", "Xpack1/Gameplay/Weapons/RSC1917/RSC1917", "Xpack1/Gameplay/Weapons/RSC1917/RSC1917_Gunsway", "6", "179.9", 1, false),
        new WeaponInfo("semi", "General Liu Rifle", "Xpack2/Gameplay/Weapons/GeneralLiuRifle/GeneralLiuRifle", "Xpack2/Gameplay/Weapons/GeneralLiuRifle/GeneralLiuRifle_GunSway;Xpack2/Gameplay/Weapons/GeneralLiuRifle/GeneralLiuRifle_GunSway_SPB", "6", "299", 1, false),
        new WeaponInfo("semi", "Farquhar-Hill", "XPack3/Gameplay/Weapons/FarquharHill/FarquharHill", "XPack3/Gameplay/Weapons/FarquharHill/FarquharHill_Gunsway", "26", "224.5", 1, false),
        new WeaponInfo("semi", "Howell Automatic", "XPack4/Gameplay/Weapons/BSAHowellM1916/BSAHowellM1916", "XPack4/Gameplay/Weapons/BSAHowellM1916/BSAHowellM1916_Gunsway", "21", "257", 1, false),
        new WeaponInfo("bolt", "Gewehr 98", "Gameplay/Weapons/SingleAction/Gewehr98/Gewehr98", "Gameplay/Weapons/SingleAction/Gewehr98/Gewehr98_GunSway", "5", "900", 1, false),
        new WeaponInfo("bolt", "SMLE MKIII", "Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/LeeEnfieldSMLE", "Gameplay/Weapons/SingleAction/LeeEnfieldSMLE/LeeEnfieldSMLE_GunSway", "10", "900", 1, false),
        new WeaponInfo("bolt", "Martini-Henry", "Gameplay/Weapons/SingleAction/MartiniHenry/MartiniHenry", "Gameplay/Weapons/SingleAction/MartiniHenry/MartiniHenry_GunSway", "1", "900", 1, false),
        new WeaponInfo("bolt", "M1903 (Springfield)", "Gameplay/Weapons/SingleAction/SpringfieldM1903/SpringfieldM1903", "Gameplay/Weapons/SingleAction/SpringfieldM1903/SpringfieldM1903_GunSway;Gameplay/Weapons/SingleAction/SpringfieldM1903/SpringfieldM1903_GunSway_Pedersen", "5", "900", 1, false),
        new WeaponInfo("bolt", "Gewehr M.95 (Steyr-Mannlicher)", "Gameplay/Weapons/SingleAction/SteyrManM1895/SteyrManM1895", "Gameplay/Weapons/SingleAction/SteyrManM1895/SteyrManM1895_GunSway", "5", "900", 1, false),
        new WeaponInfo("bolt", "Russian 1895 (Winchester M1895)", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895_GunSway", "5", "900", 1, false),
        new WeaponInfo("bolt", "Russian 1895 (кавалерия)", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895_Horse", "Gameplay/Weapons/SingleAction/WinchesterM1895/WinchesterM1895_GunSway", "5", "1800", 1, false),
        new WeaponInfo("bolt", "Lebel Model 1886", "Xpack1/Gameplay/Weapons/Lebel1886/Lebel1886", "Xpack1/Gameplay/Weapons/Lebel1886/Lebel1886_GunSway", "1", "900", 1, false),
        new WeaponInfo("bolt", "Mosin-Nagant M91", "Xpack2/Gameplay/Weapons/MosinNagant1891/MosinNagant1891", "Xpack2/Gameplay/Weapons/MosinNagant1891/MosinNagant1891_GunSway", "5", "900", 1, false),
        new WeaponInfo("bolt", "Vetterli-Vitali M1870/87", "Xpack2/Gameplay/Weapons/VetterliVitaliM1870/VetterliVitaliM1870", "Xpack2/Gameplay/Weapons/VetterliVitaliM1870/VetterliVitaliM1870_GunSway", "10", "900", 1, false),
        new WeaponInfo("bolt", "Carcano M91 Carbine", "XPack3/Gameplay/Weapons/CarcanoCarbineM1891/CarcanoCarbineM1891", "Xpack3/Gameplay/Weapons/CarcanoCarbineM1891/CarcanoCarbine_GunSway", "5", "900", 1, false),
        new WeaponInfo("bolt", "Type 38 Arisaka", "XPack3/Gameplay/Weapons/Type38Arisaka/Type38Arisaka", "Xpack3/Gameplay/Weapons/Type38Arisaka/Type38Arisaka_GunSway", "5", "900", 1, false),
        new WeaponInfo("bolt", "M1917 Enfield", "XPack4/Gameplay/Weapons/Enfield1917/Enfield1917", "XPack4/Gameplay/Weapons/Enfield1917/Enfield1917_GunSway", "1", "900", 1, false),
        new WeaponInfo("bolt", "Ross MKIII", "XPack4/Gameplay/Weapons/RossMkIII/RossMkIII", "XPack4/Gameplay/Weapons/RossMkIII/RossMkIII_GunSway", "1", "900", 1, false),
        new WeaponInfo("bolt", "Mosin-Nagant M38", "Y201/Gameplay/Weapons/MosinNagantM38/MosinNagantM38", "Y201/Gameplay/Weapons/MosinNagantM38/MosinNagantM38_GunSway", "5", "900", 1, false),
        new WeaponInfo("shotgun", "M97 Trench Gun (Winchester 1897)", "Gameplay/Weapons/Shotguns/Winchester1897/Winchester1897", "Gameplay/Weapons/Shotguns/Winchester1897/Winchester1897_GunSway", "5", "138", 15, false),
        new WeaponInfo("shotgun", "Model 10-A (Remington M10)", "Gameplay/Weapons/Shotguns/RemingtonM10/RemingtonM10", "Gameplay/Weapons/Shotguns/RemingtonM10/RemingtonM10_GunSway;Gameplay/Weapons/Shotguns/RemingtonM10/RemingtonM10_GunSway_Slug", "6", "900", 20, false),
        new WeaponInfo("shotgun", "12g Automatic (Browning A5)", "Gameplay/Weapons/Shotguns/BrowningA5/BrowningA5", "Gameplay/Weapons/Shotguns/BrowningA5/BrowningA5_GunSway", "5", "257", 12, false),
        new WeaponInfo("shotgun", "Sjögren Inertial", "Gameplay/Weapons/Shotguns/SjogrenShotgun/SjogrenShotgun", "Gameplay/Weapons/Shotguns/SjogrenShotgun/SjogrenShotgun_GunSway_Slug;Gameplay/Weapons/Shotguns/SjogrenShotgun/SjogrenShotgun_GunSway", "5", "163", 13, false),
        new WeaponInfo("shotgun", "Model 1900 (Remington)", "Gameplay/Weapons/Shotguns/RemingtonModel1900/RemingtonModel1900", "Gameplay/Weapons/Shotguns/RemingtonModel1900/RemingtonModel1900_GunSway_Slug;Gameplay/Weapons/Shotguns/RemingtonModel1900/RemingtonModel1900_GunSway", "2", "299", 12, false),
        new WeaponInfo("pistol", "M1911", "Gameplay/Weapons/SideArms/ColtM1911/M1911", "Gameplay/Weapons/SideArms/ColtM1911/M1911_Gunsway", "8", "299", 1, false),
        new WeaponInfo("pistol", "P08 Pistol (Luger)", "Gameplay/Weapons/SideArms/LugerP08/LugerP08", "Gameplay/Weapons/SideArms/LugerP08/LugerP08_Gunsway", "9", "299", 1, false),
        new WeaponInfo("pistol", "Mle 1903 Hammerless", "Gameplay/Weapons/SideArms/ColtPocket1903/Hammerless", "Gameplay/Weapons/SideArms/ColtPocket1903/Hammerless_GunSway", "9", "449", 1, false),
        new WeaponInfo("pistol", "No. 3 Revolver (Smith & Wesson)", "Gameplay/Weapons/SideArms/SmithWesson/SmithWesson", "Gameplay/Weapons/SideArms/SmithWesson/SmithWesson_Gunsway", "6", "163", 1, false),
        new WeaponInfo("pistol", "C96 (Mauser)", "Gameplay/Weapons/SideArms/MauserC96/MauserC96", "Gameplay/Weapons/SideArms/MauserC96/MauserC96_Gunsway", "10", "299", 1, false),
        new WeaponInfo("pistol", "Repetierpistole M1912", "Gameplay/Weapons/SideArms/SteyrM1912/SteyrM1912", "Gameplay/Weapons/SideArms/SteyrM1912/SteyrM1912_Gunsway", "8", "359", 1, false),
        new WeaponInfo("pistol", "Modello 1915 (Beretta)", "Gameplay/Weapons/SideArms/Beretta1915/BerettaM1915", "Gameplay/Weapons/SideArms/Beretta1915/BerettaM1915_GunSway", "9", "449", 1, false),
        new WeaponInfo("pistol", "Bodeo 1889", "Gameplay/Weapons/SideArms/Bodeo1889/Bodeo1889", "Gameplay/Weapons/SideArms/Bodeo1889/Bodeo1889_Gunsway", "6", "224", 1, false),
        new WeaponInfo("pistol", "Borchardt C93", "Gameplay/Weapons/SideArms/BorchardtC93/BorchardtC93", "Gameplay/Weapons/SideArms/BorchardtC93/BorchardtC93_Gunsway", "9", "359", 1, false),
        new WeaponInfo("pistol", "Bull Dog", "Gameplay/Weapons/SideArms/Bulldog/Bulldog", "Gameplay/Weapons/SideArms/Bulldog/Bulldog_Gunsway", "6", "257", 1, false),
        new WeaponInfo("pistol", "Frommer Stop", "Gameplay/Weapons/SideArms/FrommerStop/FrommerStop", "Gameplay/Weapons/SideArms/FrommerStop/FrommerStop_GunSway", "8", "449", 1, false),
        new WeaponInfo("pistol", "Gasser M1870", "Gameplay/Weapons/SideArms/GasserM1870/GasserM1870", "Gameplay/Weapons/SideArms/GasserM1870/GasserM1870_Gunsway", "6", "179", 1, false),
        new WeaponInfo("pistol", "Kolibri", "Gameplay/Weapons/SideArms/Kolibri/Kolibri", "Gameplay/Weapons/SideArms/Kolibri/Kolibri_GunSway", "8", "449", 1, false),
        new WeaponInfo("pistol", "Howdah Pistol (Lancaster)", "Gameplay/Weapons/SideArms/LancasterHowdah/LancasterHowdah", "Gameplay/Weapons/SideArms/LancasterHowdah/LancasterHowdah_Gunsway", "4", "257", 13, false),
        new WeaponInfo("pistol", "Mars Automatic", "Gameplay/Weapons/SideArms/MarsAutoPistol/MarsAutoPistol", "Gameplay/Weapons/SideArms/MarsAutoPistol/MarsAutoPistol_Gunsway", "11", "199", 1, false),
        new WeaponInfo("pistol", "Taschenpistole M1914 (Mauser)", "Gameplay/Weapons/SideArms/Mauser1914/Mauser1914", "Gameplay/Weapons/SideArms/Mauser1914/Mauser1914_GunSway", "9", "449", 1, false),
        new WeaponInfo("pistol", "Auto Revolver (Webley-Fosbery)", "Gameplay/Weapons/SideArms/WebFosAutoRev/WebFosAutoRev", "Gameplay/Weapons/SideArms/WebFosAutoRev/WebFosAutoRev_Gunsway_455Webley", "6", "224", 1, false),
        new WeaponInfo("pistol", "Mle 1903 (FN)", "Gameplay/Weapons/SideArms/FN1903/FN1903", "Gameplay/Weapons/SideArms/FN1903/FN1903_Gunsway", "8", "359", 1, false),
        new WeaponInfo("pistol", "Nagant Revolver", "Xpack2/Gameplay/Weapons/NagantM1895/NagantM1895", "XPack2/Gameplay/Weapons/NagantM1895/NagantM1895_Gunsway", "7", "199", 1, false),
        new WeaponInfo("pistol", "Obrez Pistol", "Xpack2/Gameplay/Weapons/Obrez/Obrez", "Xpack2/Gameplay/Weapons/Obrez/Obrez_Gunsway", "5", "900", 1, false),
        new WeaponInfo("pistol", "Webley Mk VI", "XPack4/Gameplay/Weapons/Webley_MK6/Webley_Mk6", "XPack4/Gameplay/Weapons/Webley_MK6/Webley_MK6_Gunsway", "6", "199", 1, false),
        new WeaponInfo("pistol", "Peacekeeper (Single Action Army)", "Y201/Gameplay/Weapons/SingleActionArmyRevolver/SingleActionArmy", "Y201/Gameplay/Weapons/SingleActionArmyRevolver/SingleActionArmy_Gunsway", "6", "224", 1, false),
        new WeaponInfo("vehicle", "M1911 Extended", "Gameplay/Weapons/VehicleKits/1911Stock/M1911_Stock", "Gameplay/Weapons/VehicleKits/1911Stock/M1911_Stock_Gunsway", "15", "299", 1, false),
        new WeaponInfo("vehicle", "C93 Carbine", "Gameplay/Weapons/VehicleKits/C93Carbine/C93Carbine", "Gameplay/Weapons/VehicleKits/C93Carbine/C93Carbine_Gunsway", "9", "359", 1, false),
        new WeaponInfo("vehicle", "Mle 1903 Extended", "Gameplay/Weapons/VehicleKits/FN1903stock/FN1903stock", "Gameplay/Weapons/VehicleKits/FN1903stock/FN1903stock_Gunsway", "11", "359", 1, false),
        new WeaponInfo("vehicle", "Frommer Stop Auto", "Gameplay/Weapons/VehicleKits/FrommerStopAuto/FrommerStopAuto", "Gameplay/Weapons/VehicleKits/FrommerStopAuto/FrommerStopAuto_Gunsway", "16", "900", 1, false),
        new WeaponInfo("vehicle", "P08 Artillerie", "Gameplay/Weapons/VehicleKits/LugerArtillery/LugerArtillery", "Gameplay/Weapons/VehicleKits/LugerArtillery/LugerArtillery_GunSway", "33", "299", 1, false),
        new WeaponInfo("vehicle", "C96 Carbine (Mauser)", "Gameplay/Weapons/VehicleKits/MauserC96AutoPistol/MauserC96AutoPistol", "Gameplay/Weapons/VehicleKits/MauserC96AutoPistol/MauserC96AutoPistol_Gunsway", "20", "299", 1, false),
        new WeaponInfo("vehicle", "Pieper M1893", "Gameplay/Weapons/VehicleKits/PieperCarbine/PieperCarbine", "Gameplay/Weapons/VehicleKits/PieperCarbine/PieperCarbine_GunSway", "9", "224", 1, false),
        new WeaponInfo("vehicle", "Sawn Off Shotgun", "Gameplay/Weapons/VehicleKits/SawedOffShotgun/SawnOffShotgun", "Gameplay/Weapons/VehicleKits/SawedOffShotgun/SawnOffShotgun_GunSway", "2", "299", 12, false),
        new WeaponInfo("vehicle", "Repetierpistole M1912/P.16", "Gameplay/Weapons/VehicleKits/SteyrM1912_P16/SteyrM1912_P16", "Gameplay/Weapons/VehicleKits/SteyrM1912_P16/SteyrM1912_P16_Gunsway", "16", "900", 1, false),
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
//   W <weapon asset> <sway files a;b> key=value ...   keys: mag rof reload recoil spread pellets heat
//   Z <zoom asset> <new magnification>
//   F <flamethrower fire damage factor>
internal sealed class WeaponSettings {
    // weapon asset -> key -> value as typed (invariant culture)
    public readonly Dictionary<string, Dictionary<string, string>> Weapons = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, string> Zooms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string Flame = "";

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
                if (values.Count > 0) s.Weapons[p[1]] = values;
            }
            else if (p[0] == "Z" && p.Length >= 3) s.Zooms[p[1]] = p[2];
            else if (p[0] == "F" && p.Length >= 2) s.Flame = p[1];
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
        File.WriteAllLines(FileOf(files), lines.ToArray(), new UTF8Encoding(false));
    }

    public bool Empty { get { return Weapons.Count == 0 && Zooms.Count == 0 && Flame.Length == 0; } }

    // Short fingerprint of the chosen settings ("" when none): a change means the mods must be installed again.
    public static string Signature(string files) {
        string path = FileOf(files);
        if (!File.Exists(path)) return "";
        string text = string.Join("\n", File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Length > 1 && (l[0] == 'W' || l[0] == 'Z' || l[0] == 'F') && l[1] == '\t').ToArray());
        if (text.Length == 0) return "";
        using (SHA1 sha = SHA1.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(3).Select(b => b.ToString("x2")).ToArray());
    }
}

// The window: see the task in the comment below.
