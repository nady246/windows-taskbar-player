# The real taskbar while Windows doesn't list its buttons (simulated in the watcher). Needs out\TaskbarPlayer.exe (build.ps1).
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$root\out\blind-bar.exe" "/r:$root\out\TaskbarPlayer.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "/r:$fw\WPF\UIAutomationClient.dll" "/r:$fw\WPF\UIAutomationTypes.dll" "/r:$fw\WPF\WindowsBase.dll" "$PSScriptRoot\BlindBar.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
& "$root\out\blind-bar.exe"; exit $LASTEXITCODE
