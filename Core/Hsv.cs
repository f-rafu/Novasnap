using System;

namespace Novasnap
{
    /// <summary>HSV（色相 0〜360・彩度 0〜1・明度 0〜1）と RGB の行き来（カラーパネル用）</summary>
    public static class Hsv
    {
        public static (byte R, byte G, byte B) ToRgb(double h, double s, double v)
        {
            h = (h % 360 + 360) % 360;
            s = Math.Clamp(s, 0, 1);
            v = Math.Clamp(v, 0, 1);
            double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
            var (r, g, b) = (int)(h / 60) switch
            {
                0 => (c, x, 0d),
                1 => (x, c, 0d),
                2 => (0d, c, x),
                3 => (0d, x, c),
                4 => (x, 0d, c),
                _ => (c, 0d, x),
            };
            byte Level(double n) => (byte)Math.Round((n + m) * 255);
            return (Level(r), Level(g), Level(b));
        }

        /// <summary>灰色は色相 0、黒は彩度 0</summary>
        public static (double H, double S, double V) FromRgb(byte r, byte g, byte b)
        {
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double d = max - min, h = 0;
            if (d > 0)
            {
                if (max == r) h = (g - b) / d;
                else if (max == g) h = (b - r) / d + 2;
                else h = (r - g) / d + 4;
                h = (h * 60 + 360) % 360;
            }
            return (h, max == 0 ? 0 : d / max, max / 255d);
        }
    }
}
