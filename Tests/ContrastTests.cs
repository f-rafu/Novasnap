using Novasnap;
using Xunit;

public class ContrastTests
{
    private static readonly (byte, byte, byte) Yellow = (235, 245, 106), Light = (240, 242, 232), Dark = (30, 30, 34);

    [Fact]
    public void YellowOnLightGetsDarkerUntilReadable()
    {
        var c = Contrast.Readable(Yellow, Light, 4.5);
        Assert.True(Contrast.Ratio(c, Light) >= 4.5);
        Assert.True(c.R < 235 && c.G < 245);
    }

    [Fact]
    public void BlueOnDarkGetsLighterUntilReadable()
    {
        var c = Contrast.Readable((0, 40, 200), Dark, 4.5);
        Assert.True(Contrast.Ratio(c, Dark) >= 4.5);
        Assert.True(c.B >= 200 && c.R > 0);
    }

    [Fact]
    public void ReadableColorIsKept() => Assert.Equal(Yellow, Contrast.Readable(Yellow, Dark, 4.5));
}
