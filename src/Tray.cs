using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GamerLyrics
{
    /// <summary>Tray icon. Left-click: show/hide lyrics. Double-click or "Settings…": the settings window. Right-click: quick menu.</summary>
    public class Tray : IDisposable
    {
        readonly Settings s;
        readonly Overlay o;
        readonly NotifyIcon icon;
        internal readonly ContextMenuStrip menu = new ContextMenuStrip();
        string updateVersion;
        readonly bool test;
        SettingsWindow window;
        readonly Timer clickTimer = new Timer { Interval = SystemInformation.DoubleClickTime }, health = new Timer { Interval = 5000 };
        HoverCard card;
        Action balloonAction;
        bool warnedUnpatched, warnedStore, warnedTerms; int unpatchedChecks; DateTime nextAutoRepair = DateTime.MinValue, nextCheckNotice = DateTime.MinValue;

        public Tray(Settings settings, Overlay overlay, bool testMode = false)
        {
            s = settings; o = overlay; test = testMode;
            // no Text: Windows' one-line tooltip would cover the hover card
            icon = new NotifyIcon { Icon = AppIcon(), Text = "", ContextMenuStrip = menu, Visible = !testMode };
            var renderer = new GothRenderer();
            menu.Renderer = renderer;
            menu.Padding = new Padding(0, 4, 0, 4);
            menu.HandleCreated += (a, e) => renderer.NativeBorder = RoundCorners(menu.Handle);
            menu.Font = new Font("Segoe UI", 10f);
            menu.Items.Add("…"); // a menu with no items never opens; rebuilt on every open
            menu.Opening += (a, e) => { card?.Dismiss(); Build(); e.Cancel = false; };
            icon.MouseMove += (a, e) =>
            {
                if (test || menu.Visible) return;
                if (card == null) card = new HoverCard(o, s);
                card.Pop(() => TrayRect.Of(icon));
            };
            icon.MouseDown += (a, e) => card?.Dismiss();
            // single click toggles, double click opens settings (wait to tell them apart)
            clickTimer.Tick += (a, e) => { clickTimer.Stop(); Toggle(); };
            icon.MouseClick += (a, e) => { if (e.Button == MouseButtons.Left) clickTimer.Start(); };
            icon.MouseDoubleClick += (a, e) => { if (e.Button == MouseButtons.Left) { clickTimer.Stop(); OpenSettings(); } };
            icon.BalloonTipClicked += (a, e) => { var act = balloonAction ?? OpenSettings; balloonAction = null; act(); };
            icon.BalloonTipClosed += (a, e) => balloonAction = null;
            health.Tick += (a, e) => CheckHealth();
            if (!test) health.Start();
            o.HotKey += OnHotKey;

            if (!s.Welcomed && !test)
            {
                s.Welcomed = true;
                icon.ShowBalloonTip(8000, "Gamer Lyrics is running",
                    "Play a song in Spotify and the lyrics fade in. Double-click this icon for settings · Ctrl+Alt+L shows/hides.", ToolTipIcon.None);
            }
            if (!test)
            {
                Updater.CleanUp(Updater.AppDir); // files an update moved aside
                updates.Tick += (a, e) => UpdateTick();
                updates.Start();
            }
        }

        void Balloon(string title, string text, Action onClick, ToolTipIcon kind = ToolTipIcon.None)
        {
            balloonAction = onClick;
            icon.ShowBalloonTip(8000, title, text, kind);
        }

        // ---- Spotify updates switch Spicetify off: put it back -------------------------------
        void CheckHealth()
        {
            // Spicy Lyrics loads nothing until its terms are approved (first run, and again when it updates them): songs get line timing only
            if (o.Spicy == "on") warnedTerms = false;
            if (o.Connected && o.Spicy == "terms" && !warnedTerms)
            {
                warnedTerms = true;
                Balloon("Spicy Lyrics needs your approval", "Click to open Spotify, then \"Approve and continue\" in the Spicy Lyrics window to get word-by-word timing. Declined it? Restart Spotify to see it again.",
                    Doctor.StartSpotify);
            }
            if (o.Connected && o.Spicy == "check" && DateTime.Now > nextCheckNotice)
            {
                nextCheckNotice = DateTime.Now.AddHours(6);
                Balloon("Spicy Lyrics needs a quick check", "It wants to confirm you're human before it loads word timing. Click to open Spotify and answer it in the panel on the right.",
                    Doctor.StartSpotify);
            }
            if (!Doctor.SpotifyInstalled && Doctor.StoreSpotify && !warnedStore)
            {
                warnedStore = true;
                Balloon("Spotify switched to its Store version — lyrics are off", "The Microsoft Store version can't run Gamer Lyrics. Click to put back the desktop version (you'll sign in to Spotify again).",
                    Doctor.RunInstaller);
            }
            if (Doctor.Busy || Doctor.SpicetifyExe() == null || !Doctor.SpotifyInstalled) return;
            if (o.Connected || Doctor.Patched()) { unpatchedChecks = 0; warnedUnpatched = false; return; }
            if (++unpatchedChecks < 3) return; // ~15 s: not while an installer is in the middle of applying
            if (!Doctor.SpotifyRunning)
            {
                if (s.AutoRepair && DateTime.Now > nextAutoRepair) { nextAutoRepair = DateTime.Now.AddMinutes(30); _ = Repair(restart: false, quiet: true); }
            }
            else if (!warnedUnpatched)
            {
                warnedUnpatched = true;
                Balloon("Spotify updated — lyrics are paused", "The update switched Spicetify off. Click to fix it now (Spotify restarts), or it's fixed for you next time Spotify closes.",
                    () => _ = Repair(restart: true, quiet: false));
            }
        }

        /// <summary>Re-applies Spicetify. Returns a message for the settings window.</summary>
        public async Task<string> Repair(bool restart, bool quiet)
        {
            var (ok, log) = await Doctor.Repair(restart);
            if (ok && quiet) return "Fixed.";
            if (ok) { Balloon("Fixed", restart ? "Spicetify is back on — Spotify is restarting." : "Spicetify is back on.", null); return "Fixed."; }
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gamerlyrics-repair.log"), log); } catch { }
            Balloon("Couldn't fix Spicetify automatically", "Click to run the Gamer Lyrics installer — it repairs Spotify, Spicetify and Spicy Lyrics.", Doctor.RunInstaller, ToolTipIcon.Warning);
            return "Couldn't fix it automatically (log: %TEMP%\\gamerlyrics-repair.log). Try the installer.";
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        /// <summary>Windows 11: rounded menu corners and a matching border. False on Windows 10.</summary>
        static bool RoundCorners(IntPtr h)
        {
            try
            {
                int round = 2, border = 55 << 16 | 45 << 8 | 48; // DWMWCP_ROUND; the menu's line color as COLORREF (0x00BBGGRR)
                return DwmSetWindowAttribute(h, 33, ref round, 4) == 0 && DwmSetWindowAttribute(h, 34, ref border, 4) == 0;
            }
            catch { return false; }
        }

        public static Icon AppIcon()
        {
            using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                return new Icon(st, SystemInformation.SmallIconSize);
        }

        // ---- actions (menu + hotkeys) ------------------------------------------------------
        internal void Toggle() { s.Enabled = !s.Enabled; o.Osd(s.Enabled ? "Lyrics on" : "Lyrics hidden  ·  Ctrl+Alt+L to show"); }
        void NudgeOpacity(int dir)
        {
            s.Opacity = Math.Round(Math.Max(0.05, Math.Min(1, s.Opacity + dir * 0.05)), 2);
            o.Osd($"Opacity {s.Opacity:P0}");
        }
        void NudgeOffset(int ms)
        {
            s.NudgeOffset(o.Song.track, ms);
            int total = s.OffsetFor(o.Song.track);
            o.Osd("Timing " + (total == 0 ? "in sync" : $"{Math.Abs(total) / 1000.0:0.0} s {(total > 0 ? "earlier" : "later")}") +
                  (s.RememberPerSong && o.Song.track != "" ? "  ·  saved for this song" : ""));
        }

        internal void OnHotKey(int id)
        {
            switch (id)
            {
                case 1: Toggle(); break;
                case 2: NudgeOpacity(+1); break;
                case 3: NudgeOpacity(-1); break;
                case 4: NudgeOffset(+100); break;
                case 5: NudgeOffset(-100); break;
            }
        }

        public void OpenSettings() => OpenSettings(null);
        public void OpenSettings(string page)
        {
            if (test) return;
            if (window == null)
            {
                window = new SettingsWindow(s, o, () => CheckForUpdates(quiet: false), r => Repair(r, quiet: false));
                window.Closed += (a, e) => window = null;
                window.Show();
            }
            if (window.WindowState == System.Windows.WindowState.Minimized) window.WindowState = System.Windows.WindowState.Normal;
            if (page != null) window.Go(page);
            window.Activate();
        }

        // ---- menu ------------------------------------------------------------------------------
        internal void Build()
        {
            foreach (var old in menu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();
            menu.Items.Clear();
            var song = o.Song;

            menu.Items.Add(Label("GAMER LYRICS", header: true));
            if (!o.Connected) menu.Items.Add(Label(Doctor.SpotifyRunning ? "Spotify isn't connected" : "Waiting for Spotify"));
            else
            {
                menu.Items.Add(Label(Trim(song.title != "" ? song.title + (song.artist != "" ? " — " + song.artist : "") : "Nothing playing", 56)));
                if (SourceLabel(song) != "") menu.Items.Add(Label(SourceLabel(song)));
            }
            var problem = Doctor.Problem(o);
            if (problem != null) menu.Items.Add(Item("⚠  " + Trim(problem, 48) + "…", () => OpenSettings("Status"), tag: "warn"));
            else if (!o.Connected && !Doctor.SpotifyRunning && Doctor.SpotifyInstalled) menu.Items.Add(Item("Open Spotify", Doctor.StartSpotify));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("Show lyrics", Toggle, s.Enabled, "Ctrl+Alt+L"));
            menu.Items.Add(Item("Romanization", () => s.Romanize = s.Romanize == "off" ? "below" : "off", s.Romanize != "off"));
            menu.Items.Add(Item("Translation", () => s.Translate = s.Translate == "off" ? "below" : "off", s.Translate != "off"));
            menu.Items.Add(Item("Drag to position…", () => { OpenSettings(); o.BeginDrag(); }, tag: "window"));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("Settings…", OpenSettings, bold: true, tag: "window"));
            if (updateVersion != null) menu.Items.Add(Item($"Update to {updateVersion}", RunUpdate, tag: "external"));
            menu.Items.Add(Item("Exit", () => System.Windows.Application.Current.Shutdown(), tag: "exit"));
        }

        public static string SourceLabel(Song song)
        {
            switch (song.source)
            {
                case "spicy": return song.timing == "word" ? "Word-synced · Spicy Lyrics" : song.timing == "line" ? "Line-synced · Spicy Lyrics" : "Spicy Lyrics";
                case "amll": return song.timing == "word" ? "Word-synced · AMLL" : "Line-synced · AMLL";
                case "spotify": return "Line-synced · Spotify";
                case "lrclib": return song.timing == "word" ? "Word-synced · LRCLIB" : "Line-synced · LRCLIB";
                case "loading": return "Looking for lyrics…";
                case "unsynced": return "Only unsynced lyrics for this song";
                case "none": return "No lyrics found for this song";
                default: return "";
            }
        }

        ToolStripMenuItem Item(string text, Action onClick, bool check = false, string keys = null, string tag = null, bool bold = false)
        {
            var i = new ToolStripMenuItem(text) { Checked = check, ShortcutKeyDisplayString = keys, Tag = tag, Padding = new Padding(0, 4, 0, 4) };
            if (bold) i.Font = new Font("Segoe UI Semibold", 10f);
            i.Click += (a, e) =>
            {
                try { onClick(); }
                catch (Exception ex) { if (test) throw; icon.ShowBalloonTip(4000, "Gamer Lyrics", ex.Message, ToolTipIcon.Warning); }
            };
            return i;
        }
        static ToolStripMenuItem Label(string text, bool header = false)
        {
            var l = new ToolStripMenuItem(text) { Enabled = false, Tag = header ? "header" : "label" };
            if (header) l.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            return l;
        }
        static string Trim(string t, int n) => t.Length <= n ? t : t.Substring(0, n - 1) + "…";


        // ---- updates -------------------------------------------------------------------------
        // Checks GitHub every 6 h; a newer release is downloaded and verified in the background, then swapped in and the
        // app restarts itself while no song is playing (so lyrics never blink mid-song). Settings are kept.
        Updater.Release pending;
        string staged;
        bool downloading;
        int updateFailures;
        DateTime nextCheck = DateTime.Now.AddSeconds(20);
        readonly Timer updates = new Timer { Interval = 60000 };

        bool Idle => !o.Clock.Playing && (window == null || !window.IsVisible);

        void UpdateTick()
        {
            if (staged != null) { if (Idle) ApplyUpdate(); return; }
            if (s.CheckUpdates && !downloading && DateTime.Now >= nextCheck)
            {
                nextCheck = DateTime.Now.AddHours(6);
                _ = CheckForUpdates(quiet: true);
            }
        }

        /// <summary>Returns a status message for the settings window. Asked for by hand, a found update installs right away.</summary>
        public async Task<string> CheckForUpdates(bool quiet)
        {
            if (staged != null) { if (!quiet) ApplyUpdate(); return $"Version {pending.Version} is ready — restarting to install it…"; }
            if (downloading) return "Downloading the update…";
            Updater.Release r;
            try { r = await Task.Run(() => Updater.Latest()); }
            catch (Exception e) { Updater.Note("check failed: " + e.Message); if (quiet) return ""; throw; }
            if (!Updater.IsNewer(r)) return $"You're up to date (version {Program.Version}).";
            pending = r; updateVersion = "v" + r.Version;
            downloading = true;
            try { staged = await Task.Run(() => Updater.Download(r)); }
            catch (Exception e)
            {
                Updater.Note($"download of {r.Tag} failed: {e.Message}");
                if (!quiet || ++updateFailures == 3) // a flaky network gets a few quiet retries first
                    Balloon("Couldn't update Gamer Lyrics", $"Version {r.Version} is out. Click to install it with the installer instead.", Doctor.RunInstaller, ToolTipIcon.Warning);
                nextCheck = DateTime.Now.AddMinutes(30);
                return $"Version {r.Version} is out, but the download failed. Try again later.";
            }
            finally { downloading = false; }
            Updater.Note($"{r.Tag} downloaded and verified");
            if (!quiet || Idle) ApplyUpdate();
            return $"Updating to version {r.Version}…";
        }

        void ApplyUpdate()
        {
            var from = staged; staged = null;
            try
            {
                Updater.Install(from, Updater.AppDir);
                Updater.UpdateExtension(Updater.AppDir);
            }
            catch (Exception e)
            {
                Updater.Note("install failed: " + e);
                Balloon("Couldn't update Gamer Lyrics", "Click to install the update with the installer instead.", Doctor.RunInstaller, ToolTipIcon.Warning);
                return;
            }
            Updater.Note($"installed {pending.Tag}, restarting");
            s.Save();
            Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Updater.AppDir, "GamerLyrics.exe"), $"--after {Process.GetCurrentProcess().Id} --updated") { UseShellExecute = false });
            System.Windows.Application.Current.Shutdown();
        }

        /// <summary>First start after a self-update.</summary>
        public void JustUpdated()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GamerLyrics_is1", true)) // installed with the setup wizard
                if (k != null) { k.SetValue("DisplayVersion", Program.Version); k.SetValue("DisplayName", "Gamer Lyrics"); }
            Balloon($"Gamer Lyrics updated to {Program.Version}", "Click to see what's new.",
                () => Process.Start(new ProcessStartInfo($"https://github.com/{Program.Repo}/releases/tag/v{Program.Version}") { UseShellExecute = true }), ToolTipIcon.Info);
        }

        void RunUpdate() { if (staged != null) ApplyUpdate(); else _ = CheckForUpdates(quiet: false); }

        public void Notify(string title, string text) => icon.ShowBalloonTip(8000, title, text, ToolTipIcon.Warning);

        public void Dispose() { window?.Close(); card?.Close(); icon.Visible = false; icon.Dispose(); menu.Dispose(); clickTimer.Dispose(); health.Dispose(); updates.Dispose(); }

        // ---- goth menu theme --------------------------------------------------------------------
        class GothRenderer : ToolStripProfessionalRenderer
        {
            static readonly Color Bg = Color.FromArgb(23, 22, 27), Hover = Color.FromArgb(44, 41, 51), Line = Color.FromArgb(48, 45, 55);
            internal bool NativeBorder; // Windows 11 draws a rounded border for us
            public GothRenderer() : base(new GothColors()) { RoundedEdges = false; }

            // hover: a soft rounded pill inset from the edges, no hard outline
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new RectangleF(5, 1, e.Item.Width - 10, e.Item.Height - 2);
                using (var path = Rounded(r, 5)) using (var b = new SolidBrush(Hover)) g.FillPath(b, path);
            }
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { using (var b = new SolidBrush(Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (NativeBorder) return;
                using (var p = new Pen(Line)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var p = new Pen(Line)) e.Graphics.DrawLine(p, 12, y, e.Item.Width - 12, y);
            }
            static GraphicsPath Rounded(RectangleF r, float rad)
            {
                var p = new GraphicsPath(); float d = rad * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure(); return p;
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var tag = e.Item.Tag as string;
                bool shortcut = e.Item is ToolStripMenuItem mi && mi.ShortcutKeyDisplayString != null && e.Text == mi.ShortcutKeyDisplayString;
                e.TextColor = shortcut ? Color.FromArgb(120, 116, 128) : tag == "header" ? Color.FromArgb(138, 133, 147) : tag == "warn" ? Color.FromArgb(240, 163, 180) : e.Item.Enabled ? Color.FromArgb(236, 234, 240) : Color.FromArgb(154, 151, 163);
                base.OnRenderItemText(e);
            }
            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = e.ImageRectangle;
                using (var p = new Pen(Color.FromArgb(236, 234, 240), Math.Max(1.6f, r.Width / 9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new[] { new PointF(r.Left + r.Width * .28f, r.Top + r.Height * .52f), new PointF(r.Left + r.Width * .44f, r.Top + r.Height * .68f), new PointF(r.Left + r.Width * .74f, r.Top + r.Height * .34f) });
            }
        }
        class GothColors : ProfessionalColorTable
        {
            static readonly Color Bg = Color.FromArgb(23, 22, 27), Hover = Color.FromArgb(40, 37, 46), Line = Color.FromArgb(46, 43, 53);
            public override Color ToolStripDropDownBackground => Bg;
            public override Color ImageMarginGradientBegin => Bg;
            public override Color ImageMarginGradientMiddle => Bg;
            public override Color ImageMarginGradientEnd => Bg;
            public override Color MenuBorder => Line;
            public override Color MenuItemBorder => Hover;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
            public override Color MenuItemPressedGradientBegin => Hover;
            public override Color MenuItemPressedGradientEnd => Hover;
            public override Color SeparatorDark => Line;
            public override Color SeparatorLight => Bg;
            public override Color CheckBackground => Bg;
            public override Color CheckSelectedBackground => Hover;
            public override Color CheckPressedBackground => Hover;
        }
    }
}
