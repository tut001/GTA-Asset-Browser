param([switch]$RequireSignature)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$exe = 'staging/GTA Asset Browser/GTA Asset Browser.exe'
if (!(Test-Path $exe)) { throw 'Run Build-Release.ps1 first' }
if ($RequireSignature -and (Get-AuthenticodeSignature $exe).Status -ne 'Valid') { throw 'Invalid Authenticode signature' }
$info = (Get-Item $exe).VersionInfo
$version = $info.ProductVersion
if ($info.ProductName -ne "GTA Asset Browser" -or $info.FileVersion -ne $version) { throw "Product metadata mismatch" }
if ($version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw 'Invalid product version' }
New-Item dist -ItemType Directory -Force | Out-Null
$zip = "dist/GTA_Asset_Browser_v$version.zip"
Compress-Archive -LiteralPath 'staging/GTA Asset Browser' -DestinationPath $zip -Force
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii
