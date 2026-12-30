using System.Security.Cryptography;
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
          {"name":"Novasnap-1.2.0-win-x64-lite.zip","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/l.zip","size":10},
          {"name":"Novasnap-1.2.0-win-x64.zip","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/f.zip","size":20},
          {"name":"update.json","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/update.json","size":3},
          {"name":"update.json.sig","browser_download_url":"https://github.com/a/b/releases/download/v1.2.0/update.json.sig","size":3}
        ]}
        """;

    [Fact]
    public void ZipOfTheSameEditionIsPicked()
    {
        var lite = UpdateRelease.Parse(Release, UpdateRelease.Lite)!;
        Assert.Equal((new Version(1, 2, 0), "Novasnap-1.2.0-win-x64-lite.zip", true), (lite.Version, lite.Zip!.Name, lite.Signed));
        Assert.Equal("Novasnap-1.2.0-win-x64.zip", UpdateRelease.Parse(Release, UpdateRelease.Full)!.Zip!.Name);
    }

    [Fact]
    public void OtherHostsAndBrokenRepliesAreIgnored()
    {
        var other = UpdateRelease.Parse("""{"tag_name":"v9.0.0","assets":[{"name":"Novasnap-9.0.0-win-x64.zip","browser_download_url":"https://example.com/x.zip"}]}""", UpdateRelease.Full)!;
        Assert.Equal((null, false), (other.Zip, other.Signed));
        Assert.Null(UpdateRelease.Parse("not json", UpdateRelease.Full));
        Assert.Null(UpdateRelease.Parse("""{"message":"Not Found"}""", UpdateRelease.Full));
    }

    [Theory]
    [InlineData("https://github.com/a/b", true)]
    [InlineData("https://api.github.com/repos/a/b", true)]
    [InlineData("https://release-assets.githubusercontent.com/x", true)]
    [InlineData("http://github.com/a/b", false)]
    [InlineData("https://github.com:8443/a", false)]
    [InlineData("https://github.com.example.com/a", false)]
    [InlineData("https://evilgithubusercontent.com/a", false)]
    public void OnlyGitHubOverHttpsIsContacted(string url, bool allowed) => Assert.Equal(allowed, UpdateRelease.Allowed(new Uri(url)));

    private const string Zip = "Novasnap-1.2.0-win-x64.zip";

    private static string Public(ECDsa key) => Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());

    private static byte[] Manifest(string version = "1.2.0", long size = 20) =>
        UpdateManifest.Create(Version.Parse(version), new[] { new ManifestFile(Zip, size, "abcd") });

    [Fact]
    public void SignedManifestGivesTheFile()
    {
        using var main = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var spare = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = new[] { Public(main), Public(spare) };
        var manifest = Manifest();
        foreach (var key in new[] { main, spare })
        {
            var result = UpdateManifest.Check(manifest, UpdateManifest.Sign(manifest, key), keys, new Version(1, 2, 0), Zip);
            Assert.Equal(new ManifestFile(Zip, 20, "abcd"), result.File);
        }
    }

    [Fact]
    public void ForgedOrReusedManifestIsRejected()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = new[] { Public(key) };
        var manifest = Manifest();
        var sign = UpdateManifest.Sign(manifest, key);
        string? Error(byte[] data, string signature, string version = "1.2.0", string zip = Zip) =>
            UpdateManifest.Check(data, signature, keys, Version.Parse(version), zip).Error;

        Assert.Equal("update.badSignature", Error(manifest, UpdateManifest.Sign(manifest, other)));
        Assert.Equal("update.badSignature", Error(Manifest(size: 21), sign));
        Assert.Equal("update.badSignature", Error(manifest, "not base64"));
        // 古い版の一覧を、新しい版として出し直す
        Assert.Equal("update.badSignature", Error(manifest, sign, version: "1.3.0"));
        Assert.Equal("update.noAsset", Error(manifest, sign, zip: "Novasnap-1.2.0-win-x64-lite.zip"));
        var huge = Manifest(size: UpdateManifest.MaxZip + 1);
        Assert.Equal("update.tooLarge", Error(huge, UpdateManifest.Sign(huge, key)));
        Assert.Null(UpdateManifest.Check(manifest, sign, Array.Empty<string>(), new Version(1, 2, 0), Zip).File);
    }

    [Fact]
    public void KeyFileSkipsComments() =>
        Assert.Equal(new[] { "AAA", "BBB" }, UpdateManifest.ParseKeys("# 説明\r\nAAA\r\n\r\nBBB\r\n"));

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
