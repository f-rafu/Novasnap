using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;
using D = System.Drawing;

namespace Novasnap.UI
{
    /// <summary>囲んだ結果。DelaySeconds &gt; 0 なら、その秒数の後に撮り直す</summary>
    public sealed record PickInfo(string Mode, D.Rectangle Rect, D.Point[]? Path, string? App, bool Pin, int DelaySeconds);

    /// <summary>
    /// 止めた画面の上で範囲を選ぶ。モニターごとに 1 枚ずつ出し、位置は画面の物理ピクセルで扱う。
    /// 簡易パネルは、キーを押した時にカーソルがあった画面に出す
    /// </summary>
    public sealed class CaptureOverlay
    {
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);

        private static AppSettings S => App.Settings;

        private readonly Shot _shot;
        private readonly List<Pane> _panes = new();
        private readonly TaskCompletionSource<PickInfo?> _done = new();
        private string _mode;
        private bool _pin;
        private D.Point? _start;
        private List<D.Point>? _path;
        private bool _closed;

        /// <summary>モニターごとの範囲（画面の座標）</summary>
        private List<D.Rectangle> _screens = new();
        // ---- 四角への吸い付き（四角形の撮り方） ----
        private const int ClickPx = 4;
        private RectFinder? _finder;
        private bool _preparing;
        /// <summary>ホイールで広げた段。一番小さい四角（_inner）が変わったら 0 に戻る</summary>
        private int _level, _wheel;
        private D.Rectangle _inner;
        private (D.Point At, List<D.Rectangle> Rects)? _around;

        /// <summary>見た目の確認用に、カーソルの位置を固定する</summary>
        private D.Point? _fakeCursor;

        private CaptureOverlay(Shot shot, string mode, bool pin)
        {
            _shot = shot;
            _mode = mode;
            _pin = pin;
        }

        private D.Point Cursor
        {
            get
            {
                if (_fakeCursor is { } f) return f;
                Native.GetCursorPos(out var p);
                return new D.Point(p.X, p.Y);
            }
        }

        public static Task<PickInfo?> Pick(Shot shot, string mode, bool pin)
        {
            var o = new CaptureOverlay(shot, mode, pin);
            var monitors = Monitors.All();
            o._screens = monitors.Select(m => m.Bounds).ToList();
            var c = o.Cursor;
            var home = Monitors.FromPoint(c.X, c.Y, monitors);
            foreach (var m in monitors)
            {
                var pane = new Pane(o, m, m.DeviceName == home.DeviceName);
                o._panes.Add(pane);
                pane.Show();
            }
            var first = o._panes.First(p => p.Home);
            ForceForeground(first);
            o.Update();
            o.Prepare();
            return o._done.Task;
        }

        /// <summary>見た目の確認用。指定の位置に 1 枚だけ出し、選んでいる途中の形にする</summary>
        public static Window ForSnapshot(Shot shot, MonitorInfo monitor, string mode, D.Point start, D.Point cursor, bool snap = false)
        {
            var o = new CaptureOverlay(shot, mode, false) { _fakeCursor = cursor, _screens = new List<D.Rectangle> { monitor.Bounds } };
            var pane = new Pane(o, monitor, true) { ShowActivated = false };
            o._panes.Add(pane);
            // snap: 選び始める前の、四角に吸い付いた所
            if (snap) o._finder = o.BuildFinder();
            else if (mode == Modes.Rect) o._start = start;
            if (mode == Modes.Free)
                o._path = Enumerable.Range(0, 60).Select(i => new D.Point(
                    (start.X + cursor.X) / 2 + (int)(Math.Cos(i / 59.0 * 5.6) * (cursor.X - start.X) / 2),
                    (start.Y + cursor.Y) / 2 + (int)(Math.Sin(i / 59.0 * 5.6) * (cursor.Y - start.Y) / 2))).ToList();
            pane.ContentRendered += (_, _) => o.Update();
            return pane;
        }

        /// <summary>ほかのアプリが手前でも、キーを受け取れるようにする</summary>
        private static void ForceForeground(Window w)
        {
            var h = new WindowInteropHelper(w).Handle;
            var front = Native.GetForegroundWindow();
            uint other = front == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(front, out _);
            uint me = Native.GetCurrentThreadId();
            bool attached = other != 0 && other != me && AttachThreadInput(me, other, true);
            try
            {
                Native.SetForegroundWindow(h);
                BringWindowToTop(h);
                w.Activate();
                w.Focus();
            }
            finally
            {
                if (attached) AttachThreadInput(me, other, false);
            }
        }

        // =====================================================================
        // 操作
        // =====================================================================

        private void SetMode(string mode)
        {
            if (_closed) return;
            _mode = mode;
            _start = null;
            _path = null;
            // 全画面は、パネルで選んだ時点で撮る
            if (mode == Modes.Full) { Finish(_shot.Area); return; }
            foreach (var p in _panes) p.SyncBar(_mode, _pin);
            Update();
        }

        private void SetPin(bool pin)
        {
            _pin = pin;
            foreach (var p in _panes) p.SyncBar(_mode, _pin);
        }

        private void SetSnap(bool on)
        {
            if (_closed || _mode != Modes.Rect) return;
            S.SnapRect = on;
            App.SettingsChanged();
            App.ReloadCaptureSettings();
            _level = 0;
            Prepare();
            foreach (var p in _panes) p.SyncBar(_mode, _pin);
            Update();
        }

        private void Delay(int seconds) => End(new PickInfo(_mode, D.Rectangle.Empty, null, null, _pin, seconds));

        private void Down()
        {
            if (_closed) return;
            var c = Cursor;
            switch (_mode)
            {
                case Modes.Full:
                    Finish(_shot.Area);
                    break;
                case Modes.Window:
                    FinishWindow(c);
                    break;
                case Modes.Free:
                    _path = new List<D.Point> { c };
                    Update();
                    break;
                default:
                    if (_start == null) _start = c;
                    else FinishRect(c);
                    Update();
                    break;
            }
        }

        private void Up()
        {
            if (_closed) return;
            if (_mode == Modes.Rect && _start is { } s)
            {
                var c = Cursor;
                // 吸い付いている四角の上のクリックは、その四角を撮る
                if (IsClick(s, c) && Hit(s) is { } hit) { Finish(hit); return; }
                var r = RectOf(s, c);
                // クリックだけなら始点にして、もう一度クリックで終点を決める
                if (r.Width >= 4 && r.Height >= 4) Finish(Selection(s, c));
            }
            else if (_mode == Modes.Free && _path != null) FinishPath();
        }

        private void Enter()
        {
            var c = Cursor;
            switch (_mode)
            {
                case Modes.Free:
                    if (_path == null) Down(); else FinishPath();
                    break;
                case Modes.Rect:
                    if ((_start == null || IsClick(_start.Value, c)) && Hit(_start ?? c) is { } hit) Finish(hit);
                    else if (_start == null) Down();
                    else FinishRect(c);
                    break;
                default:
                    Down();
                    break;
            }
        }

        /// <summary>選び途中なら取り消し、そうでなければやめる</summary>
        private void Back()
        {
            if (_start != null || _path != null)
            {
                _start = null;
                _path = null;
                Update();
            }
            else End(null);
        }

        private void Moved()
        {
            if (_path != null && _path[^1] != Cursor) _path.Add(Cursor);
            Update();
        }

        private static D.Rectangle RectOf(D.Point a, D.Point b) =>
            D.Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);

        private void FinishRect(D.Point end)
        {
            var s = _start!.Value;
            var r = RectOf(s, end);
            if (r.Width >= 2 && r.Height >= 2) Finish(Selection(s, end));
        }

        // =====================================================================
        // 四角への吸い付き
        // =====================================================================

        /// <summary>辺を拾っておく（画面を出すのは待たせない。終わるまでは吸い付かない）</summary>
        private async void Prepare()
        {
            if (_preparing || !S.SnapRect) return;
            _preparing = true;
            try
            {
                _finder = await Task.Run(BuildFinder);
                Update();
            }
            catch (Exception e) { App.Log(e); }
        }

        private RectFinder BuildFinder()
        {
            var image = _shot.Image;
            int w = image.PixelWidth, h = image.PixelHeight;
            var pixels = new byte[w * h * 4];
            image.CopyPixels(pixels, w * 4, 0);
            return RectFinder.From(pixels, w, h, _screens.Select(ToImage).ToList());
        }

        private D.Rectangle ToImage(D.Rectangle r) => new(r.X - _shot.Area.X, r.Y - _shot.Area.Y, r.Width, r.Height);

        /// <summary>Ctrl を押している間は吸い付かない</summary>
        private bool Snapping => _mode == Modes.Rect && S.SnapRect && _finder != null
            && (_fakeCursor != null || (Native.GetAsyncKeyState(0x11 /* VK_CONTROL */) & 0x8000) == 0);

        private static bool IsClick(D.Point a, D.Point b) => Math.Abs(a.X - b.X) < ClickPx && Math.Abs(a.Y - b.Y) < ClickPx;

        /// <summary>点を囲む四角（小さい順。画面の座標）</summary>
        private List<D.Rectangle> Around(D.Point c)
        {
            if (_around is { } a && a.At == c) return a.Rects;
            var w = _shot.WindowAt(c.X, c.Y);
            // デスクトップ（画面を丸ごと覆うシェルの窓）は外形の候補にしない
            D.Rectangle? window = w == null || w.Shell && _screens.Any(w.Bounds.Contains) ? null : ToImage(w.Bounds);
            var list = _finder!.RectsAt(c.X - _shot.Area.X, c.Y - _shot.Area.Y, window)
                .Select(r => new D.Rectangle(r.X + _shot.Area.X, r.Y + _shot.Area.Y, r.Width, r.Height)).ToList();
            _around = (c, list);
            return list;
        }

        /// <summary>点で吸い付く四角（吸い付かない・四角が無ければ null）</summary>
        private D.Rectangle? Hit(D.Point c)
        {
            if (!Snapping) return null;
            var list = Around(c);
            var inner = list.Count > 0 ? list[0] : D.Rectangle.Empty;
            if (inner != _inner)
            {
                _inner = inner;
                _level = 0;
            }
            if (list.Count == 0) return null;
            _level = Math.Clamp(_level, 0, list.Count - 1);
            return list[_level];
        }

        /// <summary>始点と終点で作る範囲。吸い付く時は、それぞれの角を近くの辺に寄せる</summary>
        private D.Rectangle Selection(D.Point a, D.Point b)
        {
            var raw = RectOf(a, b);
            if (!Snapping) return raw;
            int ox = _shot.Area.X, oy = _shot.Area.Y;
            // 左右上下の辺を持っている方の点の近くで探す
            var (l, r) = a.X <= b.X ? (a, b) : (b, a);
            var (t, u) = a.Y <= b.Y ? (a, b) : (b, a);
            int left = ox + _finder!.SnapX(raw.Left - ox, l.Y - oy, false), right = ox + _finder.SnapX(raw.Right - ox, r.Y - oy, true);
            int top = oy + _finder.SnapY(t.X - ox, raw.Top - oy, false), bottom = oy + _finder.SnapY(u.X - ox, raw.Bottom - oy, true);
            // 両端が寄ってつぶれる向きは、寄せない
            if (right - left < ClickPx) (left, right) = (raw.Left, raw.Right);
            if (bottom - top < ClickPx) (top, bottom) = (raw.Top, raw.Bottom);
            return D.Rectangle.FromLTRB(left, top, right, bottom);
        }

        /// <summary>入れ子の四角を広げる（正）・狭める（負）</summary>
        private void Step(int steps)
        {
            if (_closed || _start != null || _panes.Any(p => p.OverBar)) return;
            var c = Cursor;
            if (Hit(c) == null) return;
            _level = Math.Clamp(_level + steps, 0, Around(c).Count - 1);
            Update();
        }

        private void Wheel(int delta)
        {
            _wheel += delta;
            int steps = _wheel / Mouse.MouseWheelDeltaForOneLine;
            if (steps == 0) return;
            _wheel -= steps * Mouse.MouseWheelDeltaForOneLine;
            Step(steps);
        }

        private void FinishPath()
        {
            var path = _path!;
            var r = D.Rectangle.FromLTRB(path.Min(p => p.X), path.Min(p => p.Y), path.Max(p => p.X) + 1, path.Max(p => p.Y) + 1);
            if (path.Count < 3 || r.Width < 4 || r.Height < 4)
            {
                _path = null;
                Update();
                return;
            }
            End(new PickInfo(_mode, r, path.ToArray(), null, _pin, 0));
        }

        private (D.Rectangle Rect, string? App) WindowUnder(D.Point c)
        {
            var w = _shot.WindowAt(c.X, c.Y);
            // 何も無い所は、その画面全体
            if (w == null) return (Monitors.FromPoint(c.X, c.Y).Bounds, null);
            var r = w.Bounds;
            r.Intersect(_shot.Area);
            return (r, w.Shell || w.Own ? null : w.Name);
        }

        private void FinishWindow(D.Point c)
        {
            var (r, app) = WindowUnder(c);
            End(new PickInfo(_mode, r, null, app, _pin, 0));
        }

        private void Finish(D.Rectangle r) => End(new PickInfo(_mode, r, null, null, _pin, 0));

        private void End(PickInfo? result)
        {
            if (_closed) return;
            _closed = true;
            foreach (var p in _panes) p.Close();
            _panes.Clear();
            _done.TrySetResult(result);
        }

        private void Update()
        {
            if (_closed) return;
            var c = Cursor;
            bool overBar = _panes.Any(p => p.OverBar);
            D.Rectangle? focus = null;
            string? tag = null;
            var info = $"{c.X}, {c.Y}";
            if (_mode == Modes.Rect && _start is { } s)
            {
                var r = IsClick(s, c) ? Hit(s) ?? RectOf(s, c) : Selection(s, c);
                focus = r;
                info = $"{r.Width} × {r.Height}";
            }
            else if (_mode == Modes.Rect && !overBar && Hit(c) is { } under)
            {
                focus = under;
                info = $"{under.Width} × {under.Height}";
            }
            else if (_mode == Modes.Window && !overBar)
            {
                var (r, app) = WindowUnder(c);
                focus = r;
                tag = app;
                info = $"{r.Width} × {r.Height}";
            }
            else if (_mode == Modes.Full && !overBar)
            {
                focus = S.FullScope == "cursor" ? Monitors.FromPoint(c.X, c.Y).Bounds : _shot.Area;
                info = $"{focus.Value.Width} × {focus.Value.Height}";
            }
            foreach (var p in _panes) p.Draw(c, focus, _mode == Modes.Free ? _path : null, tag, info, _mode, !overBar);
        }

        // =====================================================================
        // モニター 1 台ぶん
        // =====================================================================

        private sealed class Pane : ScreenDataCalc.UI.MonitorWindow
        {
            private const int Zoom = 8, ZoomPx = 15;

            private readonly CaptureOverlay _o;
            public readonly bool Home;

            private readonly Path _dim = new() { IsHitTestVisible = false };
            private readonly Rectangle _frame = new() { IsHitTestVisible = false, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
            private readonly Polyline _free = new() { IsHitTestVisible = false, StrokeThickness = 2, Visibility = Visibility.Collapsed };
            private readonly Line _h = new() { IsHitTestVisible = false }, _v = new() { IsHitTestVisible = false };
            private readonly Border _tag, _tip;
            private readonly TextBlock _tagText, _tipText;
            private readonly Rectangle _zoom = new() { Width = ZoomPx * Zoom, Height = ZoomPx * Zoom };
            /// <summary>拡大鏡に映す場所。動くたびに画像を作り直さず、見る範囲だけ変える</summary>
            private readonly ImageBrush _zoomBrush = new() { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            private readonly FrameworkElement _zoomBox;
            private readonly Canvas _canvas = new();

            private Border? _bar;
            private TextBlock? _hint;
            private readonly Dictionary<string, ToggleButton> _modeButtons = new();
            private ToggleButton? _pinButton, _snapButton;
            private readonly System.Windows.Media.Imaging.BitmapSource? _image;

            public bool OverBar => _bar?.IsMouseOver == true;

            public Pane(CaptureOverlay o, MonitorInfo m, bool home) : base(m, false)
            {
                _o = o;
                Home = home;
                AllowsTransparency = false;
                Background = Brushes.Black;
                Cursor = Cursors.Cross;
                Look.Language(this);
                SetResourceReference(FontFamilyProperty, "UiFont");
                SetResourceReference(FontSizeProperty, "BaseFontSize");
                _image = o._shot.Crop(m.Bounds);

                var accent = Ui.ThemeColor("Accent", Colors.DodgerBlue);
                _dim.Fill = new SolidColorBrush(Color.FromArgb((byte)(255 * S.DimPercent / 100), 0, 0, 0));
                _frame.SetResourceReference(Shape.StrokeProperty, "Accent");
                _free.SetResourceReference(Shape.StrokeProperty, "Accent");
                _free.Fill = new SolidColorBrush(Color.FromArgb(0x22, accent.R, accent.G, accent.B));
                _free.StrokeLineJoin = PenLineJoin.Round;
                var guide = new SolidColorBrush(Color.FromArgb(0xB0, accent.R, accent.G, accent.B));
                foreach (var l in new[] { _h, _v })
                {
                    l.Stroke = guide;
                    l.StrokeThickness = 1;
                    l.StrokeDashArray = new DoubleCollection { 4, 3 };
                }

                _tagText = Ui.Text("", "AccentFg", 12, bold: true);
                _tag = new Border { Child = _tagText, Padding = new Thickness(8, 3, 8, 3), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
                _tag.SetResourceReference(Border.BackgroundProperty, "Accent");
                _tag.CornerRadius = Ui.Radius("RadiusM");

                // 座標・大きさと拡大鏡
                _tipText = Ui.Text("", "Text", 12, num: true);
                _tipText.HorizontalAlignment = HorizontalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(_zoom, BitmapScalingMode.NearestNeighbor);
                _zoomBrush.ImageSource = _image;
                _zoom.Fill = _zoomBrush;
                var cross = new Canvas { Width = _zoom.Width, Height = _zoom.Height, IsHitTestVisible = false };
                var dot = new Rectangle { Width = Zoom + 2, Height = Zoom + 2, StrokeThickness = 1 };
                dot.SetResourceReference(Shape.StrokeProperty, "Accent");
                Canvas.SetLeft(dot, ZoomPx / 2 * Zoom - 1);
                Canvas.SetTop(dot, ZoomPx / 2 * Zoom - 1);
                cross.Children.Add(dot);
                var zoomGrid = new Grid { Background = Brushes.Black, Margin = new Thickness(0, 0, 0, 4) };
                zoomGrid.Children.Add(_zoom);
                zoomGrid.Children.Add(cross);
                _zoomBox = zoomGrid;
                var tipStack = new StackPanel();
                tipStack.Children.Add(_zoomBox);
                tipStack.Children.Add(_tipText);
                _tip = new Border { Child = tipStack, Padding = new Thickness(5), BorderThickness = new Thickness(1), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
                _tip.SetResourceReference(Border.BackgroundProperty, "Bg1");
                _tip.SetResourceReference(Border.BorderBrushProperty, "Line2");
                _tip.CornerRadius = Ui.Radius("RadiusL");

                foreach (var e in new UIElement[] { _dim, _h, _v, _frame, _free, _tag, _tip }) _canvas.Children.Add(e);
                var root = new Grid { Background = Brushes.Black };
                root.Children.Add(new Image { Source = _image, Stretch = Stretch.Fill });
                root.Children.Add(_canvas);
                if (home) root.Children.Add(BuildBar());
                Content = root;

                MouseMove += (_, _) => _o.Moved();
                MouseLeftButtonDown += (_, e) => { CaptureMouse(); _o.Down(); e.Handled = true; };
                MouseLeftButtonUp += (_, e) => { ReleaseMouseCapture(); _o.Up(); e.Handled = true; };
                MouseRightButtonDown += (_, e) => { _o.Back(); e.Handled = true; };
                MouseWheel += (_, e) => { _o.Wheel(e.Delta); e.Handled = true; };
                PreviewKeyDown += OnKey;
                // Ctrl を離した時も、すぐ吸い付いた表示に戻す
                PreviewKeyUp += (_, e) => { if (e.Key is Key.LeftCtrl or Key.RightCtrl) _o.Update(); };
                SizeChanged += (_, _) => _o.Update();
                // 窓を閉じる操作（Alt+F4）でも、撮影をやめた扱いにする
                Closed += (_, _) => _o.End(null);
            }

            /// <summary>パネル内のアイコンの線（共通より少し太くして読みやすくする）</summary>
            private const double IconStroke = 1.8;

            /// <summary>
            /// パネル用の濃いスタイル: 元の見た目のまま、文字を Text・少し太めにする。
            /// スタイルで当てるので、選択中などのトリガーはそのまま効く
            /// </summary>
            private Style Strong(Type type, string basedOn)
            {
                var style = new Style(type, (Style)FindResource(basedOn));
                style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Text")));
                style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Medium));
                return style;
            }

            private FrameworkElement BuildBar()
            {
                bool side = S.BarPosition is "left" or "right";
                var chip = Strong(typeof(ToggleButton), "ChipToggle");
                var ghost = Strong(typeof(Button), "GhostButton");
                var panel = new StackPanel { Orientation = side ? Orientation.Vertical : Orientation.Horizontal };

                void Gap()
                {
                    var line = new Rectangle { Margin = side ? new Thickness(4, 6, 4, 6) : new Thickness(8, 4, 8, 4) };
                    if (side) line.Height = 1; else line.Width = 1;
                    line.SetResourceReference(Shape.FillProperty, "Line2");
                    panel.Children.Add(line);
                }
                void Add(FrameworkElement e)
                {
                    e.Margin = new Thickness(2);
                    if (side) e.HorizontalAlignment = HorizontalAlignment.Stretch;
                    panel.Children.Add(e);
                }

                int number = 1;
                foreach (var mode in S.BarModes)
                {
                    var key = mode;
                    var b = new ToggleButton { MinHeight = 32, MinWidth = 36, ToolTip = $"{Loc.T("mode." + key)}（{number++}）", Style = chip };
                    Glyphs.Put(b, GlyphOf(key), S.BarLabels ? Loc.T("mode." + key) : null, stroke: IconStroke);
                    Ui.AutomationName(b, Loc.T("mode." + key));
                    b.Click += (_, _) => _o.SetMode(key);
                    _modeButtons[key] = b;
                    Add(b);
                }
                if (S.BarDelay)
                {
                    Gap();
                    var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    var clock = Glyphs.Make(Glyphs.Clock, stroke: IconStroke);
                    clock.ToolTip = Loc.T("bar.delay");
                    clock.Margin = new Thickness(2, 0, 2, 0);
                    row.Children.Add(clock);
                    foreach (var sec in new[] { 3, 5, 10 })
                    {
                        var s = sec;
                        var b = Ui.Btn(s.ToString(), tip: Loc.T("bar.delaySec", s), click: () => _o.Delay(s));
                        b.Style = ghost;
                        b.MinHeight = 32;
                        b.Padding = new Thickness(6, 3, 6, 3);
                        b.MinWidth = 28;
                        Ui.AutomationName(b, Loc.T("bar.delaySec", s));
                        row.Children.Add(b);
                    }
                    Add(row);
                }
                Gap();
                _snapButton = new ToggleButton { MinHeight = 32, MinWidth = 36, ToolTip = Loc.T("bar.snapTip"), Style = chip };
                Glyphs.Put(_snapButton, Glyphs.Snap, S.BarLabels ? Loc.T("bar.snap") : null, stroke: IconStroke);
                Ui.AutomationName(_snapButton, Loc.T("bar.snap"));
                ToolTipService.SetShowOnDisabled(_snapButton, true);
                _snapButton.Click += (_, _) => _o.SetSnap(_snapButton.IsChecked == true);
                Add(_snapButton);
                if (S.BarPin)
                {
                    _pinButton = new ToggleButton { MinHeight = 32, MinWidth = 36, ToolTip = Loc.T("bar.pinTip"), Style = chip };
                    Glyphs.Put(_pinButton, Glyphs.Pin, S.BarLabels ? Loc.T("bar.pin") : null, stroke: IconStroke);
                    Ui.AutomationName(_pinButton, Loc.T("bar.pin"));
                    _pinButton.Click += (_, _) => _o.SetPin(_pinButton.IsChecked == true);
                    Add(_pinButton);
                }
                Gap();
                var close = new Button { MinHeight = 32, MinWidth = 36, Padding = new Thickness(6), ToolTip = Loc.T("bar.close"), Style = ghost };
                Glyphs.Put(close, Glyphs.Close, stroke: IconStroke);
                Ui.AutomationName(close, Loc.T("bar.close"));
                close.Click += (_, _) => _o.End(null);
                Add(close);

                _bar = new Border
                {
                    Child = panel, Padding = new Thickness(5), BorderThickness = new Thickness(1), Cursor = Cursors.Arrow,
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                _bar.SetResourceReference(Border.BackgroundProperty, "Bg1");
                _bar.SetResourceReference(Border.BorderBrushProperty, "Line2");
                _bar.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
                _bar.CornerRadius = Ui.Radius("RadiusXL");
                _bar.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45 };
                // パネルの上の操作は、範囲選びにしない
                _bar.MouseLeftButtonDown += (_, e) => e.Handled = true;
                _bar.MouseLeftButtonUp += (_, e) => e.Handled = true;
                _bar.MouseEnter += (_, _) => _o.Update();
                _bar.MouseLeave += (_, _) => _o.Update();

                _hint = Ui.Text("", "Text", 12);
                _hint.TextAlignment = TextAlignment.Center;
                _hint.TextWrapping = TextWrapping.Wrap;
                _hint.TextTrimming = TextTrimming.None;
                var hintBox = new Border { Child = _hint, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 8, 0, 8), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 760 };
                hintBox.SetResourceReference(Border.BackgroundProperty, "Bg0");
                hintBox.Opacity = 0.92;
                hintBox.CornerRadius = Ui.Radius("RadiusL");

                var host = new StackPanel { Margin = new Thickness(16) };
                bool bottom = S.BarPosition == "bottom";
                if (side)
                {
                    // 左右に置く時は、説明は上の中央に分ける
                    host.Children.Add(_bar);
                    host.HorizontalAlignment = S.BarPosition == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    host.VerticalAlignment = VerticalAlignment.Center;
                    hintBox.VerticalAlignment = VerticalAlignment.Top;
                    hintBox.Margin = new Thickness(0, 16, 0, 0);
                    var both = new Grid();
                    both.Children.Add(hintBox);
                    both.Children.Add(host);
                    Ui.FadeIn(host);
                    SyncBar(_o._mode, _o._pin);
                    return both;
                }
                host.HorizontalAlignment = HorizontalAlignment.Center;
                host.VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                if (bottom) { host.Children.Add(hintBox); host.Children.Add(_bar); }
                else { host.Children.Add(_bar); host.Children.Add(hintBox); }
                Ui.FadeIn(host, bottom ? 10 : -10);
                SyncBar(_o._mode, _o._pin);
                return host;
            }

            private static string GlyphOf(string mode) => mode switch
            {
                Modes.Window => Glyphs.Window,
                Modes.Full => Glyphs.Full,
                Modes.Free => Glyphs.Free,
                _ => Glyphs.Rect,
            };

            public void SyncBar(string mode, bool pin)
            {
                foreach (var (k, b) in _modeButtons) b.IsChecked = k == mode;
                if (_pinButton != null) _pinButton.IsChecked = pin;
                if (_snapButton != null)
                {
                    // 四角形の撮り方の時だけ効く
                    _snapButton.IsChecked = S.SnapRect;
                    _snapButton.IsEnabled = mode == Modes.Rect;
                    _snapButton.Opacity = _snapButton.IsEnabled ? 1 : 0.4;
                }
                var how = mode == Modes.Rect && S.SnapRect ? Loc.T("hint.rectSnap") : Loc.T("hint." + mode);
                if (_hint != null) _hint.Text = how + "\n" + Loc.T("hint.keys");
            }

            private void OnKey(object sender, KeyEventArgs e)
            {
                bool onButton = Keyboard.FocusedElement is ButtonBase;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key is Key.LeftCtrl or Key.RightCtrl) { _o.Update(); return; }
                if (key == Key.Escape) { _o.Back(); e.Handled = true; return; }
                int n = key is >= Key.D1 and <= Key.D9 ? key - Key.D1 : key is >= Key.NumPad1 and <= Key.NumPad9 ? key - Key.NumPad1 : -1;
                if (n >= 0 && n < S.BarModes.Count) { _o.SetMode(S.BarModes[n]); e.Handled = true; return; }
                if (key == Key.P) { _o.SetPin(!_o._pin); e.Handled = true; return; }
                if (key == Key.S) { _o.SetSnap(!S.SnapRect); e.Handled = true; return; }
                if (key is Key.PageUp or Key.PageDown) { _o.Step(key == Key.PageUp ? 1 : -1); e.Handled = true; return; }
                if (onButton) return;   // パネルのボタンの操作（Enter / Space / 矢印）はそのまま
                int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
                var c = _o.Cursor;
                switch (key)
                {
                    case Key.Enter: case Key.Space: _o.Enter(); break;
                    case Key.Left: Native.SetCursorPos(c.X - step, c.Y); _o.Moved(); break;
                    case Key.Right: Native.SetCursorPos(c.X + step, c.Y); _o.Moved(); break;
                    case Key.Up: Native.SetCursorPos(c.X, c.Y - step); _o.Moved(); break;
                    case Key.Down: Native.SetCursorPos(c.X, c.Y + step); _o.Moved(); break;
                    default: return;
                }
                e.Handled = true;
            }

            public void Draw(D.Point c, D.Rectangle? focus, List<D.Point>? path, string? tag, string info, string mode, bool pointer)
            {
                double w = ActualWidth, h = ActualHeight;
                if (w <= 0 || h <= 0) return;
                var full = new RectangleGeometry(new Rect(0, 0, w, h));
                Geometry hole = Geometry.Empty;
                _frame.Visibility = _free.Visibility = _tag.Visibility = Visibility.Collapsed;

                if (focus is { } r && r.Width > 0 && r.IntersectsWith(Monitor.Bounds))
                {
                    var rect = new Rect(ToLocal(r.Left, r.Top), ToLocal(r.Right, r.Bottom));
                    hole = new RectangleGeometry(rect);
                    var shown = Rect.Intersect(rect, new Rect(0, 0, w, h));
                    _frame.Visibility = Visibility.Visible;
                    Canvas.SetLeft(_frame, shown.X);
                    Canvas.SetTop(_frame, shown.Y);
                    _frame.Width = Math.Max(1, shown.Width);
                    _frame.Height = Math.Max(1, shown.Height);
                    if (!string.IsNullOrEmpty(tag))
                    {
                        _tagText.Text = tag;
                        _tag.Visibility = Visibility.Visible;
                        Canvas.SetLeft(_tag, shown.X + 6);
                        Canvas.SetTop(_tag, shown.Y + 6);
                    }
                }
                if (path is { Count: > 1 })
                {
                    var points = new PointCollection(path.Select(p => ToLocal(p.X, p.Y)));
                    _free.Points = points;
                    _free.Visibility = Visibility.Visible;
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        g.BeginFigure(points[0], true, true);
                        g.PolyLineTo(points.Skip(1).ToList(), true, true);
                    }
                    hole = geo;
                }
                _dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, hole);

                bool here = pointer && Monitor.Bounds.Contains(c);
                bool aim = mode is Modes.Rect or Modes.Free;
                _h.Visibility = _v.Visibility = here && aim && S.ShowGuides ? Visibility.Visible : Visibility.Collapsed;
                bool zoom = aim && S.ShowMagnifier && _image != null;
                _tip.Visibility = here && (zoom || S.ShowSize) ? Visibility.Visible : Visibility.Collapsed;
                if (!here) return;

                var lp = ToLocal(c.X + 0.5, c.Y + 0.5);
                _h.X1 = 0; _h.X2 = w; _h.Y1 = _h.Y2 = lp.Y;
                _v.Y1 = 0; _v.Y2 = h; _v.X1 = _v.X2 = lp.X;
                _tipText.Text = info;
                _tipText.Visibility = S.ShowSize ? Visibility.Visible : Visibility.Collapsed;
                _zoomBox.Visibility = zoom ? Visibility.Visible : Visibility.Collapsed;
                // 画面の端では足りない分が下の黒になる
                if (zoom) _zoomBrush.Viewbox = new Rect(c.X - Monitor.Bounds.X - ZoomPx / 2, c.Y - Monitor.Bounds.Y - ZoomPx / 2, ZoomPx, ZoomPx);
                _tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double tw = _tip.DesiredSize.Width, th = _tip.DesiredSize.Height;
                double tx = lp.X + 18, ty = lp.Y + 18;
                if (tx + tw > w) tx = lp.X - 18 - tw;
                if (ty + th > h) ty = lp.Y - 18 - th;
                Canvas.SetLeft(_tip, tx);
                Canvas.SetTop(_tip, ty);
            }
        }
    }
}
