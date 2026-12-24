using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;
using D = System.Drawing;
using WF = System.Windows.Forms;

namespace Novasnap.UI
{
    /// <summary>通知に出す 1 回分。Path が null なら保存していない</summary>
    public sealed record ToastInfo(BitmapSource? Image, string? Path, string Name, string Folder, string App, D.Rectangle From)
    {
        public string? Error { get; init; }
        /// <summary>クリップボードへのコピー。null はしていない</summary>
        public bool? Copied { get; init; }
        public bool Sample { get; init; }
        /// <summary>ファイルを書き終わるまで（通知は先に出す）</summary>
        public Task Saved { get; init; } = Task.CompletedTask;
    }

    /// <summary>
    /// 撮った後の通知（Windows の通知とは別の自前の窓）。数秒で下がる。
    /// 操作中のアプリからキーを奪わない。録画・画面共有には、設定でオンにした時だけ写る。
    /// ボタン以外をクリックすると、保存先のフォルダを開く
    /// </summary>
    public sealed class Toast : Window
    {
        private const int Edge = 14;
        private static Toast? _current;

        private readonly ToastInfo? _info;
        private readonly Border _card;
        private readonly TranslateTransform _slide = new();
        private readonly ScaleTransform _left = new(1, 1);
        private readonly DispatcherTimer _timer = new();
        private readonly TimeSpan _life;
        private bool _leaving;
        private bool _offscreen;
        /// <summary>録画に映る設定で出した（撮影にも写る）</summary>
        private bool _captured;

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();

        public static void Show(ToastInfo info)
        {
            CloseAll();
            _current = new Toast(info, null);
            _current.Show();
            // 鳴るのは撮影の通知と「試しに出す」だけ（通知がオフの時と、失敗の知らせでは鳴らさない）
            if (App.Settings.Toast && info.Error == null && info.Copied != false) Sound.Play();
        }

        /// <summary>画像の無い知らせ（失敗など）</summary>
        public static void Error(string message)
        {
            CloseAll();
            _current = new Toast(null, message);
            _current.Show();
        }

        public static void CloseAll()
        {
            var shown = _current;
            _current = null;
            if (shown == null) return;
            shown.Close();
            // 撮影に写る通知は、画面から消え切るのを待つ（次の撮影に写り込ませない）
            if (shown._captured) { DwmFlush(); DwmFlush(); }
        }

        /// <summary>見た目の確認用</summary>
        public static Window ForSnapshot(ToastInfo info) => new Toast(info, null) { _offscreen = true };

        private Toast(ToastInfo? info, string? message)
        {
            _info = info;
            var s = App.Settings;
            _life = TimeSpan.FromSeconds(info?.Error != null || message != null ? Math.Max(6, s.ToastSeconds) : s.ToastSeconds);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            SetResourceReference(FontFamilyProperty, "UiFont");
            SetResourceReference(FontSizeProperty, "BaseFontSize");
            SetResourceReference(ForegroundProperty, "Text");
            Look.Language(this);

            _card = Build(message);
            _card.RenderTransform = _slide;
            _card.Opacity = 0;
            Content = new Border { Child = _card, Padding = new Thickness(Edge) };

            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
                _captured = App.Settings.ToastCapture;
                if (!_captured) Native.SetWindowDisplayAffinity(h, Native.WDA_EXCLUDEFROMCAPTURE);
                // 先に出す画面へ移して、その画面の拡大率で大きさを決める
                var a = Area();
                Native.SetWindowPos(h, Native.HWND_TOPMOST, a.X + a.Width / 2, a.Y + a.Height / 2, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            };
            ContentRendered += (_, _) => Enter();
            SizeChanged += (_, _) => Place();
            MouseEnter += (_, _) => Hold();
            MouseLeave += (_, _) => Run(_life);
            _timer.Tick += (_, _) => Leave();
        }

        private bool FromLeft => App.Settings.ToastPosition is "tl" or "bl";
        private bool FromTop => App.Settings.ToastPosition is "tl" or "tr";

        private D.Rectangle Area()
        {
            var screen = App.Settings.ToastMonitor == "primary" || _info == null || _info.From.IsEmpty
                ? WF.Screen.PrimaryScreen!
                : WF.Screen.FromRectangle(_info.From);
            return screen.WorkingArea;
        }

        /// <summary>作業領域の角へ。位置は物理ピクセルで決める（画面ごとに拡大率が違うため）</summary>
        private void Place()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var a = _offscreen ? new D.Rectangle(-20000, 0, 1280, 720) : Area();
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), ht = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
            int x = FromLeft ? a.Left : a.Right - w;
            int y = FromTop ? a.Top : a.Bottom - ht;
            Native.SetWindowPos(h, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void Enter()
        {
            Place();
            if (_offscreen) { _card.Opacity = 1; return; }
            var d = TimeSpan.FromMilliseconds(260);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(FromLeft ? -80 : 80, 0, d) { EasingFunction = ease });
            _card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d));
            if (!IsMouseOver) Run(_life);
        }

        private void Run(TimeSpan time)
        {
            if (_leaving) return;
            _timer.Stop();
            _timer.Interval = time;
            _timer.Start();
            _left.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, time));
        }

        private void Hold()
        {
            if (_leaving) return;
            _timer.Stop();
            _left.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _left.ScaleX = 1;
        }

        /// <summary>画面の端へ下がって消える</summary>
        private void Leave()
        {
            if (_leaving) return;
            _leaving = true;
            _timer.Stop();
            var d = TimeSpan.FromMilliseconds(220);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var fade = new DoubleAnimation(0, d);
            fade.Completed += (_, _) =>
            {
                if (_current == this) _current = null;
                Close();
            };
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(FromLeft ? -90 : 90, d) { EasingFunction = ease });
            _card.BeginAnimation(OpacityProperty, fade);
        }

        private Border Build(string? message)
        {
            var i = _info;
            bool failed = message != null || i!.Error != null;
            var head = message != null ? message
                : i!.Sample ? Loc.T("toast.sample")
                : i.Error != null ? Loc.T("toast.failed")
                : i.Copied == false ? Loc.T("toast.copyFailed")
                : i.Path == null ? Loc.T("toast.copied")
                : i.Copied == true ? Loc.T("toast.savedCopied")
                : Loc.T("toast.saved");

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = Ui.Text(head, failed || i?.Copied == false ? "Danger" : "Text", 14, bold: true);
            title.TextWrapping = TextWrapping.Wrap;
            title.TextTrimming = TextTrimming.None;
            texts.Children.Add(title);
            if (i != null)
            {
                if (i.Path != null)
                {
                    texts.Children.Add(Ui.Text(System.IO.Path.GetFileName(i.Path), "Text2", 12));
                    // 保存先の下は、フォルダ分けが分かる所だけ出す
                    var dir = System.IO.Path.GetDirectoryName(i.Path) ?? "";
                    var above = System.IO.Path.GetDirectoryName(SavePaths.Root(App.Settings).TrimEnd('\\', '/'));
                    if (above != null && dir.StartsWith(above, StringComparison.OrdinalIgnoreCase)) dir = System.IO.Path.GetRelativePath(above, dir);
                    var where = Ui.Text(dir, "Text3", 11);
                    where.ToolTip = i.Path;
                    texts.Children.Add(where);
                }
                if (i.Error != null)
                {
                    var err = Ui.Text(i.Error, "Text2", 11.5);
                    err.TextWrapping = TextWrapping.Wrap;
                    err.TextTrimming = TextTrimming.None;
                    texts.Children.Add(err);
                }
                if (i.Image != null) texts.Children.Add(Ui.Text($"{i.Image.PixelWidth} × {i.Image.PixelHeight}", "Text3", 11, num: true));
            }

            var top = new DockPanel();
            if (i?.Image != null && App.Settings.ToastThumbnail)
            {
                var img = new Image { Source = i.Image, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                var thumb = new Border { Child = img, Width = 108, Height = 72, Margin = new Thickness(0, 0, 12, 0), BorderThickness = new Thickness(1) };
                thumb.SetResourceReference(Border.BorderBrushProperty, "Line");
                thumb.SetResourceReference(Border.BackgroundProperty, "Bg0");
                DockPanel.SetDock(thumb, Dock.Left);
                top.Children.Add(thumb);
            }
            top.Children.Add(texts);

            var buttons = new UniformGrid { Rows = 1, Margin = new Thickness(0, 10, 0, 0) };
            void Add(Button b)
            {
                b.Margin = new Thickness(buttons.Children.Count == 0 ? 0 : 6, 0, 0, 0);
                b.MinHeight = 30;
                b.Padding = new Thickness(4, 3, 4, 3);
                buttons.Children.Add(b);
            }
            Add(Ui.Btn(Loc.T("toast.close"), click: Leave));
            if (i != null)
            {
                Add(Ui.Btn(Loc.T("toast.folder"), click: () => OpenFolder(i)));
                var edit = Ui.Btn(Loc.T("toast.edit"), style: "AccentButton", click: () =>
                {
                    Close();
                    if (!i.Sample) EditorWindow.Open(i.Image!, i.Path, i.Name, i.Folder);
                });
                edit.IsEnabled = i.Image != null;
                Add(edit);
            }

            var bar = new Border { Height = 3, RenderTransform = _left, RenderTransformOrigin = new Point(FromLeft ? 1 : 0, 0.5), Margin = new Thickness(0, 10, 0, 0) };
            bar.SetResourceReference(Border.BackgroundProperty, failed ? "Danger" : "Accent");
            bar.CornerRadius = new CornerRadius(1.5);

            var body = new StackPanel { Width = 360 };
            body.Children.Add(top);
            body.Children.Add(buttons);
            body.Children.Add(bar);

            var card = new Border { Child = body, Padding = new Thickness(14, 14, 14, 10), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "Bg1");
            card.SetResourceReference(Border.BorderBrushProperty, "Line2");
            card.CornerRadius = Ui.Radius("RadiusXL");
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 };
            if (i != null)
            {
                // ボタンは自分でクリックを受け取るので、ここへ来るのはボタン以外
                card.Cursor = Cursors.Hand;
                bool pressed = false;
                card.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
                card.MouseLeftButtonUp += (_, e) =>
                {
                    if (!pressed) return;
                    pressed = false;
                    e.Handled = true;
                    OpenFolder(i);
                };
            }
            return card;
        }

        private async void OpenFolder(ToastInfo i)
        {
            Leave();
            if (i.Sample) return;
            // 書き終わる前に開くと、ファイルを選べない
            try { await i.Saved; }
            catch (Exception) { }   // 失敗は通知を差し替えて知らせる
            Shell.Reveal(i.Path, i.Path != null ? i.Folder : SavePaths.Root(App.Settings));
        }
    }
}
