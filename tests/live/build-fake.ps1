param($Out)
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $f="${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades"
& "$fw\csc.exe" /nologo /nowarn:1701 /target:winexe /codepage:65001 "/out:$Out\FakePlayer.exe" "/r:${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd" "/r:$fw\System.Runtime.WindowsRuntime.dll" "/r:$f\System.Runtime.dll" "/r:$f\System.Runtime.InteropServices.WindowsRuntime.dll" "/r:$f\System.Threading.Tasks.dll" "$PSScriptRoot\FakePlayer.cs"
Copy-Item "$Out\FakePlayer.exe" "$Out\FakeSpotify.exe" -Force
Add-Type -AssemblyName System.Drawing; $i=0
foreach($c in 'Crimson','SteelBlue','DarkOrange'){ $b=New-Object Drawing.Bitmap 300,300; $g=[Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::FromName($c)); $g.FillEllipse([Drawing.Brushes]::White,90,90,120,120); $b.Save("$Out\cover$i.png"); $i++ }
