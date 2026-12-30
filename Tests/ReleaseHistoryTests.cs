using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Novasnap.Tests;

public class ReleaseHistoryTests
{
    [Fact]
    public void NewestEntryIsTheAppVersion()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "App", "Novasnap.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var version = XDocument.Load(Path.Combine(dir!.FullName, "App", "Novasnap.csproj")).Descendants("Version").Single().Value;
        Assert.Equal(version, ReleaseHistory.Versions[0]);
    }

    [Fact]
    public void VersionsAreNewestFirst()
    {
        var parsed = ReleaseHistory.Versions.Select(Version.Parse).ToArray();
        Assert.Equal(parsed.Distinct().OrderByDescending(v => v), parsed);
    }

    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    [InlineData("zh-CN")]
    [InlineData("zh-TW")]
    [InlineData("ko")]
    public void EveryVersionHasTextInEveryLanguage(string code)
    {
        var table = Loc.Table(code);
        Assert.All(ReleaseHistory.Versions, v => Assert.False(string.IsNullOrWhiteSpace(table.GetValueOrDefault("history." + v))));
    }
}
