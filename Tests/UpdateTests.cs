using Xunit;

namespace Novasnap.Tests;

/// <summary>版の確認と、入れ替え</summary>
public sealed class UpdateTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("V2.0.1-beta", "2.0.1")]
    [InlineData("1.1.0.0", "1.1.0")]
    [InlineData("latest", null)]
    [InlineData(null, null)]
    public void VersionIsReadFromTag(string? tag, string? expected) =>
        Assert.Equal(expected, UpdateRelease.ParseVersion(tag)?.ToString());

    private const string Release = """
        {"tag_name":"v1.2.0","assets":[
          {"name":"Novasnap-1.2.0-win-x64-lite.zip","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/l.zip","size":10,"digest":"sha256:abc"},
          {"name":"Novasnap-1.2.0-win-x64.zip","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/f.zip","size":20,"digest":null},
          {"name":"SHA256SUMS.txt","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/SHA256SUMS.txt","size":3}
        ]}
        """;

    [Fact]
    public void ZipOfTheSameEditionIsPicked()
    {
        var lite = UpdateRelease.Parse(Release, UpdateRelease.Lite)!;
        Assert.Equal((new Version(1, 2, 0), "Novasnap-1.2.0-win-x64-lite.zip", "abc"), (lite.Version, lite.Zip!.Name, lite.Zip.Sha256));
        var full = UpdateRelease.Parse(Release, UpdateRelease.Full)!;
        Assert.Equal(("Novasnap-1.2.0-win-x64.zip", null), (full.Zip!.Name, full.Zip.Sha256));
        Assert.Equal(UpdateRelease.SumsName, full.Sums!.Name);
    }

    [Fact]
    public void OtherHostsAndBrokenRepliesAreIgnored()
    {
        var other = UpdateRelease.Parse("""{"tag_name":"v9.0.0","assets":[{"name":"Novasnap-9.0.0-win-x64.zip","browser_download_url":"https://example.com/x.zip"}]}""", UpdateRelease.Full)!;
        Assert.Null(other.Zip);
        Assert.Null(UpdateRelease.Parse("not json", UpdateRelease.Full));
        Assert.Null(UpdateRelease.Parse("""{"message":"Not Found"}""", UpdateRelease.Full));
    }

    [Fact]
    public void HashIsFoundByName()
    {
        const string sums = "1111  Novasnap-1.2.0-win-x64.zip\n2222  Novasnap-1.2.0-win-x64-lite.zip\n";
        Assert.Equal("2222", UpdateRelease.HashFor(sums, "Novasnap-1.2.0-win-x64-lite.zip"));
        Assert.Null(UpdateRelease.HashFor(sums, "Novasnap-1.2.0.zip"));
    }

    private string Write(string relative, string text)
    {
        var path = Path.Combine(_dir.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private void Package()
    {
        Write("new/Novasnap.exe", "new exe");
        Write("new/README.txt", "new readme");
        Write("new/licenses/a.txt", "new license");
    }

    private string Read(string relative) => File.ReadAllText(Path.Combine(_dir.Path, relative));

    [Fact]
    public void PackageFolderGetsEveryFile()
    {
        Package();
        var exe = Write("app/Renamed.exe", "old exe");
        Write("app/THIRD-PARTY-NOTICES.txt", "notices");
        Write("app/README.txt", "old readme");
        UpdateFiles.Apply(Path.Combine(_dir.Path, "new"), exe);
        Assert.Equal("new exe", Read("app/Renamed.exe"));
        Assert.Equal("new readme", Read("app/README.txt"));
        Assert.Equal("new license", Read("app/licenses/a.txt"));

        UpdateFiles.Clean(Path.Combine(_dir.Path, "app"));
        Assert.Equal(4, Directory.GetFiles(Path.Combine(_dir.Path, "app"), "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void LoneExeLeavesOtherFilesAlone()
    {
        Package();
        var exe = Write("desk/Novasnap.exe", "old exe");
        Write("desk/README.txt", "mine");
        UpdateFiles.Apply(Path.Combine(_dir.Path, "new"), exe);
        Assert.Equal("new exe", Read("desk/Novasnap.exe"));
        Assert.Equal("mine", Read("desk/README.txt"));
        Assert.False(Directory.Exists(Path.Combine(_dir.Path, "desk", "licenses")));
    }

    [Fact]
    public void FailureRestoresTheOldFiles()
    {
        Package();
        var exe = Write("app/Novasnap.exe", "old exe");
        Write("app/THIRD-PARTY-NOTICES.txt", "notices");
        Write("app/README.txt", "old readme");
        // 同じ名前のフォルダがあって、ファイルを置けない
        Directory.CreateDirectory(Path.Combine(_dir.Path, "app", "licenses", "a.txt"));
        Assert.ThrowsAny<Exception>(() => UpdateFiles.Apply(Path.Combine(_dir.Path, "new"), exe));
        Assert.Equal("old exe", Read("app/Novasnap.exe"));
        Assert.Equal("old readme", Read("app/README.txt"));
    }
}
