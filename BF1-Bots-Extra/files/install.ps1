param([string]$Lang = 'en', [string]$Game, [string]$Ammo = 'n', [string]$Limit = '0', [string]$Tanks = 'n', [string]$Planes = 'n', [string]$Cavalry = 'n', [string]$Sinai = '0', [string]$Kits = 'n', [string]$Respawn = 'n', [string]$Cooldown = 'n', [string]$Elite = 'n', [string]$Armor = 'n', [string]$EliteBots = 'n', [string]$Custom = 'n', [string]$Juggernaut = 'n', [string]$Seven = 'n', [string]$Quick = 'n', [string]$Score = '1', [string]$Weather = '-1', [string]$Pack = 'BF1_Extra', [string]$Extra = '', [string]$Log, [switch]$Hold, [switch]$DryRun)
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
if ($Sinai -notin '0', '565', '898') { $Sinai = '0' }
if ($Respawn -notin 'n', 'y', '5', '10') { $Respawn = 'n' }
if ($Weather -notin '-1', '0', '1', '2', '3', '4', '5') { $Weather = '-1' }
# Installs the add-on for the BF1 offline bot mod. Original game files are not changed: it creates
# ModData\BF1_Extra and, if missing, adds CryptBase.dll from files\frosty. It never starts the game.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$files = $PSScriptRoot
$root = Split-Path $files
# 11 unchanged files of Frosty Mod Manager 1.0.6.3, see frosty\LICENSES.txt.
$Frosty = Join-Path $files 'frosty'
# Only our own profile names: the folder of this name is deleted and built again.
if ($Pack -notmatch '^BF1_Extra(_[a-z0-9]+)?$') { $Pack = 'BF1_Extra' }

$texts = @{
    ru = @{
        error = 'ОШИБКА'; title = '=== Надстройка для офлайн бот-мода Battlefield 1 ==='
        warning = 'Только для игры с ботами без сети.'
        noFolder = 'папка не выбрана'
        pickGame = 'Выберите папку Battlefield 1 (где лежит bf1_no_drm.exe или BF1OFFLINE.exe)'
        noBotMod = 'в папке нет bf1_no_drm.exe или BF1OFFLINE.exe: сначала установите бот-мод и проверьте, что он работает'
        game = 'Игра'; closeGame = 'сначала закройте игру'
        noLink = 'не удалось убрать ссылку, больше ничего не удалялось:'; noRemove = 'не удалось удалить старый профиль:'
        noEliteBots = 'для элитных ботов нужен ИИ-патч bf1_bot-Optimize v0.5.21 в папке игры и его BF1-Bot-Elite-Deploy.fbmod в папке files\mods'
        badFrosty = 'файл Frosty пропал или повреждён. Распакуйте архив заново целиком. Если файл снова пропадёт, посмотрите журнал защиты антивируса. Файл:'
        missing = 'не найден файл'
        otherCrypt = 'в папке игры уже лежит другой CryptBase.dll; ничего не изменено'
        noBuild = 'не удалось собрать вспомогательную программу'
        working = 'Устанавливаю, это может занять несколько минут. Не закрывайте окно.'
        failed = 'Frosty не смог создать профиль (см. строки выше)'
        noLinks = 'Frosty не смог создать символические ссылки в папке игры. Обычно их запрещает антивирус.'
        linksHelp = @('Что сделать:', '  1) Распакуйте архив в простую папку, например C:\BF1Extra: не в OneDrive и без знаков & % ! в пути.', '  2) Временно выключите сторонний антивирус. Если его нет: Безопасность Windows > Защита от вирусов и угроз > Управление защитой от программ-шантажистов > выключите «Контролируемый доступ к папкам».', '  3) Снова запустите START.bat и на запрос прав администратора нажмите «Да».')
        weapons = 'Собираю настройки оружия...'; weaponsFailed = 'не удалось собрать настройки оружия (см. строки выше)'
        vehiclesBuild = 'Собираю настройки техники...'; vehiclesBuildFailed = 'не удалось собрать настройки техники (см. строки выше)'
        juggernaut = 'Собираю класс «Джаггернаут»...'; juggernautFailed = 'не удалось собрать класс «Джаггернаут» (см. строки выше)'
        anim = 'Добавляю анимации оружия на карты...'; animFailed = 'не удалось добавить анимации оружия на карты (см. строки выше)'
        compress = 'Сжимаю профиль, чтобы он занимал меньше места...'; compressFailed = 'профиль не удалось сжать полностью: он займёт больше места, на игру это не влияет'
        partial = 'профиль создан не полностью'
        reused = 'Не менялось, беру готовое:'
        profileReused = 'Моды и игра не менялись, оставляю прежнюю установку.'
        done = 'ГОТОВО. Можно играть.'; press = 'Нажмите Enter, чтобы закрыть окно'
    }
    en = @{
        error = 'ERROR'; title = '=== Add-on for the Battlefield 1 offline bot mod ==='
        warning = 'Only for offline play with bots. Remove it before playing official online.'
        noFolder = 'no folder was chosen'
        pickGame = 'Choose the Battlefield 1 folder (the one with bf1_no_drm.exe or BF1OFFLINE.exe)'
        noBotMod = 'there is no bf1_no_drm.exe or BF1OFFLINE.exe in this folder: install the bot mod first and check that it works'
        game = 'Game'; closeGame = 'close the game first'
        noLink = 'could not remove the link, nothing else was deleted:'; noRemove = 'could not delete the old profile:'
        noEliteBots = 'elite bots need the AI patch bf1_bot-Optimize v0.5.21 in the game folder and its BF1-Bot-Elite-Deploy.fbmod in the files\mods folder'
        yesNo = '[Y/n]'
        askAmmo = '1) Unlimited ammo (bots too)?'
        vehicles = '2) Vehicles:'; v0 = '     0 - as in the game'
        v1 = '     1 - tanks x2              (tested)'
        v2 = '     2 - tanks and planes x2   (tested less)'
        askVehicles = '   Type 0, 1 or 2'; badVehicles = 'for vehicles type 0, 1 or 2'
        askRespawn = '3) Fast respawn for soldiers and vehicles?'
        badFrosty = 'a Frosty file is missing or damaged. Unpack the whole archive again. If the file disappears again, look at the protection history of your antivirus. File:'
        missing = 'file not found:'
        otherCrypt = 'the game folder already has a different CryptBase.dll; nothing was changed'
        noBuild = 'could not build the helper program'
        working = 'Installing, this can take a few minutes. Do not close this window.'
        failed = 'Frosty could not create the profile (see the lines above)'
        noLinks = 'Frosty could not create symbolic links in the game folder. Usually an antivirus blocks them.'
        linksHelp = @('What to do:', '  1) Unpack the archive into a simple folder, for example C:\BF1Extra: not in OneDrive and with no & % ! in the path.', '  2) Turn off a third-party antivirus for a while. If there is none: Windows Security > Virus & threat protection > Manage ransomware protection > turn off Controlled folder access.', '  3) Run START.bat again and press Yes when asked for administrator rights.')
        weapons = 'Building the weapon settings...'; weaponsFailed = 'could not build the weapon settings (see the lines above)'
        vehiclesBuild = 'Building the vehicle settings...'; vehiclesBuildFailed = 'could not build the vehicle settings (see the lines above)'
        juggernaut = 'Building the Juggernaut class...'; juggernautFailed = 'could not build the Juggernaut class (see the lines above)'
        anim = 'Adding the weapon animations to the maps...'; animFailed = 'could not add the weapon animations to the maps (see the lines above)'
        compress = 'Compressing the profile to save disk space...'; compressFailed = 'the profile could not be fully compressed: it takes more space, the game is not affected'
        partial = 'the profile was not created completely'
        reused = 'Not changed, using the ready one:'
        profileReused = 'Mods and game not changed, keeping the previous install.'
        done = 'DONE. You can play.'; press = 'Press Enter to close this window'
    }
    es = @{
        error = 'ERROR'; title = '=== Complemento para el mod de bots sin conexión de Battlefield 1 ==='
        warning = 'Solo para jugar sin conexión contra bots. Quítalo antes de jugar en línea.'
        noFolder = 'no se eligió ninguna carpeta'
        pickGame = 'Elige la carpeta de Battlefield 1 (la que tiene bf1_no_drm.exe o BF1OFFLINE.exe)'
        noBotMod = 'en esta carpeta no está bf1_no_drm.exe ni BF1OFFLINE.exe: instala primero el mod de bots y comprueba que funciona'
        game = 'Juego'; closeGame = 'cierra primero el juego'
        noLink = 'no se pudo quitar el enlace, no se borró nada más:'; noRemove = 'no se pudo borrar el perfil anterior:'
        noEliteBots = 'los bots de élite requieren el parche IA bf1_bot-Optimize v0.5.21 en la carpeta del juego y su BF1-Bot-Elite-Deploy.fbmod en la carpeta files\mods'
        yesNo = '[S/n]'
        askAmmo = '1) ¿Munición ilimitada (también para los bots)?'
        vehicles = '2) Vehículos:'; v0 = '     0 - como en el juego'
        v1 = '     1 - tanques x2              (probado)'
        v2 = '     2 - tanques y aviones x2    (probado menos)'
        askVehicles = '   Escribe 0, 1 o 2'; badVehicles = 'para los vehículos escribe 0, 1 o 2'
        askRespawn = '3) ¿Reaparición rápida de soldados y vehículos?'
        badFrosty = 'falta un archivo de Frosty o está dañado. Descomprime otra vez todo el archivo. Si vuelve a desaparecer, mira el historial de protección del antivirus. Archivo:'
        missing = 'no se encuentra el archivo:'
        otherCrypt = 'la carpeta del juego ya tiene otro CryptBase.dll; no se cambió nada'
        noBuild = 'no se pudo compilar el programa auxiliar'
        working = 'Instalando, puede tardar unos minutos. No cierres esta ventana.'
        failed = 'Frosty no pudo crear el perfil (mira las líneas de arriba)'
        noLinks = 'Frosty no pudo crear los enlaces simbólicos en la carpeta del juego. Normalmente los bloquea un antivirus.'
        linksHelp = @('Qué hacer:', '  1) Descomprime el archivo en una carpeta sencilla, por ejemplo C:\BF1Extra: no en OneDrive y sin & % ! en la ruta.', '  2) Desactiva un rato el antivirus de terceros. Si no hay: Seguridad de Windows > Protección antivirus y contra amenazas > Administrar la protección contra ransomware > desactiva Acceso controlado a carpetas.', '  3) Vuelve a ejecutar START.bat y pulsa Sí cuando pida permisos de administrador.')
        weapons = 'Preparando los ajustes de armas...'; weaponsFailed = 'no se pudieron preparar los ajustes de armas (mira las líneas de arriba)'
        vehiclesBuild = 'Preparando los ajustes de vehículos...'; vehiclesBuildFailed = 'no se pudieron preparar los ajustes de vehículos (mira las líneas de arriba)'
        juggernaut = 'Preparando la clase Juggernaut...'; juggernautFailed = 'no se pudo preparar la clase Juggernaut (mira las líneas de arriba)'
        anim = 'Añadiendo las animaciones de armas a los mapas...'; animFailed = 'no se pudieron añadir las animaciones de armas a los mapas (mira las líneas de arriba)'
        compress = 'Comprimiendo el perfil para ahorrar espacio...'; compressFailed = 'no se pudo comprimir todo el perfil: ocupa más espacio, el juego no se ve afectado'
        partial = 'el perfil no se creó por completo'
        reused = 'Sin cambios, se usa el ya preparado:'
        profileReused = 'Mods y juego sin cambios, se mantiene la instalación anterior.'
        done = 'LISTO. Puedes jugar.'; press = 'Pulsa Enter para cerrar esta ventana'
    }
}
if (-not $texts.ContainsKey($Lang)) { $Lang = 'en' }
$t = $texts[$Lang]

# A line for the menu's progress window: with -Log it starts with @step, @warn, @done or @error; without it the text is coloured as before.
function Write-Mark($kind, $text, $color) { if ($env:BF1X_LOGGED) { Write-Host "@$kind $text" } else { Write-Host $text -ForegroundColor $color } }
function Wait-Close { if ($Hold) { Write-Host ""; Read-Host $t.press | Out-Null } }
function Stop-Install($text) { Write-Host ""; Write-Mark error "$($t.error): $text" Red; Wait-Close; exit 1 }

function Select-Folder($title) {
    Add-Type -AssemblyName System.Windows.Forms
    Write-Mark step $title Cyan
    $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
    $dialog.Description = $title
    $dialog.ShowNewFolderButton = $false
    if ($dialog.ShowDialog() -ne 'OK') { Stop-Install $t.noFolder }
    return $dialog.SelectedPath
}

function Find-Game {
    $steam = @('C:\Program Files (x86)\Steam', 'C:\Games\Steam', 'D:\Steam', 'D:\SteamLibrary', 'E:\SteamLibrary')
    try { $steam += (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath } catch { }
    foreach ($dir in @($steam)) {
        $list = [IO.Path]::Combine($dir, 'steamapps\libraryfolders.vdf')
        if (Test-Path -LiteralPath $list) {
            foreach ($match in [regex]::Matches([IO.File]::ReadAllText($list), '"path"\s+"([^"]+)"')) { $steam += $match.Groups[1].Value.Replace('\\', '\') }
        }
    }
    foreach ($dir in $steam) {
        if (-not $dir) { continue }
        $candidate = [IO.Path]::Combine($dir, 'steamapps\common\Battlefield 1')
        if ((Test-Path -LiteralPath ([IO.Path]::Combine($candidate, 'bf1_no_drm.exe'))) -or (Test-Path -LiteralPath ([IO.Path]::Combine($candidate, 'BF1OFFLINE.exe')))) { return $candidate }
    }
    return $null
}

# Data and Update inside a profile are LINKS to the real game folders. Only the links are removed first.
function Remove-Profile($path) {
    if (-not (Test-Path -LiteralPath $path)) { return }
    cmd /c "rmdir `"$path\Data`" 2>nul"
    cmd /c "rmdir `"$path\Update`" 2>nul"
    if (Test-Path -LiteralPath "$path\Data") { Stop-Install "$($t.noLink) $path\Data" }
    cmd /c "rmdir /s /q `"$path`""
    if (Test-Path -LiteralPath $path) { Stop-Install "$($t.noRemove) $path" }
}

# Files of a profile that are its own (not links to the game files): they can be compressed. Hard and symbolic links are skipped.
function Get-OwnFile($path) {
    if (-not (Test-Path -LiteralPath "$path\Patch")) { return @() }
    Get-ChildItem -LiteralPath "$path\Patch" -Recurse -File -Force | Where-Object {
        (($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) -and ($_.LinkType -ne 'HardLink')
    }
}

# Compresses the own files of a profile with the Windows compact.exe (LZX), 20 files per call. Returns $false if a call failed.
function Compress-Profile($path) {
    $paths = @(Get-OwnFile $path | ForEach-Object { $_.FullName })
    $ok = $true
    for ($i = 0; $i -lt $paths.Count; $i += 20) {
        $last = [Math]::Min($i + 19, $paths.Count - 1)
        $batch = @($paths[$i..$last])
        & "$env:WINDIR\System32\compact.exe" /c /exe:lzx /i /q @batch | Out-Null
        if ($LASTEXITCODE -ne 0) { $ok = $false }
    }
    return $ok
}

# SHA256 of a file, empty text if the file is not there.
function Get-Sum($path) {
    if (-not (Test-Path -LiteralPath $path)) { return '' }
    # Large sequential reads avoid the small stream buffer in Windows PowerShell.
    $stream = [IO.File]::OpenRead($path)
    try {
        $hash = [Security.Cryptography.SHA256]::Create()
        try {
            if ($stream.Length -lt 1MB) { $digest = $hash.ComputeHash($stream) }
            else {
                if (!$script:sumBuffer) { $script:sumBuffer = [byte[]]::new(1MB) }
                $buf = $script:sumBuffer
                while ($n = $stream.Read($buf, 0, $buf.Length)) {
                    $null = $hash.TransformBlock($buf, 0, $n, $null, 0)
                }
                $null = $hash.TransformFinalBlock($buf, 0, 0)
                $digest = $hash.Hash
            }
            return [BitConverter]::ToString($digest).Replace('-', '')
        } finally { $hash.Dispose() }
    } finally { $stream.Dispose() }
}

# $keyFile is the TEXT of a key file (not its path). The first line is the sum of the ready mod, or 'none'
# if nothing differed; the other lines are the inputs. Returns 'none', 'ready' or '' (must build again).
function Get-Ready($keyFile, $mod, [string[]]$inputs) {
    $lines = @("$keyFile" -split "`r?`n" | Where-Object { $_ -ne '' })
    if ($lines.Count -lt 1) { return '' }
    $rest = @($lines | Select-Object -Skip 1)
    if (($rest -join "`n") -cne (@($inputs) -join "`n")) { return '' }
    $first = [string]$lines[0]
    if ($first -ceq 'none') { return 'none' }
    $modSum = Get-Sum $mod
    if ($modSum -and ($first -ceq $modSum)) { return 'ready' }
    return ''
}

# Writes the key file (a path) after a successful build: first line is the sum of the mod, or 'none' if there is no mod.
function Save-Ready($keyFile, $mod, [string[]]$inputs) {
    $modSum = Get-Sum $mod
    $first = if ($modSum) { $modSum } else { 'none' }
    [IO.File]::WriteAllLines($keyFile, [string[]](@($first) + @($inputs)), (New-Object Text.UTF8Encoding($false)))
}

# Inputs of the whole profile (ModData\<pack>): the game and Frosty it is made from, the game layout (it changes after a game
# update), the Apply tool and the mods in their order. If one of them changed, the profile is made again; otherwise it is kept.
# Seven Weapons Set was just verified by Get-Ready. Reuse that checksum
# for the remaining consumers in this run only, while the file is unchanged.
function Get-ModSum($name) {
    $path = Join-Path $files "mods\$name"
    if ($verifiedSeven -and $name -ceq $sevenSetMod) {
        $info = [IO.FileInfo]::new($path)
        if ($info.Length -eq $verifiedSeven.Length -and $info.LastWriteTimeUtc -eq $verifiedSeven.Time) {
            return $verifiedSeven.Sum
        }
    }
    return Get-Sum $path
}

function Get-ProfileInput($game, $frosty, $files, $pack, [string[]]$mods) {
    $inputs = @("game $game", "pack $pack", "layout $(Get-Sum "$game\Patch\layout.toc")", "frosty $frosty $(Get-Sum "$frosty\FrostySdk.dll")", "apply $(Get-Sum (Join-Path $files 'Apply.cs'))")
    # A mod with an .anim next to it (weapon animations for the maps) adds its own inputs; mods without one add nothing new.
    $hasAnim = $false
    foreach ($m in $mods) {
        $inputs += "mod $m $(Get-ModSum $m)"
        $animPath = [IO.Path]::ChangeExtension((Join-Path $files "mods\$m"), '.anim')
        if (Test-Path -LiteralPath $animPath) { $inputs += "anim $m $(Get-Sum $animPath)"; $hasAnim = $true }
    }
    if ($hasAnim) { $inputs += "antmaps $(Get-Sum (Join-Path $files 'AntMaps.cs'))" }
    return $inputs
}


Write-Mark step $t.title Yellow
Write-Host $t.warning
Write-Host ""

if (-not $Game) { $Game = Find-Game }
if (-not $Game) { $Game = Select-Folder $t.pickGame }
$Game = $Game.TrimEnd('\')
if (-not (Test-Path -LiteralPath "$Game\bf1_no_drm.exe") -and -not (Test-Path -LiteralPath "$Game\BF1OFFLINE.exe")) { Stop-Install $t.noBotMod }
Write-Host "$($t.game): $Game"
if (Get-Process -Name bf1, BF1OFFLINE, bf1_no_drm -ErrorAction SilentlyContinue) { Stop-Install $t.closeGame }

Write-Host ""
# The speed table of Menu.cs and test-trial.ps1: y is x3, vehicles stay x3.
$respawnArgs = switch ($Respawn) {
  'y' { ' -Server.SoldierRespawnTimeScale 0.33 -SyncedGame.ManDownTimeModifier 0.17 -Server.VehicleRespawnTimeScale 0.33' }
  '5' { ' -Server.SoldierRespawnTimeScale 0.2 -SyncedGame.ManDownTimeModifier 0.1 -Server.VehicleRespawnTimeScale 0.33' }
  '10' { ' -Server.SoldierRespawnTimeScale 0.1 -SyncedGame.ManDownTimeModifier 0.05 -Server.VehicleRespawnTimeScale 0.33' }
  default { '' }
}
$mods = @()
if ($Kits -eq 'y') { $mods += 'BF1-Points-K.fbmod'; $mods += 'BF1-Kits-No-Limit.fbmod' }
# Ammo and cooldown change the same weapon files, so each combination is one mod.
if ($Ammo -eq 'y' -and $Cooldown -eq 'y') { $mods += 'BF1-Unlimited-Ammo-Cooldown.fbmod' }
elseif ($Ammo -eq 'y') { $mods += 'BF1-Unlimited-Reserve-Ammo.fbmod' }
elseif ($Cooldown -eq 'y') { $mods += 'BF1-Cooldown.fbmod' }
# Weapon settings of the menu (weapons.txt) become one mod built below with your Frosty. It starts from the
# ammo mod's copies of the same files, so it comes right after it.
$weaponsFile = Join-Path $files 'weapons.txt'
$weaponsMod = 'BF1-Bots-Extra-Weapons.fbmod'
$weaponsBase = @($mods | Where-Object { $_ -match 'Ammo|Cooldown' }) | Select-Object -First 1
$customWeapons = (Test-Path -LiteralPath $weaponsFile) -and
    @(Get-Content -LiteralPath $weaponsFile -Encoding UTF8 | Where-Object { $_ -match '^[WZFA]\t' }).Count -gt 0
# Elite bots: the weapon mod also frees the elite Tank Hunter rifle (see --free-tank-rifle below), so it is built then too.
$freeTankRifle = $EliteBots -eq 'y'
# The old weapon mod is removed only when it is not needed; otherwise it is removed again before a build.
if (-not ($customWeapons -or $freeTankRifle)) { Remove-Item -LiteralPath (Join-Path $files "mods\$weaponsMod") -ErrorAction SilentlyContinue }
if ($customWeapons -or $freeTankRifle) { $mods += $weaponsMod }
# Elite kits (and the Infiltrator, 'Runner' in the files) in the class choice at deploy: only the kit files.
# The swap mod is built on top of the elite classes mod (it holds the same kit files): it comes right after it and lets
# every elite kit take the weapons of the other elite kits as its second weapon.
if ($Elite -eq 'y') { $mods += 'BF1-Elite-Classes.fbmod'; $mods += 'BF1-Elite-Swap.fbmod' }
# Elite armor: the elite classes take half of the damage they take in the game. Only the material tables of the levels
# are changed (the armor is a damage multiplier between materials, the health stays 100 for every class).
if ($Armor -eq 'y') { $mods += 'BF1-Elite-Armor.fbmod' }
# Elite bots: the AI patch gives some bots an elite kit at spawn. It needs its own resources mod, made on this PC by the
# patch's 'Prepare Elite Resources' tool and copied to files\mods, plus two of ours: the flamethrower gets a real magazine
# (9999 instead of -1, which the bot mod takes for no weapon) and its AI data lets the bots keep firing.
# The elite Tank Hunter rifle needs bipod support to shoot, which the bots never give: the weapon mod drops that need.
if ($EliteBots -eq 'y') {
    if (-not (Test-Path -LiteralPath "$Game\bf1bot.dll") -or -not (Test-Path -LiteralPath (Join-Path $files 'mods\BF1-Bot-Elite-Deploy.fbmod')) -or (Test-Path -LiteralPath "$Game\bf1_no_drm.exe")) { Stop-Install $t.noEliteBots }
    $mods += 'BF1-Bot-Elite-Deploy.fbmod'; $mods += 'BF1-Elite-Bot-AI.fbmod'; $mods += 'BF1-Elite-Bot-Flame-Ammo.fbmod'
}
# Own weapon: a copy of the C96 ("C96 Особый", 20 rounds, 600 rpm) in the Medic's sidearms of every side. It adds two files and
# changes the Medic kits, the two network registries and the weapon menu data, which no other mod of the menu changes.
if ($Custom -eq 'y') { $mods += 'BF1-Custom-C96.fbmod' }
# Seven new weapons: one menu checkbox. Their menu mod comes in two versions: the C96 mod changes the same Medic kits,
# registries and menu data, so with it the C96 version of the menu mod is used. Both are a third party mod, not in the archive.
# The seven guns are not in the game, so their ammo and their weapons.txt lines change a copy of the mod (Set), built below.
$sevenSetMod = 'BF1-SevenWeapons-Set.fbmod'
$sevenSet = $false
$sevenPorts = @()
if ($Seven -eq 'y') {
    $sevenMenu = if ($Custom -eq 'y') { 'BF1-SevenWeapons-Menu-C96.fbmod' } else { 'BF1-SevenWeapons-Menu.fbmod' }
    foreach ($m in @('BF1-SevenWeapons-New.fbmod', $sevenMenu, 'BF1-SevenWeapons-New.anim')) {
        if (-not (Test-Path -LiteralPath (Join-Path $files "mods\$m"))) { Stop-Install "$($t.missing) mods\$m" }
    }
    if (Test-Path -LiteralPath $weaponsFile) {
        $sevenPorts = @(Get-Content -LiteralPath $weaponsFile -Encoding UTF8 | Where-Object { $_ -match '^W\t(gameplay/weapons/ports/|gameplay/weapons/smg/mp28_bfv/)' })
    }
    $sevenSet = ($Ammo -eq 'y') -or ($sevenPorts.Count -gt 0)
    $mods += $(if ($sevenSet) { $sevenSetMod } else { 'BF1-SevenWeapons-New.fbmod' }); $mods += $sevenMenu
}
# Without Set the old copy is removed (the mod is then New itself).
if (-not $sevenSet) { Remove-Item -LiteralPath (Join-Path $files "mods\$sevenSetMod"), (Join-Path $files 'mods\BF1-SevenWeapons-Set.anim') -ErrorAction SilentlyContinue }

# 8 seconds instead of 33 between the last point and the results screen.
if ($Quick -eq 'y') { $mods += 'BF1-Next-Match.fbmod' }
# Mods under trial (comma separated), from files\mods (the menu does not use this; tools\scripts\test-trial.ps1 does).
foreach ($trial in @($Extra -split ',' | Where-Object { $_ })) {
    if ($mods -contains $trial) { continue }
    if (-not (Test-Path -LiteralPath (Join-Path $files "mods\$trial"))) { Stop-Install "$($t.missing) mods\$trial" }
    $mods += $trial
}
# Vehicle settings of the menu (vehicles.txt) become one mod built below with Vehicles.exe, after the weapon mod.
$vehiclesFile = Join-Path $files 'vehicles.txt'
$vehiclesMod = 'BF1-Bots-Extra-Vehicles.fbmod'
$customVehicles = (Test-Path -LiteralPath $vehiclesFile) -and
    @(Get-Content -LiteralPath $vehiclesFile -Encoding UTF8 | Where-Object { $_ -match '^[VGEP]\t' }).Count -gt 0
# The old vehicle mod is removed when it is not needed; otherwise it is built again below.
if (-not $customVehicles) { Remove-Item -LiteralPath (Join-Path $files "mods\$vehiclesMod") -ErrorAction SilentlyContinue }
if ($customVehicles) { $mods += $vehiclesMod }
# The Juggernaut is built below on top of the mods before it (it shares files with the elite bots and C96), so it comes after them.
$juggernautMod = 'BF1-Juggernaut.fbmod'
if ($Juggernaut -eq 'y' -and $mods -notcontains $juggernautMod) { $mods += $juggernautMod }
# Sinai level files hold the final level, so this mod must stay last.
if ($Sinai -ne '0') { $mods += "BF1-Sinai-$Sinai" + $(if ($Kits -eq 'y') { '-K' } else { '' }) + '.fbmod' }
$profileDir = "$Game\ModData\$pack"
$settingsFile = Join-Path $files 'settings.json'
$addedCryptBase = $false
$cryptHash = ''
if (Test-Path -LiteralPath $settingsFile) {
    $old = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $addedCryptBase = [bool]$old.addedCryptBase
    $cryptHash = [string]$old.cryptHash
}
if (-not $DryRun -and $mods.Count -eq 0) { Remove-Profile $profileDir; Remove-Item -LiteralPath (Join-Path $files "work\Profile-$pack.key") -ErrorAction SilentlyContinue }

if ($mods.Count -gt 0) {
    # SHA-256 of the 11 files of files\frosty (the copies of Frosty Mod Manager 1.0.6.3 that the mod is built with).
    $frostySums = [ordered]@{
        'FrostyControls.dll' = '289D7DAEF10E616D1AB977BDDC13440EB7126F90693B2B54C6237697E6E6F34E'
        'FrostyCore.dll' = 'FFAF354582C6CCC3C8CFD6190F63E9916518E08479BDFDF583DF8A2EC1E877F8'
        'FrostyHash.dll' = '0366DF964FD3C8571E4242A1F10478DD694C31388B24B80A6A8E2190E31C4B88'
        'FrostyModSupport.dll' = '81C350FD7FC35919457F27818CC73D9C410F214C77EF64E1DDB83149EDBDF672'
        'FrostySdk.dll' = '66B9C3D3D51E6133BCD69706AB4C2EB89756C3B4C97A175FDFCA9B26066C3008'
        'Plugins\FsLocalizationPlugin.dll' = '34CF5CEB70FA5CF6EC3FB28CFA3C0025E1934822F9EB9906CDE430DB513D9E83'
        'Profiles\BF1SDK.dll' = 'E14254DD1A8E39ABA9C4AE1022FD5A5EC817370DAF57249DAAC5BB818F025F1A'
        'ThirdParty\CryptBase.dll' = '3E87682118E593F334BA665826E2A6AB85BA460F2E1FE95B173A7199863AD454'
        'ThirdParty\liblz4.so.1.8.0.dll' = '22602628F070E9AB791CB555454C058D7798E89944F107E155E5972C441654A3'
        'ThirdParty\Newtonsoft.Json.dll' = '7F912B28A07C226E0BE3ACFB2F57F050538ABA0100FA1F0BF2C39F1A1F1DA814'
        'ThirdParty\zlibwapi.dll' = '8FE8A32BF055ED27A4615324C0058428D6E32565255F569DBA771D2525DB5448'
    }
    foreach ($name in $frostySums.Keys) {
        if ((Get-Sum "$Frosty\$name") -ne $frostySums[$name]) { Stop-Install "$($t.badFrosty) files\frosty\$name" }
    }
    # Windows marks files unpacked from a downloaded archive; .NET does not load such libraries. The files were just checked.
    foreach ($name in $frostySums.Keys) { Unblock-File -LiteralPath "$Frosty\$name" }
    # Inputs shared by the weapon and Juggernaut builds: the game and Frosty files they are built from.
    $common = @("game $Game", "layout $(Get-Sum "$Game\Patch\layout.toc")", "frosty $(Get-Sum "$Frosty\FrostySdk.dll")")

    $crypt = "$Game\CryptBase.dll"
    $frostyCrypt = "$Frosty\ThirdParty\CryptBase.dll"
    if ((Test-Path -LiteralPath $crypt) -and ((Get-FileHash -LiteralPath $crypt).Hash -ne (Get-FileHash -LiteralPath $frostyCrypt).Hash)) {
        Stop-Install $t.otherCrypt
    }

    $work = Join-Path $files 'work'
    New-Item -ItemType Directory -Force "$work\Profiles", "$work\ThirdParty", "$work\Caches", "$work\Plugins" | Out-Null
    Copy-Item -LiteralPath "$Frosty\Profiles\BF1SDK.dll" "$work\Profiles\" -Force
    Copy-Item -Path "$Frosty\ThirdParty\*" "$work\ThirdParty\" -Recurse -Force

    $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("$Frosty\FrostyCore.dll", "$Frosty\FrostySdk.dll", "$Frosty\FrostyModSupport.dll", "$Frosty\FrostyControls.dll",
        "$fw\System.Core.dll", "$fw\Microsoft.CSharp.dll", "$fw\WPF\WindowsBase.dll", "$fw\WPF\PresentationCore.dll",
        "$fw\WPF\PresentationFramework.dll", "$fw\System.Xaml.dll") | ForEach-Object { "/reference:$_" }
    # Recompile on a source, compiler or output change. The Frosty references
    # have already been verified against the fixed manifest above.
    function Build-EditorTool($name) {
        $exe = "$work\$name.exe"
        $key = "$exe.key"
        $sources = @("$files\$name.cs")
        $references = @()
        if ($name -ne 'FastProfile') {
            $sources += "$files\EditCache.cs"
            $references = $refs
        }
        $stamp = @('x64-v1', (Get-Sum "$fw\csc.exe")) + @($sources | ForEach-Object { Get-Sum $_ })
        if ((Test-Path -LiteralPath $key) -and (Get-Ready ([IO.File]::ReadAllText($key)) $exe $stamp) -eq 'ready') { return $true }
        & "$fw\csc.exe" /nologo /target:exe /platform:x64 "/out:$exe" @references @sources | Out-Host
        if ($LASTEXITCODE -ne 0) { return $false }
        Save-Ready $key $exe $stamp
        return $true
    }

    # The previous mod is already needed for FastProfile. Keep its original
    # key too, so reverting an edit can swap the two verified builds.
    function Restore-Edit($mod, $key, $old, [string[]]$wanted) {
        if ($DryRun -or !$old -or !(Test-Path -LiteralPath $mod)) { return $false }
        $prev = Join-Path $work ([IO.Path]::GetFileName($mod) + '.previous')
        if (Test-Path -LiteralPath "$prev.key") {
            $saved = [IO.File]::ReadAllText("$prev.key")
            if ((Get-Ready $saved $prev $wanted) -eq 'ready') {
                $tmp = "$prev.$([guid]::NewGuid()).tmp"
                try {
                    [IO.File]::Copy($prev, $tmp)
                    [IO.File]::Replace($tmp, $mod, $prev)
                } finally { if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) } }
                [IO.File]::WriteAllText("$prev.key", $old)
                [IO.File]::WriteAllText($key, $saved)
                return $true
            }
        }
        [IO.File]::WriteAllText("$prev.key", $old)
        return $false
    }

    # Compare the old key with current inputs. Only one menu-generated mod
    # may differ. Its original bytes must still match the recorded checksum.
    function Get-ChangedEdit($keyText, $target, [string[]]$current, $kind) {
        if ($DryRun -or -not $keyText) { return }
        $previous = @($keyText -split "\x0D?\x0A" | Where-Object { $_ } | Select-Object -Skip 1)
        if ($previous.Count -ne $current.Count) { return }
        $diff = @(for ($i = 0; $i -lt $previous.Count; $i++) {
            if ($previous[$i] -cne $current[$i]) { $i }
        })
        if ($diff.Count -ne 1) { return }
        $index = $diff[0]
        if ($previous[$index] -cnotmatch "^$kind (BF1-Bots-Extra-(Weapons|Vehicles)\.fbmod) ([A-F0-9]{64})$") { return }
        $name = $Matches[1]
        $oldSum = $Matches[3]
        if (-not $current[$index].StartsWith("$kind $name ")) { return }
        if ((Get-Sum "$work\$name.previous") -cne $oldSum) { return }
        if ((Get-Ready $keyText $target $previous) -ne 'ready') { return }
        if (-not $script:fastCompiled) {
            if (!(Build-EditorTool 'FastProfile')) { return }
            $script:fastCompiled = $true
        }
        return $name
    }
    $script:fastCompiled = $false

    $editSource = Join-Path $files 'EditCache.cs'
    # Exclude only the settings file. The cache tracks individual lines and their ordered effects.
    function Get-EditStamp([string[]]$inputs) {
        return (($inputs | Where-Object { $_ -notlike 'settings *' }) -join '|')
    }
    if ($customWeapons -or $freeTankRifle) {
        $weaponsKey = Join-Path $work 'Weapons.key'
        $weaponsModPath = Join-Path $files "mods\$weaponsMod"
        # Inputs of the weapon mod: if none of them changed since the last build, the ready mod is kept.
        $weaponsInputs = @($common) + @("source $(Get-Sum (Join-Path $files 'Weapons.cs'))", "cache $(Get-Sum $editSource)", "settings $(Get-Sum $weaponsFile)")
        if ($weaponsBase) { $weaponsBaseSum = Get-Sum (Join-Path $files "mods\$weaponsBase"); $weaponsInputs += "base $weaponsBase $weaponsBaseSum" }
        $weaponsInputs += "rifle $freeTankRifle"
        $weaponsOld = if (Test-Path -LiteralPath $weaponsKey) { [IO.File]::ReadAllText($weaponsKey) } else { '' }
        if ((Get-Ready $weaponsOld $weaponsModPath $weaponsInputs) -or
            (Restore-Edit $weaponsModPath $weaponsKey $weaponsOld $weaponsInputs)) {
            Write-Host ""
            Write-Mark step "$($t.reused) $weaponsMod" White
        } else {
            if (!(Build-EditorTool 'Weapons')) { Stop-Install $t.noBuild }
            Write-Host ""
            Write-Mark step $t.weapons Cyan
            if (-not $DryRun -and (Test-Path -LiteralPath $weaponsModPath)) {
                Copy-Item -LiteralPath $weaponsModPath -Destination "$work\$weaponsMod.previous" -Force
            }
            Remove-Item -LiteralPath $weaponsKey, $weaponsModPath -ErrorAction SilentlyContinue
            # The base mod is added only if there is one (an empty string argument would be lost in PowerShell 5.1).
            $weaponArgs = @($Frosty, $Game, $weaponsFile, $weaponsModPath)
            if ($weaponsBase) { $weaponArgs += (Join-Path $files "mods\$weaponsBase") }
            if ($freeTankRifle) { $weaponArgs += '--free-tank-rifle' }
            Push-Location $work
            & "$work\Weapons.exe" @weaponArgs --cache (Get-EditStamp $weaponsInputs) | Tee-Object -Variable weaponsSaid
            $code = $LASTEXITCODE
            Pop-Location
            if ($code -ne 0) { Stop-Install $t.weaponsFailed }
            # A line starting with 'skipped' or 'error' means the build is incomplete: no key, so the next install builds again.
            if (@($weaponsSaid | Where-Object { "$_" -match '^(skipped|error)' }).Count -eq 0) { Save-Ready $weaponsKey $weaponsModPath $weaponsInputs }
        }
        # Nothing differed from the game: no weapon mod.
        if (-not (Test-Path -LiteralPath $weaponsModPath)) { $mods = @($mods | Where-Object { $_ -ne $weaponsMod }) }
    }

    $verifiedSeven = $null
    # Set: New with the chosen settings of the seven guns (Weapons.exe --ported, --unlimited with unlimited ammo).
    if ($sevenSet) {
        $sevenKey = Join-Path $work 'SevenWeapons.key'
        $sevenModPath = Join-Path $files "mods\$sevenSetMod"
        $sevenNew = Join-Path $files 'mods\BF1-SevenWeapons-New.fbmod'
        $sevenUnlimited = if ($Ammo -eq 'y') { 'y' } else { 'n' }
        # Inputs of Set: if none of them changed since the last build, the ready mod is kept.
        $sevenInputs = @($common) + @("source $(Get-Sum (Join-Path $files 'Weapons.cs'))", "cache $(Get-Sum $editSource)", "new $(Get-Sum $sevenNew)", "unlimited $sevenUnlimited")
        $sevenInputs += @($sevenPorts | ForEach-Object { "line $_" })
        $sevenOld = if (Test-Path -LiteralPath $sevenKey) { [IO.File]::ReadAllText($sevenKey) } else { '' }
        $sevenReady = Get-Ready $sevenOld $sevenModPath $sevenInputs
        if ($sevenReady) {
            if ($sevenReady -eq 'ready') {
                $info = [IO.FileInfo]::new($sevenModPath)
                $verifiedSeven = @{ Sum = ($sevenOld -split "\r?\n")[0]; Time = $info.LastWriteTimeUtc; Length = $info.Length }
            }
            Write-Information "`n$($t.reused) $sevenSetMod" -InformationAction Continue
        } else {
            if (!(Build-EditorTool 'Weapons')) { Stop-Install $t.noBuild }
            Write-Information "`n$($t.weapons)" -InformationAction Continue
            Remove-Item -LiteralPath $sevenKey, $sevenModPath -ErrorAction SilentlyContinue
            $sevenArgs = @($Frosty, $Game, $weaponsFile, $sevenModPath, '--ported', $sevenNew)
            if ($sevenUnlimited -eq 'y') { $sevenArgs += '--unlimited' }
            Push-Location $work
            & "$work\Weapons.exe" @sevenArgs | Tee-Object -Variable sevenSaid
            $code = $LASTEXITCODE
            Pop-Location
            if ($code -ne 0) { Stop-Install $t.weaponsFailed }
            # A line starting with 'skipped' or 'error' means the build is incomplete: no key, so the next install builds again.
            if (@($sevenSaid | Where-Object { "$_" -match '^(skipped|error)' }).Count -eq 0) { Save-Ready $sevenKey $sevenModPath $sevenInputs }
        }
        if (Test-Path -LiteralPath $sevenModPath) {
            # Set takes the animations of New; the copy is made again only when the two differ.
            $sevenAnim = [IO.Path]::ChangeExtension($sevenModPath, '.anim')
            $newAnim = [IO.Path]::ChangeExtension($sevenNew, '.anim')
            if (-not (Test-Path -LiteralPath $sevenAnim) -or (Get-Sum $sevenAnim) -ne (Get-Sum $newAnim)) { Copy-Item -LiteralPath $newAnim -Destination $sevenAnim -Force }
        } else {
            # Nothing of those guns differed from the game: the mod is New itself.
            Remove-Item -LiteralPath (Join-Path $files 'mods\BF1-SevenWeapons-Set.anim') -ErrorAction SilentlyContinue
            $mods = @($mods | ForEach-Object { if ($_ -eq $sevenSetMod) { 'BF1-SevenWeapons-New.fbmod' } else { $_ } })
        }
    }

    if ($customVehicles) {
        $vehiclesKey = Join-Path $work 'Vehicles.key'
        $vehiclesModPath = Join-Path $files "mods\$vehiclesMod"
        # Inputs of the vehicle mod: if none of them changed since the last build, the ready mod is kept.
        $vehiclesInputs = @($common) + @("source $(Get-Sum (Join-Path $files 'Vehicles.cs'))", "cache $(Get-Sum $editSource)", "settings $(Get-Sum $vehiclesFile)")
        $vehiclesOld = if (Test-Path -LiteralPath $vehiclesKey) { [IO.File]::ReadAllText($vehiclesKey) } else { '' }
        if ((Get-Ready $vehiclesOld $vehiclesModPath $vehiclesInputs) -or
            (Restore-Edit $vehiclesModPath $vehiclesKey $vehiclesOld $vehiclesInputs)) {
            Write-Information "`n$($t.reused) $vehiclesMod" -InformationAction Continue
        } else {
            if (!(Build-EditorTool 'Vehicles')) { Stop-Install $t.noBuild }
            Write-Host ""
            Write-Mark step $t.vehiclesBuild Cyan
            if (-not $DryRun -and (Test-Path -LiteralPath $vehiclesModPath)) {
                Copy-Item -LiteralPath $vehiclesModPath -Destination "$work\$vehiclesMod.previous" -Force
            }
            Remove-Item -LiteralPath $vehiclesKey, $vehiclesModPath -ErrorAction SilentlyContinue
            Push-Location $work
            & "$work\Vehicles.exe" $Frosty $Game $vehiclesFile $vehiclesModPath --cache (Get-EditStamp $vehiclesInputs) | Tee-Object -Variable vehiclesSaid
            $code = $LASTEXITCODE
            Pop-Location
            if ($code -ne 0) { Stop-Install $t.vehiclesBuildFailed }
            # A line starting with 'skipped' or 'error' means the build is incomplete: no key, so the next install builds again.
            if (@($vehiclesSaid | Where-Object { "$_" -match '^(skipped|error)' }).Count -eq 0) { Save-Ready $vehiclesKey $vehiclesModPath $vehiclesInputs }
        }
        # Nothing differed from the game: no vehicle mod.
        if (-not (Test-Path -LiteralPath $vehiclesModPath)) { $mods = @($mods | Where-Object { $_ -ne $vehiclesMod }) }
    }

    if ($Juggernaut -eq 'y') {
        $juggernautKey = Join-Path $work 'Juggernaut.key'
        $juggernautModPath = Join-Path $files "mods\$juggernautMod"
        # Inputs: the common ones, the source and every base mod listed before the Juggernaut, in the same order.
        $juggernautInputs = @($common) + @("source $(Get-Sum (Join-Path $files 'Juggernaut.cs'))")
        # Base mods: the ones listed before the Juggernaut, in the same order.
        $juggernautArgs = @($Frosty, $Game, $juggernautModPath)
        foreach ($m in $mods) {
            if ($m -eq $juggernautMod) { break }
            $juggernautArgs += (Join-Path $files "mods\$m")
            $juggernautBaseSum = Get-ModSum $m
            $juggernautInputs += "base $m $juggernautBaseSum"
        }
        $juggernautOld = if (Test-Path -LiteralPath $juggernautKey) { [IO.File]::ReadAllText($juggernautKey) } else { '' }
        $jugReady = Get-Ready $juggernautOld $juggernautModPath $juggernautInputs
        if (-not $jugReady) {
            $edit = Get-ChangedEdit $juggernautOld $juggernautModPath $juggernautInputs 'base'
            if ($edit) {
                & "$work\FastProfile.exe" "$work\$edit.previous" "$files\mods\$edit" --independent $juggernautModPath
                if ($LASTEXITCODE -eq 0) {
                    Save-Ready $juggernautKey $juggernautModPath $juggernautInputs
                    $jugReady = 'ready'
                }
            }
        }
        if ($jugReady) {
            Write-Host ""
            Write-Mark step "$($t.reused) $juggernautMod" White
        } else {
            & "$fw\csc.exe" /nologo /target:exe /platform:x64 "/out:$work\Juggernaut.exe" $refs (Join-Path $files 'Juggernaut.cs')
            if ($LASTEXITCODE -ne 0) { Stop-Install $t.noBuild }
            Write-Host ""
            Write-Mark step $t.juggernaut Cyan
            Remove-Item -LiteralPath $juggernautKey, $juggernautModPath -ErrorAction SilentlyContinue
            Push-Location $work
            & "$work\Juggernaut.exe" @juggernautArgs | Tee-Object -Variable juggernautSaid
            $code = $LASTEXITCODE
            Pop-Location
            if ($code -ne 0) { Stop-Install $t.juggernautFailed }
            # Same rule as the weapon mod: an incomplete build is not saved.
            if (@($juggernautSaid | Where-Object { "$_" -match '^(skipped|error)' }).Count -eq 0) { Save-Ready $juggernautKey $juggernautModPath $juggernautInputs }
        }
    }

    $profileKey = Join-Path $work "Profile-$pack.key"
    $profileInputs = Get-ProfileInput $Game $Frosty $files $pack $mods
    $profileOld = if (Test-Path -LiteralPath $profileKey) { [IO.File]::ReadAllText($profileKey) } else { '' }
    # The profile is kept only if its links are on the disk and its key matches the mods and the game now.
    $keep = (Test-Path -LiteralPath "$profileDir\Data") -and ((Get-Ready $profileOld "$profileDir\Patch\layout.toc" $profileInputs) -eq 'ready')
    # Only one changed menu mod is eligible. Require the previous build to
    # match the installed profile, including every other input and mod order.
    $partial = $false
    if (-not $DryRun -and -not $keep -and $profileOld -and (Test-Path -LiteralPath "$profileDir\Data")) {
        $edit = Get-ChangedEdit $profileOld "$profileDir\Patch\layout.toc" $profileInputs 'mod'
        if ($edit) {
            Write-Mark step $t.working Cyan
            & "$work\FastProfile.exe" "$work\$edit.previous" "$files\mods\$edit" $profileDir $profileKey
            $partial = $LASTEXITCODE -eq 0
            if ($LASTEXITCODE -gt 1 -or (-not $partial -and -not (Test-Path -LiteralPath $profileKey))) { Stop-Install $t.failed }
        }
    }
    if ($keep) {
        Write-Host ""
        Write-Mark step $t.profileReused Cyan
    } elseif (-not $partial) {
        & "$fw\csc.exe" /nologo /target:exe /platform:x64 "/out:$work\Apply.exe" $refs (Join-Path $files 'Apply.cs')
        if ($LASTEXITCODE -ne 0) { Stop-Install $t.noBuild }
        # The .anim files of the mods (weapon animations for the maps). Checked against the game before the old profile is removed.
        $anims = @($mods | ForEach-Object { [IO.Path]::ChangeExtension((Join-Path $files "mods\$_"), '.anim') } | Where-Object { Test-Path -LiteralPath $_ })
        if ($anims.Count -gt 0) {
            & "$fw\csc.exe" /nologo /target:exe /platform:x64 "/out:$work\AntMaps.exe" $refs "/reference:$fw\System.IO.Compression.dll" (Join-Path $files 'AntMaps.cs')
            if ($LASTEXITCODE -ne 0) { Stop-Install $t.noBuild }
            Push-Location $work
            foreach ($anim in $anims) {
                & "$work\AntMaps.exe" $Frosty $Game '@ready' $anim
                $code = $LASTEXITCODE
                if ($code -ne 0) { Pop-Location; Stop-Install $t.animFailed }
            }
            Pop-Location
        }
        if (-not $DryRun) { Remove-Item -LiteralPath $profileKey -ErrorAction SilentlyContinue; Remove-Profile $profileDir }
        Write-Host ""
        Write-Mark step $t.working Cyan
        $extra = @(); if ($DryRun) { $extra = @('--check') }
        Push-Location $work
        & "$work\Apply.exe" $Frosty $Game (Join-Path $files 'mods') $pack $mods $extra
        $code = $LASTEXITCODE
        Pop-Location
        if ($code -eq 3) { Stop-Install ($t.noLinks + "`n" + ($t.linksHelp -join "`n")) }
        if ($code -ne 0) { Stop-Install $t.failed }
        if (-not $DryRun -and $anims.Count -gt 0) {
            Write-Mark step $t.anim Cyan
            Push-Location $work
            foreach ($anim in $anims) {
                & "$work\AntMaps.exe" $Frosty $Game '@apply' $profileDir $anim
                $code = $LASTEXITCODE
                # A half-made profile is not kept: the test would start it.
                if ($code -ne 0) { Pop-Location; Remove-Profile $profileDir; Stop-Install $t.animFailed }
            }
            Pop-Location
        }
    }

    if (-not $DryRun) {
        if (-not (Test-Path -LiteralPath "$profileDir\Patch\layout.toc")) { Stop-Install $t.partial }
        # A profile with weapon animations is compressed (also one that was kept). Failing to compress does not stop the install.
        if (-not $partial -and @($mods | Where-Object { Test-Path -LiteralPath ([IO.Path]::ChangeExtension((Join-Path $files "mods\$_"), '.anim')) }).Count -gt 0) {
            Write-Mark step $t.compress Cyan
            if (-not (Compress-Profile $profileDir)) { Write-Mark warn $t.compressFailed Yellow }
        }
        if (-not $keep) { Save-Ready $profileKey "$profileDir\Patch\layout.toc" $profileInputs }
        if (-not (Test-Path -LiteralPath $crypt)) {
            Copy-Item -LiteralPath $frostyCrypt $crypt
            $addedCryptBase = $true
            $cryptHash = (Get-FileHash -LiteralPath $crypt).Hash
        }
    }
}

$arguments = ''
if ($mods.Count -gt 0) { $arguments += " -dataPath `"ModData/$pack`"" }
$arguments += $respawnArgs
# Always: most of the freezes we saw were at the round restart that follows the warm-up.
$arguments += ' -Game.DisablePreRound true -GameSettings.DisablePreRound true'
if ($Score -match '^\d{1,2}(\.\d{1,2})?$' -and $Score -ne '1') { $arguments += " -SyncedBFSettings.TicketCountScale $(if ($Score -match '\.') { $Score } else { "$Score.0" })" }
if ($Weather -ne '-1') { $arguments += " -SyncedBFSettings.WeatherSequencerState $Weather" }
$lines = @('@echo off', 'chcp 65001 >nul', "set `"GAME=$Game`"", 'set "EXE=BF1OFFLINE.exe"', 'if exist "%GAME%\bf1_no_drm.exe" set "EXE=bf1_no_drm.exe"', 'if not exist "%GAME%\%EXE%" goto missing')
if ($mods.Count -gt 0) { $lines += "if not exist `"%GAME%\ModData\$pack\Patch\layout.toc`" goto missing" }
$lines += "start `"`" /D `"%GAME%`" `"%GAME%\%EXE%`"$arguments", "if `"%EXE%`"==`"BF1OFFLINE.exe`" start `"`" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$files\watchdog.ps1`" -Reports `"%GAME%\reports`"", 'exit /b 0', ':missing',
    'echo Not installed. Run 1-install.bat first.', 'echo No instalado. Ejecuta primero 1-install.bat.', 'pause', 'exit /b 1'
$play = Join-Path $root '2-play.bat'
if ($DryRun) { $play = Join-Path $files 'work\2-play.bat'; New-Item -ItemType Directory -Force (Split-Path $play) | Out-Null }
# 2-play.bat belongs to the main settings; a saved server is started from the menu.
if ($Pack -eq 'BF1_Extra') { [IO.File]::WriteAllLines($play, [string[]]$lines, (New-Object Text.UTF8Encoding($false))) }

if (-not $DryRun) {
    @{ game = $Game; lang = $Lang; addedCryptBase = $addedCryptBase; cryptHash = $cryptHash } | ConvertTo-Json | Set-Content -LiteralPath $settingsFile -Encoding UTF8
}
Write-Host ""
Write-Mark done $t.done Green
Wait-Close
exit 0
