# BF1 Bots Extra: source

Source code, tools and notes of **BF1 Bots Extra**, a free add-on for the Battlefield 1 **offline** bot mod.

- **Only want to play?** Download the ready package from [BF1-Bots-Extra-Download](https://github.com/KartShal/BF1-Bots-Extra-Download/releases/latest).
- **Want to experiment or continue the project?** You are in the right place. Fork it, change it, publish your own version. You do not need to ask.

Most notes are in Russian, because the project was made in Russian. A browser translator or an AI assistant handles them well. Code comments are in English.

## What is where

| Folder | What it is |
|---|---|
| `BF1-Bots-Extra/` | The package players get: `START.bat` compiles the menu from `files/*.cs`, `files/install.ps1` builds and installs the mods, `files/mods/` holds the ready mods |
| `tools/src/` | Command line tools (C#): read game data (`Explore.cs`, `ModDump.cs`), make mods (`Export*.cs`), check them (`ModList.cs`, `StructDiff.cs`, `GameDiff.cs`) |
| `tools/scripts/` | Trial profiles, the release archive, scripts for ported weapons |
| `tools/recipes/`, `tools/weapons/` | Lists of changed values the tools read |
| `tools/humanizer-ru/` | Russian speech and names for `bf1-bot-humanizer` |
| `docs/NOTES.md` | Everything we learned, what was tried and what failed. **Read this first** |
| `docs/PORTED-WEAPONS.md` | How ported weapons work: animations, 4.9 GB down to about 0.2 GB, making them new weapons instead of replacements |
| `docs/VEHICLES.md`, `docs/WEAPONS.md`, `docs/BOTS.md` | Vehicles, weapon list, bots |
| `PLAN.md` | The log of tasks, done and open |
| `CLAUDE.md` | Rules and workflow for the AI assistant that helped to make this (useful for people too) |

## Build

You need Windows, Battlefield 1 and, for the tools only, the Editor of [Frosty Toolsuite 1.0.6.3](https://github.com/CadeEvs/FrostyToolsuite/releases). The C# compiler that comes with Windows is enough, Visual Studio is not needed.

The menu and the mods need no build step: run `START.bat` in `BF1-Bots-Extra`.

```powershell
# all tools; the last line should be "compiled N, failed:" with nothing after it
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 -Run C:\BF1-tools\run -Frosty "C:\Frosty\FrostyEditor"

# look at a game file (run the tools from their own folder)
cd C:\BF1-tools\run
.\Explore.exe C:\BF1-tools\run "<game folder>" dump Gameplay/Weapons/SMG/MP18/MP18

# what a mod changes
.\ModList.exe C:\BF1-tools\run <mod.fbmod>

# the zip for a release (from the repository folder)
python tools\scripts\makezip.py .
```

The code is C# 5, because that is what the built-in compiler understands.

Trial of a new mod: put it in `files/mods`, add it to `tools/scripts/test-trial.ps1`, run with `-DryRun` first (expected: `check ok`), then without it as administrator. A trial gets its own profile in `ModData` and does not touch the normal one.

## Rules we kept

- **Offline only.** Nothing here is for official online matches, and nothing goes around EA's protection or anti-cheat. Please keep it this way.
- The bot mod keeps the **EA email and password as plain text** in its settings file in the game folder. Never publish that file, its copies or game logs.
- **Never delete `ModData` recursively.** `Data` inside a profile is a link to the real game files. Use `UNINSTALL.bat`.
- A change counts as working only after somebody has tried it in the game. Say honestly what was not tried.
- Other people's mods are published only with their permission.

## Help

Pull requests and issues are welcome. Nobody has to wait for the author: if there is no answer, fork the project and go on.

## Credits and license

Made by KartShal together with [Claude](https://claude.com/claude-code), an AI by Anthropic. Our own code is under the [MIT license](LICENSE); Frosty files, game data and other people's work are not, see [NOTICE.md](NOTICE.md).

Thanks to CadeEvs and the Frosty contributors, the authors of the offline bot mod, and Resbeaconbot for the Seven Weapons mod.
