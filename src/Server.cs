using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace GamerLyrics
{
    /// <summary>
    /// localhost endpoint the Spicetify extension POSTs to ~10x per second (position; the full lyrics only when they change).
    /// The reply tells the extension which lyrics revision we hold and which extras (romanization, translation) to prepare.
    /// </summary>
    public class Server
    {
        public const string SpotifyOrigin = "https://xpui.app.spotify.com";
        readonly HttpListener listener = new HttpListener();
        readonly Overlay overlay;
        readonly Settings settings;

        public Server(int port, Overlay overlay, Settings settings)
        {
            this.overlay = overlay; this.settings = settings;
            listener.Prefixes.Add($"http://localhost:{port}/");
        }

        public void Start()
        {
            listener.Start();
            new Thread(Loop) { IsBackground = true, Name = "GamerLyrics.Server" }.Start();
        }

        public void Stop() { try { listener.Close(); } catch { } }

        void Loop()
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = listener.GetContext(); } catch { return; } // listener closed
                try { Handle(ctx); }
                catch { try { ctx.Response.StatusCode = 400; } catch { } }
                finally { try { ctx.Response.Close(); } catch { } }
            }
        }

        void Handle(HttpListenerContext ctx)
        {
            var req = ctx.Request; var res = ctx.Response;
            string origin = req.Headers["Origin"];
            // Browsers always send Origin on cross-site requests: only Spotify's own page may talk to us.
            if (origin != null && origin != SpotifyOrigin) { res.StatusCode = 403; return; }
            if (origin != null)
            {
                res.AddHeader("Access-Control-Allow-Origin", origin);
                res.AddHeader("Vary", "Origin");
                res.AddHeader("Access-Control-Allow-Private-Network", "true");
                res.AddHeader("Access-Control-Allow-Headers", "content-type");
            }
            if (req.HttpMethod == "OPTIONS") { res.StatusCode = 204; return; }

            if (req.HttpMethod == "POST")
            {
                if (req.ContentLength64 > 8 * 1024 * 1024) { res.StatusCode = 413; return; }
                string body;
                using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                var beat = Beat.Parse(body);
                int have = (int)overlay.Dispatcher.Invoke(new Func<int>(() => overlay.Receive(beat)));
                Json(res, new
                {
                    have,
                    romanize = settings.Romanize != "off",
                    translate = settings.Translate != "off" ? settings.TranslateTo : "",
                    version = Program.Version,
                });
                return;
            }
            if (req.HttpMethod == "GET" && req.Url.AbsolutePath == "/snapshot.png")
            {
                var png = (byte[])overlay.Dispatcher.Invoke(new Func<byte[]>(overlay.Snapshot));
                Write(res, "image/png", png);
                return;
            }
            if (req.HttpMethod == "GET") // troubleshooting: what the overlay holds and shows right now
            {
                var state = overlay.Dispatcher.Invoke(new Func<object>(() =>
                {
                    var song = overlay.Song; var f = overlay.LastFrame;
                    return new
                    {
                        version = Program.Version, connected = overlay.Connected, playing = overlay.Clock.Playing, pos = (int)overlay.Clock.Now,
                        track = song.track, title = song.title, artist = song.artist, source = song.source, timing = song.timing, spicy = overlay.Spicy, patched = Doctor.Patched(),
                        lines = song.lines.Count, duet = song.IsDuet, rev = overlay.Rev, color = song.color,
                        active = f.Active.Select(l => new { l.text, l.roman, l.trans, l.agent, bg = l.bg?.text, timed = l.words != null }).ToArray(),
                        next = f.Next?.text, interlude = f.InterludeProgress, showing = overlay.Showing,
                    };
                }));
                Json(res, state);
                return;
            }
            res.StatusCode = 405;
        }

        static void Json(HttpListenerResponse res, object o) =>
            Write(res, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(o)));

        static void Write(HttpListenerResponse res, string type, byte[] data)
        {
            res.ContentType = type;
            res.ContentLength64 = data.Length;
            res.OutputStream.Write(data, 0, data.Length);
        }
    }
}
