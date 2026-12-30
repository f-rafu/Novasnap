using System.Collections.Generic;

namespace Novasnap
{
    /// <summary>修飾キー（Alt=1 / Ctrl=2 / Shift=4 / Win=8）と仮想キー</summary>
    public readonly record struct Chord(uint Mods, uint Vk);

    /// <summary>Hold なら長押しを見分ける（動作は離した時に始める）</summary>
    public sealed record HotkeyBinding(Chord Chord, string Action, bool Swallow, bool Hold = false);

    /// <summary>
    /// Action があれば動作を始める。Swallow ならキーをほかのアプリに渡さない。
    /// Waiting は長押しかどうかを待っている押し下げ（時間が来たら <see cref="HotkeyMatcher.Expire"/>）
    /// </summary>
    public readonly record struct KeyVerdict(string? Action, bool Swallow, bool Waiting = false);

    /// <summary>
    /// キーの押し下げ・離しから、始める動作と「渡さない」を決める。
    /// 渡さなかった押し下げは、離しも渡さない
    /// </summary>
    public sealed class HotkeyMatcher
    {
        public const uint VkPrintScreen = 0x2C;
        /// <summary>これより間が空いた押し下げは、繰り返しではなく押し直し（離しを取りこぼした時用）</summary>
        public const long RepeatMs = 1200;

        private IReadOnlyList<HotkeyBinding> _bindings = new List<HotkeyBinding>();
        private readonly Dictionary<uint, long> _down = new();
        private readonly HashSet<uint> _swallowed = new();
        /// <summary>長押しかどうかを待っているキー → 短く押した時の動作</summary>
        private readonly Dictionary<uint, string> _waiting = new();

        public void Set(IReadOnlyList<HotkeyBinding> bindings) => _bindings = bindings;

        public KeyVerdict Down(uint vk, uint mods, long now)
        {
            bool repeat = _down.TryGetValue(vk, out var last) && now - last < RepeatMs;
            _down[vk] = now;
            if (repeat) return new(null, _swallowed.Contains(vk));
            _waiting.Remove(vk);
            var v = Match(vk, mods, out var hold);
            if (v.Swallow) _swallowed.Add(vk); else _swallowed.Remove(vk);
            if (!hold) return v;
            _waiting[vk] = v.Action!;
            return new(null, v.Swallow, Waiting: true);
        }

        public KeyVerdict Up(uint vk, uint mods)
        {
            bool seen = _down.Remove(vk);
            bool swallowed = _swallowed.Remove(vk);
            if (_waiting.Remove(vk, out var action)) return new(action, swallowed);
            if (seen) return new(null, swallowed);
            // PrtSc は、前にある窓によっては離しだけが来る
            return vk == VkPrintScreen ? Match(vk, mods, out _) : new(null, false);
        }

        /// <summary>長押しの時間が来た。まだ押したままなら true（短く押した時の動作はもう始めない）</summary>
        public bool Expire(uint vk) => _waiting.Remove(vk);

        private KeyVerdict Match(uint vk, uint mods, out bool hold)
        {
            foreach (var b in _bindings)
                if (b.Chord.Vk == vk && b.Chord.Mods == mods)
                {
                    hold = b.Hold;
                    return new(b.Action, b.Swallow);
                }
            hold = false;
            return new(null, false);
        }
    }
}
