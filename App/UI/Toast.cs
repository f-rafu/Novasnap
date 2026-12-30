using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Novasnap.Model;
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
        /// <summary>コピーしたのは画像ではなくパス</summary>
        public bool PathCopied { get; init; }
        public bool Sample { get; init; }
        /// <summary>ファイルを書き終わるまで（通知は先に出す）</summary>
        public Task Saved { get; init; } = Task.CompletedTask;
    }

    /// <summary>
    /// 撮った後の通知（Windows の通知とは別の自前の窓）。場所・大きさ・出すもの・ボタン・クリックの動作は設定で決まる。
    /// 操作中のアプリからキーを奪わない。録画・画面共有には、設定でオンにした時だけ写る。
    /// 画像の見本は、ほかのアプリへドラッグできる
    /// </summary>
    public sealed class Toast : Window
    {
        private const int Edge = 14;
        private static Toast? _current;

        private readonly ToastInfo? _info;
        private readonly bool _failed;
        private readonly Border _card;
        private readonly TranslateTransform _slide = new();
        private readonly ScaleTransform _left = new(1, 1);
        private readonly DispatcherTimer _timer = new();
        /// <summary>消えるまで。0 は自分で閉じるまで消えない</summary>
        private readonly TimeSpan _life;
        private bool _leaving;
        private bool _offscreen;
        /// <summary>録画に映る設定で出した（撮影にも写る）</summary>
        private bool _captured;
        /// <summary>読み取り・ドラッグなどの間は消さない</summary>
        private bool _busy;
        /// <summary>ボタン以外を押しているマウスのボタン</summary>
        private MouseButton? _pressed;
        private Action? _click;
        private TextBlock _title = null!;
        private readonly List<(string Id, Button Button)> _buttons = new();

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();

        public static void Show(ToastInfo info)
        {
            CloseAll();
            _current = new Toast(info, null, info.Error != null);
            _current.Show();
            // 鳴るのは撮影の通知と「試しに出す」だけ（通知がオフの時と、失敗の知らせでは鳴らさない）
            if (App.Settings.Toast && info.Error == null && info.Copied != false) Sound.Play();
        }

        /// <summary>画像の無い知らせ（失敗）</summary>
        public static void Error(string message) => Notice(message, failed: true);

        /// <summary>画像の無い知らせ（結果の一言）</summary>
        public static void Info(string message) => Notice(message, failed: false);

        /// <summary>知らせを左クリックした時にすること（設定の「通知のクリック」の代わり）</summary>
        public static void Info(string message, Action click)
        {
            Notice(message, failed: false);
            if (_current is not { } toast) return;
            toast._click = click;
            toast._card.Cursor = Cursors.Hand;
        }

        private static void Notice(string message, bool failed)
        {
            CloseAll();
            _current = new Toast(null, message, failed);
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
        public static Window ForSnapshot(ToastInfo info) => new Toast(info, null, false) { _offscreen = true };

        private Toast(ToastInfo? info, string? message, bool failed)
        {
            _info = info;
            _failed = failed;
            var s = App.Settings;
            // 失敗の知らせは短すぎると読めないので、6 秒は出す。ほかは設定の秒数のとおり
            int seconds = failed && s.ToastSeconds > 0 ? Math.Max(6, s.ToastSeconds) : s.ToastSeconds;
            _life = TimeSpan.FromSeconds(seconds);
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
            Look.Crisp(this);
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
            MouseEnter += (_, _) =>
            {
                Hold();
                Fade(1);
            };
            MouseLeave += (_, _) =>
            {
                if (_leaving) return;
                Run(_life);
                Fade(App.Settings.ToastOpacity / 100.0);
            };
            _timer.Tick += (_, _) => Leave();
        }

        private static bool FromLeft => App.Settings.ToastPosition is "tl" or "bl";
        private static bool Center => App.Settings.ToastPosition is "tc" or "bc";
        private static bool FromTop => App.Settings.ToastPosition is "tl" or "tc" or "tr";

        private D.Rectangle Area()
        {
            var screen = App.Settings.ToastMonitor == "primary" || _info == null || _info.From.IsEmpty
                ? WF.Screen.PrimaryScreen!
                : WF.Screen.FromRectangle(_info.From);
            return screen.WorkingArea;
        }

        /// <summary>作業領域の角・上下の中央へ。位置は物理ピクセルで決める（画面ごとに拡大率が違うため）</summary>
        private void Place()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var a = _offscreen ? new D.Rectangle(-20000, 0, 1280, 720) : Area();
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), ht = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
            int margin = (int)Math.Round(App.Settings.ToastMargin * dpi.DpiScaleX);
            int x = Center ? a.Left + (a.Width - w) / 2 : FromLeft ? a.Left + margin : a.Right - w - margin;
            int y = FromTop ? a.Top + margin : a.Bottom - ht - margin;
            Native.SetWindowPos(h, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void Fade(double to)
        {
            if (!_leaving) _card.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(160)));
        }

        /// <summary>左右の端からは横に、中央は上下に動かす</summary>
        private static (DependencyProperty Axis, double From) Slide() =>
            Center ? (TranslateTransform.YProperty, FromTop ? -40 : 40) : (TranslateTransform.XProperty, FromLeft ? -80 : 80);

        private void Enter()
        {
            Place();
            double opacity = App.Settings.ToastOpacity / 100.0;
            if (_offscreen) { _card.Opacity = opacity; return; }
            var d = TimeSpan.FromMilliseconds(260);
            var (axis, from) = Slide();
            _slide.BeginAnimation(axis, new DoubleAnimation(from, 0, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, IsMouseOver ? 1 : opacity, d));
            if (!IsMouseOver) Run(_life);
        }

        private void Run(TimeSpan time)
        {
            if (_leaving || _busy || time <= TimeSpan.Zero) return;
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

        private void Busy(bool on)
        {
            _busy = on;
            if (on) Hold();
            else if (!IsMouseOver) Run(_life);
        }

        /// <summary>画面の端へ下がって消える</summary>
        private void Leave()
        {
            if (_leaving) return;
            _leaving = true;
            _timer.Stop();
            var d = TimeSpan.FromMilliseconds(220);
            var fade = new DoubleAnimation(0, d);
            fade.Completed += (_, _) =>
            {
                if (_current == this) _current = null;
                Close();
            };
            var (axis, from) = Slide();
            _slide.BeginAnimation(axis, new DoubleAnimation(from, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            _card.BeginAnimation(OpacityProperty, fade);
        }

        private Border Build(string? message)
        {
            var i = _info;
            var s = App.Settings;
            var head = message != null ? message
                : i!.Sample ? Loc.T("toast.sample")
                : i.Error != null ? Loc.T("toast.failed")
                : i.Copied == false ? Loc.T("toast.copyFailed")
                : i.Path == null ? Loc.T(i.Copied == true ? "toast.copied" : "toast.captured")
                : i.PathCopied ? Loc.T("toast.savedPathCopied")
                : i.Copied == true ? Loc.T("toast.savedCopied")
                : Loc.T("toast.saved");

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _title = Ui.Text(head, _failed || i?.Copied == false ? "Danger" : "Text", 14, bold: true);
            _title.TextWrapping = TextWrapping.Wrap;
            _title.TextTrimming = TextTrimming.None;
            texts.Children.Add(_title);
            if (i != null)
            {
                if (i.Path != null)
                {
                    if (s.ToastShowName)
                    {
                        // 下を空けないと、次の行が「_」に重なる
                        var name = Ui.Text(System.IO.Path.GetFileName(i.Path), "Text2", 12);
                        name.Margin = new Thickness(0, 1, 0, 3);
                        texts.Children.Add(name);
                    }
                    if (s.ToastShowFolder)
                    {
                        // 保存先の下は、フォルダ分けが分かる所だけ出す
                        var dir = System.IO.Path.GetDirectoryName(i.Path) ?? "";
                        var above = System.IO.Path.GetDirectoryName(SavePaths.Root(s).TrimEnd('\\', '/'));
                        if (above != null && dir.StartsWith(above, StringComparison.OrdinalIgnoreCase)) dir = System.IO.Path.GetRelativePath(above, dir);
                        var where = Ui.Text(dir, "Text2", 11.5);
                        where.ToolTip = i.Path;
                        texts.Children.Add(where);
                    }
                }
                if (i.Error != null)
                {
                    var err = Ui.Text(i.Error, "Text2", 11.5);
                    err.TextWrapping = TextWrapping.Wrap;
                    err.TextTrimming = TextTrimming.None;
                    texts.Children.Add(err);
                }
                if (i.Image != null && s.ToastShowSize) texts.Children.Add(Ui.Text($"{i.Image.PixelWidth} × {i.Image.PixelHeight}", "Text2", 11.5, num: true));
            }

            var body = new StackPanel { Width = s.ToastWidth };
            body.Children.Add(WithThumb(texts));
            var buttons = Buttons();
            if (buttons != null) body.Children.Add(buttons);
            var bar = new Border
            {
                Height = 3, RenderTransform = _left, RenderTransformOrigin = new Point(FromLeft ? 1 : 0, 0.5), Margin = new Thickness(0, 10, 0, 0),
                Visibility = _life > TimeSpan.Zero ? Visibility.Visible : Visibility.Hidden,
            };
            bar.SetResourceReference(Border.BackgroundProperty, _failed ? "Danger" : "AccentEdge");
            body.Children.Add(bar);

            // 背景画像は、縁まで敷いた上に中身を置く
            body.Margin = new Thickness(14, 14, 14, 10);
            var layers = new Grid();
            layers.Children.Add(new Backdrop(Ui.Radius("RadiusXL")));
            layers.Children.Add(body);
            var card = new Border { Child = layers, BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "Bg1");
            card.SetResourceReference(Border.BorderBrushProperty, "Line2");
            card.CornerRadius = Ui.Radius("RadiusXL");
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 };
            if (i != null && s.ToastClick != ToastActions.None) card.Cursor = Cursors.Hand;
            // ボタンは自分でクリックを受け取るので、ここへ来るのはボタン以外
            card.MouseDown += (_, e) =>
            {
                _pressed = e.ChangedButton;
                e.Handled = true;
            };
            card.MouseUp += (_, e) =>
            {
                if (_pressed != e.ChangedButton) return;
                _pressed = null;
                e.Handled = true;
                if (_click != null && e.ChangedButton == MouseButton.Left)
                {
                    var click = _click;
                    CloseAll();
                    click();
                    return;
                }
                Do(e.ChangedButton switch
                {
                    MouseButton.Left => App.Settings.ToastClick,
                    MouseButton.Right => App.Settings.ToastRightClick,
                    MouseButton.Middle => App.Settings.ToastMiddleClick,
                    _ => ToastActions.None,
                });
            };
            return card;
        }

        /// <summary>見本の画像と文字の並べ方</summary>
        private UIElement WithThumb(StackPanel texts)
        {
            var s = App.Settings;
            if (_info?.Image is not { } image || s.ToastLayout == "text") return texts;
            var img = new Image { Source = image, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var thumb = new Border { Child = img, BorderThickness = new Thickness(1) };
            thumb.SetResourceReference(Border.BorderBrushProperty, "Line");
            thumb.SetResourceReference(Border.BackgroundProperty, "Bg0");
            AllowDrag(thumb);
            if (s.ToastLayout == "big")
            {
                thumb.Height = Math.Clamp(s.ToastWidth * (double)image.PixelHeight / image.PixelWidth, 60, s.ToastWidth * 0.7);
                thumb.Margin = new Thickness(0, 0, 0, 10);
                var stack = new StackPanel();
                stack.Children.Add(thumb);
                stack.Children.Add(texts);
                return stack;
            }
            thumb.Width = 108;
            thumb.Height = 72;
            thumb.Margin = new Thickness(0, 0, 12, 0);
            var row = new DockPanel();
            DockPanel.SetDock(thumb, Dock.Left);
            row.Children.Add(thumb);
            row.Children.Add(texts);
            return row;
        }

        /// <summary>見本をつかんで引くと、保存したファイルをほかのアプリへ渡せる</summary>
        private void AllowDrag(FrameworkElement thumb)
        {
            if (_info is not { Path: { } path, Sample: false } i) return;
            Point? from = null;
            thumb.PreviewMouseLeftButtonDown += (_, e) => from = e.GetPosition(thumb);
            thumb.PreviewMouseLeftButtonUp += (_, _) => from = null;
            thumb.MouseMove += (_, e) =>
            {
                if (from is not { } at || e.LeftButton != MouseButtonState.Pressed) return;
                var d = e.GetPosition(thumb) - at;
                if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                if (!i.Saved.IsCompletedSuccessfully || !File.Exists(path)) return;
                from = null;
                _pressed = null;   // 引いた後の離しは、クリックにしない
                Busy(true);
                try { DragDrop.DoDragDrop(thumb, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy); }
                finally { Busy(false); }
            };
        }

        private bool Possible(string id) => id switch
        {
            ToastActions.Close => true,
            _ when _info == null => false,
            ToastActions.Folder => true,
            ToastActions.Open or ToastActions.CopyPath or ToastActions.Delete => _info.Path != null,
            _ => _info.Image != null,
        };

        private UIElement? Buttons()
        {
            // 知らせには「閉じる」だけ
            var ids = _info == null ? new List<string> { ToastActions.Close } : App.Settings.ToastButtons;
            if (ids.Count == 0) return null;
            int columns = Math.Clamp(App.Settings.ToastWidth / 88, 1, ids.Count);
            var grid = new UniformGrid { Columns = columns, Margin = new Thickness(-3, 7, -3, -3) };
            foreach (var id in ids)
            {
                var label = PanelCatalog.ToastLabel(id);
                var b = Ui.Btn("", style: id == ToastActions.Edit ? "AccentButton" : "", tip: label, click: () => Do(id));
                b.Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis };
                Ui.AutomationName(b, label);
                b.Margin = new Thickness(3);
                b.MinHeight = 30;
                b.Padding = new Thickness(4, 3, 4, 3);
                b.IsEnabled = Possible(id);
                _buttons.Add((id, b));
                grid.Children.Add(b);
            }
            return grid;
        }

        private void Say(string text) => _title.Text = text;

        /// <summary>ボタン・クリックの動作</summary>
        private async void Do(string action)
        {
            if (_leaving || action == ToastActions.None || !Possible(action)) return;
            if (action == ToastActions.Close) { Leave(); return; }
            var i = _info!;
            if (App.Settings.Command(ToastActions.CommandId(action)) is { } command)
            {
                Leave();
                if (!i.Sample) await RunCommand(command, i);
                return;
            }
            switch (action)
            {
                case ToastActions.Folder:
                    await OpenFolder(i);
                    break;
                case ToastActions.Edit:
                    Close();
                    if (!i.Sample) EditorWindow.Open(i.Image!, i.Path, i.Name, i.Folder);
                    break;
                case ToastActions.Pin:
                    Close();
                    if (!i.Sample) PinWindow.Open(i.Image!);
                    break;
                case ToastActions.Open:
                    Leave();
                    if (!i.Sample) await OpenFile(i);
                    break;
                case ToastActions.Copy:
                    Busy(true);
                    bool copied = i.Sample || await ImageIo.CopyAsync(i.Image!);
                    Say(Loc.T(copied ? "toast.copied" : "toast.copyFailed"));
                    Busy(false);
                    break;
                case ToastActions.CopyPath:
                    Busy(true);
                    bool set = i.Sample || await ClipboardIo.SetAsync(i.Path!);
                    Say(Loc.T(set ? "toast.pathCopied" : "toast.copyFailed"));
                    Busy(false);
                    break;
                case ToastActions.Ocr:
                    await ReadText(i);
                    break;
                case ToastActions.Delete:
                    await Delete(i);
                    break;
            }
        }

        private static async Task RunCommand(UserCommand command, ToastInfo i)
        {
            try
            {
                await i.Saved;
                // 保存していない画像は、一時ファイルで渡す
                var file = i.Path ?? CommandRunner.TempFile(i.Image!, i.Name);
                var folder = System.IO.Path.GetDirectoryName(file) ?? "";
                await CommandRunner.RunAsync(command, new CommandValues(file, folder, System.IO.Path.GetFileNameWithoutExtension(file), i.App, i.Image!.PixelWidth, i.Image.PixelHeight));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Error(Loc.T("command.failed", CommandRunner.NameOf(command), e.Message));
            }
        }

        private async Task OpenFolder(ToastInfo i)
        {
            Leave();
            if (i.Sample) return;
            // 書き終わる前に開くと、ファイルを選べない
            try { await i.Saved; }
            catch (Exception) { }   // 失敗は通知を差し替えて知らせる
            Shell.Reveal(i.Path, i.Path != null ? i.Folder : SavePaths.Root(App.Settings));
        }

        /// <summary>保存したファイルを、その種類の既定のアプリで開く</summary>
        private static async Task OpenFile(ToastInfo i)
        {
            try
            {
                await i.Saved;
                Process.Start(new ProcessStartInfo(i.Path!) { UseShellExecute = true });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
            {
                Error(Loc.T("toast.openFailed", e.Message));
            }
        }

        private async Task ReadText(ToastInfo i)
        {
            Busy(true);
            Say(Loc.T("toast.reading"));
            try
            {
                var text = i.Sample ? "" : await ImageIo.ReadTextAsync(i.Image!);
                if (text.Length == 0) Say(Loc.T("editor.ocrNone"));
                else if (await ClipboardIo.SetAsync(text)) Say(Loc.T("editor.ocrDone", text.Count(c => !char.IsControl(c))));
                else Say(Loc.T("toast.copyFailed"));
            }
            catch (InvalidOperationException e)
            {
                App.Log(e);
                Say(Loc.T("editor.ocrNoEngine"));
            }
            catch (Exception e)
            {
                App.Log(e);
                Say(Loc.T("editor.ocrFailed", e.Message));
            }
            finally { Busy(false); }
        }

        /// <summary>保存したファイルをごみ箱へ</summary>
        private async Task Delete(ToastInfo i)
        {
            Busy(true);
            try
            {
                await i.Saved;
                if (!i.Sample) FileSystem.DeleteFile(i.Path!, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                Say(Loc.T("toast.deleted"));
                foreach (var (id, button) in _buttons)
                    if (id is ToastActions.Delete or ToastActions.Open or ToastActions.CopyPath) button.IsEnabled = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                App.Log(e);
                Say(Loc.T("toast.deleteFailed", e.Message));
            }
            finally { Busy(false); }
        }
    }
}
