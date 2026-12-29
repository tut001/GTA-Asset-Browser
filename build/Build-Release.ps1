$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet run --project Source/Tests/SearchTests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'C# tests failed' }
dotnet build Source/ThorAssetLibrary.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'Application build failed' }
$stage = 'staging/GTA Asset Browser'
if (Test-Path staging) { Remove-Item staging -Recurse -Force }
New-Item $stage -ItemType Directory -Force | Out-Null
New-Item "$stage/SmartSearch" -ItemType Directory -Force | Out-Null
Copy-Item 'Source/bin/Release/net48/GTA Asset Browser.exe' $stage
Get-ChildItem SmartSearch -File | Copy-Item -Destination "$stage/SmartSearch"
Copy-Item LICENSE,README.md,PRIVACY.md,SIGNING.md,RELEASE_NOTES_v1.0.txt $stage
