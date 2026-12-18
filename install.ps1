# Gamer Lyrics installer / updater.
#   irm https://github.com/itay2405/gamer-lyrics/releases/latest/download/install.ps1 | iex
# Installs to %LOCALAPPDATA%\GamerLyrics, adds the Spicetify extension, starts with Windows. No admin needed.
& {
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Repo = "itay2405/gamer-lyrics"
$Dir  = Join-Path $env:LOCALAPPDATA "GamerLyrics"
$Zip  = if ($env:GAMERLYRICS_ZIP) { $env:GAMERLYRICS_ZIP } else { "https://github.com/$Repo/releases/latest/download/GamerLyrics.zip" }

function Step($t) { Write-Host "  >  $t" -ForegroundColor Magenta }
function Ok($t)   { Write-Host "  OK $t" -ForegroundColor Green }
function Warn($t) { Write-Host "  !  $t" -ForegroundColor Yellow }
function Fail($t) { Write-Host "`n  X  $t`n" -ForegroundColor Red; throw "Gamer Lyrics install stopped." }

Write-Host ""
Write-Host "   GAMER LYRICS  " -ForegroundColor White -BackgroundColor DarkMagenta -NoNewline
Write-Host "  sing along without leaving the game" -ForegroundColor Gray
Write-Host ""

# 1. Spotify desktop (Spicetify can't modify the Microsoft Store version)
$spotifyExe = Join-Path $env:APPDATA "Spotify\Spotify.exe"
if (-not (Test-Path $spotifyExe)) {
  if (Get-AppxPackage -Name "SpotifyAB.SpotifyMusic" -ErrorAction SilentlyContinue) {
    Fail "You have the Microsoft Store version of Spotify, which Spicetify can't modify.`n     Uninstall it, install Spotify from https://www.spotify.com/download/windows/ , then run this again."
  }
  Fail "Spotify isn't installed. Get it from https://www.spotify.com/download/windows/ , open it once, then run this again."
}
Ok "Spotify found"

# 2. Spicetify
function Find-Spicetify {
  $c = Get-Command spicetify -ErrorAction SilentlyContinue
  if ($c) { return $c.Source }
  $p = Join-Path $env:LOCALAPPDATA "spicetify\spicetify.exe"
  if (Test-Path $p) { return $p }
}
$spicetify = Find-Spicetify
if (-not $spicetify) {
  Warn "Spicetify isn't installed. Gamer Lyrics needs it to read lyrics from Spotify."
  $a = Read-Host "     Install Spicetify now? (official installer from spicetify.app) [Y/n]"
  if ($a -match '^[nN]') { Fail "Spicetify is required. See https://spicetify.app" }
  Invoke-RestMethod "https://raw.githubusercontent.com/spicetify/cli/main/install.ps1" | Invoke-Expression
  $spicetify = Find-Spicetify
  if (-not $spicetify) { Fail "Spicetify install didn't finish. Install it from https://spicetify.app and run this again." }
}
Ok "Spicetify found"
# native tools may write to stderr; under 'Stop' PowerShell 5.1 would treat that as fatal
function Spice { $ErrorActionPreference = 'Continue'; & $spicetify @args 2>&1 | ForEach-Object { "$_" } }

# 3. Stop a running copy, download, unpack
Get-Process GamerLyrics -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Step "Downloading Gamer Lyrics"
$tmp = Join-Path $env:TEMP ("GamerLyrics-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $tmp | Out-Null
try {
  $zipFile = Join-Path $tmp "GamerLyrics.zip"
  if ($Zip -match '^https?://') { Invoke-WebRequest $Zip -OutFile $zipFile -UseBasicParsing } else { Copy-Item $Zip $zipFile }
  Expand-Archive $zipFile -DestinationPath (Join-Path $tmp "x") -Force
  New-Item -ItemType Directory $Dir -Force | Out-Null
  Copy-Item (Join-Path $tmp "x\*") $Dir -Recurse -Force
} finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
$exe = Join-Path $Dir "GamerLyrics.exe"
if (-not (Test-Path $exe)) { Fail "Download looks broken (GamerLyrics.exe missing). Try again." }
Ok "Installed to $Dir"

# 4. Spicetify extension
Step "Adding the Spicetify extension"
$userData = (Spice path userdata | Select-Object -Last 1).Trim()
if (-not $userData -or -not (Test-Path $userData)) { $userData = Join-Path $env:APPDATA "spicetify" }
New-Item -ItemType Directory (Join-Path $userData "Extensions") -Force | Out-Null
Copy-Item (Join-Path $Dir "gamer-lyrics.js") (Join-Path $userData "Extensions\gamer-lyrics.js") -Force
$ini = Join-Path $userData "config-xpui.ini"
$listed = (Test-Path $ini) -and ((Get-Content $ini -Raw) -match '(?m)^\s*extensions\s*=.*gamer-lyrics\.js')
if (-not $listed) { Spice config extensions gamer-lyrics.js | Out-Null }
Spice config expose_apis 1 | Out-Null

Step "Applying Spicetify (Spotify will restart)"
$backedUp = (Test-Path $ini) -and ((Get-Content $ini -Raw) -match '(?m)^\s*version\s*=\s*\S+')
$out = if ($backedUp) { Spice apply } else { Spice backup apply }
if ($LASTEXITCODE -ne 0 -or ($out -join "`n") -match 'error') {
  # Usually: Spotify updated since the last backup
  $out = Spice backup apply
  if ($LASTEXITCODE -ne 0 -or ($out -join "`n") -match 'error') {
    $out | ForEach-Object { Write-Host "     $_" -ForegroundColor DarkGray }
    Fail "Spicetify couldn't apply. Run 'spicetify restore backup apply' in a terminal, then run this installer again."
  }
}
Ok "Extension active in Spotify"

# 5. Autostart + Start menu shortcut, then launch
Set-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "GamerLyrics" -Value "`"$exe`""
$lnk = Join-Path ([Environment]::GetFolderPath("Programs")) "Gamer Lyrics.lnk"
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
$s.TargetPath = $exe; $s.WorkingDirectory = $Dir; $s.Description = "Faded lyrics overlay for gaming"; $s.Save()
Start-Process $exe
Ok "Starts with Windows (turn off in Settings > Behavior)"

Write-Host ""
Write-Host "  Done! Play a song in Spotify and the lyrics fade in on your main screen." -ForegroundColor White
Write-Host "  Double-click the Gamer Lyrics tray icon for settings   |   Ctrl+Alt+L  show/hide" -ForegroundColor Gray
Write-Host "  Games must run in borderless/windowed mode (exclusive fullscreen hides overlays)." -ForegroundColor DarkGray
Write-Host ""
}
