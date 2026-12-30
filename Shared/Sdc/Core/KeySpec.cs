using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace ScreenDataCalc.Core
{
    /// <summary>"Ctrl+Alt+F9" の形のキー指定</summary>
    public static class KeySpec
    {
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8;

        /// <summary>"Ctrl+Shift+A" → 修飾キー（MOD_*）と仮想キー</summary>
        public static bool TryParse(string? spec, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(spec)) return false;
            foreach (var raw in spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                switch (raw.ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= MOD_CONTROL; continue;
                    case "alt": mods |= MOD_ALT; continue;
                    case "shift": mods |= MOD_SHIFT; continue;
                    case "win": mods |= MOD_WIN; continue;
                }
                if (vk != 0) return false;
                try
                {
                    if (new KeyConverter().ConvertFromInvariantString(raw) is Key k && k != Key.None) vk = (uint)KeyInterop.VirtualKeyFromKey(k);
                }
                catch { return false; }
            }
            return vk != 0;
        }

        /// <summary>押したキーから "Ctrl+Alt+F9" の形を作る</summary>
        public static string Format(ModifierKeys m, Key k)
        {
            var parts = new List<string>();
            if (m.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (m.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (m.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (m.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            parts.Add(new KeyConverter().ConvertToInvariantString(k) ?? k.ToString());
            return string.Join("+", parts);
        }

        /// <summary>修飾キー（MOD_*）と仮想キーから "Ctrl+A" の形を作る</summary>
        public static string Format(uint mods, uint vk)
        {
            var m = ModifierKeys.None;
            if ((mods & MOD_CONTROL) != 0) m |= ModifierKeys.Control;
            if ((mods & MOD_ALT) != 0) m |= ModifierKeys.Alt;
            if ((mods & MOD_SHIFT) != 0) m |= ModifierKeys.Shift;
            if ((mods & MOD_WIN) != 0) m |= ModifierKeys.Windows;
            return Format(m, KeyInterop.KeyFromVirtualKey((int)vk));
        }

        /// <summary>修飾キーそのもの（Ctrl / Alt / Shift / Win）</summary>
        public static bool IsModifier(int vk) => vk is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C;

        /// <summary>今そのキー（組み合わせ）が押されているか。修飾キーは指定したものが押されていればよい</summary>
        public static bool IsDown(string? spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return false;
            // 修飾キーだけ（"Ctrl" など）も受け付ける
            switch (spec.Trim().ToLowerInvariant())
            {
                case "ctrl": case "control": return Down(0x11);
                case "alt": return Down(0x12);
                case "shift": return Down(0x10);
                case "win": return Down(0x5B) || Down(0x5C);
            }
            if (!TryParse(spec, out var mods, out var vk)) return false;
            if ((mods & MOD_CONTROL) != 0 && !Down(0x11)) return false;
            if ((mods & MOD_ALT) != 0 && !Down(0x12)) return false;
            if ((mods & MOD_SHIFT) != 0 && !Down(0x10)) return false;
            if ((mods & MOD_WIN) != 0 && !(Down(0x5B) || Down(0x5C))) return false;
            return Down((int)vk);
        }

        private static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
    }
}
