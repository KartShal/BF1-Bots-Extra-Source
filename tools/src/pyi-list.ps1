param([string]$Exe, [string]$Out)
# Reads a PyInstaller archive as data (nothing is executed): lists its entries and writes the
# entry scripts and Python module archives into $Out for string inspection.
$bytes = [IO.File]::ReadAllBytes($Exe)
$latin = [Text.Encoding]::GetEncoding(28591)
$text = $latin.GetString($bytes)
$magic = $latin.GetString([byte[]](0x4D,0x45,0x49,0x0C,0x0B,0x0A,0x0B,0x0E))
$cookie = $text.LastIndexOf($magic, [StringComparison]::Ordinal)
if ($cookie -lt 0) { 'no PyInstaller cookie'; return }
function BE([int]$at) { ([int]$bytes[$at] -shl 24) -bor ([int]$bytes[$at+1] -shl 16) -bor ([int]$bytes[$at+2] -shl 8) -bor [int]$bytes[$at+3] }
$packageLength = BE ($cookie + 8); $tocOffset = BE ($cookie + 12); $tocLength = BE ($cookie + 16); $python = BE ($cookie + 20)
$start = $cookie + 88 - $packageLength
"python version code: $python"
New-Item -ItemType Directory -Force $Out | Out-Null
$p = $start + $tocOffset
$end = $p + $tocLength
$n = 0
while ($p -lt $end) {
  $size = BE $p
  $position = BE ($p + 4); $packed = BE ($p + 8); $compressed = $bytes[$p + 16]; $type = [char]$bytes[$p + 17]
  $name = [Text.Encoding]::UTF8.GetString($bytes, $p + 18, $size - 18).TrimEnd([char]0)
  $p += $size
  $n++
  if ($name -eq 'ui.html' -or $type -ceq 's' -or $type -ceq 'z' -or $type -ceq 'Z') {
    $data = New-Object byte[] $packed
    [Array]::Copy($bytes, $start + $position, $data, 0, $packed)
    if ($compressed -eq 1) {
      $in = New-Object IO.MemoryStream(, $data)
      [void]$in.ReadByte(); [void]$in.ReadByte()
      $deflate = New-Object IO.Compression.DeflateStream($in, [IO.Compression.CompressionMode]::Decompress)
      $result = New-Object IO.MemoryStream
      $deflate.CopyTo($result)
      $data = $result.ToArray()
    }
    $safe = ($name -replace '[^\w\.\-]', '_')
    [IO.File]::WriteAllBytes((Join-Path $Out "$type-$safe.bin"), $data)
    "entry [$type] $name ($($data.Length) bytes)"
  }
}
"entries total: $n"

