<p align="center">
  <img src="docs/banner.svg" alt="Gamer Lyrics — synced Spotify lyrics, faded over your game" width="100%">
</p>

<p align="center">
  <a href="https://github.com/itay2405/gamer-lyrics/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/itay2405/gamer-lyrics?style=for-the-badge&color=B1173B&labelColor=16111B"></a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-B1173B?style=for-the-badge&labelColor=16111B">
  <img alt="Spotify + Spicetify" src="https://img.shields.io/badge/Spotify-Spicetify-B1173B?style=for-the-badge&labelColor=16111B">
  <a href="LICENSE"><img alt="MIT" src="https://img.shields.io/badge/license-MIT-B1173B?style=for-the-badge&labelColor=16111B"></a>
</p>

<p align="center"><b>Sing along without leaving the game.</b><br>
Gamer Lyrics shows the lyrics of whatever Spotify is playing as a faint, click-through line over your screen.<br>
It stays on top of your game, never steals a click, and lights up word by word like karaoke.</p>

<p align="center"><img src="docs/karaoke.png" alt="Word-by-word karaoke over a game" width="92%"></p>

---

## ⚡ Install

<p align="center"><a href="https://github.com/itay2405/gamer-lyrics/releases/latest/download/GamerLyricsSetup.exe"><img alt="Download the installer" src="https://img.shields.io/badge/Download-GamerLyricsSetup.exe-B1173B?style=for-the-badge&labelColor=16111B"></a></p>

Open it, click through, and play a song. The lyrics fade in. 🎤

Windows may say *"Windows protected your PC"*, because the installer isn't signed with a paid certificate. Click **More info → Run anyway**, or use the line below instead.

**Prefer one line?** Press <kbd>Win</kbd>, type **PowerShell**, open it, paste this and press <kbd>Enter</kbd>:

```powershell
irm https://github.com/itay2405/gamer-lyrics/releases/latest/download/install.ps1 | iex
```

Both do the same. They install the Spotify desktop app if it's missing (the Microsoft Store version can't load extensions, so they offer to replace it) and [Spicetify](https://spicetify.app), or update it if you already have it. They add [Spicy Lyrics](https://github.com/Spikerko/spicy-lyrics) for word-by-word timing, unless you already have it from the Marketplace. Then they add the extension to Spotify, install the app, and start it with Windows. Nothing needs admin rights. The first time Spicy Lyrics runs, click **Approve and continue** in the window it shows in Spotify. It may ask again when its terms change, or ask for a quick human check. Gamer Lyrics notifies you when it's waiting for you; until then you get line timing.

> **Games:** play in **borderless / windowed fullscreen**. Exclusive fullscreen hides every overlay, from Discord's to this one. Most games call it *Borderless*, *Windowed Fullscreen* or *Fullscreen (Windowed)*.

---

## ✨ What you get

| | |
|---|---|
| 🎤 **Karaoke** | Words light up as they're sung, with Spicy Lyrics' look and motion — held notes even fill letter by letter. With [Spicy Lyrics](https://github.com/Spikerko/spicy-lyrics) installed, Gamer Lyrics uses the word-timed lyrics it already loaded, which covers most songs. Without it, word timing comes from the community [AMLL database](https://github.com/amll-dev/amll-ttml-db). Songs with only line timing light up a line at a time, like Spotify. |
| 👥 **Duets** | Each singer gets their own side, and lines sung together sit in the middle. The next line shows on its singer's side too, so you always know whose part is coming. |
| 🎶 **Backing vocals** | Ad-libs and background vocals appear in smaller italics under the main line. |
| ⏳ **Instrumental countdown** | Three dots fill up during long breaks, so the next line never catches you off guard. |
| 🔤 **Romanization** | Japanese (romaji), Korean, Chinese (pinyin), Russian and other Cyrillic, Greek, Thai… in Latin letters, under the lyrics or instead of them. It lights up word by word together with the lyrics. On by default. |
| 🌍 **Translation** | A separate switch: understand what you're singing, in 30+ languages. English is on by default. Songs already in your language are left alone. |
| 👻 **Built for games** | Faded, click-through and always on top. It hides when you pause and costs almost nothing while you play. |
| 🎛️ **Proper settings** | Font, size, weight, color (or match the album cover), opacity, position and display. Shadow, outline, glow and a dark backdrop panel, in any combination. 0–3 upcoming lines with their own size and brightness. Sizes adapt to your screen, from a small laptop to 4K. Drag the lyrics anywhere with your mouse. |
| 🌊 **Smooth lines** | The upcoming line glides up into place while the one you just sang drifts away. The line on screen never jumps around. |
| 🖱️ **Stays out of the way** | Lyrics fade when your mouse is over them. They can hide while Spotify is in front, or show only over fullscreen games. |
| 🩺 **Self-repairing** | Spotify updates switch Spicetify off. Gamer Lyrics notices, fixes it quietly once Spotify is closed, or offers a one-click fix. **Status & help** checks Spotify, Spicetify and Spicy Lyrics, with a fix button for each. |
| ⏱️ **Timing fixes** | Lyrics early or late? <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>←</kbd>/<kbd>→</kbd> nudges the current song, and the fix is remembered next time. There's also a global offset for Bluetooth delay. |
| 🎵 **Song info** | Title and artist when a song starts, or the whole time. Each one can be turned off. |
| 🔄 **Updates itself** | New versions download in the background, are checked against GitHub's checksum, and install while no song is playing. Your settings are kept, and the Spotify extension is updated too. Hover the tray icon for what's playing and where its lyrics came from. |

<p align="center">
  <img src="docs/duet.png" alt="Duet: each singer on their own side" width="49%">
  <img src="docs/languages.png" alt="Japanese with romanization and English translation" width="49%">
</p>

---

## 🎛️ Settings

**Double-click** the tray icon (next to the clock) to open settings. Everything applies instantly, and a live preview shows on your screen while the window is open. **Left-click** the icon to show or hide the lyrics. **Right-click** it for the quick menu.

<p align="center">
  <img src="docs/settings.png" alt="Settings window" width="66%">
  <img src="docs/menu.png" alt="Tray menu" width="22%">
</p>

| Page | What's in it |
|---|---|
| **Text** | Font (every installed font), size, weight, color or album color, opacity |
| **Effects** | Shadow, outline and glow, each with its own strength, plus a dark backdrop panel. Combine any of them. |
| **Position** | Drag on screen, height presets, alignment, display, fine-tuning, max width, line spacing |
| **Lines & song info** | 0–3 upcoming lines (size, brightness), the line you just sang, title/artist and when to show them, their size |
| **Karaoke** | Word highlight, unsung brightness, letter-by-letter on held notes, word motion (lift, grow, glow), line glide, backing vocals, duets, instrumental countdown, timing offset, per-song fixes |
| **Languages** | Romanization and translation (off / under / instead, each its own setting), target language, size of extra lines |
| **Behavior** | Master switch, start with Windows, when to step aside (paused, mouse over, Spotify in front, fullscreen only), hotkeys, repair after Spotify updates, updates, reset |
| **Status & help** | Live check of Spotify, Spicetify, the extension and Spicy Lyrics, with a fix button for each |

### ⌨️ Hotkeys (work inside games)

| Keys | Does |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>L</kbd> | Show / hide the lyrics |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>↑</kbd> / <kbd>↓</kbd> | More visible / more faded |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>→</kbd> / <kbd>←</kbd> | Lyrics earlier / later by 0.1 s (remembered for that song) |

---

## 🩸 Troubleshooting

<details>
<summary><b>No lyrics appear</b></summary>

- Is the tray icon there? If not, open **Gamer Lyrics** from the Start menu.
- Open **Settings → Status & help**. It checks Spotify, Spicetify, the extension and Spicy Lyrics, and has a fix button for anything that's off.
- *Switched off by a Spotify update*: click **Fix** there (Spotify restarts). It's also fixed for you the next time Spotify is closed.
- Still stuck? Run the install line again; it's safe to repeat.
- *No lyrics found for this song*: none of the sources have synced lyrics for that track.
</details>

<details>
<summary><b>The lyrics don't show over my game</b></summary>

Switch the game to **borderless** or **windowed fullscreen**. Exclusive fullscreen draws straight to the screen and hides all overlays. Also check that **Only over fullscreen games** (Settings → Behavior) isn't hiding them on purpose.
</details>

<details>
<summary><b>Lyrics are a bit early / late</b></summary>

While the song plays, press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>→</kbd> (earlier) or <kbd>←</kbd> (later). It's saved for that song. If every song is off (common with Bluetooth headphones), set **Offset for all songs** in Settings → Karaoke.
</details>

<details>
<summary><b>"Spotify from the Microsoft Store" message</b></summary>

The Store version can't run extensions. Run the installer (or the install line) again: it offers to replace it with the desktop version.
</details>

<details>
<summary><b>Hotkeys don't work</b></summary>

Another program may already use them. Turn off **Global hotkeys** in Settings → Behavior, or close the program that owns them.
</details>

<details>
<summary><b>Port 61337 is in use</b></summary>

Another program is using the local port the extension talks to. Close it and restart Gamer Lyrics. The tray balloon names the error.
</details>

---

## 🗑️ Uninstall

Installed with GamerLyricsSetup.exe? Use **Windows Settings → Apps → Gamer Lyrics → Uninstall**. Otherwise:

```powershell
irm https://github.com/itay2405/gamer-lyrics/releases/latest/download/uninstall.ps1 | iex
```

This removes the app, its settings, the startup entry and the Spotify extension. Spicetify itself stays (`spicetify restore` puts Spotify back to stock).

---

## 🔧 How it works

```
Spotify ── Spicetify extension (gamer-lyrics.js) ──► http://localhost:61337 ──► GamerLyrics.exe ──► overlay
            finds lyrics, romanizes, translates          (this PC only)            karaoke timing, tray, settings
```

- **The extension** runs inside Spotify. It looks for lyrics in this order: what Spicy Lyrics already loaded, if you use it (read from its local cache in Spotify, never from its server), then the AMLL TTML database (word-timed, duets, backing vocals), then Spotify's own synced lyrics, then [LRCLIB](https://lrclib.net). It romanizes and translates unless you turn that off. Every 100 ms it sends the playback position to the app (from a worker, so it keeps going while Spotify is hidden behind a game), and it sends the lyrics only when they change.
- **The app** (.NET Framework 4.8, already part of Windows 10/11, so there's nothing to install) keeps its own clock between reports, so the karaoke sweep is smooth. It draws a transparent, click-through window that re-asserts *always on top* every couple of seconds, because some games push themselves to the top.

**Privacy:** the app listens only on this PC (localhost), rejects every web page except Spotify's, and contacts GitHub only for updates (every few hours; turn off in Settings → Behavior). Lyrics are looked up from inside Spotify. Translation (on by default; turn off in Settings → Languages) sends each song's lyrics to Google Translate. No accounts, no analytics.

<details>
<summary><b>Build from source</b></summary>

Needs the .NET SDK 8 (it builds the .NET Framework 4.8 app), Node 18+ and Inno Setup 6.

```powershell
.\build.ps1                         # extension tests -> build -> self-test -> dist\ (zip and setup wizard)
$env:GAMERLYRICS_ZIP = "$PWD\dist\GamerLyrics.zip"; .\dist\install.ps1   # install your build
node tools\e2e.mjs                  # end-to-end against real Spotify (start it with --remote-debugging-port=9222; plays muted)
```

`GamerLyrics.exe --selftest <folder>` checks settings, the lyrics engine, overlay rendering, the tray menu and the settings window without touching your settings, and writes PNG renders.
</details>

---

## 💀 Credits

- Lyrics: [AMLL TTML Database](https://github.com/amll-dev/amll-ttml-db) (CC0), Spotify, [LRCLIB](https://lrclib.net), and your own [Spicy Lyrics](https://github.com/Spikerko/spicy-lyrics) cache when it's installed
- Romanization: [kuroshiro](https://github.com/hexenq/kuroshiro) + [kuromoji](https://github.com/takuyaa/kuromoji.js), [aromanize](https://github.com/fujaru/aromanize-js), [pinyin-pro](https://github.com/zh-lx/pinyin-pro) + [OpenCC](https://github.com/nk2028/opencc-js), [any-ascii](https://github.com/anyascii/anyascii)
- Runs on [Spicetify](https://spicetify.app)
- Inspired by the karaoke look of Apple Music and Spicy Lyrics. No code from them is used.

Not affiliated with Spotify. [MIT License](LICENSE).
