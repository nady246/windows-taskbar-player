# Walks the Spotify guide with a made-up Spotify. Needs out\TaskbarPlayer.exe (build.ps1).
param($Shots)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf="$fw\WPF"
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$root\out\guide-flow.exe" "/r:$root\out\TaskbarPlayer.exe" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\System.Net.Http.dll" "/r:${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades\System.Runtime.dll" "$PSScriptRoot\GuideFlow.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
if ($Shots) { & "$root\out\guide-flow.exe" $Shots } else { & "$root\out\guide-flow.exe" }
exit $LASTEXITCODE
