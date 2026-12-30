namespace Novasnap.Model
{
    /// <summary>撮影中の上部メニューに並べられる項目（撮り方は <see cref="Modes"/> の名前）。中止のボタンは常に最後に出る</summary>
    public static class BarActions
    {
        public const string Snap = "snap", Pin = "pin", Hide = "hide", Folder = "folder", Settings = "settings", Clip = "clip";
        /// <summary>中止（並べ替えの対象ではない）</summary>
        public const string Close = "close";
        public static readonly string[] All = { Modes.Rect, Modes.Window, Modes.Full, Modes.Free, Snap, Pin, Hide, Folder, Settings, Clip };
        public static readonly string[] Defaults = { Modes.Rect, Modes.Window, Modes.Full, Modes.Free, Snap, Pin, Hide };
    }

    /// <summary>囲んだ後のメニューに並べられる項目。中止のボタンは常に最後に出る</summary>
    public static class SelectActions
    {
        public const string Save = "save", Edit = "edit", Pin = "pin", Copy = "copy";
        /// <summary>中止（並べ替えの対象ではない）</summary>
        public const string Close = "close";
        public static readonly string[] All = { Save, Edit, Pin, Copy };
    }

    /// <summary>撮影キーの長押しで出す簡易パネルに並べられる項目（ほかに自分のコマンドの "cmd:id"）</summary>
    public static class QuickActions
    {
        public const string Capture = "capture", Pin = "pin", EditFile = "editFile", PinFile = "pinFile", Clip = "clip", Folder = "folder", Settings = "settings";
        public static readonly string[] All = { Capture, Modes.Rect, Modes.Window, Modes.Full, Modes.Free, Pin, EditFile, PinFile, Clip, Folder, Settings };
        /// <summary>簡易パネルは横に 4 つ並ぶので、クリップ参考が 2 段目になる</summary>
        public static readonly string[] Defaults = { Capture, Pin, Folder, Settings, Clip };
        /// <summary>前の版の既定。変えていない人は新しい既定に移す（<see cref="AppSettings.Normalize"/>）</summary>
        public static readonly string[] OldDefaults = { Modes.Rect, Modes.Window, Modes.Full, Pin, Clip, EditFile, Folder, Settings };
    }
}
