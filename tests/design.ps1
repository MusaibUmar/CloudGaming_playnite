# Runs the design test cases on the real views (dark and light theme) and saves a screenshot per case (run tests\run.ps1 first: it builds and fills the data cache).
param([string]$Out = (Join-Path $env:TEMP "cloudavail_design"))
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$csc = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio", "$env:ProgramFiles\Microsoft Visual Studio" -Recurse -Filter csc.exe -ErrorAction SilentlyContinue | Where-Object FullName -like "*Roslyn*" | Select-Object -First 1
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$tmp = Join-Path $env:TEMP "cloudavail_tests"
Copy-Item "$root\bin\CloudAvailability.dll" $tmp -Force
& $csc.FullName -nologo "-out:$tmp\Design.exe" "-r:$tmp\CloudAvailability.dll" "-r:$tmp\Playnite.SDK.dll" "-r:$tmp\Newtonsoft.Json.dll" `
  "-r:$fw\WPF\PresentationFramework.dll" "-r:$fw\WPF\PresentationCore.dll" "-r:$fw\WPF\WindowsBase.dll" "-r:$fw\System.Xaml.dll" "$PSScriptRoot\Design.cs"
if ($LASTEXITCODE -ne 0) { throw "compile failed" }
& "$tmp\Design.exe" $Out
exit $LASTEXITCODE
