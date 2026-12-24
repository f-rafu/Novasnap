using Xunit;

namespace Novasnap.Tests;

public sealed class HotkeyMatcherTests
{
    private const uint Alt = 1, Ctrl = 2, Shift = 4;
    private const uint PrtSc = HotkeyMatcher.VkPrintScreen;
    private const uint A = 0x41, B = 0x42;

    private static readonly KeyVerdict Pass = new(null, false);
    private static readonly KeyVerdict Hide = new(null, true);

    private static HotkeyMatcher Matcher(bool block = false)
    {
        var m = new HotkeyMatcher();
        m.Set(new HotkeyBinding[]
        {
            new(new Chord(0, PrtSc), "capture", true),
            new(new Chord(Shift, PrtSc), "full", false),
            new(new Chord(Ctrl, A), "pin", false),
        }, block);
        return m;
    }

    [Fact]
    public void MatchGivesActionAndSwallow()
    {
        var m = Matcher();
        Assert.Equal(new KeyVerdict("capture", true), m.Down(PrtSc, 0, 0));
        Assert.Equal(Hide, m.Up(PrtSc, 0));
        Assert.Equal(new KeyVerdict("full", false), m.Down(PrtSc, Shift, 10));
        Assert.Equal(Pass, m.Up(PrtSc, Shift));
        Assert.Equal(new KeyVerdict("pin", false), m.Down(A, Ctrl, 20));
        Assert.Equal(Pass, m.Up(A, Ctrl));
    }

    [Theory]
    [InlineData(A, 0u)]
    [InlineData(A, Ctrl | Shift)]
    [InlineData(PrtSc, Alt)]
    [InlineData(B, Ctrl)]
    public void OtherModifiersOrKeysPass(uint vk, uint mods)
    {
        var m = Matcher();
        Assert.Equal(Pass, m.Down(vk, mods, 0));
        Assert.Equal(Pass, m.Up(vk, mods));
    }

    [Fact]
    public void RepeatActsOnlyOnce()
    {
        var m = Matcher();
        Assert.Equal("capture", m.Down(PrtSc, 0, 0).Action);
        // 押し続けは、合計が RepeatMs を超えても繰り返しのまま
        for (long now = 500; now <= 5000; now += 500)
            Assert.Equal(Hide, m.Down(PrtSc, 0, now));
        Assert.Equal(Hide, m.Up(PrtSc, 0));
        Assert.Equal("capture", m.Down(PrtSc, 0, 5010).Action);
    }

    [Fact]
    public void ReleaseFollowsThePress()
    {
        var m = Matcher();
        // 渡した押し下げは、後で修飾キーが合っても離しを渡す
        Assert.Equal(Pass, m.Down(A, 0, 0));
        Assert.Equal(Pass, m.Down(A, Ctrl, 30));
        Assert.Equal(Pass, m.Up(A, Ctrl));
        // 渡さなかった押し下げは、先に修飾キーを離しても離しを渡さない
        Assert.True(m.Down(PrtSc, 0, 100).Swallow);
        Assert.Equal(Hide, m.Up(PrtSc, Shift));
    }

    [Fact]
    public void PrintScreenReleaseAloneActs()
    {
        var m = Matcher();
        Assert.Equal(new KeyVerdict("capture", true), m.Up(PrtSc, 0));
        Assert.Equal(new KeyVerdict("full", false), m.Up(PrtSc, Shift));
        // ほかのキーは離しだけでは動かない
        Assert.Equal(Pass, m.Up(A, Ctrl));
    }

    [Fact]
    public void BlockPrintScreen()
    {
        var m = Matcher(block: true);
        // 割り当ての無い組み合わせも渡さない
        Assert.Equal(Hide, m.Down(PrtSc, Alt, 0));
        Assert.Equal(Hide, m.Down(PrtSc, Alt, 30));
        Assert.Equal(Hide, m.Up(PrtSc, Alt));
        Assert.Equal(Hide, m.Up(PrtSc, Ctrl));
        // Swallow でない割り当ても渡さない
        Assert.Equal(new KeyVerdict("full", true), m.Down(PrtSc, Shift, 100));
        Assert.Equal(Hide, m.Up(PrtSc, Shift));
        // ほかのキーは関係ない
        Assert.Equal(Pass, m.Down(B, 0, 200));
        Assert.Equal(Pass, m.Up(B, 0));
    }

    [Fact]
    public void WorksAgainAfterAMissedRelease()
    {
        var m = Matcher();
        Assert.Equal("capture", m.Down(PrtSc, 0, 0).Action);
        Assert.Null(m.Down(PrtSc, 0, HotkeyMatcher.RepeatMs - 1).Action);
        Assert.Equal("capture", m.Down(PrtSc, 0, HotkeyMatcher.RepeatMs * 2).Action);
    }

    [Fact]
    public void MissedReleaseDoesNotKeepSwallowing()
    {
        var m = Matcher();
        Assert.True(m.Down(PrtSc, 0, 0).Swallow);
        Assert.Equal(Pass, m.Down(PrtSc, Alt, 10_000));
        Assert.Equal(Pass, m.Up(PrtSc, Alt));
    }
}
