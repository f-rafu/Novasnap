using System.Windows;
using System.Windows.Controls;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>説明文。共通の注記より大きくして、横に長くなる前に折り返す</summary>
    internal static class Notes
    {
        public static TextBlock Of(string text)
        {
            var t = Ui.Note(text);
            t.SetResourceReference(TextBlock.ForegroundProperty, "Text2");   // 背景画像の上でも読める濃さ
            t.FontSize = 12.5;
            t.LineHeight = 19;
            t.MaxWidth = 460;
            t.HorizontalAlignment = HorizontalAlignment.Left;
            return t;
        }

        /// <summary>説明文の下に置くリンク（ボタンの形）。押すと既定のブラウザーで開く</summary>
        public static Button Link(string url)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = url, TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center });
            var icon = Glyphs.Make(Glyphs.Open, 12);
            icon.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(icon);
            var button = Ui.Btn("", style: "LinkButton", click: () => Shell.OpenSite(url));
            button.Content = row;
            Ui.AutomationName(button, url);
            return button;
        }
    }
}
