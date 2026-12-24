using Novasnap.Model;
using Xunit;

namespace Novasnap.Tests;

public sealed class SavePathsTests
{
    private static readonly DateTime Time = new(2026, 3, 5, 7, 8, 9);
    private static readonly string Base = Path.Combine(Path.GetTempPath(), "novasnap_root");

    private static AppSettings Settings(bool month = true, bool app = true, string order = "month-app") =>
        new() { SaveDir = Base, MonthFolder = month, AppFolder = app, FolderOrder = order };

    [Theory]
    [InlineData(true, true, "month-app", "2026-03/Notepad")]
    [InlineData(true, true, "app-month", "Notepad/2026-03")]
    [InlineData(true, false, "month-app", "2026-03")]
    [InlineData(true, false, "app-month", "2026-03")]
    [InlineData(false, true, "month-app", "Notepad")]
    [InlineData(false, true, "app-month", "Notepad")]
    [InlineData(false, false, "month-app", "")]
    public void FolderLayout(bool month, bool app, string order, string expected)
    {
        var want = expected.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(Base, Path.Combine);
        Assert.Equal(want, SavePaths.Folder(Settings(month, app, order), Time, "Notepad"));
    }

    [Theory]
    [InlineData("Main", "Main")]
    [InlineData("全体", "全体")]
    [InlineData("  ", "Main")]
    [InlineData("??", "Main")]
    public void NoAppGoesToMainFolder(string mainFolder, string expected)
    {
        var s = Settings();
        s.MainFolder = mainFolder;
        Assert.Equal(Path.Combine(Base, "2026-03", expected), SavePaths.Folder(s, Time, null));
    }

    [Fact]
    public void EmptySaveDirUsesDefault()
    {
        Assert.Equal(SavePaths.DefaultRoot, SavePaths.Root(new AppSettings { SaveDir = "  " }));
        Assert.Equal("Novasnap", Path.GetFileName(SavePaths.DefaultRoot));
    }

    [Theory]
    [InlineData("a<b>c:d\"e/f\\g|h?i*j", "a_b_c_d_e_f_g_h_i_j")]
    [InlineData("a\tb\nc", "a_b_c")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("com1", "_com1")]
    [InlineData("LPT9 .log", "_LPT9 .log")]
    [InlineData("CONSOLE", "CONSOLE")]
    [InlineData("name. . ", "name")]
    [InlineData("  name  ", "name")]
    [InlineData(".hidden", ".hidden")]
    public void Safe(string name, string expected) => Assert.Equal(expected, SavePaths.Safe(name, "fb"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("???")]
    public void SafeFallsBackWhenNothingIsLeft(string? name) => Assert.Equal("fb", SavePaths.Safe(name, "fb"));

    [Fact]
    public void SafeCutsLongNames()
    {
        Assert.Equal(new string('a', 60), SavePaths.Safe(new string('a', 100), "fb"));
        // 切った所が空白・点で終わらない
        Assert.Equal("abcd", SavePaths.Safe("abcd .efgh", "fb", 5));
        // サロゲートペアの途中で切らない
        Assert.Equal("aaaaaaaaa", SavePaths.Safe("aaaaaaaaa\U0001F600", "fb", 10));
    }

    [Fact]
    public void FileNameReplacesAllHoles() =>
        Assert.Equal("20260305_070809_2026-03-05_070809_Notepad",
            SavePaths.FileName("{date}_{time}_{yyyy}-{MM}-{dd}_{HH}{mm}{ss}_{app}", Time, "Notepad"));

    [Fact]
    public void FileNameAppAndFallback()
    {
        Assert.Equal("Main", SavePaths.FileName("{app}", Time, null));
        Assert.Equal("全体", SavePaths.FileName("{app}", Time, null, "全体"));
        Assert.Equal("x_a_b_c", SavePaths.FileName("x:{app}", Time, "a/b?c"));
        Assert.Equal(new string('a', 40), SavePaths.FileName("{app}", Time, new string('a', 50)));
        Assert.Equal("Novasnap_20260305_070809", SavePaths.FileName("", Time, null));
        Assert.Equal(120, SavePaths.FileName(new string('b', 200), Time, null).Length);
    }

    [Fact]
    public void UniqueAddsNumbers()
    {
        var used = new HashSet<string>();
        string Next()
        {
            var path = SavePaths.Unique(Base, "shot", "png", used.Contains);
            used.Add(path);
            return Path.GetFileName(path);
        }
        Assert.Equal("shot.png", Next());
        Assert.Equal("shot (2).png", Next());
        Assert.Equal("shot (3).png", Next());
    }

    [Fact]
    public void UniqueLooksAtRealFilesByDefault()
    {
        using var dir = new TempDir();
        dir.Write("shot.png", "");
        Assert.Equal(dir.File("shot (2).png"), SavePaths.Unique(dir.Path, "shot", "png"));
    }

    [Theory]
    [InlineData("yyyy-MM", "2026-03")]
    [InlineData("yyyy年M月", "2026年3月")]
    [InlineData("yyyy/MM", "2026_03")]
    [InlineData("%", "2026-03")]
    [InlineData("q", "2026-03")]
    [InlineData("yyyy'", "2026-03")]
    [InlineData("  ", "2026-03")]
    public void Month(string format, string expected) => Assert.Equal(expected, SavePaths.Month(format, Time));
}
