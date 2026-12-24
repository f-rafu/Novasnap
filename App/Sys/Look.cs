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
            "ja" => "",
            _ => "Segoe UI Variable Text, Segoe UI",
        };

        public static void Apply(AppSettings s)
        {
            ThemeManager.Apply(new Sdc
            {
                UiFont = string.IsNullOrWhiteSpace(s.UiFont) ? FontFor(Loc.Code) : s.UiFont,
                FontSize = s.FontSize, BaseMode = s.BaseMode, AccentHue = s.AccentHue,
            });
            ThemeManager.OverrideAccent(s.AccentHue, s.AccentSat, s.AccentLight);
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
