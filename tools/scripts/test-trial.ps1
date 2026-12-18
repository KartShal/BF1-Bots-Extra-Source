# A trial: the menu's current settings plus one new mod, in its own profile, then the game.
#   -Trial behemoth   behemoth from the start of a Conquest match  (BF1_test_behemoth.bat)
#   -Trial supertank  a super tank parked at both Sinai bases      (BF1_test_supertank.bat)
#   -Trial variants   campaign weapon variants in the class kits   (no .bat yet: run this script as administrator)
#   -Trial custom     copy of the C96 with its own name, 20 rounds, 600 rpm (no .bat yet: run this script as administrator)
#   -Trial juggernaut a new class: Sentry with medical crate, ammo crate and flare gun (no .bat yet: run this script as administrator)
#   -Trial zk383      the ZK-383 in the Ribeyrolles slot, cut out of Seven Weapons (BF1-ZK383-Ribeyrolles.fbmod, not in git; tools\scripts\extract-port.py)
#   -Trial sevenweapons  the whole Seven Weapons mod by Resbeaconbot as it is, alone, without the menu's settings (the file is not in git)
#   -Trial swamiens      the same, cut down to the Amiens animations only (BF1-SW-AmiensOnly.fbmod, made by tools\scripts\extract-port.py --all; for bisecting)
#   -Trial sevensmall    the Seven Weapons mod with small map animations (BF1-SevenWeapons-Small.fbmod + .anim), alone, as sevenweapons (not in git)
#   -Trial zk383small    the ZK-383 with small map animations (BF1-ZK383-Small.fbmod + .anim), with the menu's settings, as zk383 (not in git)
#   -Trial zk383new      the ZK-383 as a weapon of its own next to the Ribeyrolles (BF1-ZK383-New.fbmod + .anim, BF1-ZK383-Menu.fbmod), alone, without the menu's settings (not in git)
#   -Trial sevennew      all seven ported weapons as weapons of their own (BF1-SevenWeapons-New.fbmod + .anim, BF1-SevenWeapons-Menu.fbmod), without the menu's settings (not in git)
#   -Trial medicgl    medic rifle grenade launcher: 5 grenades per load, 400 rpm, reload twice as fast (BF1-Medic-RifleGL.fbmod; no .bat yet: run this script as administrator)
#   -Trial fog        weather type 4 (storm or thick fog) all round: launch argument -BFServer.EnableAlwaysFog true, the menu's profile BF1_Extra as it is, nothing built (BF1_test_fog.bat)
# The normal profile and the menu are not touched. Run as administrator (the .bat files do that).
# The menu's watchdog starts with the game, as with the menu's Play.
param([ValidateSet('behemoth', 'supertank', 'variants', 'custom', 'fog', 'juggernaut', 'zk383', 'sevenweapons', 'swamiens', 'sevensmall', 'zk383small', 'zk383new', 'sevennew', 'medicgl')][string]$Trial = 'behemoth', [switch]$Reinstall, [switch]$DryRun)
$ErrorActionPreference = 'Stop'
trap { Write-Host $_ -ForegroundColor Red; if (-not $DryRun) { Read-Host 'Нажмите Enter' | Out-Null }; exit 1 }
$root = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'BF1-Bots-Extra'
$files = Join-Path $root 'files'
# The super tank's spot is filled by the same match-start signal, so it needs the behemoth mod too.
$mods = @{ behemoth = @('BF1-Behemoth-Start.fbmod'); supertank = @('BF1-Behemoth-Start.fbmod', 'BF1-SuperTank.fbmod'); variants = @('BF1-Campaign-Variants.fbmod'); custom = @('BF1-Custom-C96.fbmod'); juggernaut = @(); zk383 = @('BF1-ZK383-Ribeyrolles.fbmod'); sevenweapons = @('BF1-Offline-SevenWeapons-AllMaps-0.5.0.fbmod'); swamiens = @('BF1-SW-AmiensOnly.fbmod'); fog = @(); sevensmall = @('BF1-SevenWeapons-Small.fbmod'); zk383small = @('BF1-ZK383-Small.fbmod'); zk383new = @('BF1-ZK383-New.fbmod', 'BF1-ZK383-Menu.fbmod'); sevennew = @('BF1-SevenWeapons-New.fbmod', 'BF1-SevenWeapons-Menu.fbmod'); medicgl = @('BF1-Medic-RifleGL.fbmod') }[$Trial]
$pack = "BF1_Extra_$Trial"
# The fog trial builds nothing: it starts the menu's own profile with one more launch argument.
$fog = $Trial -eq 'fog'
if ($fog) { $pack = 'BF1_Extra' }

$ini = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $files 'menu.ini') -Encoding UTF8) {
    if ($line -match '^([\w.]+)=(.*)$') { $ini[$matches[1]] = $matches[2] }
}
# The Seven Weapons trial is clean: none of the menu's mods, only the game folder and the language are taken from menu.ini.
if ($Trial -in 'sevenweapons', 'swamiens', 'sevensmall', 'zk383new', 'sevennew') { foreach ($k in @($ini.Keys)) { if ($k -ne 'game' -and $k -ne 'language') { $ini.Remove($k) } }; $ini['sinai'] = '0'; $ini['score'] = '1'; $ini['weather'] = '-1'; $ini['respawn'] = 'n' }
function Flag($name) { if ($ini[$name] -eq 'y') { 'y' } else { 'n' } }
$game = $ini['game']
$score = $ini['score']
$weather = $ini['weather']
$respawn = $ini['respawn']
if ($respawn -notin 'n', 'y', '5', '10') { $respawn = 'n' }

# v0.4 starts bf1_no_drm.exe; the old BF1OFFLINE.exe can stay in the folder next to it, so bf1_no_drm.exe counts first.
$newBot = Test-Path -LiteralPath "$game\bf1_no_drm.exe"
$exe = if ($newBot) { 'bf1_no_drm.exe' } else { 'BF1OFFLINE.exe' }
if (Get-Process -Name bf1, BF1OFFLINE, bf1_no_drm -ErrorAction SilentlyContinue) { throw 'Сначала закройте игру.' }

if (-not $fog) {
    # Built again when a trial mod is newer than the profile (the Juggernaut is built by the installer from its source, so its source counts).
    $built = "$game\ModData\$pack\patch\mods.json"
    $sources = @($mods | ForEach-Object { Join-Path $files "mods\$_" })
    # A mod's weapon animations (.anim next to it) and AntMaps.cs, which writes them into the profile, count as sources too.
    $anims = @($mods | ForEach-Object { [IO.Path]::ChangeExtension((Join-Path $files "mods\$_"), '.anim') } | Where-Object { Test-Path -LiteralPath $_ })
    if ($anims.Count -gt 0) { $sources += $anims; $sources += Join-Path $files 'AntMaps.cs' }
    if ($Trial -eq 'juggernaut') { $sources = @(Join-Path $files 'Juggernaut.cs') }
    # The game's own layout file newer than the profile (the game was updated) makes the profile stale too.
    $stale = -not (Test-Path -LiteralPath $built) -or
        @($sources | Where-Object { (Get-Item -LiteralPath $_).LastWriteTime -gt (Get-Item -LiteralPath $built).LastWriteTime }).Count -gt 0 -or
        ((Test-Path -LiteralPath "$game\Patch\layout.toc") -and (Get-Item -LiteralPath "$game\Patch\layout.toc").LastWriteTime -gt (Get-Item -LiteralPath $built).LastWriteTime)

    if ($DryRun -or $Reinstall -or $stale -or -not (Test-Path -LiteralPath "$game\ModData\$pack\Patch\layout.toc")) {
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $files 'install.ps1'),
            '-Lang', 'ru', '-Game', $game, '-Ammo', (Flag 'ammo'), '-Sinai', $ini['sinai'],
            '-Kits', (Flag 'kits'), '-Respawn', $respawn, '-Cooldown', (Flag 'cooldown'), '-Elite', (Flag 'elite'),
            '-Armor', (Flag 'armor'), '-EliteBots', $(if ($newBot) { 'n' } else { Flag 'ebots' }), '-Custom', (Flag 'c96'), '-Seven', $(if ($Trial -in 'custom', 'variants', 'zk383', 'zk383small') { 'n' } else { Flag 'seven' }), '-Juggernaut', $(if ($Trial -eq 'juggernaut') { 'y' } else { Flag 'jugg' }), '-Quick', (Flag 'quick'), '-Score', $score, '-Weather', $(if ($weather) { $weather } else { '-1' }),
            '-Pack', $pack)
        # An empty -Extra would be lost in PowerShell 5.1, so it is passed only when there is a mod.
        if (@($mods).Count -gt 0) { $arguments += '-Extra', ($mods -join ',') }
        if ($DryRun) { $arguments += '-DryRun' }
        & powershell.exe @arguments
        if ($LASTEXITCODE -ne 0) { throw 'Установка пробного профиля не удалась (см. строки выше).' }
    }
} else {
    if ($DryRun) { Write-Output 'check ok (fog: nothing to build)'; return }
}
if ($DryRun) { return }
$hasProfile = Test-Path -LiteralPath "$game\ModData\$pack\Patch\layout.toc"
if (-not $hasProfile -and -not $fog) { throw 'Пробный профиль не создан.' }

$run = ''
if ($hasProfile) { $run = "-dataPath `"ModData/$pack`"" }
# The speed table of install.ps1 and Menu.cs (vehicles stay x3).
$respawnArgs = switch ($respawn) {
    'y' { ' -Server.SoldierRespawnTimeScale 0.33 -SyncedGame.ManDownTimeModifier 0.17 -Server.VehicleRespawnTimeScale 0.33' }
    '5' { ' -Server.SoldierRespawnTimeScale 0.2 -SyncedGame.ManDownTimeModifier 0.1 -Server.VehicleRespawnTimeScale 0.33' }
    '10' { ' -Server.SoldierRespawnTimeScale 0.1 -SyncedGame.ManDownTimeModifier 0.05 -Server.VehicleRespawnTimeScale 0.33' }
    default { '' }
}
$run += $respawnArgs
$run += ' -Game.DisablePreRound true -GameSettings.DisablePreRound true'
if ($score -match '^\d{1,2}(\.\d{1,2})?$' -and $score -ne '1') { $run += " -SyncedBFSettings.TicketCountScale $(if ($score -match '\.') { $score } else { "$score.0" })" }
if ($weather -in '0', '1', '2', '3', '4', '5') { $run += " -SyncedBFSettings.WeatherSequencerState $weather" }
if ($fog) { $run += ' -BFServer.EnableAlwaysFog true' }
Start-Process -FilePath "$game\$exe" -WorkingDirectory $game -ArgumentList $run
# The same watchdog as the menu's: closes the game if it freezes on the way to the main menu.
$watchdog = Join-Path $files 'watchdog.ps1'
# Only for the old program: v0.4 writes no runtime log for it.
if ($exe -eq 'BF1OFFLINE.exe' -and (Test-Path -LiteralPath $watchdog)) {
    Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$watchdog`"", '-Reports', "`"$game\reports`"")
}
