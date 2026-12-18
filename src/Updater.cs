using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace GamerLyrics
{
    /// <summary>
    /// Silent self-update from GitHub releases: download GamerLyrics.zip, check its SHA-256 against the digest GitHub
    /// publishes, make sure the new exe starts and reports the expected version, then swap the files in place (a running
    /// exe can be renamed on Windows, so the old one is moved aside to *.old) and update the Spotify extension files.
    /// Any failure leaves the installed copy untouched.
    /// </summary>
    public static class Updater
    {
        public class Release { public Version Version; public string Tag, ZipUrl, Sha256, Page; }

        public static string AppDir => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        public static string Log => Path.Combine(Path.GetTempPath(), "gamerlyrics-update.log");

        /// <summary>The newest release on GitHub, or null when offline / no usable asset.</summary>
        public static Release Latest()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "GamerLyrics/" + Program.Version;
                var json = wc.DownloadString($"https://api.github.com/repos/{Program.Repo}/releases/latest");
                return Parse(json);
            }
        }

        public static Release Parse(string json)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var tag = d["tag_name"] as string ?? "";
            if (!Version.TryParse(tag.TrimStart('v'), out var v)) return null;
            var zip = (d.TryGetValue("assets", out var a) ? a as System.Collections.ArrayList : null)?.OfType<Dictionary<string, object>>()
                .FirstOrDefault(x => x["name"] as string == "GamerLyrics.zip");
            if (zip == null) return null;
            var digest = zip.TryGetValue("digest", out var dg) ? dg as string : null; // "sha256:…" (GitHub fills this in for new uploads)
            return new Release
            {
                Version = v, Tag = tag, ZipUrl = zip["browser_download_url"] as string, Page = d.TryGetValue("html_url", out var h) ? h as string : null,
                Sha256 = digest != null && digest.StartsWith("sha256:") ? digest.Substring(7).ToLowerInvariant() : null,
            };
        }

        public static bool IsNewer(Release r) => r != null && r.Version > Version.Parse(Program.Version);

        /// <summary>Downloads and checks a release; returns the folder holding its files, ready for <see cref="Install"/>.</summary>
        public static string Download(Release r)
        {
            var root = Path.Combine(Path.GetTempPath(), "GamerLyrics-update-" + r.Version);
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            var zip = Path.Combine(root, "GamerLyrics.zip");
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "GamerLyrics/" + Program.Version;
                wc.DownloadFile(r.ZipUrl, zip);
            }
            return Stage(zip, root, r.Version, r.Sha256);
        }

        /// <summary>Unpacks and verifies a downloaded zip (hash when known, and the exe must start and report <paramref name="expect"/>).</summary>
        public static string Stage(string zip, string root, Version expect, string sha256)
        {
            if (sha256 != null)
                using (var f = File.OpenRead(zip)) using (var h = SHA256.Create())
                {
                    var got = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                    if (got != sha256) throw new Exception("download is corrupt (checksum mismatch)");
                }
            var x = Path.Combine(root, "x");
            ZipFile.ExtractToDirectory(zip, x);
            var exe = Path.Combine(x, "GamerLyrics.exe");
            if (!File.Exists(exe)) throw new Exception("GamerLyrics.exe missing from the download");
            var vf = Path.Combine(root, "version.txt");
            using (var p = Process.Start(new ProcessStartInfo(exe, $"--version \"{vf}\"") { UseShellExecute = false, CreateNoWindow = true }))
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } throw new Exception("the new version didn't start"); }
            var reported = File.Exists(vf) ? File.ReadAllText(vf).Trim() : "";
            if (!Version.TryParse(reported, out var rv) || rv != expect) throw new Exception($"the new version reports '{reported}', expected {expect}");
            return x;
        }

        /// <summary>Swaps the staged files into <paramref name="dir"/>; on any error puts the old files back.</summary>
        public static void Install(string staged, string dir)
        {
            var moved = new List<string>(); var added = new List<string>();
            try
            {
                foreach (var src in Directory.GetFiles(staged))
                {
                    var dst = Path.Combine(dir, Path.GetFileName(src));
                    if (File.Exists(dst))
                    {
                        var old = dst + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(dst, old); // works for the running exe too
                        moved.Add(dst);
                    }
                    File.Copy(src, dst); added.Add(dst);
                }
            }
            catch
            {
                foreach (var f in added) try { File.Delete(f); } catch { }
                foreach (var f in moved) try { File.Move(f + ".old", f); } catch { }
                throw;
            }
        }

        /// <summary>After a restart: removes the files the update moved aside.</summary>
        public static void CleanUp(string dir)
        {
            foreach (var f in Directory.GetFiles(dir, "*.old")) try { File.Delete(f); } catch { }
        }

        /// <summary>
        /// Copies the new extension scripts wherever the old ones are installed: Spicetify's Extensions folder (used by
        /// every later 'spicetify apply') and Spotify's patched UI (picked up the next time Spotify starts).
        /// </summary>
        public static void UpdateExtension(string dir)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var targets = new[] { Path.Combine(appData, "spicetify", "Extensions"), Path.Combine(appData, "Spotify", "Apps", "xpui", "extensions") };
            foreach (var name in new[] { "gamer-lyrics.js", "gamer-lyrics-spicy.js" })
            {
                var src = Path.Combine(dir, name);
                if (!File.Exists(src)) continue;
                foreach (var t in targets)
                {
                    var dst = Path.Combine(t, name);
                    if (File.Exists(dst)) try { File.Copy(src, dst, true); } catch (Exception e) { Note("extension copy failed: " + dst + ": " + e.Message); }
                }
            }
        }

        public static void Note(string text)
        {
            try { File.AppendAllText(Log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}"); } catch { }
        }
    }
}
