using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using ScreenDataCalc.Core;

namespace ScreenDataCalc.UI
{
    /// <summary>
    /// 入力欄・プレビューで文字を選んでコピー・切り取りした時の処理を <see cref="ClipboardIo"/> に通す。
    /// WPF が持っている処理は、コピーを見張るソフトがいると画面ごと固まる
    /// </summary>
    public static class CopyHook
    {
        private static Action? _failed;

        /// <summary>アプリの起動時に 1 回呼ぶ。failed はコピーできなかった時の知らせ</summary>
        public static void Attach(Action failed)
        {
            _failed = failed;
            var h = new ExecutedRoutedEventHandler(OnCopy);
            EventManager.RegisterClassHandler(typeof(TextBoxBase), CommandManager.PreviewExecutedEvent, h);
            EventManager.RegisterClassHandler(typeof(FlowDocumentScrollViewer), CommandManager.PreviewExecutedEvent, h);
        }

        private static async void OnCopy(object sender, ExecutedRoutedEventArgs e)
        {
            bool cut = e.Command == ApplicationCommands.Cut;
            if (e.Handled || !cut && e.Command != ApplicationCommands.Copy) return;
            var box = sender as TextBox;
            if (cut && box is not { IsReadOnly: false }) return;
            var sel = sender switch { RichTextBox r => r.Selection, FlowDocumentScrollViewer v => v.Selection, _ => null };
            var text = box?.SelectedText ?? sel?.Text;
            if (string.IsNullOrEmpty(text)) return;
            e.Handled = true;
            bool ok = await ClipboardIo.SetAsync(text, Rtf(sel));
            if (!ok) _failed?.Invoke();
            else if (cut && box!.SelectedText == text) box.SelectedText = "";
        }

        private static byte[]? Rtf(TextSelection? sel)
        {
            if (sel == null) return null;
            try
            {
                using var ms = new MemoryStream();
                sel.Save(ms, DataFormats.Rtf);
                ms.WriteByte(0);
                return ms.ToArray();
            }
            catch (Exception) { return null; }
        }
    }
}
