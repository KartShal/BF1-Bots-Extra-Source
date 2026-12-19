param([string]$Game, [string]$Only = '', [string]$Log, [switch]$Hold)
# With -Log the script runs itself again in this process and writes every line of its output to that file: the menu shows it, no window is needed.
if ($Log -and -not $env:BF1X_LOGGED) {
    $env:BF1X_LOGGED = '1'
    $code = 1
    $out = New-Object IO.StreamWriter($Log, $false, (New-Object Text.UTF8Encoding($false)))
    $out.AutoFlush = $true
    try {
        & $PSCommandPath @PSBoundParameters *>&1 | ForEach-Object { $out.WriteLine([string]$_) }
        $code = $LASTEXITCODE
    } catch { $out.WriteLine("@error $_") }
    finally { $out.Close() }
    exit $code
}
# Removes what the installer added: the ModData\BF1_Extra and BF1_Extra_<code> profiles and CryptBase.dll (only if the installer added it).
# -Only name,name removes just these profiles (for old trials) and leaves everything else, the settings and CryptBase.dll included.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$files = $PSScriptRoot
$root = Split-Path $files

$settingsFile = Join-Path $files 'settings.json'
$settings = $null
if (Test-Path -LiteralPath $settingsFile) { $settings = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json }

# Message in the language chosen at install time; English and Spanish if that is not known.
function Say($english, $spanish, $russian, $color) {
    $lang = if ($settings) { [string]$settings.lang } else { '' }
    $text = if ($lang -eq 'es') { $spanish } elseif ($lang -eq 'en') { $english } elseif ($lang -eq 'ru') { $russian } else { "$english / $spanish" }
    $kind = @{ Red = 'error'; Green = 'done'; Yellow = 'warn' }[[string]$color]
    if ($env:BF1X_LOGGED -and $kind) { Write-Host "@$kind $text" } else { Write-Host $text -ForegroundColor $color }
}
function Wait-Close { if ($Hold) { Read-Host 'Enter' | Out-Null } }
function Stop-Uninstall($english, $spanish, $russian) { Say "ERROR: $english" "ERROR: $spanish" "ОШИБКА: $russian" Red; Wait-Close; exit 1 }
if (-not $Game -and $settings) { $Game = $settings.game }
if (-not $Game) { $Game = Read-Host 'Path to the Battlefield 1 folder / Ruta de la carpeta de Battlefield 1' }
$Game = $Game.Trim('"').TrimEnd('\')
if (-not (Test-Path -LiteralPath "$Game\bf1_no_drm.exe") -and -not (Test-Path -LiteralPath "$Game\BF1OFFLINE.exe")) { Stop-Uninstall 'this is not a Battlefield 1 folder with the bot mod' 'esta no es una carpeta de Battlefield 1 con el mod de bots' 'это не папка Battlefield 1 с бот-модом' }
if (Get-Process -Name bf1, BF1OFFLINE, bf1_no_drm -ErrorAction SilentlyContinue) { Stop-Uninstall 'close the game first' 'cierra primero el juego' 'сначала закройте игру' }

# Data and Update inside a profile are LINKS to the real game folders. Only the links are removed first.
$profiles = @()
if (Test-Path -LiteralPath "$Game\ModData") {
    $profiles = @(Get-ChildItem -LiteralPath "$Game\ModData" -Directory -Force | Where-Object { $_.Name -match '^BF1_Extra(_[a-z0-9]+)?$' })
}
if ($Only) {
    $names = @($Only -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $missing = @($names | Where-Object { @($profiles | ForEach-Object { $_.Name }) -notcontains $_ })
    if ($names.Count -eq 0 -or $missing.Count -gt 0) { Stop-Uninstall "no such profile, nothing was deleted: $missing" "no existe ese perfil, no se borró nada: $missing" "нет такого профиля, ничего не удалено: $missing" }
    $profiles = @($profiles | Where-Object { $names -contains $_.Name })
}
foreach ($folder in $profiles) {
    $path = $folder.FullName
    cmd /c "rmdir `"$path\Data`" 2>nul"
    cmd /c "rmdir `"$path\Update`" 2>nul"
    if (Test-Path -LiteralPath "$path\Data") { Stop-Uninstall "could not remove the link $path\Data, nothing else was deleted" "no se pudo quitar el enlace $path\Data, no se borró nada más" "не удалось убрать ссылку $path\Data, больше ничего не удалялось" }
    cmd /c "rmdir /s /q `"$path`""
    if (Test-Path -LiteralPath $path) { Stop-Uninstall "could not delete $path" "no se pudo borrar $path" "не удалось удалить $path" }
}
if ($Only) {
    foreach ($folder in $profiles) { Write-Host $folder.Name }
    Say 'Removed.' 'Eliminado.' 'Удалено.' Green
    Wait-Close
    exit 0
}
if ((Test-Path -LiteralPath "$Game\ModData") -and -not (Get-ChildItem -LiteralPath "$Game\ModData" -Force)) { cmd /c "rmdir `"$Game\ModData`"" }

$crypt = "$Game\CryptBase.dll"
# The menu puts the same file next to the AI patch so that the mods load there: the copy goes too.
$patchCrypt = "$Game\BF1BOT_Alpha_Solo\CryptBase.dll"
if ((Test-Path -LiteralPath $patchCrypt) -and (Test-Path -LiteralPath $crypt) -and ((Get-FileHash -LiteralPath $patchCrypt).Hash -eq (Get-FileHash -LiteralPath $crypt).Hash)) {
    Remove-Item -LiteralPath $patchCrypt -Force
}
# The menu writes these game settings into the patch's user.cfg: only those lines go, the rest of the file stays.
$patchCfg = "$Game\BF1BOT_Alpha_Solo\user.cfg"
$cfgKeys = 'Server.VehicleRespawnTimeScale', 'Game.DisablePreRound', 'GameSettings.DisablePreRound', 'SyncedBFSettings.TicketCountScale', 'SyncedBFSettings.WeatherSequencerState'
if (Test-Path -LiteralPath $patchCfg) {
    $kept = @(Get-Content -LiteralPath $patchCfg | Where-Object { $cfgKeys -notcontains (($_.Trim() -split '\s+')[0]) })
    if (@($kept | Where-Object { $_.Trim() -ne '' }).Count -eq 0) { Remove-Item -LiteralPath $patchCfg -Force }
    else { [IO.File]::WriteAllLines($patchCfg, [string[]]$kept, (New-Object Text.UTF8Encoding($false))) }
}
if ($settings -and $settings.addedCryptBase -and (Test-Path -LiteralPath $crypt) -and ((Get-FileHash -LiteralPath $crypt).Hash -eq $settings.cryptHash)) {
    Remove-Item -LiteralPath $crypt -Force
}
foreach ($file in (Join-Path $root '2-play.bat'), $settingsFile) { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force } }
Say 'Removed.' 'Eliminado.' 'Удалено.' Green
if (Test-Path -LiteralPath $crypt) {
    Say 'CryptBase.dll was left: it was in the game folder before the installation. Check it yourself before playing online.' 'Se dejó CryptBase.dll: ya estaba en la carpeta del juego antes de instalar. Revísalo antes de jugar en línea.' 'CryptBase.dll оставлен: он был в папке игры до установки. Перед сетевой игрой проверьте это сами.' Yellow
}
Wait-Close
exit 0
