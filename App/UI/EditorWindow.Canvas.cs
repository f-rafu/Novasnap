using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    // 画像の上の操作（描く・選ぶ・消す・文字・切り抜き・拡大縮小）
    public sealed partial class EditorWindow
    {
        private enum Drag { None, Draw, Move, Erase, Crop }

        private readonly AnnotLayer _layer = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
        private readonly Canvas _textLayer = new();
        private readonly ScaleTransform _scale = new(1, 1);
        private Grid _host = null!;
        private ScrollViewer _scroll = null!;

        private double _zoom = 1;
        private bool _fit = true;

        private Drag _drag;
        private Point _start, _last;
        private readonly List<Point> _stroke = new();
        /// <summary>消しゴム・移動の途中の一覧（放した時に積む）</summary>
        private ImmutableList<Annot> _preview = ImmutableList<Annot>.Empty;

        private TextBox? _box;
        private Annot? _boxAnnot;
        private int _boxIndex;

        private UIElement BuildCanvas()
        {
            _host = new Grid
            {
                Background = Brushes.Transparent, Focusable = true, FocusVisualStyle = null, LayoutTransform = _scale,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16),
            };
            // 道具のキーを日本語入力に取られないように（入力欄は別に有効）
            InputMethod.SetIsInputMethodEnabled(_host, false);
            _host.Children.Add(_layer);
            _host.Children.Add(_textLayer);
            _host.MouseLeftButtonDown += OnDown;
            _host.MouseMove += OnMove;
            _host.MouseLeftButtonUp += OnUp;
            _host.LostMouseCapture += (_, e) => { if (ReferenceEquals(e.OriginalSource, _host)) AbortDrag(); };

            _scroll = new ScrollViewer
            {
                Content = _host, Focusable = false,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            _scroll.SizeChanged += (_, _) => { if (_fit) Fit(); };
            _scroll.PreviewMouseWheel += OnWheel;
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => { if (_fit) Fit(); else SetZoom(_zoom); });

            var back = new Border { Child = _scroll };
            back.SetResourceReference(Border.BackgroundProperty, "CanvasBg");
            // 画像の外の余白を押した時も、文字を確定して選択を外す（スクロールバーは除く）
            back.MouseLeftButtonDown += (_, e) =>
            {
                if (Ui.FindParent<ScrollBar>(e.OriginalSource as DependencyObject) != null) return;
                CommitText();
                _host.Focus();
                if (_selected >= 0) Select(-1);
            };
            return back;
        }

        // ---- 拡大縮小 ----

        /// <summary>zoom = 1 で画像の 1 画素が画面の 1 画素</summary>
        private void SetZoom(double zoom)
        {
            _zoom = Math.Clamp(zoom, 0.02, 8);
            double k = _zoom / VisualTreeHelper.GetDpi(this).DpiScaleX;
            _scale.ScaleX = _scale.ScaleY = k;
            _layer.ViewScale = k;
            RenderOptions.SetBitmapScalingMode(_layer, _zoom >= 2 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            _zoomText.Text = $"{_zoom * 100:0}%";
        }

        /// <summary>窓に収まる大きさに（拡大はしない）</summary>
        private void Fit()
        {
            double w = _scroll.ActualWidth - 32, h = _scroll.ActualHeight - 32;
            if (w <= 0 || h <= 0) return;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            SetZoom(Math.Min(1, Math.Min(w * dpi / _state.Image.PixelWidth, h * dpi / _state.Image.PixelHeight)));
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            e.Handled = true;
            Point on = e.GetPosition(_layer), view = e.GetPosition(_scroll);
            _fit = false;
            SetZoom(Math.Clamp(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), 0.1, 8));
            // カーソルの下の場所が動かないようにする
            _scroll.UpdateLayout();
            var moved = _layer.TranslatePoint(on, _scroll);
            _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset + moved.X - view.X);
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + moved.Y - view.Y);
        }

        // ---- 道具 ----

        private void SetTool(Tool tool)
        {
            CommitText();
            AbortDrag();
            if (tool == Tool.Crop && _tool != Tool.Crop) _toolBeforeCrop = _tool;
            _tool = tool;
            _layer.Crop = Rect.Empty;
            if (tool != Tool.Select && _selected >= 0) Select(-1);
            foreach (var (t, b) in _toolButtons) b.IsChecked = t == tool;
            _host.Cursor = tool switch { Tool.Select => Cursors.Arrow, Tool.Text => Cursors.IBeam, _ => Cursors.Cross };
            EnableStyles();
            ShowHint();
        }

        // ---- マウス ----

        private Point Inside(Point p) =>
            new(Math.Clamp(p.X, 0, _state.Image.PixelWidth), Math.Clamp(p.Y, 0, _state.Image.PixelHeight));

        /// <summary>手前にあるものから当たりを見る</summary>
        private int HitItem(Point p)
        {
            for (int i = _state.Items.Count - 1; i >= 0; i--)
                if (_state.Items[i].Hit(p, 4)) return i;
            return -1;
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            bool wasTyping = _box != null;
            CommitText();
            _host.Focus();
            // 文字の外を押した時は確定だけ
            if (wasTyping && _tool == Tool.Text) return;

            var p = e.GetPosition(_layer);
            _start = _last = Inside(p);
            switch (_tool)
            {
                case Tool.Select:
                    var hit = HitItem(p);
                    Select(hit);
                    if (hit < 0) return;
                    if (e.ClickCount == 2 && _state.Items[hit].Kind == AnnotKind.Text)
                    {
                        BeginText(_state.Items[hit].Points[0], hit);
                        return;
                    }
                    _start = p;
                    _preview = _state.Items;
                    _drag = Drag.Move;
                    break;
                case Tool.Text:
                    BeginText(_start, -1);
                    return;
                case Tool.Eraser:
                    _preview = _state.Items;
                    _drag = Drag.Erase;
                    Erase(_start, _start);
                    break;
                case Tool.Crop:
                    _layer.Crop = Rect.Empty;
                    _drag = Drag.Crop;
                    break;
                default:
                    _stroke.Clear();
                    _stroke.Add(_start);
                    _drag = Drag.Draw;
                    break;
            }
            _host.CaptureMouse();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            var p = e.GetPosition(_layer);
            switch (_drag)
            {
                case Drag.None:
                    if (_tool == Tool.Select) _host.Cursor = HitItem(p) >= 0 ? Cursors.SizeAll : Cursors.Arrow;
                    break;
                case Drag.Draw:
                    DrawTo(Inside(p));
                    break;
                case Drag.Move:
                    var d = p - _start;
                    // 押しただけのぶれは動かさない
                    if (ReferenceEquals(_preview, _state.Items) && d.Length * _scale.ScaleX < 3) return;
                    _preview = _state.Items.SetItem(_selected, _state.Items[_selected].Moved(d));
                    _layer.Set(_state.Image, _preview);
                    break;
                case Drag.Erase:
                    Erase(_last, Inside(p));
                    _last = Inside(p);
                    break;
                case Drag.Crop:
                    _layer.Crop = new Rect(_start, Inside(p));
                    break;
            }
        }

        private void DrawTo(Point p)
        {
            var kind = _tool switch
            {
                Tool.Pen => AnnotKind.Pen,
                Tool.Marker => AnnotKind.Marker,
                Tool.Line => AnnotKind.Line,
                Tool.Arrow => AnnotKind.Arrow,
                Tool.Frame => AnnotKind.Frame,
                Tool.Ellipse => AnnotKind.Ellipse,
                _ => AnnotKind.Box,
            };
            ImmutableArray<Point> points;
            if (kind is AnnotKind.Pen or AnnotKind.Marker)
            {
                if ((p - _stroke[^1]).Length >= 1) _stroke.Add(p);
                points = _stroke.ToImmutableArray();
            }
            else
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    p = kind is AnnotKind.Line or AnnotKind.Arrow ? Snap45(_start, p) : Square(_start, p);
                points = ImmutableArray.Create(_start, p);
            }
            _layer.Draft = new Annot(kind, _color, App.Settings.EditorWidth, points);
        }

        private static Point Snap45(Point from, Point to)
        {
            var v = to - from;
            double step = Math.PI / 4, angle = Math.Round(Math.Atan2(v.Y, v.X) / step) * step;
            return from + new Vector(Math.Cos(angle), Math.Sin(angle)) * v.Length;
        }

        private static Point Square(Point from, Point to)
        {
            var v = to - from;
            double side = Math.Max(Math.Abs(v.X), Math.Abs(v.Y));
            return from + new Vector(v.X < 0 ? -side : side, v.Y < 0 ? -side : side);
        }

        /// <summary>なぞった所にある書き込みを丸ごと消す</summary>
        private void Erase(Point from, Point to)
        {
            double extra = Math.Max(8, 12 / _scale.ScaleX);
            int steps = Math.Max(1, (int)Math.Ceiling((to - from).Length / 3));
            for (int i = 0; i <= steps; i++)
            {
                var p = from + (to - from) * ((double)i / steps);
                _preview = _preview.RemoveAll(a => a.Hit(p, extra));
            }
            _layer.Set(_state.Image, _preview);
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (_drag == Drag.None) return;
            var drag = _drag;
            _drag = Drag.None;
            _host.ReleaseMouseCapture();
            switch (drag)
            {
                case Drag.Draw:
                    var drawn = _layer.Draft;
                    _layer.Draft = null;
                    if (drawn is { TooSmall: false }) Push(_state.Items.Add(drawn));
                    break;
                case Drag.Move:
                case Drag.Erase:
                    if (!ReferenceEquals(_preview, _state.Items)) Push(_preview);
                    break;
                case Drag.Crop:
                    if (_layer.Crop.Width < 4 || _layer.Crop.Height < 4) _layer.Crop = Rect.Empty;
                    break;
            }
        }

        /// <summary>途中の操作をやめて、積んである状態に戻す</summary>
        private void AbortDrag()
        {
            if (_drag == Drag.None) return;
            if (_drag == Drag.Crop) _layer.Crop = Rect.Empty;
            _drag = Drag.None;
            _layer.Draft = null;
            _host.ReleaseMouseCapture();
            Refresh();
        }

        // ---- 切り抜き ----

        private void ApplyCrop()
        {
            var r = _layer.Crop;
            if (_drag != Drag.None || r.IsEmpty) return;
            int x = (int)Math.Floor(r.X), y = (int)Math.Floor(r.Y);
            int w = Math.Min(_state.Image.PixelWidth, (int)Math.Ceiling(r.Right)) - x;
            int h = Math.Min(_state.Image.PixelHeight, (int)Math.Ceiling(r.Bottom)) - y;
            if (w < 1 || h < 1) return;
            var area = new Rect(0, 0, w, h);
            var items = _state.Items.Select(a => a.Moved(new Vector(-x, -y))).Where(a => a.Bounds().IntersectsWith(area)).ToImmutableList();
            Push(new State(ImageIo.Crop(_state.Image, new Int32Rect(x, y, w, h)), items));
            SetTool(_toolBeforeCrop);
            if (_fit) Fit();
        }

        // ---- 文字 ----

        /// <summary>画像の上に入力欄を重ねる。index >= 0 はその文字を直す</summary>
        private void BeginText(Point at, int index)
        {
            var s = App.Settings;
            var a = index >= 0
                ? _state.Items[index]
                : new Annot(AnnotKind.Text, _color, 0, ImmutableArray.Create(at)) { FontSize = Math.Clamp(s.EditorFontSize, 10, 96), Font = s.EditorFont };
            var brush = Ui.Br(a.Color);
            var box = new TextBox
            {
                Text = a.Text, AcceptsReturn = true, FontSize = a.FontSize, FontFamily = Annot.Family(a.Font),
                Foreground = brush, CaretBrush = brush, Padding = new Thickness(0), MinWidth = a.FontSize * 2, MinHeight = 0,
            };
            box.SetResourceReference(StyleProperty, "BareTextBox");
            Ui.AutomationName(box, Loc.T("tool.text"));
            box.Loaded += (_, _) =>
            {
                box.Focus();
                box.CaretIndex = box.Text.Length;
            };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
                e.Handled = true;
                CommitText();
                _host.Focus();
            };
            box.LostKeyboardFocus += (_, e) =>
            {
                // 別のソフトへ移った時と、欄の右クリックのメニューでは確定しない
                if (_box == box && e.NewFocus is not (null or System.Windows.Controls.ContextMenu or MenuItem)) CommitText();
            };

            double line = 1 / _scale.ScaleX;
            var frame = new Border { Child = box, BorderThickness = new Thickness(line) };
            frame.SetResourceReference(Border.BorderBrushProperty, "Accent");
            // 入力欄の中の文字は左に 2 空くので、確定した文字と同じ位置になるようにずらす
            Canvas.SetLeft(frame, a.Points[0].X - 2 - line);
            Canvas.SetTop(frame, a.Points[0].Y - line);

            (_box, _boxAnnot, _boxIndex) = (box, a, index);
            _layer.Hidden = index;
            _textLayer.Children.Add(frame);
            ShowHint();
        }

        private void CommitText()
        {
            if (EndText() is not { } ended) return;
            var (text, a, index) = ended;
            if (text.Length == 0)
            {
                if (index >= 0)
                {
                    _selected = -1;
                    Push(_state.Items.RemoveAt(index));
                }
            }
            else if (index < 0) Push(_state.Items.Add(a with { Text = text }));
            else if (text != a.Text) Push(_state.Items.SetItem(index, a with { Text = text }));
        }

        private void CancelText() => EndText();

        /// <summary>入力欄を片付けて、打った内容を返す（開いていなければ null）</summary>
        private (string Text, Annot Annot, int Index)? EndText()
        {
            if (_box is not { } box) return null;
            _box = null;
            var text = box.Text.Replace("\r\n", "\n").TrimEnd();
            _textLayer.Children.Clear();
            _layer.Hidden = -1;
            ShowHint();
            return (text, _boxAnnot!, _boxIndex);
        }
    }
}
