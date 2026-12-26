# Installs the latest build on this computer from an unpacked copy (needs Developer Mode). -Remove uninstalls it.
param([switch]$Remove)
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
Get-Process TaskbarPlayer -EA SilentlyContinue | Stop-Process; Start-Sleep -Milliseconds 500
$name = 'NadavElmakias.TASKBARPLAYERbyNadav'
if ($Remove) { Get-AppxPackage $name | Remove-AppxPackage; 'removed'; return }
$t = 'test-install'
Get-AppxPackage $name | Where-Object IsDevelopmentMode | Remove-AppxPackage -PreserveApplicationData
if (Test-Path $t) { Remove-Item $t -Recurse -Force }
Copy-Item msix\layout $t -Recurse
Add-AppxPackage -Register "$t\AppxManifest.xml"
Get-AppxPackage $name | ForEach-Object { "$($_.Name) $($_.Version) $($_.Status)" }
