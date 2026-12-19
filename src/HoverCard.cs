using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GamerLyrics
{
    /// <summary>The card shown while the mouse rests on the tray icon (instead of Windows' plain one-line tooltip).</summary>
    public class HoverCard : Window
    {
        readonly Overlay o; readonly Settings s;
        readonly Image art = new Image { Width = 52, Height = 52, Stretch = Stretch.UniformToFill };
        readonly TextBlock title = T(14, FontWeights.SemiBold, "#F1EEF5"), artist = T(12.5, FontWeights.Normal, "#A29DAB"),
            chip = T(11.5, FontWeights.SemiBold, "#F1EEF5"), problem = T(12, FontWeights.Normal, "#F0A3B4"), hints = T(11, FontWeights.Normal, "#76717F");
        readonly Border chipBox = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        readonly Ellipse dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly Border bar = new Border { Height = 3, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromRgb(0xC2, 0x1E, 0x45)) };
        readonly Grid barTrack = new Grid { Height = 3, Margin = new Thickness(0, 12, 0, 0) };
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        Func<Rect?> iconRect;
        string artUrl;
        DateTime shownAt, restingSince, quietUntil;

        public HoverCard(Overlay overlay, Settings settings)
        {
            o = overlay; s = settings;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true; FontFamily = new FontFamily("Segoe UI");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            var artBox = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x22, 0x2A)), ClipToBounds = true,
                Child = new Grid { Children = { new TextBlock { Text = "\uE8D6", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 20, Foreground = new SolidColorBrush(Color.FromRgb(0x76, 0x71, 0x7F)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, art } } };
            artBox.Loaded += (a, e) => artBox.Clip = new RectangleGeometry(new Rect(0, 0, 52, 52), 6, 6);
            title.TextTrimming = artist.TextTrimming = TextTrimming.CharacterEllipsis;
            problem.TextWrapping = TextWrapping.Wrap; problem.Margin = new Thickness(0, 10, 0, 0);
            chipBox.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, chip } };
            barTrack.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x29, 0x32)) });
            barTrack.Children.Add(bar);
            hints.Margin = new Thickness(0, 10, 0, 0);

            var text = new StackPanel { Margin = new Thickness(12, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { title, artist, chipBox } };
            var head = new DockPanel { Children = { artBox, text } };
            DockPanel.SetDock(artBox, Dock.Left);
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = false };
            var name = new TextBlock { Text = "GAMER LYRICS", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x85, 0x93)) };
            header.Children.Add(name);
            var card = new Border
            {
                Width = 300, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(14), CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(0x17, 0x16, 0x1B)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x2B, 0x35)), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.55, Color = Colors.Black },
                Child = new StackPanel { Children = { header, head, barTrack, problem, hints } },
            };
            Content = card;
            watch.Tick += (a, e) => Watch();
            SourceInitialized += (a, e) =>
            {
                var h = new WindowInteropHelper(this).Handle; // clicks go through the card: it must never block the icon under it
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            };
        }

        static TextBlock T(double size, FontWeight w, string color) =>
            new TextBlock { FontSize = size, FontWeight = w, Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)) };

        /// <summary>The mouse is on the tray icon: show the card once it rests there. rect = the icon in screen pixels (null: around the mouse).</summary>
        public void Pop(Func<Rect?> rect)
        {
            iconRect = rect;
            if (IsVisible || watch.IsEnabled || DateTime.Now < quietUntil) return;
            restingSince = DateTime.Now;
            watch.Start();
        }

        void Reveal()
        {
            Refresh();
            shownAt = DateTime.Now;
            Opacity = 0; Show(); UpdateLayout();
            Position();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
        }

        /// <summary>The icon was clicked or its menu opened: out of the way, and stay away for a moment.</summary>
        public void Dismiss()
        {
            quietUntil = DateTime.Now.AddSeconds(1.5);
            Leave();
        }

        void Leave()
        {
            watch.Stop();
            if (IsVisible) Hide();
        }

        void Watch()
        {
            var r = iconRect?.Invoke();
            Native.CursorVisible(out int x, out int y);
            if (r is Rect box) { box.Inflate(2, 2); if (!box.Contains(new Point(x, y))) { Leave(); return; } }
            else if (IsVisible && (DateTime.Now - shownAt).TotalSeconds > 4) { Leave(); return; }
            if (IsVisible) Refresh();
            else if ((DateTime.Now - restingSince).TotalMilliseconds >= 400) Reveal();
        }

        internal void Refresh()
        {
            var song = o.Song;
            bool on = o.Connected;
            bool playing = on && song.title != "";
            title.Text = playing ? song.title : on ? "Nothing playing" : "Waiting for Spotify";
            artist.Text = playing ? song.artist : on ? "Play a song in Spotify" : Doctor.SpotifyRunning ? "Spotify is open, but not talking to Gamer Lyrics" : "Open Spotify and play a song";
            var (label, color) = Chip(song, on);
            chip.Text = label;
            dot.Fill = new SolidColorBrush(color);
            chipBox.Background = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B));
            var issue = Doctor.Problem(o);
            problem.Text = issue == null ? "" : "⚠  " + issue + " — open Settings › Status to fix.";
            problem.Visibility = issue == null ? Visibility.Collapsed : Visibility.Visible;
            double dur = o.Duration;
            barTrack.Visibility = playing && dur > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (dur > 0) bar.Width = Math.Max(3, 272 * Math.Max(0, Math.Min(1, o.Clock.Now / dur)));
            hints.Text = (s.Enabled ? "Click to hide" : "Lyrics are hidden · click to show") + "  ·  Double-click for settings";
            string url = playing ? song.image : null;
            if (url != artUrl)
            {
                artUrl = url;
                art.Source = null;
                if (!string.IsNullOrEmpty(url) && url.StartsWith("https://"))
                    try { art.Source = new BitmapImage(new Uri(url)) { CacheOption = BitmapCacheOption.OnLoad }; } catch { }
            }
        }

        static (string, Color) Chip(Song song, bool on)
        {
            Color green = Color.FromRgb(0x3D, 0xD6, 0x8C), amber = Color.FromRgb(0xE8, 0xB4, 0x4C), grey = Color.FromRgb(0x8A, 0x85, 0x93);
            if (!on) return ("Not connected", grey);
            switch (song.source)
            {
                case "loading": return ("Finding lyrics…", grey);
                case "none": return ("No lyrics for this song", amber);
                case "unsynced": return ("Lyrics aren't synced", amber);
                case "": case null: return ("Connected", green);
                default: return (Tray.SourceLabel(song), green);
            }
        }

        void Position()
        {
            var h = new WindowInteropHelper(this).Handle;
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)(ActualWidth * dpi.DpiScaleX), ht = (int)(ActualHeight * dpi.DpiScaleY);
            Native.CursorVisible(out int cx, out int cy);
            var r = iconRect?.Invoke() ?? new Rect(cx - 8, cy - 8, 16, 16);
            var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)r.X, (int)r.Y));
            var wa = scr.WorkingArea; var b = scr.Bounds;
            var host = Native.WindowRectAt((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)); // the taskbar, or the "hidden icons" popup
            int pad = (int)(14 * dpi.DpiScaleX) - (int)(6 * dpi.DpiScaleX); // the card's shadow margin, minus a small gap
            var (x, y) = Place(r, host, new Rect(wa.X, wa.Y, wa.Width, wa.Height), new Rect(b.X, b.Y, b.Width, b.Height), w, ht, pad);
            Native.SetWindowPos(h, Native.HWND_TOPMOST, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        /// <summary>Beside whatever holds the icon (taskbar or the hidden-icons popup), never on top of it. All in screen pixels.</summary>
        internal static (double x, double y) Place(Rect icon, Rect host, Rect wa, Rect screen, double w, double h, double pad)
        {
            if (host.IsEmpty || !host.Contains(icon) || host.Height > screen.Height * 0.6 && host.Width > screen.Width * 0.6) host = icon;
            double x = icon.X + icon.Width / 2 - w / 2, y = Math.Min(host.Top, wa.Bottom) - h + pad;  // above it
            if (y < wa.Top - pad) y = Math.Max(host.Bottom, wa.Top) - pad;                           // taskbar at the top: below it
            if (wa.Right < screen.Right && icon.X >= wa.Right) { x = wa.Right - w + pad; y = icon.Y + icon.Height / 2 - h / 2; }  // taskbar on a side
            else if (wa.Left > screen.Left && icon.Right <= wa.Left) { x = wa.Left - pad; y = icon.Y + icon.Height / 2 - h / 2; }
            return (Math.Max(wa.Left - pad, Math.Min(wa.Right - w + pad, x)), Math.Max(wa.Top - pad, Math.Min(wa.Bottom - h + pad, y)));
        }
    }

    static class TrayRect
    {
        [StructLayout(LayoutKind.Sequential)] struct NOTIFYICONIDENTIFIER { public int cbSize; public IntPtr hWnd; public int uID; public Guid guidItem; }
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out Native.RECT r);

        /// <summary>Screen rectangle (physical pixels) of a NotifyIcon, or null when Windows won't say (e.g. hidden in the overflow).</summary>
        public static Rect? Of(System.Windows.Forms.NotifyIcon icon)
        {
            try
            {
                var t = typeof(System.Windows.Forms.NotifyIcon);
                var window = (System.Windows.Forms.NativeWindow)t.GetField("window", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(icon);
                int id = (int)t.GetField("id", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(icon);
                var nid = new NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf(typeof(NOTIFYICONIDENTIFIER)), hWnd = window.Handle, uID = id };
                if (Shell_NotifyIconGetRect(ref nid, out var r) != 0 || r.Right <= r.Left) return null;
                return new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            }
            catch { return null; }
        }
    }
}
