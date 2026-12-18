using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace GamerLyrics
{
    /// <summary>
    /// A line whose words light up as they are sung, Spicy Lyrics style: each word is its own element with a soft
    /// gradient sweep, rises slightly as it is sung, glows while it is being sung, and swells a little on held notes.
    /// Words sit in InlineUIContainers so the line still wraps, aligns and flows right-to-left like normal text.
    /// </summary>
    public class KaraokeText : TextBlock
    {
        const double Edge = 0.25; // soft edge of the sweep, as a fraction of the word

        public class Part
        {
            public Word W; public TextBlock Text; public GradientStop A, B;
            public TranslateTransform Lift; public ScaleTransform Grow; public DropShadowEffect Glow;
        }
        public readonly List<Part> Parts = new List<Part>();

        public KaraokeText() { TextWrapping = TextWrapping.Wrap; }

        public void SetWords(IList<Word> words, Color color, double unsung)
        {
            Inlines.Clear(); Parts.Clear();
            var dim = Color.FromArgb((byte)(color.A * unsung), color.R, color.G, color.B);
            bool rtl = false;
            foreach (var w in words) rtl |= Overlay.IsRtl(w.x);
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            foreach (var w in words)
            {
                string word = w.x.TrimEnd(), space = w.x.Substring(word.Length);
                if (word != "")
                {
                    var a = new GradientStop(color, 0); var b = new GradientStop(dim, 0);
                    var p = new Part
                    {
                        W = w, A = a, B = b, Lift = new TranslateTransform(), Grow = new ScaleTransform(),
                        Glow = new DropShadowEffect { ShadowDepth = 0, Color = color, Opacity = 0 },
                        Text = new TextBlock
                        {
                            Text = word, RenderTransformOrigin = new Point(0.5, 0.75),
                            Foreground = new LinearGradientBrush(new GradientStopCollection { new GradientStop(color, 0), a, b, new GradientStop(dim, 1) }, 0),
                        },
                    };
                    p.Text.RenderTransform = new TransformGroup { Children = { p.Grow, p.Lift } };
                    Inlines.Add(new InlineUIContainer(p.Text) { BaselineAlignment = BaselineAlignment.Baseline });
                    Parts.Add(p);
                }
                if (space != "") Inlines.Add(new Run(space));
            }
        }

        public bool Rise = true, Glows = true, Swell = true; // word motion (settings > Karaoke)

        /// <summary>sweep = word-by-word; otherwise the whole line is lit once it starts.</summary>
        public void Update(double pos, bool sweep)
        {
            foreach (var p in Parts)
            {
                var w = p.W;
                double f;
                if (!sweep) f = Parts.Count > 0 && pos >= Parts[0].W.t - Engine.LeadMs ? 1 : 0;
                else f = w.e <= w.t ? (pos >= w.t ? 1 : 0) : Clamp((pos - w.t) / (w.e - w.t));
                double edge = f * (1 + Edge) - Edge;
                p.A.Offset = Clamp(edge); p.B.Offset = Clamp(edge + Edge);
                if (!sweep) { p.Lift.Y = 0; p.Grow.ScaleX = p.Grow.ScaleY = 1; p.Text.Effect = null; continue; }

                double ease = f * f * (3 - 2 * f);
                p.Lift.Y = Rise ? -FontSize * 0.06 * ease : 0;                            // sung words rise
                double swell = Swell && w.e - w.t > 900 ? 0.06 * Math.Sin(Math.PI * f) : 0; // held notes swell
                p.Grow.ScaleX = p.Grow.ScaleY = 1 + swell;
                double glow = !Glows || f <= 0 ? 0 : f < 1 ? Math.Min(1, f * 5) : Clamp(1 - (pos - w.e) / 450); // glow while singing, fade after
                if (glow > 0.02) { p.Glow.BlurRadius = FontSize * (0.3 + 0.25 * swell / 0.06); p.Glow.Opacity = 0.85 * glow; p.Text.Effect = p.Glow; }
                else p.Text.Effect = null;
            }
        }

        static double Clamp(double v) => Math.Max(0, Math.Min(1, v));
    }
}
