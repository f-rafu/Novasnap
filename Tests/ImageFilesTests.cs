using Xunit;

namespace Novasnap.Tests;

public sealed class ImageFilesTests
{
    [Fact]
    public void PicksImagesInOrder() =>
        Assert.Equal(new[] { @"C:\a\b.PNG", @"C:\a\c.jpeg", @"C:\a\d.gif" },
            ImageFiles.Pick(new[] { @"C:\a\b.PNG", @"C:\a\note.txt", @"C:\a\c.jpeg", @"C:\a\folder", @"C:\a\d.gif" }));

    [Fact]
    public void NothingToPick()
    {
        Assert.Empty(ImageFiles.Pick(null));
        Assert.Empty(ImageFiles.Pick(new[] { @"C:\a\movie.mp4", "png" }));
    }
}
