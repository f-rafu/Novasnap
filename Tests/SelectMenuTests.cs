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
        // 「編集」は自動で保存がオンでも先に保存せず、通知も出さない
        s.AutoSave = true;
        Assert.Equal(new OutputPlan(Save: false, Copy: false, Edit: true, Pin: false, Reveal: false, Notify: false), s.PlanOutput(SelectActions.Edit));
        // 「コピー」は設定がオフでもコピーし、保存しない
        Assert.Equal(new OutputPlan(Save: false, Copy: true, Edit: false, Pin: false, Reveal: false), s.PlanOutput(SelectActions.Copy));
    }

    [Theory]
    // 右下へ囲んで離した所（右下の角）: すぐ下
    [InlineData(100, 100, 500, 300, 500, 300, 400, 308)]
    // 左上へ囲んで離した所（左上の角）: すぐ上
    [InlineData(100, 100, 500, 300, 100, 100, 8, 42)]
    // 下の端の近くで離した: 下に入らないので右
    [InlineData(100, 400, 500, 700, 500, 700, 508, 662)]
    // 範囲の中をクリック（ウィンドウ）: いちばん近い左の辺の外
    [InlineData(300, 100, 900, 600, 320, 350, 92, 325)]
    // 画面いっぱい: 内側のマウスのすぐ下
    [InlineData(0, 0, 1280, 720, 640, 360, 540, 376)]
    // 画面いっぱいで下の端の近く: 内側のマウスのすぐ上
    [InlineData(0, 0, 1280, 720, 1270, 710, 1072, 644)]
    public void MenuIsPlacedOutsideNearTheMouse(double left, double top, double right, double bottom, double mouseX, double mouseY, double x, double y)
    {
        Assert.Equal((x, y), MenuPlace.Near(left, top, right, bottom, mouseX, mouseY, 200, 50, 1280, 720));
    }
}
