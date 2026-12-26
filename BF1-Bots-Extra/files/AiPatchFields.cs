// What the AI patch settings window shows (BF1BOT AI Patch 0.7.9 for bot mod v0.4, 0.8.0 for v0.5, 0.8.1 for v0.5.1). One line, one thing:
//   T|ru|en|es                  a tab
//   C|ru|en|es|column           a card in column 0, 1 or 2 of the tab
//   N|ru|en|es                  a grey note in the card
//   F|key|ru|en|es|extra        a setting; extra: scale=1000 (shown = value * scale), step=50, def=1 (shown when not set),
//                               needs=mod.X (grey when the patch does not know the field X)
//   O|value|ru|en|es            an option of the setting above, which then is a list
//   M|key|ru|en|es              a box with one name per line
// Keys are those of files\aipatch.py. "bit:EliteMask:4" is one bit of a number, "ban:banned_weapons:A+B" is a switch that
// puts the ids A and B into a comma separated list. Types, limits and the patch's defaults come from the patch itself.
internal static class AiPatchFields {
    public const string Table = @"
T|Основное|Main|Principal
C|Боты|Bots|Bots|0
F|mod.bots|Сколько ботов в бою|Bots in battle|Bots en la batalla
F|mod.Squad|Отряд для ботов (0 = как получится)|Squad for bots (0 = any)|Escuadra de los bots (0 = cualquiera)
F|mod.UnlockAll|Открыть вам всё снаряжение|Unlock all your equipment|Desbloquear todo tu equipo
C|Меткость ботов|Bot accuracy|Puntería de los bots|0
F|mod.AimErrorPercent|Разброс прицела, % (меньше = точнее)|Aim error, % (less = sharper)|Error de puntería, % (menos = más precisos)|step=10
F|mod.AimErrorBoost|Усиленный промах (выше 100%)|Extra misses (above 100%)|Fallos extra (más de 100%)
C|Урон по солдатам, %|Soldier damage, %|Daño a soldados, %|0
F|mod.soldier_damage_percent|По всем солдатам|All soldiers|Todos los soldados|step=25
F|mod.player_damage_dealt_percent|Вы по ботам|You to bots|Tú a los bots|step=25
F|mod.player_damage_taken_percent|Боты по вам|Bots to you|Bots a ti|step=25
F|mod.ai_damage_percent|Боты по ботам|Bots to bots|Bots entre sí|step=25
C|Элитные боты|Elite bots|Bots de élite|1
F|mod.EliteBots|Включить элитных ботов|Elite bots on|Activar bots de élite
F|mod.ElitePerTeam|Сколько на команду|Per team|Por equipo
F|mod.EliteCooldown|Пауза перед новым, с|Cooldown before a new one, s|Espera hasta el siguiente, s|step=10
F|mod.ElitePlayers|Элитные классы и для вас (выбор при развёртывании, бот-мод v0.5)|Elite classes for you too (chosen when deploying, bot mod v0.5)|Clases de élite también para ti (al desplegar, mod de bots v0.5)
N|Классы (только те, что есть на карте)|Classes (only those the map has)|Clases (solo las del mapa)
F|bit:EliteMask:1|часовой|Sentry|Centinela
F|bit:EliteMask:2|огнемётчик|Flame Trooper|Lanzallamas
F|bit:EliteMask:4|танкобой|Tank Hunter|Cazatanques
F|bit:EliteMask:8|рейдер|Trench Raider|Asaltante
F|bit:EliteMask:16|инфильтратор|Infiltrator|Infiltrado
C|«Джаггернаут» у ботов|Juggernaut bots|Bots Juggernaut|1
F|bit:EliteMask:32|Боты выходят «Джаггернаутом»|Bots come as the Juggernaut|Los bots salen como Juggernaut|needs=mod.JuggernautPerTeam
F|mod.JuggernautPerTeam|Сколько сразу на команду|At once per team|A la vez por equipo|def=1
F|mod.JuggernautEnemyOnly|Только у противника|Enemy team only|Solo el equipo enemigo|def=1
N|Нужны «Элитные боты» выше и класс «Джаггернаут» в главном окне. Они входят в общее число элитных ботов.|Needs ""Elite bots on"" above and the Juggernaut class in the main window. They count among the elite bots.|Requiere los bots de élite de arriba y la clase Juggernaut en la ventana principal. Cuentan entre los bots de élite.
C|Медики и поддержка|Medics and support|Médicos y apoyo|2
F|mod.TeamSupport|Настроить помощь|Tune their help|Ajustar la ayuda
N|Без этой галочки четыре числа ниже не действуют.|Without this switch the four numbers below do nothing.|Sin este interruptor los cuatro números no hacen nada.
F|mod.HealBelow|Лечить, если здоровья меньше|Heal below health|Curar si la salud es menor de
F|mod.AmmoBelow|Давать патроны, если запас не больше|Give ammo at reserve up to|Dar munición si la reserva no supera|step=5
F|mod.SupportRadius|Как далеко идти к своему, м|How far to go to a mate, m|Distancia hasta un compañero, m
F|mod.SupportCooldown|Пауза между помощью, такты (меньше = чаще)|Pause between helps, ticks (less = more often)|Pausa entre ayudas, ticks (menos = más seguido)|step=60
F|mod.SupportHeight|Разница по высоте, см|Height difference, cm|Diferencia de altura, cm|scale=100;step=50
F|mod.prefer_ammo_crate|Поддержка берёт ящик патронов|Support takes the ammo crate|Apoyo lleva la caja de munición

T|Классы и оружие|Classes and weapons|Clases y armas
C|Доли классов (0 = никого)|Class shares (0 = none)|Proporción de clases (0 = ninguna)|0
F|mod.class_weight_assault|штурмовики|assault|asalto|step=5
F|mod.class_weight_medic|медики|medics|médicos|step=5
F|mod.class_weight_support|поддержка|support|apoyo|step=5
F|mod.class_weight_scout|разведчики|scouts|exploradores|step=5
C|Выбор оружия|Weapon choice|Elección de armas|0
F|mod.faction_weapons|Оружие по сторонам войны|Weapons by war side|Armas según el bando
O|off|любое|any|cualquiera
O|loose|сначала своей стороны|own side first|primero las de su bando
O|strict|только своей (строго)|own side only|solo las de su bando
F|mod.team1_faction|Команда 1 на карте|Team 1 on the map|Equipo 1 en el mapa
O|entente|Антанта|Entente|Entente
O|central|Центр. державы|Central Powers|P. Centrales
F|mod.prefer_antitank_gadgets|Штурмовики берут противотанковое|Assault takes anti-tank gear|Asalto lleva antitanque
F|mod.prefer_smoke_grenade|Берут дымовую гранату, % случаев|Take a smoke grenade, % of times|Llevan granada de humo, % de veces|step=10
C|Ближний бой|Close combat|Combate cercano|0
F|mod.shotgun_reaction_ms|Задержка дробовика по вам, мс|Shotgun delay at you, ms|Retraso de escopeta contra ti, ms|step=100
F|mod.smoke_sight|Дым мешает ботам целиться|Smoke spoils their aim|El humo les estropea la puntería
C|Запретить: оружие штурмовиков|Forbid: assault weapons|Prohibir: armas de asalto|1
F|ban:banned_weapons:RemingtonM10|Model 10-A (дробовик)|Model 10-A (shotgun)|Model 10-A (escopeta)
F|ban:banned_weapons:BrowningA5|12g Automatic (дробовик)|12g Automatic (shotgun)|12g Automatic (escopeta)
F|ban:banned_weapons:Winchester1897|M97 (дробовик)|M97 (shotgun)|M97 (escopeta)
F|ban:banned_weapons:RemingtonModel1900|Model 1900 (дробовик)|Model 1900 (shotgun)|Model 1900 (escopeta)
F|ban:banned_weapons:SjogrenShotgun|Sjögren (дробовик)|Sjögren (shotgun)|Sjögren (escopeta)
F|ban:banned_weapons:MP18|MP 18|MP 18|MP 18
F|ban:banned_weapons:BerettaM1918|Automatico M1918|Automatico M1918|Automatico M1918
F|ban:banned_weapons:Hellriegel1915|Hellriegel 1915|Hellriegel 1915|Hellriegel 1915
F|ban:banned_weapons:Ribeyrolles|Ribeyrolles 1918|Ribeyrolles 1918|Ribeyrolles 1918
F|ban:banned_weapons:MaximSMG|SMG 08/18|SMG 08/18|SMG 08/18
F|ban:banned_weapons:ChauchatSMG|RSC SMG|RSC SMG|RSC SMG
F|ban:banned_weapons:Mauser1917Trench|M1917 Trench Carbine|M1917 Trench Carbine|M1917 Trench Carbine
F|ban:banned_weapons:M1919Thompson|Annihilator|Annihilator|Annihilator
C|Запретить: оружие медиков|Forbid: medic weapons|Prohibir: armas de médico|2
F|ban:banned_weapons:CeiRigottiM1895|Cei-Rigotti|Cei-Rigotti|Cei-Rigotti
F|ban:banned_weapons:MauserSL1916|Selbstlader M1916|Selbstlader M1916|Selbstlader M1916
F|ban:banned_weapons:Mondragon|Mondragón|Mondragón|Mondragón
F|ban:banned_weapons:WinchesterM1907|M1907 SL|M1907 SL|M1907 SL
F|ban:banned_weapons:RemingtonModel8|Autoloading 8|Autoloading 8|Autoloading 8
F|ban:banned_weapons:Luger1906|Selbstlader 1906|Selbstlader 1906|Selbstlader 1906
F|ban:banned_weapons:RSC1917|RSC 1917|RSC 1917|RSC 1917
F|ban:banned_weapons:FedorovAvtomat|Fedorov Avtomat|Fedorov Avtomat|Fedorov Avtomat
F|ban:banned_weapons:GeneralLiuRifle|General Liu Rifle|General Liu Rifle|General Liu Rifle
F|ban:banned_weapons:FarquharHill|Farquhar-Hill|Farquhar-Hill|Farquhar-Hill
F|ban:banned_weapons:BSAHowellM1916|Howell Automatic|Howell Automatic|Howell Automatic
F|ban:banned_weapons:FedorovDegtyarev|Fedorov-Degtyarev|Fedorov-Degtyarev|Fedorov-Degtyarev
C|Запретить: оружие поддержки|Forbid: support weapons|Prohibir: armas de apoyo|0
F|ban:banned_weapons:LewisMG|Lewis Gun|Lewis Gun|Lewis Gun
F|ban:banned_weapons:MadsenMG|Madsen MG|Madsen MG|Madsen MG
F|ban:banned_weapons:HotchkissM1909|M1909 Benét-Mercié|M1909 Benét-Mercié|M1909 Benét-Mercié
F|ban:banned_weapons:Bergmann1915MG|MG15 n.A.|MG15 n.A.|MG15 n.A.
F|ban:banned_weapons:BARM1918|BAR M1918|BAR M1918|BAR M1918
F|ban:banned_weapons:BARM1918A2A2|BAR M1918A2|BAR M1918A2|BAR M1918A2
F|ban:banned_weapons:HuotAutoRifle|Huot Automatic|Huot Automatic|Huot Automatic
F|ban:banned_weapons:Chauchat|Chauchat|Chauchat|Chauchat
F|ban:banned_weapons:ParabellumLMG|Parabellum MG14|Parabellum MG14|Parabellum MG14
F|ban:banned_weapons:PerinoM1908|Perino Model 1908|Perino Model 1908|Perino Model 1908
F|ban:banned_weapons:BrowningM1917|M1917 MG|M1917 MG|M1917 MG
F|ban:banned_weapons:MG0818|lMG 08/18|lMG 08/18|lMG 08/18
F|ban:banned_weapons:WinchesterBurtonLMG|Burton LMR|Burton LMR|Burton LMR
C|Запретить: винтовки разведчиков|Forbid: scout rifles|Prohibir: fusiles de explorador|1
F|ban:banned_weapons:LeeEnfieldSMLE|SMLE Mk III|SMLE Mk III|SMLE Mk III
F|ban:banned_weapons:Gewehr98|Gewehr 98|Gewehr 98|Gewehr 98
F|ban:banned_weapons:SteyrManM1895|Gewehr M.95|Gewehr M.95|Gewehr M.95
F|ban:banned_weapons:WinchesterM1895|Russian 1895|Russian 1895|Russian 1895
F|ban:banned_weapons:SpringfieldM1903|M1903|M1903|M1903
F|ban:banned_weapons:MartiniHenry|Martini-Henry|Martini-Henry|Martini-Henry
F|ban:banned_weapons:Lebel1886|Lebel 1886|Lebel 1886|Lebel 1886
F|ban:banned_weapons:MosinNagant1891|Mosin-Nagant M91|Mosin-Nagant M91|Mosin-Nagant M91
F|ban:banned_weapons:MosinNagantM38|Mosin-Nagant M38|Mosin-Nagant M38|Mosin-Nagant M38
F|ban:banned_weapons:VetterliVitaliM1870|Vetterli-Vitali|Vetterli-Vitali|Vetterli-Vitali
F|ban:banned_weapons:CarcanoCarbineM1891|Carcano M91|Carcano M91|Carcano M91
F|ban:banned_weapons:Type38Arisaka|Type 38 Arisaka|Type 38 Arisaka|Type 38 Arisaka
F|ban:banned_weapons:Enfield1917|M1917 Enfield|M1917 Enfield|M1917 Enfield
F|ban:banned_weapons:RossMkIII|Ross Mk III|Ross Mk III|Ross Mk III
C|Запретить снаряжение|Forbid gadgets|Prohibir equipo|2
F|ban:banned_gadgets:FlareGun|сигнальный пистолет|flare gun|pistola de bengalas
F|ban:banned_gadgets:Mortar|миномёт|mortar|mortero
F|ban:banned_gadgets:TripWire+U_TripWireBomb+U_TripWireGas+U_TripWireBurn|растяжки|trip wires|cables trampa
F|ban:banned_gadgets:U_Dynamite|динамит|dynamite|dinamita
F|ban:banned_gadgets:U_ATGrenade|противотанковая граната|anti-tank grenade|granada antitanque
F|ban:banned_gadgets:U_ATMine|противотанковая мина|anti-tank mine|mina antitanque
F|ban:banned_gadgets:U_BreechGun+U_BreechGun_Flak|ракетное ружьё|rocket gun|fusil cohete
F|ban:banned_gadgets:U_LimpetMine|мина-прилипала|limpet mine|mina lapa
F|ban:banned_gadgets:U_Crossbow+U_Crossbow_HE|гранатный арбалет|crossbow launcher|ballesta lanzagranadas
F|ban:banned_gadgets:_RGL_Frag+_RGL_HE+_RGL_Smoke|винтовочные гранаты|rifle grenades|granadas de fusil
F|ban:banned_gadgets:_KBullet|бронебойные патроны K|K bullets|balas K
F|ban:banned_gadgets:U_Shield|снайперский щит|sniper shield|escudo de francotirador
F|ban:banned_gadgets:U_TrPeriscope|перископ|periscope|periscopio
F|ban:banned_gadgets:U_HelmetDecoy|приманка|decoy|señuelo
F|ban:banned_gadgets:AmmoCrate|ящик патронов|ammo crate|caja de munición
F|ban:banned_gadgets:MedicBag|сумка медика|medic bag|bolsa médica
F|ban:banned_gadgets:Syringe|шприц|syringe|jeringuilla
F|ban:banned_gadgets:U_Wrench|гаечный ключ|wrench|llave inglesa
C|Имена ботов|Bot names|Nombres de bots|1
F|mod.RandomBotNames|Случайные имена из списка|Random names from the list|Nombres al azar de la lista
M|names|Список имён, по одному в строке (не больше 255)|Name list, one per line (up to 255)|Lista de nombres, uno por línea (máx. 255)

T|Гранаты и орудия|Grenades and guns|Granadas y cañones
C|Гранаты|Grenades|Granadas|0
F|mod.GrenadeTiming|Настроить броски|Tune their throws|Ajustar los lanzamientos
N|Без этой галочки числа ниже не действуют.|Without this switch the numbers below do nothing.|Sin este interruptor los números no hacen nada.
F|mod.ThrowRange|Дальше всего бросают, м|Longest throw, m|Lanzamiento máximo, m
F|mod.ThrowTargets|Сколько врагов нужно|Enemies needed|Enemigos necesarios
F|mod.ThrowSingle|Ждут при одном враге, мс|Wait with one enemy, ms|Espera con un enemigo, ms|scale=1000;step=100
F|mod.ThrowDense|Ждут при нескольких врагах, мс|Wait with several, ms|Espera con varios, ms|scale=1000;step=50
F|mod.ThrowPrepare|Подготовка и отмена, такты|Prepare and cancel, ticks|Preparar y cancelar, ticks|step=5
F|mod.ThrowRecovery|Пауза после броска, такты (меньше = чаще)|Pause after a throw, ticks (less = more often)|Pausa tras lanzar, ticks (menos = más seguido)|step=20
C|Миномёты|Mortars|Morteros|1
F|mod.MortarLimits|Настроить миномёты|Tune mortars|Ajustar morteros
N|Без этой галочки числа ниже не действуют, кроме точности.|Without this switch the numbers below do nothing, except accuracy.|Sin este interruptor los números no hacen nada, salvo la precisión.
F|mod.aim_accuracy_pct|Точность миномётов, % (100 = как есть)|Mortar accuracy, % (100 = as it is)|Precisión de morteros, % (100 = normal)|step=10
F|mod.MortarCap|Миномётов на команду|Mortars per team|Morteros por equipo
F|mod.ExitEmpty|Уходит, когда кончились мины|Leaves when out of shells|Se va sin proyectiles|def=1
F|mod.MortarDismount|Пауза после ухода, такты|Pause after leaving, ticks|Pausa al dejarlo, ticks|step=150
F|mod.MortarFail|Пауза после неудачной установки, такты|Pause after a failed setup, ticks|Pausa tras fallo, ticks|step=150
F|mod.MortarPoll|Как часто ищет место, такты|How often looks for a place, ticks|Cada cuánto busca sitio, ticks|step=6
F|mod.MortarPost|Пауза после выстрела, такты|Pause after a shot, ticks|Pausa tras disparar, ticks|step=5
F|mod.MortarRetry|Пауза, если выстрела не было, такты|Retry pause without a shot, ticks|Pausa sin disparo, ticks|step=5
C|Орудия и зенитки|Fixed guns and anti-air|Cañones y antiaéreos|2
F|mod.FixedMG|Пулемёты и пушки: общий лимит мест|Machine and field guns share one limit|Ametralladoras y cañones: límite común
F|mod.use_frequency_pct|Как часто садятся за орудия, % (0 = никогда)|How often they man guns, % (0 = never)|Frecuencia de uso de cañones, %|step=25
F|mod.FixedYield|Уступают вам орудие по кнопке E|Give you the gun when you hold E|Te ceden el cañón con E
F|mod.fixed_aa_pause_ticks|Паузы зениток, из 32 тактов (больше = слабее)|Anti-air pauses, of 32 ticks (more = weaker)|Pausas antiaéreas, de 32 ticks (más = más débil)|step=4
F|mod.aa_acquisition_m|Самолёты ищут зенитки, м (0 = как есть)|Aircraft look for AA guns, m (0 = as is)|Aviones buscan antiaéreos, m (0 = normal)|step=100
F|mod.enable_bl9_howitzer|Боты садятся за гаубицу в Вердене|Bots man the Verdun howitzer|Los bots usan el obús de Verdún

T|Техника|Vehicles|Vehículos
C|Как часто боты берут: земля, %|How often bots take: ground, %|Con qué frecuencia usan: tierra, %|0
N|0 = только вы, 100 = как обычно.|0 = only you, 100 = as usual.|0 = solo tú, 100 = normal.
F|mod.heavy_tank|тяжёлый танк A7V|heavy tank A7V|tanque pesado A7V|step=25
F|mod.landship|танк Mark V|landship Mark V|tanque Mark V|step=25
F|mod.light_tank|лёгкий танк FT-17|light tank FT-17|tanque ligero FT-17|step=25
F|mod.assault_tank|штурмовой танк|assault tank|tanque de asalto|step=25
F|mod.artillery_truck|самоходка на грузовике|artillery truck|camión de artillería|step=25
F|mod.assault_truck|штурмовой грузовик|assault truck|camión de asalto|step=25
F|mod.armored_car|броневик|armoured car|coche blindado|step=25
F|mod.motorcycle|мотоцикл|motorcycle|motocicleta|step=25
F|mod.ground_transport|прочий транспорт|other transport|otro transporte|step=25
F|mod.horse|лошади|horses|caballos|step=25
C|Самолёты, корабли, орудия, %|Aircraft, ships, guns, %|Aviones, barcos, cañones, %|1
F|mod.fighter|истребитель|fighter|caza|step=25
F|mod.attack_plane|штурмовик|attack plane|avión de ataque|step=25
F|mod.bomber|бомбардировщик|bomber|bombardero|step=25
F|mod.heavy_bomber|тяжёлый бомбардировщик|heavy bomber|bombardero pesado|step=25
F|mod.coastal_airship|береговой дирижабль|coastal airship|dirigible costero|step=25
F|mod.torpedo_boat|торпедный катер|torpedo boat|lancha torpedera|step=25
F|mod.landing_craft|десантный катер|landing craft|lancha de desembarco|step=25
F|mod.destroyer|эсминец|destroyer|destructor|step=25
F|mod.behemoth|бегемоты|behemoths|behemots|step=25
F|mod.stationary_mg|стационарный пулемёт|stationary machine gun|ametralladora fija|step=25
F|mod.stationary_aa|зенитка|anti-air gun|antiaéreo|step=25
F|mod.stationary_gun|полевая и осадная пушка|field and siege gun|cañón de campaña|step=25
C|Посадка и места|Seats and boarding|Asientos y abordaje|2
F|mod.vehicle_spawn_grace_ms|Техника ждёт вас, с (0 = не ждёт)|Vehicle waits for you, s (0 = no)|El vehículo te espera, s (0 = no)|scale=0.001
F|mod.MaxVehicleCrewPerTeam|Ботов в технике на команду (255 = без предела)|Bots in vehicles per team (255 = no limit)|Bots en vehículos por equipo (255 = sin límite)|def=255
F|mod.SeatPriority|F1-F8: бот уступает вам место|F1-F8: a bot gives you the seat|F1-F8: un bot te cede el asiento|def=1
F|mod.TeamPriority|F10: перейти в полную команду|F10: switch to a full team|F10: cambiar a equipo lleno|def=1
F|mod.GlobalDriver|Пассажир садится за пустой руль|A passenger takes the empty wheel|Un pasajero toma el volante
F|mod.DriverDelay|Через сколько бот берёт руль, мс|Delay before a bot takes the wheel, ms|Espera para tomar el volante, ms|step=500
C|Конница|Cavalry|Caballería|2
F|mod.CavalryFocusLimit|Сколько ботов целят в одного всадника (0 = все)|Bots aiming at one rider (0 = no limit)|Bots apuntando a un jinete (0 = sin límite)
F|mod.HorseAimPercent|Целят в лошадь, % выстрелов|Aim at the horse, % of shots|Apuntan al caballo, % de tiros|step=5
F|mod.CavalryLagMs|Отставание прицела за всадником, мс|Aim lag behind a rider, ms|Retraso de puntería, ms|step=20

T|Поведение|Behaviour|Conducta
C|Что умеют боты|What bots do|Qué hacen los bots|0
F|switch.Combat|стрелять и воевать|shoot and fight|disparar y luchar|def=1
F|switch.Support|лечить и давать патроны|heal and give ammo|curar y dar munición|def=1
F|switch.Grenades|бросать гранаты|throw grenades|lanzar granadas|def=1
F|switch.Mortars|ставить миномёты|use mortars|usar morteros|def=1
F|switch.BayonetCharge|штыковая атака|bayonet charge|carga a bayoneta|def=1
F|switch.ArmorResponse|бороться с техникой|fight vehicles|atacar vehículos|def=1
F|switch.DefenderCounterattack|контратаковать в обороне|counterattack when defending|contraatacar al defender|def=1
F|switch.Navigate|искать дорогу|find their way|buscar camino|def=1
F|switch.Traverse|перелезать препятствия|climb over obstacles|saltar obstáculos|def=1
F|switch.SwimAssault|атаковать вплавь|attack by swimming|atacar nadando|def=1
F|switch.MajorRoutes|ходить по главным маршрутам|use the main routes|usar rutas principales|def=1
C|Боты и техника|Bots and vehicles|Bots y vehículos|1
F|switch.Vehicles|наземная техника|ground vehicles|vehículos de tierra|def=1
F|switch.VehicleDeploy|появляться в технике|deploy into vehicles|desplegarse en vehículos|def=1
F|switch.VehicleDrive|водить|drive|conducir|def=1
F|switch.AutoBoard|подсаживаться по пути|hop in on the way|subir por el camino|def=1
F|switch.Aircraft|самолёты|aircraft|aviones|def=1
F|switch.AircraftCombat|воздушный бой|air combat|combate aéreo|def=1
F|switch.Cavalry|конница|cavalry|caballería|def=1
F|switch.WaterTransport|лодки|boats|lanchas|def=1
F|switch.Behemoths|бегемоты|behemoths|behemots|def=1
F|mod.OpsCrowding|Операции: не толпиться на точках появления|Operations: avoid crowded spawns|Operaciones: evitar puntos llenos
F|mod.bot_extra_seconds|Боты возрождаются позже на, с|Bots respawn later by, s|Los bots reaparecen más tarde, s|step=5
C|Перелезание|Climbing over|Saltos|2
F|mod.VaultTiming|Настроить перелезание|Tune climbing|Ajustar saltos
N|Без этой галочки числа ниже не действуют.|Without this switch the numbers below do nothing.|Sin este interruptor los números no hacen nada.
F|mod.VaultMin|Самое низкое препятствие, см|Lowest obstacle, cm|Obstáculo más bajo, cm|scale=100;step=5
F|mod.VaultMax|Самое высокое препятствие, см|Highest obstacle, cm|Obstáculo más alto, cm|scale=100;step=10
F|mod.VaultSuccess|Пауза после удачи, такты|Pause after success, ticks|Pausa tras éxito, ticks
F|mod.VaultFail|Новый путь после неудачи, такты|New path after failure, ticks|Nueva ruta tras fallo, ticks
F|mod.VaultProbe|Повтор проверки, такты|Retry of the check, ticks|Reintento, ticks
F|mod.VaultStep|Застрял, если прошёл меньше, мм|Stuck if moved less than, mm|Atascado si avanza menos de, mm|scale=1000
C|Операции: число жизней (-1 = как в игре)|Operations: tickets (-1 = as in game)|Operaciones: tickets (-1 = como el juego)|2
N|Нужное число проще вписать в поле.|It is easier to type the number into the box.|Es más fácil escribir el número en la casilla.
F|ops.InitialTickets|Первый батальон|First battalion|Primer batallón
F|ops.Battalion2Tickets|Второй батальон|Second battalion|Segundo batallón
F|ops.Battalion3Tickets|Третий батальон|Third battalion|Tercer batallón
F|ops.Battalion4Tickets|Четвёртый батальон|Fourth battalion|Cuarto batallón
F|ops.SectorMinimumTickets|Не меньше при новом секторе|At least in a new sector|Mínimo en sector nuevo
F|ops.RetreatKillTickets|Возврат за отставшего защитника|Back for a straggling defender|Devueltos por defensor rezagado

T|Производительность|Performance|Rendimiento
C|Сервер и процессор|Server and processor|Servidor y procesador|0
N|Меняйте, только если игра тормозит.|Change only if the game stutters.|Cambia solo si el juego va a tirones.
F|mod.Enable60Hz|Сервер 60 Гц (обычно 30)|60 Hz server (usually 30)|Servidor a 60 Hz (normal 30)
F|mod.high_precision_timer|Точный таймер 1 мс|1 ms timer|Temporizador de 1 ms
F|mod.disable_power_throttling|Не дать Windows снижать скорость игры|Keep Windows from throttling the game|Evitar que Windows frene el juego
F|mod.boost_priority|Приоритет игры|Game priority|Prioridad del juego
O|0|обычный|normal|normal
O|1|выше обычного|above normal|superior
O|2|высокий|high|alta
F|mod.PreferFastCores|Быстрые ядра процессора|Prefer fast cores|Preferir núcleos rápidos
F|mod.SimulationCores|Боты на быстрых ядрах|Simulate bots on fast cores|Simular bots en núcleos rápidos
F|mod.EngineProcessors|Сколько процессоров брать (0 = само)|Processors to use (0 = auto)|Procesadores (0 = automático)|step=4
";
}
