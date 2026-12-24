using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>
    /// 自由な色を選ぶパネル: 彩度×明度の四角・色相・#RRGGBB・今の色・最近使った色。
    /// グラデーションと見本は画像に書く色そのものなので、テーマの色は使わない
    /// </summary>
    internal sealed class ColorPicker : Border
    {
        private const double InnerWidth = 216;

        private readonly SvSquare _square;
        private readonly Slider _hue;
        private readonly TextBox _hexBox;
        private readonly Border _sample;
        private readonly WrapPanel _recent = new();
        private double _h, _s, _v;
        private bool _showing;

        public Color Color { get; private set; } = Colors.Black;

        /// <summary>利用者がここで色を変えた（ドラッグの途中も）</summary>
        public event Action<Color>? Picked;
        /// <summary>ここからの変化は新しいひとまとまり（元に戻す 1 回分）</summary>
        public event Action? Began;
        /// <summary>Esc / Enter（閉じる）</summary>
        public event Action? Done;

        public ColorPicker()
        {
            SetResourceReference(BackgroundProperty, "Bg1");
            SetResourceReference(BorderBrushProperty, "Line2");
            BorderThickness = new Thickness(1);
            CornerRadius = Ui.Radius("RadiusL");
            Padding = new Thickness(10);

            _square = new SvSquare(this) { Height = 140, ToolTip = Loc.T("picker.sv") };
            Ui.AutomationName(_square, Loc.T("picker.sv"));

            _hue = new Slider { Minimum = 0, Maximum = 360, SmallChange = 1, LargeChange = 15, Margin = new Thickness(0, 8, 0, 6), Background = HueBrush() };
            Ui.AutomationName(_hue, Loc.T("picker.hue"));
            _hue.ValueChanged += (_, e) => { if (!_showing) Pick(e.NewValue, _s, _v); };

            _sample = new Border { Width = 26, Height = 26, BorderThickness = new Thickness(1), CornerRadius = Ui.Radius("RadiusM") };
            _sample.SetResourceReference(BorderBrushProperty, "Line2");
            _hexBox = new TextBox { Width = 90, MaxLength = 7, Margin = new Thickness(8, 0, 0, 0) };
            _hexBox.SetResourceReference(StyleProperty, "NumBox");
            InputMethod.SetIsInputMethodEnabled(_hexBox, false);
            Ui.AutomationName(_hexBox, "#RRGGBB");
            _hexBox.TextChanged += (_, _) =>
            {
                if (_showing || !TryParseHex(_hexBox.Text, out var c)) return;
                Show(c);
                Picked?.Invoke(c);
            };
            _hexBox.LostKeyboardFocus += (_, _) => WriteHex();
            var now = new StackPanel { Orientation = Orientation.Horizontal };
            now.Children.Add(_sample);
            now.Children.Add(_hexBox);

            var caption = Ui.Text(Loc.T("picker.recent"), "Text2", 11);
            caption.Margin = new Thickness(0, 8, 0, 4);

            var panel = new StackPanel { Width = InnerWidth };
            foreach (var child in new UIElement[] { _square, _hue, now, caption, _recent }) panel.Children.Add(child);
            Child = panel;

            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
            PreviewKeyDown += (_, e) =>
            {
                // 最近使った色のボタンの Enter は、その色を選ぶ
                if (e.Key != Key.Escape && !(e.Key == Key.Enter && e.OriginalSource is not Button)) return;
                e.Handled = true;
                Done?.Invoke();
            };
            PreviewMouseLeftButtonDown += (_, _) => Began?.Invoke();
        }

        /// <summary>今の色を出す（Picked は起こさない）。同じ色なら色相と彩度はそのまま（灰色や黒でつまみが飛ばないように）</summary>
        public void Show(Color color)
        {
            if (color != Color)
            {
                (_h, _s, _v) = Hsv.FromRgb(color.R, color.G, color.B);
                Color = color;
            }
            Update();
        }

        public void ShowRecent(IEnumerable<Color> colors)
        {
            _recent.Children.Clear();
            foreach (var color in colors)
            {
                var hex = Hex(color);
                var dot = new Border { Width = 18, Height = 18, Background = Ui.Br(color), BorderThickness = new Thickness(1), CornerRadius = Ui.Radius("RadiusM") };
                dot.SetResourceReference(BorderBrushProperty, "Line2");
                var b = Ui.Btn("", style: "GhostButton", tip: hex, click: () =>
                {
                    Began?.Invoke();
                    Show(color);
                    Picked?.Invoke(color);
                });
                b.Content = dot;
                b.Width = b.Height = b.MinHeight = 24;
                b.Padding = new Thickness(0);
                b.Margin = new Thickness(0, 0, 3, 0);
                Ui.AutomationName(b, $"{Loc.T("picker.recent")} {hex}");
                _recent.Children.Add(b);
            }
            if (_recent.Children.Count == 0) _recent.Children.Add(Ui.Text(Loc.T("picker.none"), "Text2", 11));
        }

        public void FocusSquare() => _square.Focus();

        private void Pick(double h, double s, double v)
        {
            (_h, _s, _v) = (h, Math.Clamp(s, 0, 1), Math.Clamp(v, 0, 1));
            var (r, g, b) = Hsv.ToRgb(_h, _s, _v);
            Color = Color.FromRgb(r, g, b);
            Update();
            Picked?.Invoke(Color);
        }

        private void Update()
        {
            _showing = true;
            _square.InvalidateVisual();
            _hue.Value = _h;
            _sample.Background = Ui.Br(Color);
            _showing = false;
            // 打っている途中の欄は書き換えない
            if (!TryParseHex(_hexBox.Text, out var typed) || typed != Color) WriteHex();
        }

        private void WriteHex()
        {
            var was = _showing;
            _showing = true;
            _hexBox.Text = Hex(Color);
            _showing = was;
        }

        public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        /// <summary>#RRGGBB（# は無くてもよい）</summary>
        public static bool TryParseHex(string text, out Color color)
        {
            var t = text.Trim().TrimStart('#');
            bool ok = t.Length == 6 & int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v);
            color = ok ? Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v) : default;
            return ok;
        }

        /// <summary>左から右へ色相を一周するブラシ</summary>
        public static Brush HueBrush()
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            for (int i = 0; i <= 6; i++)
            {
                var (r, g, b) = Hsv.ToRgb(i * 60, 1, 1);
                brush.GradientStops.Add(new GradientStop(Color.FromRgb(r, g, b), i / 6d));
            }
            brush.Freeze();
            return brush;
        }

        /// <summary>彩度（左→右）× 明度（下→上）の四角。ドラッグと矢印（Shift で大きく）で動かす</summary>
        private sealed class SvSquare : FrameworkElement
        {
            private readonly ColorPicker _owner;

            public SvSquare(ColorPicker owner)
            {
                _owner = owner;
                Focusable = true;
                Cursor = Cursors.Cross;
                SetResourceReference(FocusVisualStyleProperty, "FocusRing");
            }

            protected override void OnRender(DrawingContext dc)
            {
                var area = new Rect(RenderSize);
                var (r, g, b) = Hsv.ToRgb(_owner._h, 1, 1);
                dc.DrawRectangle(Ui.Br(Color.FromRgb(r, g, b)), null, area);
                dc.DrawRectangle(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 0xFF, 0xFF, 0xFF), new Point(0, 0), new Point(1, 0)), null, area);
                dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, new Point(0, 0), new Point(0, 1)), null, area);
                var at = new Point(_owner._s * area.Width, (1 - _owner._v) * area.Height);
                dc.DrawEllipse(null, new Pen(Brushes.Black, 3.5), at, 6, 6);
                dc.DrawEllipse(null, new Pen(Brushes.White, 2), at, 6, 6);
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                e.Handled = true;
                Focus();
                CaptureMouse();
                At(e.GetPosition(this));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (IsMouseCaptured) At(e.GetPosition(this));
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

            private void At(Point p) => _owner.Pick(_owner._h, p.X / ActualWidth, 1 - p.Y / ActualHeight);

            protected override void OnKeyDown(KeyEventArgs e)
            {
                double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.01;
                var (ds, dv) = e.Key switch
                {
                    Key.Left => (-step, 0d),
                    Key.Right => (step, 0d),
                    Key.Up => (0d, step),
                    Key.Down => (0d, -step),
                    _ => (0d, 0d),
                };
                if (ds == 0 && dv == 0) return;
                e.Handled = true;
                _owner.Pick(_owner._h, _owner._s + ds, _owner._v + dv);
            }
        }
    }
}
