using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Novasnap.Sys
{
    /// <summary>コマンドのプログラムのアイコン（画面で見分けやすくする）</summary>
    public static class ProgramIcon
    {
        private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>アイコン。プログラムが見つからなければ null</summary>
        public static ImageSource? Of(string program)
        {
            if (Resolve(program) is not { } path) return null;
            if (Cache.TryGetValue(path, out var cached)) return cached;
            ImageSource? image = null;
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                }
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { App.Log(e); }
            return Cache[path] = image;
        }

        /// <summary>プログラムの場所。名前だけなら、Windows のフォルダと PATH から探す。ネットワークの場所は見に行かない</summary>
        private static string? Resolve(string program)
        {
            var p = Environment.ExpandEnvironmentVariables(program.Trim().Trim('"'));
            if (p.Length == 0 || p.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            if (Path.IsPathFullyQualified(p)) return File.Exists(p) ? p : null;
            if (p.IndexOfAny(new[] { '\\', '/' }) >= 0) return null;
            if (!Path.HasExtension(p)) p += ".exe";
            var folders = new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) }
                .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
            return folders.Where(f => !f.StartsWith(@"\\", StringComparison.Ordinal) && Path.IsPathFullyQualified(f))
                .Select(f => Path.Combine(f, p)).FirstOrDefault(File.Exists);
        }
    }
}
