# Trial: the menu's current settings plus "behemoth from the start", in its own profile, then the game.
# The normal profile and the menu are not touched. Run as administrator (BF1_test_behemoth.bat does that).
param([switch]$Reinstall, [switch]$DryRun)
$ErrorActionPreference = 'Stop'
trap { Write-Host $_ -ForegroundColor Red; if (-not $DryRun) { Read-Host 'Нажмите Enter' | Out-Null }; exit 1 }
$root = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'BF1-Bots-Extra'
$files = Join-Path $root 'files'
$pack = 'BF1_Extra_behemoth'

$ini = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $files 'menu.ini') -Encoding UTF8) {
    if ($line -match '^([\w.]+)=(.*)$') { $ini[$matches[1]] = $matches[2] }
}
function Flag($name) { if ($ini[$name] -eq 'y') { 'y' } else { 'n' } }
$game = $ini['game']
$score = $ini['score']

if (Get-Process -Name bf1, BF1OFFLINE -ErrorAction SilentlyContinue) { throw 'Сначала закройте игру.' }

if ($DryRun -or $Reinstall -or -not (Test-Path -LiteralPath "$game\ModData\$pack\Patch\layout.toc")) {
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $files 'install.ps1'),
        '-Lang', 'ru', '-Game', $game, '-Frosty', $ini['frosty'], '-Ammo', (Flag 'ammo'), '-Sinai', $ini['sinai'],
        '-Kits', (Flag 'kits'), '-Respawn', (Flag 'respawn'), '-Cooldown', (Flag 'cooldown'), '-Elite', (Flag 'elite'),
        '-Armor', (Flag 'armor'), '-EliteBots', (Flag 'ebots'), '-Score', $score,
        '-Pack', $pack, '-Extra', 'BF1-Behemoth-Start.fbmod')
    if ($DryRun) { $arguments += '-DryRun' }
    & powershell.exe @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Установка пробного профиля не удалась (см. строки выше).' }
}
if ($DryRun) { return }
if (-not (Test-Path -LiteralPath "$game\ModData\$pack\Patch\layout.toc")) { throw 'Пробный профиль не создан.' }

$run = "-dataPath `"ModData/$pack`""
if ((Flag 'respawn') -eq 'y') { $run += ' -Server.SoldierRespawnTimeScale 0.33 -SyncedGame.ManDownTimeModifier 0.17 -Server.VehicleRespawnTimeScale 0.33' }
$run += ' -Game.DisablePreRound true -GameSettings.DisablePreRound true'
if ($score -in '2', '3', '5') { $run += " -SyncedBFSettings.TicketCountScale $score.0" }
Start-Process -FilePath "$game\BF1OFFLINE.exe" -WorkingDirectory $game -ArgumentList $run
