using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GamerLyrics
{
    /// <summary>
    /// Health of everything the lyrics depend on (Spotify, Spicetify, our patch, Spicy Lyrics) and the fixes.
    /// Spotify updates replace its UI files, which silently removes Spicetify: <see cref="Repair"/> puts it back.
    /// </summary>
    public static class Doctor
    {
        static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string SpotifyExe => Path.Combine(AppData, "Spotify", "Spotify.exe");
        static string Apps => Path.Combine(AppData, "Spotify", "Apps");

        public static bool SpotifyInstalled => File.Exists(SpotifyExe);
        /// <summary>The Microsoft Store Spotify (it can replace the desktop app by itself, e.g. with the Xbox Game Bar widget).</summary>
        public static bool StoreSpotify => Directory.Exists(Path.Combine(Local, "Packages", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0"));
        public static bool SpotifyRunning => Process.GetProcessesByName("Spotify").Length > 0;

        public static string SpicetifyExe()
        {
            var local = Path.Combine(Local, "spicetify", "spicetify.exe");
            if (File.Exists(local)) return local;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try { var p = Path.Combine(dir.Trim(), "spicetify.exe"); if (File.Exists(p)) return p; } catch { }
            }
            return null;
        }

        /// <summary>Spotify is running our patched UI. A Spotify update brings back xpui.spa, which wins over the patched folder.</summary>
        public static bool Patched()
        {
            try
            {
                var index = Path.Combine(Apps, "xpui", "index.html");
                return !File.Exists(Path.Combine(Apps, "xpui.spa")) && File.Exists(index) && File.ReadAllText(index).Contains("gamer-lyrics.js");
            }
            catch { return false; }
        }

        public static string Problem(Overlay o)
        {
            if (!SpotifyInstalled) return StoreSpotify ? "Spotify switched to its Microsoft Store version, which can't run the lyrics" : "Spotify (desktop app from spotify.com) isn't installed";
            if (SpicetifyExe() == null) return "Spicetify isn't installed";
            if (!Patched()) return "Spotify updated and switched Spicetify off";
            if (o.Spicy == "terms") return "Spicy Lyrics is waiting for you to approve its terms in Spotify";
            if (o.Spicy == "check") return "Spicy Lyrics needs a quick human check in Spotify";
            return null;
        }

        static readonly object gate = new object();
        static bool busy;
        public static bool Busy { get { lock (gate) return busy; } }

        /// <summary>Re-applies Spicetify (updating it when Spotify outgrew it). restart = let Spicetify restart Spotify.</summary>
        public static Task<(bool ok, string log)> Repair(bool restart) => Task.Run(() =>
        {
            lock (gate) { if (busy) return (false, "A repair is already running."); busy = true; }
            var log = new System.Text.StringBuilder();
            try
            {
                var exe = SpicetifyExe();
                if (exe == null) return (false, "Spicetify isn't installed.");
                string n = restart ? "" : " -n";
                if (Run(exe, "apply" + n, log)) return (true, log.ToString());
                Run(exe, "upgrade", log);                                  // newer Spotify often needs a newer Spicetify
                if (Run(exe, "backup apply" + n, log)) return (true, log.ToString());
                if (Run(exe, "restore backup apply" + n, log)) return (true, log.ToString()); // stale backup from an older Spotify
                return (false, log.ToString());
            }
            finally { lock (gate) busy = false; }
        });

        static bool Run(string exe, string args, System.Text.StringBuilder log)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            };
            psi.EnvironmentVariables["NO_COLOR"] = "1";
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.StandardInput.Close(); // any prompt reads "no" instead of hanging
                    var err = p.StandardError.ReadToEndAsync();
                    var output = p.StandardOutput.ReadToEnd() + err.Result;
                    if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } log.AppendLine($"spicetify {args}: timed out"); return false; }
                    log.AppendLine($"> spicetify {args}").AppendLine(output.Trim());
                    bool failed = p.ExitCode != 0 || output.Split('\n').Any(l => l.TrimStart().StartsWith("error", StringComparison.OrdinalIgnoreCase) || l.Contains("[error]") || l.Contains("error:"));
                    return !failed;
                }
            }
            catch (Exception e) { log.AppendLine($"spicetify {args}: {e.Message}"); return false; }
        }

        /// <summary>Opens a visible PowerShell window running the latest installer (installs/updates Spicetify, Spicy Lyrics and the app).</summary>
        public static void RunInstaller() =>
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -Command \"irm https://github.com/{Program.Repo}/releases/latest/download/install.ps1 | iex\"")
            { UseShellExecute = true });

        public static void StartSpotify()
        {
            try { Process.Start(new ProcessStartInfo(SpotifyExe) { UseShellExecute = true }); }
            catch { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); }
        }
    }
}
