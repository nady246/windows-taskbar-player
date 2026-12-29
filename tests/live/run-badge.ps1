# Draws the logo and its disc and measures them. Needs out\TaskbarPlayer.exe (build.ps1). -Other: app id of any installed player.
param([Parameter(Mandatory)]$Shots, [Parameter(Mandatory)]$Other)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf="$fw\WPF"
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$root\out\badge-shots.exe" "/r:$root\out\TaskbarPlayer.exe" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\System.Net.Http.dll" "/r:${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades\System.Runtime.dll" "$PSScriptRoot\BadgeShots.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
& "$root\out\badge-shots.exe" $Shots $Other; exit $LASTEXITCODE
