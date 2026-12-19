# Gamer Lyrics uninstaller.
#   irm https://github.com/itay2405/gamer-lyrics/releases/latest/download/uninstall.ps1 | iex
& {
$ErrorActionPreference = "Continue"
$Dir = Join-Path $env:LOCALAPPDATA "GamerLyrics"

Get-Process GamerLyrics -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "GamerLyrics" -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath("Programs")) "Gamer Lyrics.lnk") -ErrorAction SilentlyContinue

$spicetify = (Get-Command spicetify -ErrorAction SilentlyContinue).Source
if (-not $spicetify -and (Test-Path "$env:LOCALAPPDATA\spicetify\spicetify.exe")) { $spicetify = "$env:LOCALAPPDATA\spicetify\spicetify.exe" }
if ($spicetify) {
  $userData = (& $spicetify path userdata 2>$null | Select-Object -Last 1).Trim()
  & $spicetify config extensions gamer-lyrics.js- | Out-Null
  & $spicetify config extensions gamer-lyrics-spicy.js- | Out-Null
  if ($userData) { Remove-Item (Join-Path $userData "Extensions\gamer-lyrics.js"), (Join-Path $userData "Extensions\gamer-lyrics-spicy.js") -ErrorAction SilentlyContinue }
  & $spicetify apply | Out-Null
}
Start-Sleep -Milliseconds 500
if ($env:GAMERLYRICS_WIZARD) { Get-ChildItem $Dir -Exclude "unins*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }  # Windows' uninstaller is running from here and removes itself
else {
  Remove-Item $Dir -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GamerLyrics_is1" -Recurse -ErrorAction SilentlyContinue
  Remove-Item (Join-Path ([Environment]::GetFolderPath("Desktop")) "Gamer Lyrics.lnk") -ErrorAction SilentlyContinue
}
Remove-Item (Join-Path $env:APPDATA "GamerLyrics") -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "  Gamer Lyrics removed. Spicetify is left installed (the Spicy Lyrics we added is removed)." -ForegroundColor Green
}
