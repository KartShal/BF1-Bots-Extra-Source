ADD-ON FOR THE BATTLEFIELD 1 OFFLINE BOT MOD
Unlimited ammo, more tanks, planes, cavalry and elite kits, fast respawn, higher score limit.
Version 2.6. This is a test release: tried on two computers, mostly on the Sinai Desert map, Conquest mode.


!!! READ THIS FIRST !!!

1. For bots alone or with friends by a direct address ("Play with friends" below). Do not use
   it on official EA servers: your account can be banned. Press "Remove mod" before you play there.

2. The game and the bot mod are NOT included. This is only an add-on.

3. About the bot mod (not ours): on the computer where this was tested, Windows Defender
   flagged its file dinput8.dll as a trojan (v0.3: Trojan:Win32/Ravartar!rfn; v0.5 when unpacked:
   Trojan:Win32/Wacatac.B!ml). We could not find out whether that is a false alarm. Installing
   the bot mod is your own decision.

4. The bot mod keeps your EA email and password as plain text in config.txt in the game
   folder. Never send that file or your game folder to anyone. Use a separate password for
   the account and turn on two-step verification.


WHAT YOU NEED

- Battlefield 1 and one of these versions of the bot mod, installed and already working:
  * v0.5 or v0.4 (BF1BOT 5161504 Alpha, the game folder has bf1_no_drm.exe): need the game
    WITH the December 2026 update. v0.5 only changes the bot mod's dinput8.dll; its saves do
    not carry over from v0.4 (the bot mod's own note);
  * v0.3 (BF1BOT 3779779 PRE-ALPHA, the game folder has BF1OFFLINE.exe): needs the game
    BEFORE that update.
  The menu sees which version you have. If both programs are there, it starts v0.5/v0.4.
  After a game update press "Install" again: the old build of the mods does not fit.
  "Elite bots" and "Bot behaviour" in this menu work with the v0.3 AI patch only. v0.4 and
  v0.5 have their own AI patch: see "AI patch for bots" below.
  To keep Steam from updating by itself: Steam > Battlefield 1 > Properties > Updates >
  update only when you launch the game, and start the game with the "PLAY" button, not
  from Steam.
- Administrator rights on the computer (asked only when installing or removing).


HOW TO USE

1. Unpack this archive into a simple folder, for example C:\BF1-Extra
2. Double-click START.bat. A settings window opens.
3. Choose the language (top right). Tick what you want. If a folder is empty, press "..."
4. Press "Install", click "Yes" in the Windows prompt and wait for DONE.
   The first time can take several minutes.
5. Press "PLAY".

After changing a tick, press "Install" again (close the game first).
Fast respawn, the score list and the weather work at once, without installing.

The window fits your screen by itself. Drag its edges or corners to make it wider, longer or smaller;
the square button or a double click on the title makes it fill the screen.


THE OPTIONS

Unlimited ammo
   The reserve never runs out (the reserve number disappears), you still reload. Bots too.

Grenade and gadget cooldown (optional, off by default)
   Grenades and gadgets keep their normal number and come back by themselves after a timer
   (about 20 to 50 seconds), no ammo crate needed. With "Unlimited ammo" also ticked, only
   the guns are unlimited. Bots too. The "Turn all on" button does not tick this one.

"C96 Особый" for the Medic (optional, off by default)
   A new pistol next to the usual C96: 20 rounds, 600 rounds a minute, looks and sounds like the
   C96. Unlimited ammo and the weapon settings do not apply to it. Its name shows only in the
   Russian game.

Sinai Conquest: more vehicles: off / 5-6-5 / 8-9-8
   New vehicle stands at both main bases of Sinai Desert, Conquest only: 5 tanks, 6 planes,
   5 horses per base, or 8 tanks, 9 planes, 8 horses. Real extra vehicles, bots use them too.
   Other maps and modes stay as in the game. Both sets tested with bots and a round restart.

More elite kits
   A second kit in every crate, kits come back after one minute. While you wear a kit you do
   not see the next one; it is there after you die or redeploy. Bots do not take kits.

Elite classes at deploy (optional, off at first)
   Trench Raider, Flame Trooper, Sentry, Tank Hunter and Infiltrator (grenade launcher, flare gun)
   appear in the class choice when you deploy, like the usual classes. Kits on the map stay.
   The second weapon of each of them can be a weapon of the other elite classes: Villar-Perosa,
   MG 08/15, Tankgewehr, flamethrower, Infiltrator's grenade launcher, sawn-off shotgun or
   revolver. The main weapon stays the same. Tested with bots and a round restart.

Juggernaut class (optional, off at first)
   A new class in the class choice, next to the others: the look of the Sentry. It takes 20 times
   less damage than the Sentry while it has a first weapon and at least one gadget other than the
   medical crate and the signal flare. With the defaults (MG 08/15, medical crate, ammo crate) it
   is protected. The usual Sentry does not change. Its name shows only in the Russian game.
   - First weapon: MG 08/15, Villar-Perosa, flamethrower, Tankgewehr, the Infiltrator's grenade
     launcher or the Trench Raider's club.
   - Second weapon (empty at first): Villar-Perosa, flamethrower, Tankgewehr, grenade launcher.
   - Two gadgets: medical crate, ammo crate, signal flare (artillery), syringe, repair tool,
     crossbow, AT rocket gun, AT mine, tripwire bomb, limpet charge, dynamite.
   - Melee: the same list as the Assault. Perks: the Assault's.
   As in the game, the Tankgewehr and the AT rocket gun need a support (lie down).
   Tested in game.
   Bots can come as the Juggernaut too, with their own armor: see "AI patch for bots" below.

Elite class armor x2 (optional, off at first)
   Elite classes take half of the damage they take in the game (bullets, melee, explosions).
   Health stays 100 for every class; only the armor of the elite classes changes, so the normal
   classes are as in the game. Works for the kits on the map and for elite classes at deploy.
   The mechanism (the armor is a damage multiplier in the materials of every map) was tested in
   game; the value x2 has not been played for long yet.

Play with friends (v0.4 and v0.5; tried with two players on v0.4 over Tailscale)
   One of you is the host, the others connect to the host's address. No server is set up: the
   bot mod does it itself. Each player needs their own bought Battlefield 1 of the same version,
   the same bot mod version and this add-on with the same ticks, weapon and vehicle settings (the window
   shows the name of the mod set: it must be the same, then press "Install").
   Host: "Play with friends..." at the bottom of the menu, copy your address, "Start as host",
   then enter a map as usual.
   Friend: "Play with friends...", type the address, "Connect", after the host is in the map.
   Use your home network or a virtual one (Radmin VPN, ZeroTier). Do not open a port on your
   router: the host's computer then accepts connections from anywhere for a closed program that
   Windows Defender flags (see above). If Windows asks about the firewall, allow the game.
   The AI patch does not work in this mode, so its settings do not apply.
   If your friend sees a black screen and a long loading, the host opens "Play with friends...": the menu
   shows whether Windows Firewall blocks the game and gives the fix commands.

Dedicated server (bot mod v0.5 with AI patch 0.8.0, or v0.5.1 with 0.8.1; tried on one computer)
   The bots run in a separate server program with no window, so your own game does not slow
   down. "Play with friends..." shows the card "Dedicated server" when the patch is
   installed. Press "Start server" (it takes up to a minute), then "Join my own server".
   Friends press "Connect" with your address as usual. "Server panel" opens the server's page
   in the browser (http://127.0.0.1:10721). The server uses the AI patch settings and the mods
   of this add-on.
   Start the server from this menu, not from the patch's console: patch 0.8.0 starts its client
   in a way it then refuses itself when mods are on ("Please launch the game from your
   distribution platform" and EA App opens), and it does not put Frosty's CryptBase.dll next to
   its server and client. The menu works around both.
   Tested: the server starts and you can join it from the same computer. Not tested yet: friends
   on the dedicated server, and whether every mod of this add-on is on the server.

AI patch for bots: smarter bots and elite bots (v0.4 and v0.5)
   The community patch BF1BOT AI Patch by moom1zzziii-glitch (MIT license). Since version 2.6 it is
   inside this archive (folder files\aipatch), you do not download it separately. It is build 0.8.1
   with our changes, not an official one: bots can come as our Juggernaut, elite bots have their
   own icon and give the points of an elite kill. We did not make 0.8.1 itself: its source was not
   published on 22 December 2026. The license is files\aipatch\LICENSE.txt.
   Tried in game on one computer, with bot mod v0.5.1. The patch names v0.4 and v0.5 as well; we
   have not tried this build with them. What worked with them before: patch 0.7.9 with v0.4
   (https://github.com/moom1zzziii-glitch/bf1_bot-Optimize/releases), patch 0.8.0 with v0.5
   (https://github.com/KartShal/BF1-Bots-Extra-Download/releases, the page of v2.4).
   1. The bot mod must be in the game folder already. Close the game, open START.bat.
   2. Press "Install the AI patch" in the Match card, confirm, click "Yes" in the Windows prompt.
      If another build of the patch is installed, it is replaced; its file stays beside as a copy and
      your settings are kept. The button is hidden when this build is already in the game.
   3. The tick "AI patch for bots" is now shown and on. Press "AI patch settings..." at the top, set
      what you like, "Save", then "PLAY".
   If the installation stops: the window says why. Files missing: unpack the whole archive again into
   a new folder (the antivirus may have removed a file). Bot mod files not known: put the bot mod's
   own files into the game folder again.
   To remove the patch: files\aipatch\一键卸载还原.bat. Do not use the patch's own update
   (一键检查更新.bat): it installs the official build, without the Juggernaut.
   Our console zip in English and Russian from the page of v2.5 is for the plain 0.8.1; with this
   build use the settings window of the menu.

   Juggernaut bots: tick "Juggernaut class" in the main window and press Install. In "AI patch
   settings...", tab Main, card "Juggernaut bots": on or off, how many at once per team (1 at first),
   enemy team only (on at first). "Elite bots on" must be on, and they count among the elite bots.
   A Juggernaut bot takes 4 times less damage than the Sentry (yours takes 20 times less). This
   armor of the bots is new: played in one short match only.
   In the settings window: number of bots, elite bots (on or off, classes, how many per team),
   accuracy, medics and support, damage, classes and bans, grenades, vehicles, behaviour, and
   elite classes for you too (chosen when you deploy). Changes apply the next time the
   game starts. Settings the patch does not support for your bot mod are grey. For a
   patch you installed yourself the window looks for its folder in Downloads and on the Desktop,
   otherwise it asks for it.
   Elite bots come with the kits of the map: no extra mods are needed.
   Known problem of patch 0.8.1: after leaving a match to the main menu the next match can have no
   bots. Restart the game before the next match.
   The settings act in single player only, not when you play with friends.
   At every save the patch keeps a copy of its settings in its folder, and the copy holds your EA
   mail and password: do not share that folder or the game folder.
   PLAY starts the game through the patch, together with the mods of this add-on; without the tick
   the game starts as before (2-play.bat starts without the patch). The menu writes the score, the
   weather, the vehicle respawn and the skipped warm-up to user.cfg in the patch folder ("Remove mod"
   takes them out). After an update of the game or the bot mod, install the patch again (the button comes back).
   Tested in game: the start, the mods of this add-on, score x3, thick fog, and number of bots,
   elite bots and damage from the settings window. Not every setting one by one. The patch has no
   bot speech.

Elite bots with bot mod v0.3 (on v0.4 see "AI patch for bots" above)
   Some bots in each team spawn as Sentry, Flame Trooper, Tank Hunter, Trench Raider or Infiltrator.
   The tick works only when the community AI patch bf1_bot-Optimize v0.5.21 is installed in
   the game folder AND its file BF1-Bot-Elite-Deploy.fbmod is in this add-on's files\mods
   folder: make it with the patch's "Prepare Elite Resources" tool, it is not in this archive.
   Classes, number per team and the pause between elite bots are set in "Bot behaviour…".
   Two small mods come with it: the flamethrower gets a magazine of 9999, which in practice never runs out (bots did not fire it
   with the endless one; your HUD shows the magazine too) and its AI keeps firing.
   The Tank Hunter rifle fires without a bipod, for the player too: before, Tank Hunter bots could
   not shoot it properly.

Respawn
   x3, x5 or x10: how much faster soldiers come back, you and the bots alike. Conquest usually takes
   15 seconds, x3 makes it about 5. Vehicles come back three times faster with any of them.
   x5 and x10 are not tested in the game yet.

Short victory scene
   The results screen comes up 8 seconds after the last point instead of 33, so the next match
   starts 25 seconds sooner. The bot mod keeps the results screen itself for about 45 seconds,
   that stays. Needs Install.

Score, all modes: as in the game / x0.5 / x2 / x3 / x5 / own number
   How many points or tickets are needed to win. Team Deathmatch: 100 becomes 200, 300 or 500, and x0.5 gives 50 (a match half as long).
   Own number: 5-1000 Team Deathmatch points; the other modes change by the same factor.
   Operations and War Pigeons may keep their own score.
   It is one setting of the game, so it applies to every mode. Tested with x3.

Weather: as in the game / sun / overcast / rain / fog / thick fog / storm
   The weather of the whole match, from the start. New, not tested in the game yet.

Vehicle settings…
   Health, engine power, top speed, steering, turret speed, self heal and boost of every vehicle;
   reload, rate of fire, magazine, overheat, damage and blast radius of vehicle weapons; cooldown
   and charges of abilities; handling of planes. Empty cell = as in the game. Press Save, then
   Install. Not tested in the game yet. Reset: "Reset all" in the window.
Weapon settings…
   For any gun, elite ones included: magazine, rate of fire, reload and bolt speed, bullet
   speed, recoil, spread from the hip and when aiming (two columns), pellets of shotguns, overheating, fire mode (single, automatic, burst).
   Every gun has two lists, "Fire mode 1" and "Fire mode 2", even if it has only one mode in the game;
   "none" in the second list means one mode. The BAR's fire mode key (usually V) switches them. On
   bolt-action rifles and the Tankgewehr the V key also changes the sight distance, so the menu marks
   those guns with ⚠. An empty cell means "as in the game". The "Sights" tab
   changes magnification, e.g. every 10x sight becomes 20x. The flamethrower's fire damage can
   be raised too, and so can the blast damage and radius of the Infiltrator's grenade launcher.
   Infiltrator artillery: more shells, faster refill, more flares, more strikes at once. Artillery is new and not
   tested in the game yet. Applies on every map, bots too. Press "Install" afterwards: the installer
   builds the weapon mod (a few minutes the first time).

Bot behaviour…
   Settings of the AI patch bf1_bot-Optimize: damage, what bots may not do, bot classes,
   vehicles, grenades, smoke, shotguns, anti-air and fixed guns, a later bot respawn. It changes only the lines you changed in bf1bot_tweaks.ini.

Server settings…
   Your own settings for every map and mode. Start it with "PLAY THIS MODE", then in the game
   choose the same map and mode.

The warm-up before the round is always switched off (launch arguments -Game.DisablePreRound and
-GameSettings.DisablePreRound): most of the freezes we saw happened at the round restart after it.

WHAT HAS BEEN TESTED: everything ticked with Sinai 8-9-8 and the cooldown, and smaller sets.
Not every combination of ticks has been played. Other maps than Sinai are hardly tested.
The community AI patch bf1_bot-Optimize: v0.4.1 and v0.5.21 crashed at the round restart after
the warm-up. With the warm-up off, v0.5.21 played fine (elite bots on Sinai, 30 bots), but on
one computer the game sometimes froze on a black screen at "exit to menu": then close the game.
Elite bots together with every other tick have been installed, not played for long yet.


BOTS

- Set the number of bots in the bot mod's settings, or type in the game chat: !setbot 64
- "Bot settings" opens the bot mod's own console if it is in the game folder. Raise
  "Vehicle crew cap per team" from 14 to 24-32 so bots use the extra vehicles.


IF SOMETHING GOES WRONG

- Crash or freeze (especially at a round restart): untick things one by one and press
  "Install" again: first elite classes at deploy and elite kits, then Sinai vehicles, then the cooldown and ammo.
  Weapon settings: "Reset all" in their window.
- Black screen at "exit to menu": when the game was started with "PLAY", it closes by itself after
  about a minute (your progress is already saved by then). Not with v0.4: close it with Alt+F4.
- Nothing changed: start the game with the "PLAY" button.
- Tell the person who gave you this archive: map, mode, what was ticked, when it broke.
  Do NOT send config.txt.


The installation does not change the original game files: it creates the folder
ModData\BF1_Extra and adds the file CryptBase.dll (a Frosty file). The source code of the
menu and the installer is open, in the "files" folder. All of the project (tools, notes, history):
https://github.com/KartShal/BF1-Bots-Extra-Source . You may change it and continue it on your own.

Authorship: the mod uses 11 unchanged files of Frosty Toolsuite 1.0.6.3 (authors: CadeEvs and contributors,
https://github.com/CadeEvs/FrostyToolsuite, license CC BY-NC-ND 4.0, https://creativecommons.org/licenses/by-nc-nd/4.0/).
You do not need to download Frosty separately; details are in files\frosty\LICENSES.txt.
