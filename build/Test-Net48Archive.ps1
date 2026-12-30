# Exercise the exact .NET Framework executable, not only the net8 test project.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$exe = (Resolve-Path 'Source/bin/Release/net48/GTA Asset Browser.exe').Path
Add-Type -Path (Join-Path $PSScriptRoot 'Test-Net48Archive.cs')
[Net48ArchiveSmoke]::Run($exe)
