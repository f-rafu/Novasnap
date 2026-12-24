using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Novasnap.Sys
{
    /// <summary>
    /// 画像ファイルの右クリックメニューの「Novasnap（編集）」「Novasnap（参考画像）」と、「プログラムから開く」（編集）への登録（今のユーザーだけ。管理者は要らない）
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static class ShellMenu
    {
        /// <summary>登録の場所（テストで差し替える）</summary>
        public static string Root { get; set; } = @"Software\Classes";
        private static string VerbKey => Root + @"\SystemFileAssociations\image\shell\Novasnap.Edit";
        private static string PinKey => Root + @"\SystemFileAssociations\image\shell\Novasnap.Pin";
        private static string AppKey => Root + @"\Applications\Novasnap.exe";
        private static readonly string[] Types = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        /// <summary>on なら登録（名前や exe の場所が変わっていたら直る）、off なら消す。できなければ例外</summary>
        public static void Sync(bool on, string exe, string editLabel, string pinLabel)
        {
            bool changed = false;
            if (on)
            {
                var command = $"\"{exe}\" --edit \"%1\"";
                changed |= Set(VerbKey, "", editLabel);
                changed |= Set(VerbKey, "Icon", $"\"{exe}\",0");
                changed |= Set(VerbKey + @"\command", "", command);
                changed |= Set(PinKey, "", pinLabel);
                changed |= Set(PinKey, "Icon", $"\"{exe}\",0");
                changed |= Set(PinKey + @"\command", "", $"\"{exe}\" --pin \"%1\"");
                changed |= Set(AppKey, "FriendlyAppName", editLabel);
                foreach (var type in Types) changed |= Set(AppKey + @"\SupportedTypes", type, "");
                changed |= Set(AppKey + @"\shell\open\command", "", command);
            }
            else changed = Delete(VerbKey) | Delete(PinKey) | Delete(AppKey);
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
