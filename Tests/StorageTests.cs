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
            NotifySound = Sounds.Custom,
            NotifySoundFile = @"D:\音\shot.mp3",
            NotifySoundVolume = 35,
            ImageMenu = false,
            BarItems = new() { Modes.Free, BarActions.Hide, Modes.Rect },
            QuickItems = new() { QuickActions.Folder, Modes.Full },
            DropStyle = "ask",
            DropRatio = 35,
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
        Assert.Equal((Sounds.Custom, @"D:\音\shot.mp3", 35), (r.NotifySound, r.NotifySoundFile, r.NotifySoundVolume));
        Assert.False(r.ImageMenu);
        Assert.Equal(new[] { Modes.Free, Modes.Rect }, r.BarModes);
        Assert.Equal(new[] { Modes.Free, BarActions.Hide, Modes.Rect }, r.BarItems);
        Assert.Equal(new[] { QuickActions.Folder, Modes.Full }, r.QuickItems);
        Assert.Equal(("ask", 35), (r.DropStyle, r.DropRatio));
        Assert.Equal("全体", r.MainFolder);
        Assert.Equal(@"D:\画像", r.SaveDir);
        Assert.Equal(80, r.JpegQuality);
        Assert.Equal(-30, r.AccentHue);
        Assert.Equal(14.5, r.FontSize);
        Assert.False(r.MonthFolder);
        Assert.False(File.Exists(path + ".tmp"));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Theory]
    [InlineData(true, new[] { "free", "rect", "snap", "pin", "hide" })]
    [InlineData(false, new[] { "free", "rect", "snap", "hide" })]
    public void OldBarSettingsBecomeItems(bool pin, string[] expected)
    {
        var path = _dir.Write("settings.json", $$"""{ "BarModes": [ "free", "rect" ], "BarPin": {{(pin ? "true" : "false")}} }""");
        var s = Storage.Load(path);
        Assert.Equal(expected, s.BarItems);

        Storage.Save(s, path);
        Assert.DoesNotContain("\"BarModes\"", File.ReadAllText(path));
        Assert.DoesNotContain("\"BarPin\"", File.ReadAllText(path));
        Assert.Equal(expected, Storage.Load(path).BarItems);
    }

    [Fact]
    public void MissingFileGivesDefaults()
    {
        var s = Storage.Load(_dir.File("none.json"));
        Assert.Equal("PrintScreen", s.HotkeyCapture.Keys);
        Assert.Equal(Modes.All, s.BarModes);
        Assert.True(s.PinTopmost);
        Assert.False(s.PinCrisp);
        Assert.False(s.PinTurn);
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
            BaseMode = "blue", ToastMonitor = "x", AppNameFrom = "y",
            EditorPenColor = "red", EditorShapeColor = null!, EditorTextColor = "#12",
            EditorPenWidth = 999, EditorShapeWidth = -1, EditorFontSize = 1, EditorRecentColors = null!,
        };
        s.HotkeyFull.Keys = null!;
        s.Normalize();
        Assert.Equal(("auto", "", "", ""), (s.Language, s.SaveDir, s.UiFont, s.EditorFont));
        Assert.Equal(("dark", "capture", "title"), (s.BaseMode, s.ToastMonitor, s.AppNameFrom));
        Assert.Equal(("#FFFF3B30", "#FFFF3B30", "#FFFF3B30"), (s.EditorPenColor, s.EditorShapeColor, s.EditorTextColor));
        Assert.Equal((30, 1, 10), (s.EditorPenWidth, s.EditorShapeWidth, s.EditorFontSize));
        Assert.Empty(s.EditorRecentColors);
        Assert.Equal("", s.HotkeyFull.Keys);
    }

    [Fact]
    public void EditorValuesArePerCategory()
    {
        var path = _dir.File("editor.json");
        Storage.Save(new AppSettings
        {
            EditorPenColor = "#FF000001", EditorPenWidth = 2, EditorShapeColor = "#FF000002", EditorShapeWidth = 9,
            EditorTextColor = "#FF000003", EditorFontSize = 48, EditorFont = "Meiryo", EditorRecentColors = new() { "#FF000004" },
        }, path);
        var r = Storage.Load(path);
        Assert.Equal(("#FF000001", 2.0, "#FF000002", 9.0), (r.EditorPenColor, r.EditorPenWidth, r.EditorShapeColor, r.EditorShapeWidth));
        Assert.Equal(("#FF000003", 48.0, "Meiryo"), (r.EditorTextColor, r.EditorFontSize, r.EditorFont));
        Assert.Equal(new[] { "#FF000004" }, r.EditorRecentColors);
    }

    [Fact]
    public void RecentColorsKeepNewestEightWithoutDuplicates()
    {
        var s = new AppSettings();
        for (int i = 0; i < 10; i++) s.AddRecentColor($"#FF00000{i}");
        Assert.Equal(AppSettings.RecentColorCount, s.EditorRecentColors.Count);
        Assert.Equal("#FF000009", s.EditorRecentColors[0]);
        Assert.Equal("#FF000002", s.EditorRecentColors[^1]);

        // 前にある色は先頭へ移る（大文字小文字は同じ色）。色でない文字は入れない
        s.AddRecentColor("#ff000005");
        s.AddRecentColor("blue");
        Assert.Equal("#ff000005", s.EditorRecentColors[0]);
        Assert.Equal("#FF000009", s.EditorRecentColors[1]);
        Assert.Equal(AppSettings.RecentColorCount, s.EditorRecentColors.Count);
        Assert.DoesNotContain("blue", s.EditorRecentColors);

        var dirty = new AppSettings { EditorRecentColors = new() { "x", null!, "#000000", "#000000" } }.Normalize();
        Assert.Equal(new[] { "#000000" }, dirty.EditorRecentColors);
    }

    [Fact]
    public void NormalizeFixesSoundValues()
    {
        var bad = new AppSettings { NotifySound = "shutter", NotifySoundFile = null!, NotifySoundVolume = -5 }.Normalize();
        Assert.Equal((Sounds.Default, "", 0), (bad.NotifySound, bad.NotifySoundFile, bad.NotifySoundVolume));
        Assert.Equal(100, new AppSettings { NotifySoundVolume = 999 }.Normalize().NotifySoundVolume);
        Assert.Equal(Sounds.Default, new AppSettings { NotifySound = null! }.Normalize().NotifySound);
        // 知っている id はそのまま
        Assert.All(Sounds.All, id => Assert.Equal(id, new AppSettings { NotifySound = id }.Normalize().NotifySound));

        var defaults = new AppSettings();
        Assert.Equal((Sounds.Default, "", 100), (defaults.NotifySound, defaults.NotifySoundFile, defaults.NotifySoundVolume));
        Assert.True(defaults.ImageMenu);

        // 前の版で選んでいた自分のファイルは引き継ぐ。内蔵の音は Windows の通知音になる
        var old = new AppSettings { CaptureSound = Sounds.Custom, CaptureSoundFile = @"D:\a.wav", CaptureSoundVolume = 40 }.Normalize();
        Assert.Equal((Sounds.Custom, @"D:\a.wav", 40), (old.NotifySound, old.NotifySoundFile, old.NotifySoundVolume));
        Assert.Null(old.CaptureSound);
        Assert.Equal(Sounds.Default, new AppSettings { CaptureSound = "shutter" }.Normalize().NotifySound);
    }

    [Fact]
    public void SaveEditorWritesOnlyEditorValues()
    {
        var path = _dir.File("settings.json");
        Storage.Save(new AppSettings { Language = "ko", ToastSeconds = 9 }, path);
        // 起動した時の古い値を持ったまま、エディタで色と太さを変えた
        var old = new AppSettings { Language = "en", ToastSeconds = 2, EditorPenColor = "#FF00FF00", EditorFontSize = 40 };
        old.AddRecentColor("#FF112233");
        Storage.SaveEditor(old, path);

        var r = Storage.Load(path);
        Assert.Equal(("ko", 9), (r.Language, r.ToastSeconds));
        Assert.Equal(("#FF00FF00", 40.0), (r.EditorPenColor, r.EditorFontSize));
        Assert.Equal(new[] { "#FF112233" }, r.EditorRecentColors);
    }

    [Fact]
    public void SaveEditorKeepsUnreadableFile()
    {
        // 読めない時に、既定の値で上書きしない
        var path = _dir.Write("settings.json", "{ \"Language\": ");
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => Storage.SaveEditor(new AppSettings(), path));
        Assert.Equal("{ \"Language\": ", File.ReadAllText(path));
    }

    [Fact]
    public void NormalizeFixesUnknownValues()
    {
        var s = new AppSettings
        {
            BarItems = new() { "free", "zzz", "free", "rect" },
            QuickCorner = "mm", QuickHoldMs = 5, QuickItems = new() { "folder", "cmd:none", "zzz", "folder" },
            DropStyle = "x", DropSplit = "x", DropFirst = "x", DropRatio = 99,
            DefaultMode = "x", LastMode = "y", Format = "gif", FullScope = "z",
            BarPosition = "middle", ToastPosition = "cc", FolderOrder = "app", NavPosition = "right",
            NamePattern = " ", MonthFormat = "", MainFolder = "  ",
        }.Normalize();

        Assert.Equal(new[] { "free", "rect" }, s.BarModes);
        Assert.Equal(("tr", 200), (s.QuickCorner, s.QuickHoldMs));
        Assert.Equal(new[] { "folder" }, s.QuickItems);
        Assert.Equal(("split", "lr", "edit", 80), (s.DropStyle, s.DropSplit, s.DropFirst, s.DropRatio));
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
        Assert.Equal(Modes.All, new AppSettings { BarItems = new() { "zzz" } }.Normalize().BarModes);
    }

    [Fact]
    public void NormalizeClampsNumbers()
    {
        var low = new AppSettings
        {
            DimPercent = -1, JpegQuality = 0, ToastSeconds = -1, PinOpacity = 0, FontSize = 1,
            AccentHue = -999, AccentSat = -1, AccentLight = -99,
        }.Normalize();
        Assert.Equal((0, 30, 0, 20, 10.0, -180, 0, -20),
            (low.DimPercent, low.JpegQuality, low.ToastSeconds, low.PinOpacity, low.FontSize, low.AccentHue, low.AccentSat, low.AccentLight));

        var high = new AppSettings
        {
            DimPercent = 999, JpegQuality = 999, ToastSeconds = 999, PinOpacity = 999, FontSize = 99,
            AccentHue = 999, AccentSat = 999, AccentLight = 99,
        }.Normalize();
        Assert.Equal((80, 100, 60, 100, 18.0, 180, 100, 20),
            (high.DimPercent, high.JpegQuality, high.ToastSeconds, high.PinOpacity, high.FontSize, high.AccentHue, high.AccentSat, high.AccentLight));
    }

    [Fact]
    public void OldThumbnailOffBecomesTextOnlyLayout()
    {
        var off = Storage.Load(_dir.Write("off.json", """{ "ToastThumbnail": false }"""));
        Assert.Equal(("text", (bool?)null), (off.ToastLayout, off.ToastThumbnail));
        var on = Storage.Load(_dir.Write("on.json", """{ "ToastThumbnail": true }"""));
        Assert.Equal("side", on.ToastLayout);
        var path = _dir.File("saved.json");
        Storage.Save(off, path);
        Assert.DoesNotContain("ToastThumbnail", File.ReadAllText(path));
    }

    [Fact]
    public void UntouchedQuickPanelMovesToTheNewDefaultsOnce()
    {
        var old = new AppSettings { QuickItems = QuickActions.OldDefaults.ToList(), QuickCorner = "br" }.Normalize();
        Assert.Equal(new[] { "capture", "pin", "folder", "settings", "clip" }, old.QuickItems);
        Assert.Equal(("tr", AppSettings.CurrentVersion), (old.QuickCorner, old.Version));

        // 自分で並べ替えた人の値と、移した後で元に戻した値は変えない
        var mine = new AppSettings { QuickItems = new() { "folder" }, QuickCorner = "br" }.Normalize();
        Assert.Equal((1, "br"), (mine.QuickItems.Count, mine.QuickCorner));
        old.QuickItems = QuickActions.OldDefaults.ToList();
        old.QuickCorner = "br";
        old.Normalize();
        Assert.Equal((QuickActions.OldDefaults.Length, "br"), (old.QuickItems.Count, old.QuickCorner));
    }

    [Fact]
    public void BackgroundImageOpacityStaysInRange()
    {
        var s = new AppSettings { PanelImage = null!, PanelImageOpacity = 150 }.Normalize();
        Assert.Equal(("", 100), (s.PanelImage, s.PanelImageOpacity));
        Assert.Equal(0, new AppSettings { PanelImageOpacity = -5 }.Normalize().PanelImageOpacity);
    }

    [Fact]
    public void NoticeDefaultsKeepTheButtonsOfThePreviousVersion()
    {
        var s = Storage.Load(_dir.File("none.json"));
        Assert.Equal(new[] { "close", "folder", "edit" }, s.ToastButtons);
        Assert.Equal(("folder", "close", "none"), (s.ToastClick, s.ToastRightClick, s.ToastMiddleClick));
        Assert.Equal((5, "br", "image"), (s.ToastSeconds, s.ToastPosition, s.ClipboardKind));
    }

    [Fact]
    public void CommandsRoundTripAndRemovingOneClearsItsButtons()
    {
        var s = new AppSettings
        {
            Commands = new() { new UserCommand { Id = "a1", Name = "A", Program = "a.exe", AfterCapture = true, Hotkey = new() { Keys = "Ctrl+1" }, Capture = "full" } },
            ToastButtons = new() { "cmd:a1", "copy" },
            ToastClick = "cmd:a1",
        };
        var path = _dir.File("c.json");
        Storage.Save(s, path);
        var r = Storage.Load(path);
        var c = Assert.Single(r.Commands);
        Assert.Equal(("a1", "A", "a.exe", "Ctrl+1", "full", true), (c.Id, c.Name, c.Program, c.Hotkey.Keys, c.Capture, c.AfterCapture));
        Assert.Equal(new[] { "cmd:a1", "copy" }, r.ToastButtons);
        Assert.Equal("cmd:a1", r.ToastClick);

        r.RemoveCommand("a1");
        Assert.Empty(r.Commands);
        Assert.Equal(new[] { "copy" }, r.ToastButtons);
        Assert.Equal("folder", r.ToastClick);
    }

    [Fact]
    public void BrokenNewValuesAreRepaired()
    {
        var s = Storage.Load(_dir.Write("bad.json", """
            { "Commands": [ null, { "Id": "x" }, { "Id": "x", "Name": null, "Hotkey": null, "Capture": "??" } ],
              "ToastButtons": [ "close", "nope", "close", null, "cmd:gone" ], "ToastClick": "delete", "ToastPosition": "xx",
              "ToastWidth": 5, "ToastSeconds": -3, "ClipboardKind": null, "EditorDash": "??", "EditorShapeFill": "red" }
            """));
        Assert.Equal(2, s.Commands.Count);
        Assert.NotEqual(s.Commands[0].Id, s.Commands[1].Id);
        Assert.Equal(("", "capture", ""), (s.Commands[1].Name, s.Commands[1].Capture, s.Commands[1].Hotkey.Keys));
        Assert.Equal(new[] { "close" }, s.ToastButtons);
        Assert.Equal(("folder", "br", 280, 0), (s.ToastClick, s.ToastPosition, s.ToastWidth, s.ToastSeconds));
        Assert.Equal(("image", "solid", AppSettings.NoColor), (s.ClipboardKind, s.EditorDash, s.EditorShapeFill));
    }
}
