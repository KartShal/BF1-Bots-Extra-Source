# Watchdog for the bot mod: closes the game when it freezes on the way to the main menu.
# It only reads the bot mod's log (runtime_<pid>.log) and never touches game memory.
# Started hidden by the menu and by 2-play.bat together with the game.

param(
    [Parameter(Mandatory)][string]$Reports,      # the game's reports folder
    [int]$Seconds = 60,                          # seconds of silence in the log after "exit to menu" that count as a freeze
    [int]$Poll = 2,                              # how often to check, seconds
    [int]$WaitLog = 300,                         # how long to wait for the log to appear, seconds
    [string[]]$Names = @('BF1OFFLINE', 'bf1'),   # process names that may be closed
    [string]$LogFile = ''                        # default: work\watchdog.log next to this script
)

# Windows PowerShell 5.1 leaves $PSScriptRoot empty inside param() defaults, so resolve it here.
if (-not $LogFile) { $LogFile = Join-Path $PSScriptRoot 'work\watchdog.log' }

try {
    $started = Get-Date

    # Writes a line to the watchdog log and to the output (local time).
    function Note([string]$text) {
        $dir = Split-Path -Parent $LogFile
        if (-not (Test-Path -LiteralPath $dir)) {
            New-Item -ItemType Directory -Force -Path $dir | Out-Null
        }
        $line = "{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $text
        Add-Content -LiteralPath $LogFile -Value $line -Encoding UTF8
        Write-Output $line
    }

    # 1) Wait for the bot mod's log of this game session.
    $waitStart = Get-Date
    $logFileInfo = $null
    while ($true) {
        if (Test-Path -LiteralPath $Reports) {
            $found = Get-ChildItem -LiteralPath $Reports -Filter 'runtime_*.log' -File -ErrorAction SilentlyContinue |
                Where-Object { $_.CreationTime -ge $started.AddSeconds(-10) } |
                Sort-Object CreationTime -Descending |
                Select-Object -First 1
            if ($found) { $logFileInfo = $found; break }
        }
        if (((Get-Date) - $waitStart).TotalSeconds -ge $WaitLog) {
            Note 'no log'
            exit 0
        }
        Start-Sleep -Seconds $Poll
    }

    # 2) The game process id comes from the log name.
    if ($logFileInfo.Name -notmatch 'runtime_(\d+)\.log') {
        Note "no pid in log name: $($logFileInfo.Name)"
        exit 0
    }
    $gamePid = [int]$Matches[1]
    $logPath = $logFileInfo.FullName

    $game = Get-Process -Id $gamePid -ErrorAction SilentlyContinue
    if (-not $game) {
        Note "game closed pid=$gamePid"
        exit 0
    }
    if (-not ($Names -icontains $game.ProcessName)) {
        Note "not a game process: $($game.ProcessName)"
        exit 0
    }

    # 3) Watch the log for silence after "exit to menu".
    $pos = 0
    $tail = ''
    $armed = $false
    $lastGrowth = Get-Date
    while ($true) {
        Start-Sleep -Seconds $Poll

        $game.Refresh()
        if ($game.HasExited) {
            Note "game closed pid=$gamePid"
            exit 0
        }

        # Read only the new bytes of the log.
        $chunk = ''
        try {
            $fs = [IO.File]::Open($logPath, 'Open', 'Read', 'ReadWrite, Delete')
            try {
                $null = $fs.Seek($pos, 'Begin')
                $reader = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
                $chunk = $reader.ReadToEnd()
                $pos = $fs.Position
            }
            finally {
                $fs.Close()
            }
        }
        catch {
            # The file could not be opened this time; skip this step.
            $chunk = ''
        }

        if ($chunk.Length -gt 0) {
            $lastGrowth = Get-Date
            $text = $tail + $chunk
            if ($text.Length -gt 200) {
                $tail = $text.Substring($text.Length - 200)
            } else {
                $tail = $text
            }

            $leaveAt = $text.LastIndexOf('frontend_local_leave_queued')
            $loadAt = $text.LastIndexOf('frontend_local_load_queued')
            if ($leaveAt -ge 0 -and ($loadAt -lt 0 -or $leaveAt -gt $loadAt)) {
                $armed = $true
            } elseif ($loadAt -ge 0 -and ($leaveAt -lt 0 -or $loadAt -gt $leaveAt)) {
                $armed = $false
            }
        }

        if ($armed -and ((Get-Date) - $lastGrowth).TotalSeconds -ge $Seconds -and -not $game.HasExited) {
            Note "frozen at exit to menu: no log for $Seconds s, closing pid=$gamePid"
            Stop-Process -Id $gamePid -Force
            Note 'closed'
            exit 0
        }
    }
}
catch {
    Note ("error: " + $_.Exception.Message)
    exit 1
}
