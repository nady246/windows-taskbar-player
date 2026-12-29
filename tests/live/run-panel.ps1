# Opens the panel on every connected screen and checks that it stays inside it. Doesn't touch the running app. Needs out\TaskbarPlayer.exe (build.ps1).
param($Shots)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf="$fw\WPF"
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$root\out\panel-live.exe" "/r:$root\out\TaskbarPlayer.exe" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\System.Net.Http.dll" "/r:${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades\System.Runtime.dll" "$PSScriptRoot\PanelLive.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
if ($Shots) { & "$root\out\panel-live.exe" $Shots } else { & "$root\out\panel-live.exe" }
exit $LASTEXITCODE
