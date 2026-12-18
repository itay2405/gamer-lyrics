using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace GamerLyrics
{
    /// <summary>
    /// A line of text whose words light up as they are sung: each word is a Run painted with a
    /// horizontal gradient (sung colour → unsung colour) whose edge moves with the playback position.
    /// </summary>
    public class KaraokeText : TextBlock
    {
        const double Edge = 0.18; // soft edge of the sweep, as a fraction of the word
        readonly List<(Word w, GradientStop a, GradientStop b)> parts = new List<(Word, GradientStop, GradientStop)>();

        public KaraokeText() { TextWrapping = TextWrapping.Wrap; }

        public void SetWords(IList<Word> words, Color color, double unsung)
        {
            Inlines.Clear(); parts.Clear();
            var lit = color;
            var dim = Color.FromArgb((byte)(color.A * unsung), color.R, color.G, color.B);
            bool rtl = false;
            foreach (var w in words) rtl |= Overlay.IsRtl(w.x);
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            foreach (var w in words)
            {
                var a = new GradientStop(lit, 0); var b = new GradientStop(dim, 0);
                var brush = new LinearGradientBrush(new GradientStopCollection { new GradientStop(lit, 0), a, b, new GradientStop(dim, 1) }, 0);
                Inlines.Add(new Run(w.x) { Foreground = brush });
                parts.Add((w, a, b));
            }
        }

        /// <summary>sweep = word-by-word; otherwise the whole line is lit once it starts.</summary>
        public void Update(double pos, bool sweep)
        {
            foreach (var (w, a, b) in parts)
            {
                double f;
                if (!sweep) f = parts.Count > 0 && pos >= parts[0].w.t - Engine.LeadMs ? 1 : 0;
                else f = w.e <= w.t ? (pos >= w.t ? 1 : 0) : Math.Max(0, Math.Min(1, (pos - w.t) / (w.e - w.t)));
                double p = f * (1 + Edge) - Edge;
                a.Offset = Math.Max(0, Math.Min(1, p));
                b.Offset = Math.Max(0, Math.Min(1, p + Edge));
            }
        }
    }
}
