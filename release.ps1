# Publishes a GitHub release of the version in extension.yaml, always with its SHA-256 checksum:
#   powershell -ExecutionPolicy Bypass -File .\release.ps1
# Stops before publishing unless: on main, nothing uncommitted, main pushed, no release with this tag yet, tests pass.
# Attaches the .pext and its .sha256, puts the checksum in the notes, then downloads the uploaded .pext and checks it.
$ErrorActionPreference = "Stop"
$repo = "MusaibUmar/CloudGaming_playnite"
Set-Location $PSScriptRoot

function Stop-Release($why) { Write-Host "NOT RELEASED: $why" -ForegroundColor Red; exit 1 }

if ((git branch --show-current) -ne "main") { Stop-Release "not on main (never release local-history)" }
if (git status --porcelain) { Stop-Release "uncommitted changes" }
git fetch -q origin main
if ((git rev-parse HEAD) -ne (git rev-parse origin/main)) { Stop-Release "main isn't pushed (or is behind): the release must match the public code" }

$version = ((Get-Content extension.yaml | Where-Object { $_ -match '^Version:' }) -replace '^Version:\s*', '').Trim()
if ($version -notmatch '^\d+(\.\d+){1,2}$') { Stop-Release "Version in extension.yaml isn't like 0.2: '$version'" }
$tag = "v$version"
gh release view $tag -R $repo *> $null
if ($LASTEXITCODE -eq 0) { Stop-Release "$tag already exists: raise Version in extension.yaml first" }

& powershell -ExecutionPolicy Bypass -File "$PSScriptRoot\tests\run.ps1"  # builds the .pext and its .sha256, then tests
if ($LASTEXITCODE -ne 0) { Stop-Release "tests failed" }

$pext = Get-ChildItem dist -Filter "*_$($version -replace '\.', '_').pext" | Select-Object -First 1
if (-not $pext) { Stop-Release "no .pext for $version in dist" }
$hash = (Get-FileHash $pext.FullName -Algorithm SHA256).Hash
$shaFile = "$($pext.FullName).sha256"
if (-not (Test-Path $shaFile) -or -not (Get-Content $shaFile -Raw).StartsWith($hash)) { Stop-Release ".sha256 doesn't match the .pext" }

$notes = @"
Download ``$($pext.Name)`` and drag it onto Playnite.

**SHA-256:** ``$hash``

To check your download wasn't altered, in PowerShell:
``````
(Get-FileHash .\$($pext.Name) -Algorithm SHA256).Hash
``````
It must match the value above (also in the attached ``.sha256`` file).
"@
gh release create $tag $pext.FullName $shaFile -R $repo --target main --title "Where to Play (Cloud Gaming) $version" --notes $notes
if ($LASTEXITCODE -ne 0) { Stop-Release "gh release create failed" }

# What users download must be byte for byte what was built and tested.
$check = Join-Path $env:TEMP "release_check_$tag"
Remove-Item $check -Recurse -Force -ErrorAction SilentlyContinue
gh release download $tag -R $repo -p $pext.Name -D $check
$got = (Get-FileHash (Join-Path $check $pext.Name) -Algorithm SHA256).Hash
Remove-Item $check -Recurse -Force
if ($got -ne $hash) { Write-Host "WARNING: the uploaded .pext's checksum is $got, not $hash. Delete the release: gh release delete $tag -R $repo" -ForegroundColor Red; exit 1 }
Write-Host "Released $tag, SHA-256 $hash (uploaded file checked)" -ForegroundColor Green
