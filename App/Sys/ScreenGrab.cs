using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using ScreenDataCalc.Core;
using D = System.Drawing;

namespace Novasnap.Sys
{
    /// <summary>撮った時点の窓 1 つ。Own は Novasnap 自身の窓（アプリの判定では素通しする）</summary>
    public sealed record WinItem(IntPtr Handle, D.Rectangle Bounds, string Name, bool Shell, bool Own = false);

    /// <summary>キーを押した時点の画面（静止画）と、窓の並び</summary>
    public sealed class Shot
    {
        public required BitmapSource Image { get; init; }
        /// <summary>全画面（すべてのモニター）の位置と大きさ。物理ピクセル</summary>
        public required D.Rectangle Area { get; init; }
        /// <summary>手前から順</summary>
        public required List<WinItem> Windows { get; init; }
        /// <summary>撮る直前に使っていた窓</summary>
        public WinItem? Foreground { get; init; }
        public DateTime Time { get; } = DateTime.Now;

        public WinItem? WindowAt(int x, int y) => Windows.Find(w => w.Bounds.Contains(x, y));

        /// <summary>範囲がどのアプリの画面か（決まらなければ null = Main）</summary>
        public string? AppOf(D.Rectangle r)
        {
            var spots = new List<WindowSpot>(Windows.Count);
            foreach (var w in Windows)
                if (!w.Own) spots.Add(new WindowSpot(ToBox(w.Bounds), w.Shell ? null : w.Name));
            return AppPicker.Pick(ToBox(r), spots);
        }

        private static Box ToBox(D.Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

        /// <summary>画面の座標の範囲を切り出す（画面の外は除く）。何も残らなければ null</summary>
        public BitmapSource? Crop(D.Rectangle r)
        {
            r.Intersect(Area);
            if (r.Width <= 0 || r.Height <= 0) return null;
            return ImageIo.Crop(Image, new System.Windows.Int32Rect(r.X - Area.X, r.Y - Area.Y, r.Width, r.Height));
        }
    }

    public static class ScreenGrab
    {
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, Native.EnumWindowsProc proc, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder name, int max);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);

        /// <param name="appNameFrom">title = アプリの表示名 / process = 実行ファイル名</param>
        public static Shot Take(string appNameFrom)
        {
            var area = Monitors.VirtualScreen;
            var front = Native.GetForegroundWindow();
            BitmapSource image;
            using (var bmp = ScreenReader.Capture(area)) image = ImageIo.FromGdi(bmp);
            var windows = Windows(appNameFrom, out var foreground, front);
            return new Shot { Image = image, Area = area, Windows = windows, Foreground = foreground };
        }

        private static List<WinItem> Windows(string appNameFrom, out WinItem? foreground, IntPtr front)
        {
            var list = new List<WinItem>();
            var names = new Dictionary<uint, string>();
            WinItem? fg = null;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                if ((ex & Native.WS_EX_TRANSPARENT) != 0) return true;   // クリックを素通しする重ね表示
                var cls = new StringBuilder(128);
                GetClassName(h, cls, cls.Capacity);
                var c = cls.ToString();
                bool shell = c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
                var b = Bounds(h);
                if (b.Width < 2 || b.Height < 2) return true;
                Native.GetWindowThreadProcessId(h, out var owner);
                var item = new WinItem(h, b, shell ? "" : AppName(h, names, appNameFrom), shell, owner == Environment.ProcessId);
                list.Add(item);
                if (h == front) fg = item;
                return true;
            }, IntPtr.Zero);
            foreground = fg;
            return list;
        }

        /// <summary>影を除いた見た目どおりの窓の範囲</summary>
        private static D.Rectangle Bounds(IntPtr h)
        {
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT r, Marshal.SizeOf<Native.RECT>()) != 0 || r.Width <= 0)
                if (!Native.GetWindowRect(h, out r)) return D.Rectangle.Empty;
            return new D.Rectangle(r.Left, r.Top, r.Width, r.Height);
        }

        private static string AppName(IntPtr h, Dictionary<uint, string> cache, string from)
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            var name = ProcessName(pid, cache, from);
            // ストアアプリは入れ物の窓なので、中の窓の持ち主を見る
            if (name.StartsWith("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) || name == "Application Frame Host")
            {
                uint inner = 0;
                EnumChildWindows(h, (child, _) =>
                {
                    Native.GetWindowThreadProcessId(child, out var p);
                    if (p == pid) return true;
                    inner = p;
                    return false;
                }, IntPtr.Zero);
                if (inner != 0) return ProcessName(inner, cache, from);
                var title = new StringBuilder(256);
                Native.GetWindowText(h, title, title.Capacity);
                return title.ToString().Trim();
            }
            return name;
        }

        private static string ProcessName(uint pid, Dictionary<uint, string> cache, string from)
        {
            if (cache.TryGetValue(pid, out var hit)) return hit;
            var name = "";
            try
            {
                // 管理者で動いているアプリでも場所は取れる
                var p = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
                if (p != IntPtr.Zero)
                {
                    try
                    {
                        var sb = new StringBuilder(1024);
                        int size = sb.Capacity;
                        if (QueryFullProcessImageName(p, 0, sb, ref size))
                        {
                            var path = sb.ToString();
                            if (from == "title") name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? "";
                            if (name.Length == 0) name = Path.GetFileNameWithoutExtension(path);
                        }
                    }
                    finally { CloseHandle(p); }
                }
                if (name.Length == 0) { using var proc = Process.GetProcessById((int)pid); name = proc.ProcessName; }
            }
            catch (Exception) { }
            return cache[pid] = name;
        }
    }
}
