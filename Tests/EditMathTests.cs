using Xunit;

namespace Novasnap.Tests;

public sealed class EditMathTests
{
    /// <summary>1 画素 4 バイトの画像。各画素の 4 つの値は同じ</summary>
    private static byte[] Image(int width, int height, Func<int, int, byte> value)
    {
        var px = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int c = 0; c < 4; c++) px[(y * width + x) * 4 + c] = value(x, y);
        return px;
    }

    [Fact]
    public void PixelateAveragesEachBlockIncludingTheSmallOneAtTheEdge()
    {
        var px = Image(3, 2, (x, _) => (byte)(x * 100));
        PixelEffects.Pixelate(px, 3, 2, 2);
        Assert.Equal(Image(3, 2, (x, _) => (byte)(x < 2 ? 50 : 200)), px);
    }

    [Fact]
    public void BlurKeepsAFlatColorAndSpreadsAnEdge()
    {
        var flat = Image(9, 7, (_, _) => 123);
        PixelEffects.Blur(flat, 9, 7, 3);
        Assert.Equal(Image(9, 7, (_, _) => 123), flat);

        // 白黒の境目は、間の明るさになる
        var edge = Image(20, 3, (x, _) => (byte)(x < 10 ? 0 : 255));
        PixelEffects.Blur(edge, 20, 3, 3);
        Assert.InRange(edge[9 * 4], 60, 195);
        Assert.InRange(edge[10 * 4], 60, 195);
        Assert.Equal(0, edge[0]);
        Assert.Equal(255, edge[19 * 4]);
    }

    [Fact]
    public void BlurOfASinglePixelRowDoesNothingWrong()
    {
        var one = Image(1, 1, (_, _) => 7);
        PixelEffects.Blur(one, 1, 1, 30);
        Assert.Equal(7, one[0]);
    }

    [Theory]
    [InlineData(4, 50, 60, 10, 20, 50, 60)]   // 右下
    [InlineData(0, 0, 0, 0, 0, 30, 40)]       // 左上
    [InlineData(1, 99, 5, 10, 5, 30, 40)]     // 上は縦だけ
    [InlineData(3, 45, 99, 10, 20, 45, 40)]   // 右は横だけ
    [InlineData(3, 4, 0, 4, 20, 10, 40)]      // 反対側を越えたら裏返る
    public void ResizeMovesOnlyTheHeldSides(int handle, double x, double y, double l, double t, double r, double b) =>
        Assert.Equal((l, t, r, b), RectEdit.Resize(10, 20, 30, 40, handle, x, y, false));

    [Fact]
    public void KeepRatioFollowsTheLargerMove()
    {
        // 20×10 の右下を引くと、2:1 のまま大きくなる
        Assert.Equal((0d, 0d, 60d, 30d), RectEdit.Resize(0, 0, 20, 10, 4, 60, 12, true));
        // 左上を引くと、右下が動かない
        Assert.Equal((-20d, -10d, 20d, 10d), RectEdit.Resize(0, 0, 20, 10, 0, -20, 5, true));
    }

    [Fact]
    public void HandlesAreOnTheCornersAndTheMiddleOfSides()
    {
        Assert.Equal((10d, 20d), RectEdit.Handle(10, 20, 30, 40, 0));
        Assert.Equal((20d, 20d), RectEdit.Handle(10, 20, 30, 40, 1));
        Assert.Equal((30d, 40d), RectEdit.Handle(10, 20, 30, 40, 4));
        Assert.Equal((10d, 30d), RectEdit.Handle(10, 20, 30, 40, 7));
    }
}
