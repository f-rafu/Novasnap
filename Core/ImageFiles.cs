using System;
using System.IO;
using System.Linq;

namespace Novasnap
{
    /// <summary>開ける画像ファイル（右クリックメニューの登録と、設定画面へのドロップ）</summary>
    public static class ImageFiles
    {
        public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        /// <summary>渡されたパスのうち、画像ファイルの拡張子を持つもの（順番はそのまま）</summary>
        public static string[] Pick(string[]? paths) =>
            paths?.Where(p => Extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)).ToArray() ?? Array.Empty<string>();
    }
}
