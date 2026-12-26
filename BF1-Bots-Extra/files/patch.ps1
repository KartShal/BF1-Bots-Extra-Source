param([string]$Lang = 'en', [string]$Game, [string]$Log)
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
# Puts the AI patch of files\aipatch (0.8.1 with the Juggernaut for bots) into the game with the patch's own installer.
# That installer checks its files and the bot mod, keeps the files it replaces and never starts the game.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$package = Join-Path $PSScriptRoot 'aipatch'

function Say($russian, $english, $spanish) { if ($Lang -eq 'ru') { $russian } elseif ($Lang -eq 'es') { $spanish } else { $english } }
function Write-Mark($kind, $text) {
    if ($env:BF1X_LOGGED) { Write-Output "@$kind $text" } else { Write-Output $text }
}
function Get-Sum($path) { if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { '' } }

$Game = $Game.Trim('"').TrimEnd('\')
if (-not $Game -or -not (Test-Path -LiteralPath "$Game\bf1_no_drm.exe")) {
    Write-Mark error (Say 'в папке игры нет бот-мода v0.4 или новее (bf1_no_drm.exe): сначала поставьте его' 'the game folder has no bot mod v0.4 or newer (bf1_no_drm.exe): install it first' 'la carpeta del juego no tiene el mod de bots v0.4 o posterior (bf1_no_drm.exe): instálalo primero')
    exit 1
}
if (Get-Process -Name bf1, BF1OFFLINE, bf1_no_drm -ErrorAction SilentlyContinue) {
    Write-Mark error (Say 'сначала закройте игру' 'close the game first' 'cierra primero el juego')
    exit 1
}
Write-Mark step (Say 'Ставлю ИИ-патч…' 'Installing the AI patch…' 'Instalando el parche de IA…')

# The installer's own lines are Chinese: they go to the details of the progress window. Its errors must not stop this script.
$said = New-Object Collections.Generic.List[string]
$ErrorActionPreference = 'Continue'
& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$package\scripts\install.ps1" -GameDir $Game -NonInteractive 2>&1 | ForEach-Object { $said.Add([string]$_); Write-Output ([string]$_) }
$code = $LASTEXITCODE
$ErrorActionPreference = 'Stop'

$own = Get-Sum "$package\files\dinput8.dll"
if ($code -eq 0 -and $own -and (Get-Sum "$Game\BF1BOT_Alpha_Solo\dinput8.dll") -eq $own) {
    Write-Mark done (Say 'ИИ-патч стоит. Настройки: кнопка «Настройки ИИ-патча» вверху.' 'The AI patch is installed. Settings: the button «AI patch settings» at the top.' 'El parche de IA está instalado. Ajustes: el botón «Ajustes del parche IA» arriba.')
    exit 0
}
$text = $said -join "`n"
$reason = if (-not $own -or $text -match 'manifest|安装包校验未通过') {
    Say 'в папке мода не хватает файлов ИИ-патча или они изменены. Распакуйте архив BF1-Bots-Extra целиком в новую папку.' 'files of the AI patch are missing from the add-on folder or were changed. Unpack the whole BF1-Bots-Extra archive into a new folder.' 'faltan archivos del parche de IA en la carpeta del complemento o fueron modificados. Descomprime todo el archivo BF1-Bots-Extra en una carpeta nueva.'
} elseif ($text -match 'dinput8\.dll|没有完整的|请从') {
    Say 'патч не узнал файлы бот-мода в папке игры. Поставьте заново файлы бот-мода (v0.4, v0.5 или v0.5.1) и повторите.' 'the patch does not know the bot mod files in the game folder. Install the files of the bot mod (v0.4, v0.5 or v0.5.1) again and retry.' 'el parche no reconoce los archivos del mod de bots en la carpeta del juego. Instala de nuevo los archivos del mod de bots (v0.4, v0.5 o v0.5.1) y reinténtalo.'
} else {
    Say 'установщик патча остановился, причина в строках ниже.' 'the installer of the patch stopped, the reason is in the lines below.' 'el instalador del parche se detuvo, el motivo está en las líneas de abajo.'
}
Write-Mark error ((Say 'ИИ-патч не поставился: ' 'The AI patch was not installed: ' 'El parche de IA no se instaló: ') + $reason)
$said | Where-Object { $_.Trim() } | Select-Object -Last 4 | ForEach-Object { Write-Output $_ }
exit 1
