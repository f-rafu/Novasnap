using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace ScreenDataCalc.Core
{
    /// <summary>画面の色・文字の読み取り</summary>
    public static class ScreenReader
    {
        [ThreadStatic] private static Bitmap? _pixel;

        public static Color GetPixel(int x, int y)
        {
            _pixel ??= new Bitmap(1, 1, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(_pixel))
                g.CopyFromScreen(x, y, 0, 0, new Size(1, 1), CopyPixelOperation.SourceCopy);
            return _pixel.GetPixel(0, 0);
        }

        public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        public static bool TryParseHex(string? s, out Color c)
        {
            c = Color.Black;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().TrimStart('#');
            if (s.Length == 3) s = string.Concat(s.Select(ch => new string(ch, 2)));
            if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v)) return false;
            c = Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
            return true;
        }

        /// <summary>色の差（RGB各成分の差の最大値 0〜255）</summary>
        public static int ColorDistance(Color a, Color b) =>
            Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

        public static Bitmap Capture(Rectangle r)
        {
            r.Width = Math.Max(1, r.Width);
            r.Height = Math.Max(1, r.Height);
            var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
            return bmp;
        }

        /// <summary>範囲の色（平均・一番多い色・指定の色の割合）</summary>
        public static AreaColor ReadArea(Rectangle region, Color target, int tolerance)
        {
            using var bmp = Capture(region);
            return ImageFilters.Analyze(bmp, target, tolerance);
        }
    }
}
