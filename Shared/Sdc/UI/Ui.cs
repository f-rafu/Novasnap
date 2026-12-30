using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ScreenDataCalc.UI
{
    /// <summary>
    /// 画面を組む共通部品。色・フォントはテーマのキーで参照し、テーマを変えるとその場で変わる。
    /// </summary>
    public static class Ui
    {
        // ---- アイコン（Segoe Fluent Icons） ----
        public const string IcPlay = "", IcStop = "", IcOnce = "", IcAdd = "", IcBack = "",
            IcDelete = "", IcUp = "", IcDown = "", IcPick = "", IcTest = "", IcCopy = "",
            IcFolder = "", IcEye = "", IcReset = "", IcPin = "", IcSend = "", IcCamera = "",
            IcRead = "", IcCalc = "", IcOut = "", IcVar = "", IcGear = "", IcDup = "",
            IcWarn = "", IcClose = "";

        // ---- 色・リソースの小物（ブロックの描画用） ----
        public static SolidColorBrush Br(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush Br(string hex) => Br((Color)ColorConverter.ConvertFromString(hex));

        /// <summary>明るさを f 倍にする（1 より小さいと暗く）</summary>
        public static Color Shade(Color c, double f)
        {
            byte S(byte v) => (byte)Math.Clamp(v * f, 0, 255);
            return Color.FromArgb(c.A, S(c.R), S(c.G), S(c.B));
        }

        public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        public static T Res<T>(string key) where T : class => (T)Application.Current.FindResource(key);

        public static Brush B(string key) => Res<Brush>(key);

        public static CornerRadius Radius(string key) => Application.Current.TryFindResource(key) is CornerRadius r ? r : new CornerRadius(4);

        /// <summary>テーマのブラシの色（なければ fallback）</summary>
        public static Color ThemeColor(string key, Color fallback) =>
            Application.Current.TryFindResource(key) is SolidColorBrush b ? b.Color : fallback;

        public static void Fg(FrameworkElement e, string key)
        {
            switch (e)
            {
                case TextBlock t: t.SetResourceReference(TextBlock.ForegroundProperty, key); break;
                case Control c: c.SetResourceReference(Control.ForegroundProperty, key); break;
            }
        }

        public static TextBlock Text(string text, string fg = "Text", double size = 0, bool bold = false, bool num = false)
        {
            var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, fg);
            if (size > 0) t.FontSize = size;
            if (bold) t.FontWeight = FontWeights.SemiBold;
            if (num) t.SetResourceReference(TextBlock.FontFamilyProperty, "NumFont");
            return t;
        }

        public static TextBlock Note(string text)
        {
            var t = Text(text, "Text3", 11);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.None;
            t.Margin = new Thickness(0, 2, 0, 6);
            return t;
        }

        public static TextBlock Icon(string glyph, double size = 13, string fg = "Text2")
        {
            var t = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            t.SetResourceReference(TextBlock.ForegroundProperty, fg);
            return t;
        }

        public static Button Btn(string text, string? glyph = null, string style = "", string? tip = null, Action? click = null)
        {
            var b = new Button { ToolTip = tip };
            if (style.Length > 0) b.SetResourceReference(FrameworkElement.StyleProperty, style);
            if (glyph == null) b.Content = text;
            else
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = Icon(glyph, 12, "Text");
                ic.Foreground = null;
                ic.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
                sp.Children.Add(ic);
                if (text.Length > 0) sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                b.Content = sp;
            }
            if (click != null) b.Click += (_, _) => click();
            return b;
        }

        public static Button IconBtn(string glyph, string tip, Action click)
        {
            var b = new Button { Content = glyph, ToolTip = tip };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            AutomationName(b, tip);
            b.Click += (_, _) => click();
            return b;
        }

        public static void AutomationName(DependencyObject d, string name) =>
            System.Windows.Automation.AutomationProperties.SetName(d, name);

        public static TextBox Box(string value, Action<string> changed, bool num = false, bool multi = false, string? tip = null)
        {
            var t = new TextBox { Text = value, ToolTip = tip };
            if (num) t.SetResourceReference(FrameworkElement.StyleProperty, "NumBox");
            if (multi)
            {
                t.AcceptsReturn = true;
                t.TextWrapping = TextWrapping.Wrap;
                t.MinHeight = 52;
                t.VerticalContentAlignment = VerticalAlignment.Top;
                t.MaxHeight = 160;
            }
            t.TextChanged += (_, _) => changed(t.Text);
            return t;
        }

        /// <summary>整数の入力欄（↑↓ で増減、Shift で 10 ずつ）</summary>
        public static TextBox IntBox(int value, Action<int> changed, int min = int.MinValue, int max = int.MaxValue, double width = 56)
        {
            var t = Box(value.ToString(), _ => { }, num: true);
            t.Width = width;
            t.HorizontalContentAlignment = HorizontalAlignment.Right;
            t.TextChanged += (_, _) => { if (int.TryParse(t.Text, out var v)) changed(Math.Clamp(v, min, max)); };
            t.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Up && e.Key != Key.Down) return;
                int.TryParse(t.Text, out var v);
                int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
                v = Math.Clamp(v + (e.Key == Key.Up ? step : -step), min, max);
                t.Text = v.ToString();
                t.CaretIndex = t.Text.Length;
                e.Handled = true;
            };
            return t;
        }

        public static TextBox DoubleBox(double value, Action<double> changed, double width = 56)
        {
            var t = Box(value.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => { }, num: true);
            t.Width = width;
            t.HorizontalContentAlignment = HorizontalAlignment.Right;
            t.TextChanged += (_, _) =>
            {
                if (double.TryParse(t.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) changed(v);
            };
            return t;
        }

        public static ComboBox Combo(IEnumerable<(string Key, string Label)> items, string selected, Action<string> changed, double width = double.NaN)
        {
            var c = new ComboBox { Width = width };
            foreach (var (k, l) in items) c.Items.Add(new ComboBoxItem { Content = l, Tag = k });
            c.SelectedItem = c.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected) ?? (c.Items.Count > 0 ? c.Items[0] : null);
            c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem i) changed((string)i.Tag); };
            return c;
        }

        public static CheckBox Switch(string label, bool value, Action<bool> changed)
        {
            var c = new CheckBox { Content = label.Length > 0 ? label : null, IsChecked = value };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            c.Checked += (_, _) => changed(true);
            c.Unchecked += (_, _) => changed(false);
            if (label.Length > 0) AutomationName(c, label);
            return c;
        }

        /// <summary>見出し＋入力の 1 行</summary>
        public static FrameworkElement Field(string label, UIElement control, string? tip = null)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var l = new TextBlock { Text = label, ToolTip = tip, TextWrapping = TextWrapping.Wrap };
            l.SetResourceReference(FrameworkElement.StyleProperty, "Label");
            g.Children.Add(l);
            Grid.SetColumn((UIElement)control, 1);
            g.Children.Add(control);
            if (control is DependencyObject d) AutomationName(d, label);
            return g;
        }

        /// <summary>横に並べる</summary>
        public static StackPanel Row(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] is FrameworkElement fe && i > 0 && fe.Margin == default) fe.Margin = new Thickness(6, 0, 0, 0);
                sp.Children.Add(items[i]);
            }
            return sp;
        }

        public static TextBlock Section(string title)
        {
            var t = Text(title, "Text3", 11, bold: true);
            t.Margin = new Thickness(0, 10, 0, 6);
            return t;
        }

        public static Border Card(UIElement child, Thickness? margin = null)
        {
            var b = new Border { Child = child, Margin = margin ?? new Thickness(0, 0, 0, 8) };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Card");
            return b;
        }

        /// <summary>出てくる時の動き（少し下から、ふわっと）</summary>
        public static void FadeIn(FrameworkElement e, double dy = 6)
        {
            var tt = new TranslateTransform(0, dy);
            e.RenderTransform = tt;
            e.Opacity = 0;
            var dur = TimeSpan.FromMilliseconds(160);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, dur) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dur) { EasingFunction = ease });
        }

        /// <summary>できない操作の合図（横に小さく揺らす）</summary>
        public static void Shake(FrameworkElement e)
        {
            var tt = e.RenderTransform as TranslateTransform ?? new TranslateTransform();
            e.RenderTransform = tt;
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(260) };
            foreach (var (t, v) in new[] { (0, 0.0), (50, -4.0), (110, 4.0), (170, -2.0), (260, 0.0) })
                a.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t))));
            tt.BeginAnimation(TranslateTransform.XProperty, a);
        }

        /// <summary>値が変わった合図（アクセント色でふっと光る）</summary>
        public static void Pulse(TextBlock t)
        {
            var a = new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(260));
            t.BeginAnimation(UIElement.OpacityProperty, a);
        }

        public static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
        {
            while (d != null)
            {
                if (d is T t) return t;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        public static Color ParseColor(string? hex, Color fallback)
        {
            try { return string.IsNullOrWhiteSpace(hex) ? fallback : (Color)ColorConverter.ConvertFromString(hex.Trim()); }
            catch { return fallback; }
        }
    }
}
