using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace GamerLyrics
{
    /// <summary>
    /// User settings, saved as JSON in %APPDATA%\GamerLyrics\settings.json.
    /// Every change is saved and raises <see cref="Changed"/> (the settings window binds straight to these properties).
    /// </summary>
    public class Settings : INotifyPropertyChanged
    {
        // ---- general ----
        public bool Enabled { get => Get(true); set => Set(value); }

        // ---- position ----
        public string Monitor { get => Get(""); set => Set(value ?? ""); }          // Screen.DeviceName, "" = main display
        public double PosX { get => Get(0.5); set => Set(Clamp(value, 0, 1)); }     // anchor, fraction of the monitor
        public double PosY { get => Get(0.34); set => Set(Clamp(value, 0, 1)); }
        public string Align { get => Get("Center"); set => Set(OneOf(value, "Center", "Left", "Center", "Right")); }
        public double Width { get => Get(0.7); set => Set(Clamp(value, 0.3, 1)); }  // max text width, fraction of the monitor

        // ---- text ----
        public string Font { get => Get(DefaultFont); set => Set(string.IsNullOrWhiteSpace(value) ? DefaultFont : value); }
        public double FontSize { get => Get(DefaultSize); set => Set(Math.Round(Clamp(value, 16, 140))); }
        public string Weight { get => Get("Bold"); set => Set(OneOf(value, "Bold", "Normal", "SemiBold", "Bold", "Black")); }
        public string Color { get => Get("#FFFFFF"); set => Set(ValidColor(value)); }
        public bool AlbumColor { get => Get(false); set => Set(value); }
        public double Opacity { get => Get(0.45); set => Set(Math.Round(Clamp(value, 0.05, 1), 2)); }

        // ---- effects (any combination) ----
        public bool Shadow { get => Get(true); set => Set(value); }
        public double ShadowStrength { get => Get(0.25); set => Set(Math.Round(Clamp(value, 0.1, 1), 2)); }
        public bool Outline { get => Get(true); set => Set(value); }
        public double OutlineWidth { get => Get(2.9); set => Set(Math.Round(Clamp(value, 1, 6), 1)); }
        public bool Glow { get => Get(true); set => Set(value); }
        public double GlowStrength { get => Get(0.1); set => Set(Math.Round(Clamp(value, 0.1, 1), 2)); }
        public bool Backdrop { get => Get(true); set => Set(value); }                 // dark panel behind the text
        public double BackdropOpacity { get => Get(0.1); set => Set(Math.Round(Clamp(value, 0.1, 0.9), 2)); }

        // ---- lyrics ----
        public bool Karaoke { get => Get(true); set => Set(value); }                // word-by-word highlight when the lyrics have word timing
        public double Unsung { get => Get(0.9); set => Set(Math.Round(Clamp(value, 0.1, 0.9), 2)); } // brightness of not-yet-sung words
        public bool WordRise { get => Get(true); set => Set(value); }                  // sung words lift slightly
        public bool WordGlow { get => Get(true); set => Set(value); }                  // the word being sung glows
        public bool WordSwell { get => Get(true); set => Set(value); }                 // words grow from 0.95 to a small peak as they're sung
        public bool LetterKaraoke { get => Get(true); set => Set(value); }             // words held 1 s+ light up letter by letter
        public bool Animations { get => Get(true); set => Set(value); }                // lines glide in and out

        // ---- lines ----
        public int NextLines { get => Get(1); set => Set((int)Clamp(value, 0, 3)); }   // upcoming lines shown under the current one
        public double NextSize { get => Get(0.73); set => Set(Math.Round(Clamp(value, 0.3, 1), 2)); }      // relative to the lyrics size
        public double NextOpacity { get => Get(0.63); set => Set(Math.Round(Clamp(value, 0.1, 1), 2)); }
        public bool ShowPrevious { get => Get(false); set => Set(value); }
        public double LineSpacing { get => Get(1.0); set => Set(Math.Round(Clamp(value, 0.5, 2.5), 2)); }
        public double ExtraSize { get => Get(0.58); set => Set(Math.Round(Clamp(value, 0.3, 1), 2)); }     // romanization, translation, backing vocals
        public bool BackgroundVocals { get => Get(true); set => Set(value); }
        public bool Duet { get => Get(true); set => Set(value); }                   // singers on opposite sides
        public bool Interlude { get => Get(true); set => Set(value); }              // countdown dots in instrumental breaks
        public bool HideWhenPaused { get => Get(true); set => Set(value); }

        // ---- languages ----
        public string Romanize { get => Get("below"); set => Set(OneOf(value, "off", "off", "below", "replace")); }
        public string Translate { get => Get("below"); set => Set(OneOf(value, "off", "off", "below", "replace")); }
        public string TranslateTo { get => Get("en"); set => Set(string.IsNullOrWhiteSpace(value) ? "en" : value); }

        // ---- song info ----
        public bool ShowTitle { get => Get(true); set => Set(value); }
        public bool ShowArtist { get => Get(true); set => Set(value); }
        public string SongInfo { get => Get("always"); set => Set(OneOf(value, "always", "change", "always")); }
        public double InfoSize { get => Get(0.4); set => Set(Math.Round(Clamp(value, 0.25, 0.8), 2)); }

        // ---- timing ----
        public int OffsetMs { get => Get(0); set => Set((int)Clamp(value, -5000, 5000)); }   // + = lyrics earlier
        public bool RememberPerSong { get => Get(true); set => Set(value); }
        public Dictionary<string, int> SongOffsets { get => Get(new Dictionary<string, int>()); set => Set(value ?? new Dictionary<string, int>()); }

        // ---- behavior ----
        public bool OnlyOverFullscreen { get => Get(false); set => Set(value); }
        public bool HideOverSpotify { get => Get(false); set => Set(value); }          // Spotify in front: its own lyrics are already there
        public bool FadeNearCursor { get => Get(true); set => Set(value); }           // see what's under the lyrics when you point at it
        public bool AutoRepair { get => Get(true); set => Set(value); }               // re-apply Spicetify after Spotify updates (while Spotify is closed)
        public bool Hotkeys { get => Get(true); set => Set(value); }
        public bool CheckUpdates { get => Get(true); set => Set(value); }
        public bool Welcomed { get => Get(false); set => Set(value); }
        public int Schema { get => Get(6); set => Set(value); }                    // settings format: 2 = sweep on, 3 = stackable effects, 4 = Spicy look, 6 = size relative to the screen

        // ---------------------------------------------------------------------------------
        public static readonly (string name, double y)[] Presets = { ("Top", 0.12), ("Upper", 0.34), ("Center", 0.5), ("Lower", 0.7), ("Bottom", 0.86) };

        [ScriptIgnore] public string FilePath { get; set; }
        public event PropertyChangedEventHandler PropertyChanged;
        /// <summary>Raised after any change (property name, or null for "everything").</summary>
        public event Action<string> Changed;

        readonly Dictionary<string, object> bag = new Dictionary<string, object>();
        bool loading;

        T Get<T>(T fallback, [CallerMemberName] string name = null) =>
            bag.TryGetValue(name, out var v) && v is T t ? t : fallback;

        void Set<T>(T value, [CallerMemberName] string name = null)
        {
            if (bag.TryGetValue(name, out var old) && Equals(old, value) && !(value is Dictionary<string, int>)) return;
            bag[name] = value;
            if (loading) return;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            Save();
            Changed?.Invoke(name);
        }

        static double Clamp(double v, double lo, double hi) => double.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v));
        static string OneOf(string v, string fallback, params string[] allowed) => allowed.Contains(v) ? v : fallback;
        static string ValidColor(string v)
        {
            try { System.Windows.Media.ColorConverter.ConvertFromString(v); return v; } catch { return "#FFFFFF"; }
        }
        /// <summary>Closest installed match to Spicy Lyrics' font: Windows 11's display cut of Segoe UI.</summary>
        public static readonly string DefaultFont =
            System.Windows.Media.Fonts.SystemFontFamilies.Any(f => f.Source == "Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";

        public const double DefaultSize = 46;
        /// <summary>How much to scale sizes (made for a 1080p screen) so lyrics take up the same share of any screen. Width and height in WPF units, i.e. after Windows' display scaling.</summary>
        public static double SizeFactor(double width, double height) => Math.Min(height, width * 9 / 16) / 1080;
        static double MainScreenFactor => SizeFactor(System.Windows.SystemParameters.PrimaryScreenWidth, System.Windows.SystemParameters.PrimaryScreenHeight);

        static IEnumerable<System.Reflection.PropertyInfo> Persisted => typeof(Settings).GetProperties()
            .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0 && !p.IsDefined(typeof(ScriptIgnoreAttribute), false));

        public static string DefaultPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamerLyrics", "settings.json");

        public static Settings Load(string path)
        {
            var s = new Settings { FilePath = path, loading = true };
            try
            {
                var raw = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                foreach (var p in Persisted.Where(p => raw.ContainsKey(p.Name)))
                {
                    try
                    {
                        object v = raw[p.Name];
                        if (p.PropertyType == typeof(Dictionary<string, int>))
                            v = (v as Dictionary<string, object>)?.ToDictionary(k => k.Key, k => Convert.ToInt32(k.Value));
                        else v = Convert.ChangeType(v, p.PropertyType, CultureInfo.InvariantCulture);
                        p.SetValue(s, v); // setters validate / clamp
                    }
                    catch { } // one bad value -> that setting keeps its default
                }
                // pre-1.0 previews stored a named position and a shadow on/off
                if (raw.TryGetValue("Position", out var old) && !raw.ContainsKey(nameof(PosY)))
                    foreach (var (name, y) in Presets) if (name == old as string) s.PosY = y;
                // 1.0/1.1 had one effect at a time and a next-line switch
                if (raw.TryGetValue("Effect", out var fx) && fx is string e && !raw.ContainsKey(nameof(Outline)))
                { s.Shadow = e == "Shadow"; s.Outline = e == "Outline"; s.Glow = e == "Glow"; }
                if (raw.TryGetValue("ShowNext", out var sn) && sn is bool next && !next && !raw.ContainsKey(nameof(NextLines))) s.NextLines = 0;
                // 1.1 moved the defaults to Spicy Lyrics' look: settings still at the old default follow
                if (!(raw.TryGetValue(nameof(Schema), out var sc) && Convert.ToInt32(sc) >= 4))
                {
                    if (s.Font == "Segoe UI") s.Font = DefaultFont;
                    if (s.Weight == "SemiBold") s.Weight = "Bold";
                    if (Math.Abs(s.NextSize - 0.58) < 0.001) s.NextSize = 0.95;
                }
                // sizes became relative to the screen in 1.2: one picked by hand keeps looking the same
                if (!(raw.TryGetValue(nameof(Schema), out sc) && Convert.ToInt32(sc) >= 6) && s.FontSize != DefaultSize) s.FontSize = s.FontSize / MainScreenFactor;
                s.Schema = 6;
            }
            catch { } // missing or corrupt file -> defaults
            s.loading = false;
            return s;
        }

        public void Save()
        {
            if (FilePath == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var all = Persisted.ToDictionary(p => p.Name, p => p.GetValue(this));
                File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(all));
            }
            catch { } // read-only profile etc.: keep running with in-memory settings
        }

        public void ResetToDefaults()
        {
            var keep = new[] { nameof(Welcomed), nameof(SongOffsets) };
            foreach (var k in bag.Keys.Where(k => !keep.Contains(k)).ToList()) bag.Remove(k);
            foreach (var p in typeof(Settings).GetProperties()) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p.Name));
            Save();
            Changed?.Invoke(null);
        }

        /// <summary>Total timing offset for a track (global + remembered per-song).</summary>
        public int OffsetFor(string track) =>
            OffsetMs + (RememberPerSong && track != null && SongOffsets.TryGetValue(track, out var o) ? o : 0);

        public void NudgeOffset(string track, int ms)
        {
            if (RememberPerSong && !string.IsNullOrEmpty(track))
            {
                var d = new Dictionary<string, int>(SongOffsets);
                d.TryGetValue(track, out var cur);
                cur = Math.Max(-5000, Math.Min(5000, cur + ms));
                if (cur == 0) d.Remove(track); else d[track] = cur;
                if (d.Count > 2000) d.Remove(d.Keys.First()); // keep the file small
                SongOffsets = d;
            }
            else OffsetMs += ms;
        }

        // ---- Start with Windows (HKCU Run key, no admin needed) ----
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        [ScriptIgnore]
        public bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("GamerLyrics") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("GamerLyrics", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                    else k.DeleteValue("GamerLyrics", false);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Autostart)));
            }
        }
    }
}
