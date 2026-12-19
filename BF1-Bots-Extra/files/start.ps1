# Builds the menu from its sources (files\*.cs) when they changed, then starts it.
# START.bat runs this hidden: no console window. A small splash shows while csc works.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$files = $PSScriptRoot
$work = Join-Path $files 'work'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path -LiteralPath $work)) { New-Item -ItemType Directory -Path $work | Out-Null }

# Same order as the sources in the menu build.
$sources = 'Ui.cs', 'Menu.cs', 'Servers.cs', 'Behaviour.cs', 'WeaponsMenu.cs', 'VehiclesCatalog.cs', 'VehiclesMenu.cs', 'AiPatch.cs', 'AiPatchFields.cs', 'Network.cs', 'Progress.cs'

# Key: one line per source file and one for csc.exe, with SHA256. The menu is rebuilt only when the key changes.
$keyLines = @()
foreach ($s in $sources) { $keyLines += "$s " + (Get-FileHash -LiteralPath (Join-Path $files $s) -Algorithm SHA256).Hash }
$keyLines += 'csc ' + (Get-FileHash -LiteralPath "$fw\csc.exe" -Algorithm SHA256).Hash
$keyText = ($keyLines -join "`r`n") + "`r`n"

$menu = Join-Path $work 'Menu.exe'
$keyFile = Join-Path $work 'Menu.key'
if ((Test-Path -LiteralPath $menu) -and (Test-Path -LiteralPath $keyFile) -and ([IO.File]::ReadAllText($keyFile) -ceq $keyText)) {
    Start-Process -FilePath $menu
    exit 0
}

# Splash while the menu is built.
$splash = New-Object Windows.Forms.Form
$splash.FormBorderStyle = 'None'
$splash.StartPosition = 'CenterScreen'
$splash.Size = New-Object Drawing.Size(380, 120)
$splash.TopMost = $true
$splash.ShowInTaskbar = $true
$splash.Text = 'BF1 Bots Extra'
$splash.BackColor = [Drawing.ColorTranslator]::FromHtml('#131417')

$title = New-Object Windows.Forms.Label
$title.Text = 'BF1 BOTS EXTRA'
$title.AutoSize = $true
$title.ForeColor = [Drawing.ColorTranslator]::FromHtml('#F07A1E')
$title.Font = New-Object Drawing.Font('Bahnschrift SemiBold', 11)
$title.Location = New-Object Drawing.Point(24, 18)
$splash.Controls.Add($title)

$subtitle = New-Object Windows.Forms.Label
$subtitle.Text = 'Сборка меню… / Building the menu… / Creando el menú…'
$subtitle.AutoSize = $true
$subtitle.ForeColor = [Drawing.ColorTranslator]::FromHtml('#ECEAE4')
$subtitle.Font = New-Object Drawing.Font('Segoe UI', 10)
$subtitle.Location = New-Object Drawing.Point(24, 44)
$splash.Controls.Add($subtitle)

# The bar of the menu's progress window: an orange piece runs along a dark track (the Windows bar would be green).
$track = New-Object Windows.Forms.Panel
$track.Location = New-Object Drawing.Point(24, 82)
$track.Size = New-Object Drawing.Size(332, 6)
$track.BackColor = [Drawing.ColorTranslator]::FromHtml('#30333A')
$runner = New-Object Windows.Forms.Panel
$runner.Size = New-Object Drawing.Size(90, 6)
$runner.Location = New-Object Drawing.Point(-90, 0)
$runner.BackColor = [Drawing.ColorTranslator]::FromHtml('#F07A1E')
$track.Controls.Add($runner)
$splash.Controls.Add($track)

$stripe = New-Object Windows.Forms.Panel
$stripe.Dock = 'Bottom'
$stripe.Height = 3
$stripe.BackColor = [Drawing.ColorTranslator]::FromHtml('#F07A1E')
$splash.Controls.Add($stripe)

$splash.Show()
$splash.Refresh()

# Remove the old build, then compile. Each argument is wrapped in double quotes because the paths contain spaces.
Remove-Item -LiteralPath $menu, $keyFile -Force -ErrorAction SilentlyContinue
$argList = @('/nologo', '/codepage:65001', '/target:winexe', "/out:$work\Menu.exe", "/reference:$fw\WPF\PresentationFramework.dll", "/reference:$fw\WPF\PresentationCore.dll", "/reference:$fw\WPF\WindowsBase.dll", "/reference:$fw\System.Xaml.dll", '/reference:System.Core.dll', '/reference:System.Windows.Forms.dll') + @($sources | ForEach-Object { Join-Path $files $_ })
$argLine = (@($argList | ForEach-Object { '"' + $_ + '"' })) -join ' '
$build = Start-Process -FilePath "$fw\csc.exe" -ArgumentList $argLine -RedirectStandardOutput "$work\build.log" -NoNewWindow -PassThru
$null = $build.Handle    # without it Windows PowerShell 5.1 forgets the exit code of a process it did not wait for
while (-not $build.HasExited) {
    $x = $runner.Left + 8
    if ($x -gt $track.Width) { $x = -$runner.Width }
    $runner.Left = $x
    [Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 50
}
$splash.Close()

$build.WaitForExit()
# A menu that is still open keeps its old Menu.exe: then csc fails, and the key is not written, so the next start builds again.
if (($build.ExitCode -eq 0) -and (Test-Path -LiteralPath $menu)) {
    [IO.File]::WriteAllText($keyFile, $keyText, (New-Object Text.UTF8Encoding $false))
    Start-Process -FilePath $menu
    exit 0
}

# csc writes its errors to standard output, in the console code page.
$log = @()
if (Test-Path -LiteralPath "$work\build.log") { $log = @([IO.File]::ReadAllLines("$work\build.log", [Console]::OutputEncoding)) }
$text = (@($log | Select-Object -Last 15) -join "`n") + "`n`nНе удалось собрать меню. / Could not build the menu. / No se pudo crear el menú."
[Windows.Forms.MessageBox]::Show($text, 'BF1 Bots Extra', [Windows.Forms.MessageBoxButtons]::OK, [Windows.Forms.MessageBoxIcon]::Error) | Out-Null
exit 1
