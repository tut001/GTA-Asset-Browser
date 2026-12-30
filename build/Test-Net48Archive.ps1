# Exercise the exact .NET Framework executable, not only the net8 test project.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$exe = (Resolve-Path 'Source/bin/Release/net48/GTA Asset Browser.exe').Path
$a = [Reflection.Assembly]::LoadFrom($exe)
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
$create = $a.GetType('ThorAssetLibrary.AssetFingerprint').GetMethod('Create',$flags)
$bytes = [Text.Encoding]::ASCII.GetBytes('abc')
$expected = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad'
$h = $create.Invoke($null,@())
try {
  if ($h.GetType().Name -ne 'SHA256CryptoServiceProvider') { throw 'Unexpected Windows fingerprint provider' }
  for ($i=0; $i -lt 256; $i++) {
    $h.Initialize()
    if ([BitConverter]::ToString($h.ComputeHash($bytes)).Replace('-','').ToLowerInvariant() -ne $expected) { throw 'Digest mismatch' }
    $h.Initialize()
    [void]$h.TransformBlock($bytes,0,1,$bytes,0)
    [void]$h.TransformFinalBlock($bytes,1,2)
    if ([BitConverter]::ToString($h.Hash).Replace('-','').ToLowerInvariant() -ne $expected) { throw 'Streaming digest mismatch' }
  }
} finally { $h.Dispose() }
function Chunk([uint32]$type,[byte[]]$payload) {
  $m = New-Object IO.MemoryStream
  $w = [IO.BinaryWriter]::new($m)
  try {
    $w.Write($type); $w.Write([int]$payload.Length); $w.Write([uint32]0x1803ffff); $w.Write($payload)
    return ,($m.ToArray())
  } finally { $w.Dispose() }
}
$root = Join-Path ([IO.Path]::GetTempPath()) ('gab-net48-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try {
  $native = New-Object byte[] 100
  [Array]::Copy([BitConverter]::GetBytes([uint32]9),0,$native,0,4)
  [Array]::Copy([Text.Encoding]::ASCII.GetBytes('road'),0,$native,8,4)
  [Array]::Copy([BitConverter]::GetBytes([uint32]0x31545844),0,$native,76,4)
  $native[80]=4; $native[82]=4; $native[84]=16; $native[85]=1; $native[86]=4; $native[87]=8; $native[88]=8; $native[93]=248
  [byte[]]$entry = Chunk 0x15 (Chunk 1 $native)
  [byte[]]$txd = Chunk 0x16 ([byte[]]($entry + $entry + $entry))
  $img = Join-Path $root 'sample.img'
  $f = [IO.File]::Open($img,[IO.FileMode]::CreateNew)
  $w = [IO.BinaryWriter]::new($f)
  try {
    $f.SetLength(4096)
    $w.Write([Text.Encoding]::ASCII.GetBytes('VER2')); $w.Write([uint32]1)
    $w.Write([uint32]1); $w.Write([uint16]1); $w.Write([uint16]0)
    $name = New-Object byte[] 24
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('road.txd'),$name,8)
    $w.Write($name); $f.Position=2048; $w.Write($txd)
  } finally { $w.Dispose() }
  $token = [Threading.CancellationToken]::None
  $cache = $a.GetType('ThorAssetLibrary.ArchiveBrowseCache')
  $stamp = $cache.GetMethod('Fingerprint',$flags).Invoke($null,@($img,$true,$token))
  if ($stamp.Length -ne 64) { throw 'Invalid source fingerprint' }
  $dest = Join-Path $root 'catalog'
  $progress = [Action[string,int,int]]{ param($label,$n,$total) }
  $import = $a.GetType('ThorAssetLibrary.GtaImport').GetMethod('Generate',$flags)
  $result = $import.Invoke($null,@($img,$dest,$token,$progress,$null,$true,$true,$true))
  if ($result.Textures -ne 3 -or $result.Dictionaries -ne 1) { throw 'Native direct archive import failed' }
  if (-not (Test-Path (Join-Path $dest 'Direct archive catalog.v1'))) { throw 'Catalog missing' }
  if ((Get-ChildItem $dest -Recurse -Filter *.png).Count -ne 0) { throw 'Unexpected bulk extraction' }
  Write-Host 'PASS .NET Framework SHA-256 provider and direct IMG mount'
} finally { Remove-Item $root -Recurse -Force }

# Exercise actual WinForms dropdown handles across repeated opens/closes.
[void]$a.GetType('ThorAssetLibrary.DropdownTrigger').GetMethod('SmokeTest',$flags).Invoke($null,@())
Write-Host 'PASS WinForms reusable dropdown lifecycle'
