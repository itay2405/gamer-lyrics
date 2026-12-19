// Gamer Lyrics — Spicetify extension. https://github.com/itay2405/gamer-lyrics
// Finds the best lyrics for the current song (word-synced when available), adds romanization and
// translation, and streams them to the Gamer Lyrics overlay app (GamerLyrics.exe) on this PC.
const GL_VERSION = "1.2.0";

// ============================================================================
// Pure helpers (unit-tested in extension/test.js)
// ============================================================================

/** "1:02.5" | "62.5" | "0:01:02.500" | "62.5s" -> ms */
function parseTime(s) {
  if (!s) return NaN;
  const parts = String(s).trim().replace(/s$/, "").split(":").map(Number);
  return Math.round(parts.reduce((acc, p) => acc * 60 + p, 0) * 1000);
}

const ENTITIES = { amp: "&", lt: "<", gt: ">", quot: '"', apos: "'" };
const decode = s => s.replace(/&(#x?[0-9a-f]+|\w+);/gi, (m, e) =>
  e[0] === "#" ? String.fromCodePoint(e[1].toLowerCase() === "x" ? parseInt(e.slice(2), 16) : +e.slice(1)) : ENTITIES[e] ?? m);

/** Tiny XML reader (TTML only needs elements, attributes and text). Returns the root element. */
function parseXml(xml) {
  const root = { name: "#root", attrs: {}, children: [] }, stack = [root];
  const re = /<!--[\s\S]*?-->|<\?[\s\S]*?\?>|<(\/?)([\w:.-]+)((?:\s+[\w:.-]+\s*=\s*(?:"[^"]*"|'[^']*'))*)\s*(\/?)>|([^<]+)/g;
  let m;
  while ((m = re.exec(xml))) {
    if (m[5] !== undefined) { stack[stack.length - 1].children.push(decode(m[5])); continue; }
    if (!m[2]) continue; // comment / processing instruction
    if (m[1]) { if (stack.length > 1) stack.pop(); continue; }
    const attrs = {};
    for (const a of m[3].matchAll(/([\w:.-]+)\s*=\s*(?:"([^"]*)"|'([^']*)')/g)) attrs[a[1]] = decode(a[2] ?? a[3]);
    const el = { name: m[2], attrs, children: [] };
    stack[stack.length - 1].children.push(el);
    if (!m[4]) stack.push(el);
  }
  return root;
}
const localName = n => n.split(":").pop();
const textOf = el => el.children.map(c => typeof c === "string" ? c : textOf(c)).join("");
function* walk(el) { yield el; for (const c of el.children) if (typeof c !== "string") yield* walk(c); }
const langMatches = (have, want) => !!want && !!have && have.toLowerCase().split("-")[0] === want.toLowerCase().split("-")[0];

/** Timed spans of an element -> words [{t, e, x}] (x keeps the following space, so words join back into the line). */
function spansToWords(el) {
  const words = [];
  for (const c of el.children) {
    if (typeof c === "string") { if (words.length && /^\s+$/.test(c)) words[words.length - 1].x += " "; continue; }
    if (localName(c.name) !== "span" || c.attrs["ttm:role"]) continue;
    const t = parseTime(c.attrs.begin), e = parseTime(c.attrs.end);
    if (isNaN(t)) continue;
    words.push({ t, e: isNaN(e) ? t : e, x: textOf(c).replace(/\s+/g, " ") });
  }
  return words;
}
const joinWords = w => w.map(x => x.x).join("").replace(/\s+/g, " ").trim();
const stripParens = s => s.replace(/^\s*[(（]\s*/, "").replace(/\s*[)）]\s*$/, "");

/**
 * Apple-style TTML (AMLL TTML DB, CC0) -> lines.
 * Line: { t, e, agent: "v1"|"v2"|"g", text, words|null, roman, trans, bg: {t,e,text,words,roman,trans}|null }
 */
function parseTtml(xml, wantLang) {
  const root = parseXml(xml);
  const agentType = {};
  for (const el of walk(root)) if (localName(el.name) === "agent") agentType[el.attrs["xml:id"]] = el.attrs.type;
  const persons = Object.keys(agentType).filter(k => agentType[k] !== "group");
  const agentOf = id => !id ? "v1" : agentType[id] === "group" ? "g" : persons.indexOf(id) % 2 === 1 ? "v2" : "v1";
  const lines = [];
  for (const p of walk(root)) {
    if (localName(p.name) !== "p") continue;
    const line = { t: parseTime(p.attrs.begin), e: parseTime(p.attrs.end), agent: agentOf(p.attrs["ttm:agent"]),
      text: "", words: null, roman: "", trans: "", bg: null };
    let words = spansToWords(p);
    for (const c of p.children) {
      if (typeof c === "string" || localName(c.name) !== "span") continue;
      const role = c.attrs["ttm:role"];
      if (role === "x-bg") {
        const bw = spansToWords(c);
        if (bw.length) { bw[0].x = stripParens(bw[0].x); bw[bw.length - 1].x = stripParens(bw[bw.length - 1].x); }
        let bgRoman = "", bgTrans = "";
        for (const s of c.children) if (typeof s !== "string") {
          if (s.attrs["ttm:role"] === "x-roman") bgRoman = textOf(s).trim();
          if (s.attrs["ttm:role"] === "x-translation" && langMatches(s.attrs["xml:lang"], wantLang)) bgTrans = textOf(s).trim();
        }
        if (bw.length) line.bg = { t: bw[0].t, e: bw[bw.length - 1].e, text: joinWords(bw), words: bw, roman: stripParens(bgRoman), trans: stripParens(bgTrans) };
      }
      if (role === "x-roman") line.roman = textOf(c).trim();
      if (role === "x-translation" && langMatches(c.attrs["xml:lang"], wantLang)) line.trans = textOf(c).trim();
    }
    if (!words.length) { // line-timed TTML: <p begin end>text</p>
      const text = p.children.filter(c => typeof c === "string").join("").trim();
      if (!text) continue;
      words = null; line.text = text;
    } else line.text = joinWords(words);
    if (isNaN(line.t)) line.t = words ? words[0].t : 0;
    if (isNaN(line.e)) line.e = words ? words[words.length - 1].e : line.t;
    line.words = words;
    lines.push(line);
  }
  return lines.sort((a, b) => a.t - b.t);
}

/** Line-synced sources have no end times: a line lasts until the next one (capped); "♪"/empty lines are gaps. */
function finishLineTimes(lines) {
  const out = [];
  lines.forEach((l, i) => {
    if (!l.text || /^[♪♫\s]*$/.test(l.text)) return; // instrumental marker
    if (!l.e || l.e <= l.t) {
      const next = lines[i + 1];
      const until = next ? next.t : l.t + 6000;
      const guess = l.words ? l.words[l.words.length - 1].e + 600 : l.t + 1200 + l.text.length * 180;
      l.e = Math.min(until, Math.max(guess, l.t + 1500), l.t + 12000);
    }
    out.push(l);
  });
  return out;
}

/** LRC (incl. enhanced LRC with <mm:ss.xx> word stamps) -> lines. */
function parseLrc(lrc) {
  const out = [];
  for (const row of lrc.split(/\r?\n/)) {
    const stamps = [...row.matchAll(/\[(\d+):(\d+(?:\.\d+)?)\]/g)];
    if (!stamps.length) continue;
    const body = row.replace(/\[[^\]]*\]/g, "");
    let words = null;
    const ws = [...body.matchAll(/<(\d+):(\d+(?:\.\d+)?)>([^<]*)/g)];
    if (ws.length) {
      words = ws.map(w => ({ t: Math.round((+w[1] * 60 + +w[2]) * 1000), e: 0, x: w[3] }));
      for (let i = 0; i < words.length; i++) words[i].e = i + 1 < words.length ? words[i + 1].t : words[i].t + 400;
      words = words.filter(w => w.x.trim() !== "");
      if (!words.length) words = null;
    }
    const text = (words ? joinWords(words) : body).trim();
    for (const s of stamps) out.push({ t: Math.round((+s[1] * 60 + +s[2]) * 1000), e: 0, agent: "v1", text, words, roman: "", trans: "", bg: null });
  }
  return finishLineTimes(out.sort((a, b) => a.t - b.t));
}

// Hebrew/Arabic lyrics are written without vowels, so they can't be romanized reliably: they stay as written.
const NEEDS_ROMAN = /[^\p{Script=Latin}\p{Script=Common}\p{Script=Inherited}\p{Script=Hebrew}\p{Script=Arabic}]/u;
const KANA = /[\p{Script=Hiragana}\p{Script=Katakana}]/u;
const HAN = /\p{Script=Han}/u;
const HANGUL = /\p{Script=Hangul}/u;
/** Decided per song, so kanji inside a Japanese song are not read as Chinese. */
function scriptKind(lines, language) {
  const all = lines.map(l => l.text + " " + (l.bg?.text || "")).join("\n");
  if (!NEEDS_ROMAN.test(all)) return null;
  if (language === "ja" || KANA.test(all)) return "ja";
  if (language === "ko" || HANGUL.test(all)) return "ko";
  if (/^zh/.test(language || "") || HAN.test(all)) return "zh";
  return "other";
}

/**
 * Which translations to show. Google's "detected language" is unreliable for mixed songs, so judge by the result:
 * mostly unchanged = the song is already in your language (null); otherwise lines that came back unchanged get none.
 */
function pickTranslations(texts, out) {
  const same = texts.map((t, k) => (out[k] || "").trim().toLowerCase() === t.trim().toLowerCase());
  if (same.filter(Boolean).length >= texts.length * 0.6) return null;
  return texts.map((t, k) => same[k] ? "" : (out[k] || "").trim());
}

/** Track length in ms from the player item (getDuration() can still be the previous track's right at a song change). */
const trackDuration = item => +(item?.duration?.milliseconds || item?.metadata?.duration || 0);

/** LRCLIB search results -> the synced one closest in length (within 8 s when the length is known). */
function pickLrclib(results, durSec) {
  const synced = (results || []).filter(x => x?.syncedLyrics);
  if (!durSec) return synced[0] || null;
  const best = synced.reduce((a, x) => !a || Math.abs(x.duration - durSec) < Math.abs(a.duration - durSec) ? x : a, null);
  return best && Math.abs(best.duration - durSec) <= 2 ? best : null; // another cut of the song means other timing
}

/** Google's response for a batch -> translated lines (null if the line count doesn't line up). */
function splitTranslation(json, count) {
  const text = (json?.[0] || []).map(seg => seg?.[0] || "").join("");
  const lines = text.split("\n").map(s => s.trim());
  if (lines.length === count + 1 && lines[lines.length - 1] === "") lines.pop();
  return lines.length === count ? lines : null;
}

// ============================================================================
// Romanization / translation (libraries load from jsDelivr only when enabled)
// ============================================================================
const CDN = "https://cdn.jsdelivr.net/npm/";
const romanizers = {};
const loadScript = src => new Promise((ok, fail) => {
  const s = document.createElement("script"); s.src = src; s.onload = ok; s.onerror = () => fail(new Error("load " + src));
  document.head.appendChild(s);
});
function romanizer(kind) {
  return romanizers[kind] ??= (async () => {
    if (kind === "ja") {
      await loadScript(CDN + "kuroshiro@1.2.0/dist/kuroshiro.min.js");
      await loadScript(CDN + "kuroshiro-analyzer-kuromoji@1.1.0/dist/kuroshiro-analyzer-kuromoji.min.js");
      const K = window.Kuroshiro.default || window.Kuroshiro, A = window.KuromojiAnalyzer.default || window.KuromojiAnalyzer;
      const k = new K();
      await k.init(new A({ dictPath: CDN + "kuromoji@0.1.2/dict/" }));
      return t => k.convert(t, { to: "romaji", mode: "spaced", romajiSystem: "hepburn" });
    }
    if (kind === "ko") {
      await loadScript(CDN + "aromanize@0.1.5/aromanize.js"); // its ESM build crashes (needs document.currentScript)
      return t => window.Aromanize.hangulToLatin(t); // Revised Romanization incl. sound changes
    }
    if (kind === "zh") {
      await loadScript(CDN + "opencc-js@1.4.2/dist/umd/t2cn.js"); // pinyin-pro misreads some traditional characters
      const { pinyin, customPinyin } = await import(CDN + "pinyin-pro@3.27.0/+esm");
      customPinyin({ "妳": "nǐ" });
      const toSimplified = window.OpenCC.Converter({ from: "tw", to: "cn" });
      return t => pinyin(toSimplified(t), { nonZh: "consecutive" });
    }
    const { default: anyAscii } = await import(CDN + "any-ascii@0.3.2/+esm");
    return anyAscii;
  })().catch(e => { delete romanizers[kind]; throw e; }); // allow a retry on the next song
}
/**
 * Gives each word of a romanized line the time of the sung words it comes from. reach[i] = how many letters the first i+1
 * sung words take up once romanized (spaces don't count), so a reading is never tied to the wrong word.
 */
function timeRoman(words, roman, reach) {
  const size = s => s.replace(/\s/g, "").length;
  const parts = roman.split(/\s+/).filter(Boolean), total = size(roman), last = reach[reach.length - 1];
  if (!parts.length || !words?.length || reach.length !== words.length || !last) return null;
  const ends = [];
  reach.forEach((n, i) => ends.push(i === words.length - 1 ? total : Math.min(total, Math.max(ends[i - 1] || 0, n * total / last))));
  const at = (pos, i) => { const lo = ends[i - 1] || 0, w = words[i]; return Math.round(w.t + (w.e - w.t) * (pos - lo) / (ends[i] - lo || 1)); };
  let pos = 0;
  return parts.map((x, k) => {
    const from = pos; pos += size(x);
    const t = at(from, ends.findIndex(e => e > from + 1e-6)), e = at(pos, ends.findIndex(e => e >= pos - 1e-6));
    return { t, e: Math.max(e, t + 1), x: k + 1 < parts.length ? x + " " : x };
  });
}
const tidy = s => String(s).replace(/\s+/g, " ").replace(/\s+([,.!?'’)])/g, "$1").replace(/([(])\s+/g, "$1").trim();

async function romanizeSong(song) {
  const kind = scriptKind(song.lines, song.lang);
  if (!kind) return;
  let loaded;
  const r = async t => tidy(await (loaded ??= await romanizer(kind))(t)); // the dictionary loads only if a line needs it
  for (const l of song.lines.flatMap(l => l.bg ? [l, l.bg] : [l])) {
    if (!NEEDS_ROMAN.test(l.text)) continue;
    if (!l.roman) l.roman = await r(l.text);
    if (!l.words || l.romanWords || !l.roman) continue;
    const reach = [];
    for (let i = 1; i <= l.words.length; i++) reach.push((await r(joinWords(l.words.slice(0, i)))).replace(/\s/g, "").length);
    l.romanWords = timeRoman(l.words, l.roman, reach);
  }
}

async function translateTexts(texts, target) {
  const out = new Array(texts.length).fill("");
  const call = async q => (await fetch(`https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=${encodeURIComponent(target)}&dt=t&q=${encodeURIComponent(q)}`)).json();
  for (let i = 0; i < texts.length;) {
    let j = i, len = 0;
    while (j < texts.length && (j === i || len + texts[j].length < 1800)) len += texts[j++].length + 1;
    const chunk = texts.slice(i, j);
    const json = await call(chunk.join("\n"));
    let lines = splitTranslation(json, chunk.length);
    if (!lines) { lines = []; for (const t of chunk) lines.push(splitTranslation(await call(t), 1)?.[0] || ""); } // Google merged lines
    lines.forEach((l, k) => out[i + k] = l);
    i = j;
  }
  return { out };
}

async function translateSong(song, target) {
  const items = [];
  for (const l of song.lines) {
    if (!l.trans) items.push([l, l.text]);
    if (l.bg && !l.bg.trans) items.push([l.bg, l.bg.text]);
  }
  if (!items.length) return;
  const { out } = await translateTexts(items.map(x => x[1]), target);
  const picked = pickTranslations(items.map(x => x[1]), out);
  if (picked) items.forEach(([obj], k) => obj.trans = picked[k]);
}

/**
 * Lyrics Spicy Lyrics already loaded (its local cache, times in seconds) -> our lines (ms).
 * "Syllable" lyrics carry real word/syllable timing; a syllable joins the next one when IsPartOfWord is set.
 */
function fromSpicy(d) {
  const ms = x => Math.round(x * 1000);
  const words = syl => syl.filter(x => x.Text?.trim()).map((x, i, a) => ({ t: ms(x.StartTime), e: ms(x.EndTime), x: x.Text + (x.IsPartOfWord || i === a.length - 1 ? "" : " ") }));
  const roman = syl => { // Spicy's own pronunciation, syllable by syllable
    if (!syl.some(x => x.TransliteratedText)) return { roman: "", romanWords: null };
    const w = words(syl.map(x => ({ ...x, Text: x.TransliteratedText ?? x.Text, IsPartOfWord: x.TransliteratedIsPartOfWord ?? x.IsPartOfWord })));
    return { roman: tidy(joinWords(w)), romanWords: w };
  };
  if (d?.Type === "Syllable" && Array.isArray(d.Content)) return d.Content.filter(l => l.Lead?.Syllables?.some(x => x.Text?.trim())).map(l => {
    const w = words(l.Lead.Syllables);
    const bgSyl = (l.Background || []).flatMap(b => b.Syllables || []);
    const bw = bgSyl.length ? words(bgSyl) : null;
    if (bw) { bw[0].x = stripParens(bw[0].x); bw[bw.length - 1].x = stripParens(bw[bw.length - 1].x); }
    return { t: ms(l.Lead.StartTime), e: ms(l.Lead.EndTime), agent: l.OppositeAligned ? "v2" : "v1", text: joinWords(w), words: w,
      ...roman(l.Lead.Syllables), trans: "", bg: bw?.length ? { t: bw[0].t, e: bw[bw.length - 1].e, text: joinWords(bw), words: bw, roman: "", trans: "" } : null };
  });
  if (d?.Type === "Line" && Array.isArray(d.Content)) return finishLineTimes(d.Content.filter(l => l.Text?.trim()).map(l => ({
    t: ms(l.StartTime), e: ms(l.EndTime), agent: l.OppositeAligned ? "v2" : "v1", text: l.Text.trim(), words: null,
    roman: (l.TransliteratedText || "").trim(), trans: "", bg: null })));
  return null;
}

/**
 * What Spicy Lyrics is doing, so the app can say why word timing is missing: "on", "terms" (its Terms / Privacy dialog waits
 * for approval: first run, or after Spicy updates them), "check" (its "confirm you're human" card needs a click), "off", "" = too early to tell.
 */
function spicyStatus(g, doc, ageMs) {
  if (doc.querySelector(".ClientCheckCard.Open:not(.Waiting)")) return "check";
  if (g && "fullscreen" in g) return "on"; // set once its terms gate has passed
  if (doc.querySelector('.sl-notice-host [class^="sl-legal"]')) return "terms";
  if (ageMs < 20000) return "";            // still loading from the CDN
  return g ? "terms" : "off";
}

if (typeof module !== "undefined") module.exports = { timeRoman, spicyStatus, fromSpicy, parseTime, parseXml, parseTtml, parseLrc, finishLineTimes, scriptKind, splitTranslation, pickTranslations, pickLrclib };
else (function gamerLyrics() {
  // Spicetify.Player never initializes when Spotify starts hidden (minimized to tray): read the player itself
  const api = () => window.Spicetify?.Player?.origin || window.Spicetify?.Platform?.PlayerAPI;
  if (!api()?._state || !window.Spicetify.CosmosAsync) return setTimeout(gamerLyrics, 300);
  const player = () => { // same math as Spicetify.Player.getProgress
    const st = api()?._state;
    if (!st) return null;
    return { item: st.item, playing: !st.isPaused, pos: (st.isPaused ? 0 : Date.now() - st.timestamp) + (+st.positionAsOfTimestamp || 0), dur: +st.duration || 0 };
  };
  const started = Date.now();
  const spicyState = () => spicyStatus(window._spicy_lyrics, document, Date.now() - started);
  const OVERLAY = "http://localhost:61337/";
  const SPICY_CACHE = "SpicyLyrics_LyricsStore_g1";
  let song = { lines: [], source: "none", rev: 0 }, rev = 1;
  let settings = { romanize: false, translate: "" }, have = -1, busy = false;
  const bump = s => { if (s === song) s.rev = ++rev; };

  // ---- sources -------------------------------------------------------------
  async function amll(id) { // community word-synced lyrics (CC0): karaoke, duets, background vocals
    for (const base of ["https://cdn.jsdelivr.net/gh/amll-dev/amll-ttml-db@main", "https://raw.githubusercontent.com/amll-dev/amll-ttml-db/main"]) {
      try {
        const r = await fetch(`${base}/spotify-lyrics/${id}.ttml`);
        if (r.status === 404) return null;
        if (!r.ok) continue;
        const lines = parseTtml(await r.text(), settings.translate);
        return lines.length ? { source: "amll", timing: lines.some(l => l.words) ? "word" : "line", lines } : null;
      } catch {}
    }
    return null;
  }
  const waiters = []; // sleep() is woken by the heartbeat: plain page timers crawl once Spotify sits behind a game
  const sleep = ms => new Promise(r => waiters.push([Date.now() + ms, r]));
  let sidebarOurs = false; // we opened Spotify's Now Playing sidebar (and close it again)
  const closeSidebar = () => { if (sidebarOurs && spicyState() !== "check") { // never close it on someone answering Spicy's check
    npvButton("Hide Now Playing view")?.click(); sidebarOurs = false; } };
  const npvButton = label => document.querySelector(`button[aria-label="${label}"]`);
  const spicyHas = async id => { try { return !!(await (await caches.open(SPICY_CACHE)).match("/" + id)); } catch { return true; } }; // "no lyrics" answers are cached too
  async function spicy(id) { // what Spicy Lyrics (if installed) already loaded for this track: real word timing for most songs
    try {
      if (!window.caches || !(await caches.has(SPICY_CACHE))) return null;
      const r = await (await caches.open(SPICY_CACHE)).match("/" + id);
      const c = r && await r.json();
      if (!c?.Content) return null; // expired entries are fine: timing doesn't go stale, and Spicy refreshes them on play
      const lines = fromSpicy(c.Content);
      return lines?.length ? { source: "spicy", timing: lines.some(l => l.words) ? "word" : "line", lines } : null;
    } catch { return null; }
  }
  async function spotify(id) {
    try {
      const l = (await Spicetify.CosmosAsync.get(
        `https://spclient.wg.spotify.com/color-lyrics/v2/track/${id}?format=json&vocalRemoval=false&market=from_token`))?.lyrics;
      if (l?.syncType === "LINE_SYNCED" || l?.syncType === "SYLLABLE_SYNCED")
        return { source: "spotify", timing: "line", lang: l.language, lines: finishLineTimes(l.lines.map(x => ({
          t: +x.startTimeMs, e: +x.endTimeMs || 0, agent: "v1", text: x.words.trim(), words: null,
          roman: (x.transliteratedWords || "").trim(), trans: "", bg: null }))) };
      if (l?.lines?.length) return { source: "unsynced", timing: "none", lines: [] };
    } catch {} // 404 = Spotify has no lyrics for this track
    return null;
  }
  async function lrclib(m, durMs) {
    const get = async (path, q) => {
      const r = await fetch(`https://lrclib.net/api/${path}?` + new URLSearchParams(q), { headers: { "Lrclib-Client": "GamerLyrics " + GL_VERSION } });
      return r.ok ? r.json() : null;
    };
    try {
      const dur = Math.round(durMs / 1000);
      // exact match first (needs the right duration), then the closest synced search result
      let synced = dur > 0 && (await get("get", { track_name: m.title, artist_name: m.artist_name, album_name: m.album_title, duration: dur }))?.syncedLyrics;
      if (!synced) synced = pickLrclib(await get("search", { track_name: m.title, artist_name: m.artist_name }), dur)?.syncedLyrics;
      if (synced) { const lines = parseLrc(synced); return { source: "lrclib", timing: lines.some(l => l.words) ? "word" : "line", lines }; }
    } catch {}
    return null;
  }
  async function findLyrics(id, m, durMs) {
    const a = await amll(id);
    if (a) return a;
    const sp = await spotify(id);
    if (sp?.lines.length) return sp;
    return (await lrclib(m, durMs)) || sp;
  }
  async function albumColor(item) {
    try {
      const image = item.images?.[0]?.url || item.metadata?.image_url;
      const r = await Spicetify.GraphQL.Request(Spicetify.GraphQL.Definitions.fetchExtractedColors, { imageUris: [image] });
      const hex = r?.data?.extractedColors?.[0]?.colorLight?.hex;
      if (hex) return hex;
    } catch {}
    try { const c = await Spicetify.colorExtractor(item.uri); return c?.LIGHT_VIBRANT || c?.VIBRANT || null; } catch { return null; }
  }

  // ---- romanization / translation (re-run when settings change) ---------------
  function extras(s) {
    if (!s.lines.length) return;
    if (settings.romanize && !s.romanDone && !s.romanBusy) {
      s.romanBusy = true;
      const lines = s.lines;
      romanizeSong(s).then(() => { if (s.lines === lines) s.romanDone = true; bump(s); }, e => console.warn("[Gamer Lyrics] romanization failed", e))
        .finally(() => { s.romanBusy = false; if (s.lines !== lines) extras(s); });
    }
    if (settings.translate && s.transLang !== settings.translate && !s.transBusy) {
      const target = settings.translate;
      s.transBusy = true;
      if (s.transLang) { for (const l of s.lines) { l.trans = ""; if (l.bg) l.bg.trans = ""; } bump(s); }
      const lines = s.lines;
      translateSong(s, target).then(() => { if (s.lines === lines) s.transLang = target; bump(s); }, e => console.warn("[Gamer Lyrics] translation failed", e))
        .finally(() => { s.transBusy = false; if (settings.translate !== target || s.lines !== lines) extras(s); });
    }
  }

  async function load() {
    const item = player()?.item, uri = item?.uri, m = item?.metadata || {};
    closeSidebar(); // reopened below if the new song needs it too
    const s = song = { uri, lines: [], source: "loading", timing: "none", title: m.title || item?.name || "",
      artist: m.artist_name || item?.artists?.[0]?.name || "", album: m.album_title || "", color: null, image: imageUrl(item), rev: ++rev };
    if (uri?.startsWith("spotify:local:")) { // your own files: LRCLIB by title and artist
      const found = await lrclib(m, trackDuration(item));
      if (s === song) { Object.assign(s, found || { source: "none" }); bump(s); extras(s); }
      return;
    }
    if (!uri?.startsWith("spotify:track:")) { s.source = "none"; bump(s); return; } // ads, podcasts, nothing playing
    const id = uri.split(":")[2];
    albumColor(item).then(color => { if (s === song && color) { s.color = color; bump(s); } });
    const use = found => {
      Object.assign(s, found, { romanDone: false, transLang: undefined });
      if (s.source === "amll" && settings.translate && s.lines.some(l => l.trans)) s.transLang = settings.translate;
      bump(s); extras(s);
    };
    const cached = await spicy(id);
    if (s !== song) return;
    if (cached?.timing === "word") return use(cached);
    // Spicy Lyrics fetches on song change, but only while its lyrics are on screen (its page or the Now Playing
    // sidebar card): with both closed, briefly open the sidebar so it loads this song, then close it again
    (async () => {
      try {
        for (let i = 0; i < 60 && s === song && s.timing !== "word"; i++) {
          await sleep(i < 20 ? 500 : 1500); // ~70 s: Spicy's API sometimes takes 25 s+
          const sp = await spicy(id);
          if (sp && s === song && (sp.timing === "word" || !s.lines.length) && s.timing !== "word") return use(sp);
          const show = npvButton("Show Now Playing view");
          if (i === 2 && show && !sp && spicyState() === "on" && !document.querySelector(".LyricsContainer .LyricsContent") && !(await spicyHas(id))) {
            show.click(); sidebarOurs = true;
          }
          if (sidebarOurs && await spicyHas(id)) closeSidebar(); // Spicy answered (lyrics or "none"); next pass picks them up
        }
      } finally {
        if (s === song) closeSidebar();
      }
    })();
    const found = (await findLyrics(id, m, trackDuration(item))) || cached;
    if (s !== song || s.source === "spicy") return; // skipped meanwhile, or Spicy's lyrics already arrived
    use(found || { source: "none", timing: "none" });
  }
  function imageUrl(item) {
    const u = item?.images?.[0]?.url || item?.metadata?.image_large_url || item?.metadata?.image_url || "";
    return u.startsWith("spotify:image:") ? "https://i.scdn.co/image/" + u.split(":")[2] : u.startsWith("https://") ? u : "";
  }
  window.GamerLyrics = { version: GL_VERSION, song: () => song, settings: () => settings, reload: load, romanizer, spicy: spicyState }; // for troubleshooting
  load();

  const payload = () => ({ track: song.uri || "", title: song.title, artist: song.artist, album: song.album, color: song.color, image: song.image,
    source: song.source, timing: song.timing,
    lines: song.lines.map(l => ({ t: l.t, e: l.e, agent: l.agent, text: l.text, words: l.words, roman: l.roman, romanWords: l.romanWords, trans: l.trans, bg: l.bg })) });

  // Chromium throttles page timers to ~once a minute once Spotify has been hidden (behind a game) for 5 minutes.
  // A worker's timer isn't throttled that way, so it drives the heartbeat; plain setInterval if workers are blocked.
  function every(ms, fn) {
    let fallback = false;
    const plain = () => { if (!fallback) { fallback = true; setInterval(fn, ms); } };
    try {
      const w = new Worker(URL.createObjectURL(new Blob([`setInterval(() => postMessage(0), ${ms})`], { type: "text/javascript" })));
      w.onmessage = fn; w.onerror = plain;
      window.GamerLyrics.ticker = () => fallback ? "interval" : "worker";
    } catch { plain(); }
  }
  try { Spicetify.Player.addEventListener("onplaypause", () => setTimeout(beat)); } catch {} // pauses reach the overlay right away

  async function beat() {
    for (let k = waiters.length; k--;) if (waiters[k][0] <= Date.now()) waiters.splice(k, 1)[0][1]();
    if (busy) return;
    busy = true;
    try {
      const p = player();
      if ((p?.item?.uri || undefined) !== song.uri) load(); // song changed (polling works even when Spicetify's events don't)
      const msg = { v: GL_VERSION, track: song.uri || "", rev: song.rev, pos: Math.round(p?.pos || 0), playing: !!p?.playing && !!song.uri,
        dur: Math.round(p?.dur || 0), spicy: spicyState() };
      if (have !== song.rev) msg.song = payload(); // full lyrics only when the overlay doesn't have this version yet
      const r = await fetch(OVERLAY, { method: "POST", body: JSON.stringify(msg) });
      if (r.ok) {
        const s = await r.json();
        have = s.have;
        const changed = !!s.romanize !== settings.romanize || (s.translate || "") !== settings.translate;
        settings = { romanize: !!s.romanize, translate: s.translate || "" };
        if (changed) extras(song);
      }
    } catch { have = -1; } // overlay app not running: resend the song when it comes back
    finally { busy = false; }
  }
  every(100, beat);
})();
