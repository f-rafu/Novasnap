using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Novasnap.Model;
using ScreenDataCalc.Core;
using static ScreenDataCalc.Core.Native;

namespace Novasnap.Sys
{
    /// <summary>
    /// ショートカットキー。キーボードの低レベルフックで受けるので、「渡さない」にしたキーは
    /// ほかのアプリ（ゲーム・Windows の切り取りツール）に届かない。判定は <see cref="HotkeyMatcher"/>
    /// </summary>
    public static class HotkeyHook
    {
        /// <summary>ショートカットが押された（動作の名前。フックのスレッドから呼ばれる。すぐ戻ること）</summary>
        public static event Action<string>? Fired;
        /// <summary>長押しを見分けるキーを押した瞬間（この時点の画面を止めておく）。別のスレッドから呼ばれる</summary>
        public static event Action? Pressed;

        private static readonly HotkeyMatcher Matcher = new();
        private static readonly object Gate = new();
        private static Thread? _thread;
        private static uint _threadId;
        private static IntPtr _hook;
        private static LowLevelProc? _proc;
        private static Action<string?>? _record;
        private static Timer? _holdTimer;
        private static uint _holdVk;
        private static int _holdMs = 500;
        private static readonly HashSet<uint> _recordSwallowed = new();

        public static bool Running => _hook != IntPtr.Zero;

        public static void Apply(AppSettings s)
        {
            var list = new List<HotkeyBinding>();
            foreach (var action in HotkeyActions.All)
            {
                var h = s.Of(action);
                if (KeySpec.TryParse(h.Keys, out var mods, out var vk))
                    list.Add(new HotkeyBinding(new Chord(mods, vk), action, h.Swallow, s.QuickPanel && action == HotkeyActions.Capture));
            }
            // 同じキーなら、撮影のキーが先に当たる
            foreach (var c in s.Commands)
                if (KeySpec.TryParse(c.Hotkey.Keys, out var mods, out var vk))
                    list.Add(new HotkeyBinding(new Chord(mods, vk), ToastActions.Command(c.Id), c.Hotkey.Swallow));
            lock (Gate)
            {
                _holdMs = s.QuickHoldMs;
                Matcher.Set(list);
            }
        }

        /// <summary>次に押したキーを 1 回だけ受け取る（設定のキー欄用。Esc なら null）。そのキーはどこにも渡さない</summary>
        public static void Record(Action<string?> done)
        {
            lock (Gate) _record = done;
        }

        public static void CancelRecord()
        {
            lock (Gate) _record = null;
        }

        public static void Start()
        {
            if (_thread != null) return;
            var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                _proc = Proc;
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                ready.Set();
                while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
                if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            })
            { IsBackground = true, Name = "HotkeyHook", Priority = ThreadPriority.Highest };
            _thread.Start();
            ready.Wait(2000);
        }

        public static void Stop()
        {
            if (_thread == null) return;
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            _thread.Join(500);
            _thread = null;
        }

        private static IntPtr Proc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    if ((down || up) && Handle(Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam).vkCode, down))
                        return 1;   // ここで止める（ほかのアプリに届かない）
                }
                catch (Exception e) { App.Log(e); }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        /// <summary>true ならこのキーを渡さない</summary>
        private static bool Handle(uint vk, bool down)
        {
            if (KeySpec.IsModifier((int)vk)) return false;
            uint mods = Mods();
            Action<string?>? record = null;
            KeyVerdict v = default;
            lock (Gate)
            {
                if (_record != null && (down || vk == HotkeyMatcher.VkPrintScreen && !_recordSwallowed.Contains(vk)))
                {
                    record = _record;
                    _record = null;
                    if (down) _recordSwallowed.Add(vk);
                }
                else if (!down && _recordSwallowed.Remove(vk)) return true;
                else if (down && _recordSwallowed.Contains(vk)) return true;
                else v = down ? Matcher.Down(vk, mods, Environment.TickCount64) : Matcher.Up(vk, mods);
                if (v.Waiting)
                {
                    _holdVk = vk;
                    (_holdTimer ??= new Timer(_ => Held())).Change(_holdMs, Timeout.Infinite);
                }
                else if (!down && vk == _holdVk) _holdTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            }
            // Win を押しながらのキーを渡さないと、Win を離した時にスタートメニューが開くので、何もしないキーを挟む
            if (down && (record != null || v.Swallow) && (mods & KeySpec.MOD_WIN) != 0) Mask();
            if (record != null)
            {
                record(vk == 0x1B && mods == 0 ? null : KeySpec.Format(mods, vk));
                return true;
            }
            if (v.Waiting) Pressed?.Invoke();
            if (v.Action != null) Fired?.Invoke(v.Action);
            return v.Swallow;
        }

        /// <summary>押したまま時間が過ぎた</summary>
        private static void Held()
        {
            bool held;
            lock (Gate) held = Matcher.Expire(_holdVk);
            if (held) Fired?.Invoke(HotkeyActions.Panel);
        }

        private static uint Mods()
        {
            static bool Down(int k) => (GetAsyncKeyState(k) & 0x8000) != 0;
            uint m = 0;
            if (Down(0x11)) m |= KeySpec.MOD_CONTROL;
            if (Down(0x12)) m |= KeySpec.MOD_ALT;
            if (Down(0x10)) m |= KeySpec.MOD_SHIFT;
            if (Down(0x5B) || Down(0x5C)) m |= KeySpec.MOD_WIN;
            return m;
        }

        private static void Mask()
        {
            var inputs = new INPUT[2];
            for (int i = 0; i < 2; i++)
            {
                inputs[i].type = INPUT_KEYBOARD;
                inputs[i].U.ki = new KEYBDINPUT { wVk = 0xE8, dwFlags = i == 1 ? KEYEVENTF_KEYUP : 0 };
            }
            SendInput(2, inputs, Marshal.SizeOf<INPUT>());
        }
    }
}
