using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GamerLyrics
{
    /// <summary>
    /// GamerLyrics.exe --selftest &lt;dir&gt; : exercises settings, the lyrics engine, the overlay, the tray menu and the
    /// settings window without touching the user's settings or input. Writes selftest.txt and PNG renders to &lt;dir&gt;.
    /// </summary>
    static class SelfTest
    {
        /// <summary>Lets animations and timers run for a moment.</summary>
        static void Pump(int ms)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (o, e) => { t.Stop(); frame.Continue = false; };
            t.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder(); int fails = 0;
            void Check(bool ok, string what) { log.AppendLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }

            try
            {
                var app = Program.CreateApp();
                string path = Path.Combine(dir, "settings.json");
                File.Delete(path);

                // ---- self-update ----
                var rel = Updater.Parse("{\"tag_name\":\"v9.2.0\",\"html_url\":\"https://x\",\"assets\":[{\"name\":\"install.ps1\",\"browser_download_url\":\"https://a\"},"
                    + "{\"name\":\"GamerLyrics.zip\",\"browser_download_url\":\"https://z\",\"digest\":\"sha256:ABC\"}]}");
                Check(rel.Version == new Version(9, 2, 0) && rel.ZipUrl == "https://z" && rel.Sha256 == "abc" && Updater.IsNewer(rel), "update: reads the release and its checksum");
                Check(!Updater.IsNewer(Updater.Parse("{\"tag_name\":\"v" + Program.Version + "\",\"assets\":[{\"name\":\"GamerLyrics.zip\",\"browser_download_url\":\"https://z\"}]}")), "update: same version is not an update");
                Check(Updater.Parse("{\"tag_name\":\"v9.0.0\",\"assets\":[]}") == null, "update: a release without the zip is ignored");
                var up = Path.Combine(dir, "update"); if (Directory.Exists(up)) Directory.Delete(up, true);
                var pkg = Directory.CreateDirectory(Path.Combine(up, "pkg")).FullName;
                File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, Path.Combine(pkg, "GamerLyrics.exe"));
                File.WriteAllText(Path.Combine(pkg, "gamer-lyrics.js"), "new");
                var zipPath = Path.Combine(up, "GamerLyrics.zip");
                System.IO.Compression.ZipFile.CreateFromDirectory(pkg, zipPath);
                string sha; using (var f = File.OpenRead(zipPath)) using (var h = System.Security.Cryptography.SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                bool Throws(Action a) { try { a(); return false; } catch { return true; } }
                Check(Throws(() => Updater.Stage(zipPath, Directory.CreateDirectory(Path.Combine(up, "bad")).FullName, Version.Parse(Program.Version), new string('0', 64))), "update: corrupt download is refused");
                Check(Throws(() => Updater.Stage(zipPath, Directory.CreateDirectory(Path.Combine(up, "old")).FullName, new Version(9, 9, 9), sha)), "update: a download reporting the wrong version is refused");
                var staged = Updater.Stage(zipPath, Directory.CreateDirectory(Path.Combine(up, "ok")).FullName, Version.Parse(Program.Version), sha);
                var inst = Directory.CreateDirectory(Path.Combine(up, "installed")).FullName;
                File.WriteAllText(Path.Combine(inst, "GamerLyrics.exe"), "old exe"); File.WriteAllText(Path.Combine(inst, "gamer-lyrics.js"), "old");
                Updater.Install(staged, inst);
                Check(File.ReadAllText(Path.Combine(inst, "gamer-lyrics.js")) == "new" && File.ReadAllText(Path.Combine(inst, "GamerLyrics.exe.old")) == "old exe", "update: files swapped in, old ones moved aside");
                Updater.CleanUp(inst);
                Check(!Directory.GetFiles(inst, "*.old").Any() && File.Exists(Path.Combine(inst, "GamerLyrics.exe")), "update: leftovers cleaned after restart");

                // ---- settings ----
                var s = Settings.Load(path);
                Check(s.Opacity == 0.45 && s.PosX == 0.5 && s.PosY == 0.34 && s.Enabled && s.Outline && s.Glow && s.Backdrop && s.SongInfo == "always" && s.Romanize == "below" && s.Translate == "below" && s.TranslateTo == "en" && s.Karaoke && !s.ShowPrevious, "missing file -> defaults");
                s.Opacity = 0.6; s.Romanize = "below"; s.Translate = "replace"; s.Font = "Georgia";
                var r = Settings.Load(path);
                Check(r.Opacity == 0.6 && r.Romanize == "below" && r.Translate == "replace" && r.Font == "Georgia", "save/load round trip (romanize and translate are separate)");
                Check(!File.ReadAllText(path).Contains("Autostart") && !File.ReadAllText(path).Contains("FilePath"), "Autostart/FilePath are not persisted");
                File.WriteAllText(path, "{not json");
                Check(Settings.Load(path).Opacity == 0.45, "corrupt file -> defaults");
                File.WriteAllText(path, "{\"Schema\":6,\"Opacity\":9,\"FontSize\":-3,\"Align\":\"Nowhere\",\"Romanize\":\"x\",\"Translate\":7,\"Color\":\"nope\",\"OffsetMs\":99999,\"PosY\":5}");
                var c = Settings.Load(path);
                Check(c.Opacity == 1 && c.FontSize == 16 && c.Align == "Center" && c.Romanize == "off" && c.Translate == "off" && c.Color == "#FFFFFF" && c.OffsetMs == 5000 && c.PosY == 1,
                    "out-of-range values clamped");
                File.WriteAllText(path, "{\"Position\":\"Upper\",\"Shadow\":false,\"Romanize\":\"below\"}");
                var m = Settings.Load(path);
                Check(m.PosY == 0.34 && !m.Shadow && m.Romanize == "below", "old settings format migrates");
                File.WriteAllText(path, "{\"Effect\":\"Outline\",\"ShowNext\":false,\"Schema\":2}");
                var fx = Settings.Load(path);
                Check(fx.Outline && !fx.Shadow && !fx.Glow && fx.NextLines == 0, "1.1 single effect and next-line switch migrate");
                File.Delete(path);
                s = Settings.Load(path);
                s.NudgeOffset("t1", 100); s.NudgeOffset("t1", 100); s.NudgeOffset("t2", -100);
                Check(s.OffsetFor("t1") == 200 && s.OffsetFor("t2") == -100 && s.OffsetFor("t3") == 0, "per-song offsets");
                s.OffsetMs = 50;
                Check(Settings.Load(path).OffsetFor("t1") == 250, "per-song offsets persist and add to the global one");
                s.Romanize = "below"; s.Opacity = 0.9; s.ResetToDefaults();
                Check(s.Romanize == "below" && s.Opacity == 0.45 && s.OffsetFor("t1") == 200, "reset keeps per-song fixes");
                File.Delete(path); s = Settings.Load(path);
                double full = Settings.SizeFactor(1920, 1080);
                Check(full == 1 && Settings.SizeFactor(2560, 1080) == 1 && Settings.SizeFactor(1920, 1200) == 1 && Math.Abs(Settings.SizeFactor(1280, 720) - 0.6667) < 0.001
                    && Math.Abs(Settings.SizeFactor(1366, 768) - 0.711) < 0.001 && Settings.SizeFactor(1080, 1920) < 0.6, "sizes follow the screen (ultrawide, 16:10, 150% laptop, 768p, portrait)");
                // tray card: never over the icon, the taskbar or the hidden-icons popup
                Rect scrR = new Rect(0, 0, 1366, 768), waR = new Rect(0, 0, 1366, 728);
                bool Clear(Rect icon, Rect host, Rect wa) { var (x, y) = HoverCard.Place(icon, host, wa, scrR, 328, 200, 8); return !new Rect(x + 14, y + 14, 300, 172).IntersectsWith(host.IsEmpty ? icon : host) && x >= -8 && y >= -8 && x + 320 <= 1366 + 8; }
                Check(Clear(new Rect(1200, 735, 24, 24), new Rect(0, 728, 1366, 40), waR) && Clear(new Rect(1150, 640, 32, 32), new Rect(1080, 560, 200, 160), waR) && Clear(new Rect(1150, 640, 32, 32), Rect.Empty, waR)
                    && Clear(new Rect(1200, 8, 24, 24), new Rect(0, 0, 1366, 40), new Rect(0, 40, 1366, 728)) && Clear(new Rect(1335, 600, 24, 24), new Rect(1326, 0, 40, 768), new Rect(0, 0, 1326, 768)), "tray card never covers its icon");
                // the tests below switch languages and effects on one at a time
                void Plain() { s.Romanize = s.Translate = "off"; s.Outline = s.Glow = s.Backdrop = false; s.SongInfo = "change"; s.PosY = 0.5; s.NextSize = 0.95; s.Unsung = 0.4; }
                Plain();

                // ---- protocol ----
                var b = Beat.Parse("{\"v\":\"1.0.0\",\"track\":\"x\",\"rev\":2,\"pos\":1500,\"playing\":true,\"song\":{\"track\":\"x\",\"title\":null,\"lines\":[" +
                    "{\"t\":5000,\"e\":0,\"text\":\"b\"},{\"t\":1000,\"e\":3000,\"text\":\"a\",\"words\":[],\"bg\":{\"text\":\"\"}}]}}");
                Check(b.song.lines[0].text == "a" && b.song.lines[1].e == 8000 && b.song.lines[0].words == null && b.song.lines[0].bg == null && b.song.title == "",
                    "beat JSON: lines sorted, nulls and bad times repaired");
                Check(Beat.Parse("{\"track\":\"x\",\"pos\":1}").song == null, "heartbeat without song");
                Check(Beat.Parse("{\"track\":\"x\",\"song\":{\"track\":\"x\",\"lines\":[{\"t\":0,\"e\":9,\"text\":\"a\",\"romanWords\":[{\"t\":1,\"e\":2,\"x\":\"b\"}]}]}}").song.lines[0].romanWords[0].e == 2, "pronunciation timing arrives");

                // ---- engine ----
                var song = Song(
                    Ln(1000, 3000, "v1", "hello there", W(1000, 1500, "hello "), W(1600, 3000, "there")),
                    Ln(3200, 5000, "v2", "second line"),
                    Ln(12000, 14000, "g", "after a break"));
                Check(Engine.At(song, 500).Active.Count == 0 && Engine.At(song, 500).Next == song.lines[0], "before the song: nothing active, next is line 1");
                Check(Engine.At(song, 800).Active.FirstOrDefault() == song.lines[0], "line appears slightly early (lead)");
                Check(Engine.At(song, 2000).Active.Single() == song.lines[0] && Engine.At(song, 2000).Next == song.lines[1], "active line + next");
                var gap = Engine.At(song, 3100);
                Check(gap.Active.SingleOrDefault() == song.lines[0] || gap.Active.Contains(song.lines[1]), "short gap keeps a line up (no flicker)");
                var brk = Engine.At(song, 8000);
                Check(brk.Active.Count == 0 && brk.InterludeProgress > 0 && brk.InterludeProgress < 1, $"long break -> interlude countdown ({brk.InterludeProgress:0.00})");
                Check(Engine.At(song, 11000).InterludeProgress > brk.InterludeProgress, "countdown advances");
                Check(Engine.At(song, 20000).Active.Count == 0 && Engine.At(song, 20000).Previous == song.lines[2], "after the end: nothing");
                Check(Math.Abs(Engine.TimeAt(song.lines[0], 0, false) - 1000) < 1 && Engine.TimeAt(song.lines[0], 1, false) >= 2999, "TimeAt maps line ends");
                var over = Song(Ln(1000, 3000, "v1", "first"), Ln(2500, 5000, "v1", "second"), Ln(5200, 7000, "v1", "third"), Ln(7200, 9000, "v1", "fourth"));
                Check(Engine.At(over, 2400).Active.Single() == over.lines[0] && Engine.At(over, 2400).Next == over.lines[1], "overlapping line waits out its lead-in (no stacking)");
                Check(Engine.At(over, 2600).Active.Single() == over.lines[1] && Engine.At(over, 2600).Next == over.lines[2], "overlapping line takes over once it starts");
                Check(Engine.At(over, 2600, 3).Upcoming.SequenceEqual(over.lines.Skip(2)), "upcoming lines in order");
                var spread = Engine.Spread("君の名前", song.lines[1], true);
                Check(spread.Count == 4 && spread.All(w => w.e > w.t) && spread.Zip(spread.Skip(1), (a, x) => x.t >= a.t).All(z => z), "Spread: CJK per character, increasing times");
                var rom = Engine.Spread("kimi no namae", song.lines[0], true);
                Check(rom.Count == 3 && rom[0].t >= 1000 && rom.Last().e <= 3001, "Spread follows word timing of the line");

                // ---- overlay ----
                var o = new Overlay(s) { Instant = true };
                var tray = new Tray(s, o, testMode: true);
                var idol = Song(
                    Ln(1000, 4000, "v1", "無敵の笑顔で荒らすメディア", null),
                    Ln(4200, 7000, "v1", "知りたいその秘密ミステリアス", null),
                    Ln(7200, 9000, "v1", "抜けてるとこさえ彼女のエリア", null));
                idol.track = "spotify:track:idol"; idol.title = "Idol"; idol.artist = "YOASOBI"; idol.source = "spotify"; idol.timing = "line";
                idol.lines[0].roman = "muteki no egao de arasu media"; idol.lines[0].trans = "Media ravaged by an invincible smile";
                idol.lines[1].roman = "shiritai sono himitsu misuteriasu"; idol.lines[1].trans = "That secret I want to know, mysterious";
                Check(o.Receive(new Beat { track = idol.track, rev = 1, pos = 0, playing = true }) == -1, "new track without lyrics -> asks for them");
                Check(o.Song.source == "loading", "loading state while lyrics are fetched");
                Check(o.Receive(new Beat { track = idol.track, rev = 3, pos = 2000, playing = true, song = idol }) == 3, "lyrics received -> revision acknowledged");
                o.TestPos = 2000; o.Tick();
                Check(o.Showing && ActiveText(o).StartsWith("無敵"), "playing line is shown");
                Check(o.next.Text.StartsWith("知りたい"), "next line preview");
                Check(o.info.Text.Contains("Idol") && o.info.Text.Contains("YOASOBI"), "song title + artist shown on change");
                s.ShowArtist = false; o.Tick();
                Check(o.info.Text.Contains("Idol") && !o.info.Text.Contains("YOASOBI"), "artist can be hidden");
                s.ShowTitle = false; o.Tick();
                Check(o.info.Text == "", "title + artist hidden -> no info line");
                s.ShowTitle = s.ShowArtist = true;
                Check(Lines(o).Count == 1, "romanization off -> one line");
                s.Romanize = "below"; o.Tick();
                Check(Lines(o).Count == 2 && Lines(o)[1].StartsWith("muteki"), "romanization below");
                s.Translate = "below"; o.Tick();
                Check(Lines(o).Count == 3 && Lines(o)[2].StartsWith("Media"), "translation below, independent of romanization");
                s.Romanize = "off"; o.Tick();
                Check(Lines(o).Count == 2 && Lines(o)[1].StartsWith("Media"), "translation without romanization");
                s.Translate = "replace"; o.Tick();
                Check(Lines(o)[0].StartsWith("Media") && o.next.Text.StartsWith("That secret"), "translation replaces lyrics (and next line)");
                s.Translate = "off"; s.Romanize = "replace"; o.Tick();
                Check(Lines(o)[0].StartsWith("muteki") && o.next.Text.StartsWith("shiritai"), "romanization replaces lyrics");
                s.Romanize = "off"; s.NextLines = 0; o.Tick();
                Check(o.next.Visibility != Visibility.Visible, "next line can be hidden");
                s.NextLines = 2; o.Tick();
                Check(o.upcoming.Children.OfType<TextBlock>().Count(t => t.Visibility == Visibility.Visible) == 2, "two upcoming lines");
                s.NextSize = 0.8; o.Tick();
                Check(Math.Abs(o.next.FontSize - Math.Round(s.FontSize * 0.8)) < 1, "upcoming line size follows its setting");
                s.NextLines = 1; s.NextSize = 0.58;
                s.Shadow = s.Outline = s.Glow = true; o.Tick();
                Check(o.EffectLayers == 4, "shadow, outline and glow stack");
                s.Outline = s.Glow = false;

                o.Receive(new Beat { track = idol.track, pos = 2000, playing = false }); o.Tick();
                Check(!o.Showing, "hidden when paused");
                s.HideWhenPaused = false; o.Tick();
                Check(o.Showing, "'hide when paused' off keeps the line");
                s.HideWhenPaused = true;
                o.Receive(new Beat { track = idol.track, pos = 2000, playing = true });
                s.Enabled = false; o.Tick();
                Check(!o.Showing, "disabled -> nothing shown");
                s.Enabled = true; o.Tick();

                // RTL
                var heb = Song(Ln(0, 5000, "v1", "שלום עולם", null)); heb.track = "heb";
                o.Receive(new Beat { track = "heb", rev = 1, playing = true, song = heb }); o.TestPos = 1000; o.Tick();
                Check(((FrameworkElement)Blocks(o)[0].Children[0]).FlowDirection == System.Windows.FlowDirection.RightToLeft, "Hebrew line is right-to-left");

                // word karaoke + duet + background vocals
                var duet = Song(
                    Ln(1000, 3000, "v1", "I sing this part", W(1000, 1400, "I "), W(1400, 1900, "sing "), W(1900, 2400, "this "), W(2400, 3000, "part")),
                    Ln(3000, 5000, "v2", "and I sing mine", W(3000, 3400, "and "), W(3400, 3800, "I "), W(3800, 4300, "sing "), W(4300, 5000, "mine")),
                    Ln(5000, 7000, "g", "together now", W(5000, 6000, "together "), W(6000, 7000, "now")));
                duet.lines[0].bg = new Bg { t = 2200, e = 2900, text = "oh yeah", words = new List<Word> { W(2200, 2500, "oh "), W(2500, 2900, "yeah") } };
                duet.track = "duet"; duet.title = "Duet test"; duet.artist = "Two Singers"; duet.source = "amll"; duet.timing = "word";
                o.Receive(new Beat { track = "duet", rev = 1, playing = true, song = duet });
                o.TestPos = 1950; o.Tick();
                var k = (KaraokeText)Blocks(o)[0].Children[0];
                Check(k.Parts.Count == 4, "one element per word");
                Check(k.Parts[3].Lift.Y > 0 && k.Parts[1].Lift.Y == 0 && ((ScaleTransform)((TransformGroup)k.Parts[3].Text.RenderTransform).Children[0]).ScaleX < 0.96,
                    "unsung words wait a little lower and smaller, sung words settle (Spicy's Spring curves)");
                Check(k.Parts[2].Text.Effect != null && k.Parts[3].Text.Effect == null && k.Parts[0].Text.Effect == null, "only the word being sung glows");
                Check(k.Parts.All(p => !p.Letters), "short words aren't split into letters");
                Check(Lit(k, 0) == 1 && Lit(k, 1) == 1 && Lit(k, 2) > 0 && Lit(k, 2) < 0.3 && Lit(k, 3) == 0, "karaoke sweep: sung / singing / unsung words");
                Check(k.TextAlignment == TextAlignment.Left, "duet: first singer on the left");
                File.WriteAllBytes(Path.Combine(dir, "render-karaoke.png"), o.Snapshot());
                o.TestPos = 2600; o.Tick();
                Check(Blocks(o)[0].Children.Count == 2 && ((TextBlock)Blocks(o)[0].Children[1]).FontStyle == FontStyles.Italic, "background vocals under the line");
                File.WriteAllBytes(Path.Combine(dir, "render-bg-vocals.png"), o.Snapshot());
                s.BackgroundVocals = false; o.Tick();
                Check(Blocks(o)[0].Children.Count == 1, "background vocals can be hidden");
                s.BackgroundVocals = true;
                o.TestPos = 4000; o.Tick();
                Check(((TextBlock)Blocks(o).Last().Children[0]).TextAlignment == TextAlignment.Right, "duet: second singer on the right");
                Check(o.next.TextAlignment == TextAlignment.Center, "duet: next-line preview sits on its singer's side");
                File.WriteAllBytes(Path.Combine(dir, "render-duet.png"), o.Snapshot());
                o.TestPos = 6000; o.Tick();
                Check(((TextBlock)Blocks(o).Last().Children[0]).TextAlignment == TextAlignment.Center, "duet: together lines centered");
                s.Duet = false; o.TestPos = 4000; o.Tick();
                Check(((TextBlock)Blocks(o).Last().Children[0]).TextAlignment == TextAlignment.Center, "duet layout can be turned off");
                s.Duet = true;
                o.TestPos = 5440; o.Tick(); // "together" is held for a second: letter by letter, as Spicy does
                var held = (KaraokeText)Blocks(o).Last().Children[0];
                Check(held.Parts[0].Letters && held.Parts[0].Units.Count == 8, "held word goes letter by letter");
                Check(held.Parts[0].Units[0].B.Offset == 1 && held.Parts[0].Units[7].B.Offset == 0 && held.Parts[0].Units[4].Lift.Y < 0, "letters fill and rise one after another");
                Check(ActiveText(o).StartsWith("together now"), "letters still read as the word");
                File.WriteAllBytes(Path.Combine(dir, "render-letters.png"), o.Snapshot());
                s.LetterKaraoke = false; o.Tick();
                Check(!((KaraokeText)Blocks(o).Last().Children[0]).Parts[0].Letters, "letter mode can be turned off");
                s.LetterKaraoke = true;
                // line timing only: no guessed words, the line lights as a whole when it starts (Spotify)
                var lt = Song(Ln(0, 4000, "v1", "only line timing here"), Ln(1000, 2000, "v2", "x"), Ln(4000, 5000, "v1", "and more"), Ln(5000, 6000, "v1", "of it"), Ln(6000, 7000, "v1", "still me"), Ln(7000, 8000, "v1", "the end")); lt.track = "lt";
                Check(!lt.IsDuet, "one short line by a second voice isn't a duet");
                o.Receive(new Beat { track = "lt", rev = 1, playing = true, song = lt }); o.TestPos = 2400; o.Tick();
                var lk = (KaraokeText)Blocks(o)[0].Children[0];
                Check(lk.TextAlignment == TextAlignment.Center, "a mostly-solo song stays centered");
                Check(lk.Parts.SelectMany(p => p.Units).All(u => u.A.Offset == 1 && u.B.Offset == 1), "line-synced line is fully lit once it starts, all words together");
                o.Instant = false; o.TestPos = 4100; o.Tick();
                var fade = new List<double>(); EventHandler sample = (x, y) => fade.Add(o.upcoming.Opacity);
                CompositionTarget.Rendering += sample; Pump(250); CompositionTarget.Rendering -= sample; o.Instant = true;
                Check(o.next.Text == "of it" && fade.Count > 3 && fade[0] < 0.5 && fade.Zip(fade.Skip(1), (x, y) => y >= x).All(z => z), "a new upcoming line only ever brightens (no flash)");
                Check(fade.Last() > 0.8, "...and its row isn't left empty while the lines move");
                // no timing anywhere: a short notice, then nothing for this song
                o.Receive(new Beat { track = "nolyrics", rev = 1, playing = true, song = new Song { track = "nolyrics", title = "Quiet", source = "none" } }); o.Tick();
                Check(o.Showing && ActiveText(o) == "" && o.info.Text.Contains("unavailable"), "song without timed lyrics says so");
                o.infoUntil = DateTime.Now.AddSeconds(-1); o.Tick();
                Check(!o.Showing, "...then the overlay hides for that song");
                var syl = new KaraokeText(); syl.SetWords(new List<Word> { W(0, 300, "good"), W(300, 600, "byes "), W(600, 900, "now") }, Colors.White, 0.5);
                Check(syl.Parts[0].Text.RenderTransformOrigin.X == 1 && syl.Parts[1].Text.RenderTransformOrigin.X == 0 && syl.Parts[2].Text.RenderTransformOrigin.X == 0.5,
                    "syllables of one word shrink toward each other (no gap inside the word)");
                o.Receive(new Beat { track = "duet", rev = 1, playing = true, song = duet });
                s.Karaoke = false; o.TestPos = 1950; o.Tick();
                k = (KaraokeText)Blocks(o)[0].Children[0];
                Check(Lit(k, 3) == 1, "karaoke off -> whole line lit");
                s.Karaoke = true;

                // interlude
                var gapSong = Song(Ln(1000, 3000, "v1", "before the solo"), Ln(20000, 22000, "v1", "after the solo")); gapSong.track = "gap";
                o.Receive(new Beat { track = "gap", rev = 1, playing = true, song = gapSong }); o.TestPos = 12000; o.Tick();
                Check(o.dots.Visibility == Visibility.Visible && o.Showing, "instrumental break shows the countdown");
                File.WriteAllBytes(Path.Combine(dir, "render-interlude.png"), o.Snapshot());
                s.Interlude = false; o.Tick();
                Check(o.dots.Visibility == Visibility.Collapsed, "countdown can be turned off");
                s.Interlude = true;

                // pronunciation lights up with the sung words; a translation never does
                var ja = Song(Ln(0, 3000, "v1", "君の名前", W(0, 1000, "君"), W(1000, 1500, "の"), W(1500, 3000, "名前"))); ja.track = "ja";
                ja.lines[0].roman = "kimi no namae"; ja.lines[0].trans = "your name"; ja.lines[0].romanWords = new List<Word> { W(0, 1000, "kimi "), W(1000, 1500, "no "), W(1500, 3000, "namae") };
                s.Romanize = "below"; o.Receive(new Beat { track = "ja", rev = 1, playing = true, song = ja }); o.TestPos = 1400; o.Tick();
                var rk = (KaraokeText)Blocks(o)[0].Children[1];
                Check(Lit(rk, 0) == 1 && Lit(rk, 1) > 0 && Lit(rk, 2) == 0, "pronunciation is sung word by word");
                s.Romanize = "replace"; o.Tick();
                Check(Lit((KaraokeText)Blocks(o)[0].Children[0], 2) == 0, "...also when it replaces the lyrics");
                ja.lines[0].romanWords = null; s.Romanize = "below"; o.Receive(new Beat { track = "ja", rev = 2, playing = true, song = ja }); o.Tick();
                Check(Lit((KaraokeText)Blocks(o)[0].Children[1], 2) == 1, "pronunciation without word times lights as a whole (never guessed)");
                s.Romanize = "off";

                // the same share of every screen
                o.Receive(new Beat { track = "ja", rev = 3, playing = true, song = ja });
                double share(double sw, double sh) { o.TestScreen = (sw, sh); s.NudgeOffset("", 0); s.LineSpacing = s.LineSpacing == 1 ? 1.01 : 1; o.Tick(); return ((KaraokeText)Blocks(o)[0].Children[0]).FontSize / sh; }
                double desk = share(1920, 1080), hd = share(1280, 720), small = share(1366, 768), uhd = share(2560, 1440);
                Check(new[] { hd, small, uhd }.All(x => Math.Abs(x - desk) < 0.0005) && o.Width <= 2560, "lyrics take the same share of a laptop, 1080p and 4K screen");
                // what a new user sees on a laptop (1080p at 150%)
                s.ResetToDefaults(); o.TestScreen = (1280, 720); ja.lines[0].romanWords = new List<Word> { W(0, 1000, "kimi "), W(1000, 1500, "no "), W(1500, 3000, "namae") };
                o.Receive(new Beat { track = "ja", rev = 4, playing = true, song = ja }); s.Opacity = 0.95; o.Tick();
                File.WriteAllBytes(Path.Combine(dir, "render-defaults-laptop.png"), o.Snapshot());
                s.ResetToDefaults(); Plain();
                o.TestScreen = null; s.LineSpacing = 1.01; s.LineSpacing = 1;

                // ---- hotkeys ----
                o.Receive(new Beat { track = "duet", rev = 1, playing = true });
                tray.OnHotKey(1); Check(!s.Enabled, "Ctrl+Alt+L hides"); tray.OnHotKey(1); Check(s.Enabled, "Ctrl+Alt+L shows");
                double before = s.Opacity; tray.OnHotKey(2); Check(s.Opacity > before, "Ctrl+Alt+Up raises opacity");
                tray.OnHotKey(3); tray.OnHotKey(3); Check(s.Opacity < before, "Ctrl+Alt+Down lowers opacity");
                for (int i = 0; i < 30; i++) tray.OnHotKey(3);
                Check(s.Opacity >= 0.05, "opacity never drops below 5%");
                tray.OnHotKey(4); tray.OnHotKey(4); tray.OnHotKey(5);
                Check(s.OffsetFor("duet") == 100 && s.OffsetFor("other") == 0, "timing hotkeys fix only the current song");
                s.Opacity = 0.3;

                // ---- every menu item ----
                tray.Build();
                int clicked = 0; string failed = null;
                foreach (var item in tray.menu.Items.OfType<ToolStripMenuItem>().ToList())
                {
                    if (!item.Enabled || item.Tag != null) continue; // labels, windows, links, exit
                    try { item.PerformClick(); item.PerformClick(); clicked++; }
                    catch (Exception e) { failed = failed ?? item.Text + ": " + e.Message; }
                }
                Check(failed == null && clicked >= 3, $"clicked {clicked} menu items twice without errors {failed}");
                Check(s.Enabled && s.Romanize == "off" && s.Translate == "off", "menu toggles flip back");
                tray.Build();
                Check(tray.menu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text == "Settings…"), "menu has Settings…");
                DrawMenu(tray.menu, Path.Combine(dir, "menu.png"));

                // ---- steady: the window (and so the current line) never resizes with the content ----
                double w0 = o.Width, h0 = o.Height;
                s.Romanize = "below"; s.Translate = "below"; s.ShowPrevious = true; o.TestPos = 2600; o.Tick();
                o.Osd("message"); o.TestPos = 12000; o.Tick();
                Check(o.Width == w0 && o.Height == h0 && o.SizeToContent == SizeToContent.Manual, "window size doesn't follow the text (no jumping)");
                s.Romanize = "off"; s.Translate = "off"; s.ShowPrevious = false; o.Osd("");

                // ---- renders at every height preset ----
                o.Receive(new Beat { track = idol.track, rev = 3, playing = true, song = idol }); o.TestPos = 2000;
                foreach (var (name, y) in Settings.Presets)
                {
                    s.PosY = y; o.Tick();
                    var png = o.Snapshot();
                    Check(HasInk(png), $"render at {name} has visible text");
                }
                s.PosY = 0.5; s.Romanize = "below"; s.Translate = "below"; s.Opacity = 1; o.Tick();
                File.WriteAllBytes(Path.Combine(dir, "render-romanized-translated.png"), o.Snapshot());
                s.Glow = true; s.Color = "#E0314F"; o.Tick();
                File.WriteAllBytes(Path.Combine(dir, "render-glow.png"), o.Snapshot());
                s.Glow = false; s.Outline = true; s.Backdrop = true; s.Color = "#FFFFFF"; o.Tick();
                Check(o.TextBounds.Width > 0, "backdrop finds the text");
                File.WriteAllBytes(Path.Combine(dir, "render-outline-backdrop.png"), o.Snapshot());
                s.ResetToDefaults(); Plain();

                // README pictures: real overlay renders, brighter than the faded default so they read on a web page
                o.Osd(""); s.Opacity = 0.95; s.Romanize = "below"; s.Translate = "below"; o.TestPos = 2600; o.Tick();
                File.WriteAllBytes(Path.Combine(dir, "readme-languages.png"), o.Snapshot());
                s.Romanize = "off"; s.Translate = "off";
                o.Receive(new Beat { track = "duet", rev = 1, playing = true, song = duet }); o.TestPos = 2500; o.Tick();
                File.WriteAllBytes(Path.Combine(dir, "readme-karaoke.png"), o.Snapshot());
                o.TestPos = 2900; o.Tick(); // first singer finishing on the left, second starting on the right
                File.WriteAllBytes(Path.Combine(dir, "readme-duet.png"), o.Snapshot());
                Check(Blocks(o).Count == 2, $"duet hand-over shows both singers ({string.Join(" | ", Lines(o))}; active {o.LastFrame.Active.Count})");
                s.ResetToDefaults(); Plain();
                o.Receive(new Beat { track = idol.track, rev = 3, playing = true, song = idol }); s.Romanize = "below";
                tray.Build(); DrawMenu(tray.menu, Path.Combine(dir, "menu.png"));
                tray.menu.Show(-20000, -20000); // off-screen, to draw the hover state
                tray.menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Translation").Select();
                DrawMenu(tray.menu, Path.Combine(dir, "menu-hover.png"));
                tray.menu.Close();
                var hc = new HoverCard(o, s); hc.Refresh();
                var hcc = (FrameworkElement)hc.Content; hcc.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); hcc.Arrange(new Rect(hcc.DesiredSize)); hcc.UpdateLayout();
                File.WriteAllBytes(Path.Combine(dir, "hover-card.png"), Render((FrameworkElement)hc.Content));
                Check(hc.Content is FrameworkElement, "tray hover card renders");
                var hh = new System.Windows.Interop.WindowInteropHelper(hc).EnsureHandle(); // creates the window without showing it
                Check((Native.GetWindowLong(hh, Native.GWL_EXSTYLE) & Native.WS_EX_TRANSPARENT) != 0, "clicks pass through the tray card");
                hc.Close();
                s.ResetToDefaults(); Plain();

                // ---- settings window (shown off-screen, never activated) ----
                var w = new SettingsWindow(s, o, () => System.Threading.Tasks.Task.FromResult("ok"), r => System.Threading.Tasks.Task.FromResult("ok"))
                    { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
                w.Show();
                Check(o.Preview, "settings window turns on the live preview");
                foreach (var nav in new[] { w.NavText, w.NavEffects, w.NavLayout, w.NavLines, w.NavKaraoke, w.NavLanguages, w.NavBehavior, w.NavStatus })
                {
                    nav.IsChecked = true; w.UpdateLayout();
                    File.WriteAllBytes(Path.Combine(dir, $"settings-{nav.Name.Substring(3).ToLower()}.png"), Render((FrameworkElement)w.Content));
                    File.WriteAllBytes(Path.Combine(dir, $"settings-{nav.Name.Substring(3).ToLower()}@2x.png"), Render((FrameworkElement)w.Content, 2)); // sharp marketing shots
                }
                Check(w.PageTitle.Text == "Status & help" && w.SecStatus.Visibility == Visibility.Visible && w.SecText.Visibility == Visibility.Collapsed, "settings navigation");
                Check(w.Checks.Children.Count >= 3, "status page lists Spotify, Spicetify and Spicy Lyrics");
                w.Go("Lines"); s.NextLines = 0; s.ShowPrevious = false;
                Check(!w.NextSizeRow.IsEnabled, "upcoming-line size is disabled while no lines are shown");
                s.NextLines = 2; w.UpdateLayout();
                Check(w.NextSizeRow.IsEnabled, "and enabled again");
                w.Go("Text");
                s.FontSize = 60;
                Check(w.FontBox.SelectedValue as string == s.Font && w.FontBox.Items.Count > 10, "font list bound to the setting");
                w.Close();
                Check(!o.Preview, "closing settings ends the preview");

                tray.Dispose();
            }
            catch (Exception e) { Check(false, "unexpected exception: " + e); }

            log.AppendLine(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");
            File.WriteAllText(Path.Combine(dir, "selftest.txt"), log.ToString());
            return fails == 0 ? 0 : 1;
        }

        // ---- helpers ----
        static Word W(double t, double e, string x) => new Word { t = t, e = e, x = x };
        static Line Ln(double t, double e, string agent, string text, params Word[] words) =>
            new Line { t = t, e = e, agent = agent, text = text, words = words != null && words.Length > 0 ? words.ToList() : null };
        static Song Song(params Line[] lines) => new Song { track = "test", lines = lines.ToList(), source = "amll" };

        static List<StackPanel> Blocks(Overlay o) => o.active.Children.OfType<StackPanel>().ToList();
        static List<string> Lines(Overlay o) => Blocks(o).SelectMany(b => b.Children.OfType<TextBlock>()).Select(Text).ToList();
        static string ActiveText(Overlay o) => Lines(o).FirstOrDefault() ?? "";
        static string Text(TextBlock t) => t.Inlines.Count > 0 ? string.Concat(t.Inlines.Select(i =>
            i is System.Windows.Documents.Run r ? r.Text : i is System.Windows.Documents.InlineUIContainer c && c.Child is TextBlock w ? Text(w) : "")) : t.Text;

        /// <summary>How much of word i is lit (0..1), read from its gradient brush.</summary>
        static double Lit(KaraokeText k, int i)
        {
            return Math.Max(0, Math.Min(1, k.Parts[i].B.Offset));
        }

        static byte[] Render(FrameworkElement e, double scale = 1)
        {
            var dpi = VisualTreeHelper.GetDpi(e);
            var rtb = new RenderTargetBitmap((int)(e.ActualWidth * dpi.DpiScaleX * scale), (int)(e.ActualHeight * dpi.DpiScaleY * scale),
                dpi.PixelsPerInchX * scale, dpi.PixelsPerInchY * scale, PixelFormats.Pbgra32);
            rtb.Render(e);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        static void DrawMenu(ToolStripDropDown m, string file)
        {
            m.PerformLayout();
            var sz = m.GetPreferredSize(System.Drawing.Size.Empty);
            m.Size = sz;
            using (var bmp = new System.Drawing.Bitmap(sz.Width, sz.Height))
            {
                m.DrawToBitmap(bmp, new System.Drawing.Rectangle(System.Drawing.Point.Empty, sz));
                bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        static bool HasInk(byte[] png)
        {
            var f = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var px = new byte[f.PixelWidth * f.PixelHeight * 4];
            new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0).CopyPixels(px, f.PixelWidth * 4, 0);
            int ink = 0;
            for (int i = 3; i < px.Length; i += 4) if (px[i] > 20) ink++;
            return ink > 500;
        }
    }
}
