using System.Text.RegularExpressions;
using Xunit;

namespace Novasnap.Tests;

public sealed class LocTests : IDisposable
{
    private static readonly string[] Codes = { "ja", "en", "zh-CN", "zh-TW", "ko" };
    private readonly TempDir _dir = new();

    public void Dispose()
    {
        Loc.Load("ja");
        _dir.Dispose();
    }

    public static IEnumerable<object[]> Translations => Codes.Skip(1).Select(c => new object[] { c });

    [Fact]
    public void BuiltInLanguagesAreEmbedded() =>
        Assert.Equal(Codes.Order(StringComparer.Ordinal), Loc.BuiltIn.Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(Translations))]
    public void SameKeysAsJapanese(string code)
    {
        var ja = Loc.Table("ja").Keys.ToHashSet();
        var other = Loc.Table(code).Keys.ToHashSet();
        Assert.Empty(ja.Except(other));
        Assert.Empty(other.Except(ja));
    }

    /// <summary>{0} などの番号の穴と、{date} などの名前の穴</summary>
    [Theory]
    [MemberData(nameof(Translations))]
    public void SameHolesAsJapanese(string code)
    {
        static string Holes(string s) => string.Join(" ", Regex.Matches(s, @"\{[A-Za-z0-9]+(:[^{}]*)?\}").Select(m => m.Value).Order(StringComparer.Ordinal));
        var other = Loc.Table(code);
        var wrong = Loc.Table("ja")
            .Where(p => other.TryGetValue(p.Key, out var v) && Holes(v) != Holes(p.Value))
            .Select(p => $"{p.Key}: ja[{Holes(p.Value)}] {code}[{Holes(other[p.Key])}]");
        Assert.Empty(wrong);
    }

    [Theory]
    [InlineData("ko", "ja-JP", "ko")]
    [InlineData("ZH-tw", "ja-JP", "zh-TW")]
    [InlineData("xx", "ko-KR", "ko")]
    [InlineData("auto", "ja-JP", "ja")]
    [InlineData(null, "ja-JP", "ja")]
    [InlineData("", "ko-KR", "ko")]
    [InlineData("auto", "en-US", "en")]
    [InlineData("auto", "zh-CN", "zh-CN")]
    [InlineData("auto", "zh-SG", "zh-CN")]
    [InlineData("auto", "zh-TW", "zh-TW")]
    [InlineData("auto", "zh-HK", "zh-TW")]
    [InlineData("auto", "zh-Hant-TW", "zh-TW")]
    [InlineData("auto", "ko-KR", "ko")]
    [InlineData("auto", "fr-FR", "en")]
    public void Resolve(string? setting, string culture, string expected) =>
        Assert.Equal(expected, Loc.Resolve(setting, culture, Codes));

    [Fact]
    public void UserFileOverridesOnlyWrittenKeys()
    {
        _dir.Write("ja.json", """{ "common.close": "とじる", }""");
        var table = Loc.Table("ja", _dir.Path);
        Assert.Equal("とじる", table["common.close"]);
        Assert.Equal(Loc.Table("ja")["common.up"], table["common.up"]);

        Loc.Load("ja", _dir.Path, "ja-JP");
        Assert.Equal("とじる", Loc.T("common.close"));
    }

    [Fact]
    public void UserFileAddsLanguage()
    {
        _dir.Write("fr.json", """
            // コメントも書ける
            { "_name": "Français", "common.close": "Fermer" }
            """);
        var available = Loc.Available(_dir.Path);
        Assert.Equal(Codes.Append("fr"), available.Select(a => a.Code));
        Assert.Equal("Français", available[^1].Name);

        Loc.Load("auto", _dir.Path, "fr-FR");
        Assert.Equal("fr", Loc.Code);
        Assert.Equal("Fermer", Loc.T("common.close"));
        // 無いキーは英語
        Assert.Equal(Loc.Table("en")["common.up"], Loc.T("common.up"));
    }

    [Fact]
    public void BrokenUserFileIsIgnored()
    {
        _dir.Write("ja.json", "{ \"common.close\": ");
        _dir.Write("xx.json", "not json");
        Assert.Equal(Loc.Table("ja"), Loc.Table("ja", _dir.Path));
        Assert.Contains(("xx", "xx"), Loc.Available(_dir.Path));

        Loc.Load("ja", _dir.Path, "ja-JP");
        Assert.Equal(Loc.Table("ja")["common.close"], Loc.T("common.close"));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"a\"")]
    [InlineData("{ \"common.close\": \"\\ud800\" }")]
    public void UserFileOfAnotherShapeIsIgnored(string content)
    {
        _dir.Write("ja.json", content);
        Assert.Equal(Loc.Table("ja"), Loc.Table("ja", _dir.Path));
    }

    [Fact]
    public void UnknownKeyReturnsItselfAndArgumentsAreFilled()
    {
        Loc.Load("ja", uiCulture: "ja-JP");
        Assert.Equal("no.such.key", Loc.T("no.such.key"));
        Assert.Equal("「撮影」と同じキーです", Loc.T("keys.duplicate", "撮影"));
    }

    // ---- ソースで使っているキーが ja.json にあるか ----

    [Fact]
    public void KeysUsedInSourceExist()
    {
        var root = SourceRoot();
        var used = new List<(string Key, string File)>();
        foreach (var folder in new[] { "App", "Core" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file);
                if (relative.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) continue;
                var text = File.ReadAllText(file);
                // 文字列がそのまま閉じているもの（"mode." + key は下の組み立てるキーで見る）
                foreach (Match m in Regex.Matches(text, @"Loc\.T\(\s*""([^""\\]+)""\s*[,)]"))
                    used.Add((m.Groups[1].Value, relative));
                // Add("tray.…") Item("pin.…") のように、後で Loc.T に渡すもの
                foreach (Match m in Regex.Matches(text, @"""((?:tray|pin|toast)\.[A-Za-z0-9_]+)"""))
                    used.Add((m.Groups[1].Value, relative));
            }

        Assert.NotEmpty(used);
        var ja = Loc.Table("ja");
        Assert.Empty(used.Where(u => !ja.ContainsKey(u.Key)).Select(u => $"{u.Key} ({u.File})").Distinct());
    }

    [Theory]
    [InlineData("mode", "rect window full free")]
    [InlineData("guide", "rect window full free")]
    [InlineData("pos", "top bottom left right tl tr bl br")]
    [InlineData("tab", "general save capture toast command quick pin look")]
    [InlineData("action", "close folder edit open copy copypath pin ocr delete none")]
    [InlineData("dash", "solid dash dot")]
    [InlineData("sound", "default custom none")]
    [InlineData("save.token", "date time year month day hour minute second app")]
    public void BuiltKeysExist(string prefix, string names)
    {
        var ja = Loc.Table("ja");
        Assert.All(names.Split(' '), n => Assert.Contains($"{prefix}.{n}", (IDictionary<string, string>)ja));
    }

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Core", "lang", "ja.json")) && Directory.Exists(Path.Combine(dir.FullName, "App")))
                return dir.FullName;
        throw new DirectoryNotFoundException("Novasnap フォルダが見つからない: " + AppContext.BaseDirectory);
    }
}
