using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Novasnap.Model;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>撮影中の上部メニューの見た目。撮影画面と、設定の「撮影」の見本で同じものを使う</summary>
    internal static class BarView
    {
        /// <summary>パネル内のアイコンの線（共通より少し太くして読みやすくする）</summary>
        private const double IconStroke = 1.8;

        private static AppSettings S => App.Settings;

        /// <summary>設定の項目のボタンを並べた帯（中止は常に最後）。wire は、作ったボタンに動作や状態を付ける</summary>
        public static Border Build(Action<string, ButtonBase> wire)
        {
            bool side = S.BarPosition is "left" or "right";
            var chip = Strong(typeof(ToggleButton), "ChipToggle");
            var ghost = Strong(typeof(Button), "GhostButton");
            var panel = new StackPanel { Orientation = side ? Orientation.Vertical : Orientation.Horizontal };

            void Gap()
            {
                var line = new Rectangle { Margin = side ? new Thickness(4, 6, 4, 6) : new Thickness(8, 4, 8, 4) };
                if (side) line.Height = 1; else line.Width = 1;
                line.SetResourceReference(Shape.FillProperty, "Line2");
                panel.Children.Add(line);
            }

            // まとまり（撮り方 / 切り替え / ほか）が変わる所に区切りを入れる
            int number = 1, group = -1;
            foreach (var item in S.BarItems.Append(BarActions.Close))
            {
                int g = Modes.All.Contains(item) ? 0 : item is BarActions.Snap or BarActions.Pin ? 1 : 2;
                if (group >= 0 && g != group) Gap();
                group = g;
                var button = Button(item, Modes.All.Contains(item) ? number++ : 0, chip, ghost);
                button.Margin = new Thickness(2);
                if (side) button.HorizontalAlignment = HorizontalAlignment.Stretch;
                wire(item, button);
                panel.Children.Add(button);
            }

            var bar = new Border { Child = panel, Padding = new Thickness(5), BorderThickness = new Thickness(1) };
            bar.SetResourceReference(Border.BackgroundProperty, "Bg1");
            bar.SetResourceReference(Border.BorderBrushProperty, "Line2");
            bar.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
            bar.CornerRadius = Ui.Radius("RadiusXL");
            bar.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45 };
            return bar;
        }

        /// <summary>
        /// パネル用の濃いスタイル: 元の見た目のまま、文字を Text・少し太めにする。
        /// スタイルで当てるので、選択中などのトリガーはそのまま効く
        /// </summary>
        private static Style Strong(Type type, string basedOn)
        {
            var style = new Style(type, Ui.Res<Style>(basedOn));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Text")));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Medium));
            return style;
        }

        /// <summary>ボタン 1 つ。number は撮り方の数字キー</summary>
        private static ButtonBase Button(string item, int number, Style chip, Style ghost)
        {
            var (glyph, label, tip, key) = item switch
            {
                BarActions.Snap => (Glyphs.Snap, Loc.T("bar.snap"), Loc.T("bar.snapTip"), "S"),
                BarActions.Pin => (Glyphs.Pin, Loc.T("bar.pin"), Loc.T("bar.pinTip"), "P / Shift"),
                BarActions.Hide => (Glyphs.Hide, Loc.T("bar.hide"), Loc.T("bar.hideTip"), "H"),
                BarActions.Folder => (Glyphs.Folder, Loc.T("bar.folder"), Loc.T("bar.folderTip"), ""),
                BarActions.Settings => (Glyphs.Settings, Loc.T("bar.settings"), Loc.T("bar.settingsTip"), ""),
                BarActions.Clip => (Glyphs.Clipboard, Loc.T("bar.clip"), Loc.T("bar.clipTip"), ""),
                BarActions.Close => (Glyphs.Close, "", Loc.T("bar.close"), "Esc"),
                _ => (Glyphs.OfMode(item), Loc.T("mode." + item), $"{Loc.T("mode." + item)}（{number}）", number.ToString()),
            };
            bool toggle = Modes.All.Contains(item) || item is BarActions.Snap or BarActions.Pin;
            ButtonBase b = toggle ? new ToggleButton { Style = chip } : new Button { Style = ghost };
            b.MinWidth = 40;
            b.MinHeight = S.BarKeys ? 46 : 34;
            b.Padding = new Thickness(8, 3, 8, 3);
            b.ToolTip = tip;

            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, MinHeight = 18 };
            line.Children.Add(Glyphs.Make(glyph, 16, stroke: IconStroke));
            if (S.BarLabels && label.Length > 0)
                line.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            if (!S.BarKeys) b.Content = line;
            else
            {
                var stack = new StackPanel();
                stack.Children.Add(line);
                // キーの無いボタンも同じ高さにして、アイコンの位置を揃える
                stack.Children.Add(new TextBlock
                {
                    Text = key.Length > 0 ? key : " ", FontSize = 9.5, Opacity = 0.65, Margin = new Thickness(0, 3, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                });
                b.Content = stack;
            }
            Ui.AutomationName(b, label.Length > 0 ? label : tip);
            return b;
        }
    }
}
