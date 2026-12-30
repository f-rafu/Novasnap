using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using WF = System.Windows.Forms;

namespace ScreenDataCalc.Core
{
    /// <summary>モニター情報。番号は 1 = メイン、以降は左から順。</summary>
    public sealed class MonitorInfo
    {
        public int Number { get; init; }
        public Rectangle Bounds { get; init; }
        public bool Primary { get; init; }
        public string DeviceName { get; init; } = "";
        public override string ToString() => $"画面{Number}{(Primary ? "(メイン)" : "")} {Bounds.Width}×{Bounds.Height}";
    }

    public static class Monitors
    {
        public static List<MonitorInfo> All()
        {
            var screens = WF.Screen.AllScreens;
            var ordered = screens.OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
            var list = new List<MonitorInfo>();
            for (int i = 0; i < ordered.Count; i++)
                list.Add(new MonitorInfo { Number = i + 1, Bounds = ordered[i].Bounds, Primary = ordered[i].Primary, DeviceName = ordered[i].DeviceName });
            return list;
        }

        /// <summary>番号から取得。0 = カーソルのある画面。範囲外はメイン。</summary>
        public static MonitorInfo Get(int number)
        {
            var all = All();
            if (number <= 0)
            {
                Native.GetCursorPos(out var p);
                return FromPoint(p.X, p.Y, all);
            }
            if (number > all.Count) return all[0];
            return all[number - 1];
        }

        public static MonitorInfo FromPoint(int x, int y, List<MonitorInfo>? all = null)
        {
            all ??= All();
            foreach (var m in all)
                if (m.Bounds.Contains(x, y)) return m;
            // 最も近い画面
            return all.OrderBy(m => Dist(m.Bounds, x, y)).First();
        }

        private static double Dist(Rectangle r, int x, int y)
        {
            double dx = Math.Max(Math.Max(r.Left - x, 0), x - (r.Right - 1));
            double dy = Math.Max(Math.Max(r.Top - y, 0), y - (r.Bottom - 1));
            return dx * dx + dy * dy;
        }

        public static Rectangle VirtualScreen => new Rectangle(
            Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN),
            Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN),
            Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN),
            Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));

        /// <summary>比率(%) → 画面座標</summary>
        public static PointF RatioToPoint(MonitorInfo m, double xPercent, double yPercent)
        {
            var b = m.Bounds;
            return new PointF((float)(b.X + (b.Width - 1) * xPercent / 100.0), (float)(b.Y + (b.Height - 1) * yPercent / 100.0));
        }

        public static (double x, double y) PointToRatio(MonitorInfo m, double x, double y)
        {
            var b = m.Bounds;
            return ((x - b.X) * 100.0 / Math.Max(1, b.Width - 1), (y - b.Y) * 100.0 / Math.Max(1, b.Height - 1));
        }

        public static PointF Center(MonitorInfo m)
        {
            var b = m.Bounds;
            return new PointF(b.X + b.Width / 2f, b.Y + b.Height / 2f);
        }
    }
}
