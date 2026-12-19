# Builds GamerLyrics.exe, runs all tests, and packs dist\GamerLyrics.zip (+ the scripts attached to a release).
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

node extension/test.js
if ($LASTEXITCODE) { throw "extension tests failed" }

Remove-Item build, dist -Recurse -Force -ErrorAction SilentlyContinue
dotnet build src -c Release -o build/app --nologo -v q
if ($LASTEXITCODE) { throw "build failed" }

$t = Join-Path $env:TEMP "gamerlyrics-selftest"
Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue
$p = Start-Process build/app/GamerLyrics.exe -ArgumentList "--selftest", "`"$t`"" -Wait -PassThru
Get-Content "$t/selftest.txt" -Encoding UTF8 | Where-Object { $_ -match "FAIL|PASSED" }
if ($p.ExitCode) { throw "self-test failed (see $t\selftest.txt)" }

New-Item -ItemType Directory dist/pkg -Force | Out-Null
Copy-Item build/app/GamerLyrics.exe, build/app/GamerLyrics.exe.config, extension/gamer-lyrics.js, extension/gamer-lyrics-spicy.js, LICENSE dist/pkg
Compress-Archive dist/pkg/* dist/GamerLyrics.zip -Force
Copy-Item install.ps1, uninstall.ps1 dist

# setup wizard (Inno Setup 6: winget install JRSoftware.InnoSetup)
$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 is missing: winget install JRSoftware.InnoSetup" }
& $iscc /Qp "/DVersion=$((Get-Item build/app/GamerLyrics.exe).VersionInfo.ProductVersion.Split('+')[0])" installer/GamerLyrics.iss
if ($LASTEXITCODE) { throw "setup build failed" }
Remove-Item dist/pkg -Recurse
Get-ChildItem dist | Format-Table Name, Length
