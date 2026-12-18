// Run: node extension/test.js
const assert = require("assert");
const { parseTime, parseTtml, parseLrc, scriptKind, splitTranslation, pickTranslations, pickLrclib } = require("./gamer-lyrics.js");

// ---- time ----
assert.strictEqual(parseTime("27.173"), 27173);
assert.strictEqual(parseTime("1:02.5"), 62500);
assert.strictEqual(parseTime("0:01:02.500"), 62500);
assert.strictEqual(parseTime("3.2s"), 3200);
assert.ok(isNaN(parseTime(undefined)));

// ---- TTML: word timing, duet agents, background vocals, translation, entities ----
const ttml = `<tt xmlns="http://www.w3.org/ns/ttml" xmlns:ttm="http://www.w3.org/ns/ttml#metadata" xmlns:itunes="x">
<head><metadata><ttm:agent type="person" xml:id="v1"/><ttm:agent type="person" xml:id="v2"/><ttm:agent type="group" xml:id="v1000"/></metadata></head>
<body><div>
<p begin="27.173" end="28.516" ttm:agent="v1"><span begin="27.173" end="27.407">I&apos;ve</span> <span begin="27.407" end="27.510">been</span> <span begin="27.510" end="28.516">call</span><span ttm:role="x-translation" xml:lang="zh-CN">我一直</span><span ttm:role="x-bg"><span begin="28.0" end="28.3">(oh</span> <span begin="28.3" end="28.5">yeah)</span></span></p>
<p begin="1:30.0" end="1:31.0" ttm:agent="v2"><span begin="1:30.0" end="1:30.4">May</span><span begin="1:30.4" end="1:31.0">be</span></p>
<p begin="1:32.0" end="1:33.0" ttm:agent="v1000"><span begin="1:32.0" end="1:33.0">Together</span></p>
</div></body></tt>`;
const t = parseTtml(ttml, "zh");
assert.strictEqual(t.length, 3);
assert.strictEqual(t[0].text, "I've been call");
assert.deepStrictEqual(t[0].words.map(w => w.x), ["I've ", "been ", "call"]);
assert.deepStrictEqual([t[0].words[0].t, t[0].words[0].e], [27173, 27407]);
assert.strictEqual(t[0].agent, "v1");
assert.strictEqual(t[0].trans, "我一直");
assert.strictEqual(t[0].bg.text, "oh yeah");
assert.strictEqual(t[0].bg.words.length, 2);
assert.strictEqual(t[1].agent, "v2");
assert.strictEqual(t[1].text, "Maybe"); // syllables without a space join into one word
assert.strictEqual(t[2].agent, "g");
assert.strictEqual(parseTtml(ttml, "en")[0].trans, ""); // translation only in the wanted language

// ---- LRC, including enhanced word stamps and instrumental gaps ----
const l = parseLrc("[ar:x]\r\n[00:01.50]one\n[00:03.00][00:10.00]two\n[00:05.00]♪\n[01:02.25]three\n");
assert.deepStrictEqual(l.map(x => [x.t, x.text]), [[1500, "one"], [3000, "two"], [10000, "two"], [62250, "three"]]);
assert.ok(l[0].e > l[0].t && l[0].e <= 3000, "a line ends by the next one");
assert.ok(l[1].e <= 5000, "a line ends at an instrumental marker");
const e = parseLrc("[00:10.00]<00:10.00>Hello <00:10.50>world <00:11.20>\n[00:12.00]next");
assert.strictEqual(e[0].text, "Hello world");
assert.deepStrictEqual(e[0].words.map(w => [w.t, w.e]), [[10000, 10500], [10500, 11200]]);
assert.strictEqual(e[1].words, null);

// ---- script detection ----
const L = (...x) => x.map(text => ({ text }));
assert.strictEqual(scriptKind(L("hello", "world ♪"), "en"), null);
assert.strictEqual(scriptKind(L("Café déjà vu"), undefined), null);
assert.strictEqual(scriptKind(L("君の名は", "きみのなは"), undefined), "ja");
assert.strictEqual(scriptKind(L("夜に駆ける"), "ja"), "ja"); // kanji-only line, but the song is Japanese
assert.strictEqual(scriptKind(L("我爱你"), undefined), "zh");
assert.strictEqual(scriptKind(L("안녕하세요"), "ko"), "ko");
assert.strictEqual(scriptKind(L("사랑해 (love you)"), undefined), "ko");
assert.strictEqual(scriptKind(L("Привет"), undefined), "other");
assert.strictEqual(scriptKind(L("Γεια σου"), undefined), "other");
assert.strictEqual(scriptKind(L("שלום עולם"), "he"), null); // abjads stay as written
assert.strictEqual(scriptKind(L("حبيبي"), "ar"), null);

// ---- LRCLIB search fallback ----
const hits = [{ duration: 240, syncedLyrics: "a" }, { duration: 284, syncedLyrics: "b" }, { duration: 285, syncedLyrics: null }];
assert.strictEqual(pickLrclib(hits, 286).syncedLyrics, "b");
assert.strictEqual(pickLrclib(hits, 400), null); // nothing close enough: wrong song version
assert.strictEqual(pickLrclib(hits, 0).syncedLyrics, "a");
assert.strictEqual(pickLrclib(null, 200), null);

// ---- which translations to keep ----

assert.strictEqual(pickTranslations(["hello", "world", "I love you"], ["Hello", "world", "I love you"]), null); // already English
assert.deepStrictEqual(pickTranslations(["故事的小黃花", "ㄖㄨㄟ ㄙㄡ", "童年"], ["The little yellow flower", "ㄖㄨㄟ ㄙㄡ", "Childhood"]),
  ["The little yellow flower", "", "Childhood"]); // mixed song: unchanged lines get no translation
assert.deepStrictEqual(pickTranslations(["사랑해", "baby"], ["I love you", ""]), ["I love you", ""]);

// ---- translation response splitting ----
assert.deepStrictEqual(splitTranslation([[["Hello\n", "x"], ["World", "y"]], null, "ko"], 2), ["Hello", "World"]);
assert.strictEqual(splitTranslation([[["Hello World", "x"]], null, "ko"], 2), null);

console.log("extension tests: ok");
