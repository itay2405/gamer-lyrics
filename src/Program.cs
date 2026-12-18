using System;
using System.Threading;
using System.Windows;

namespace GamerLyrics
{
    static class Program
    {
        public const string Version = "1.1.1";
        public const string Repo = "itay2405/gamer-lyrics";
        public const int Port = 61337;

        public static Application CreateApp()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/GamerLyrics;component/Theme.xaml") });
            return app;
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
            if (args.Length >= 2 && args[0] == "--version") { System.IO.File.WriteAllText(args[1], Version); return 0; } // the updater checks a download starts
            // restarted by the updater: let the old copy finish exiting first
            int after = Array.IndexOf(args, "--after");
            if (after >= 0 && after + 1 < args.Length && int.TryParse(args[after + 1], out var pid))
                try { System.Diagnostics.Process.GetProcessById(pid).WaitForExit(15000); } catch { }
            int updated = Array.IndexOf(args, "--updated");

            using (var mutex = new Mutex(true, "GamerLyrics.SingleInstance", out bool first))
            {
                var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "GamerLyrics.OpenSettings");
                if (!first) { wake.Set(); return 0; } // already running: it opens its settings

                var app = CreateApp();
                var settings = Settings.Load(Settings.DefaultPath);
                var overlay = new Overlay(settings);
                var tray = new Tray(settings, overlay);
                if (updated >= 0) tray.JustUpdated();
                var server = new Server(Port, overlay, settings);
                try { server.Start(); }
                catch (Exception e)
                {
                    tray.Notify("Gamer Lyrics can't receive lyrics", $"Port {Port} is used by another program ({e.Message}).");
                }
                overlay.Show();
                ThreadPool.RegisterWaitForSingleObject(wake, (st, timedOut) => app.Dispatcher.BeginInvoke(new Action(() => tray.OpenSettings())), null, -1, false);
                app.Run();
                server.Stop();
                tray.Dispose();
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
