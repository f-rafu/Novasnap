using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using ScreenDataCalc.Core;
using D = System.Drawing;

namespace Novasnap.Sys
{
    /// <summary>
    /// Windows の通知（バナー）は普通の最前面の窓より上の層に出て、撮影画面に重なる。
    /// 撮影している間だけ通知の窓を画面の下へ逃がし、終わったら戻す。通知そのものは通知センターに残る
    /// </summary>
    public sealed class NotificationGuard : IDisposable
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);

        private const string HostProcess = "ShellExperienceHost";
        private const uint MoveOnly = Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE;

        private readonly DispatcherTimer _timer = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) };
        /// <summary>逃がした窓の、元の位置と逃がした先</summary>
        private readonly Dictionary<IntPtr, (D.Point From, D.Point To)> _moved = new();
        /// <summary>プロセスが通知を出すものか（名前を毎回は調べない）</summary>
        private readonly Dictionary<uint, bool> _hosts = new();

        public NotificationGuard()
        {
            _timer.Tick += (_, _) => Sweep();
            Sweep();
            _timer.Start();
        }

        /// <summary>画面に出ている通知の窓を逃がす（後から届いた通知も、出た所で逃がす）</summary>
        private void Sweep()
        {
            var screen = Monitors.VirtualScreen;
            var h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
            {
                if (!Native.IsWindowVisible(h) || !IsHost(h)) continue;
                // 通知が出ていない時の窓は、隠されている（cloaked）
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
                if (!Native.GetWindowRect(h, out var r) || r.Width <= 0 || r.Height <= 0) continue;
                if (!screen.IntersectsWith(new D.Rectangle(r.Left, r.Top, r.Width, r.Height))) continue;
                // 横へ動かすと別の拡大率の画面に移ったことになるので、真下へ
                var to = new D.Point(r.Left, screen.Bottom + 100);
                if (Native.SetWindowPos(h, IntPtr.Zero, to.X, to.Y, 0, 0, MoveOnly))
                    _moved[h] = (new D.Point(r.Left, r.Top), to);
            }
        }

        private bool IsHost(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (_hosts.TryGetValue(pid, out var host)) return host;
            try
            {
                using var p = Process.GetProcessById((int)pid);
                host = p.ProcessName == HostProcess;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { host = false; }
            return _hosts[pid] = host;
        }

        public void Dispose()
        {
            _timer.Stop();
            foreach (var (h, (from, to)) in _moved)
                // Windows が置き直した窓には触らない
                if (Native.GetWindowRect(h, out var r) && r.Left == to.X && r.Top == to.Y)
                    Native.SetWindowPos(h, IntPtr.Zero, from.X, from.Y, 0, 0, MoveOnly);
            _moved.Clear();
        }
    }
}
