using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>落とした画像を、編集するか参考表示するかを選ぶ窓。Tab / 矢印で移って Enter で決定、Esc でやめる</summary>
    internal sealed class DropDialog : Window
    {
        private bool _pin;

        /// <summary>窓を出して、参考表示なら true、編集なら false（やめた時は null）</summary>
        public static bool? Ask(Window owner, IReadOnlyList<string> files)
        {
            var dialog = new DropDialog(files) { Owner = owner };
            return dialog.ShowDialog() == true ? dialog._pin : null;
        }

        public DropDialog(IReadOnlyList<string> files)
        {
            Look.Frame(this);
            Title = Loc.T("drop.title");
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var name = Ui.Text(files.Count == 1 ? Path.GetFileName(files[0]) : Loc.T("drop.count", files.Count), "Text2", 12);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = string.Join("\n", files);
            name.Margin = new Thickness(0, 0, 0, 10);

            var edit = Choice(Glyphs.Pen, Loc.T("pin.edit"), "AccentButton", pin: false);
            edit.IsDefault = true;
            var pin = Choice(Glyphs.Pin, Loc.T("bar.pin"), "", pin: true);
            pin.Margin = new Thickness(8, 0, 0, 0);
            var choices = new StackPanel { Orientation = Orientation.Horizontal };
            choices.Children.Add(edit);
            choices.Children.Add(pin);

            var cancel = Ui.Btn(Loc.T("common.cancel"));
            cancel.IsCancel = true;
            cancel.MinWidth = 84;
            cancel.HorizontalAlignment = HorizontalAlignment.Right;
            cancel.Margin = new Thickness(0, 12, 0, 0);

            var panel = new StackPanel { Margin = new Thickness(16, 14, 16, 14), Width = 296 };
            panel.Children.Add(name);
            panel.Children.Add(choices);
            panel.Children.Add(cancel);
            Content = panel;

            Loaded += (_, _) =>
            {
                Ui.FadeIn(panel);
                Keyboard.Focus(edit);
            };
        }

        /// <summary>上にアイコン、下に名前を置いた大きいボタン</summary>
        private Button Choice(string glyph, string label, string style, bool pin)
        {
            var button = Ui.Btn("", style: style, click: () =>
            {
                _pin = pin;
                DialogResult = true;
            });
            var icon = Glyphs.Make(glyph, 28, button);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var content = new StackPanel();
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            button.Content = content;
            button.Width = 144;
            button.Height = 88;
            Ui.AutomationName(button, label);
            return button;
        }
    }
}
