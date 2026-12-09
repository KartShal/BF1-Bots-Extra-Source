param([string]$Dir, [string]$TypeName = 'Frosty.ModSupport.FrostyModExecutor', [string]$Method = '^Run$', [string]$Asm = 'FrostyModSupport.dll')
# Lists string literals and calls inside methods of FrostyModSupport (read-only inspection).
foreach ($n in 'FrostySdk.dll','FrostyHash.dll','FrostyCore.dll','FrostyControls.dll') {
  if (Test-Path "$Dir\$n") { [void][System.Reflection.Assembly]::LoadFrom("$Dir\$n") }
}
$assembly = [System.Reflection.Assembly]::LoadFrom("$Dir\$Asm")
try { $types = $assembly.GetTypes() } catch [System.Reflection.ReflectionTypeLoadException] { $types = $_.Exception.Types | Where-Object { $_ } }

$ops = @{}
foreach ($f in [System.Reflection.Emit.OpCodes].GetFields()) { $o = $f.GetValue($null); $ops[[int]($o.Value -band 0xFFFF)] = $o }
$flags = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static,DeclaredOnly'

if ($Method -eq 'list') {
  foreach ($t in $types) {
    "TYPE $($t.FullName)"
    foreach ($m in $t.GetMethods($flags)) { "   $($m.Name)($(($m.GetParameters() | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '))" }
  }
  return
}

$type = $types | Where-Object { $_.FullName -eq $TypeName }
foreach ($m in ($type.GetMethods($flags) | Where-Object { $_.Name -match $Method })) {
  "=== $($m.Name)"
  $il = $m.GetMethodBody().GetILAsByteArray()
  $i = 0
  while ($i -lt $il.Length) {
    $at = $i
    $code = [int]$il[$i]; $i++
    if ($code -eq 0xFE) { $code = 0xFE00 -bor $il[$i]; $i++ }
    $op = $ops[$code]
    $kind = $op.OperandType.ToString()
    $size = switch -Regex ($kind) { '^InlineNone$' {0} '^Short' {1} '^InlineVar$' {2} '^InlineI8$|^InlineR$' {8} '^InlineSwitch$' {-1} default {4} }
    if ($kind -eq 'ShortInlineR') { $size = 4 }
    if ($size -eq -1) { $count = [BitConverter]::ToInt32($il, $i); $i += 4 + 4 * $count; continue }
    if ($env:ILRAW) {
      $arg = ''
      if ($size -eq 4 -and $kind -eq 'InlineI') { $arg = [BitConverter]::ToInt32($il, $i) }
      elseif ($size -eq 4 -and $kind -eq 'InlineBrTarget') { $arg = $i + 4 + [BitConverter]::ToInt32($il, $i) }
      elseif ($size -eq 1 -and $kind -eq 'ShortInlineBrTarget') { $arg = $i + 1 + [int]([sbyte]([int]$il[$i] - $(if ($il[$i] -gt 127) {256} else {0}))) }
      elseif ($size -eq 1) { $arg = [int]$il[$i] }
      if ($kind -notmatch 'InlineString|InlineMethod|InlineField') { '{0,5} {1} {2}' -f $at, $op.Name, $arg }
    }
    if ($kind -eq 'InlineString') {
      '{0,5} str  "{1}"' -f $at, $m.Module.ResolveString([BitConverter]::ToInt32($il, $i))
    } elseif ($kind -eq 'InlineMethod') {
      try { $r = $m.Module.ResolveMethod([BitConverter]::ToInt32($il, $i)); '{0,5} call {1}::{2}' -f $at, $r.DeclaringType.Name, $r.Name } catch { '{0,5} call ?' -f $at }
    } elseif ($kind -eq 'InlineField') {
      try { $r = $m.Module.ResolveField([BitConverter]::ToInt32($il, $i)); if ($r.Name -match 'Path|Launch|exe|Game|Mod') { '{0,5} fld  {1}' -f $at, $r.Name } } catch { }
    }
    $i += $size
  }
}
