# The volume button of the installed, running player with the real mouse and the real Spotify. Takes the mouse for about a minute per screen. -Until: stop at this time.
param([Parameter(Mandatory)]$Shots,[Parameter(Mandatory)]$Until)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$root\out\real-volume.exe" /r:System.Drawing.dll /r:System.Core.dll "/r:$fw\WPF\UIAutomationClient.dll" "/r:$fw\WPF\UIAutomationTypes.dll" "/r:$fw\WPF\WindowsBase.dll" "$PSScriptRoot\RealVolume.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
& "$root\out\real-volume.exe" $Shots $Until; exit $LASTEXITCODE
