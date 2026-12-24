using Xunit;

namespace Novasnap.Tests;

public sealed class AppPickerTests
{
    private static readonly Box Area = new(0, 0, 240, 240);

    private static WindowSpot Win(int x, int width, string? app) => new(new Box(x, 0, width, 240), app);

    [Fact]
    public void OneWindow()
    {
        Assert.Equal("A", AppPicker.Pick(Area, new[] { Win(0, 240, "A") }));
        // 左側の画面（座標がマイナス）
        Assert.Equal("A", AppPicker.Pick(new Box(-1920, -100, 200, 200), new[] { new WindowSpot(new Box(-1920, -100, 1920, 1080), "A") }));
    }

    [Fact]
    public void FrontWindowWins()
    {
        Assert.Equal("B", AppPicker.Pick(Area, new[] { Win(0, 240, "B"), Win(0, 240, "A") }));
        Assert.Equal("B", AppPicker.Pick(Area, new[] { Win(0, 180, "B"), Win(0, 240, "A") }));
    }

    [Fact]
    public void MostlyDesktopIsMain()
    {
        // 手前の窓が少しだけ
        Assert.Null(AppPicker.Pick(Area, new[] { Win(0, 70, "A"), Win(0, 240, null) }));
        // タスクバーのような App の無い窓が手前を覆う
        Assert.Null(AppPicker.Pick(Area, new[] { Win(0, 170, null), Win(0, 240, "A") }));
        // どの窓にも当たらない所が多い
        Assert.Null(AppPicker.Pick(Area, new[] { Win(0, 70, "A") }));
        Assert.Null(AppPicker.Pick(Area, Array.Empty<WindowSpot>()));
    }

    [Fact]
    public void HalfAndHalfIsMain()
    {
        var front = new[] { Win(0, 120, "A"), Win(120, 120, "B") };
        Assert.Null(AppPicker.Pick(Area, front));
        Assert.Equal("A", AppPicker.Pick(Area, new[] { Win(0, 180, "A"), Win(180, 60, "B") }));
    }

    [Fact]
    public void SameAppInTwoWindowsAddsUp() =>
        Assert.Equal("A", AppPicker.Pick(Area, new[] { Win(0, 120, "A"), Win(120, 120, "A") }));

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-10, 100)]
    public void EmptyAreaIsMain(int width, int height) =>
        Assert.Null(AppPicker.Pick(new Box(10, 10, width, height), new[] { Win(0, 240, "A") }));
}
