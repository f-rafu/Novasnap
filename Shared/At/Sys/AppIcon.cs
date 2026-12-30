using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AnyTranslate.Sys
{
    /// <summary>
    /// アプリのアイコン（Assets/app.ico）。ドット絵なので、Windows に縮めさせるとぼける。
    /// 出る場所の大きさに合う絵を選んで渡す
    /// </summary>
    public static class AppIcon
    {
        private const int WM_SETICON = 0x80, ICON_SMALL = 0, ICON_BIG = 1;
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        // 窓に渡した絵は、使われている間は消さない
        private static Icon? _small, _big;

        /// <summary>いちばん近い大きさの絵（px）</summary>
        public static Icon Load(int size)
        {
            using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream;
            return new Icon(s, size, size);
        }

        /// <summary>タイトルバー（16）とタスクバー（24）用の絵を窓に渡す。そのままだとタスクバーは 32 を縮めて使う</summary>
        public static void Apply(Window w)
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            double scale = VisualTreeHelper.GetDpi(w).DpiScaleX;
            try
            {
                var (small, big) = (Load((int)Math.Round(16 * scale)), Load((int)Math.Round(24 * scale)));
                SendMessage(h, WM_SETICON, ICON_SMALL, small.Handle);
                SendMessage(h, WM_SETICON, ICON_BIG, big.Handle);
                _small?.Dispose();
                _big?.Dispose();
                (_small, _big) = (small, big);
            }
            catch (Exception) { }
        }
    }
}
