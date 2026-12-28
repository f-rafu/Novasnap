using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Novasnap.Sys
{
    /// <summary>
    /// 画像ファイルの右クリックメニューの「Novasnap」（中に「編集」「参考表示」）と、「プログラムから開く」（編集）への登録（今のユーザーだけ。管理者は要らない）
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static class ShellMenu
    {
        /// <summary>登録の場所（テストで差し替える）</summary>
        public static string Root { get; set; } = @"Software\Classes";
        private const string Name = "Novasnap";
        private static string Shell => Root + @"\SystemFileAssociations\image\shell\";
        private static string MenuKey => Shell + Name;
        /// <summary>前の版の、並びに 2 つ出していた項目</summary>
        private static string[] OldKeys => new[] { Shell + "Novasnap.Edit", Shell + "Novasnap.Pin" };
        private static string AppKey => Root + @"\Applications\Novasnap.exe";
        private static readonly string[] Types = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        /// <summary>on なら登録（名前や exe の場所が変わっていたら直る）、off なら消す。できなければ例外</summary>
        public static void Sync(bool on, string exe, string editLabel, string pinLabel)
        {
            bool changed = false;
            foreach (var old in OldKeys) changed |= Delete(old);
            if (on)
            {
                var command = $"\"{exe}\" --edit \"%1\"";
                changed |= Set(MenuKey, "MUIVerb", Name);
                changed |= Set(MenuKey, "Icon", $"\"{exe}\",0");
                // 空の SubCommands で、下の shell の項目が中のメニューになる（並びはキーの名前順）
                changed |= Set(MenuKey, "SubCommands", "");
                changed |= Set(MenuKey + @"\shell\edit", "", editLabel);
                changed |= Set(MenuKey + @"\shell\edit\command", "", command);
                changed |= Set(MenuKey + @"\shell\pin", "", pinLabel);
                changed |= Set(MenuKey + @"\shell\pin\command", "", $"\"{exe}\" --pin \"%1\"");
                changed |= Set(AppKey, "FriendlyAppName", Name);
                foreach (var type in Types) changed |= Set(AppKey + @"\SupportedTypes", type, "");
                changed |= Set(AppKey + @"\shell\open\command", "", command);
            }
            else changed |= Delete(MenuKey) | Delete(AppKey);
            // エクスプローラーに知らせる（SHCNE_ASSOCCHANGED）
            if (changed) SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        private static bool Set(string key, string name, string value)
        {
            using var k = Registry.CurrentUser.CreateSubKey(key);
            if (k.GetValue(name) as string == value) return false;
            k.SetValue(name, value);
            return true;
        }

        private static bool Delete(string key)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(key))
                if (k == null) return false;
            Registry.CurrentUser.DeleteSubKeyTree(key, false);
            return true;
        }

        [DllImport("shell32.dll")] private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
