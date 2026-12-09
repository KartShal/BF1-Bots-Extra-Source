# Rebuilds the BF1 tool exes from tools\src (this repository is the only copy of the sources).
# -Run: where the exes go, next to a copy of Frosty Editor (copied there once if missing). Run the tools from there.
param(
    [string]$Run    = 'E:\Mods\BF1-tools\run',
    [string]$Frosty = (Join-Path $env:USERPROFILE 'Downloads\Frosty-1.0.6.3\Editor\FrostyEditor')
)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'

New-Item -ItemType Directory -Force $Run | Out-Null
if (-not (Test-Path -LiteralPath (Join-Path $Run 'FrostySdk.dll'))) { Copy-Item "$Frosty\*" $Run -Recurse -Force }

$refs = @("/r:$Run\FrostyCore.dll", "/r:$Run\FrostySdk.dll", "/r:$Run\FrostyHash.dll", "/r:$Run\FrostyModSupport.dll",
          '/r:System.Core.dll', '/r:Microsoft.CSharp.dll',
          "/r:$wpf\WindowsBase.dll", "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll", '/r:System.Xaml.dll')

# Console stand-in for FrostyControls.dll, built aside only: replacing the real one breaks Frosty's plugin loading.
& $csc /nologo /target:library /platform:x64 /out:"$Run\FrostyControls.stub.dll" "/r:$wpf\WindowsBase.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" '/r:System.Xaml.dll' "$src\FrostyControlsStub.cs" | Out-Host
$refs += "/r:$Run\FrostyControls.dll"

# VehicleScan.cs was written for another Frosty version and is skipped.
$ok = 0; $bad = @()
foreach ($f in Get-ChildItem $src -Filter *.cs | Where-Object { $_.Name -notin 'FrostyControlsStub.cs','VehicleScan.cs' }) {
    $out = Join-Path $Run ($f.BaseName + '.exe')
    $log = & $csc /nologo /target:exe /platform:x64 /nowarn:0168,0219,0162,0414 /out:$out @refs $f.FullName 2>&1
    if ($LASTEXITCODE -eq 0) { $ok++ } else { $bad += $f.Name; $log | Select-String 'error' | Select-Object -First 3 | Out-Host }
}
"compiled $ok, failed: $($bad -join ', ')"
