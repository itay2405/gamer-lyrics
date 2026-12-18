using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace GamerLyrics
{
    /// <summary>
    /// A line whose words light up as they are sung, with Spicy Lyrics' "Spring" motion: a soft gradient sweep, words
    /// growing from 0.95 to a 1.04 peak and lifting a little while sung, a short glow, and words held for a second or
    /// more animated letter by letter. Words sit in InlineUIContainers so the line still wraps, aligns and flows
    /// right-to-left like normal text.
    /// </summary>
    public class KaraokeText : TextBlock
    {
        const double Edge = 0.2;            // soft edge of the sweep, as a fraction of the word (Spicy: 20%)
        const double LetterMinMs = 1000;    // Spicy: words held this long go letter by letter
        const double RefSize = 56;          // Spicy's lyrics size, for converting its pixel glow
        const double LetterLeadMs = 250;

        /// <summary>One animated piece: a whole word, or one letter of a held word.</summary>
        public class Unit
        {
            public TextBlock Text; public GradientStop A, B;
            public TranslateTransform Lift; public ScaleTransform Grow; public DropShadowEffect Glow;
            public double T, E, GlowEnd; public bool Letter;
        }
        public class Part
        {
            public Word W; public List<Unit> Units = new List<Unit>();
            public bool Letters => Units.Count > 1;
            public TextBlock Text => Units[0].Text;
            public TranslateTransform Lift => Units[0].Lift;
            public GradientStop B => Units[Units.Count - 1].B;
        }
        public readonly List<Part> Parts = new List<Part>();

        public bool Rise = true, Glows = true, Swell = true, LetterByLetter = true; // motion (settings > Karaoke)
        public Line Fill; // set for line-synced lyrics: the whole line fills top to bottom over its time, as Spicy does

        public KaraokeText() { TextWrapping = TextWrapping.Wrap; }

        // Scripts whose letters join or stack: splitting them into separate elements would break the shaping
        static readonly Regex NoSplit = new Regex(@"[\u0590-\u08FF\u0900-\u0DFF\u0E00-\u0EFF\u0F00-\u109F\u1780-\u17FF\uFB1D-\uFDFF\uFE70-\uFEFF\p{M}]");

        public void SetWords(IList<Word> words, Color color, double unsung)
        {
            Inlines.Clear(); Parts.Clear();
            var dim = Color.FromArgb((byte)(color.A * unsung), color.R, color.G, color.B);
            bool rtl = false;
            foreach (var w in words) rtl |= Overlay.IsRtl(w.x);
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            bool joined = false; // previous syllable ran straight into this one (same word)
            for (int wi = 0; wi < words.Count; wi++)
            {
                var w = words[wi];
                string word = w.x.TrimEnd(), space = w.x.Substring(word.Length);
                if (word != "")
                {
                    var p = new Part { W = w };
                    bool joins = space == "" && wi + 1 < words.Count; // next syllable continues this word
                    var letters = new List<string>();
                    var it = StringInfo.GetTextElementEnumerator(word);
                    while (it.MoveNext()) letters.Add((string)it.Current);
                    UIElement el;
                    if (LetterByLetter && w.e - w.t >= LetterMinMs && letters.Count >= 2 && letters.Count <= 16 && !NoSplit.IsMatch(word))
                    {
                        var holder = new TextBlock();
                        double step = (w.e - LetterLeadMs - w.t) / letters.Count; // Spicy: letters finish a little before the word
                        for (int i = 0; i < letters.Count; i++)
                        {
                            var u = MakeUnit(letters[i], color, dim, rtl, Fill != null, w.t + i * step, w.t + (i + 1) * step, w.e, true);
                            p.Units.Add(u);
                            holder.Inlines.Add(new InlineUIContainer(u.Text) { BaselineAlignment = BaselineAlignment.Baseline });
                        }
                        el = holder;
                    }
                    else
                    {
                        var u = MakeUnit(word, color, dim, rtl, Fill != null, w.t, w.e, w.e, false);
                        p.Units.Add(u);
                        el = u.Text;
                    }
                    if (!p.Letters && (joined || joins)) // syllables of one word shrink toward each other, so no gap opens inside the word
                        p.Units[0].Text.RenderTransformOrigin = new Point(joined && joins ? 0.5 : joined ? 0 : 1, 0.6);
                    joined = joins;
                    Inlines.Add(new InlineUIContainer(el) { BaselineAlignment = BaselineAlignment.Baseline });
                    Parts.Add(p);
                }
                else joined = false;
                if (space != "") Inlines.Add(new Run(space));
            }
        }

        static Unit MakeUnit(string text, Color color, Color dim, bool rtl, bool down, double t, double e, double glowEnd, bool letter)
        {
            var a = new GradientStop(color, 0); var b = new GradientStop(dim, 0);
            var brush = new LinearGradientBrush(new GradientStopCollection { new GradientStop(color, 0), a, b, new GradientStop(dim, 1) },
                down ? new Point(0, 0) : new Point(rtl ? 1 : 0, 0), down ? new Point(0, 1) : new Point(rtl ? 0 : 1, 0)); // sweeps follow the reading direction
            var u = new Unit
            {
                T = t, E = e, GlowEnd = glowEnd, Letter = letter, A = a, B = b, Lift = new TranslateTransform(), Grow = new ScaleTransform(),
                Glow = new DropShadowEffect { ShadowDepth = 0, Color = Colors.White, Opacity = 0 },
                Text = new TextBlock { Text = text, RenderTransformOrigin = new Point(0.5, letter ? 0.8 : 0.6), Foreground = brush }, // letters grow from the baseline
            };
            u.Text.RenderTransform = new TransformGroup { Children = { u.Grow, u.Lift } };
            return u;
        }

        // Spicy Lyrics' Spring curves (LyricsAnimator.ts): progress through the word -> value
        static readonly double[,] WordScale = { { 0, 0.95 }, { 0.7, 1.04 }, { 1, 1 } };
        static readonly double[,] LetterScale = { { 0, 0.95 }, { 0.7, 1.09 }, { 1, 1 } }; // Spicy peaks at 1.175; separate letters made that look lumpy
        static readonly double[,] WordY = { { 0, 1 / 100.0 }, { 0.9, -1 / 60.0 }, { 1, 0 } };      // in ems
        static readonly double[,] LetterY = { { 0, 1 / 100.0 }, { 0.9, -1 / 56.0 }, { 1, 0 } };
        static readonly double[,] GlowCurve = { { 0, 0 }, { 0.15, 1 }, { 0.6, 1 }, { 1, 0 } };

        /// <summary>sweep = word-by-word; otherwise the whole line is lit once it starts.</summary>
        public void Update(double pos, bool sweep)
        {
            bool lineLit = Parts.Count > 0 && pos >= Parts[0].W.t - Engine.LeadMs;
            double fill = Fill == null ? 0 : Fill.e <= Fill.t ? (pos >= Fill.t ? 1 : 0) : Clamp((pos - Fill.t) / (Fill.e - Fill.t));
            foreach (var p in Parts)
                foreach (var u in p.Units)
                {
                    if (!sweep)
                    {
                        if (Fill != null) { u.A.Offset = Clamp(fill * (1 + Edge) - Edge); u.B.Offset = Clamp(fill * (1 + Edge)); }
                        else u.A.Offset = u.B.Offset = lineLit ? 1 : 0;
                        u.Lift.Y = 0; u.Grow.ScaleX = u.Grow.ScaleY = 1; u.Text.Effect = null;
                        continue;
                    }
                    double f = u.E <= u.T ? (pos >= u.T ? 1 : 0) : Clamp((pos - u.T) / (u.E - u.T));
                    double lit = u.Letter && f > 0 && f < 1 ? Math.Sin(f * Math.PI / 2) : f;  // letters: easeSinOut, as Spicy
                    double edge = lit * (1 + Edge) - Edge;
                    u.A.Offset = Clamp(edge); u.B.Offset = Clamp(edge + Edge);

                    double scale = Swell ? At(u.Letter ? LetterScale : WordScale, f) : 1;
                    u.Grow.ScaleX = u.Grow.ScaleY = scale;
                    u.Lift.Y = Rise ? FontSize * At(u.Letter ? LetterY : WordY, f) * (u.Letter ? 1.5 : 1) : 0;

                    // a word glows briefly; a letter glows from its start until the whole word is sung, a little softer
                    double g = !Glows ? 0 : u.Letter
                        ? 0.7 * At(GlowCurve, u.GlowEnd <= u.T ? 1 : Clamp((pos - u.T) / (u.GlowEnd - u.T)))
                        : At(GlowCurve, f);
                    if (g > 0.02)
                    {
                        double k = FontSize / RefSize;
                        u.Glow.BlurRadius = k * (u.Letter ? 4 + 4 * g : 4 + 2 * g) * 1.6;
                        u.Glow.Opacity = Math.Min(1, g * (u.Letter ? 0.5 : 0.35) * 1.6); // a bit stronger than on Spotify's dark page: games are busier
                        u.Text.Effect = u.Glow;
                    }
                    else u.Text.Effect = null;
                }
        }

        /// <summary>Smooth piecewise curve through (time, value) keys, flat at each key (like a spring settling).</summary>
        static double At(double[,] keys, double t)
        {
            int n = keys.GetLength(0);
            if (t <= keys[0, 0]) return keys[0, 1];
            for (int i = 1; i < n; i++)
                if (t <= keys[i, 0])
                {
                    double x = (t - keys[i - 1, 0]) / (keys[i, 0] - keys[i - 1, 0]);
                    x = x * x * (3 - 2 * x);
                    return keys[i - 1, 1] + (keys[i, 1] - keys[i - 1, 1]) * x;
                }
            return keys[n - 1, 1];
        }

        static double Clamp(double v) => Math.Max(0, Math.Min(1, v));
    }
}
