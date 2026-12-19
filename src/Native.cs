using System;
using System.Runtime.InteropServices;

namespace GamerLyrics
{
    static class Native
    {
        public const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public int x, y; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);

        /// <summary>Screen position of the mouse, false when it's hidden (most games hide it while playing).</summary>
        public static bool CursorVisible(out int x, out int y)
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
            bool ok = GetCursorInfo(ref ci) && (ci.flags & 1) != 0;
            x = ci.x; y = ci.y;
            return ok;
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        /// <summary>Bounds of the top-level window at a screen point.</summary>
        public static System.Windows.Rect WindowRectAt(int x, int y)
        {
            var h = GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2); // GA_ROOT
            return h != IntPtr.Zero && GetWindowRect(h, out var r) ? new System.Windows.Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : System.Windows.Rect.Empty;
        }

        /// <summary>Process name of the foreground window ("" if unknown).</summary>
        public static string ForegroundProcessName()
        {
            try
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out int pid);
                using (var p = System.Diagnostics.Process.GetProcessById(pid)) return p.ProcessName;
            }
            catch { return ""; }
        }

        /// <summary>True when the foreground window covers its whole monitor (a fullscreen or borderless game/video).</summary>
        public static bool ForegroundIsFullscreen()
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == GetShellWindow()) return false;
            var cls = new System.Text.StringBuilder(64); GetClassName(h, cls, 64);
            var c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false; // desktop / taskbar
            if (!GetWindowRect(h, out var r)) return false;
            var b = System.Windows.Forms.Screen.FromHandle(h).Bounds;
            return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
        }
    }
}
