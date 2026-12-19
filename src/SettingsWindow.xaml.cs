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
        readonly Func<bool, System.Threading.Tasks.Task<string>> repair;
        string spicetifyVersion;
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
            ["Text"] = ("Text", "Font, size and color of the lyrics."),
            ["Effects"] = ("Effects", "Keep the lyrics readable over any scene."),
            ["Layout"] = ("Position", "Where the lyrics sit on your screen."),
            ["Lines"] = ("Lines & song info", "What shows around the line you're singing."),
            ["Karaoke"] = ("Karaoke", "Word-by-word highlighting, duets and timing."),
            ["Languages"] = ("Languages", "Romanization and translation, each with its own switch."),
            ["Behavior"] = ("Behavior", "When the lyrics show, hotkeys and upkeep."),
            ["Status"] = ("Status & help", "Check everything the lyrics depend on, and fix it in one click."),
        };

        public SettingsWindow(Settings settings, Overlay overlay, Func<System.Threading.Tasks.Task<string>> checkUpdates, Func<bool, System.Threading.Tasks.Task<string>> repair)
        {
            InitializeComponent();
            var work = SystemParameters.WorkArea; // small laptops: never taller than the screen
            MinHeight = Math.Min(MinHeight, work.Height); MinWidth = Math.Min(MinWidth, work.Width);
            Height = Math.Min(Height, work.Height - 16); Width = Math.Min(Width, work.Width - 16);
            s = settings; this.overlay = overlay; this.checkUpdates = checkUpdates; this.repair = repair;
            DataContext = s;

            var logo = new BitmapImage();
            using (var st = typeof(SettingsWindow).Assembly.GetManifestResourceStream("icon.png"))
            { logo.BeginInit(); logo.StreamSource = st; logo.CacheOption = BitmapCacheOption.OnLoad; logo.EndInit(); }
            Logo.Source = BigLogo.Source = Icon = logo;
            VersionText.Text = "Version " + Program.Version;
            AboutVersion.Text = "Gamer Lyrics " + Program.Version;
            PageSub.Text = Pages["Text"].sub;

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
            status.Start(); UpdateStatus(); UpdateRows();
            _ = System.Threading.Tasks.Task.Run(() => SpicetifyVersion()).ContinueWith(t => { spicetifyVersion = t.Result; Dispatcher.Invoke(UpdateStatus); });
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
            UpdateRows();
        }

        void UpdateRows() => NextSizeRow.IsEnabled = NextOpacityRow.IsEnabled = s.NextLines > 0 || s.ShowPrevious;

        // ---- navigation ----
        void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsInitialized || SecText == null) return;
            string key = ((FrameworkElement)sender).Name.Substring(3);
            foreach (var sec in new FrameworkElement[] { SecText, SecEffects, SecLayout, SecLines, SecKaraoke, SecLanguages, SecBehavior, SecStatus })
                sec.Visibility = sec.Name == "Sec" + key ? Visibility.Visible : Visibility.Collapsed;
            PageTitle.Text = Pages[key].title; PageSub.Text = Pages[key].sub;
            Scroll.ScrollToTop();
            if (key == "Status") UpdateStatus();
        }

        /// <summary>Opens a page by its key (Text, Effects, Layout, Lines, Karaoke, Languages, Behavior, Status).</summary>
        public void Go(string key)
        {
            if (FindName("Nav" + key) is RadioButton rb) rb.IsChecked = true;
        }

        void NowCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => Go("Status");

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
            var g = new Grid { Width = 30, Height = 30, Margin = new Thickness(0, 2, 4, 2), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name, Background = Brushes.Transparent };
            g.Children.Add(new Ellipse { Stroke = selected ? Brushes.White : Brushes.Transparent, StrokeThickness = 1.5 });
            g.Children.Add(new Ellipse { Margin = new Thickness(4), Fill = fill, Stroke = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), StrokeThickness = 1 });
            if (hex == null && !selected) g.Children.Add(new TextBlock { Text = "+", Foreground = Brushes.Black, FontSize = 14, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) });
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
            HotkeyTable.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            HotkeyTable.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < keys.Length; i++)
            {
                HotkeyTable.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = new Border { Background = (Brush)FindResource("Surface2"), BorderBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x2D, 0x36)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(0, 3, 14, 3), HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = keys[i].Item1, FontSize = 11.5, Foreground = (Brush)FindResource("Text") } };
                var d = new TextBlock { Text = keys[i].Item2, Foreground = (Brush)FindResource("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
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
            DragText.Text = "Done";
        }
        void OnDragEnded() => DragText.Text = "Drag";

        // ---- misc ----
        async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            UpdateButton.IsEnabled = false; UpdateRow.Hint = "Checking…";
            try { UpdateRow.Hint = await checkUpdates(); }
            catch { UpdateRow.Hint = "Couldn't reach GitHub. Check your connection."; }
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
            var problem = Doctor.Problem(overlay);
            StatusDot.Fill = (Brush)FindResource(problem != null ? "Warn" : on ? "Good" : "Faint");
            StatusText.Text = problem != null ? "Needs attention" : on ? (overlay.Clock.Playing ? "Playing" : "Paused") : "Waiting for Spotify";
            NowTitle.Text = on && song.title != "" ? song.title + (song.artist != "" ? " — " + song.artist : "") : on ? "Nothing playing" : "Open Spotify and play a song";
            NowSource.Text = !on ? "" : Tray.SourceLabel(song);
            StatusBadge.Visibility = problem != null ? Visibility.Visible : Visibility.Collapsed;
            if (SecStatus.Visibility == Visibility.Visible) BuildChecks();
        }

        // ---- status page: one row per dependency, with its fix ----
        string checksKey;
        void BuildChecks()
        {
            bool spotify = Doctor.SpotifyInstalled, running = Doctor.SpotifyRunning, spice = Doctor.SpicetifyExe() != null, patched = Doctor.Patched(), on = overlay.Connected;
            var rows = new List<(string title, string detail, string state, string action, Action act)>();
            rows.Add(("Spotify", !spotify ? (Doctor.StoreSpotify ? "You have the Microsoft Store version, which can't run the lyrics. Install puts back the desktop version." : "The desktop app isn't installed.") : running ? "Running." : "Installed, not running.",
                !spotify ? "bad" : running ? "good" : "idle", !spotify ? "Install" : running ? null : "Open Spotify",
                !spotify ? (Action)Doctor.RunInstaller : Doctor.StartSpotify));
            rows.Add(("Spicetify", !spice ? "Not installed — it's what lets Gamer Lyrics run inside Spotify." : "Installed" + (spicetifyVersion != null ? $" ({spicetifyVersion})." : "."),
                spice ? "good" : "bad", spice ? null : "Install", Doctor.RunInstaller));
            if (spice && spotify)
                rows.Add(("Gamer Lyrics in Spotify", on ? "Connected — lyrics are flowing." : patched ? (running ? "Installed. Waiting for Spotify to connect…" : "Installed. Opens with Spotify.") : "Switched off by a Spotify update.",
                    on || patched ? (on ? "good" : "idle") : "bad", on || patched ? null : (running ? "Fix (restarts Spotify)" : "Fix"), () => RunRepair(running)));
            string spicy = overlay.Spicy;
            rows.Add(("Spicy Lyrics", spicy == "on" ? "Running — provides word-by-word timing." : spicy == "terms" ? "Waiting for your approval: open Spotify and click \"Approve and continue\" in the Spicy Lyrics window. Declined it? Restart Spotify to see it again."
                : spicy == "check" ? "Wants to confirm you're human: open Spotify and answer it in the panel on the right."
                : spicy == "off" ? "Not loaded — lyrics still come from other sources, mostly without word timing." : "Checked once Spotify connects.",
                spicy == "on" ? "good" : spicy == "" ? "idle" : "warn",
                spicy == "terms" || spicy == "check" ? (running ? "Show Spotify" : "Open Spotify") : spicy == "off" ? "Reinstall" : null,
                spicy == "off" ? (Action)Doctor.RunInstaller : Doctor.StartSpotify));
            var song = overlay.Song;
            if (on) rows.Add(("This song", song.title == "" ? "Nothing playing." : (Tray.SourceLabel(song) is string l && l != "" ? l : "Loading…"),
                song.source == "none" || song.source == "unsynced" ? "warn" : song.title == "" ? "idle" : "good", null, null));

            var key = string.Join("|", rows.Select(x => x.title + x.detail + x.state + x.action)) + Doctor.Busy;
            if (key == checksKey) return; // no flicker, keep hover states
            checksKey = key;
            Checks.Children.Clear();
            foreach (var (title, detail, state, action, act) in rows)
            {
                var row = new Row { Title = title, Hint = detail };
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                if (action != null)
                {
                    var b = new Button { Content = action, Style = (Style)FindResource(state == "bad" ? "Primary" : "Ghost"), Margin = new Thickness(0, 0, 14, 0), IsEnabled = !Doctor.Busy };
                    b.Click += (o, e) => { try { act(); } catch (Exception ex) { ShowRepair(ex.Message); } };
                    right.Children.Add(b);
                }
                var color = (Brush)FindResource(state == "good" ? "Good" : state == "warn" ? "Warn" : state == "bad" ? "Bad" : "Faint");
                right.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = color, VerticalAlignment = VerticalAlignment.Center });
                row.Content = right;
                Checks.Children.Add(row);
            }
        }

        async void RunRepair(bool restart)
        {
            ShowRepair(restart ? "Fixing… Spotify will restart in a moment." : "Fixing…");
            checksKey = null; BuildChecks();
            ShowRepair(await repair(restart));
            checksKey = null; UpdateStatus();
        }
        void ShowRepair(string text) { RepairText.Text = text; RepairText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible; }

        static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        static string SpicetifyVersion()
        {
            try
            {
                var exe = Doctor.SpicetifyExe();
                if (exe == null) return null;
                using (var p = Process.Start(new ProcessStartInfo(exe, "-v") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    var v = p.StandardOutput.ReadToEnd().Trim().Split('\n').LastOrDefault()?.Trim();
                    p.WaitForExit(5000);
                    return string.IsNullOrEmpty(v) ? null : v;
                }
            }
            catch { return null; }
        }
    }

    /// <summary>One settings row: title and hint on the left, its control on the right (template in Theme.xaml).</summary>
    public class Row : ContentControl
    {
        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(Row));
        public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(Row));
        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }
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
            if (t == typeof(int)) return int.Parse((string)p, CultureInfo.InvariantCulture);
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
        public object Convert(object v, Type t, object p, CultureInfo c) => $"{(double)v:0.#} px";
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }
    public class Times : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => $"{(double)v:0.0#}×";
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
