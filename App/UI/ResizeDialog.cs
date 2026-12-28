using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>決めた大きさと形式。Mode は smooth / pixel / gap、GapColor は clear / black / white</summary>
    internal readonly record struct ResizeRequest(int Width, int Height, string Mode, int Gap, string GapColor);

    /// <summary>大きさを数値（画素か割合）で指定して、形式を選ぶ窓。Enter で決定、Esc でやめる</summary>
    internal sealed class ResizeDialog : Window
    {
        private readonly int _sourceWidth, _sourceHeight;
        private readonly TextBox _width, _height, _percent, _gapBox;
        private readonly CheckBox _keep;
        private readonly ComboBox _mode, _color;
        private readonly FrameworkElement _gapRow, _colorRow;
        private readonly TextBlock _note;
        private readonly Button _ok;
        /// <summary>欄を書き換えている間（打った扱いにしない）</summary>
        private bool _filling;

        /// <summary>窓を出して、決めた内容を返す（やめた時は null）。選んだ形式は次も使う</summary>
        public static ResizeRequest? Ask(Window owner, int width, int height)
        {
            var dialog = new ResizeDialog(width, height) { Owner = owner };
            if (dialog.ShowDialog() != true || dialog.Request() is not { } request) return null;
            var s = App.Settings;
            (s.EditorResizeMode, s.EditorGapWidth, s.EditorGapColor) = (request.Mode, request.Gap, request.GapColor);
            App.SettingsChanged();
            return request;
        }

        public ResizeDialog(int width, int height)
        {
            (_sourceWidth, _sourceHeight) = (width, height);
            var s = App.Settings;
            Look.Frame(this);
            Title = Loc.T("editor.resize");
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            _width = NumberBox(width.ToString(CultureInfo.InvariantCulture), "resize.width");
            _height = NumberBox(height.ToString(CultureInfo.InvariantCulture), "resize.height");
            _percent = NumberBox("100", "resize.percent");
            _keep = Ui.Switch(Loc.T("resize.keepRatio"), true, on => { if (on) FromWidth(); });
            _mode = Ui.Combo(new[] { ("smooth", Loc.T("resize.smooth")), ("pixel", Loc.T("resize.pixel")), ("gap", Loc.T("resize.gap")) },
                s.EditorResizeMode, _ => Check(), 200);
            _gapBox = NumberBox(s.EditorGapWidth.ToString(CultureInfo.InvariantCulture), "resize.gapWidth");
            _color = Ui.Combo(new[] { ("clear", Loc.T("resize.clear")), ("black", Loc.T("resize.black")), ("white", Loc.T("resize.white")) },
                s.EditorGapColor, _ => { }, 200);

            _width.TextChanged += (_, _) => { if (!_filling) FromWidth(); };
            _height.TextChanged += (_, _) => { if (!_filling) FromHeight(); };
            _percent.TextChanged += (_, _) => { if (!_filling) FromPercent(); };
            _gapBox.TextChanged += (_, _) => Check();

            _note = Ui.Text("", "Text2", 11.5);
            _note.TextWrapping = TextWrapping.Wrap;
            _note.MaxWidth = 290;
            _note.MinHeight = 32;
            _note.Margin = new Thickness(0, 4, 0, 8);

            _ok = Ui.Btn(Loc.T("common.ok"), style: "AccentButton", click: () => DialogResult = true);
            _ok.IsDefault = true;
            _ok.MinWidth = 84;
            var cancel = Ui.Btn(Loc.T("common.cancel"));
            cancel.IsCancel = true;
            cancel.MinWidth = 84;
            cancel.Margin = new Thickness(0, 0, 6, 0);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(cancel);
            buttons.Children.Add(_ok);

            var panel = new StackPanel { Margin = new Thickness(16, 14, 16, 14), Width = 300 };
            panel.Children.Add(Ui.Field(Loc.T("resize.width"), Unit(_width, "px")));
            panel.Children.Add(Ui.Field(Loc.T("resize.height"), Unit(_height, "px")));
            panel.Children.Add(Ui.Field(Loc.T("resize.percent"), Unit(_percent, "%")));
            _keep.Margin = new Thickness(0, 2, 0, 10);
            panel.Children.Add(_keep);
            panel.Children.Add(Ui.Field(Loc.T("resize.method"), _mode));
            panel.Children.Add(_gapRow = Ui.Field(Loc.T("resize.gapWidth"), Unit(_gapBox, "px")));
            panel.Children.Add(_colorRow = Ui.Field(Loc.T("resize.gapColor"), _color));
            panel.Children.Add(_note);
            panel.Children.Add(buttons);
            Content = panel;

            Loaded += (_, _) =>
            {
                Keyboard.Focus(_width);
                _width.SelectAll();
            };
            Check();
        }

        private static TextBox NumberBox(string value, string labelKey)
        {
            var box = new TextBox { Text = value, Width = 90, HorizontalContentAlignment = HorizontalAlignment.Right };
            box.SetResourceReference(StyleProperty, "NumBox");
            Ui.AutomationName(box, Loc.T(labelKey));
            // Tab で入った時は、そのまま打ち替えられるように
            box.GotKeyboardFocus += (_, _) => box.SelectAll();
            return box;
        }

        private static UIElement Unit(TextBox box, string unit)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(box);
            var text = Ui.Text(unit, "Text2", 11.5);
            text.Margin = new Thickness(6, 0, 0, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            return row;
        }

        private static bool Read(TextBox box, out double value) =>
            double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) && value > 0;

        private void Fill(TextBox box, double value)
        {
            _filling = true;
            box.Text = value.ToString("0.##", CultureInfo.CurrentCulture);
            _filling = false;
        }

        private void FromWidth()
        {
            if (Read(_width, out var w))
            {
                if (_keep.IsChecked == true) Fill(_height, Math.Max(1, Math.Round(w * _sourceHeight / _sourceWidth)));
                Fill(_percent, w * 100 / _sourceWidth);
            }
            Check();
        }

        private void FromHeight()
        {
            if (Read(_height, out var h) && _keep.IsChecked == true)
            {
                Fill(_width, Math.Max(1, Math.Round(h * _sourceWidth / _sourceHeight)));
                Fill(_percent, h * 100 / _sourceHeight);
            }
            Check();
        }

        private void FromPercent()
        {
            if (Read(_percent, out var p))
            {
                Fill(_width, Math.Max(1, Math.Round(_sourceWidth * p / 100)));
                Fill(_height, Math.Max(1, Math.Round(_sourceHeight * p / 100)));
            }
            Check();
        }

        private string Mode => (string)((ComboBoxItem)_mode.SelectedItem).Tag;

        /// <summary>今の欄の内容。数値でない・大きすぎる時は null</summary>
        private ResizeRequest? Request()
        {
            if (!Read(_width, out var w) || !Read(_height, out var h) || w < 1 || h < 1 || w > PixelScale.MaxSide || h > PixelScale.MaxSide) return null;
            int width = (int)Math.Round(w), height = (int)Math.Round(h);
            int gap = int.TryParse(_gapBox.Text.Trim(), out var g) ? Math.Clamp(g, 1, 64) : 1;
            if (Mode == "gap")
            {
                // どの画素も同じ大きさになる長さに寄せる
                width = PixelScale.Gapped(_sourceWidth, width, gap);
                height = PixelScale.Gapped(_sourceHeight, height, gap);
            }
            if (width > PixelScale.MaxSide || height > PixelScale.MaxSide || (long)width * height > PixelScale.MaxPixels) return null;
            return new ResizeRequest(width, height, Mode, gap, (string)((ComboBoxItem)_color.SelectedItem).Tag);
        }

        private void Check()
        {
            // 組み立ての途中（欄がそろう前）は何もしない
            if (_ok == null) return;
            var gap = Mode == "gap" ? Visibility.Visible : Visibility.Collapsed;
            _gapRow.Visibility = _colorRow.Visibility = gap;
            var request = Request();
            _ok.IsEnabled = request != null;
            bool number = Read(_width, out var w) && Read(_height, out var h) && w >= 1 && h >= 1;
            _note.Text = request is { } r ? Loc.T("resize.result", r.Width, r.Height) : Loc.T(number ? "resize.tooBig" : "resize.invalid");
        }
    }
}
