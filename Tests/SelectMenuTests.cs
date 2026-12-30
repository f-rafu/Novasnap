using Novasnap.Model;
using Xunit;

namespace Novasnap.Tests;

/// <summary>囲んだ後の操作（すぐ撮る / メニューで選ぶ）</summary>
public sealed class SelectMenuTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void DefaultKeepsCapturingRightAway()
    {
        var s = new AppSettings().Normalize();
        Assert.Equal(AfterSelects.Now, s.AfterSelect);
        Assert.Equal(new[] { SelectActions.Save, SelectActions.Edit, SelectActions.Pin, SelectActions.Copy }, s.SelectItems);
    }

    [Fact]
    public void SettingsAreKept()
    {
        var path = Path.Combine(_dir.Path, "settings.json");
        Storage.Save(new AppSettings { AfterSelect = AfterSelects.Menu, SelectItems = new() { SelectActions.Pin, SelectActions.Save } }, path);
        var r = Storage.Load(path);
        Assert.Equal(AfterSelects.Menu, r.AfterSelect);
        Assert.Equal(new[] { SelectActions.Pin, SelectActions.Save }, r.SelectItems);
    }

    [Fact]
    public void UnknownValuesAreFixed()
    {
        var s = new AppSettings { AfterSelect = "later", SelectItems = new() { "x", SelectActions.Edit, SelectActions.Edit } }.Normalize();
        Assert.Equal(AfterSelects.Now, s.AfterSelect);
        Assert.Equal(new[] { SelectActions.Edit }, s.SelectItems);
        // 項目が 1 つも残らない時は、全部に戻す
        Assert.Equal(SelectActions.All, new AppSettings { SelectItems = new() { SelectActions.Close } }.Normalize().SelectItems);
    }

    [Fact]
    public void RightAwayFollowsTheAfterCaptureSettings()
    {
        var s = new AppSettings { AutoSave = false, CopyToClipboard = false, AfterEdit = true, AfterPin = true, AfterFolder = true };
        Assert.Equal(new OutputPlan(Save: false, Copy: false, Edit: true, Pin: true, Reveal: true), s.PlanOutput(null));
    }

    [Fact]
    public void ChosenItemDecidesWhatHappens()
    {
        var s = new AppSettings { AutoSave = false, CopyToClipboard = false, AfterEdit = true, AfterPin = true, AfterFolder = true };
        // 「保存」は自動で保存がオフでも保存し、編集・参考表示は開かない
        Assert.Equal(new OutputPlan(Save: true, Copy: false, Edit: false, Pin: false, Reveal: true), s.PlanOutput(SelectActions.Save));
        Assert.Equal(new OutputPlan(Save: false, Copy: false, Edit: true, Pin: false, Reveal: true), s.PlanOutput(SelectActions.Edit));
        // 「コピー」は設定がオフでもコピーし、保存しない
        s.AutoSave = true;
        Assert.Equal(new OutputPlan(Save: false, Copy: true, Edit: false, Pin: false, Reveal: false), s.PlanOutput(SelectActions.Copy));
    }

    [Theory]
    // 範囲の下（右端を揃える）
    [InlineData(100, 100, 500, 300, 300, 308)]
    // 下に入らなければ上
    [InlineData(100, 400, 500, 700, 300, 342)]
    // 上下とも入らなければ内側の下
    [InlineData(0, 0, 1280, 720, 1072, 662)]
    // 左端の小さい範囲でも、画面からはみ出さない
    [InlineData(0, 100, 20, 120, 8, 128)]
    // 範囲がこの画面の右と下にはみ出している
    [InlineData(1000, 500, 2000, 900, 1072, 442)]
    public void MenuIsPlacedNearTheRange(double left, double top, double right, double bottom, double x, double y)
    {
        Assert.Equal((x, y), MenuPlace.Near(left, top, right, bottom, 200, 50, 1280, 720));
    }
}
