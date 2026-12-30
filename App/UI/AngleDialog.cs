using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>角度を指定して回す窓。上の見本で向きを確かめる。欄の ↑↓ で 1°（Shift で 10°）、Enter で決定、Esc でやめる</summary>
    internal sealed class AngleDialog : Window
    {
        private readonly int _sourceWidth, _sourceHeight;
        /// <summary>書き込みがある（90° 刻みでない時は、画像と一体になる）</summary>
        private readonly bool _bake;
        private readonly TextBox _box;
        private readonly Slider _slider;
        private readonly RotateTransform _turn = new();
        private readonly TextBlock _note, _bakeNote;
        private readonly Button _ok;
        /// <summary>欄を書き換えている間（打った扱いにしない）</summary>
        private bool _filling;

        /// <summary>窓を出して、決めた角度（右回り）を返す。やめた時は null</summary>
        public static double? Ask(Window owner, BitmapSource image, bool bake)
        {
            var dialog = new AngleDialog(image, bake) { Owner = owner };
            return dialog.ShowDialog() == true ? dialog.Angle() : null;
        }

        public AngleDialog(BitmapSource image, bool bake, double angle = 0)
        {
            (_sourceWidth, _sourceHeight, _bake) = (image.PixelWidth, image.PixelHeight, bake);
            Look.Frame(this);
            Title = Loc.T("angle.title");
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var picture = new Image { Source = image, Stretch = Stretch.Fill, Width = image.PixelWidth, Height = image.PixelHeight, LayoutTransform = _turn };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            var preview = new Border
            {
                Child = new Viewbox { Child = picture, Width = 288, Height = 188 },
                Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 10), CornerRadius = Ui.Radius("RadiusM"),
            };
            preview.SetResourceReference(Border.BackgroundProperty, "Bg1");

            _box = new TextBox { Text = angle.ToString("0.##", CultureInfo.CurrentCulture), Width = 90, HorizontalContentAlignment = HorizontalAlignment.Right };
            _box.SetResourceReference(StyleProperty, "NumBox");
            Ui.AutomationName(_box, Loc.T("angle.value"));
            _box.GotKeyboardFocus += (_, _) => _box.SelectAll();
            _box.TextChanged += (_, _) => { if (!_filling) Check(); };
            _box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down)) return;
                double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
                Fill((Angle() ?? 0) + (e.Key == Key.Up ? step : -step));
                _box.SelectAll();
                e.Handled = true;
            };

            _slider = new Slider { Minimum = -180, Maximum = 180, SmallChange = 1, LargeChange = 15, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 10) };
            Ui.AutomationName(_slider, Loc.T("angle.value"));
            _slider.ValueChanged += (_, e) => { if (!_filling) Fill(e.NewValue); };

            var field = new StackPanel { Orientation = Orientation.Horizontal };
            field.Children.Add(_box);
            var unit = Ui.Text("°", "Text2", 11.5);
            unit.Margin = new Thickness(6, 0, 0, 0);
            field.Children.Add(unit);

            _note = Ui.Text("", "Text2", 11.5);
            _note.TextWrapping = TextWrapping.Wrap;
            _note.Margin = new Thickness(0, 4, 0, 0);
            _bakeNote = Ui.Text(Loc.T("angle.bake"), "Text2", 11.5);
            _bakeNote.TextWrapping = TextWrapping.Wrap;
            _bakeNote.Margin = new Thickness(0, 2, 0, 0);

            _ok = Ui.Btn(Loc.T("common.ok"), style: "AccentButton", click: () => DialogResult = true);
            _ok.IsDefault = true;
            _ok.MinWidth = 84;
            var cancel = Ui.Btn(Loc.T("common.cancel"));
            cancel.IsCancel = true;
            cancel.MinWidth = 84;
            cancel.Margin = new Thickness(0, 0, 6, 0);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            buttons.Children.Add(cancel);
            buttons.Children.Add(_ok);

            var panel = new StackPanel { Margin = new Thickness(16, 14, 16, 14), Width = 300 };
            panel.Children.Add(preview);
            panel.Children.Add(Ui.Field(Loc.T("angle.value"), field));
            panel.Children.Add(_slider);
            panel.Children.Add(_note);
            panel.Children.Add(_bakeNote);
            panel.Children.Add(buttons);
            Content = panel;

            Loaded += (_, _) =>
            {
                Keyboard.Focus(_box);
                _box.SelectAll();
            };
            Check();
        }

        /// <summary>欄の角度（-180 より大きく 180 以下）。数値でない時は null</summary>
        private double? Angle() =>
            double.TryParse(_box.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var v) && double.IsFinite(v) ? ImageTurn.Normalize(v) : null;

        private void Fill(double angle)
        {
            _filling = true;
            _box.Text = ImageTurn.Normalize(angle).ToString("0.##", CultureInfo.CurrentCulture);
            _filling = false;
            Check();
        }

        private void Check()
        {
            // 組み立ての途中（欄がそろう前）は何もしない
            if (_ok == null) return;
            var angle = Angle();
            var turn = new ImageTurn(angle ?? 0, false);
            var (w, h) = turn.Size(_sourceWidth, _sourceHeight);
            bool fits = w <= PixelScale.MaxSide && h <= PixelScale.MaxSide && (long)w * h <= PixelScale.MaxPixels;
            _turn.Angle = turn.Angle;
            _filling = true;
            _slider.Value = turn.Angle;
            _filling = false;
            _ok.IsEnabled = angle is { } a && a != 0 && fits;
            _note.Text = angle == null ? Loc.T("angle.invalid") : fits ? Loc.T("resize.result", w, h) : Loc.T("resize.tooBig");
            _bakeNote.Visibility = _bake && !turn.IsRightAngle ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
