using System;
using System.IO;
using Microsoft.Win32;

namespace AnyTranslate.Sys
{
    /// <summary>
    /// Windows の起動時に自動で始める（今のユーザーだけ。管理者は要らない）。
    /// 設定ファイルには持たず、Windows の登録そのものを見る（タスク マネージャーで切られた時もずれないように）
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static class AutoStart
    {
        /// <summary>登録する名前（このファイルを使うアプリが起動時に入れる。Novasnap と共用）</summary>
        public static string Name { get; set; } = "AnyTranslate";

        /// <summary>登録の場所（テストで差し替える）</summary>
        public static string Root { get; set; } = @"Software\Microsoft\Windows\CurrentVersion";
        private static string RunKey => Root + @"\Run";
        /// <summary>タスク マネージャーの「スタートアップ アプリ」で有効・無効を切り替えた記録</summary>
        private static string ApprovedKey => Root + @"\Explorer\StartupApproved\Run";

        public static bool Enabled
        {
            get
            {
                try { return Command() != null && !BlockedByWindows(); }
                catch (Exception) { return false; }
            }
        }

        /// <summary>登録・解除。できなければ例外</summary>
        public static void Set(bool on, string exe)
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) run.SetValue(Name, $"\"{exe}\" --tray");
            else run.DeleteValue(Name, false);
            // タスク マネージャーで切った記録が残っていると、登録しても始まらない
            using var ap = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
            ap?.DeleteValue(Name, false);
        }

        /// <summary>アプリのフォルダを移した後など、登録先の exe がもう無ければ今の場所に直す</summary>
        public static void Repair(string exe)
        {
            try
            {
                if (Command() is not { } cmd || File.Exists(ExeOf(cmd))) return;
                using var run = Registry.CurrentUser.CreateSubKey(RunKey);
                run.SetValue(Name, $"\"{exe}\" --tray");
            }
            catch (Exception) { }
        }

        private static string? Command()
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            return run?.GetValue(Name) as string;
        }

        private static string ExeOf(string cmd) => cmd.StartsWith('"') ? cmd.Split('"')[1] : cmd.Split(" --")[0];

        private static bool BlockedByWindows()
        {
            using var ap = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return ap?.GetValue(Name) is byte[] { Length: > 0 } b && (b[0] & 1) != 0;   // 先頭が奇数 = 無効
        }
    }
}
