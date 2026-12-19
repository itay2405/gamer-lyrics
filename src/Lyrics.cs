using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Web.Script.Serialization;

namespace GamerLyrics
{
    // ---- wire format from the Spicetify extension (property names match the JSON) ----
    public class Word { public double t { get; set; } public double e { get; set; } public string x { get; set; } = ""; }
    public class Bg
    {
        public double t { get; set; } public double e { get; set; }
        public string text { get; set; } = ""; public List<Word> words { get; set; }
        public string roman { get; set; } = ""; public string trans { get; set; } = ""; public List<Word> romanWords { get; set; }
    }
    public class Line
    {
        public double t { get; set; } public double e { get; set; }
        public string agent { get; set; } = "v1";
        public string text { get; set; } = ""; public List<Word> words { get; set; }
        public string roman { get; set; } = ""; public string trans { get; set; } = "";
        public List<Word> romanWords { get; set; }   // pronunciation with the timing of the words it belongs to
        public Bg bg { get; set; }
    }
    public class Song
    {
        public string track { get; set; } = ""; public string title { get; set; } = ""; public string artist { get; set; } = "";
        public string album { get; set; } = ""; public string color { get; set; } public string image { get; set; }
        public string source { get; set; } = "";   // amll | spotify | lrclib | unsynced | none | loading | preview
        public string timing { get; set; } = "";   // word | line | none
        public List<Line> lines { get; set; } = new List<Line>();
        /// <summary>Two singers who each carry a real share of the song (a short part by a second voice stays centered).</summary>
        [ScriptIgnore] public bool IsDuet
        {
            get
            {
                int a = lines.Count(l => l.agent == "v1"), b = lines.Count(l => l.agent == "v2");
                return b > 0 && Math.Min(a, b) >= 0.2 * (a + b);
            }
        }
    }
    public class Beat
    {
        public string v { get; set; } = ""; public string track { get; set; } = "";
        public int rev { get; set; } public double pos { get; set; } public bool playing { get; set; } public double dur { get; set; }
        public string spicy { get; set; } = "";   // Spicy Lyrics in Spotify: on | terms (waiting for approval) | check (its human check needs a click) | off
        public Song song { get; set; }

        public static Beat Parse(string json)
        {
            var b = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<Beat>(json) ?? new Beat();
            b.track = b.track ?? ""; b.spicy = b.spicy ?? "";
            if (b.song != null) Normalize(b.song);
            return b;
        }

        static void Normalize(Song s)
        {
            s.lines = (s.lines ?? new List<Line>()).Where(l => l != null).OrderBy(l => l.t).ToList();
            foreach (var l in s.lines)
            {
                l.text = l.text ?? ""; l.roman = l.roman ?? ""; l.trans = l.trans ?? ""; l.agent = l.agent ?? "v1";
                if (l.words != null && l.words.Count == 0) l.words = null;
                if (l.romanWords != null && l.romanWords.Count == 0) l.romanWords = null;
                if (l.bg?.romanWords != null && l.bg.romanWords.Count == 0) l.bg.romanWords = null;
                if (l.e <= l.t) l.e = l.t + 3000;
                if (l.bg != null) { l.bg.text = l.bg.text ?? ""; l.bg.roman = l.bg.roman ?? ""; l.bg.trans = l.bg.trans ?? ""; if (l.bg.text == "") l.bg = null; }
            }
            s.title = s.title ?? ""; s.artist = s.artist ?? ""; s.source = s.source ?? ""; s.timing = s.timing ?? "";
        }
    }

    /// <summary>What to show at one moment.</summary>
    public class Frame
    {
        public List<Line> Active = new List<Line>();
        public Line Next, Previous;
        public List<Line> Upcoming = new List<Line>();   // the next few lines, in order (Next is the first)
        public double InterludeProgress = -1;   // 0..1 while waiting in an instrumental break, -1 otherwise
        public double InterludeRemainingMs;
    }

    public static class Engine
    {
        public const double LeadMs = 250;      // a line appears this much before its first word
        public const double HoldMs = 2500;     // gaps shorter than this keep the last line up (no flicker)
        public const double InterludeMinMs = 4000;

        public static Frame At(Song song, double pos, int upcoming = 1)
        {
            var f = new Frame();
            var lines = song?.lines;
            if (lines == null || lines.Count == 0) return f;

            // One line per singer: the newest that has started. A line still in its lead-in waits until the previous one
            // is done, so overlapping lines (common in word-timed lyrics) never stack up for a moment and jump.
            bool duet = song.IsDuet;
            var candidates = lines.Where(l => l.t - LeadMs <= pos && pos < l.e);
            foreach (var g in candidates.GroupBy(l => duet ? l.agent : ""))
            {
                var started = g.Where(l => l.t <= pos).ToList();
                f.Active.Add(started.Count > 0 ? started[started.Count - 1] : g.First());
            }
            f.Active = f.Active.OrderBy(l => l.t).ToList();
            if (f.Active.Count > 2) f.Active = f.Active.Skip(f.Active.Count - 2).ToList(); // two singers at most

            var last = lines.LastOrDefault(l => l.e <= pos);
            int firstFuture = lines.FindIndex(l => l.t - LeadMs > pos);
            var next = firstFuture >= 0 ? lines[firstFuture] : null;
            if (f.Active.Count == 0)
            {
                double gapStart = last?.e ?? 0;
                bool longBreak = next != null && next.t - gapStart >= InterludeMinMs;
                if (last != null && pos - last.e < (longBreak ? 400 : HoldMs))
                    f.Active.Add(last); // short gap (or the moment a line ends): keep it up, no flicker
                else if (longBreak)
                {
                    f.InterludeProgress = Math.Max(0, Math.Min(1, (pos - gapStart) / Math.Max(1, next.t - LeadMs - gapStart)));
                    f.InterludeRemainingMs = Math.Max(0, next.t - pos);
                }
            }

            // upcoming: the lines after the newest one on screen (so a line waiting out its lead-in still counts as next)
            int from = f.Active.Count > 0 ? f.Active.Max(l => lines.IndexOf(l)) + 1 : (firstFuture >= 0 ? firstFuture : lines.Count);
            for (int i = from; i < lines.Count && f.Upcoming.Count < Math.Max(1, upcoming); i++)
                if (!f.Active.Contains(lines[i])) f.Upcoming.Add(lines[i]);
            f.Next = f.Upcoming.FirstOrDefault();

            var firstActive = f.Active.FirstOrDefault();
            if (firstActive != null)
            {
                int i = lines.IndexOf(firstActive);
                f.Previous = i > 0 ? lines[i - 1] : null;
            }
            else f.Previous = last;
            return f;
        }

        /// <summary>Time at which a fraction (0..1, by characters) of a line has been sung.</summary>
        public static double TimeAt(Line l, double fraction, bool estimate)
        {
            if (l.words != null && l.words.Count > 0)
            {
                double total = l.words.Sum(w => Math.Max(1, w.x.Trim().Length)), acc = 0;
                foreach (var w in l.words)
                {
                    double len = Math.Max(1, w.x.Trim().Length);
                    if (acc + len >= fraction * total) return w.t + (w.e - w.t) * Math.Max(0, Math.Min(1, (fraction * total - acc) / len));
                    acc += len;
                }
                return l.words[l.words.Count - 1].e;
            }
            // line-synced: assume singing starts at the line and ends a bit before the next one
            double end = estimate ? l.t + Math.Max(800, (l.e - l.t) * 0.85) : l.t;
            return l.t + (end - l.t) * fraction;
        }

        /// <summary>Splits text into display words with times (spread by characters across the line's singing).</summary>
        public static List<Word> Spread(string text, Line timing, bool estimate)
        {
            var parts = Split(text);
            int total = Math.Max(1, parts.Sum(p => Math.Max(1, p.Trim().Length)));
            var result = new List<Word>(); int acc = 0;
            foreach (var p in parts)
            {
                int len = Math.Max(1, p.Trim().Length);
                result.Add(new Word { x = p, t = TimeAt(timing, (double)acc / total, estimate), e = TimeAt(timing, (double)(acc + len) / total, estimate) });
                acc += len;
            }
            return result;
        }

        /// <summary>Words keep their trailing space; scripts without spaces (CJK, Thai) split per character.</summary>
        static List<string> Split(string text)
        {
            var parts = new List<string>();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (IsCjk(c)) { int j = i + 1; while (j < text.Length && char.IsWhiteSpace(text[j])) j++; parts.Add(text.Substring(i, j - i)); i = j; continue; }
                int k = i;
                while (k < text.Length && !char.IsWhiteSpace(text[k]) && !IsCjk(text[k])) k++;
                while (k < text.Length && char.IsWhiteSpace(text[k])) k++;
                if (k == i) k++;
                parts.Add(text.Substring(i, k - i)); i = k;
            }
            return parts;
        }
        static bool IsCjk(char c) => (c >= 0x3040 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x9FFF) || (c >= 0xAC00 && c <= 0xD7AF) || (c >= 0x0E00 && c <= 0x0E7F) || (c >= 0xF900 && c <= 0xFAFF);
    }

    /// <summary>Playback position between heartbeats: runs on locally, eases toward Spotify's reports.</summary>
    public class Clock
    {
        readonly Stopwatch sw = Stopwatch.StartNew();
        double basePos, baseAt;
        public bool Playing { get; private set; }
        public string Track { get; private set; } = "";
        public double Now => basePos + (Playing ? sw.Elapsed.TotalMilliseconds - baseAt : 0);

        public void Report(string track, double pos, bool playing)
        {
            double predicted = Now;
            bool jump = track != Track || playing != Playing || Math.Abs(predicted - pos) > 300;
            basePos = jump ? pos : predicted + (pos - predicted) * 0.25; // smooth out network/timer jitter
            baseAt = sw.Elapsed.TotalMilliseconds;
            Playing = playing; Track = track;
        }
    }
}
