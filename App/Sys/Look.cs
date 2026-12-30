using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Novasnap.Model;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;
using Sdc = ScreenDataCalc.Model.AppSettings;

namespace Novasnap.Sys
{
    /// <summary>設定から見た目を当てる（色の作り方は SDC の ThemeManager）</summary>
    public static class Look
    {
        /// <summary>言語に合わせた既定のフォント（同じ漢字でも字の形が変わるため）</summary>
        private static string FontFor(string code) => code.ToLowerInvariant() switch
        {
            "zh-cn" => "Microsoft YaHei UI",
            "zh-tw" => "Microsoft JhengHei UI",
            "ko" => "Malgun Gothic",
            _ => "",   // 日本語・英語は ThemeManager.DefaultUiFont
        };

        private static AppSettings? _tint;

        // どの窓よりも先に登録して、タイトルバーが色を読む前に塗り替える
        static Look() => ThemeManager.Changed += Tint;

        /// <summary>背景と線の色に、アクセント色を少し混ぜる（鮮やかさ 0 なら無彩色）</summary>
        private static void Tint()
        {
            if (_tint is not { } s) return;
            var res = Application.Current.Resources;
            double hue = ThemeManager.BaseHue + s.AccentHue;
            // 黄色あたりの地は、色を混ぜるほど泥の色に寄るので控える
            double k = s.AccentSat / 100.0 * (1 - 0.5 * Contrast.Warmth(hue));
            void Set(string key, double sat, double light)
            {
                var brush = new SolidColorBrush(ThemeManager.Hsl(hue, sat * k, light));
                brush.Freeze();
                res[key] = brush;
            }
            if (ThemeManager.IsDark)
            {
                Set("Bg0", 0.20, 0.115);
                Set("Bg1", 0.19, 0.150);
                Set("Bg2", 0.18, 0.195);
                Set("Bg3", 0.20, 0.255);
                Set("CanvasBg", 0.16, 0.095);
                Set("Line", 0.17, 0.240);
                Set("Line2", 0.18, 0.345);
            }
            else
            {
                Set("Bg0", 0.40, 0.945);
                Set("Bg1", 0.47, 0.982);
                Set("Bg2", 0.35, 0.915);
                Set("Bg3", 0.34, 0.865);
                Set("CanvasBg", 0.33, 0.930);
                Set("Line", 0.27, 0.840);
                Set("Line2", 0.23, 0.720);
            }
            res["Bg0Color"] = ((SolidColorBrush)res["Bg0"]).Color;
            Surfaces();
        }

        /// <summary>
        /// 設定画面のまとまり（CardBg）と上の帯・タブ（BarBg）の地の色。まとまりは背景画像がある時だけ地を敷く。
        /// 背景画像がある時は透かして、下の画像が見えるようにする
        /// </summary>
        public static void Surfaces()
        {
            if (_tint is not { } s) return;
            var res = Application.Current.Resources;
            bool image = s.PanelImage.Length > 0 && s.PanelImageOpacity > 0;
            void Set(string key, string from, byte alpha)
            {
                var c = ((SolidColorBrush)res[from]).Color;
                var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
                brush.Freeze();
                res[key] = brush;
            }
            Set("CardBg", "Bg1", image ? (byte)0xB4 : (byte)0x00);
            Set("BarBg", "Bg0", image ? (byte)0x99 : (byte)0x00);
        }

        public static void Apply(AppSettings s)
        {
            _tint = s;
            ThemeManager.Apply(new Sdc
            {
                UiFont = string.IsNullOrWhiteSpace(s.UiFont) ? FontFor(Loc.Code) : s.UiFont,
                FontSize = s.FontSize, BaseMode = s.BaseMode, AccentHue = s.AccentHue,
            });
            ThemeManager.OverrideAccent(s.AccentHue, s.AccentSat, s.AccentLight);
            Ink();
        }

        /// <summary>
        /// 地の上に直接描くアクセント色（リンク・縁・印）。黄色などは、そのままだと白い地で読めないので濃くする。
        /// 塗り（ボタン・スイッチの地）は Accent のまま
        /// </summary>
        private static void Ink()
        {
            var res = Application.Current.Resources;
            var accent = ((SolidColorBrush)res["Accent"]).Color;
            var bg = ((SolidColorBrush)res["Bg2"]).Color;
            void Set(string key, double ratio)
            {
                var (r, g, b) = Contrast.Readable((accent.R, accent.G, accent.B), (bg.R, bg.G, bg.B), ratio);
                var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
                brush.Freeze();
                res[key] = brush;
            }
            Set("AccentInk", 4.5);    // 字
            Set("AccentEdge", 2.4);   // 縁・印
            // 暗い地に黄色を薄く重ねると濁るので、もっと薄くする
            if (ThemeManager.IsDark && Contrast.Warmth(ThemeManager.BaseHue + (_tint?.AccentHue ?? 0)) > 0.3)
            {
                var soft = new SolidColorBrush(Color.FromArgb(0x1C, accent.R, accent.G, accent.B));
                soft.Freeze();
                res["AccentSoft"] = soft;
            }
        }

        /// <summary>字を画素に合わせて描く（小さい字がにじまないように）。窓ごとに指定する</summary>
        public static void Crisp(Window w)
        {
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
        }

        /// <summary>普通の窓の共通の見た目（背景・文字・タイトルバー・アイコン）。テーマが変われば追いかける</summary>
        public static void Frame(Window w)
        {
            w.SetResourceReference(Window.BackgroundProperty, "Bg0");
            w.SetResourceReference(Window.ForegroundProperty, "Text");
            w.SetResourceReference(Window.FontFamilyProperty, "UiFont");
            w.SetResourceReference(Window.FontSizeProperty, "BaseFontSize");
            w.UseLayoutRounding = true;
            w.SnapsToDevicePixels = true;
            Crisp(w);
            Language(w);
            void Bar()
            {
                var h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero) return;
                int dark = ThemeManager.IsDark ? 1 : 0;
                Native.DwmSetWindowAttribute(h, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                var bg = Ui.ThemeColor("Bg0", Colors.Black);
                int c = bg.R | bg.G << 8 | bg.B << 16;
                Native.DwmSetWindowAttribute(h, Native.DWMWA_CAPTION_COLOR, ref c, sizeof(int));
                var fg = Ui.ThemeColor("Text", Colors.White);
                int t = fg.R | fg.G << 8 | fg.B << 16;
                Native.DwmSetWindowAttribute(h, 36 /* DWMWA_TEXT_COLOR */, ref t, sizeof(int));
            }
            w.SourceInitialized += (_, _) => { Bar(); AnyTranslate.Sys.AppIcon.Apply(w); };
            ThemeManager.Changed += Bar;
            w.Closed += (_, _) => ThemeManager.Changed -= Bar;
        }

        /// <summary>中国語・韓国語などで、字の形を言語に合わせる</summary>
        public static void Language(FrameworkElement e)
        {
            try { e.Language = XmlLanguage.GetLanguage(Loc.Code); }
            catch (ArgumentException) { }
        }
    }
}
