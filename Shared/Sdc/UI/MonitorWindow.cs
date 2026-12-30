using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ScreenDataCalc.Core;

namespace ScreenDataCalc.UI
{
    /// <summary>1台のモニター全体をぴったり覆う枠なしウィンドウ</summary>
    public class MonitorWindow : Window
    {
        public MonitorInfo Monitor { get; private set; }
        protected readonly bool ClickThrough;
        protected IntPtr Hwnd;

        public MonitorWindow(MonitorInfo monitor, bool clickThrough)
        {
            Monitor = monitor;
            ClickThrough = clickThrough;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = !clickThrough;
            // 仮の位置（SourceInitialized で物理座標に合わせ直す）
            Left = monitor.Bounds.X;
            Top = monitor.Bounds.Y;
            Width = 100;
            Height = 100;
            SourceInitialized += (_, _) =>
            {
                Hwnd = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_TOOLWINDOW;
                if (clickThrough) ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE;
                Native.SetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
                // オーバーレイは色・文字の読み取りに写り込まないようにする
                if (clickThrough) Native.SetWindowDisplayAffinity(Hwnd, Native.WDA_EXCLUDEFROMCAPTURE);
                ApplyBounds();
            };
            Loaded += (_, _) => ApplyBounds();
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(ApplyBounds));
        }

        public void ApplyBounds()
        {
            if (Hwnd == IntPtr.Zero) return;
            var b = Monitor.Bounds;
            Native.SetWindowPos(Hwnd, Native.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, Native.SWP_NOACTIVATE);
        }

        public void SetMonitor(MonitorInfo m)
        {
            Monitor = m;
            ApplyBounds();
        }

        /// <summary>物理座標 → このウィンドウ内の座標 (DIP)</summary>
        public Point ToLocal(double px, double py)
        {
            var b = Monitor.Bounds;
            double w = ActualWidth > 0 ? ActualWidth : b.Width;
            double h = ActualHeight > 0 ? ActualHeight : b.Height;
            return new Point((px - b.X) * w / b.Width, (py - b.Y) * h / b.Height);
        }

        /// <summary>1物理ピクセルあたりの DIP</summary>
        public double Scale => ActualWidth > 0 ? ActualWidth / Monitor.Bounds.Width : 1;
    }
}
