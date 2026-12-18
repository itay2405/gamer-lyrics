// Gamer Lyrics: starts Spicy Lyrics (https://github.com/Spikerko/spicy-lyrics), whose word-timed lyrics the overlay reads
// from Spicy's local cache. Does nothing when another copy will load it (Spicetify Marketplace or a manual install),
// so Spicy never runs twice. Loads the latest build from Spicy's CDN, exactly like Spicy's own manual loader.
if (typeof window !== "undefined") (function gamerLyricsSpicy() {
  const config = window.Spicetify && Spicetify.Config;
  if (!config || !config.extensions) return setTimeout(gamerLyricsSpicy, 100);
  if (spicyLoadedElsewhere(config, localStorage) || window._spicy_lyrics) return;
  import(`https://cdn.jsdelivr.net/gh/Spikerko/spicy-lyrics@main/builds/main/entrypoint.mjs?t=${Date.now()}`)
    .catch(e => console.warn("[Gamer Lyrics] couldn't load Spicy Lyrics", e));
})();

function spicyLoadedElsewhere(config, storage) {
  const spicy = s => /spicy-lyrics/i.test(String(s)) && !/gamer-lyrics/i.test(String(s));
  if ((config.extensions || []).some(spicy)) return true; // manual install (spicy-lyrics.mjs)
  if (!(config.custom_apps || []).includes("marketplace")) return false; // no Marketplace: its list isn't loaded
  try { return JSON.parse(storage.getItem("marketplace:installed-extensions") || "[]").some(spicy); }
  catch { return false; }
}

if (typeof module !== "undefined") module.exports = { spicyLoadedElsewhere };
