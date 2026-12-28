using Xunit;

namespace Novasnap.Tests;

public sealed class PixelScaleTests
{
    /// <summary>2×1 画素（左 = 1、右 = 2。値は B に入れる）</summary>
    private static readonly byte[] Two = { 1, 0, 0, 255, 2, 0, 0, 255 };

    private static int[] Blue(byte[] bgra) => Enumerable.Range(0, bgra.Length / 4).Select(i => bgra[i * 4 + 3] == 0 ? 0 : (int)bgra[i * 4]).ToArray();

    [Fact]
    public void WholeMultipleKeepsSquarePixels()
    {
        var result = PixelScale.Resize(Two, 2, 1, 6, 2);
        Assert.Equal(new[] { 1, 1, 1, 2, 2, 2, 1, 1, 1, 2, 2, 2 }, Blue(result));
    }

    [Fact]
    public void ShrinkPicksWithoutMixing()
    {
        Assert.Equal(new[] { 2 }, Blue(PixelScale.Resize(Two, 2, 1, 1, 1)));
    }

    /// <summary>隙間は画素の間だけに入り、どの画素も同じ大きさになる</summary>
    [Fact]
    public void GapsBetweenPixels()
    {
        int width = PixelScale.Gapped(2, 8, 1), height = PixelScale.Gapped(1, 3, 1);
        Assert.Equal((7, 3), (width, height));
        var result = PixelScale.Resize(Two, 2, 1, width, height, gap: 1);
        Assert.Equal(new[] { 1, 1, 1, 0, 2, 2, 2 }, Blue(result).Take(7));
        Assert.Equal(Blue(result).Take(7), Blue(result).Skip(14));
    }

    [Fact]
    public void GapColorIsUsed()
    {
        var result = PixelScale.Resize(Two, 2, 1, 3, 1, gap: 1, gapColor: 0xFFFFFFFF);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, result.Skip(4).Take(4));
    }

    [Theory]
    [InlineData(100, 200, 1, 199)]   // 2 倍 → 画素 1 + 隙間 1
    [InlineData(100, 800, 1, 799)]
    [InlineData(100, 50, 2, 298)]    // 画素は 1 より小さくしない
    public void GappedLength(int source, int target, int gap, int expected) => Assert.Equal(expected, PixelScale.Gapped(source, target, gap));
}
