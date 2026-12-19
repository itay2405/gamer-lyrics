using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace GamerLyrics
{
    /// <summary>
    /// Transparent, click-through, always-on-top lyrics window. Fixed size: the current line's top sits on the chosen
    /// anchor, so it never moves when other rows (song info, previous/next lines, translations) come and go.
    /// </summary>
    public class Overlay : Window
    {
        readonly Settings s;
        internal readonly Grid grid = new Grid();
        // effect chain, inside out: root (outline 1) < outlineHost (outline 2) < shadowHost < glowHost < fader (cursor fade)
        readonly Border outlineHost = new Border(), shadowHost = new Border(), glowHost = new Border(), fader = new Border();
        readonly Border backdrop = new Border { Width = 0, Height = 0, CacheMode = new BitmapCache(), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, IsHitTestVisible = false };
        internal readonly Grid root = new Grid { Opacity = 0 };
        readonly StackPanel above = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom }, below = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        readonly Canvas ghosts = new Canvas { IsHitTestVisible = false };
        internal readonly TextBlock info = Plain(), prev = Plain(), next = Plain(), hint = Plain();
        readonly TextBlock[] more = { Plain(), Plain() };   // 2nd and 3rd upcoming lines
        internal readonly StackPanel active = new StackPanel(), upcoming = new StackPanel();
        internal readonly StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Rectangle dragFrame = new Rectangle { StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, RadiusX = 12, RadiusY = 12, Visibility = Visibility.Collapsed };
        readonly TranslateTransform slide = new TranslateTransform();
        readonly ScaleTransform grow = new ScaleTransform();
        readonly DispatcherTimer timer = new DispatcherTimer();

        // state from Spotify
        public Song Song { get; private set; } = new Song();
        public int Rev { get; private set; } = -1;
        public readonly Clock Clock = new Clock();
        public DateTime LastBeat { get; private set; } = DateTime.MinValue;
        public bool Connected => (DateTime.Now - LastBeat).TotalSeconds < 3;
        public string Spicy { get; private set; } = "";
        public double Duration { get; private set; }   // Spicy Lyrics status reported by the extension
        public event Action SongChanged;
        public event Action<int> HotKey;

        // ui state
        public bool Instant;                    // self-test: no animations
        public bool Preview { get; set; }       // settings window open: keep the current line up (even paused) to see changes
        public bool Dragging { get; private set; }
        public event Action DragEnded;
        internal bool Showing;
        internal Frame LastFrame = new Frame();
        internal double? TestPos;               // self-test: fixed position
        internal Rect TextBounds = Rect.Empty;
        internal int EffectLayers => new UIElement[] { root, outlineHost, shadowHost, glowHost }.Count(e => e.Effect != null);   // where the text is, in window coordinates (backdrop, cursor fade)
        List<Line> shown = new List<Line>();
        Line shownNext; double? slideNextFrom;
        Song shownSong; int shownSettings = -1, settingsVersion;
        readonly List<(KaraokeText text, bool sweep)> karaoke = new List<(KaraokeText, bool)>();
        string osd = ""; DateTime osdUntil; internal DateTime infoUntil;
        bool fullscreenOk = true, spotifyFront; int ticks;
        IntPtr hwnd;

        public Overlay(Settings settings)
        {
            s = settings;
            Title = "Gamer Lyrics";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
            ResizeMode = ResizeMode.NoResize; // fixed size: the current line never moves when other rows come and go
            Left = -10000; Top = -10000;

            for (int i = 0; i < 3; i++) dots.Children.Add(new Ellipse { Width = 12, Height = 12, Margin = new Thickness(7, 6, 7, 6), Fill = Brushes.White });
            active.RenderTransform = new TransformGroup { Children = { grow, slide } };
            hint.Text = "Drag to move  ·  double-click or right-click when done";
            upcoming.Children.Add(next); foreach (var m in more) upcoming.Children.Add(m);
            above.Children.Add(info); above.Children.Add(prev);
            below.Children.Add(active); below.Children.Add(dots); below.Children.Add(upcoming); below.Children.Add(hint);
            root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(below, 1); Grid.SetRowSpan(ghosts, 2);
            root.Children.Add(ghosts); root.Children.Add(above); root.Children.Add(below);
            root.Margin = new Thickness(24, 0, 24, 0);
            outlineHost.Child = root; shadowHost.Child = outlineHost; glowHost.Child = shadowHost; fader.Child = glowHost;
            grid.Children.Add(backdrop); grid.Children.Add(dragFrame); grid.Children.Add(fader);
            Content = grid;
            TextOptions.SetTextRenderingMode(grid, TextRenderingMode.Grayscale); // ClearType can't blend on a transparent window
            TextOptions.SetTextHintingMode(grid, TextHintingMode.Animated); // the default has no vertical smoothing: stair-steps on curves

            SourceInitialized += (o, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                SetClickThrough(true);
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
                RegisterHotkeys();
                ApplySettings(null); // only now is the display's scaling known
            };
            SizeChanged += (o, e) => Place();
            DpiChanged += (o, e) => Dispatcher.BeginInvoke(new Action(() => ApplySettings(null)), DispatcherPriority.Background);
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (o, e) => Dispatcher.BeginInvoke(new Action(() => ApplySettings(null)));
            MouseLeftButtonDown += (o, e) =>
            {
                if (!Dragging) return;
                if (e.ClickCount == 2) { EndDrag(); return; }
                try { DragMove(); } catch { }
                SavePosition();
            };
            MouseRightButtonUp += (o, e) => { if (Dragging) EndDrag(); };

            timer.Tick += (o, e) => Tick();
            CompositionTarget.Rendering += (o, e) => { if (animating) Sweep(); }; // word sweep at the display's refresh rate
            timer.Interval = TimeSpan.FromMilliseconds(33);
            timer.Start();

            s.Changed += ApplySettings;
            ApplySettings(null);
        }

        static TextBlock Plain() => new TextBlock { TextWrapping = TextWrapping.Wrap };

        // =====================================================================================
        // settings -> visuals
        // =====================================================================================
        double factor = 1;                      // our sizes are made for a 1080p screen; laptops and 4K get the same share of the screen
        double Fs => s.FontSize * factor;
        internal (double width, double height)? TestScreen;   // self-test: pretend to be on this screen (WPF units)

        void ApplySettings(string changed)
        {
            if (changed == nameof(Settings.Hotkeys)) RegisterHotkeys();
            settingsVersion++;
            var bounds = ScreenFor(s.Monitor).Bounds;
            double dpi = hwnd != IntPtr.Zero ? VisualTreeHelper.GetDpi(this).DpiScaleX : 1;
            var (screenW, screenH) = TestScreen ?? (bounds.Width / dpi, bounds.Height / dpi);
            factor = Settings.SizeFactor(screenW, screenH);
            var family = new FontFamily(s.Font);
            var color = TextColor();
            var brush = new SolidColorBrush(color);
            double ls = s.LineSpacing;
            foreach (var t in new[] { info, prev, next, hint }.Concat(more))
            {
                t.FontFamily = family; t.Foreground = brush; t.FontWeight = FontWeights.Normal;
            }
            foreach (var t in more.Concat(new[] { next, prev })) t.FontWeight = WeightOf(s.Weight); // same letters as the current line, so nothing jumps when one becomes the other
            info.FontSize = Math.Max(12, Math.Round(Fs * s.InfoSize)); info.Opacity = 0.85; info.Margin = new Thickness(0, 0, 0, Fs * 0.22 * ls);
            prev.FontSize = Math.Max(10, Math.Round(Fs * s.NextSize)); prev.Opacity = s.NextOpacity; prev.Margin = new Thickness(0, 0, 0, Fs * 0.2 * ls);
            for (int i = 0; i < 3; i++)
            {
                var t = i == 0 ? next : more[i - 1];
                t.FontSize = Math.Max(10, Math.Round(Fs * s.NextSize));
                t.Opacity = s.NextOpacity * (1 - 0.3 * i); // further lines fade out
                t.Margin = new Thickness(0, i == 0 ? Fs * 0.26 * ls : Fs * 0.1 * ls, 0, 0);
            }
            hint.FontSize = 16; hint.FontWeight = FontWeights.SemiBold; hint.Margin = new Thickness(0, 10, 0, 0);
            foreach (Ellipse d in dots.Children) { d.Width = d.Height = Math.Max(8, Fs * 0.24); d.Fill = brush; }

            // effects stack: outline hugs the letters, shadow lifts them off the scene, glow sits outside
            root.Effect = s.Outline ? new DropShadowEffect { BlurRadius = s.OutlineWidth * factor, ShadowDepth = 0, Opacity = 1, Color = Colors.Black, RenderingBias = RenderingBias.Quality } : null;
            outlineHost.Effect = s.Outline ? new DropShadowEffect { BlurRadius = s.OutlineWidth * 2 * factor, ShadowDepth = 0, Opacity = 1, Color = Colors.Black } : null;
            shadowHost.Effect = s.Shadow ? new DropShadowEffect { BlurRadius = (6 + 16 * s.ShadowStrength) * factor, ShadowDepth = (1 + 2 * s.ShadowStrength) * factor, Direction = 270, Opacity = 0.45 + 0.5 * s.ShadowStrength, Color = Colors.Black } : null;
            glowHost.Effect = s.Glow ? new DropShadowEffect { BlurRadius = Fs * (0.25 + 0.35 * s.GlowStrength), ShadowDepth = 0, Opacity = 0.35 + 0.6 * s.GlowStrength, Color = color } : null;
            backdrop.Background = new SolidColorBrush(Color.FromArgb((byte)(255 * s.BackdropOpacity), 8, 6, 10));
            backdrop.CornerRadius = new CornerRadius(Math.Max(10, Fs * 0.35));
            backdrop.Effect = new BlurEffect { Radius = Math.Max(8, Fs * 0.3) }; // soft edges

            var align = AlignOf(s.Align);
            foreach (var t in new[] { info, prev, next, hint }.Concat(more)) t.TextAlignment = align;
            dots.HorizontalAlignment = s.Align == "Left" ? HorizontalAlignment.Left : s.Align == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            active.RenderTransformOrigin = new Point(s.Align == "Left" ? 0 : s.Align == "Right" ? 1 : 0.5, 0);
            dragFrame.Stroke = new SolidColorBrush(Color.FromRgb(0xC2, 0x18, 0x3A));
            Width = screenW * s.Width + 48;
            Height = Fs * 16 * Math.Max(1, ls * 0.8) + 40; // half above the anchor, half below: room for wrapped lines, extras and upcoming lines
            shown = null; // rebuild lines with the new style
            Tick();
            if (Showing) Fade(root, s.Opacity, 200);
            Place();
        }

        Color TextColor()
        {
            try { return (Color)ColorConverter.ConvertFromString(s.AlbumColor && !string.IsNullOrEmpty(Song.color) ? Song.color : s.Color); }
            catch { return Colors.White; }
        }

        static FontWeight WeightOf(string w) => w == "Normal" ? FontWeights.Normal : w == "Bold" ? FontWeights.Bold : w == "Black" ? FontWeights.Black : FontWeights.SemiBold;
        static TextAlignment AlignOf(string a) => a == "Left" ? TextAlignment.Left : a == "Right" ? TextAlignment.Right : TextAlignment.Center;
        static TextAlignment AgentAlign(string agent) => agent == "v2" ? TextAlignment.Right : agent == "g" ? TextAlignment.Center : TextAlignment.Left;
        static Screen ScreenFor(string device) => Screen.AllScreens.FirstOrDefault(x => x.DeviceName == device) ?? Screen.PrimaryScreen;

        /// <summary>Keeps the window at the anchor point (physical pixels) whatever size the text is.</summary>
        public void Place()
        {
            if (hwnd == IntPtr.Zero || Dragging) return;
            var b = ScreenFor(s.Monitor).Bounds;
            Native.GetWindowRect(hwnd, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            double ax = b.Left + s.PosX * b.Width, ay = b.Top + s.PosY * b.Height;
            double x = s.Align == "Left" ? ax : s.Align == "Right" ? ax - w : ax - w / 2.0;
            double y = ay - h / 2.0;
            x = Math.Max(b.Left, Math.Min(b.Right - w, x)); // vertically it may hang off-screen: the text itself stays put
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // =====================================================================================
        // incoming data
        // =====================================================================================
        /// <summary>Heartbeat from Spotify. Returns the lyrics revision we now hold.</summary>
        public int Receive(Beat b)
        {
            bool newTrack = b.track != Song.track, wasLoading = Song.source == "loading";
            if (b.song != null && b.song.track == b.track)
            {
                bool colorChanged = b.song.color != Song.color;
                Song = b.song; Rev = b.rev; shown = null;
                if (colorChanged && s.AlbumColor) ApplySettings(null);
                SongChanged?.Invoke();
            }
            else if (newTrack) { Song = new Song { track = b.track, source = "loading" }; Rev = -1; shown = null; SongChanged?.Invoke(); }
            if (newTrack && b.track != "") infoUntil = DateTime.Now.AddSeconds(5);
            else if (Unavailable && wasLoading) infoUntil = DateTime.Now.AddSeconds(5); // the "unavailable" notice gets its own few seconds
            if (b.spicy != "") Spicy = b.spicy;
            Duration = b.dur;
            Clock.Report(b.track, b.pos, b.playing);
            LastBeat = DateTime.Now;
            return Rev;
        }

        public void Osd(string message) { osd = message; osdUntil = DateTime.Now.AddSeconds(2.5); Tick(); }

        // =====================================================================================
        // per-frame
        // =====================================================================================
        internal void Tick()
        {
            if (++ticks % 15 == 0)
            {
                fullscreenOk = !s.OnlyOverFullscreen || Preview || Dragging || Native.ForegroundIsFullscreen();
                spotifyFront = s.HideOverSpotify && !Preview && !Dragging && Native.ForegroundProcessName() == "Spotify";
                if (hwnd != IntPtr.Zero && ticks % 60 == 0) // every ~2 s: some games put themselves on top too
                    Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }

            var now = DateTime.Now;
            bool live = Connected && (Clock.Playing || !s.HideWhenPaused || Preview || Dragging) && Song.lines.Count > 0;
            var song = Song;
            double pos = Position();
            var f = live && s.Enabled ? Engine.At(song, pos, Math.Max(1, s.NextLines)) : new Frame();
            LastFrame = f;

            // ---- lines ----
            if (shown == null || shownSong != song || shownSettings != settingsVersion || !f.Active.SequenceEqual(shown))
            {
                var before = shownSong == song && shownSettings == settingsVersion ? shown : null;
                var wasNext = shownNext;
                bool animate = !Instant && s.Animations && before != null;
                bool replaced = animate && before.Count > 0 && !f.Active.Intersect(before).Any();
                bool nextUp = animate && wasNext != null && upcoming.Visibility == Visibility.Visible && next.Visibility == Visibility.Visible;
                double nextY = nextUp ? next.TranslatePoint(new Point(), below).Y : 0; // where the waiting line is right now
                if (replaced) Ghost(active);
                if (animate && dots.Visibility == Visibility.Visible) Ghost(dots);
                shown = f.Active.ToList(); shownSong = song; shownSettings = settingsVersion;
                BuildActive(song, f.Active, before);
                // the line that was waiting underneath glides up into place; anything else rises in
                bool glide = nextUp && f.Active.Contains(wasNext);
                double rise = glide ? nextY : Fs * 0.35;
                if (animate && f.Active.Count > 0 && (replaced || before.Count == 0))
                {
                    Enter(rise, glide ? next.FontSize / Fs : 1, glide ? next.Opacity * upcoming.Opacity : 0);
                    if (s.ShowPrevious) Appear(prev, Fs * 0.25);
                }
                if (animate && f.Next != wasNext) Appear(upcoming, rise); // follows one row behind, so the lines scroll as one and the row never sits empty
                else if (nextUp) slideNextFrom = nextY; // same line, new place (a break starts or ends): move it, don't jump
            }
            Sweep(pos);
            shownNext = f.Next;

            SetText(prev, s.ShowPrevious && f.Previous != null && f.Active.Count > 0 ? DisplayText(f.Previous) : "");
            bool duet = s.Duet && song.IsDuet; // previews sit on their singer's side too
            for (int i = 0; i < 3; i++)
            {
                var t = i == 0 ? next : more[i - 1];
                var l = i < s.NextLines && i < f.Upcoming.Count ? f.Upcoming[i] : null;
                SetText(t, l != null ? DisplayText(l) : "");
                FixRtl(t, duet && l != null ? AgentAlign(l.agent) : AlignOf(s.Align));
            }
            FixRtl(prev, duet && f.Previous != null ? AgentAlign(f.Previous.agent) : AlignOf(s.Align));
            upcoming.Visibility = next.Visibility;

            // ---- interlude countdown ----
            bool inter = s.Interlude && f.InterludeProgress >= 0;
            if (inter && dots.Visibility != Visibility.Visible && !Instant && s.Animations) Appear(dots, Fs * 0.25);
            dots.Visibility = inter ? Visibility.Visible : Visibility.Collapsed;
            if (inter)
            {
                for (int i = 0; i < 3; i++)
                {
                    double p = Math.Max(0, Math.Min(1, f.InterludeProgress * 3 - i));
                    var d = (Ellipse)dots.Children[i];
                    d.Opacity = 0.25 + 0.75 * p;
                    double pulse = f.InterludeRemainingMs < 1500 ? 1 + 0.15 * Math.Sin(pos / 120.0) : 1;
                    d.RenderTransformOrigin = new Point(0.5, 0.5);
                    d.RenderTransform = new ScaleTransform(pulse * (0.8 + 0.2 * p), pulse * (0.8 + 0.2 * p));
                }
            }

            if (slideNextFrom is double from)
            {
                slideNextFrom = null;
                upcoming.RenderTransform = null; below.UpdateLayout();
                Shift(upcoming, from - next.TranslatePoint(new Point(), below).Y);
            }

            // ---- song info / messages ----
            string top = "";
            if (now < osdUntil) top = osd;
            else if (s.Enabled && Connected && (Clock.Playing || !s.HideWhenPaused || Preview) && Song.track != "" && (Unavailable ? now < infoUntil || Preview : s.SongInfo == "always" || now < infoUntil || Preview)) top = SongLine(now < infoUntil, Song);
            SetText(info, top);
            hint.Visibility = Dragging ? Visibility.Visible : Visibility.Collapsed;

            bool hasLyrics = karaoke.Count > 0 || inter;
            bool show = (s.Enabled && fullscreenOk && !spotifyFront && (hasLyrics || top != "")) || now < osdUntil || Dragging;
            if (show != Showing) { Showing = show; Fade(root, show ? (Dragging ? Math.Max(0.6, s.Opacity) : s.Opacity) : 0, show ? 250 : 450); }
            dragFrame.Visibility = Dragging ? Visibility.Visible : Visibility.Collapsed;

            // ---- backdrop + fade when the mouse points at the lyrics ----
            if ((s.Backdrop || s.FadeNearCursor) && (Instant || ticks % 8 == 0)) MeasureText();
            double fadeTo = s.FadeNearCursor && Showing && !Dragging && !Preview && CursorOverText() ? 0.15 : 1;
            fader.Opacity += (fadeTo - fader.Opacity) * (Instant ? 1 : 0.3);
            double backdropTo = s.Backdrop && Showing && !TextBounds.IsEmpty ? fader.Opacity : 0;
            backdrop.Opacity += (backdropTo - backdrop.Opacity) * (Instant ? 1 : 0.25);

            // fast frames only while something animates; idle otherwise (cheap while gaming)
            animating = !Instant && Showing && karaoke.Count > 0 && Clock.Playing;
            var want = TimeSpan.FromMilliseconds(Showing && (karaoke.Count > 0 || inter) && Clock.Playing ? 33 : 150);
            if (timer.Interval != want) timer.Interval = want;
        }

        /// <summary>No timed lyrics anywhere: a short notice, then the overlay stays hidden for this song.</summary>
        bool Unavailable => Song.lines.Count == 0 && Song.source != "loading";

        double Position() => TestPos ?? Clock.Now + s.OffsetFor(Song.track);

        bool animating;
        void Sweep(double? at = null)
        {
            double pos = at ?? Position();
            foreach (var (text, sweep) in karaoke) text.Update(pos, sweep);
        }

        string SongLine(bool justChanged, Song song)
        {
            var parts = new List<string>();
            if (s.ShowTitle && song.title != "") parts.Add(song.title);
            if (s.ShowArtist && song.artist != "") parts.Add(song.artist);
            string line = parts.Count > 0 ? "♫  " + string.Join("  ·  ", parts) : "";
            if (justChanged)
            {
                string note = Unavailable ? "lyrics unavailable for this song" : "";
                if (note != "") line = (line == "" ? "♫  " : line + "  —  ") + note;
            }
            return line;
        }

        /// <summary>Text for preview lines (previous/next): translation or romanization when set to replace.</summary>
        string DisplayText(Line l) =>
            s.Translate == "replace" && l.trans != "" ? l.trans : s.Romanize == "replace" && l.roman != "" ? l.roman : l.text;

        void BuildActive(Song song, List<Line> lines, List<Line> before)
        {
            active.Children.Clear(); karaoke.Clear();
            bool duet = s.Duet && song.IsDuet;
            var color = TextColor();
            var family = new FontFamily(s.Font);
            var weight = WeightOf(s.Weight);
            double ls = s.LineSpacing, extra = s.ExtraSize;
            active.Width = duet ? Width - 48 : double.NaN; // duets use the full width so singers can sit on opposite sides

            foreach (var l in lines)
            {
                var align = duet ? AgentAlign(l.agent) : AlignOf(s.Align);
                var block = new StackPanel { Margin = new Thickness(0, active.Children.Count > 0 ? Fs * 0.25 * ls : 0, 0, 0) };
                bool timed = l.words != null;
                bool sweep = s.Karaoke && timed; // line timing only: the line lights as a whole, never guessed words
                bool rom = s.Romanize != "off" && l.roman != "";
                bool tr = s.Translate != "off" && l.trans != "";

                List<Word> mainWords, romanWords = rom ? l.romanWords ?? Engine.Spread(l.roman, l, true) : null;
                if (tr && s.Translate == "replace") mainWords = Engine.Spread(l.trans, l, true);
                else if (rom && s.Romanize == "replace") mainWords = romanWords;
                else mainWords = timed ? l.words : Engine.Spread(l.text, l, true);

                var main = Karaoke(mainWords, Fs, weight, family, color, align, sweep && (mainWords == l.words || mainWords == l.romanWords), 1); // a translation has no word times: its words come in another order
                block.Children.Add(main);
                if (s.BackgroundVocals && l.bg != null)
                {
                    var bgLine = new Line { t = l.bg.t, e = l.bg.e, words = l.bg.words };
                    var words = rom && s.Romanize == "replace" && l.bg.roman != "" ? l.bg.romanWords ?? Engine.Spread(l.bg.roman, bgLine, true)
                        : l.bg.words ?? Engine.Spread(l.bg.text, bgLine, true);
                    var bg = Karaoke(words, Math.Round(Fs * extra * 1.05), FontWeights.Normal, family, color, align, sweep && (words == l.bg.words || words == l.bg.romanWords), 0.8);
                    bg.FontStyle = FontStyles.Italic;
                    block.Children.Add(bg);
                }
                bool romBelow = rom && (s.Romanize == "below" || (s.Romanize == "replace" && tr && s.Translate == "replace"));
                if (romBelow) block.Children.Add(Karaoke(romanWords, Math.Round(Fs * extra), FontWeights.Normal, family, color, align, sweep && romanWords == l.romanWords, 0.85));
                if (tr && s.Translate == "below")
                {
                    var t = new TextBlock { Text = l.trans, FontSize = Math.Round(Fs * extra * 0.95), FontFamily = family, FontStyle = FontStyles.Italic,
                        Foreground = new SolidColorBrush(color), Opacity = 0.75, TextWrapping = TextWrapping.Wrap, TextAlignment = align, Margin = new Thickness(0, 2 * ls, 0, 0) };
                    FixRtl(t);
                    block.Children.Add(t);
                }
                // a singer joining mid-line fades in on their own; lines already on screen stay put
                if (!Instant && s.Animations && before != null && before.Count > 0 && before.Intersect(lines).Any() && !before.Contains(l))
                    block.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)));
                active.Children.Add(block);
            }
        }

        KaraokeText Karaoke(IList<Word> words, double size, FontWeight weight, FontFamily family, Color color, TextAlignment align, bool sweep, double opacity)
        {
            var k = new KaraokeText { FontSize = size, FontWeight = weight, FontFamily = family, Opacity = opacity, TextAlignment = align,
                Rise = s.WordRise, Glows = s.WordGlow, Swell = s.WordSwell, LetterByLetter = s.LetterKaraoke && opacity >= 1 }; // backing vocals aren't split (as Spicy)
            k.SetWords(words, color, s.Unsung);
            if (k.FlowDirection == FlowDirection.RightToLeft && align != TextAlignment.Center) // alignment is mirrored under RTL
                k.TextAlignment = align == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left;
            karaoke.Add((k, sweep));
            return k;
        }

        static readonly Regex Rtl = new Regex(@"[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFF]");
        public static bool IsRtl(string text) => text != null && Rtl.IsMatch(text);

        void SetText(TextBlock tb, string text)
        {
            if (tb.Text != text) { tb.Text = text; FixRtl(tb); }
            tb.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Right-to-left text flips the meaning of Left/Right: keep it on the side we want.</summary>
        void FixRtl(TextBlock tb, TextAlignment? want = null)
        {
            bool rtl = IsRtl(tb.Text);
            var a = want ?? (tb == info || tb == hint ? AlignOf(s.Align) : tb.TextAlignment);
            if (want == null && tb.FlowDirection == FlowDirection.RightToLeft && a != TextAlignment.Center) a = a == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left; // undo an earlier mirror
            tb.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (rtl && a != TextAlignment.Center) a = a == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left;
            tb.TextAlignment = a;
        }

        // =====================================================================================
        // motion
        // =====================================================================================
        void Fade(UIElement el, double to, int ms)
        {
            if (Instant) { el.BeginAnimation(OpacityProperty, null); el.Opacity = to; return; }
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase() });
        }

        static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
        const int GlideMs = 420;

        /// <summary>The new line arrives from where it was waiting (dy below, at the upcoming size and brightness).</summary>
        void Enter(double dy, double fromScale, double fromOpacity)
        {
            var d = TimeSpan.FromMilliseconds(GlideMs);
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, d) { EasingFunction = Out });
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(fromScale, 1, d) { EasingFunction = Out });
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(fromScale, 1, d) { EasingFunction = Out });
            active.BeginAnimation(OpacityProperty, new DoubleAnimation(fromOpacity, 1, d) { EasingFunction = Out });
        }

        /// <summary>New text fades in. It starts invisible at once: any delay would flash it at full brightness first.</summary>
        void Appear(FrameworkElement el, double fromY)
        {
            Shift(el, fromY);
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(GlideMs)) { EasingFunction = Out });
        }

        static void Shift(FrameworkElement el, double fromY)
        {
            var t = new TranslateTransform();
            el.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, TimeSpan.FromMilliseconds(GlideMs)) { EasingFunction = Out });
        }

        /// <summary>A picture of the outgoing line drifts up and fades while the next one takes its place.</summary>
        void Ghost(FrameworkElement el)
        {
            try
            {
                double w = el.ActualWidth, h = el.ActualHeight;
                if (w < 1 || h < 1) return;
                var dpi = VisualTreeHelper.GetDpi(this);
                var pad = Fs * 0.3; // room for rising words and their glow
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawRectangle(new VisualBrush(el) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
                        ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, -pad, w, h + pad * 2) }, null, new Rect(0, 0, w, h + pad * 2));
                var rtb = new RenderTargetBitmap(Math.Max(1, (int)(w * dpi.DpiScaleX)), Math.Max(1, (int)((h + pad * 2) * dpi.DpiScaleY)), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                rtb.Render(dv); rtb.Freeze();
                var at = el.TranslatePoint(new Point(0, -pad), ghosts);
                var img = new Image { Source = rtb, Width = w, Height = h + pad * 2, Opacity = el.Opacity };
                Canvas.SetLeft(img, at.X); Canvas.SetTop(img, at.Y);
                var t = new TranslateTransform(); img.RenderTransform = t;
                ghosts.Children.Add(img);
                var d = TimeSpan.FromMilliseconds(GlideMs);
                t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -Math.Min(h, Fs * 1.1), d) { EasingFunction = Out });
                var fade = new DoubleAnimation(img.Opacity, 0, TimeSpan.FromMilliseconds(GlideMs * 0.8)) { EasingFunction = Out };
                fade.Completed += (o, e) => ghosts.Children.Remove(img);
                img.BeginAnimation(OpacityProperty, fade);
            }
            catch { } // a missed ghost is only a missed flourish
        }

        // =====================================================================================
        // text bounds: backdrop size and cursor fade
        // =====================================================================================
        internal void MeasureText()
        {
            var r = Rect.Empty;
            foreach (FrameworkElement el in new FrameworkElement[] { info, prev, active, dots, upcoming })
            {
                if (el.Visibility != Visibility.Visible || el.ActualWidth < 1 || !el.IsDescendantOf(grid)) continue;
                var b = VisualTreeHelper.GetDescendantBounds(el);
                if (b.IsEmpty) continue;
                var shift = el == active ? new Vector(-slide.X, -slide.Y) : new Vector(); // measure where the line settles, not mid-glide
                b = el.TransformToAncestor(grid).TransformBounds(b); b.Offset(shift);
                r.Union(b);
            }
            if (!r.IsEmpty) r.Inflate(Fs * 0.55, Fs * 0.3);
            TextBounds = r;
            if (r.IsEmpty) return;
            var to = new Thickness(r.X, r.Y, 0, 0);
            if (Instant || backdrop.Width < 1) // first time (or self-test): jump there
            {
                backdrop.BeginAnimation(WidthProperty, null); backdrop.BeginAnimation(HeightProperty, null); backdrop.BeginAnimation(MarginProperty, null);
                backdrop.Width = r.Width; backdrop.Height = r.Height; backdrop.Margin = to;
                return;
            }
            if (Math.Abs(backdrop.Width - r.Width) + Math.Abs(backdrop.Height - r.Height) + Math.Abs(backdrop.Margin.Top - r.Y) + Math.Abs(backdrop.Margin.Left - r.X) < 2) return;
            var d = TimeSpan.FromMilliseconds(260);
            Animate(backdrop, WidthProperty, r.Width, d); Animate(backdrop, HeightProperty, r.Height, d);
            backdrop.BeginAnimation(MarginProperty, new ThicknessAnimation(to, d) { EasingFunction = Out });
        }
        static void Animate(UIElement el, DependencyProperty p, double to, TimeSpan d) =>
            el.BeginAnimation(p, new DoubleAnimation(to, d) { EasingFunction = Out });

        bool CursorOverText()
        {
            if (hwnd == IntPtr.Zero || TextBounds.IsEmpty || !Native.CursorVisible(out var x, out var y)) return false; // games hide the cursor
            try
            {
                var p = PointFromScreen(new Point(x, y));
                return TextBounds.Contains(p);
            }
            catch { return false; }
        }

        // =====================================================================================
        // drag to position
        // =====================================================================================
        public void BeginDrag()
        {
            if (Dragging || hwnd == IntPtr.Zero) return;
            Dragging = true;
            SetClickThrough(false);
            grid.Background = new SolidColorBrush(Color.FromArgb(70, 10, 6, 14));
            Cursor = Cursors.SizeAll;
            Tick();
        }

        public void EndDrag()
        {
            if (!Dragging) return;
            Dragging = false;
            SetClickThrough(true);
            grid.Background = Brushes.Transparent;
            Cursor = null;
            SavePosition();
            Showing = !Showing; // force the fade target to refresh
            Tick();
            DragEnded?.Invoke();
        }

        void SavePosition()
        {
            Native.GetWindowRect(hwnd, out var r);
            var scr = Screen.FromRectangle(new System.Drawing.Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            var b = scr.Bounds;
            double ax = s.Align == "Left" ? r.Left : s.Align == "Right" ? r.Right : (r.Left + r.Right) / 2.0;
            s.Monitor = scr.Primary ? "" : scr.DeviceName;
            s.PosX = Math.Round((ax - b.Left) / b.Width, 4);
            s.PosY = Math.Round(((r.Top + r.Bottom) / 2.0 - b.Top) / b.Height, 4);
        }

        void SetClickThrough(bool on)
        {
            int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            ex = on ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, ex);
            IsHitTestVisible = !on;
        }

        // =====================================================================================
        void RegisterHotkeys()
        {
            if (hwnd == IntPtr.Zero) return;
            for (int id = 1; id <= 5; id++) Native.UnregisterHotKey(hwnd, id);
            if (!s.Hotkeys) return;
            uint m = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT;
            Native.RegisterHotKey(hwnd, 1, m, 0x4C); // L      show / hide
            Native.RegisterHotKey(hwnd, 2, m, 0x26); // Up     more visible
            Native.RegisterHotKey(hwnd, 3, m, 0x28); // Down   more faded
            Native.RegisterHotKey(hwnd, 4, m, 0x27); // Right  lyrics earlier
            Native.RegisterHotKey(hwnd, 5, m, 0x25); // Left   lyrics later
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312) { HotKey?.Invoke(wParam.ToInt32()); handled = true; } // WM_HOTKEY
            return IntPtr.Zero;
        }

        /// <summary>PNG of the overlay content (self-test, README preview, /snapshot.png).</summary>
        public byte[] Snapshot()
        {
            // a window that was never shown (self-test) would lay the grid out at a stale size: render it on its own
            bool detach = hwnd == IntPtr.Zero;
            if (detach) { Content = null; InvalidateTree(grid); }
            try
            {
                var size = new Size(Width, Height);
                if (detach) { grid.Measure(size); grid.Arrange(new Rect(size)); grid.UpdateLayout(); MeasureText(); Tick(); grid.UpdateLayout(); }
                var dpi = VisualTreeHelper.GetDpi(grid);
                var rtb = new RenderTargetBitmap(Math.Max(1, (int)(size.Width * dpi.DpiScaleX)), Math.Max(1, (int)(size.Height * dpi.DpiScaleY)),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                rtb.Render(grid);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(Crop(rtb)));
                using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
            }
            finally { if (detach) Content = grid; }
        }

        /// <summary>Trims the empty transparent area around the text (keeps a small margin).</summary>
        static BitmapSource Crop(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight, x0 = w, y0 = h, x1 = -1, y1 = -1;
            var px = new byte[w * h * 4]; b.CopyPixels(px, w * 4, 0);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 8) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (x1 < 0) return b;
            const int pad = 16;
            x0 = Math.Max(0, x0 - pad); y0 = Math.Max(0, y0 - pad); x1 = Math.Min(w - 1, x1 + pad); y1 = Math.Min(h - 1, y1 + pad);
            return new CroppedBitmap(b, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
        }

        static void InvalidateTree(DependencyObject d)
        {
            if (d is UIElement u) u.InvalidateMeasure();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) InvalidateTree(VisualTreeHelper.GetChild(d, i));
        }
    }
}
