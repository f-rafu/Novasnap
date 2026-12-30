using Xunit;

namespace Novasnap.Tests;

public sealed class ImageTurnTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(360, 0)]
    [InlineData(270, -90)]
    [InlineData(-180, 180)]
    [InlineData(185, -175)]
    public void AngleStaysInRange(double angle, double expected) => Assert.Equal(expected, ImageTurn.Normalize(angle));

    [Fact]
    public void FlippingTwiceReturns()
    {
        var turn = new ImageTurn(30, false);
        Assert.Equal(turn, turn.FlipHorizontal().FlipHorizontal());
        Assert.Equal(turn, turn.FlipVertical().FlipVertical());
    }

    [Fact]
    public void BothFlipsAreHalfTurn() =>
        Assert.Equal(new ImageTurn(0, false).Rotate(180), new ImageTurn(0, false).FlipHorizontal().FlipVertical());

    [Fact]
    public void FlipMirrorsWhatIsShown()
    {
        // 右に 30° 傾けた絵を左右に返すと、左に 30° 傾く
        Assert.Equal(new ImageTurn(-30, true), new ImageTurn(30, false).FlipHorizontal());
        Assert.Equal(new ImageTurn(150, true), new ImageTurn(30, false).FlipVertical());
    }

    [Theory]
    [InlineData(0, 200, 100)]
    [InlineData(90, 100, 200)]
    [InlineData(-90, 100, 200)]
    [InlineData(180, 200, 100)]
    [InlineData(45, 213, 213)]
    public void SizeHoldsTurnedImage(double angle, int width, int height) =>
        Assert.Equal((width, height), new ImageTurn(angle, false).Size(200, 100));
}
