using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace GamerLyrics
{
    public partial class SettingsWindow : Window
    {
        readonly Settings s;
        readonly Overlay overlay;
        readonly Func<System.Threading.Tasks.Task<string>> checkUpdates;
        readonly DispatcherTimer status = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        static readonly (string hex, string name)[] Palette = {
            ("#FFFFFF", "White"), ("#D9D4E0", "Silver"), ("#EDE3D1", "Bone"), ("#E0314F", "Blood"), ("#F2A7B8", "Rose"),
            ("#B8A4F0", "Amethyst"), ("#A5D8FF", "Ice"), ("#9EF0C3", "Mint"), ("#FFD966", "Gold") };

        static readonly (string code, string name)[] Languages = {
            ("en","English"),("he","עברית — Hebrew"),("ar","العربية — Arabic"),("es","Español"),("fr","Français"),("de","Deutsch"),("it","Italiano"),
            ("pt","Português"),("ru","Русский"),("uk","Українська"),("pl","Polski"),("nl","Nederlands"),("sv","Svenska"),("no","Norsk"),("da","Dansk"),
            ("fi","Suomi"),("tr","Türkçe"),("el","Ελληνικά"),("cs","Čeština"),("hu","Magyar"),("ro","Română"),("ja","日本語 — Japanese"),
            ("ko","한국어 — Korean"),("zh-CN","简体中文 — Chinese (Simplified)"),("zh-TW","繁體中文 — Chinese (Traditional)"),("hi","हिन्दी — Hindi"),
            ("th","ไทย — Thai"),("vi","Tiếng Việt"),("id","Bahasa Indonesia"),("ms","Bahasa Melayu"),("tl","Filipino"),("fa","فارسی — Persian") };

        static readonly Dictionary<string, (string title, string sub)> Pages = new Dictionary<string, (string, string)> {
            ["Appearance"] = ("Appearance", "How your lyrics look over the game."),
            ["Position"] = ("Position", "Where on screen the lyrics sit. Drag them, or pick a spot."),
            ["Karaoke"] = ("Karaoke & lyrics", "Word-by-word highlighting, duets, backing vocals and timing."),
            ["Languages"] = ("Languages", "Romanization and translation — two separate switches."),
            ["Song"] = ("Song info", "Title and artist above the lyrics."),
            ["Behavior"] = ("Behavior", "Startup, hotkeys, fullscreen-only mode and updates."),
            ["About"] = ("About", "Where everything comes from."),
        };

        public SettingsWindow(Settings settings, Overlay overlay, Func<System.Threading.Tasks.Task<string>> checkUpdates)
        {
            InitializeComponent();
            s = settings; this.overlay = overlay; this.checkUpdates = checkUpdates;
            DataContext = s;

            var logo = new BitmapImage();
            using (var st = typeof(SettingsWindow).Assembly.GetManifestResourceStream("icon.png"))
            { logo.BeginInit(); logo.StreamSource = st; logo.CacheOption = BitmapCacheOption.OnLoad; logo.EndInit(); }
            Logo.Source = BigLogo.Source = Icon = logo;
            VersionText.Text = "Version " + Program.Version;
            AboutVersion.Text = "Version " + Program.Version + "  ·  MIT License";

            FontBox.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Where(n => !n.StartsWith("@")).Distinct().OrderBy(n => n).ToList();
            var screens = Screen.AllScreens;
            // "" follows whichever display Windows calls main; the others are pinned by device name
            MonitorBox.ItemsSource = new[] { new KeyValuePair<string, string>("", "Main display") }
                .Concat(screens.Where(sc => !sc.Primary).Select(sc => new KeyValuePair<string, string>(sc.DeviceName,
                    $"Display {Array.IndexOf(screens, sc) + 1}  ·  {sc.Bounds.Width}×{sc.Bounds.Height}"))).ToList();
            LanguageBox.ItemsSource = Languages.Select(l => new KeyValuePair<string, string>(l.code, l.name)).ToList();
            if (!Languages.Any(l => l.code == s.TranslateTo))
                LanguageBox.ItemsSource = ((List<KeyValuePair<string, string>>)LanguageBox.ItemsSource).Prepend(new KeyValuePair<string, string>(s.TranslateTo, s.TranslateTo)).ToList();

            BuildSwatches();
            BuildHotkeys();
            s.PropertyChanged += OnSettingChanged;
            overlay.DragEnded += OnDragEnded;

            status.Tick += (o, e) => UpdateStatus();
            status.Start(); UpdateStatus();
            Loaded += (o, e) => overlay.Preview = true;
            Closed += (o, e) =>
            {
                overlay.Preview = false; if (overlay.Dragging) overlay.EndDrag();
                status.Stop(); s.PropertyChanged -= OnSettingChanged; overlay.DragEnded -= OnDragEnded;
            };
        }

        void OnSettingChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.Color) || e.PropertyName == nameof(Settings.AlbumColor) || e.PropertyName == null) BuildSwatches();
        }

        // ---- navigation ----
        void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsInitialized || SecAppearance == null) return;
            string key = ((FrameworkElement)sender).Name.Substring(3);
            foreach (var sec in new FrameworkElement[] { SecAppearance, SecPosition, SecKaraoke, SecLanguages, SecSong, SecBehavior, SecAbout })
                sec.Visibility = sec.Name == "Sec" + key ? Visibility.Visible : Visibility.Collapsed;
            PageTitle.Text = Pages[key].title; PageSub.Text = Pages[key].sub;
            Scroll.ScrollToTop();
        }

        // ---- color swatches ----
        void BuildSwatches()
        {
            Swatches.Children.Clear();
            foreach (var (hex, name) in Palette) Swatches.Children.Add(Swatch(hex, name, !s.AlbumColor && string.Equals(s.Color, hex, StringComparison.OrdinalIgnoreCase)));
            bool custom = !s.AlbumColor && !Palette.Any(p => string.Equals(p.hex, s.Color, StringComparison.OrdinalIgnoreCase));
            var pick = Swatch(custom ? s.Color : null, "Custom color…", custom);
            Swatches.Children.Add(pick);
        }

        FrameworkElement Swatch(string hex, string name, bool selected)
        {
            var fill = hex != null ? (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))
                : new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(0xE0, 0x31, 0x4F), 0), new GradientStop(Color.FromRgb(0xB8, 0xA4, 0xF0), 0.5), new GradientStop(Color.FromRgb(0xA5, 0xD8, 0xFF), 1) }, 45);
            var g = new Grid { Width = 40, Height = 40, Margin = new Thickness(0, 0, 10, 8), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name, Background = Brushes.Transparent };
            g.Children.Add(new Ellipse { Stroke = selected ? new SolidColorBrush(Color.FromRgb(0xC2, 0x18, 0x3A)) : Brushes.Transparent, StrokeThickness = 2.5 });
            g.Children.Add(new Ellipse { Margin = new Thickness(5), Fill = fill, Stroke = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), StrokeThickness = 1 });
            if (hex == null && !selected) g.Children.Add(new TextBlock { Text = "+", Foreground = Brushes.Black, FontSize = 18, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) });
            g.MouseLeftButtonUp += (o, e) =>
            {
                if (hex != null && name != "Custom color…") { s.AlbumColor = false; s.Color = hex; return; }
                using (var d = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true })
                {
                    try { d.Color = System.Drawing.ColorTranslator.FromHtml(s.Color); } catch { }
                    if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) { s.AlbumColor = false; s.Color = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}"; }
                }
            };
            return g;
        }

        void BuildHotkeys()
        {
            var keys = new[] { ("Ctrl + Alt + L", "Show / hide the lyrics"), ("Ctrl + Alt + ↑ / ↓", "More visible / more faded"),
                ("Ctrl + Alt + → / ←", "Lyrics earlier / later (0.1 s)") };
            for (int i = 0; i < keys.Length; i++)
            {
                HotkeyTable.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = new Border { Background = (Brush)FindResource("Surface2"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = keys[i].Item1, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Foreground = (Brush)FindResource("Text") } };
                var d = new TextBlock { Text = keys[i].Item2, Foreground = (Brush)FindResource("Muted"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(k, i); Grid.SetRow(d, i); Grid.SetColumn(d, 1);
                HotkeyTable.Children.Add(k); HotkeyTable.Children.Add(d);
            }
        }

        // ---- position ----
        void Align_Checked(object sender, RoutedEventArgs e)
        {
            var a = (string)((FrameworkElement)sender).Tag;
            if (s.Align == a) return;
            s.Align = a;
            s.PosX = a == "Left" ? 0.06 : a == "Right" ? 0.94 : 0.5; // anchor follows the side you pick
        }

        void Drag_Click(object sender, RoutedEventArgs e)
        {
            if (overlay.Dragging) { overlay.EndDrag(); return; }
            overlay.BeginDrag();
            DragText.Text = "Done positioning";
        }
        void OnDragEnded() => DragText.Text = "Drag on screen";

        // ---- misc ----
        async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            UpdateButton.IsEnabled = false; UpdateText.Text = "Checking…";
            try { UpdateText.Text = await checkUpdates(); }
            catch { UpdateText.Text = "Couldn't reach GitHub. Check your connection."; }
            UpdateButton.IsEnabled = true;
        }

        void Reset_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Reset every setting to its default?", "Gamer Lyrics", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                s.ResetToDefaults();
        }

        void Link_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo((string)((FrameworkElement)sender).Tag) { UseShellExecute = true });
        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Close_Click(object sender, RoutedEventArgs e) => Close();

        void UpdateStatus()
        {
            var song = overlay.Song;
            bool on = overlay.Connected;
            StatusDot.Fill = new SolidColorBrush(on ? Color.FromRgb(0x3D, 0xD6, 0x8C) : Color.FromRgb(0x6B, 0x63, 0x75));
            StatusText.Text = on ? (overlay.Clock.Playing ? "Connected · playing" : "Connected · paused") : "Waiting for Spotify";
            NowTitle.Text = on && song.title != "" ? song.title + (song.artist != "" ? " — " + song.artist : "") : on ? "Nothing playing" : "Open Spotify and play a song";
            NowSource.Text = !on ? "" : Tray.SourceLabel(song);
        }
    }

    // ---- binding converters ----
    /// <summary>RadioButton ⇄ value: checked when the setting equals the parameter (numbers compare with tolerance).</summary>
    public class Eq : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            if (value is double d && double.TryParse((string)p, NumberStyles.Float, CultureInfo.InvariantCulture, out var pd)) return Math.Abs(d - pd) < 0.015;
            return string.Equals(value?.ToString(), (string)p, StringComparison.OrdinalIgnoreCase);
        }
        public object ConvertBack(object value, Type t, object p, CultureInfo c)
        {
            if (!(value is bool b) || !b) return Binding.DoNothing;
            if (t == typeof(double)) return double.Parse((string)p, CultureInfo.InvariantCulture);
            return p;
        }
    }
    public class Pct : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => $"{(double)v * 100:0}%";
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }
    public class Px : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => $"{(double)v:0} px";
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }
    public class Ms : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            int ms = System.Convert.ToInt32(v);
            return ms == 0 ? "0 s" : $"{(ms > 0 ? "+" : "−")}{Math.Abs(ms) / 1000.0:0.00} s";
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }
}
