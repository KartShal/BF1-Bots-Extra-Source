$work = 'C:\Users\User\AppData\Local\Temp\claude\s\282794675968\scratchpad\vscan'
$frosty = Join-Path $env:USERPROFILE 'Downloads\Frosty-1.0.6.3\Editor\FrostyEditor'
$game = 'C:\Games\Steam\steamapps\common\Battlefield 1'
$run = Join-Path $work 'run1063'
$out = Join-Path $work 'combos'
Set-Location $run
foreach ($mask in 1..15) {
  $g = ''; if ($mask -band 1) { $g += 'P' }; if ($mask -band 2) { $g += 'T' }; if ($mask -band 4) { $g += 'C' }; if ($mask -band 8) { $g += 'K' }
  $log = & "$run\ExportAll.exe" $frosty $game $out 60 $g
  $code = $LASTEXITCODE
  $ok = ($code -eq 0) -and ($log | Select-String '^verified')
  $odd = @(& "$run\StructDiff.exe" $frosty $game "$out\BF1-Points-$g.fbmod" | Where-Object { $_ -match 'type only|type missing|type description' -and $_ -notmatch ': EventConnection ' })
  "$g export=$(if ($ok) { 'ok' } else { 'FAILED' }) unexpectedLayout=$($odd.Count)"
  if (-not $ok) { $log | Select-Object -Last 4 }
}
& "$run\ExportCaps.exe" $frosty $game (Join-Path $work 'caps-cav2') 2 (Join-Path $work 'caps.tsv') | Select-String 'verified|problem|Exception'
"caps x2 exit=$LASTEXITCODE"
'ALL DONE'
