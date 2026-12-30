using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;
using D = System.Drawing;
using WF = System.Windows.Forms;

namespace Novasnap.UI
{
    /// <summary>
    /// 撮影キーの長押しで画面の隅に出す簡易パネル。設定した項目のボタンが並び、どこに画像を落としてもよい。
    /// 余白をつかんで動かせる。Esc・×・もう一度長押しで閉じる。ボタンを使う・画像を落とすと閉じる
    /// </summary>
    public sealed class QuickPanel : Window
    {
        private const double PanelWidth = 336, Edge = 14;

        private static QuickPanel? _open;
        private static AppSettings S => App.Settings;

        /// <summary>出す前に手前だった窓（撮る前に戻す。「使っている窓」がこのパネルにならないように）</summary>
        private IntPtr _previous;
        private readonly DropOverlay _drop = new(small: true);
        private readonly DispatcherTimer _dropHide = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly WrapPanel _items = new();
        private Border _card = null!;
        private bool _offscreen;
        /// <summary>手で動かした後は、隅に戻さない</summary>
        private bool _moved;

        public static void Toggle()
        {
            if (_open != null)
            {
                _open.Close();
                return;
            }
            _open = new QuickPanel { _previous = Native.GetForegroundWindow() };
            _open.Closed += (_, _) => _open = null;
            _open.Show();
            CaptureOverlay.ForceForeground(_open);
            _open.FocusFirst();
        }

        public static void CloseOpen() => _open?.Close();

        /// <summary>見た目の確認用。drag は画像を重ねた所</summary>
        public static Window ForSnapshot(bool drag)
        {
            var w = new QuickPanel { _offscreen = true };
            if (drag) w.Loaded += (_, _) =>
            {
                w._drop.Show(true);
                w._drop.UpdateLayout();
                w._drop.Highlight(new Point(w._drop.ActualWidth * 0.8, w._drop.ActualHeight * 0.5));
            };
            return w;
        }

        private QuickPanel()
        {
            Title = "Novasnap - " + Loc.T("quick.title");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            AllowDrop = true;
            SetResourceReference(FontFamilyProperty, "UiFont");
            Look.Crisp(this);
            SetResourceReference(FontSizeProperty, "BaseFontSize");
            SetResourceReference(ForegroundProperty, "Text");
            Look.Language(this);
            Content = Build();

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Close();
            };
            _dropHide.Tick += (_, _) =>
            {
                _dropHide.Stop();
                _drop.Show(false);
            };
            DragEnter += OnDrag;
            DragOver += OnDrag;
            DragLeave += (_, _) => _dropHide.Start();
            Drop += OnDrop;

            // 出す画面の中央で大きさを測ってから隅へ移すので、移し終わるまでは見せない（中央に一瞬出ないように）
            Opacity = 0;

            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW));
                if (_offscreen) return;
                // 撮った画像に写り込まないようにする
                Native.SetWindowDisplayAffinity(h, Native.WDA_EXCLUDEFROMCAPTURE);
                // 先に出す画面へ移して、その画面の拡大率で大きさを決める
                var a = Area();
                Native.SetWindowPos(h, Native.HWND_TOPMOST, a.X + a.Width / 2, a.Y + a.Height / 2, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            };
            ContentRendered += (_, _) =>
            {
                Place();
                Opacity = 1;
                Ui.FadeIn(_card, S.QuickCorner is "tl" or "tr" ? -10 : 10);
            };
            SizeChanged += (_, _) => Place();
        }

        /// <summary>カーソルのある画面の作業領域</summary>
        private static D.Rectangle Area() => WF.Screen.FromPoint(WF.Cursor.Position).WorkingArea;

        private D.Rectangle? _area;

        /// <summary>設定の隅へ。位置は物理ピクセルで決める（画面ごとに拡大率が違うため）</summary>
        private void Place()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero || _offscreen || _moved) return;
            var a = _area ??= Area();
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), ht = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
            int x = S.QuickCorner is "tl" or "bl" ? a.Left : a.Right - w;
            int y = S.QuickCorner is "tl" or "tr" ? a.Top : a.Bottom - ht;
            Native.SetWindowPos(h, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private FrameworkElement Build()
        {
            var header = new DockPanel { Margin = new Thickness(2, 0, 0, 6) };
            var close = Ui.IconBtn("\uE711", Loc.T("common.close") + "（Esc）", Close);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(Ui.Text(Loc.T("quick.title"), "Text2", 12, bold: true));

            foreach (var id in S.QuickItems)
            {
                var item = id;
                var b = Ui.Btn("", click: () => Run(item));
                b.Content = PanelCatalog.Tile(item, quick: true);
                b.Width = 74;
                b.Height = 56;
                b.Padding = new Thickness(1, 3, 1, 3);
                b.Margin = new Thickness(2);
                b.ToolTip = PanelCatalog.Label(item, quick: true);
                Ui.AutomationName(b, PanelCatalog.Label(item, quick: true));
                _items.Children.Add(b);
            }

            var body = new StackPanel { Margin = new Thickness(10) };
            body.Children.Add(header);
            if (_items.Children.Count > 0) body.Children.Add(_items);
            var hint = Notes.Of(Loc.T("quick.drop"));
            hint.TextAlignment = TextAlignment.Center;
            hint.HorizontalAlignment = HorizontalAlignment.Stretch;
            hint.Margin = new Thickness(2, 6, 2, 0);
            body.Children.Add(hint);

            var layers = new Grid();
            layers.Children.Add(new Backdrop(Ui.Radius("RadiusXL")));
            layers.Children.Add(body);
            layers.Children.Add(_drop);

            _card = new Border { Child = layers, Width = PanelWidth, BorderThickness = new Thickness(1), CornerRadius = Ui.Radius("RadiusXL") };
            _card.SetResourceReference(Border.BackgroundProperty, "Bg1");
            _card.SetResourceReference(Border.BorderBrushProperty, "Line2");
            _card.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 };
            // ボタンは自分でクリックを受け取るので、ここへ来るのは余白
            _card.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                double left = Left, top = Top;
                DragMove();
                if (Left != left || Top != top) _moved = true;
            };
            return new Border { Child = _card, Padding = new Thickness(Edge) };
        }

        private void FocusFirst()
        {
            var first = _items.Children.OfType<Button>().FirstOrDefault();
            if (first != null) Keyboard.Focus(first);
        }

        private void OnDrag(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (ImageFiles.Pick(e.Data.GetData(DataFormats.FileDrop) as string[]).Length == 0)
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            _dropHide.Stop();
            _drop.Show(true);
            _drop.UpdateLayout();
            _drop.Highlight(e.GetPosition(_drop));
            e.Effects = DragDropEffects.Copy;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            var files = ImageFiles.Pick(e.Data.GetData(DataFormats.FileDrop) as string[]);
            var side = files.Length > 0 ? _drop.PinAt(e.GetPosition(_drop)) : null;
            _drop.Show(false);
            if (files.Length == 0) return;
            // 落とした側（エクスプローラーなど）を待たせないように、抜けてから開く
            Dispatcher.BeginInvoke(() =>
            {
                Activate();
                if ((side ?? DropDialog.Ask(this, files)) is not { } pin) return;
                App.OpenImages(files, pin);
                Close();
            });
        }

        private async void Run(string item)
        {
            try
            {
                switch (item)
                {
                    case QuickActions.EditFile:
                        var d = new OpenFileDialog { Title = Loc.T("dialog.openImage"), Filter = Loc.T("dialog.images") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", InitialDirectory = SavePaths.Root(S), AddToRecent = false };
                        if (d.ShowDialog(this) != true) return;
                        Close();
                        App.OpenImages(new[] { d.FileName }, pin: false);
                        return;
                    case QuickActions.PinFile: Close(); PinWindow.OpenFile(); return;
                    case QuickActions.Clip: Close(); PinWindow.OpenClipboard(); return;
                    case QuickActions.Folder: Close(); Shell.OpenSaveFolder(); return;
                    case QuickActions.Settings: Close(); App.ShowSettings(); return;
                }
                var back = _previous;
                Close();
                if (back != IntPtr.Zero) Native.SetForegroundWindow(back);
                await Task.Delay(150);
                await (item switch
                {
                    QuickActions.Capture => CaptureFlow.Start(HotkeyActions.Capture),
                    Modes.Full => CaptureFlow.Start(HotkeyActions.Full),
                    QuickActions.Pin => CaptureFlow.Start(HotkeyActions.Pin),
                    _ when Modes.All.Contains(item) => CaptureFlow.Start(HotkeyActions.Capture, item),
                    _ => CaptureFlow.Start(item),
                });
            }
            catch (Exception e)
            {
                App.Log(e);
                Toast.Error(Loc.T("app.error", e.Message));
            }
        }
    }
}
