// End-to-end check against a real Spotify started with --remote-debugging-port=9222 and the installed GamerLyrics.exe.
// Plays a few songs MUTED, checks what the overlay holds, then restores volume, the previous track and the user's settings.
// Run: node tools/e2e.mjs
import { readFileSync, writeFileSync, existsSync, copyFileSync, unlinkSync } from "node:fs";
import { execSync, spawn } from "node:child_process";
import { createRequire } from "node:module";
const { parseTtml } = createRequire(import.meta.url)("../extension/gamer-lyrics.js");

const exe = `${process.env.LOCALAPPDATA}\\GamerLyrics\\GamerLyrics.exe`;
const settingsFile = `${process.env.APPDATA}\\GamerLyrics\\settings.json`;
const backup = settingsFile + ".e2e-backup";
const sleep = ms => new Promise(r => setTimeout(r, ms));
function restartApp(settings) {
  try { execSync("taskkill /im GamerLyrics.exe /f", { stdio: "ignore" }); } catch { }
  if (settings) writeFileSync(settingsFile, JSON.stringify(settings));
  spawn(exe, [], { detached: true, stdio: "ignore" }).unref();
}

const targets = await (await fetch("http://127.0.0.1:9222/json")).json();
const page = targets.find(t => t.type === "page" && t.url.startsWith("https://xpui.app.spotify.com"));
const ws = new WebSocket(page.webSocketDebuggerUrl);
await new Promise(r => ws.addEventListener("open", r, { once: true }));
let id = 0; const pending = new Map();
ws.addEventListener("message", e => { const m = JSON.parse(e.data); pending.get(m.id)?.(m); pending.delete(m.id); });
async function ev(expr) {
  const m = await new Promise(r => { pending.set(++id, r); ws.send(JSON.stringify({ id, method: "Runtime.evaluate", params: { expression: expr, awaitPromise: true, returnByValue: true } })); });
  if (m.result?.exceptionDetails) throw new Error(m.result.exceptionDetails.exception?.description || "eval failed");
  return m.result.result.value;
}
const state = async () => (await fetch("http://localhost:61337/state")).json();
let fails = 0;
const check = (ok, what) => { console.log((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; };
const search = q => ev(`Spicetify.GraphQL.Request(Spicetify.GraphQL.Definitions.searchModalResults, { searchTerm: ${JSON.stringify(q)},
  offset: 0, limit: 3, numberOfTopResults: 3, includeAudiobooks: false, includeArtistHasConcertsField: false, includePreReleases: false,
  includeLocalConcertsField: false, includeAuthors: false }).then(r => JSON.stringify(r).match(/spotify:track:[A-Za-z0-9]{22}/)[0])`);
const needsRoman = s => /[^\p{Script=Latin}\p{Script=Common}\p{Script=Inherited}]/u.test(s || "");
const latin = s => /^[\x20-\x7E\u00C0-\u024F\u1E00-\u1EFF\u2018-\u201D]+$/.test(s || "");

const before = await ev(`({ uri: Spicetify.Player.data?.item?.uri, pos: Spicetify.Player.getProgress(), vol: Spicetify.Player.getVolume(), playing: Spicetify.Player.isPlaying() })`);
const hadSettings = existsSync(settingsFile);
if (hadSettings) copyFileSync(settingsFile, backup);
const user = hadSettings ? JSON.parse(readFileSync(settingsFile, "utf8")) : {};
await ev(`Spicetify.Player.setVolume(0)`);
await sleep(300);
check(await ev(`Spicetify.Player.getVolume()`) === 0, "Spotify muted for the test");
restartApp({ ...user, Romanize: "below", Translate: "below", TranslateTo: "en", Welcomed: true, CheckUpdates: false });
await sleep(2500);

const songs = [
  { q: "Bohemian Rhapsody Queen", kind: "latin" },
  { q: "夜に駆ける YOASOBI", kind: "ja" },
  { q: "Blueming IU", kind: "ko" },
  { q: "晴天 周杰伦", kind: "zh" },
  { q: "Группа крови Кино", kind: "ru" },
  { q: "עומר אדם תל אביב", kind: "he", asWritten: true },
];
try {
  for (const song of songs) {
    const uri = await search(song.q);
    await ev(`Spicetify.Player.playUri(${JSON.stringify(uri)})`);
    // wait for lyrics + romanization + translation (the Japanese dictionary is ~12 MB on first use), at a line in the song's own script
    let st, a;
    const seeks = [75000, 30000, 50000, 100000, 130000];
    for (let i = 0; i < 60; i++) {
      await sleep(1000);
      if (i % 4 === 3 && seeks.length) await ev(`Spicetify.Player.seek(${seeks[0]})`);
      st = await state(); a = st.active?.[0] || {};
      if (i < 5 || st.track !== uri || st.source === "loading") continue;
      if (!["amll", "spotify", "lrclib"].includes(st.source)) break;
      if (!a.text) continue;
      if (song.kind === "latin" || song.asWritten) { if (song.kind === "latin" || a.trans) break; continue; }
      if (needsRoman(a.text) && a.roman && a.trans) break;
      if (!needsRoman(a.text) && i % 4 === 2) seeks.shift(); // a Latin/instrumental line here: try another spot
    }
    const expected = await ev(`Spicetify.CosmosAsync.get("https://spclient.wg.spotify.com/color-lyrics/v2/track/${uri.split(":")[2]}?format=json&vocalRemoval=false&market=from_token")
      .then(r => { const p = Spicetify.Player.getProgress() + 300; let t = ""; for (const l of r.lyrics.lines) if (+l.startTimeMs <= p) t = l.words.trim(); return t; }).catch(() => null)`);
    console.log(`      ${song.kind}: "${st.title}" by ${st.artist} | source=${st.source} timing=${st.timing} | color=${st.color}`);
    console.log(`      line : ${a.text}`);
    if (a.roman) console.log(`      roman: ${a.roman}`);
    if (a.trans) console.log(`      trans: ${a.trans}`);
    check(st.track === uri && st.playing, `${song.kind}: overlay follows the playing track`);
    check(["amll", "spotify", "lrclib"].includes(st.source), `${song.kind}: synced lyrics found (${st.source})`);
    const texts = [...st.active.map(l => l.text), st.next];
    if (expected !== null && st.source === "spotify") check(texts.includes(expected), `${song.kind}: line matches Spotify's lyric at the current time${texts.includes(expected) ? "" : ` (expected "${expected}", have ${JSON.stringify(texts)})`}`);
    if (song.asWritten) check(!a.roman, `${song.kind}: left as written (no vowel-less romanization)`);
    else if (song.kind !== "latin") check(needsRoman(a.text) && latin(a.roman), `${song.kind}: romanized to Latin script`);
    if (song.kind === "latin") check(!a.trans, `${song.kind}: English song is not translated into English`);
    else check(latin(a.trans) && a.trans !== a.roman, `${song.kind}: translated to English`);
    check(/^#[0-9A-F]{6}$/i.test(st.color || ""), `${song.kind}: album color extracted (${st.color})`);
  }

  // ---- word-synced karaoke + duet from the AMLL database ----
  for (const t of [{ id: "0VjIjW4GlUZAMYd2vXMi3b", name: "Blinding Lights" }, { id: "1dZutYKh4BtPlxbC81wV34", name: "Best of Wives and Best of Women", duet: true }]) {
    const lines = parseTtml(await (await fetch(`https://cdn.jsdelivr.net/gh/amll-dev/amll-ttml-db@main/spotify-lyrics/${t.id}.ttml`)).text(), "en");
    const longest = ls => ls.reduce((a, b) => b.e - b.t > a.e - a.t ? b : a);
    const target = longest(t.duet ? lines.filter(l => l.agent === "v2") : lines.slice(5, 25));
    await ev(`Spicetify.Player.playUri("spotify:track:${t.id}")`);
    let st;
    for (let i = 0; i < 20; i++) {
      await sleep(1000);
      if (i === 3) await ev(`Spicetify.Player.seek(${target.t + 300})`);
      st = await state();
      if (i > 3 && st.source === "amll" && st.active.some(l => l.text === target.text)) break;
    }
    const act = st.active.find(l => l.text === target.text);
    console.log(`      ${t.name}: source=${st.source} timing=${st.timing} duet=${st.duet} | ${JSON.stringify(st.active.map(l => [l.agent, l.text]))}`);
    check(st.source === "amll" && st.timing === "word", `${t.name}: word-synced karaoke lyrics from AMLL`);
    check(!!act && act.timed, `${t.name}: the line being sung is shown with word timing`);
    if (t.duet) check(st.duet && act?.agent === "v2", `${t.name}: duet detected, second singer's line tagged`);
    const png = Buffer.from(await (await fetch("http://localhost:61337/snapshot.png")).arrayBuffer());
    writeFileSync(`${process.env.TEMP}\\gl-e2e-${t.duet ? "duet" : "karaoke"}.png`, png);
  }

  await ev(`Spicetify.Player.pause()`);
  await sleep(1500);
  check((await state()).playing === false, "pause is reported (overlay hides)");
} finally {
  if (before.uri) { await ev(`Spicetify.Player.playUri(${JSON.stringify(before.uri)})`); await sleep(2500); await ev(`Spicetify.Player.seek(${before.pos})`); }
  if (!before.playing) await ev(`Spicetify.Player.pause()`);
  await sleep(500);
  await ev(`Spicetify.Player.setVolume(${before.vol})`);
  if (hadSettings) { copyFileSync(backup, settingsFile); unlinkSync(backup); } else if (existsSync(settingsFile)) unlinkSync(settingsFile);
  try { execSync("taskkill /im GamerLyrics.exe /f", { stdio: "ignore" }); } catch { }
  spawn(exe, [], { detached: true, stdio: "ignore" }).unref();
  console.log(`restored: ${before.uri} @ ${Math.round(before.pos / 1000)}s, volume ${before.vol}, ${before.playing ? "playing" : "paused"}; settings restored`);
  ws.close();
}
console.log(fails ? `${fails} FAILED` : "E2E ALL PASSED");
process.exitCode = fails ? 1 : 0;
