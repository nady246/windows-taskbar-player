# Cost and smoothness of the disc on every screen. Shows a player for about a minute per run. -Exe: any version's TaskbarPlayer.exe. -Wpf: without the graphics card's own animation. -Build: only compiles.
param([Parameter(Mandatory)]$Shots, [Parameter(Mandatory)]$Name, $Exe, [switch]$Wpf, [int]$Steps, [switch]$Build)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $w="$fw\WPF"; if (-not $Exe) { $Exe = "$root\out\TaskbarPlayer.exe" }
$f="${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades"; $winmd="${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd"
$out="$root\out\bench-$Name"; New-Item -ItemType Directory -Force $out | Out-Null; Copy-Item $Exe "$out\TaskbarPlayer.exe" -Force
& "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 "/win32manifest:$root\src\app.manifest" "/out:$out\disc-bench.exe" "/r:$out\TaskbarPlayer.exe" "/r:$w\PresentationFramework.dll" "/r:$w\PresentationCore.dll" "/r:$w\WindowsBase.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\System.Runtime.WindowsRuntime.dll" "/r:$f\System.Runtime.dll" "/r:$f\System.Runtime.InteropServices.WindowsRuntime.dll" "/r:$f\System.Threading.Tasks.dll" "/r:$winmd" "$PSScriptRoot\DiscBench.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
if ($Build) { 'compiled'; return }
$a=@($Shots,$Name); if ($Wpf) { $a+='wpf' } elseif ($Steps) { $a+=$Steps }; & "$out\disc-bench.exe" $a; exit $LASTEXITCODE
