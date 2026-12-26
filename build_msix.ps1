# Builds and checks the app, then packs releases\<version>\TaskbarPlayer-<version>.msix for the Store (unsigned: Microsoft signs it).
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
& .\build.ps1 -Test
$v = [regex]::Match((Get-Content src\App.cs -Raw), 'Version = "(\d+\.\d+\.\d+)"').Groups[1].Value + '.0'
$kit = "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.0.26100.0\x64"; $l = 'msix\layout'
if (Test-Path $l) { Remove-Item $l -Recurse -Force }
New-Item -ItemType Directory -Force "$l\Assets" | Out-Null
Copy-Item out\TaskbarPlayer.exe $l; Copy-Item msix\Assets\*.png "$l\Assets"
$xml = (Get-Content msix\AppxManifest.xml -Raw -Encoding UTF8).Replace('Version="0.0.0.0"', "Version=`"$v`"")
[IO.File]::WriteAllText("$PWD\$l\AppxManifest.xml", $xml, (New-Object Text.UTF8Encoding $false))
# resources.pri lets Windows pick the right logo size; built from the Assets only
$t = Join-Path $env:TEMP 'taskbarplayer-pri'; if (Test-Path $t) { Remove-Item $t -Recurse -Force }
New-Item -ItemType Directory -Force "$t\s" | Out-Null; Copy-Item "$l\Assets" "$t\s\Assets" -Recurse; Copy-Item "$l\AppxManifest.xml" "$t\s"
& "$kit\makepri.exe" createconfig /cf "$t\c.xml" /dq en-US_he-IL /pv 10.0.0 /o | Out-Null; if ($LASTEXITCODE) { throw 'makepri config' }
# one resources.pri with every size, instead of split files the package would not use
$c = [xml](Get-Content "$t\c.xml" -Raw); $n = $c.SelectSingleNode('//packaging'); if ($n) { [void]$n.ParentNode.RemoveChild($n); $c.Save("$t\c.xml") }
& "$kit\makepri.exe" new /pr "$t\s" /cf "$t\c.xml" /mn "$t\s\AppxManifest.xml" /of "$PWD\$l\resources.pri" /o | Out-Null; if ($LASTEXITCODE) { throw 'makepri' }
$dir = "releases\$v"; New-Item -ItemType Directory -Force $dir | Out-Null; $m = "$dir\TaskbarPlayer-$v.msix"
& "$kit\makeappx.exe" pack /o /d $l /p $m | Select-Object -Last 1; if ($LASTEXITCODE) { throw 'makeappx' }
"$m  $([math]::Round((Get-Item $m).Length/1KB)) KB"

"exe in package = built exe: " + ((Get-FileHash "$l\TaskbarPlayer.exe").Hash -eq (Get-FileHash out\TaskbarPlayer.exe).Hash)
