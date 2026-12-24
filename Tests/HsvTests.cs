using Xunit;

namespace Novasnap.Tests;

public sealed class HsvTests
{
    [Theory]
    [InlineData(255, 0, 0, 0, 1, 1)]
    [InlineData(0, 255, 0, 120, 1, 1)]
    [InlineData(0, 0, 255, 240, 1, 1)]
    [InlineData(255, 255, 0, 60, 1, 1)]
    [InlineData(255, 0, 255, 300, 1, 1)]
    [InlineData(255, 255, 255, 0, 0, 1)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    public void KnownColors(byte r, byte g, byte b, double h, double s, double v)
    {
        var hsv = Hsv.FromRgb(r, g, b);
        Assert.Equal(h, hsv.H, 6);
        Assert.Equal(s, hsv.S, 6);
        Assert.Equal(v, hsv.V, 6);
        Assert.Equal((r, g, b), Hsv.ToRgb(h, s, v));
    }

    /// <summary>画像の色は HSV にして戻しても変わらない</summary>
    [Fact]
    public void RoundTrip()
    {
        for (int r = 0; r < 256; r += 5)
            for (int g = 0; g < 256; g += 5)
                for (int b = 0; b < 256; b += 5)
                {
                    var (h, s, v) = Hsv.FromRgb((byte)r, (byte)g, (byte)b);
                    Assert.InRange(h, 0, 360);
                    Assert.InRange(s, 0, 1);
                    Assert.InRange(v, 0, 1);
                    Assert.Equal(((byte)r, (byte)g, (byte)b), Hsv.ToRgb(h, s, v));
                }
    }

    [Fact]
    public void OutOfRangeIsWrappedOrClamped()
    {
        Assert.Equal(Hsv.ToRgb(0, 1, 1), Hsv.ToRgb(360, 1, 1));
        Assert.Equal(Hsv.ToRgb(240, 1, 1), Hsv.ToRgb(-120, 1, 1));
        Assert.Equal(Hsv.ToRgb(10, 1, 1), Hsv.ToRgb(10, 5, 5));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Hsv.ToRgb(10, -1, -1));
    }
}
