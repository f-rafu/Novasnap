using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenDataCalc.UI;
using Shapes = System.Windows.Shapes;

namespace Novasnap.UI
{
    // 帯の下の段（色・太さ・文字の大きさ・フォント）と、その値を当てる対象
    public sealed partial class EditorWindow
    {
        /// <summary>道具のまとまり。値はこの分類ごとに覚える</summary>
        private enum Category { None, Pen, Shape, Text }

        /// <summary>書き込みの色の見本（画像の中身の色なので、テーマとは別に固定）</summary>
        private static readonly Color[] Palette =
        {
            Color.FromRgb(0xFF, 0x3B, 0x30), Color.FromRgb(0xFF, 0x95, 0x00), Color.FromRgb(0xFF, 0xCC, 0x00), Color.FromRgb(0x34, 0xC7, 0x59),
            Color.FromRgb(0x0A, 0x84, 0xFF), Color.FromRgb(0xAF, 0x52, 0xDE), Color.FromRgb(0x00, 0x00, 0x00), Color.FromRgb(0xFF, 0xFF, 0xFF),
        };

        private readonly List<(Color Color, Shapes.Ellipse Ring)> _swatches = new();

        private StyleRow _styleRow = null!;
        private FrameworkElement _colorGroup = null!, _widthGroup = null!, _sizeGroup = null!, _fontGroup = null!;
        private TextBlock _note = null!, _widthText = null!;
        private TextBox _hexBox = null!;
        private Slider _widthSlider = null!;
        private ComboBox _sizeBox = null!, _fontBox = null!;
        private Button _moreButton = null!;
        private Shapes.Ellipse _moreRing = null!, _moreDot = null!;
        private ColorPicker _picker = null!;
        private Popup _pickerPopup = null!;
        /// <summary>欄に対象の値を出している間（値を変えた扱いにしない）</summary>
        private bool _showing;
        private bool _picked;

        // ---- 対象 ----

        private static AnnotKind? KindOf(Tool tool) => tool switch
        {
            Tool.Pen => AnnotKind.Pen,
            Tool.Marker => AnnotKind.Marker,
            Tool.Line => AnnotKind.Line,
            Tool.Arrow => AnnotKind.Arrow,
            Tool.Frame => AnnotKind.Frame,
            Tool.Ellipse => AnnotKind.Ellipse,
            Tool.Box => AnnotKind.Box,
            Tool.Text => AnnotKind.Text,
            _ => null,
        };

        private static Category CategoryOf(AnnotKind kind) => kind switch
        {
            AnnotKind.Pen or AnnotKind.Marker => Category.Pen,
            AnnotKind.Text => Category.Text,
            _ => Category.Shape,
        };

        private static Category CategoryOf(Tool tool) =>
            tool == Tool.Eraser ? Category.Pen : KindOf(tool) is { } kind ? CategoryOf(kind) : Category.None;

        /// <summary>その道具でこれから書くもの（覚えている値。点はまだ無い）。書かない道具は null</summary>
        private static Annot? NewItem(Tool tool)
        {
            if (KindOf(tool) is not { } kind) return null;
            var s = App.Settings;
            var (color, width) = CategoryOf(kind) switch
            {
                Category.Pen => (s.EditorPenColor, s.EditorPenWidth),
                Category.Shape => (s.EditorShapeColor, s.EditorShapeWidth),
                _ => (s.EditorTextColor, 0),
            };
            return new Annot(kind, Ui.ParseColor(color, Palette[0]), width, ImmutableArray<Point>.Empty) { FontSize = s.EditorFontSize, Font = s.EditorFont };
        }

        /// <summary>設定の対象: 入力中の文字 > 選んでいる書き込み > 今の道具</summary>
        private Annot? Target() =>
            _box != null ? _boxAnnot : _selected >= 0 && _selected < _state.Items.Count ? _state.Items[_selected] : NewItem(_tool);

        // ---- 値を変える（次に書く時の値に覚えて、対象にも当てる。選んだだけでは覚えない） ----

        private void SetColor(Color color, bool merge = false)
        {
            if (Target() is not { } target) return;
            var s = App.Settings;
            var value = color.ToString(CultureInfo.InvariantCulture);
            switch (CategoryOf(target.Kind))
            {
                case Category.Pen: s.EditorPenColor = value; break;
                case Category.Shape: s.EditorShapeColor = value; break;
                default: s.EditorTextColor = value; break;
            }
            Restyle(a => a with { Color = color }, "color", merge);
        }

        private void SetWidth(double width)
        {
            if (Target() is not { } target) return;
            if (CategoryOf(target.Kind) == Category.Pen) App.Settings.EditorPenWidth = width;
            else App.Settings.EditorShapeWidth = width;
            Restyle(a => a with { Width = width }, "width", true);
        }

        private void SetFontSize(double size)
        {
            App.Settings.EditorFontSize = size;
            Restyle(a => a with { FontSize = size }, "size");
        }

        private void SetFont(string font)
        {
            App.Settings.EditorFont = font;
            Restyle(a => a with { Font = font }, "font");
        }

        /// <summary>入力中の文字は欄の見た目をすぐ変える。選んでいる書き込みは元に戻せるように作り直す</summary>
        private void Restyle(Func<Annot, Annot> change, string what, bool merge = false)
        {
            App.SettingsChanged();
            if (_box != null)
            {
                _boxAnnot = change(_boxAnnot!);
                StyleBox();
            }
            else if (_selected >= 0 && _selected < _state.Items.Count)
            {
                var now = _state.Items[_selected];
                var next = change(now);
                if (next != now)
                {
                    var state = _state with { Items = _state.Items.SetItem(_selected, next) };
                    if (merge) PushMerged(state, what);
                    else
                    {
                        Push(state);
                        _merged = null;
                    }
                }
            }
            SyncStyles();
        }

        // ---- 欄の組み立て ----

        private UIElement BuildStyles()
        {
            var colors = new List<UIElement>();
            foreach (var color in Palette) colors.Add(Swatch(color));
            colors.Add(MoreButton());
            colors.Add(BuildPicker());
            _hexBox = new TextBox { Width = 82, MaxLength = 7, Margin = new Thickness(4, 0, 0, 0) };
            _hexBox.SetResourceReference(StyleProperty, "NumBox");
            Ui.AutomationName(_hexBox, $"{Loc.T("editor.color")} #RRGGBB");
            _hexBox.TextChanged += (_, _) =>
            {
                if (!_showing && ColorPicker.TryParseHex(_hexBox.Text, out var c)) SetColor(c, merge: true);
            };
            _hexBox.LostKeyboardFocus += (_, _) => { if (Target() is { } a) ShowColor(a.Color, rewrite: true); };
            _hexBox.KeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                if (Target() is { } a) ShowColor(a.Color, rewrite: true);
                if (_box != null) _box.Focus();
                else _host.Focus();
                e.Handled = true;
            };
            colors.Add(_hexBox);
            _colorGroup = Group("editor.color", colors.ToArray());

            _widthText = Ui.Text("", "Text2", num: true);
            _widthText.Width = 22;
            _widthText.Margin = new Thickness(6, 0, 0, 0);
            _widthSlider = new Slider
            {
                Minimum = 1, Maximum = 30, Width = 100, TickFrequency = 1, IsSnapToTickEnabled = true,
                SmallChange = 1, LargeChange = 4, VerticalAlignment = VerticalAlignment.Center,
            };
            Ui.AutomationName(_widthSlider, Loc.T("editor.width"));
            _widthSlider.ValueChanged += (_, e) =>
            {
                _widthText.Text = e.NewValue.ToString(CultureInfo.CurrentCulture);
                if (!_showing) SetWidth(e.NewValue);
            };
            _widthGroup = Group("editor.width", _widthSlider, _widthText);
            // 押し直したら、元に戻すのも別の 1 回
            _widthGroup.PreviewMouseLeftButtonDown += (_, _) => _merged = null;

            var sizes = new[] { 10, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 64, 72, 96 }
                .Select(v => v.ToString(CultureInfo.InvariantCulture)).Select(v => (v, v));
            _sizeBox = Ui.Combo(sizes, "24", v => { if (!_showing) SetFontSize(double.Parse(v, CultureInfo.InvariantCulture)); }, 70);
            Ui.AutomationName(_sizeBox, Loc.T("editor.fontSize"));
            _sizeGroup = Group("editor.fontSize", _sizeBox);

            _fontBox = Ui.Combo(FontList(), "", v => { if (!_showing) SetFont(v); }, 160);
            Ui.AutomationName(_fontBox, Loc.T("editor.font"));
            _fontGroup = Group("editor.font", _fontBox);
            // 文字の入力中に選び終えたら、入力欄に戻る
            foreach (var box in new[] { _sizeBox, _fontBox }) box.DropDownClosed += (_, _) => FocusTextBox();

            _note = Ui.Text("", "Text2", 11.5);
            _note.TextWrapping = TextWrapping.Wrap;
            _note.Margin = new Thickness(0, 0, 0, 4);

            _styleRow = new StyleRow
            {
                Sets = new[]
                {
                    new UIElement[] { _colorGroup, _widthGroup },
                    new UIElement[] { _colorGroup, _sizeGroup, _fontGroup },
                    new UIElement[] { _note },
                },
            };
            foreach (var e in new UIElement[] { _colorGroup, _widthGroup, _sizeGroup, _fontGroup, _note }) _styleRow.Children.Add(e);
            return _styleRow;
        }

        private static FrameworkElement Group(string labelKey, params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 4) };
            var label = Ui.Text(Loc.T(labelKey), "Text2", 11.5);
            label.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(label);
            foreach (var item in items) sp.Children.Add(item);
            return sp;
        }

        private UIElement Swatch(Color color)
        {
            var ring = new Shapes.Ellipse { Width = 20, Height = 20, StrokeThickness = 2, Opacity = 0 };
            ring.SetResourceReference(Shapes.Shape.StrokeProperty, "Accent");
            var dot = new Shapes.Ellipse { Width = 14, Height = 14, Fill = Ui.Br(color), StrokeThickness = 1 };
            dot.SetResourceReference(Shapes.Shape.StrokeProperty, "Line2");
            var g = new Grid();
            g.Children.Add(ring);
            g.Children.Add(dot);
            var hex = ColorPicker.Hex(color);
            var b = Ui.Btn("", style: "GhostButton", tip: hex, click: () =>
            {
                SetColor(color);
                _box?.Focus();
            });
            b.Content = g;
            b.Width = b.Height = b.MinHeight = 22;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(0, 0, 1, 0);
            Ui.AutomationName(b, $"{Loc.T("editor.color")} {hex}");
            _swatches.Add((color, ring));
            return b;
        }

        /// <summary>「その他の色」: 虹の輪の中に今の色。見本に無い色の時は印が付く</summary>
        private Button MoreButton()
        {
            _moreRing = new Shapes.Ellipse { Width = 22, Height = 22, StrokeThickness = 1.5, Opacity = 0 };
            _moreRing.SetResourceReference(Shapes.Shape.StrokeProperty, "Accent");
            var wheel = new Shapes.Ellipse { Width = 18, Height = 18, Stroke = ColorPicker.HueBrush(), StrokeThickness = 3.5 };
            _moreDot = new Shapes.Ellipse { Width = 10, Height = 10 };
            var g = new Grid();
            g.Children.Add(_moreRing);
            g.Children.Add(wheel);
            g.Children.Add(_moreDot);
            _moreButton = Ui.Btn("", style: "GhostButton", tip: Loc.T("editor.moreColors"), click: OpenPicker);
            _moreButton.Content = g;
            _moreButton.Width = 24;
            _moreButton.Height = _moreButton.MinHeight = 24;
            _moreButton.Padding = new Thickness(0);
            _moreButton.Margin = new Thickness(2, 0, 0, 0);
            return _moreButton;
        }

        private Popup BuildPicker()
        {
            _picker = new ColorPicker();
            _picker.Picked += color =>
            {
                _picked = true;
                SetColor(color, merge: true);
            };
            _picker.Began += () => _merged = null;
            _picker.Done += () => _pickerPopup.IsOpen = false;
            _pickerPopup = new Popup
            {
                Child = _picker, PlacementTarget = _moreButton, Placement = PlacementMode.Bottom, VerticalOffset = 4,
                StaysOpen = false, AllowsTransparency = true,
            };
            _pickerPopup.Opened += (_, _) =>
            {
                Ui.FadeIn(_picker);
                Dispatcher.BeginInvoke(new Action(_picker.FocusSquare), DispatcherPriority.Input);
            };
            _pickerPopup.Closed += (_, _) =>
            {
                _merged = null;
                if (_picked)
                {
                    App.Settings.AddRecentColor(_picker.Color.ToString(CultureInfo.InvariantCulture));
                    App.SettingsChanged();
                }
                // 入力中なら文字の欄へ、そうでなければ開いたボタンへ
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_pickerPopup.IsOpen) return;
                    if (_box != null) _box.Focus();
                    else _moreButton.Focus();
                }), DispatcherPriority.Input);
            };
            return _pickerPopup;
        }

        private void OpenPicker()
        {
            if (Target() is not { } target) return;
            _picked = false;
            _merged = null;
            _picker.ShowRecent(App.Settings.EditorRecentColors.Select(c => Ui.ParseColor(c, Palette[0])));
            _picker.Show(target.Color);
            _pickerPopup.IsOpen = true;
        }

        /// <summary>Popup は別の窓で撮れないので、見た目の確認では同じ部品を窓の中の同じ場所に置く</summary>
        private void ShowPickerInside()
        {
            if (Target() is not { } target) return;
            var root = (Grid)Content;
            root.UpdateLayout();
            _picker.ShowRecent(App.Settings.EditorRecentColors.Select(c => Ui.ParseColor(c, Palette[0])));
            _picker.Show(target.Color);
            var at = _moreButton.TranslatePoint(new Point(0, _moreButton.ActualHeight + 4), root);
            _pickerPopup.Child = null;
            _picker.HorizontalAlignment = HorizontalAlignment.Left;
            _picker.VerticalAlignment = VerticalAlignment.Top;
            _picker.Margin = new Thickness(at.X, at.Y, 0, 0);
            Grid.SetRowSpan(_picker, root.RowDefinitions.Count);
            root.Children.Add(_picker);
        }

        // ---- 対象の値を欄に出す ----

        /// <summary>対象の分類の欄だけを出して、今の値を入れる</summary>
        private void SyncStyles()
        {
            var a = Target();
            bool text = a is { Kind: AnnotKind.Text };
            _showing = true;
            Present(_colorGroup, a != null);
            Present(_widthGroup, a is { Kind: not (AnnotKind.Text or AnnotKind.Box) });
            Present(_sizeGroup, text);
            Present(_fontGroup, text);
            Present(_note, a == null);
            _styleRow.InvalidateArrange();
            if (a == null)
            {
                _pickerPopup.IsOpen = false;
                _note.Text = _tool switch
                {
                    Tool.Eraser => Loc.T("editor.eraserHint"),
                    Tool.Crop => Loc.T("editor.cropDesc"),
                    _ => Loc.T("editor.pickHint"),
                };
            }
            else
            {
                ShowColor(a.Color);
                if (text)
                {
                    SelectFontSize(a.FontSize);
                    _fontBox.SelectedItem = _fontBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == a.Font) ?? _fontBox.Items[0];
                }
                else if (a.Kind != AnnotKind.Box)
                {
                    _widthSlider.Value = a.Width;
                    // 値が同じだと ValueChanged が来ない（最初の 1 など）
                    _widthText.Text = _widthSlider.Value.ToString(CultureInfo.CurrentCulture);
                }
            }
            _showing = false;

            var used = a != null ? CategoryOf(a.Kind) : CategoryOf(_tool);
            foreach (var (category, frame) in _frames)
                frame.SetResourceReference(Border.BorderBrushProperty, category == used ? "Accent" : "Line");
        }

        private void Present(FrameworkElement e, bool on)
        {
            var next = on ? Visibility.Visible : Visibility.Hidden;
            if (e.Visibility == next) return;
            // 隠す欄にフォーカスを置き去りにしない
            if (!on && _box == null && e.IsKeyboardFocusWithin) _host.Focus();
            e.Visibility = next;
            if (on) Ui.FadeIn(e, 0);
        }

        /// <summary>選んでいる色の印と入力欄（打っている途中の欄は書き換えない）</summary>
        private void ShowColor(Color color, bool rewrite = false)
        {
            foreach (var (c, ring) in _swatches) Fade(ring, c == color ? 1 : 0);
            Fade(_moreRing, Palette.Contains(color) ? 0 : 1);
            _moreDot.Fill = Ui.Br(color);
            var hex = ColorPicker.Hex(color);
            Ui.AutomationName(_moreButton, $"{Loc.T("editor.moreColors")} {hex}");
            _picker.Show(color);
            if (!rewrite && ColorPicker.TryParseHex(_hexBox.Text, out var typed) && typed == color) return;
            var was = _showing;
            _showing = true;
            _hexBox.Text = hex;
            _showing = was;
        }

        /// <summary>一覧に無い大きさ（手で書いた設定など）は、順番の所に足して選ぶ</summary>
        private void SelectFontSize(double size)
        {
            static double Of(object item) => double.Parse((string)((ComboBoxItem)item).Tag, CultureInfo.InvariantCulture);
            int at = 0;
            while (at < _sizeBox.Items.Count && Of(_sizeBox.Items[at]) < size) at++;
            if (at == _sizeBox.Items.Count || Of(_sizeBox.Items[at]) != size)
            {
                var key = size.ToString(CultureInfo.InvariantCulture);
                _sizeBox.Items.Insert(at, new ComboBoxItem { Content = key, Tag = key });
            }
            _sizeBox.SelectedIndex = at;
        }

        // ---- 文字の入力中のフォーカス ----

        /// <summary>そこへフォーカスが移っても、文字を確定しない（この下の段と、その一覧・パネル・右クリックのメニュー）</summary>
        private bool KeepsTyping(object? focus) =>
            focus is null or System.Windows.Controls.ContextMenu or MenuItem || focus == this || focus == _box || Within(focus, _styleRow);

        private static bool Within(object? e, DependencyObject ancestor)
        {
            var d = e as DependencyObject;
            while (d != null)
            {
                if (d == ancestor) return true;
                // 一覧やパネルは別の窓に開くので、見た目の親が切れたら組み立ての親を辿る
                d = (d is Visual ? VisualTreeHelper.GetParent(d) : null) ?? LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        private void FocusTextBox()
        {
            if (_box != null) Dispatcher.BeginInvoke(new Action(() => _box?.Focus()), DispatcherPriority.Input);
        }

        /// <summary>システムのフォント（その言語での呼び名で）。先頭は「既定」</summary>
        private static List<(string Key, string Label)> FontList()
        {
            var english = XmlLanguage.GetLanguage("en-us");
            var local = english;
            try { local = XmlLanguage.GetLanguage(CultureInfo.CreateSpecificCulture(Loc.Code).Name); }
            catch (ArgumentException) { }
            var list = Fonts.SystemFontFamilies
                .Select(f => (Key: f.Source, Label: f.FamilyNames.TryGetValue(local, out var n) || f.FamilyNames.TryGetValue(english, out n) ? n : f.Source))
                .OrderBy(f => f.Label, StringComparer.CurrentCulture)
                .ToList();
            list.Insert(0, ("", Loc.T("look.fontDefault")));
            return list;
        }

        /// <summary>
        /// 出している欄だけを左から詰めて並べ（足りなければ折り返す）、高さは一番かさばる組み合わせに合わせる。
        /// 道具を替えても段の高さが変わらず、下の画像がずれない
        /// </summary>
        private sealed class StyleRow : Panel
        {
            public UIElement[][] Sets = Array.Empty<UIElement[]>();
            private double _line;

            protected override Size MeasureOverride(Size availableSize)
            {
                var free = new Size(availableSize.Width, double.PositiveInfinity);
                _line = 0;
                foreach (UIElement child in InternalChildren)
                {
                    child.Measure(free);
                    _line = Math.Max(_line, child.DesiredSize.Height);
                }
                double width = 0, height = 0;
                foreach (var set in Sets)
                {
                    var size = Flow(set, availableSize.Width, false);
                    width = Math.Max(width, size.Width);
                    height = Math.Max(height, size.Height);
                }
                return new Size(Math.Min(width, availableSize.Width), height);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                Flow(InternalChildren.Cast<UIElement>().Where(c => c.Visibility == Visibility.Visible), finalSize.Width, true);
                return finalSize;
            }

            private Size Flow(IEnumerable<UIElement> items, double limit, bool arrange)
            {
                double x = 0, y = 0, width = 0;
                foreach (var item in items)
                {
                    var size = item.DesiredSize;
                    if (x > 0 && x + size.Width > limit)
                    {
                        x = 0;
                        y += _line;
                    }
                    if (arrange) item.Arrange(new Rect(x, y + (_line - size.Height) / 2, size.Width, size.Height));
                    x += size.Width;
                    width = Math.Max(width, x);
                }
                return new Size(width, y + _line);
            }
        }
    }
}
