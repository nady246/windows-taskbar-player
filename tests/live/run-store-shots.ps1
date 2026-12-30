# Draws the Store pictures. Needs out\TaskbarPlayer.exe (build.ps1), or -Exe. -Base: git show daa0587:store/screenshots/1_panel_en.png
param([Parameter(Mandatory)]$Shots, [Parameter(Mandatory)]$Base, $Exe)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf="$fw\WPF"
if (!$Exe) { $Exe = "$root\out\TaskbarPlayer.exe" }
$Shots = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Shots)
$tmp = Join-Path $env:TEMP "store-shots-$PID"; New-Item -ItemType Directory -Force $tmp | Out-Null
try {
  Copy-Item $Exe "$tmp\TaskbarPlayer.exe"
  & "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$tmp\store-shots.exe" "/r:$tmp\TaskbarPlayer.exe" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$wpf\UIAutomationProvider.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\System.Net.Http.dll" "/r:${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades\System.Runtime.dll" "$PSScriptRoot\StoreShots.cs"
  if ($LASTEXITCODE) { throw 'compile failed' }
  & "$tmp\store-shots.exe" $Shots $Base; $code = $LASTEXITCODE
} finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
exit $code
