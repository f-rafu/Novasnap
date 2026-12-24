using Novasnap.Model;
using Xunit;

namespace Novasnap.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void SaveThenLoad()
    {
        // 無いフォルダも作る
        var path = Path.Combine(_dir.Path, "sub", "settings.json");
        var s = new AppSettings
        {
            Language = "ko",
            HotkeyCapture = new Hotkey { Keys = "Ctrl+Shift+A", Swallow = false },
            CaptureSound = Sounds.Custom,
            CaptureSoundFile = @"D:\音\shot.mp3",
            CaptureSoundVolume = 35,
            BarModes = new() { Modes.Free, Modes.Rect },
            MainFolder = "全体",
            SaveDir = @"D:\画像",
            JpegQuality = 80,
            AccentHue = -30,
            FontSize = 14.5,
            MonthFolder = false,
        };
        Storage.Save(new AppSettings(), path);
        Storage.Save(s, path);
        var r = Storage.Load(path);

        Assert.Equal("ko", r.Language);
        Assert.Equal("Ctrl+Shift+A", r.HotkeyCapture.Keys);
        Assert.False(r.HotkeyCapture.Swallow);
        Assert.Equal("Shift+PrintScreen", r.HotkeyFull.Keys);
        Assert.Equal((Sounds.Custom, @"D:\音\shot.mp3", 35), (r.CaptureSound, r.CaptureSoundFile, r.CaptureSoundVolume));
        Assert.Equal(new[] { Modes.Free, Modes.Rect }, r.BarModes);
        Assert.Equal("全体", r.MainFolder);
        Assert.Equal(@"D:\画像", r.SaveDir);
        Assert.Equal(80, r.JpegQuality);
        Assert.Equal(-30, r.AccentHue);
        Assert.Equal(14.5, r.FontSize);
        Assert.False(r.MonthFolder);
        Assert.False(File.Exists(path + ".tmp"));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Fact]
    public void MissingFileGivesDefaults()
    {
        var s = Storage.Load(_dir.File("none.json"));
        Assert.Equal("PrintScreen", s.HotkeyCapture.Keys);
        Assert.Equal(Modes.All, s.BarModes);
        Assert.False(File.Exists(_dir.File("none.json")));
    }

    [Theory]
    [InlineData("{ \"Language\": ")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"JpegQuality\": \"high\" }")]
    public void BrokenFileGivesDefaultsAndBackup(string content)
    {
        var path = _dir.Write("settings.json", content);
        var s = Storage.Load(path);
        Assert.Equal("auto", s.Language);
        Assert.Equal(92, s.JpegQuality);
        Assert.Equal(content, File.ReadAllText(path + ".bak"));
    }

    [Fact]
    public void NullsInFileAreRepaired()
    {
        var path = _dir.Write("settings.json",
            """{ "HotkeyCapture": null, "HotkeyPin": null, "BarModes": null, "Format": null, "NamePattern": null, "MainFolder": null, "MonthFormat": null }""");
        var s = Storage.Load(path);
        Assert.NotNull(s.HotkeyCapture);
        Assert.NotNull(s.HotkeyPin);
        Assert.Equal(Modes.All, s.BarModes);
        Assert.Equal("png", s.Format);
        Assert.Equal("Novasnap_{date}_{time}", s.NamePattern);
        Assert.Equal("Main", s.MainFolder);
        Assert.Equal("yyyy-MM", s.MonthFormat);
    }

    [Fact]
    public void NormalizeFixesValuesUsedByScreens()
    {
        var s = new AppSettings
        {
            Language = null!, SaveDir = null!, UiFont = null!, EditorFont = null!,
            BaseMode = "blue", ToastMonitor = "x", AppNameFrom = "y", EditorColor = "red", EditorWidth = 999, EditorFontSize = 1,
        };
        s.HotkeyFull.Keys = null!;
        s.Normalize();
        Assert.Equal(("auto", "", "", ""), (s.Language, s.SaveDir, s.UiFont, s.EditorFont));
        Assert.Equal(("dark", "capture", "title"), (s.BaseMode, s.ToastMonitor, s.AppNameFrom));
        Assert.Equal("#FFFF3B30", s.EditorColor);
        Assert.Equal((30, 10), (s.EditorWidth, s.EditorFontSize));
        Assert.Equal("", s.HotkeyFull.Keys);
    }

    [Fact]
    public void NormalizeFixesSoundValues()
    {
        var bad = new AppSettings { CaptureSound = "bang", CaptureSoundFile = null!, CaptureSoundVolume = -5 }.Normalize();
        Assert.Equal((Sounds.Shutter, "", 0), (bad.CaptureSound, bad.CaptureSoundFile, bad.CaptureSoundVolume));
        Assert.Equal(100, new AppSettings { CaptureSoundVolume = 999 }.Normalize().CaptureSoundVolume);
        Assert.Equal(Sounds.Shutter, new AppSettings { CaptureSound = null! }.Normalize().CaptureSound);
        // 知っている id はそのまま
        Assert.All(Sounds.All, id => Assert.Equal(id, new AppSettings { CaptureSound = id }.Normalize().CaptureSound));

        var defaults = new AppSettings();
        Assert.Equal((Sounds.Shutter, "", 60), (defaults.CaptureSound, defaults.CaptureSoundFile, defaults.CaptureSoundVolume));
    }

    [Fact]
    public void NormalizeFixesUnknownValues()
    {
        var s = new AppSettings
        {
            BarModes = new() { "free", "zzz", "free", "rect" },
            DefaultMode = "x", LastMode = "y", Format = "gif", FullScope = "z",
            BarPosition = "middle", ToastPosition = "cc", FolderOrder = "app", NavPosition = "right",
            NamePattern = " ", MonthFormat = "", MainFolder = "  ",
        }.Normalize();

        Assert.Equal(new[] { "free", "rect" }, s.BarModes);
        Assert.Equal(Modes.Rect, s.DefaultMode);
        Assert.Equal(Modes.Rect, s.LastMode);
        Assert.Equal("png", s.Format);
        Assert.Equal("all", s.FullScope);
        Assert.Equal("top", s.BarPosition);
        Assert.Equal("br", s.ToastPosition);
        Assert.Equal("month-app", s.FolderOrder);
        Assert.Equal("left", s.NavPosition);
        Assert.Equal("Novasnap_{date}_{time}", s.NamePattern);
        Assert.Equal("yyyy-MM", s.MonthFormat);
        Assert.Equal("Main", s.MainFolder);
        Assert.Equal(Modes.All, new AppSettings { BarModes = new() { "zzz" } }.Normalize().BarModes);
    }

    [Fact]
    public void NormalizeClampsNumbers()
    {
        var low = new AppSettings
        {
            DimPercent = -1, JpegQuality = 0, ToastSeconds = 0, PinOpacity = 0, FontSize = 1,
            AccentHue = -999, AccentSat = -1, AccentLight = -99,
        }.Normalize();
        Assert.Equal((0, 30, 1, 20, 10.0, -180, 0, -20),
            (low.DimPercent, low.JpegQuality, low.ToastSeconds, low.PinOpacity, low.FontSize, low.AccentHue, low.AccentSat, low.AccentLight));

        var high = new AppSettings
        {
            DimPercent = 999, JpegQuality = 999, ToastSeconds = 999, PinOpacity = 999, FontSize = 99,
            AccentHue = 999, AccentSat = 999, AccentLight = 99,
        }.Normalize();
        Assert.Equal((80, 100, 60, 100, 18.0, 180, 100, 20),
            (high.DimPercent, high.JpegQuality, high.ToastSeconds, high.PinOpacity, high.FontSize, high.AccentHue, high.AccentSat, high.AccentLight));
    }
}
