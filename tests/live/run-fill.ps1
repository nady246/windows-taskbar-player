# Fills the real taskbar with minimised test windows and checks the running player at every step. Closes them again.
param([Parameter(Mandatory)]$Shots, $Max = 30)
$ErrorActionPreference='Stop'; $root = Split-Path (Split-Path $PSScriptRoot); $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /codepage:65001 "/out:$root\out\fill-bar.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "/r:$fw\WPF\UIAutomationClient.dll" "/r:$fw\WPF\UIAutomationTypes.dll" "/r:$fw\WPF\WindowsBase.dll" "$PSScriptRoot\FillBar.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
& "$root\out\fill-bar.exe" $Shots $Max; exit $LASTEXITCODE
