# Builds YakL.exe with the C# compiler that is a part of Windows. Nothing to install or download.
#   .\build.ps1          the program:  out\YakL.exe
#   .\build.ps1 -Test    also builds and runs the tests
param([switch]$Test, [string]$Out = "$PSScriptRoot\out")
$ErrorActionPreference = 'Stop'
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$src = "$PSScriptRoot\src"
New-Item -ItemType Directory -Force $Out | Out-Null

$refs = 'System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.Xaml.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll', 'System.IO.Compression.dll', 'System.Management.dll', 'Microsoft.VisualBasic.dll' | ForEach-Object { "/r:$fw\$_" }
$refs += 'PresentationCore.dll', 'PresentationFramework.dll', 'WindowsBase.dll', 'UIAutomationTypes.dll' | ForEach-Object { "/r:$fw\WPF\$_" }
$res = @(Get-ChildItem "$src\lang\*.json" | ForEach-Object { "/res:$($_.FullName),lang.$($_.Name)" }) + "/res:$src\app.ico,app.ico" + "/res:$src\pads.txt,pads.txt"
$code = @(Get-ChildItem "$src\*.cs" | ForEach-Object { $_.FullName })
$common = @('/nologo', '/codepage:65001', '/platform:x64', '/optimize+', '/warn:3', '/nowarn:0649,0169,0414') + $refs + $res

& "$fw\csc.exe" $common /target:winexe "/out:$Out\YakL.exe" "/win32icon:$src\app.ico" "/win32manifest:$src\app.manifest" $code
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
"built: $Out\YakL.exe, $([int]((Get-Item "$Out\YakL.exe").Length / 1KB)) KB"

if ($Test) {
  & "$fw\csc.exe" $common /target:exe /main:YakL.Tests "/out:$Out\Tests.exe" $code "$PSScriptRoot\tests\Tests.cs"
  if ($LASTEXITCODE -ne 0) { throw 'tests do not build' }
  # Two halves at the same time: the pages with random presses take as long as everything else
  $half = foreach ($a in '--but', '--only') {
    $q = Start-Process "$Out\Tests.exe" -ArgumentList $a, 'random' -PassThru -WindowStyle Hidden -RedirectStandardOutput "$Out\tests$a.txt"
    $null = $q.Handle; $q
  }
  $half | ForEach-Object { $_.WaitForExit() }
  $all = 0
  foreach ($a in '--but', '--only') {
    $text = Get-Content "$Out\tests$a.txt"
    $text | Where-Object { $_ -notmatch 'checks passed' }
    if ("$text" -match '(\d+) checks passed') { $all += [int]$matches[1] }
  }
  $wrong = @($half | Where-Object { $_.ExitCode -ne 0 }).Count
  "$all checks passed, $(if ($wrong) { 'NOT everything is right' } else { '0 failed' })"
  if ($wrong) { throw 'tests failed' }
}
