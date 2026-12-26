# Live test on this computer's real taskbar. -Exe: the program (or the installed app's alias). Uses a silent fake player.
param([Parameter(Mandatory)]$Work,[Parameter(Mandatory)]$Exe,[switch]$FirstRun)
Get-Process TaskbarPlayer,FakeSpotify -EA SilentlyContinue | Stop-Process; Start-Sleep -Milliseconds 700
if ($FirstRun) { Set-Content "$env:LOCALAPPDATA\TaskbarPlayer\settings.json" '{"Welcomed":false}' -Encoding ascii }
Start-Process "$Work\FakeSpotify.exe" -ArgumentList "`"$Work`""; Start-Sleep 2
Start-Process $Exe; Start-Sleep 4
$more = if ($FirstRun) { @("first") } else { @() }
& "$Work\Live.exe" $Work $Exe $Work @more; $code=$LASTEXITCODE
Get-Process FakeSpotify -EA SilentlyContinue | Stop-Process
exit $code
