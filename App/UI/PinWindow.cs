using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;
using D = System.Drawing;

namespace Novasnap.UI
{
    /// <summary>
    /// 参考表示: 撮った画像を画面に貼って置く小さい窓（保存はしない）。
    /// 普通の窓として扱う（タスクバー・Alt+Tab に出る）が、タイトルの帯は無く全面が画像。最小化と閉じるは乗せた時だけ右上に出す。
    /// ドラッグで移動・ホイールで拡大縮小・Ctrl+ホイールで透け具合・Ctrl+M で最小化・Esc で閉じる・右クリックでメニュー。
    /// 動く GIF は繰り返し動かす（コピー・編集は今のコマ）
    /// </summary>
    public sealed class PinWindow : Window
    {
        /// <summary>影を描くための余白</summary>
        private const double Pad = 10;
        private static readonly List<PinWindow> All = new();

        private readonly BitmapSource _image;
        /// <summary>動く GIF の時だけ</summary>
        private readonly GifPlayer? _gif;
        private readonly Image _view;
        /// <summary>画像を囲む枠（枠線と影）</summary>
        private readonly Border _frame;
        private readonly TextBlock _badgeText;
        private readonly Border _badge;
        /// <summary>右上の最小化・閉じる</summary>
        private readonly Border _caption;
        private double _zoom = 1;
        private bool _offscreen;
        /// <summary>右クリックメニューに、今の値を映す</summary>
        private Action _syncMenu = () => { };

        public static PinWindow Open(BitmapSource image, D.Point? at = null) => Put(new PinWindow(image, at));

        /// <summary>画像ファイルを参考表示する（動く GIF は動かす）。読めなければ例外</summary>
        public static PinWindow OpenPath(string path) => GifPlayer.TryCreate(File.ReadAllBytes(path)) is { } gif
            ? Put(new PinWindow(gif.Image, null, gif))
            : Open(ImageIo.Load(path));

        private static PinWindow Put(PinWindow w)
        {
            All.Add(w);
            w.Show();
            w.Activate();
            return w;
        }

        /// <summary>まとめて開いた時に、index 個目を右下へずらす</summary>
        public void Cascade(int index)
        {
            Left += 28 * index;
            Top += 28 * index;
        }

        /// <summary>設定の「不透明度」を、開いている参考表示にも当てる（ホイールで変えた値は上書きする）</summary>
        public static void ApplyOpacity()
        {
            foreach (var w in All) w.Opacity = App.Settings.PinOpacity / 100.0;
        }

        /// <summary>設定の「枠線と影」を、開いている参考表示にも当てる</summary>
        public static void ApplyBorder()
        {
            foreach (var w in All) w.SetBorder(App.Settings.PinBorder);
        }

        public static void CloseAll()
        {
            foreach (var w in All.ToList()) w.Close();
        }

        public static void OpenClipboard()
        {
            // コピーした GIF ファイルは、画像ではなくファイルとしてクリップボードに入っている
            if (ImageIo.GifFileFromClipboard() is { } file) OpenOrToast(file);
            else if (ImageIo.FromClipboard() is { } image) Open(image);
            else Toast.Error(Loc.T("pin.noImage"));
        }

        public static void OpenFile()
        {
            var d = new OpenFileDialog
            {
                Title = Loc.T("dialog.openImage"),
                Filter = Loc.T("dialog.images") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff",
                InitialDirectory = SavePaths.Root(App.Settings),
                AddToRecent = false,
            };
            if (d.ShowDialog() == true) OpenOrToast(d.FileName);
        }

        private static void OpenOrToast(string path)
        {
            try { OpenPath(path); }
            catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                Toast.Error(Loc.T("editor.openFailed", e.Message));
            }
        }

        /// <summary>見た目の確認用。hover はマウスを乗せた時の形</summary>
        public static PinWindow ForSnapshot(BitmapSource image, bool hover = false)
        {
            var w = new PinWindow(image, null) { _offscreen = true };
            if (hover) w.Loaded += (_, _) => w.ShowCaption(true);
            return w;
        }

        /// <summary>見た目の確認用。画像ファイルを開いた形（動く GIF は動かす）</summary>
        public static PinWindow ForSnapshot(string path)
        {
            var gif = GifPlayer.TryCreate(File.ReadAllBytes(path));
            return new PinWindow(gif?.Image ?? ImageIo.Load(path), null, gif) { _offscreen = true };
        }

        /// <summary>見た目の確認用。開く時と同じように今の値を映したメニュー</summary>
        public ContextMenu MenuForSnapshot()
        {
            _syncMenu();
            return ContextMenu;
        }

        private PinWindow(BitmapSource image, D.Point? at, GifPlayer? gif = null)
        {
            var s = App.Settings;
            _image = image;
            _gif = gif;
            Title = Loc.T("pin.title", image.PixelWidth, image.PixelHeight);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            SetResourceReference(FontFamilyProperty, "UiFont");
            SetResourceReference(FontSizeProperty, "BaseFontSize");
            Look.Language(this);

            _view = new Image { Source = image, Stretch = Stretch.Fill, Width = image.PixelWidth, Height = image.PixelHeight };
            // 画像がボタンより小さくても、枠と画像の位置は変えない
            _frame = new Border { Child = _view, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            _frame.SetResourceReference(Border.BorderBrushProperty, "Accent");
            SetBorder(s.PinBorder);

            _badgeText = Ui.Text("", "Text", 12, num: true);
            _badge = new Border { Child = _badgeText, Padding = new Thickness(8, 3, 8, 3), Opacity = 0, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6) };
            _badge.SetResourceReference(Border.BackgroundProperty, "Bg1");
            _badge.CornerRadius = Ui.Radius("RadiusM");

            var root = new Grid { Margin = new Thickness(Pad) };
            root.Children.Add(_frame);
            root.Children.Add(_badge);
            _caption = Caption();
            root.Children.Add(_caption);
            Content = root;
            MouseEnter += (_, _) => ShowCaption(true);
            MouseLeave += (_, _) => ShowCaption(false);
            Opacity = s.PinOpacity / 100.0;
            ContextMenu = Menu();

            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                if (_offscreen) return;
                var p = at ?? Center();
                Native.SetWindowPos(h, Native.HWND_TOPMOST, p.X, p.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                Resize();
                // 画像の左上が、撮った場所に重なるようにする
                var dpi = VisualTreeHelper.GetDpi(this);
                double edge = Pad + (App.Settings.PinBorder ? 1 : 0);
                if (at != null)
                    Native.SetWindowPos(h, Native.HWND_TOPMOST, p.X - (int)Math.Round(edge * dpi.DpiScaleX), p.Y - (int)Math.Round(edge * dpi.DpiScaleY),
                        0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            };
            DpiChanged += (_, _) => Resize();
            Loaded += (_, _) => Ui.FadeIn(root, 0);
            Closed += (_, _) => All.Remove(this);
            if (_gif != null)
            {
                Loaded += (_, _) => _gif.Play();
                // 最小化している間は止める
                StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) _gif.Pause(); else _gif.Play(); };
                Closed += (_, _) => _gif.Dispose();
            }

            MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            MouseWheel += (_, e) =>
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) SetOpacity(Opacity + Math.Sign(e.Delta) * 0.1);
                else SetZoom(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1));
            };
            KeyDown += OnKey;
        }

        /// <summary>
        /// 右上の最小化・閉じる。画像の明るさに関係なく読めるように、透けない地と縁と影を持つ箱に載せる。
        /// キーボードは Ctrl+M / Esc があるので、フォーカスは取らない
        /// </summary>
        private Border Caption()
        {
            Button Make(string glyph, string key, string hover, Action act)
            {
                var style = new Style(typeof(Button), (Style)FindResource("GhostButton"));
                style.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("Text")));
                var over = new Trigger { Property = IsMouseOverProperty, Value = true };
                over.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension(hover)));
                style.Triggers.Add(over);
                var b = new Button { Style = style, Width = 30, Height = 26, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), ToolTip = Loc.T(key), Focusable = false };
                Glyphs.Put(b, glyph, stroke: 1.8);
                Ui.AutomationName(b, Loc.T(key));
                b.Click += (_, _) => act();
                return b;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Make(Glyphs.Minimize, "pin.minimize", "Text", Minimize));
            row.Children.Add(Make(Glyphs.Close, "pin.close", "Danger", Close));
            var box = new Border
            {
                Child = row, Padding = new Thickness(2), Margin = new Thickness(6), BorderThickness = new Thickness(1), Cursor = Cursors.Arrow,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.6 },
            };
            box.SetResourceReference(Border.BackgroundProperty, "Bg1");
            box.SetResourceReference(Border.BorderBrushProperty, "Line2");
            box.CornerRadius = Ui.Radius("RadiusM");
            return box;
        }

        private void SetBorder(bool on)
        {
            double thickness = on ? 1 : 0, shift = _frame.BorderThickness.Left - thickness;
            _frame.BorderThickness = new Thickness(thickness);
            _frame.Effect = on ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 } : null;
            // 画像の位置が動かないように、枠の分だけ窓をずらす
            if (IsLoaded && WindowState == WindowState.Normal)
            {
                Left += shift;
                Top += shift;
            }
        }

        /// <summary>コピー・編集・保存に渡す画像。動く GIF は今のコマ</summary>
        private BitmapSource Still() => _gif?.Still() ?? _image;

        private void ShowCaption(bool on)
        {
            _caption.IsHitTestVisible = on;
            _caption.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(120)));
        }

        private void Minimize()
        {
            // 戻した時に出たままにしない
            ShowCaption(false);
            WindowState = WindowState.Minimized;
        }

        /// <summary>撮った場所が無い時は、カーソルのある画面の中央</summary>
        private D.Point Center()
        {
            var b = Monitors.Get(0).Bounds;
            _zoom = Math.Min(1, Math.Min(b.Width * 0.8 / _image.PixelWidth, b.Height * 0.8 / _image.PixelHeight));
            int shift = All.Count % 8 * 24;
            return new D.Point(b.X + (int)(b.Width - _image.PixelWidth * _zoom) / 2 + shift, b.Y + (int)(b.Height - _image.PixelHeight * _zoom) / 2 + shift);
        }

        /// <summary>画像の 1 画素が画面の 1 画素（× 拡大率）になる大きさ</summary>
        private void Resize()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            _view.Width = Math.Max(1, _image.PixelWidth * _zoom / dpi.DpiScaleX);
            _view.Height = Math.Max(1, _image.PixelHeight * _zoom / dpi.DpiScaleY);
            RenderOptions.SetBitmapScalingMode(_view, Math.Abs(_zoom - 1) < 0.001 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }

        private void SetZoom(double zoom)
        {
            zoom = Math.Clamp(zoom, 0.1, 8);
            if (Math.Abs(zoom - 1) < 0.04) zoom = 1;
            _zoom = zoom;
            Resize();
            Badge($"{zoom * 100:0}%");
        }

        private void SetOpacity(double opacity)
        {
            Opacity = Math.Clamp(Math.Round(opacity, 2), 0.2, 1);
            Badge($"{Loc.T("pin.opacity")} {Opacity * 100:0}%");
        }

        private void Badge(string text)
        {
            _badgeText.Text = text;
            _badge.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(700), FillBehavior = FillBehavior.Stop });
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
            var dpi = VisualTreeHelper.GetDpi(this);
            switch (e.Key)
            {
                case Key.Escape: Close(); break;
                case Key.C when ctrl: _ = ImageIo.CopyAsync(Still()); break;
                case Key.S when ctrl: SaveAs(); break;
                case Key.E when ctrl: Edit(); break;
                case Key.M when ctrl: Minimize(); break;
                case Key.D0: case Key.NumPad0: SetZoom(1); break;
                case Key.Add: case Key.OemPlus: SetZoom(_zoom * 1.1); break;
                case Key.Subtract: case Key.OemMinus: SetZoom(_zoom / 1.1); break;
                case Key.Left: Left -= step / dpi.DpiScaleX; break;
                case Key.Right: Left += step / dpi.DpiScaleX; break;
                case Key.Up: Top -= step / dpi.DpiScaleY; break;
                case Key.Down: Top += step / dpi.DpiScaleY; break;
                default: return;
            }
            e.Handled = true;
        }

        private ContextMenu Menu()
        {
            var menu = new ContextMenu();
            MenuItem Item(string key, Action act, string? gesture = null)
            {
                var m = new MenuItem { Header = Loc.T(key), InputGestureText = gesture ?? "" };
                m.Click += (_, _) => act();
                menu.Items.Add(m);
                return m;
            }
            Item("pin.copy", () => _ = ImageIo.CopyAsync(Still()), "Ctrl+C");
            Item("pin.save", SaveAs, "Ctrl+S");
            Item("pin.edit", Edit, "Ctrl+E");
            menu.Items.Add(new Separator());
            Item("pin.actualSize", () => SetZoom(1), "0");
            var opacity = new MenuItem { Header = Loc.T("pin.opacity") };
            var steps = new List<(int Percent, MenuItem Item)>();
            foreach (var v in new[] { 100, 80, 60, 40, 20 })
            {
                var m = new MenuItem { Header = v + "%", IsCheckable = true };
                m.Click += (_, _) => SetOpacity(v / 100.0);
                opacity.Items.Add(m);
                steps.Add((v, m));
            }
            menu.Items.Add(opacity);
            var top = Item("pin.topmost", () => { });
            top.IsCheckable = true;
            top.Click += (_, _) => Topmost = top.IsChecked;
            menu.Items.Add(new Separator());
            Item("pin.minimize", Minimize, "Ctrl+M");
            Item("pin.close", Close, "Esc");
            Item("pin.closeAll", CloseAll);

            // ホイールでも変わるので、開くたびに映し直す
            _syncMenu = () =>
            {
                int now = (int)Math.Round(Opacity * 100);
                // ホイールで間の値にした時はどれにも付けない（親の項目に今の % が出る）
                foreach (var (percent, item) in steps) item.IsChecked = percent == now;
                opacity.InputGestureText = now + "%";
                top.IsChecked = Topmost;
            };
            menu.Opened += (_, _) => _syncMenu();
            return menu;
        }

        private void Edit()
        {
            var name = SavePaths.FileName(App.Settings.NamePattern, DateTime.Now, null, App.Settings.MainFolder);
            EditorWindow.Open(Still(), null, name, SavePaths.Root(App.Settings));
        }

        private void SaveAs()
        {
            var s = App.Settings;
            // 名前を決めている間もコマは進むので、呼んだ時のコマを取っておく
            var still = Still();
            const string stills = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp";
            var d = new SaveFileDialog
            {
                Title = Loc.T("dialog.saveImage"),
                AddToRecent = false,
                // 動く GIF は、動くまま（GIF）を先頭に出す。他の形は今のコマ
                Filter = _gif == null ? stills : "GIF|*.gif|" + stills,
                FilterIndex = _gif != null ? 1 : s.Format == "jpg" ? 2 : s.Format == "bmp" ? 3 : 1,
                FileName = SavePaths.FileName(s.NamePattern, DateTime.Now, null, s.MainFolder),
            };
            var dir = SavePaths.Root(s);
            if (Directory.Exists(dir)) d.InitialDirectory = dir;
            if (d.ShowDialog(this) != true) return;
            try
            {
                if (_gif != null && Path.GetExtension(d.FileName).Equals(".gif", StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(d.FileName, _gif.Bytes);
                else ImageIo.Save(still, d.FileName, s.JpegQuality);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                Toast.Error(Loc.T("editor.saveFailed", e.Message));
            }
        }
    }
}
