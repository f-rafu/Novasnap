using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenDataCalc.Core
{
    /// <summary>
    /// クリップボードの文字の読み書き（Win32 を直接使う）。
    /// WPF の Clipboard は中身を「後で渡す」形で置き、画面のスレッドで待つ。コピーを見張るソフト（PowerToys・Parsec など）が
    /// すぐ読みに来ると互いに待ち合って 10 秒ほど固まるので使わない。ここでは別のスレッドで、中身そのものを置く。
    /// </summary>
    public static class ClipboardIo
    {
        private const uint CF_DIB = 8, CF_UNICODETEXT = 13, GMEM_MOVEABLE = 2;
        private static readonly IntPtr HWND_MESSAGE = new(-3);

        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern bool EmptyClipboard();
        [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr mem);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, nuint bytes);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr mem);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr mem);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr mem);
        [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr mem);

        private static readonly SemaphoreSlim _gate = new(1, 1);

        /// <summary>文字を置く（rtf があれば書式付きも）。他のソフトが開いたままで、時間内に置けなければ false</summary>
        public static Task<bool> SetAsync(string text, byte[]? rtf = null, int timeoutMs = 1500) =>
            RunAsync(until => Write(until, () =>
            {
                if (!Put(CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0"))) return false;
                if (rtf != null) Put(RegisterClipboardFormat("Rich Text Format"), rtf);
                return true;
            }), false, timeoutMs);

        /// <summary>画像を置く。dib は BITMAPINFOHEADER から、png は透明も保つ形（使えるアプリ向け）</summary>
        public static Task<bool> SetImageAsync(byte[] dib, byte[] png, int timeoutMs = 3000) =>
            RunAsync(until => Write(until, () =>
            {
                if (!Put(CF_DIB, dib)) return false;
                Put(RegisterClipboardFormat("PNG"), png);
                return true;
            }), false, timeoutMs);

        /// <summary>文字を読む。文字が無い・時間内に読めないなら null</summary>
        public static Task<string?> GetAsync(int timeoutMs = 1500) => RunAsync(Read, null, timeoutMs);

        /// <summary>1 つずつ別のスレッドで動かす。相手のソフトが固まっていても、呼んだ側は時間で戻る</summary>
        private static async Task<T> RunAsync<T>(Func<long, T> work, T failed, int timeoutMs)
        {
            long until = Environment.TickCount64 + timeoutMs;
            var task = Task.Run(async () =>
            {
                if (!await _gate.WaitAsync(timeoutMs).ConfigureAwait(false)) return failed;
                try { return work(until); }
                finally { _gate.Release(); }
            });
            return await Task.WhenAny(task, Task.Delay(timeoutMs + 200)) == task ? await task : failed;
        }

        private static bool Open(IntPtr owner, long until)
        {
            while (Environment.TickCount64 < until)
            {
                if (OpenClipboard(owner)) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        private static bool Write(long until, Func<bool> put)
        {
            // 置くには持ち主の窓が要る。中身は渡し終えているので、置いたら窓は消してよい
            var owner = CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (owner == IntPtr.Zero) return false;
            try
            {
                if (!Open(owner, until)) return false;
                try
                {
                    return EmptyClipboard() && put();
                }
                finally { CloseClipboard(); }
            }
            finally { DestroyWindow(owner); }
        }

        private static bool Put(uint format, byte[] data)
        {
            var mem = GlobalAlloc(GMEM_MOVEABLE, (nuint)Math.Max(1, data.Length));
            if (mem == IntPtr.Zero) return false;
            var p = GlobalLock(mem);
            if (p != IntPtr.Zero)
            {
                Marshal.Copy(data, 0, p, data.Length);
                GlobalUnlock(mem);
                if (SetClipboardData(format, mem) != IntPtr.Zero) return true;   // 置けたら Windows の物になる
            }
            GlobalFree(mem);
            return false;
        }

        private static string? Read(long until)
        {
            if (!IsClipboardFormatAvailable(CF_UNICODETEXT) || !Open(IntPtr.Zero, until)) return null;
            try
            {
                var mem = GetClipboardData(CF_UNICODETEXT);
                var p = mem == IntPtr.Zero ? IntPtr.Zero : GlobalLock(mem);
                if (p == IntPtr.Zero) return null;
                try
                {
                    var s = Marshal.PtrToStringUni(p, checked((int)(GlobalSize(mem) / 2)));
                    int end = s.IndexOf('\0');
                    return end < 0 ? s : s[..end];
                }
                finally { GlobalUnlock(mem); }
            }
            finally { CloseClipboard(); }
        }
    }
}
