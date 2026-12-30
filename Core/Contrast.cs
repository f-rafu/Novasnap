using System;

namespace Novasnap
{
    /// <summary>
    /// 色の読みやすさ（WCAG のコントラスト比）。黄色などのアクセント色を、地の上で読める濃さに直す。
    /// 黄色はそのまま暗くすると濁る（泥・くすんだ緑に見える）ので、暗くする時は色相を橙か緑へ寄せる
    /// </summary>
    public static class Contrast
    {
        public static double Ratio((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>色相が黄色にどれだけ近いか（55 度で 1、45 度離れると 0）</summary>
        public static double Warmth(double hue)
        {
            double h = ((hue % 360) + 360) % 360;
            return Math.Max(0, 1 - Math.Abs(h - 55) / 45);
        }

        /// <summary>
        /// <paramref name="color"/> が地 <paramref name="background"/> に対して <paramref name="ratio"/> 以上になるまで、
        /// 明るい地では暗く、暗い地では明るくする（鮮やかさは保つ）。足りていれば変えない
        /// </summary>
        public static (byte R, byte G, byte B) Readable((byte R, byte G, byte B) color, (byte R, byte G, byte B) background, double ratio)
        {
            if (Ratio(color, background) >= ratio) return color;
            var black = ((byte)0, (byte)0, (byte)0);
            var white = ((byte)255, (byte)255, (byte)255);
            bool darken = Ratio(black, background) > Ratio(white, background);
            var (h, s, l) = ToHsl(color);
            // 字（濃くする）は赤みの橙、縁は明るい橙へ。黄緑寄りは緑へ
            if (darken && s > 0.1 && h >= 40 && h <= 100) h = h <= 70 ? (ratio >= 4 ? 24 : 38) : 115;
            for (int i = 0; i <= 100; i++)
            {
                var c = FromHsl(h, s, darken ? l * (1 - i / 100.0) : l + (1 - l) * i / 100.0);
                if (Ratio(c, background) >= ratio) return c;
            }
            return darken ? black : white;
        }

        private static (double H, double S, double L) ToHsl((byte R, byte G, byte B) c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2, d = max - min;
            if (d == 0) return (0, 0, l);
            double s = d / (1 - Math.Abs(2 * l - 1));
            double h = max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            return ((h * 60 + 360) % 360, Math.Min(1, s), l);
        }

        private static (byte R, byte G, byte B) FromHsl(double h, double s, double l)
        {
            double a = s * Math.Min(l, 1 - l);
            byte F(int n)
            {
                double k = (n + h / 30) % 12;
                return (byte)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(k - 3, Math.Min(9 - k, 1)))));
            }
            return (F(0), F(8), F(4));
        }

        private static double Luminance((byte R, byte G, byte B) c)
        {
            static double L(byte v)
            {
                double x = v / 255.0;
                return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        }
    }
}
