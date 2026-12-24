using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Novasnap.Model;

namespace Novasnap
{
    /// <summary>保存先のフォルダとファイル名を決める</summary>
    public static class SavePaths
    {
        private const string Invalid = "<>:\"/\\|?*";
        private static readonly string[] Reserved =
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Novasnap");

        public static string Root(AppSettings s) =>
            string.IsNullOrWhiteSpace(s.SaveDir) ? DefaultRoot : Environment.ExpandEnvironmentVariables(s.SaveDir.Trim());

        /// <summary>フォルダ名・ファイル名に使える形にする（Windows の決まりで）。空になる時は fallback</summary>
        public static string Safe(string? name, string fallback, int max = 60)
        {
            var sb = new StringBuilder();
            foreach (var c in name ?? "")
                sb.Append(c < 32 || Invalid.Contains(c) ? '_' : c);
            var s = sb.ToString().Trim();
            if (s.Length > max) s = s[..(char.IsHighSurrogate(s[max - 1]) ? max - 1 : max)];
            s = s.TrimEnd('.', ' ');
            if (s.Length == 0 || s.All(c => c is '_' or '.')) return fallback;
            var stem = s.Split('.')[0].TrimEnd();
            return Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase) ? "_" + s : s;
        }

        /// <summary>月のフォルダ名。書式がおかしければ yyyy-MM</summary>
        public static string Month(string format, DateTime time)
        {
            try { return Safe(time.ToString(format, CultureInfo.InvariantCulture), time.ToString("yyyy-MM", CultureInfo.InvariantCulture)); }
            catch (FormatException) { return time.ToString("yyyy-MM", CultureInfo.InvariantCulture); }
        }

        /// <summary>保存するフォルダ。app が null なら Main 扱い</summary>
        public static string Folder(AppSettings s, DateTime time, string? app)
        {
            var month = s.MonthFolder ? Month(s.MonthFormat, time) : null;
            var main = Safe(s.MainFolder, "Main");
            var sub = s.AppFolder ? Safe(app, main) : null;
            var parts = s.FolderOrder == "app-month" ? new[] { sub, month } : new[] { month, sub };
            return parts.Where(p => p != null).Aggregate(Root(s), (dir, p) => Path.Combine(dir, p!));
        }

        /// <summary>ファイル名（拡張子なし）。{date} {time} {yyyy} {MM} {dd} {HH} {mm} {ss} {app} が使える</summary>
        public static string FileName(string pattern, DateTime time, string? app, string main = "Main")
        {
            string T(string f) => time.ToString(f, CultureInfo.InvariantCulture);
            var name = (pattern ?? "")
                .Replace("{date}", T("yyyyMMdd")).Replace("{time}", T("HHmmss"))
                .Replace("{yyyy}", T("yyyy")).Replace("{MM}", T("MM")).Replace("{dd}", T("dd"))
                .Replace("{HH}", T("HH")).Replace("{mm}", T("mm")).Replace("{ss}", T("ss"))
                .Replace("{app}", Safe(app, main, 40));
            return Safe(name, "Novasnap_" + T("yyyyMMdd_HHmmss"), 120);
        }

        /// <summary>同じ名前があれば (2) (3) … を付ける</summary>
        public static string Unique(string dir, string name, string ext, Func<string, bool>? exists = null)
        {
            exists ??= File.Exists;
            var path = Path.Combine(dir, name + "." + ext);
            for (int i = 2; exists(path); i++) path = Path.Combine(dir, $"{name} ({i}).{ext}");
            return path;
        }
    }
}
