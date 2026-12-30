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
using Novasnap.Model;
using ScreenDataCalc.UI;
using Shapes = System.Windows.Shapes;

namespace Novasnap.UI
{
    // 帯の下の段（色・塗り・太さ・線の種類・文字・効果の強さ など）と、その値を当てる対象
    public sealed partial class EditorWindow
    {
        /// <summary>道具のまとまり。値はこの分類ごとに覚える</summary>
        private enum Category { None, Pen, Shape, Text, Effect }

        /// <summary>書き込みの色の見本（画像の中身の色なので、テーマとは別に固定）</summary>
        private static readonly Color[] Palette =
        {
            Color.FromRgb(0xFF, 0x3B, 0x30), Color.FromRgb(0xFF, 0x95, 0x00), Color.FromRgb(0xFF, 0xCC, 0x00), Color.FromRgb(0x34, 0xC7, 0x59),
            Color.FromRgb(0x0A, 0x84, 0xFF), Color.FromRgb(0xAF, 0x52, 0xDE), Color.FromRgb(0x00, 0x00, 0x00), Color.FromRgb(0xFF, 0xFF, 0xFF),
        };

        private readonly List<(Color Color, Shapes.Ellipse Ring)> _swatches = new();

        private StyleRow _styleRow = null!;
        private FrameworkElement _solidGroup = null!, _targetGroup = null!, _colorGroup = null!, _fillGroup = null!, _widthGroup = null!, _dashGroup = null!,
            _radiusGroup = null!, _sizeGroup = null!, _fontGroup = null!, _strengthGroup = null!, _shadowGroup = null!, _bothGroup = null!, _outlineGroup = null!;
        private TextBlock _note = null!;
        private TextBox _hexBox = null!;
        private (Slider Slider, TextBlock Value) _width, _alpha, _radius, _strength;
        private ComboBox _sizeBox = null!, _fontBox = null!, _dashBox = null!;
        private Button _noFill = null!;
        private ToggleButton _solidChip = null!, _lineChip = null!, _fillChip = null!, _shadowChip = null!, _bothChip = null!, _outlineChip = null!, _dropper = null!;
        /// <summary>色の欄が、塗り（背景）の方を変える</summary>
        private bool _fillTarget;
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
            Tool.Text => AnnotKind.Text,
            Tool.Balloon => AnnotKind.Balloon,
            Tool.Step => AnnotKind.Step,
            Tool.Pixelate => AnnotKind.Pixelate,
            Tool.Blur => AnnotKind.Blur,
            _ => null,
        };

        private static Category CategoryOf(AnnotKind kind) => kind switch
        {
            AnnotKind.Pen or AnnotKind.Marker => Category.Pen,
            AnnotKind.Text or AnnotKind.Balloon or AnnotKind.Step => Category.Text,
            AnnotKind.Pixelate or AnnotKind.Blur => Category.Effect,
            AnnotKind.Image => Category.None,
            _ => Category.Shape,
        };

        private static Category CategoryOf(Tool tool) =>
            tool == Tool.Eraser ? Category.Pen : tool == Tool.Wipe ? Category.Effect : KindOf(tool) is { } kind ? CategoryOf(kind) : Category.None;

        private static bool HasFill(AnnotKind kind) => kind is AnnotKind.Frame or AnnotKind.Ellipse or AnnotKind.Text or AnnotKind.Balloon;

        /// <summary>中を塗りつぶすかどうかを選べる図形</summary>
        private static bool CanSolid(AnnotKind kind) => kind is AnnotKind.Frame or AnnotKind.Ellipse;

        /// <summary>色の欄が塗りの方を変えるか（塗っていない図形は、線の色だけ）</summary>
        private bool EditingFill(Annot a) => _fillTarget && HasFill(a.Kind) && (!CanSolid(a.Kind) || a.Fill.A > 0);

        /// <summary>その道具でこれから書くもの（覚えている値。点はまだ無い）。書かない道具は null</summary>
        private Annot? NewItem(Tool tool)
        {
            if (KindOf(tool) is not { } kind) return null;
            var s = App.Settings;
            var category = CategoryOf(kind);
            var (color, width) = category switch
            {
                Category.Pen => (s.EditorPenColor, s.EditorPenWidth),
                Category.Shape => (s.EditorShapeColor, s.EditorShapeWidth),
                _ => (s.EditorTextColor, 0),
            };
            var fill = kind switch
            {
                AnnotKind.Frame or AnnotKind.Ellipse => s.EditorShapeFill,
                AnnotKind.Text => s.EditorTextFill,
                AnnotKind.Balloon => s.EditorBalloonFill,
                _ => AppSettings.NoColor,
            };
            return new Annot(kind, Ui.ParseColor(color, Palette[0]), width, ImmutableArray<Point>.Empty)
            {
                FontSize = s.EditorFontSize, Font = s.EditorFont, Fill = Ui.ParseColor(fill, default),
                Dash = category is Category.Shape or Category.Pen && kind != AnnotKind.Marker ? Enum.Parse<LineDash>(s.EditorDash, true) : LineDash.Solid,
                Shadow = category switch { Category.Shape => s.EditorShapeShadow, Category.Text => s.EditorTextShadow, _ => false },
                Outline = kind == AnnotKind.Text && s.EditorTextOutline,
                Radius = kind is AnnotKind.Frame or AnnotKind.Box ? s.EditorRadius : 0,
                BothEnds = kind == AnnotKind.Arrow && s.EditorBothEnds,
                Strength = kind == AnnotKind.Pixelate ? s.EditorMosaic : s.EditorBlur,
                Number = kind == AnnotKind.Step ? NextNumber() : 1,
            };
        }

        /// <summary>設定の対象: 入力中の文字 > 選んでいる書き込み > 今の道具</summary>
        private Annot? Target() =>
            _box != null ? _boxAnnot : _selected >= 0 && _selected < _state.Items.Count ? _state.Items[_selected] : NewItem(_tool);

        // ---- 値を変える（次に書く時の値に覚えて、対象にも当てる。選んだだけでは覚えない） ----

        private void SetColor(Color color, bool merge = false)
        {
            if (Target() is not { } target) return;
            if (EditingFill(target))
            {
                // 透け具合はそのまま。塗りが無かった時（文字の背景）は、はっきり
                byte alpha = target.Fill.A > 0 ? target.Fill.A : (byte)0xFF;
                SetFill(Color.FromArgb(alpha, color.R, color.G, color.B), merge);
                return;
            }
            var s = App.Settings;
            var value = color.ToString(CultureInfo.InvariantCulture);
            switch (CategoryOf(target.Kind))
            {
                case Category.Pen: s.EditorPenColor = value; break;
                case Category.Shape: s.EditorShapeColor = value; break;
                default: s.EditorTextColor = value; break;
            }
            // 線と同じ色で塗っている図形は、塗りも一緒に変える（塗りの色を別に選んだ図形はそのまま）
            bool together = CanSolid(target.Kind) && target.Fill.A > 0 && SameRgb(target.Fill, target.Color);
            var fill = Color.FromArgb(target.Fill.A, color.R, color.G, color.B);
            if (together) s.EditorShapeFill = fill.ToString(CultureInfo.InvariantCulture);
            Restyle(a => a with { Color = color, Fill = together ? fill : a.Fill }, "color", merge);
        }

        private static bool SameRgb(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;

        /// <summary>図形の中を塗りつぶす・塗らない。塗り始めは線の色</summary>
        private void SetSolid(bool on)
        {
            if (Target() is not { } target || !CanSolid(target.Kind)) return;
            _merged = null;
            if (!on) _fillTarget = false;
            SetFill(on ? Color.FromRgb(target.Color.R, target.Color.G, target.Color.B) : default);
        }

        private void SetFill(Color fill, bool merge = false)
        {
            if (Target() is not { } target || !HasFill(target.Kind)) return;
            var s = App.Settings;
            var value = fill.ToString(CultureInfo.InvariantCulture);
            if (target.Kind == AnnotKind.Text) s.EditorTextFill = value;
            else if (target.Kind == AnnotKind.Balloon) s.EditorBalloonFill = value;
            else s.EditorShapeFill = value;
            Restyle(a => a with { Fill = fill }, "fill", merge);
        }

        private void SetDash(string dash)
        {
            App.Settings.EditorDash = dash;
            var value = Enum.Parse<LineDash>(dash, true);
            Restyle(a => a with { Dash = value }, "dash");
        }

        private void SetShadow(bool on)
        {
            if (Target() is not { } target) return;
            if (CategoryOf(target.Kind) == Category.Shape) App.Settings.EditorShapeShadow = on;
            else if (CategoryOf(target.Kind) == Category.Text) App.Settings.EditorTextShadow = on;
            Restyle(a => a with { Shadow = on }, "shadow");
        }

        private void SetBothEnds(bool on)
        {
            App.Settings.EditorBothEnds = on;
            Restyle(a => a with { BothEnds = on }, "both");
        }

        private void SetOutline(bool on)
        {
            App.Settings.EditorTextOutline = on;
            Restyle(a => a with { Outline = on }, "outline");
        }

        private void SetRadius(double radius)
        {
            App.Settings.EditorRadius = radius;
            Restyle(a => a with { Radius = radius }, "radius", true);
        }

        private void SetStrength(double strength)
        {
            if (Target() is not { } target) return;
            if (target.Kind == AnnotKind.Pixelate) App.Settings.EditorMosaic = strength;
            else App.Settings.EditorBlur = strength;
            Restyle(a => a with { Strength = strength }, "strength", true);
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
            _hexBox.LostKeyboardFocus += (_, _) => { if (Target() is { } a) ShowColor(Shown(a), rewrite: true); };
            _hexBox.KeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                if (Target() is { } a) ShowColor(Shown(a), rewrite: true);
                if (_box != null) _box.Focus();
                else _host.Focus();
                e.Handled = true;
            };
            colors.Add(_hexBox);
            _dropper = new ToggleButton { Width = 26, Height = 24, MinHeight = 24, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0), ToolTip = Loc.T("editor.dropper") };
            _dropper.SetResourceReference(StyleProperty, "ChipToggle");
            Glyphs.Put(_dropper, Glyphs.Dropper, size: 14);
            Ui.AutomationName(_dropper, Loc.T("editor.dropper"));
            _dropper.Click += (_, _) => SetDropping(_dropper.IsChecked == true);
            colors.Add(_dropper);
            _colorGroup = Group("editor.color", colors.ToArray());

            _solidChip = Chip("editor.solid", () => SetSolid(_solidChip.IsChecked == true));
            _solidGroup = Bare(_solidChip);
            _lineChip = Chip("editor.line", () => SetFillTarget(false));
            _fillChip = Chip("editor.fill", () => SetFillTarget(true));
            _targetGroup = Bare(_lineChip, _fillChip);

            _noFill = Ui.Btn(Loc.T("editor.noFill"), style: "GhostButton", click: () => { SetFill(default); _box?.Focus(); });
            _noFill.Margin = new Thickness(0, 0, 6, 0);
            _alpha = StyleSlider(10, 100, 80, "editor.alpha", v =>
            {
                if (Target() is not { } a || !HasFill(a.Kind)) return;
                var c = a.Fill.A > 0 ? a.Fill : a.Color;
                SetFill(Color.FromArgb((byte)Math.Round(v * 2.55), c.R, c.G, c.B), true);
            });
            _fillGroup = Group("editor.alpha", _noFill, _alpha.Slider, _alpha.Value);

            _width = StyleSlider(1, 30, 100, "editor.width", SetWidth);
            _widthGroup = Group("editor.width", _width.Slider, _width.Value);

            _dashBox = Ui.Combo(new[] { "solid", "dash", "dot" }.Select(v => (v, Loc.T("dash." + v))), "solid", v => { if (!_showing) SetDash(v); }, 80);
            Ui.AutomationName(_dashBox, Loc.T("editor.dash"));
            _dashGroup = Group("editor.dash", _dashBox);

            _radius = StyleSlider(0, 40, 80, "editor.radius", SetRadius);
            _radiusGroup = Group("editor.radius", _radius.Slider, _radius.Value);

            _strength = StyleSlider(4, 60, 120, "editor.strength", SetStrength);
            _strengthGroup = Group("editor.strength", _strength.Slider, _strength.Value);

            _shadowChip = Chip("editor.shadow", () => SetShadow(_shadowChip.IsChecked == true));
            _shadowGroup = Bare(_shadowChip);
            _bothChip = Chip("editor.bothEnds", () => SetBothEnds(_bothChip.IsChecked == true));
            _bothGroup = Bare(_bothChip);
            _outlineChip = Chip("editor.outline", () => SetOutline(_outlineChip.IsChecked == true));
            _outlineGroup = Bare(_outlineChip);

            var sizes = new[] { 10, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 64, 72, 96 }
                .Select(v => v.ToString(CultureInfo.InvariantCulture)).Select(v => (v, v));
            _sizeBox = Ui.Combo(sizes, "24", v => { if (!_showing) SetFontSize(double.Parse(v, CultureInfo.InvariantCulture)); }, 70);
            Ui.AutomationName(_sizeBox, Loc.T("editor.fontSize"));
            _sizeGroup = Group("editor.fontSize", _sizeBox);

            _fontBox = Ui.Combo(FontList(), "", v => { if (!_showing) SetFont(v); }, 160);
            Ui.AutomationName(_fontBox, Loc.T("editor.font"));
            _fontGroup = Group("editor.font", _fontBox);
            // 文字の入力中に選び終えたら、入力欄に戻る
            foreach (var box in new[] { _sizeBox, _fontBox, _dashBox }) box.DropDownClosed += (_, _) => FocusTextBox();

            _note = Ui.Text("", "Text2", 11.5);
            _note.TextWrapping = TextWrapping.Wrap;
            _note.Margin = new Thickness(0, 0, 0, 4);

            _styleRow = new StyleRow
            {
                Sets = new[]
                {
                    new UIElement[] { _solidGroup, _targetGroup, _colorGroup, _fillGroup, _widthGroup, _dashGroup, _radiusGroup, _shadowGroup },
                    new UIElement[] { _colorGroup, _widthGroup, _dashGroup, _shadowGroup, _bothGroup },
                    new UIElement[] { _targetGroup, _colorGroup, _fillGroup, _sizeGroup, _fontGroup, _shadowGroup, _outlineGroup },
                    new UIElement[] { _strengthGroup },
                    new UIElement[] { _note },
                },
            };
            foreach (var e in new UIElement[]
            {
                _solidGroup, _targetGroup, _colorGroup, _fillGroup, _widthGroup, _dashGroup, _radiusGroup, _sizeGroup, _fontGroup, _strengthGroup,
                _shadowGroup, _bothGroup, _outlineGroup, _note,
            })
                _styleRow.Children.Add(e);
            // 押し直したら、元に戻すのも別の 1 回（スライダーが値を移すより先に、段の側で受ける）
            _styleRow.PreviewMouseLeftButtonDown += (_, _) => _merged = null;
            return _styleRow;
        }

        /// <summary>つまむたびに別の 1 回になるスライダーと、今の値</summary>
        private (Slider, TextBlock) StyleSlider(int min, int max, double width, string labelKey, Action<double> set)
        {
            var value = Ui.Text("", "Text2", num: true);
            value.Width = 26;
            value.Margin = new Thickness(6, 0, 0, 0);
            var slider = new Slider
            {
                Minimum = min, Maximum = max, Width = width, TickFrequency = 1, IsSnapToTickEnabled = true,
                SmallChange = 1, LargeChange = 5, VerticalAlignment = VerticalAlignment.Center,
            };
            Ui.AutomationName(slider, Loc.T(labelKey));
            slider.ValueChanged += (_, e) =>
            {
                value.Text = e.NewValue.ToString("0", CultureInfo.CurrentCulture);
                if (!_showing) set(e.NewValue);
            };
            return (slider, value);
        }

        private static void Put((Slider Slider, TextBlock Value) pair, double value)
        {
            pair.Slider.Value = value;
            // 値が同じだと ValueChanged が来ない（最初の 1 など）
            pair.Value.Text = pair.Slider.Value.ToString("0", CultureInfo.CurrentCulture);
        }

        private ToggleButton Chip(string labelKey, Action click)
        {
            var b = new ToggleButton { Content = Loc.T(labelKey), Margin = new Thickness(0, 0, 4, 0), MinHeight = 24, Padding = new Thickness(8, 1, 8, 1) };
            b.SetResourceReference(StyleProperty, "ChipToggle");
            Ui.AutomationName(b, Loc.T(labelKey));
            b.Click += (_, _) =>
            {
                click();
                _box?.Focus();
            };
            return b;
        }

        /// <summary>見出しの無いまとまり</summary>
        private static FrameworkElement Bare(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 4) };
            foreach (var item in items) sp.Children.Add(item);
            return sp;
        }

        private void SetFillTarget(bool fill)
        {
            _fillTarget = fill;
            _merged = null;
            SyncStyles();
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
            ring.SetResourceReference(Shapes.Shape.StrokeProperty, "AccentEdge");
            var dot = new Shapes.Ellipse { Width = 14, Height = 14, Fill = Ui.Br(color), StrokeThickness = 1 };
            dot.SetResourceReference(Shapes.Shape.StrokeProperty, "Line2");
            var g = new Grid();
            g.Children.Add(ring);
            g.Children.Add(dot);
            var hex = ColorPicker.Hex(color);
            var b = Ui.Btn("", style: "GhostButton", tip: hex, click: () =>
            {
                SetDropping(false);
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
            _moreRing.SetResourceReference(Shapes.Shape.StrokeProperty, "AccentEdge");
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
            _picker.Show(Shown(target));
            _pickerPopup.IsOpen = true;
        }

        /// <summary>色の欄に出す色（塗りの方を変えている時は塗りの色。無ければ見本の色）</summary>
        private Color Shown(Annot a)
        {
            var c = !EditingFill(a) ? a.Color : a.Fill.A > 0 ? a.Fill : a.Kind == AnnotKind.Balloon ? Colors.White : a.Color;
            return Color.FromRgb(c.R, c.G, c.B);
        }

        /// <summary>Popup は別の窓で撮れないので、見た目の確認では同じ部品を窓の中の同じ場所に置く</summary>
        private void ShowPickerInside()
        {
            if (Target() is not { } target) return;
            var root = (Grid)Content;
            root.UpdateLayout();
            _picker.ShowRecent(App.Settings.EditorRecentColors.Select(c => Ui.ParseColor(c, Palette[0])));
            _picker.Show(Shown(target));
            var at = _moreButton.TranslatePoint(new Point(0, _moreButton.ActualHeight + 4), root);
            _pickerPopup.Child = null;
            _picker.HorizontalAlignment = HorizontalAlignment.Left;
            _picker.VerticalAlignment = VerticalAlignment.Top;
            _picker.Margin = new Thickness(at.X, at.Y, 0, 0);
            Grid.SetRowSpan(_picker, root.RowDefinitions.Count);
            root.Children.Add(_picker);
        }

        // ---- 対象の値を欄に出す ----

        /// <summary>対象の種類の欄だけを出して、今の値を入れる</summary>
        private void SyncStyles()
        {
            var a = Target();
            var kind = a?.Kind;
            bool words = kind is AnnotKind.Text or AnnotKind.Balloon;
            bool solid = a != null && CanSolid(a.Kind);
            // 塗っていない図形には、塗りの色の切り替えを出さない
            bool hasFill = a != null && HasFill(a.Kind) && (!solid || a.Fill.A > 0);
            bool line = kind is AnnotKind.Line or AnnotKind.Arrow or AnnotKind.Frame or AnnotKind.Ellipse;
            _showing = true;
            Present(_solidGroup, solid);
            Present(_targetGroup, hasFill);
            Present(_colorGroup, a != null && kind is not (AnnotKind.Pixelate or AnnotKind.Blur or AnnotKind.Image));
            Present(_fillGroup, a != null && EditingFill(a));
            Present(_widthGroup, line || kind is AnnotKind.Pen or AnnotKind.Marker);
            Present(_dashGroup, line || kind == AnnotKind.Pen);
            Present(_radiusGroup, kind is AnnotKind.Frame or AnnotKind.Box);
            Present(_sizeGroup, words || kind == AnnotKind.Step);
            Present(_fontGroup, words);
            Present(_strengthGroup, kind is AnnotKind.Pixelate or AnnotKind.Blur);
            Present(_shadowGroup, a != null && kind is not (AnnotKind.Marker or AnnotKind.Pixelate or AnnotKind.Blur));
            Present(_bothGroup, kind == AnnotKind.Arrow);
            Present(_outlineGroup, kind == AnnotKind.Text);
            Present(_note, a == null);
            _styleRow.InvalidateArrange();
            if (a == null)
            {
                _pickerPopup.IsOpen = false;
                _note.Text = _tool switch
                {
                    Tool.Eraser => Loc.T("editor.eraserHint"),
                    Tool.Crop => Loc.T("editor.cropDesc"),
                    Tool.Wipe => Loc.T("editor.wipeHint"),
                    _ => Loc.T("editor.pickHint"),
                };
            }
            else
            {
                bool text = words;
                _lineChip.Content = Loc.T(text ? "editor.textColor" : "editor.line");
                _fillChip.Content = Loc.T(text ? "editor.background" : "editor.fill");
                _solidChip.IsChecked = a.Fill.A > 0;
                _noFill.Visibility = solid ? Visibility.Collapsed : Visibility.Visible;
                _lineChip.IsChecked = !EditingFill(a);
                _fillChip.IsChecked = EditingFill(a);
                ShowColor(Shown(a));
                Put(_width, a.Width);
                Put(_radius, a.Radius);
                Put(_strength, a.Strength);
                Put(_alpha, Math.Round(a.Fill.A / 2.55));
                _dashBox.SelectedIndex = (int)a.Dash;
                _shadowChip.IsChecked = a.Shadow;
                _bothChip.IsChecked = a.BothEnds;
                _outlineChip.IsChecked = a.Outline;
                if (words || kind == AnnotKind.Step) SelectFontSize(a.FontSize);
                if (words) _fontBox.SelectedItem = _fontBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == a.Font) ?? _fontBox.Items[0];
            }
            _showing = false;

            var used = a != null ? CategoryOf(a.Kind) : CategoryOf(_tool);
            if (_tool == Tool.Wipe && a == null) used = Category.Effect;
            foreach (var (category, frame) in _frames)
                frame.SetResourceReference(Border.BorderBrushProperty, category == used ? "AccentEdge" : "Line");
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
