# Builds CloudAvailability.dll with csc and packs it into a .pext with Playnite's Toolbox.
#   powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = "Stop"
$playnite = "$env:LOCALAPPDATA\Playnite"
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio", "$env:ProgramFiles\Microsoft Visual Studio" `
         -Recurse -Filter csc.exe -ErrorAction SilentlyContinue | Where-Object FullName -like "*Roslyn*" | Select-Object -First 1
if (-not $csc) { $csc = Get-Item "$fw\csc.exe" }

$out  = Join-Path $PSScriptRoot "bin"
$dist = Join-Path $PSScriptRoot "dist"
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $out, $dist | Out-Null
Copy-Item (Join-Path $PSScriptRoot "extension.yaml"), (Join-Path $PSScriptRoot "icon.png") $out -Force

$refs = @("$playnite\Playnite.SDK.dll", "$fw\System.dll", "$fw\System.Core.dll", "$fw\System.Xaml.dll", "$fw\System.Net.Http.dll",
          "$fw\WPF\PresentationFramework.dll", "$fw\WPF\PresentationCore.dll", "$fw\WPF\WindowsBase.dll",
          "$fw\System.Runtime.dll", "$fw\netstandard.dll") | Where-Object { Test-Path $_ }
$srcs = Get-ChildItem (Join-Path $PSScriptRoot "src") -Filter *.cs | ForEach-Object FullName

& $csc.FullName -nologo -target:library -optimize "-out:$out\CloudAvailability.dll" ($refs | ForEach-Object { "-r:$_" }) $srcs
if ($LASTEXITCODE -ne 0) { throw "csc failed" }

Remove-Item "$dist\*.pext", "$dist\*.pext.sha256" -ErrorAction SilentlyContinue
& "$playnite\Toolbox.exe" pack $out $dist
if ($LASTEXITCODE -ne 0) { throw "Toolbox pack failed" }
# Checksum for the release notes, so anyone can check the download wasn't altered:
#   (Get-FileHash .\<file>.pext -Algorithm SHA256).Hash
Get-ChildItem $dist -Filter *.pext | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    Set-Content -Path "$($_.FullName).sha256" -Value "$hash  $($_.Name)" -Encoding ascii
    [pscustomobject]@{ Name = $_.Name; Length = $_.Length; SHA256 = $hash }
}
