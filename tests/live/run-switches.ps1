# Flips the switches of the settings page and checks that they apply and the panel stays open. Needs out\TaskbarPlayer.exe (build.ps1).
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf="$fw\WPF"
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 /r:System.Drawing.dll "/win32manifest:$root\src\app.manifest" "/out:$root\out\switch-live.exe" "/r:$root\out\TaskbarPlayer.exe" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\UIAutomationProvider.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\System.Net.Http.dll" "/r:${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades\System.Runtime.dll" "$PSScriptRoot\SwitchLive.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
& "$root\out\switch-live.exe"
exit $LASTEXITCODE
