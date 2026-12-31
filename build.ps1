# Builds out\TaskbarPlayer.exe with the compiler that ships with Windows, then checks it. -Test also runs the tests.
param([switch]$Test)
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf = "$fw\WPF"
$facades = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1\Facades"
$winmd = "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd"
New-Item -ItemType Directory -Force out | Out-Null
$refs = @("$wpf\PresentationFramework.dll","$wpf\PresentationCore.dll","$wpf\WindowsBase.dll","$wpf\UIAutomationClient.dll","$wpf\UIAutomationTypes.dll",
  "$fw\System.Xaml.dll","$fw\System.Numerics.dll","$fw\System.Numerics.Vectors.dll","$fw\System.Net.Http.dll","$fw\System.Web.Extensions.dll","$fw\System.Security.dll","$fw\System.Runtime.WindowsRuntime.dll",
  "$facades\System.Runtime.dll","$facades\System.Runtime.InteropServices.WindowsRuntime.dll","$facades\System.Threading.Tasks.dll",$winmd) | ForEach-Object { "/r:$_" }
$src = Get-ChildItem src -Recurse -Filter *.cs | ForEach-Object FullName
$icon = if (Test-Path msix\app.ico) { '/win32icon:msix\app.ico' }
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /nowarn:1701,1702 /codepage:65001 /out:out\TaskbarPlayer.exe /win32manifest:src\app.manifest $icon "/resource:src\UI\Styles.xaml,Styles.xaml" $refs $src
if ($LASTEXITCODE) { throw 'compile failed' }
if (Test-Path out\selftest.txt) { Remove-Item out\selftest.txt }
$p = Start-Process out\TaskbarPlayer.exe -ArgumentList '--selftest','out\selftest.txt' -PassThru; if (-not $p.WaitForExit(30000)) { $p.Kill(); throw 'self test hung' }
$r = Get-Content out\selftest.txt -Raw; "self test: $r"; if ($r -notlike 'OK*') { throw 'self test failed' }
if ($Test) {
  & "$fw\csc.exe" /nologo /codepage:65001 /out:out\tests.exe "/r:$fw\System.Net.Http.dll" "/r:$fw\System.Web.Extensions.dll" src\Core\Layout.cs src\Core\SessionPicker.cs src\Spotify\SpotifyClient.cs (Get-ChildItem tests\*.cs -Exclude ServiceTests.cs,GpuTests.cs | ForEach-Object FullName)
  if ($LASTEXITCODE) { throw 'tests did not compile' }
  & "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 /out:out\service-tests.exe /r:out\TaskbarPlayer.exe $refs tests\ServiceTests.cs tests\T.cs
  if ($LASTEXITCODE) { throw 'service tests did not compile' }
  & "$fw\csc.exe" /nologo /nowarn:1701,1702 /codepage:65001 /out:out\gpu-tests.exe /r:out\TaskbarPlayer.exe $refs tests\GpuTests.cs tests\T.cs
  if ($LASTEXITCODE) { throw 'gpu tests did not compile' }
  & out\tests.exe; if ($LASTEXITCODE) { throw 'tests failed' }
  & out\service-tests.exe; if ($LASTEXITCODE) { throw 'service tests failed' }
  & out\gpu-tests.exe; if ($LASTEXITCODE) { throw 'gpu tests failed' }
}
