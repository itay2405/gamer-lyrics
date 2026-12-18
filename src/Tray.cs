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
        readonly Timer clickTimer = new Timer { Interval = SystemInformation.DoubleClickTime };

        public Tray(Settings settings, Overlay overlay, bool testMode = false)
        {
            s = settings; o = overlay; test = testMode;
            icon = new NotifyIcon { Icon = AppIcon(), Text = "Gamer Lyrics", ContextMenuStrip = menu, Visible = !testMode };
            menu.Renderer = new GothRenderer();
            menu.Font = new Font("Segoe UI", 10f);
            menu.Items.Add("…"); // a menu with no items never opens; rebuilt on every open
            menu.Opening += (a, e) => { Build(); e.Cancel = false; };
            // single click toggles, double click opens settings (wait to tell them apart)
            clickTimer.Tick += (a, e) => { clickTimer.Stop(); Toggle(); };
            icon.MouseClick += (a, e) => { if (e.Button == MouseButtons.Left) clickTimer.Start(); };
            icon.MouseDoubleClick += (a, e) => { if (e.Button == MouseButtons.Left) { clickTimer.Stop(); OpenSettings(); } };
            icon.BalloonTipClicked += (a, e) => { if (updateVersion != null) RunUpdate(); else OpenSettings(); };
            o.SongChanged += UpdateTooltip;
            o.HotKey += OnHotKey;

            if (!s.Welcomed && !test)
            {
                s.Welcomed = true;
                icon.ShowBalloonTip(8000, "Gamer Lyrics is running",
                    "Play a song in Spotify and the lyrics fade in. Double-click this icon for settings · Ctrl+Alt+L shows/hides.", ToolTipIcon.None);
            }
            if (s.CheckUpdates && !test) _ = CheckForUpdates(quiet: true);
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

        public void OpenSettings()
        {
            if (test) return;
            if (window == null)
            {
                window = new SettingsWindow(s, o, () => CheckForUpdates(quiet: false));
                window.Closed += (a, e) => window = null;
                window.Show();
            }
            if (window.WindowState == System.Windows.WindowState.Minimized) window.WindowState = System.Windows.WindowState.Normal;
            window.Activate();
        }

        // ---- menu ------------------------------------------------------------------------------
        internal void Build()
        {
            foreach (var old in menu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();
            menu.Items.Clear();
            var song = o.Song;

            menu.Items.Add(Label("GAMER LYRICS", header: true));
            if (!o.Connected) menu.Items.Add(Label("Waiting for Spotify — open it and play a song"));
            else
            {
                menu.Items.Add(Label(Trim(song.title != "" ? "♫  " + song.title + (song.artist != "" ? " — " + song.artist : "") : "Nothing playing", 56)));
                menu.Items.Add(Label(SourceLabel(song)));
            }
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
                case "amll": return song.timing == "word" ? "Word-synced karaoke · AMLL" : "Synced · AMLL";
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
            var i = new ToolStripMenuItem(text) { Checked = check, ShortcutKeyDisplayString = keys, Tag = tag, Padding = new Padding(0, 3, 0, 3) };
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

        void UpdateTooltip() =>
            icon.Text = Trim(o.Song.title != "" ? "Gamer Lyrics · " + o.Song.title : "Gamer Lyrics", 63); // NotifyIcon limit

        // ---- updates -------------------------------------------------------------------------
        /// <summary>Returns a status message for the settings window.</summary>
        public async Task<string> CheckForUpdates(bool quiet)
        {
            var latest = await Task.Run(() =>
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "GamerLyrics/" + Program.Version;
                    var json = wc.DownloadString($"https://api.github.com/repos/{Program.Repo}/releases/latest");
                    var tag = (string)new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json)["tag_name"];
                    return Version.TryParse(tag.TrimStart('v'), out var v) ? v : null;
                }
            }).ContinueWith(t => t.IsFaulted ? null : t.Result);
            if (latest == null) { if (quiet) return ""; throw new Exception("offline"); }
            if (latest <= Version.Parse(Program.Version)) return $"You're up to date (version {Program.Version}).";
            updateVersion = "v" + latest;
            if (quiet) icon.ShowBalloonTip(8000, "Gamer Lyrics update available", $"Version {latest} is out — click here to update.", ToolTipIcon.Info);
            else RunUpdate();
            return $"Version {latest} is available — updating…";
        }

        void RunUpdate() =>
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -Command \"irm https://github.com/{Program.Repo}/releases/latest/download/install.ps1 | iex\"")
            { UseShellExecute = true });

        public void Notify(string title, string text) => icon.ShowBalloonTip(8000, title, text, ToolTipIcon.Warning);

        public void Dispose() { window?.Close(); icon.Visible = false; icon.Dispose(); menu.Dispose(); clickTimer.Dispose(); }

        // ---- goth menu theme --------------------------------------------------------------------
        class GothRenderer : ToolStripProfessionalRenderer
        {
            static readonly Color Accent = Color.FromArgb(177, 23, 59);
            public GothRenderer() : base(new GothColors()) { RoundedEdges = false; }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var tag = e.Item.Tag as string;
                e.TextColor = tag == "header" ? Color.FromArgb(201, 71, 95) : e.Item.Enabled ? Color.FromArgb(238, 232, 243) : Color.FromArgb(156, 147, 168);
                base.OnRenderItemText(e);
            }
            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = e.ImageRectangle; r.Inflate(1, 1);
                using (var b = new SolidBrush(Accent)) g.FillEllipse(b, r);
                using (var p = new Pen(Color.White, Math.Max(1.6f, r.Width / 8f)))
                    g.DrawLines(p, new[] { new PointF(r.Left + r.Width * .28f, r.Top + r.Height * .52f), new PointF(r.Left + r.Width * .44f, r.Top + r.Height * .68f), new PointF(r.Left + r.Width * .74f, r.Top + r.Height * .34f) });
            }
        }
        class GothColors : ProfessionalColorTable
        {
            static readonly Color Bg = Color.FromArgb(18, 14, 21), Hover = Color.FromArgb(46, 22, 34), Line = Color.FromArgb(48, 39, 54);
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
