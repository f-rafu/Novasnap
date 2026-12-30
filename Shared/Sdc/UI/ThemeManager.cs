using System;
using System.Windows;
using System.Windows.Media;
using ScreenDataCalc.Model;

namespace ScreenDataCalc.UI
{
    /// <summary>
    /// 設定から色・フォントを作ってアプリ全体に当てる。
    /// アクセント色は基準の青の色相をずらして作り、ベースの色もその色相に少し寄せる。
    /// </summary>
    public static class ThemeManager
    {
        /// <summary>基準のアクセント色の色相（#5B8CFF）</summary>
        public const double BaseHue = 222;

        public const string DefaultUiFont = "BIZ UDPGothic, Yu Gothic UI, Segoe UI, Meiryo UI";
        public const string DefaultNumFont = "Cascadia Mono, Consolas, BIZ UDGothic";

        public static event Action? Changed;

        public static bool IsDark { get; private set; } = true;

        public static void Apply(AppSettings s)
        {
            var res = Application.Current.Resources;
            IsDark = s.BaseMode != "light";
            double h = Wrap(BaseHue + Math.Clamp(s.AccentHue, -180, 180));

            Color accent, hover, fg;
            if (IsDark)
            {
                accent = Hsl(h, 0.92, 0.66);
                hover = Hsl(h, 0.95, 0.74);
                Set(res, "Bg0", Hsl(h, 0.09, 0.115));
                Set(res, "Bg1", Hsl(h, 0.09, 0.145));
                Set(res, "Bg2", Hsl(h, 0.09, 0.185));
                Set(res, "Bg3", Hsl(h, 0.09, 0.235));
                Set(res, "CanvasBg", Hsl(h, 0.09, 0.095));
                Set(res, "Line", Hsl(h, 0.08, 0.22));
                Set(res, "Line2", Hsl(h, 0.08, 0.31));
                Set(res, "Text", Hsl(h, 0.15, 0.95));
                Set(res, "Text2", Hsl(h, 0.07, 0.75));
                Set(res, "Text3", Hsl(h, 0.05, 0.58));
                Set(res, "Danger", Color.FromRgb(0xFF, 0x5C, 0x6C));
                Set(res, "DangerSoft", Color.FromArgb(0x33, 0xFF, 0x5C, 0x6C));
                Set(res, "Success", Color.FromRgb(0x3D, 0xDC, 0x84));
                Set(res, "Warn", Color.FromRgb(0xFF, 0xC9, 0x4D));
            }
            else
            {
                accent = Hsl(h, 0.80, 0.50);
                hover = Hsl(h, 0.85, 0.43);
                Set(res, "Bg0", Hsl(h, 0.22, 0.955));
                Set(res, "Bg1", Hsl(h, 0.30, 0.988));
                Set(res, "Bg2", Hsl(h, 0.20, 0.93));
                Set(res, "Bg3", Hsl(h, 0.20, 0.885));
                Set(res, "CanvasBg", Hsl(h, 0.20, 0.94));
                Set(res, "Line", Hsl(h, 0.14, 0.86));
                Set(res, "Line2", Hsl(h, 0.12, 0.74));
                Set(res, "Text", Hsl(h, 0.20, 0.12));
                Set(res, "Text2", Hsl(h, 0.08, 0.30));
                Set(res, "Text3", Hsl(h, 0.06, 0.42));
                Set(res, "Danger", Color.FromRgb(0xD9, 0x30, 0x45));
                Set(res, "DangerSoft", Color.FromArgb(0x26, 0xD9, 0x30, 0x45));
                Set(res, "Success", Color.FromRgb(0x1E, 0xA0, 0x5A));
                Set(res, "Warn", Color.FromRgb(0xC7, 0x8A, 0x00));
            }
            // アクセント上の文字は、明るさで白か黒を選ぶ
            fg = Luminance(accent) > 0.45 ? Color.FromRgb(0x14, 0x14, 0x18) : Colors.White;
            Set(res, "Accent", accent);
            Set(res, "AccentHover", hover);
            Set(res, "AccentSoft", Color.FromArgb(0x33, accent.R, accent.G, accent.B));
            Set(res, "AccentFg", fg);
            res["AccentColor"] = accent;
            res["Bg0Color"] = ((SolidColorBrush)res["Bg0"]).Color;

            res["UiFont"] = Font(s.UiFont, DefaultUiFont);
            var num = Font(s.NumFont, DefaultNumFont);
            res["NumFont"] = num;
            res["MonoFont"] = num;
            res["BaseFontSize"] = Math.Clamp(s.FontSize, 10, 18);

            Changed?.Invoke();
        }

        /// <summary>ずらし量からアクセント色を出す（設定画面の見本用）</summary>
        public static Color AccentFor(int shift, bool dark) =>
            dark ? Hsl(Wrap(BaseHue + shift), 0.92, 0.66) : Hsl(Wrap(BaseHue + shift), 0.80, 0.50);

        /// <summary>色相だけでなく鮮やかさ・明るさも決めたアクセント色（設定のスライダーの見本にも使う）</summary>
        /// <param name="sat">0〜100</param>
        /// <param name="light">-20〜20</param>
        public static Color Accent(int shift, int sat, int light, bool dark)
        {
            double warm = Novasnap.Contrast.Warmth(BaseHue + shift);   // 黄色あたりは、少し暗いだけで濁る
            return Hsl(BaseHue + shift, Math.Min(1, Math.Clamp(sat, 0, 100) / 100.0 * (1 + 0.15 * warm)),
                Math.Clamp((dark ? 0.66 - 0.06 * warm : 0.48 + 0.02 * warm) + light / 100.0, 0.2, 0.9));
        }

        /// <summary><see cref="Apply"/> の後で、アクセントを鮮やかさ・明るさ込みの色に差し替える（AnyTranslate / Novasnap）</summary>
        public static void OverrideAccent(int shift, int sat, int light)
        {
            var res = Application.Current.Resources;
            var accent = Accent(shift, sat, light, IsDark);
            Set(res, "Accent", accent);
            Set(res, "AccentHover", Accent(shift, sat, light + (IsDark ? 8 : -7), IsDark));
            Set(res, "AccentSoft", Color.FromArgb(0x33, accent.R, accent.G, accent.B));
            Set(res, "AccentFg", Luminance(accent) > 0.40 ? Color.FromRgb(0x14, 0x14, 0x18) : Colors.White);
            res["AccentColor"] = accent;
        }

        private static FontFamily Font(string name, string fallback) =>
            new(string.IsNullOrWhiteSpace(name) ? fallback : name.Trim() + ", " + fallback);

        private static void Set(ResourceDictionary res, string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            res[key] = b;
        }

        private static double Wrap(double h) => ((h % 360) + 360) % 360;

        public static double Luminance(Color c)
        {
            static double L(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        }

        public static Color Hsl(double h, double s, double l)
        {
            h = Wrap(h) / 360.0;
            double r, g, b;
            if (s <= 0) r = g = b = l;
            else
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
                double p = 2 * l - q;
                r = Hue(p, q, h + 1.0 / 3);
                g = Hue(p, q, h);
                b = Hue(p, q, h - 1.0 / 3);
            }
            return Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
        }

        private static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
    }
}
