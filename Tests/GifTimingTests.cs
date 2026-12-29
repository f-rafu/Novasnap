using System;
using System.Linq;
using Xunit;

namespace Novasnap.Tests;

public sealed class GifTimingTests
{
    private static byte[] Raw(params int[] hundredths) => hundredths.SelectMany(BitConverter.GetBytes).ToArray();

    [Fact]
    public void HundredthsBecomeMilliseconds() => Assert.Equal(new[] { 20, 500 }, GifTiming.Delays(Raw(2, 50), 2));

    [Fact]
    public void TooShortOrMissingBecomes100() => Assert.Equal(new[] { 100, 100, 100 }, GifTiming.Delays(Raw(0, 1), 3));

    [Fact]
    public void NoRecordBecomes100() => Assert.Equal(new[] { 100, 100 }, GifTiming.Delays(null, 2));
}
