# Test for watchdog.ps1 without the game.
# A dummy powershell process stands in for the game, and the bot mod's log is written by hand.
# Case A: freeze after "exit to menu" -> the watchdog closes the dummy.
# Case B: menu alive, then map load -> the watchdog leaves the dummy alone; the test closes it.
# Case C: no log appears -> the watchdog exits on its own.
# Run from the repository root:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test-watchdog.ps1

$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$watchdog = Join-Path $root 'BF1-Bots-Extra\files\watchdog.ps1'
if (-not (Test-Path -LiteralPath $watchdog)) {
    Write-Output "watchdog.ps1 not found: $watchdog"
    Write-Output 'watchdog test FAILED'
    exit 1
}

$base = Join-Path $env:TEMP ('bf1-watchdog-test-' + [guid]::NewGuid())
$started = New-Object System.Collections.ArrayList   # every process this test starts, for cleanup
$allOk = $true

# Starts a dummy process that stands in for the game.
function Start-Dummy {
    $p = Start-Process powershell -ArgumentList '-NoProfile', '-Command', 'Start-Sleep 300' -WindowStyle Hidden -PassThru
    [void]$started.Add($p)
    return $p
}

# Starts the watchdog for a test folder (the folder is both the reports folder and the log folder).
function Start-Watch([string]$dir, [int]$waitLog) {
    $wargs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$watchdog`"",
        '-Reports', "`"$dir`"", '-Seconds', '6', '-Poll', '1', '-WaitLog', "$waitLog",
        '-Names', 'powershell', '-LogFile', "`"$dir\watchdog.log`"")
    $p = Start-Process powershell -ArgumentList $wargs -WindowStyle Hidden -PassThru
    [void]$started.Add($p)
    return $p
}

# Appends one line to the fake bot-mod log.
function Add-FakeLine([string]$path, [string]$text) {
    Add-Content -LiteralPath $path -Value $text -Encoding UTF8
}

function Get-LogLines([string]$logFile) {
    if (Test-Path -LiteralPath $logFile) { return @(Get-Content -LiteralPath $logFile -Encoding UTF8) }
    return @()
}

# Prints the watchdog log of a case (called before the folders are removed).
function Show-Log([string]$name, [string]$logFile) {
    Write-Output "--- $name watchdog.log ---"
    $lines = Get-LogLines $logFile
    if ($lines.Count -eq 0) { Write-Output '(empty or missing)' } else { $lines | ForEach-Object { Write-Output $_ } }
    Write-Output '--- end ---'
}

# Prints "<name> ok", or "<name> FAIL: reasons" followed by the watchdog log.
function Show-Result([string]$name, [string[]]$problems, [string]$logFile) {
    if ($problems.Count -eq 0) {
        Write-Output "$name ok"
    } else {
        Write-Output ("$name FAIL: " + ($problems -join '; '))
        Show-Log $name $logFile
        $script:allOk = $false
    }
}

try {
    New-Item -ItemType Directory -Force -Path $base | Out-Null

    # Case A: freeze after exit to menu. The watchdog must close the dummy.
    $dirA = Join-Path $base 'A'
    New-Item -ItemType Directory -Force -Path $dirA | Out-Null
    $logA = Join-Path $dirA 'watchdog.log'
    $dummyA = Start-Dummy
    $watchA = Start-Watch $dirA 30
    Start-Sleep -Seconds 1
    $rtA = Join-Path $dirA ("runtime_{0}.log" -f $dummyA.Id)
    Add-FakeLine $rtA 'ms=1000 thread=1 server_tick_rate native_frames=60'
    Add-FakeLine $rtA 'ms=2000 thread=1 server_tick_rate native_frames=60'
    Add-FakeLine $rtA 'ms=3000 thread=1 server_tick_rate native_frames=60'
    Add-FakeLine $rtA 'ms=4000 thread=1 frontend_local_leave_queued level=Levels/Frontend/Frontend native_owned_message=1'
    $problemsA = @()
    if (-not $dummyA.WaitForExit(25000)) { $problemsA += 'dummy game process still alive after 25 s' }
    if (-not $watchA.WaitForExit(10000)) { $problemsA += 'watchdog still running 10 s after the game closed' }
    elseif ($watchA.ExitCode -ne 0) { $problemsA += "watchdog exit code $($watchA.ExitCode)" }
    $linesA = Get-LogLines $logA
    if (@($linesA | Where-Object { $_ -match ' closed$' }).Count -eq 0) { $problemsA += 'no "closed" line in watchdog.log' }
    Show-Result 'A' $problemsA $logA

    # Case B: menu stays alive, then a map load starts. The watchdog must not close the dummy.
    $dirB = Join-Path $base 'B'
    New-Item -ItemType Directory -Force -Path $dirB | Out-Null
    $logB = Join-Path $dirB 'watchdog.log'
    $dummyB = Start-Dummy
    $watchB = Start-Watch $dirB 30
    Start-Sleep -Seconds 1
    $rtB = Join-Path $dirB ("runtime_{0}.log" -f $dummyB.Id)
    Add-FakeLine $rtB 'ms=1000 thread=1 server_tick_rate native_frames=60'
    Add-FakeLine $rtB 'ms=2000 thread=1 frontend_local_leave_queued level=Levels/Frontend/Frontend native_owned_message=1'
    for ($i = 1; $i -le 12; $i++) {
        Start-Sleep -Seconds 1
        Add-FakeLine $rtB ("ms={0} thread=1 server_tick_rate native_frames=60" -f (2000 + 1000 * $i))
    }
    Add-FakeLine $rtB 'ms=9000 thread=1 frontend_local_load_queued level=Levels/MP/MP_Desert/MP_Desert'
    Start-Sleep -Seconds 10
    $problemsB = @()
    $dummyB.Refresh()
    if ($dummyB.HasExited) { $problemsB += 'dummy game process exited before the test closed it' }
    Stop-Process -Id $dummyB.Id -Force -ErrorAction SilentlyContinue
    if (-not $watchB.WaitForExit(10000)) { $problemsB += 'watchdog still running 10 s after the game closed' }
    elseif ($watchB.ExitCode -ne 0) { $problemsB += "watchdog exit code $($watchB.ExitCode)" }
    $linesB = Get-LogLines $logB
    if (@($linesB | Where-Object { $_ -match 'game closed pid=' }).Count -eq 0) { $problemsB += 'no "game closed" line in watchdog.log' }
    if (@($linesB | Where-Object { $_ -match 'frozen' }).Count -gt 0) { $problemsB += 'watchdog.log contains "frozen"' }
    Show-Result 'B' $problemsB $logB

    # Case C: the log never appears. The watchdog must give up on its own after -WaitLog seconds.
    $dirC = Join-Path $base 'C'
    New-Item -ItemType Directory -Force -Path $dirC | Out-Null
    $logC = Join-Path $dirC 'watchdog.log'
    $dummyC = Start-Dummy
    $watchC = Start-Watch $dirC 4
    $problemsC = @()
    if (-not $watchC.WaitForExit(15000)) { $problemsC += 'watchdog still running after 15 s' }
    elseif ($watchC.ExitCode -ne 0) { $problemsC += "watchdog exit code $($watchC.ExitCode)" }
    $dummyC.Refresh()
    if ($dummyC.HasExited) { $problemsC += 'dummy game process exited' }
    $linesC = Get-LogLines $logC
    if (@($linesC | Where-Object { $_ -match ' no log$' }).Count -eq 0) { $problemsC += 'no "no log" line in watchdog.log' }
    Show-Result 'C' $problemsC $logC

    # Case D: started the way the menu starts it, without -LogFile. The default log path must work
    # (Windows PowerShell 5.1 leaves $PSScriptRoot empty in param() defaults). A copy of the script
    # runs from a temp folder so the real files\work\watchdog.log stays untouched.
    $dirD = Join-Path $base 'D'
    New-Item -ItemType Directory -Force -Path $dirD | Out-Null
    $copyD = Join-Path $dirD 'watchdog.ps1'
    Copy-Item -LiteralPath $watchdog -Destination $copyD
    $logD = Join-Path $dirD 'work\watchdog.log'
    $watchD = Start-Process powershell -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden',
        '-File', "`"$copyD`"", '-Reports', "`"$dirD`"", '-WaitLog', '3', '-Poll', '1') -WindowStyle Hidden -PassThru
    [void]$started.Add($watchD)
    $problemsD = @()
    if (-not $watchD.WaitForExit(15000)) { $problemsD += 'watchdog still running after 15 s' }
    elseif ($watchD.ExitCode -ne 0) { $problemsD += "watchdog exit code $($watchD.ExitCode)" }
    if (@(Get-LogLines $logD | Where-Object { $_ -match ' no log$' }).Count -eq 0) { $problemsD += 'no "no log" line in the default work\watchdog.log' }
    Show-Result 'D' $problemsD $logD
}
catch {
    Write-Output ("test error: " + $_.Exception.Message)
    $script:allOk = $false
}
finally {
    # Close only the processes this test started, by their Id.
    foreach ($p in $started) {
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction Stop } } catch { }
    }
    Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
}

if ($allOk) {
    Write-Output 'watchdog test ok'
    exit 0
}
Write-Output 'watchdog test FAILED'
exit 1
