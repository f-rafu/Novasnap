using Xunit;

namespace Novasnap.Tests;

public sealed class DropZonesTests
{
    [Theory]
    [InlineData(10, 90, "lr", "edit", 50, false)]
    [InlineData(90, 10, "lr", "edit", 50, true)]
    [InlineData(10, 90, "lr", "pin", 50, true)]
    [InlineData(90, 10, "tb", "edit", 50, false)]
    [InlineData(10, 90, "tb", "edit", 50, true)]
    [InlineData(25, 0, "lr", "edit", 20, true)]
    [InlineData(75, 0, "lr", "edit", 80, false)]
    public void SideDependsOnPosition(double x, double y, string split, string first, int ratio, bool pin) =>
        Assert.Equal(pin, DropZones.IsPin(x, y, 100, 100, split, first, ratio));
}
