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

# Spicetify refuses to run elevated (its installer even asks whether to abort), so stop here with a clear way forward
$elevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($elevated) {
  Fail "This PowerShell window is running as administrator, and Spicetify won't work that way.`n     Open PowerShell normally (Start > type PowerShell > Enter, not 'Run as administrator') and paste the install line again."
}

# 1. Spotify desktop (Spicetify can't modify the Microsoft Store version)
$spotifyExe = Join-Path $env:APPDATA "Spotify\Spotify.exe"
if (-not (Test-Path $spotifyExe)) {
  if (Get-AppxPackage -Name "SpotifyAB.SpotifyMusic" -ErrorAction SilentlyContinue) {
    Warn "You have the Microsoft Store version of Spotify, which Spicetify can't modify."
    $a = if ($env:GAMERLYRICS_REPLACE_STORE) { "y" } else { Read-Host "     Replace it with the desktop version from spotify.com? You'll sign in to Spotify again. [Y/n]" }  # the setup wizard asks by itself
    if ($a -match '^\s*n') { Fail "Kept the Store version. Install Spotify from https://www.spotify.com/download/windows/ , then run this again." }
    Get-Process Spotify -ErrorAction SilentlyContinue | Stop-Process -Force
    Get-AppxPackage -Name "SpotifyAB.SpotifyMusic" | Remove-AppxPackage
    Ok "Store version removed"
  }
  Step "Installing Spotify (official installer from spotify.com)"
  $setup = Join-Path $env:TEMP "SpotifySetup.exe"
  Invoke-WebRequest "https://download.scdn.co/SpotifySetup.exe" -OutFile $setup -UseBasicParsing
  $sig = Get-AuthenticodeSignature $setup
  if ($sig.Status -ne "Valid" -or $sig.SignerCertificate.Subject -notmatch "O=Spotify AB") { Remove-Item $setup; Fail "The Spotify installer's signature didn't check out. Get Spotify from https://www.spotify.com/download/windows/ , then run this again." }
  Start-Process $setup "/silent"
  for ($i = 0; $i -lt 120 -and -not ((Test-Path $spotifyExe) -and (Test-Path (Join-Path $env:APPDATA "Spotify\prefs"))); $i++) { Start-Sleep 2 }
  if (-not (Test-Path $spotifyExe)) { Fail "Spotify didn't finish installing. Get it from https://www.spotify.com/download/windows/ , then run this again." }
  Ok "Spotify installed (sign in when it opens)"
} else { Ok "Spotify found" }

# 2. Spicetify
function Find-Spicetify {
  $c = Get-Command spicetify -ErrorAction SilentlyContinue
  if ($c) { return $c.Source }
  $p = Join-Path $env:LOCALAPPDATA "spicetify\spicetify.exe"
  if (Test-Path $p) { return $p }
}
# native tools may write to stderr; under 'Stop' PowerShell 5.1 would treat that as fatal
function Spice { $ErrorActionPreference = 'Continue'; & $spicetify @args 2>&1 | ForEach-Object { "$_" } }
$spicetify = Find-Spicetify
if (-not $spicetify) {
  Step "Installing Spicetify (official installer from spicetify.app)"
  # Gamer Lyrics loads Spicy Lyrics itself, so skip the installer's "also install Marketplace?" question
  $script = (Invoke-WebRequest "https://raw.githubusercontent.com/spicetify/cli/main/install.ps1" -UseBasicParsing).Content
  $script = $script -replace '(?s)#region Marketplace.*?#endregion Marketplace', ''
  & ([ScriptBlock]::Create($script))
  $env:PATH = [Environment]::GetEnvironmentVariable("PATH", "User") + ";" + $env:PATH
  $spicetify = Find-Spicetify
  if (-not $spicetify) { Fail "Spicetify install didn't finish. Install it from https://spicetify.app and run this again." }
  Ok "Spicetify installed"
} else {
  Step "Updating Spicetify"
  $out = Spice upgrade   # newer Spotify versions often need a newer Spicetify
  if ($LASTEXITCODE -ne 0) { Warn "Couldn't update Spicetify (continuing with $((Spice -v | Select-Object -Last 1)))" }
  Ok "Spicetify up to date ($((Spice -v | Select-Object -Last 1)))"
}

# 3. Stop a running copy, download, unpack
Get-Process GamerLyrics -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Step "Installing Gamer Lyrics"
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
$extLine = if (Test-Path $ini) { ((Get-Content $ini) -match '^\s*extensions\s*=') -join "" } else { "" }
if ($extLine -notmatch '(=|\|)\s*gamer-lyrics\.js') { Spice config extensions gamer-lyrics.js | Out-Null }

# Spicy Lyrics: its word-timed lyrics drive the karaoke. The loader skips itself when the Marketplace already
# loads Spicy, so only a manual spicy-lyrics.mjs install means "leave it alone" here.
if ($extLine -match 'spicy-lyrics\.mjs') { Ok "Spicy Lyrics already installed" }
else {
  Copy-Item (Join-Path $Dir "gamer-lyrics-spicy.js") (Join-Path $userData "Extensions\gamer-lyrics-spicy.js") -Force
  if ($extLine -notmatch 'gamer-lyrics-spicy\.js') { Spice config extensions gamer-lyrics-spicy.js | Out-Null }
  Ok "Spicy Lyrics added (word-by-word timing)"
}
Spice config expose_apis 1 | Out-Null

Step "Applying Spicetify (Spotify will restart)"
$backedUp = (Test-Path $ini) -and ((Get-Content $ini -Raw) -match '(?m)^\s*version\s*=\s*\S+')
$out = if ($backedUp) { Spice apply } else { Spice backup apply }
if ($LASTEXITCODE -ne 0 -or ($out -join "`n") -match 'error') {
  # Usually: Spotify updated since the last backup
  $out = Spice backup apply
  if ($LASTEXITCODE -ne 0 -or ($out -join "`n") -match 'error') {
    $out = Spice restore backup apply   # stale backup from an older Spotify
  }
  if ($LASTEXITCODE -ne 0 -or ($out -join "`n") -match 'error') {
    $out | ForEach-Object { Write-Host "     $_" -ForegroundColor DarkGray }
    Fail "Spicetify couldn't apply. Run 'spicetify restore backup apply' in a terminal, then run this installer again."
  }
}
Ok "Extension active in Spotify"

# 5. Autostart + Start menu shortcut, then launch
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if ($env:GAMERLYRICS_NOAUTOSTART) { Remove-ItemProperty $run -Name "GamerLyrics" -ErrorAction SilentlyContinue }
else { Set-ItemProperty $run -Name "GamerLyrics" -Value "`"$exe`""; Ok "Starts with Windows (turn off in Settings > Behavior)" }
$lnk = Join-Path ([Environment]::GetFolderPath("Programs")) "Gamer Lyrics.lnk"
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
$s.TargetPath = $exe; $s.WorkingDirectory = $Dir; $s.Description = "Faded lyrics overlay for gaming"; $s.Save()
Start-Process $exe

Write-Host ""
Write-Host "  Done! Play a song in Spotify and the lyrics fade in on your main screen." -ForegroundColor White
Write-Host "  First time with Spicy Lyrics? Click 'Approve and continue' in the window Spotify shows. That turns on word timing." -ForegroundColor Gray
Write-Host "  Double-click the Gamer Lyrics tray icon for settings   |   Ctrl+Alt+L  show/hide" -ForegroundColor Gray
Write-Host "  Games must run in borderless/windowed mode (exclusive fullscreen hides overlays)." -ForegroundColor DarkGray
Write-Host ""
}
