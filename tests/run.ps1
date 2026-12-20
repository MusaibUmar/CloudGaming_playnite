# Builds the plugin, compiles tests\Check.cs against it and runs the unit checks plus a live run (network).
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
& powershell -ExecutionPolicy Bypass -File "$root\build.ps1" | Out-Null
$csc = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio", "$env:ProgramFiles\Microsoft Visual Studio" -Recurse -Filter csc.exe -ErrorAction SilentlyContinue | Where-Object FullName -like "*Roslyn*" | Select-Object -First 1
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$tmp = Join-Path $env:TEMP "cloudavail_tests"; New-Item -ItemType Directory -Force $tmp | Out-Null
Copy-Item "$root\bin\CloudAvailability.dll", "$env:LOCALAPPDATA\Playnite\Playnite.SDK.dll", "$env:LOCALAPPDATA\Playnite\Newtonsoft.Json.dll" $tmp -Force
& $csc.FullName -nologo "-out:$tmp\Check.exe" "-r:$tmp\CloudAvailability.dll" "-r:$tmp\Playnite.SDK.dll" "-r:$tmp\Newtonsoft.Json.dll" "-r:$fw\System.Net.Http.dll" "-r:$fw\WPF\WindowsBase.dll" "-r:$fw\WPF\PresentationFramework.dll" "-r:$fw\WPF\PresentationCore.dll" "-r:$fw\System.Xaml.dll" "$PSScriptRoot\Check.cs"
if ($LASTEXITCODE -ne 0) { throw "test compile failed" }
& "$tmp\Check.exe" (Join-Path $tmp "data")
exit $LASTEXITCODE
