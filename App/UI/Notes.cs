using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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

        /// <summary>説明文の下に置くリンク。押すと既定のブラウザーで開く</summary>
        public static TextBlock Link(string url)
        {
            var link = new Hyperlink(new Run(url));
            link.SetResourceReference(TextElement.ForegroundProperty, "AccentInk");
            link.Click += (_, _) => Shell.OpenSite(url);
            var t = Of("");
            t.Inlines.Add(link);
            return t;
        }
    }
}
