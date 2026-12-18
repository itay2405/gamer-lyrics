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
    /// <summary>Transparent, click-through, always-on-top lyrics window. Sizes itself to the text and sits at the chosen anchor.</summary>
    public class Overlay : Window
    {
        readonly Settings s;
        internal readonly Grid grid = new Grid();
        internal readonly Grid root = new Grid { Opacity = 0 };
        readonly StackPanel above = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom }, below = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        internal readonly TextBlock info = Plain(), prev = Plain(), next = Plain(), hint = Plain();
        internal readonly StackPanel active = new StackPanel();
        internal readonly StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Rectangle dragFrame = new Rectangle { StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, RadiusX = 12, RadiusY = 12, Visibility = Visibility.Collapsed };
        readonly TranslateTransform slide = new TranslateTransform();
        readonly DispatcherTimer timer = new DispatcherTimer();

        // state from Spotify
        public Song Song { get; private set; } = new Song();
        public int Rev { get; private set; } = -1;
        public readonly Clock Clock = new Clock();
        public DateTime LastBeat { get; private set; } = DateTime.MinValue;
        public bool Connected => (DateTime.Now - LastBeat).TotalSeconds < 3;
        public event Action SongChanged;
        public event Action<int> HotKey;

        // ui state
        public bool Instant;                    // self-test: no animations
        public bool Preview { get; set; }       // settings window open: show a demo when nothing plays
        public bool Dragging { get; private set; }
        public event Action DragEnded;
        internal bool Showing;
        internal Frame LastFrame = new Frame();
        internal double? TestPos;               // self-test: fixed position
        List<Line> shown = new List<Line>();
        Song shownSong; int shownSettings = -1, settingsVersion;
        readonly List<(KaraokeText text, bool sweep)> karaoke = new List<(KaraokeText, bool)>();
        string osd = ""; DateTime osdUntil, infoUntil;
        bool fullscreenOk = true; int ticks;
        IntPtr hwnd;
        static readonly Song Demo = MakeDemo();
        readonly System.Diagnostics.Stopwatch demoClock = System.Diagnostics.Stopwatch.StartNew();

        public Overlay(Settings settings)
        {
            s = settings;
            Title = "Gamer Lyrics";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
            ResizeMode = ResizeMode.NoResize; // fixed size: the current line never moves when other rows come and go
            Left = -10000; Top = -10000;

            for (int i = 0; i < 3; i++) dots.Children.Add(new Ellipse { Width = 12, Height = 12, Margin = new Thickness(7, 6, 7, 6), Fill = Brushes.White });
            active.RenderTransform = slide;
            hint.Text = "Drag to move  ·  double-click or right-click when done";
            hint.Margin = new Thickness(0, 10, 0, 0);
            above.Children.Add(info); above.Children.Add(prev);
            below.Children.Add(active); below.Children.Add(dots); below.Children.Add(next); below.Children.Add(hint);
            root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(below, 1); root.Children.Add(above); root.Children.Add(below);
            root.Margin = new Thickness(24, 0, 24, 0);
            grid.Children.Add(dragFrame); grid.Children.Add(root);
            Content = grid;
            TextOptions.SetTextRenderingMode(grid, TextRenderingMode.Grayscale); // ClearType can't blend on a transparent window

            SourceInitialized += (o, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                SetClickThrough(true);
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
                RegisterHotkeys();
                Place();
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
        void ApplySettings(string changed)
        {
            if (changed == nameof(Settings.Hotkeys)) RegisterHotkeys();
            settingsVersion++;
            var family = new FontFamily(s.Font);
            var brush = new SolidColorBrush(TextColor());
            foreach (var t in new[] { info, prev, next, hint })
            {
                t.FontFamily = family; t.Foreground = brush; t.FontWeight = FontWeights.Normal;
            }
            info.FontSize = Math.Max(13, Math.Round(s.FontSize * 0.4)); info.Opacity = 0.85; info.Margin = new Thickness(0, 0, 0, s.FontSize * 0.22);
            prev.FontSize = next.FontSize = Math.Round(s.FontSize * 0.58);
            prev.Opacity = 0.42; next.Opacity = 0.5;
            prev.Margin = new Thickness(0, 0, 0, s.FontSize * 0.2); next.Margin = new Thickness(0, s.FontSize * 0.26, 0, 0);
            hint.FontSize = 16; hint.FontWeight = FontWeights.SemiBold;
            foreach (Ellipse d in dots.Children) { d.Width = d.Height = Math.Max(8, s.FontSize * 0.24); d.Fill = brush; }
            root.Effect = MakeEffect();
            var align = AlignOf(s.Align);
            foreach (var t in new[] { info, prev, next, hint }) t.TextAlignment = align;
            dots.HorizontalAlignment = s.Align == "Left" ? HorizontalAlignment.Left : s.Align == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            dragFrame.Stroke = new SolidColorBrush(Color.FromRgb(0xC2, 0x18, 0x3A));
            var scr = ScreenFor(s.Monitor);
            double scale = hwnd != IntPtr.Zero ? VisualTreeHelper.GetDpi(this).DpiScaleX : 1;
            Width = scr.Bounds.Width / scale * s.Width + 48;
            Height = s.FontSize * 15 + 40; // half above the anchor, half below: room for wrapped lines, extras and the next line
            shown = null; // rebuild lines with the new style
            Tick();
            if (Showing) Fade(root, s.Opacity, 200);
            Place();
        }

        Effect MakeEffect()
        {
            switch (s.Effect)
            {
                case "None": return null;
                case "Outline": return new DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 1, Color = Colors.Black };
                case "Glow": return new DropShadowEffect { BlurRadius = 22, ShadowDepth = 0, Opacity = 0.9, Color = TextColor() };
                default: return new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.85, Color = Colors.Black };
            }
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
            bool newTrack = b.track != Song.track;
            if (b.song != null && b.song.track == b.track)
            {
                bool colorChanged = b.song.color != Song.color;
                Song = b.song; Rev = b.rev; shown = null;
                if (colorChanged && s.AlbumColor) ApplySettings(null);
                SongChanged?.Invoke();
            }
            else if (newTrack) { Song = new Song { track = b.track, source = "loading" }; Rev = -1; shown = null; SongChanged?.Invoke(); }
            if (newTrack && b.track != "") infoUntil = DateTime.Now.AddSeconds(5);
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
                if (hwnd != IntPtr.Zero && ticks % 60 == 0) // every ~2 s: some games put themselves on top too
                    Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }

            var now = DateTime.Now;
            bool live = Connected && (Clock.Playing || !s.HideWhenPaused) && Song.lines.Count > 0;
            bool demo = (Preview || Dragging) && !(live && Clock.Playing);
            var song = demo ? Demo : Song;
            double pos = TestPos ?? (demo ? demoClock.Elapsed.TotalMilliseconds % 12500 : Clock.Now + s.OffsetFor(Song.track));
            var f = (live || demo) && s.Enabled ? Engine.At(song, pos) : new Frame();
            LastFrame = f;

            // ---- lines ----
            if (shown == null || shownSong != song || shownSettings != settingsVersion || !f.Active.SequenceEqual(shown))
            {
                bool lineChanged = shown != null && shownSong == song && f.Active.Count > 0;
                shown = f.Active.ToList(); shownSong = song; shownSettings = settingsVersion;
                BuildActive(song, f.Active);
                if (lineChanged) SlideIn();
            }
            Sweep(pos);

            SetText(prev, s.ShowPrevious && f.Previous != null && f.Active.Count > 0 ? DisplayText(f.Previous) : "");
            SetText(next, s.ShowNext && f.Next != null ? DisplayText(f.Next) : "");
            bool duet = s.Duet && song.IsDuet; // previews sit on their singer's side too
            prev.TextAlignment = duet && f.Previous != null ? AgentAlign(f.Previous.agent) : AlignOf(s.Align);
            next.TextAlignment = duet && f.Next != null ? AgentAlign(f.Next.agent) : AlignOf(s.Align);

            // ---- interlude countdown ----
            bool inter = s.Interlude && f.InterludeProgress >= 0;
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

            // ---- song info / messages ----
            string top = "";
            if (now < osdUntil) top = osd;
            else if (!demo && s.Enabled && Connected && (Clock.Playing || !s.HideWhenPaused) && Song.track != "" && (s.SongInfo == "always" || now < infoUntil)) top = SongLine(now < infoUntil, Song);
            else if (demo && (s.ShowTitle || s.ShowArtist)) top = SongLine(false, Demo);
            SetText(info, top);
            hint.Visibility = Dragging ? Visibility.Visible : Visibility.Collapsed;

            bool hasLyrics = karaoke.Count > 0 || inter;
            bool show = (s.Enabled && fullscreenOk && (hasLyrics || top != "")) || now < osdUntil || Dragging;
            if (show != Showing) { Showing = show; Fade(root, show ? (Dragging ? Math.Max(0.6, s.Opacity) : s.Opacity) : 0, show ? 250 : 450); }
            dragFrame.Visibility = Dragging ? Visibility.Visible : Visibility.Collapsed;

            // fast frames only while something animates; idle otherwise (cheap while gaming)
            animating = !Instant && Showing && karaoke.Count > 0 && (Clock.Playing || demo);
            var want = TimeSpan.FromMilliseconds(Showing && (karaoke.Count > 0 || inter) && (Clock.Playing || demo) ? 33 : 150);
            if (timer.Interval != want) timer.Interval = want;
        }

        bool animating;
        void Sweep(double? at = null)
        {
            bool demo = shownSong == Demo;
            double pos = at ?? TestPos ?? (demo ? demoClock.Elapsed.TotalMilliseconds % 12500 : Clock.Now + s.OffsetFor(Song.track));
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
                string note = song.source == "none" ? "no synced lyrics" : song.source == "unsynced" ? "lyrics aren't synced" : "";
                if (note != "") line = (line == "" ? "♫  " : line + "  —  ") + note;
            }
            return line;
        }

        /// <summary>Text for preview lines (previous/next): translation or romanization when set to replace.</summary>
        string DisplayText(Line l) =>
            s.Translate == "replace" && l.trans != "" ? l.trans : s.Romanize == "replace" && l.roman != "" ? l.roman : l.text;

        void BuildActive(Song song, List<Line> lines)
        {
            active.Children.Clear(); karaoke.Clear();
            bool duet = s.Duet && song.IsDuet;
            var color = TextColor();
            var family = new FontFamily(s.Font);
            var weight = WeightOf(s.Weight);
            active.Width = duet ? Width - 48 : double.NaN; // duets use the full width so singers can sit on opposite sides

            foreach (var l in lines)
            {
                var align = duet ? AgentAlign(l.agent) : AlignOf(s.Align);
                var block = new StackPanel { Margin = new Thickness(0, active.Children.Count > 0 ? s.FontSize * 0.25 : 0, 0, 0) };
                bool timed = l.words != null;
                bool sweep = s.Karaoke && (timed || s.KaraokeEstimate);
                bool rom = s.Romanize != "off" && l.roman != "";
                bool tr = s.Translate != "off" && l.trans != "";

                List<Word> mainWords;
                if (tr && s.Translate == "replace") mainWords = Engine.Spread(l.trans, l, true);
                else if (rom && s.Romanize == "replace") mainWords = Engine.Spread(l.roman, l, true);
                else mainWords = timed ? l.words : Engine.Spread(l.text, l, true);

                block.Children.Add(Karaoke(mainWords, s.FontSize, weight, family, color, align, sweep, 1));
                if (s.BackgroundVocals && l.bg != null)
                {
                    var bgLine = new Line { t = l.bg.t, e = l.bg.e, words = l.bg.words };
                    var words = rom && s.Romanize == "replace" && l.bg.roman != "" ? Engine.Spread(l.bg.roman, bgLine, true)
                        : l.bg.words ?? Engine.Spread(l.bg.text, bgLine, true);
                    var bg = Karaoke(words, Math.Round(s.FontSize * 0.62), FontWeights.Normal, family, color, align, sweep, 0.8);
                    bg.FontStyle = FontStyles.Italic;
                    block.Children.Add(bg);
                }
                bool romBelow = rom && (s.Romanize == "below" || (s.Romanize == "replace" && tr && s.Translate == "replace"));
                if (romBelow) block.Children.Add(Karaoke(Engine.Spread(l.roman, l, true), Math.Round(s.FontSize * 0.6), FontWeights.Normal, family, color, align, sweep, 0.85));
                if (tr && s.Translate == "below")
                {
                    var t = new TextBlock { Text = l.trans, FontSize = Math.Round(s.FontSize * 0.55), FontFamily = family, FontStyle = FontStyles.Italic,
                        Foreground = new SolidColorBrush(color), Opacity = 0.75, TextWrapping = TextWrapping.Wrap, TextAlignment = align, Margin = new Thickness(0, 2, 0, 0) };
                    FixRtl(t);
                    block.Children.Add(t);
                }
                active.Children.Add(block);
            }
        }

        KaraokeText Karaoke(IList<Word> words, double size, FontWeight weight, FontFamily family, Color color, TextAlignment align, bool sweep, double opacity)
        {
            var k = new KaraokeText { FontSize = size, FontWeight = weight, FontFamily = family, Opacity = opacity, TextAlignment = align };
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

        void FixRtl(TextBlock tb)
        {
            bool rtl = IsRtl(tb.Text);
            var a = tb == info || tb == prev || tb == next || tb == hint ? AlignOf(s.Align) : tb.TextAlignment;
            tb.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (rtl && a != TextAlignment.Center) a = a == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left;
            tb.TextAlignment = a;
        }

        void Fade(UIElement el, double to, int ms)
        {
            if (Instant) { el.BeginAnimation(OpacityProperty, null); el.Opacity = to; return; }
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase() });
        }

        void SlideIn()
        {
            if (Instant) return;
            slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(s.FontSize * 0.35, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            active.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new QuadraticEase() });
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
                if (detach) { grid.Measure(size); grid.Arrange(new Rect(size)); grid.UpdateLayout(); }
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

        /// <summary>Song shown in the settings preview (and while dragging) when Spotify isn't playing.</summary>
        static Song MakeDemo()
        {
            Line L(double t, double e, string agent, string text, string roman = "", string trans = "")
            {
                var l = new Line { t = t, e = e, agent = agent, text = text, roman = roman, trans = trans };
                l.words = Engine.Spread(text, new Line { t = t + 250, e = e - 400 }, true);
                return l;
            }
            var first = L(300, 3600, "v1", "This is how your lyrics will look");
            first.bg = new Bg { t = 2700, e = 3400, text = "look", words = new List<Word> { new Word { t = 2700, e = 3400, x = "look" } } };
            return new Song
            {
                track = "demo", title = "Preview", artist = "Gamer Lyrics", source = "preview", timing = "word",
                lines = new List<Line> {
                    first,
                    L(4000, 7600, "v1", "君の名前を呼ぶよ", "kimi no namae wo yobu yo", "I'll call out your name"),
                    L(8000, 11600, "v2", "Sing it back while you play"),
                },
            };
        }
    }
}
