using System;
using System.Linq;

namespace Novasnap.Model
{
    /// <summary>通知のボタン・クリックでできること。自分のコマンドは "cmd:&lt;id&gt;"</summary>
    public static class ToastActions
    {
        public const string Close = "close", Folder = "folder", Edit = "edit", Open = "open", Copy = "copy",
            CopyPath = "copypath", Pin = "pin", Ocr = "ocr", Delete = "delete", None = "none";
        /// <summary>ボタンにできるもの（設定の一覧の順）</summary>
        public static readonly string[] Buttons = { Close, Folder, Edit, Open, Copy, CopyPath, Pin, Ocr, Delete };
        /// <summary>クリックに割り当てられるもの。消すのは、押し間違いを避けて入れない</summary>
        public static readonly string[] Clicks = { Folder, Open, Edit, Copy, CopyPath, Pin, Ocr, Close, None };
        public static readonly string[] DefaultButtons = { Close, Folder, Edit };

        public const string CommandPrefix = "cmd:";
        public static string Command(string id) => CommandPrefix + id;
        public static string? CommandId(string? action) =>
            action != null && action.StartsWith(CommandPrefix, StringComparison.Ordinal) ? action[CommandPrefix.Length..] : null;
    }
}
