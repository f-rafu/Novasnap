using System;

namespace Novasnap
{
    /// <summary>色の読みやすさ（WCAG のコントラスト比）。黄色などのアクセント色を、地の上で読める濃さに直す</summary>
    public static class Contrast
    {
        public static double Ratio((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>
        /// <paramref name="color"/> が地 <paramref name="background"/> に対して <paramref name="ratio"/> 以上になるまで、
        /// 明るい地では黒に、暗い地では白に寄せる。足りていれば変えない
        /// </summary>
        public static (byte R, byte G, byte B) Readable((byte R, byte G, byte B) color, (byte R, byte G, byte B) background, double ratio)
        {
            var black = ((byte)0, (byte)0, (byte)0);
            var white = ((byte)255, (byte)255, (byte)255);
            var to = Ratio(black, background) > Ratio(white, background) ? black : white;
            for (int i = 0; i <= 50; i++)
            {
                var c = Mix(color, to, i / 50.0);
                if (Ratio(c, background) >= ratio) return c;
            }
            return to;
        }

        private static (byte R, byte G, byte B) Mix((byte R, byte G, byte B) a, (byte R, byte G, byte B) b, double t)
        {
            byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return (M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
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
