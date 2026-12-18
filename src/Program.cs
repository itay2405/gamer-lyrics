using System;
using System.Threading;
using System.Windows;

namespace GamerLyrics
{
    static class Program
    {
        public const string Version = "1.1.0";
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

            using (var mutex = new Mutex(true, "GamerLyrics.SingleInstance", out bool first))
            {
                var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "GamerLyrics.OpenSettings");
                if (!first) { wake.Set(); return 0; } // already running: it opens its settings

                var app = CreateApp();
                var settings = Settings.Load(Settings.DefaultPath);
                var overlay = new Overlay(settings);
                var tray = new Tray(settings, overlay);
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
