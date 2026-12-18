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
Remove-Item dist/pkg -Recurse
Get-ChildItem dist | Format-Table Name, Length
