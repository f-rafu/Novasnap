using System.Collections.Concurrent;
using Xunit;

namespace Novasnap.Tests;

public sealed class EditPipeTests
{
    // 起動中のアプリと混ざらない名前
    private static string NewName() => "Novasnap_Test_" + Guid.NewGuid().ToString("N");

    [Fact]
    public void SendsPaths()
    {
        var name = NewName();
        using var got = new BlockingCollection<string>();
        using var server = EditPipe.Listen(name, got.Add);
        var first = Path.Combine(Path.GetTempPath(), "画像 1（編集）.png");
        var second = Path.Combine(Path.GetTempPath(), "b.jpg");

        Assert.True(EditPipe.Send(name, first));
        Assert.True(got.TryTake(out var path, 5000));
        Assert.Equal(first, path);
        // 2 回目も受ける
        Assert.True(EditPipe.Send(name, second));
        Assert.True(got.TryTake(out path, 5000));
        Assert.Equal(second, path);
    }

    [Fact]
    public void SendsManyAtOnce()
    {
        // 何枚も選んで右クリックすると、同時に来る
        var name = NewName();
        using var got = new BlockingCollection<string>();
        using var server = EditPipe.Listen(name, got.Add);
        var paths = Enumerable.Range(0, 8).Select(i => Path.Combine(Path.GetTempPath(), i + ".png")).ToList();

        Assert.All(paths.AsParallel().WithDegreeOfParallelism(8).Select(p => EditPipe.Send(name, p, 10000)).ToList(), Assert.True);
        var received = new List<string>();
        while (received.Count < paths.Count && got.TryTake(out var path, 5000)) received.Add(path);
        Assert.Equal(paths.Order(), received.Order());
    }

    [Fact]
    public void NoServerIsFalse() => Assert.False(EditPipe.Send(NewName(), @"C:\a.png", 100));
}
