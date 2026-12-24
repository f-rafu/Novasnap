using System.Collections.Generic;

namespace Novasnap
{
    /// <summary>修飾キー（Alt=1 / Ctrl=2 / Shift=4 / Win=8）と仮想キー</summary>
    public readonly record struct Chord(uint Mods, uint Vk);

    public sealed record HotkeyBinding(Chord Chord, string Action, bool Swallow);

    /// <summary>Action があれば動作を始める。Swallow ならキーをほかのアプリに渡さない</summary>
    public readonly record struct KeyVerdict(string? Action, bool Swallow);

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
        private bool _blockPrintScreen;
        private readonly Dictionary<uint, long> _down = new();
        private readonly HashSet<uint> _swallowed = new();

        public void Set(IReadOnlyList<HotkeyBinding> bindings, bool blockPrintScreen)
        {
            _bindings = bindings;
            _blockPrintScreen = blockPrintScreen;
        }

        public KeyVerdict Down(uint vk, uint mods, long now)
        {
            bool repeat = _down.TryGetValue(vk, out var last) && now - last < RepeatMs;
            _down[vk] = now;
            if (repeat) return new(null, _swallowed.Contains(vk));
            var v = Match(vk, mods);
            if (v.Swallow) _swallowed.Add(vk); else _swallowed.Remove(vk);
            return v;
        }

        public KeyVerdict Up(uint vk, uint mods)
        {
            bool seen = _down.Remove(vk);
            bool swallowed = _swallowed.Remove(vk);
            if (seen) return new(null, swallowed);
            // PrtSc は、前にある窓によっては離しだけが来る
            return vk == VkPrintScreen ? Match(vk, mods) : new(null, false);
        }

        private KeyVerdict Match(uint vk, uint mods)
        {
            string? action = null;
            bool swallow = _blockPrintScreen && vk == VkPrintScreen;
            foreach (var b in _bindings)
            {
                if (b.Chord.Vk != vk || b.Chord.Mods != mods) continue;
                action = b.Action;
                swallow |= b.Swallow;
                break;
            }
            return new(action, swallow);
        }
    }
}
