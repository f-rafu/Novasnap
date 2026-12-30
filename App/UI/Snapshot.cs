using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using D = System.Drawing;

namespace Novasnap.UI
{
    /// <summary>
    /// 見た目の確認用。画面外で開いて PNG に保存して終わる（中身は見本。保存・キーの監視はしない）。
    /// --snapshot out.png --view settings-general|save|capture|toast|command|quick|pin|look / overlay-rect|window|full|free|snap|pin|menu（menu-window|full|free で撮り方） / toast|toast-custom / editor|editor-text|editor-color|editor-shapes|editor-resize|editor-angle / pin / pin-hover|pin-hover-white / pin-menu / pin-turn|pin-turn-menu /settings-drop / settings-update / drop / quick|quick-drag
    /// pin は --file &lt;画像&gt; でそのファイルを開く（動く GIF は撮る時のコマ）
    /// [--lang ja|en|zh-CN|zh-TW|ko] [--light] [--bg 背景画像] [--nav top] [--bar bottom|left|right] [--end（設定画面を一番下まで送る）] [--width 窓の幅]
    /// </summary>
    internal static class Snapshot
    {
        public static void Run(string path, string[] args)
        {
            string Arg(string name, string fallback) =>
                Array.IndexOf(args, name) is var i && i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;

            var s = App.Settings;
            s.Language = Arg("--lang", s.Language);
            if (Array.IndexOf(args, "--light") >= 0) s.BaseMode = "light";
            s.NavPosition = Arg("--nav", s.NavPosition);
            s.PanelImage = Arg("--bg", s.PanelImage);
            s.BarPosition = Arg("--bar", s.BarPosition);
            App.ApplyLanguage();

            var view = Arg("--view", "settings-general");
            Window w;
            if (view.StartsWith("overlay"))
            {
                var mode = view.Split('-') is { Length: > 1 } parts ? parts[1] : Modes.Rect;
                // overlay-snap: 欄の中のボタンに吸い付いた所
                bool snap = mode == "snap";
                // overlay-pin: Shift・切り替えで参考表示にした所
                bool pin = mode == "pin";
                if (pin) mode = Modes.Rect;
                // overlay-menu: 囲んだ後のメニュー
                bool menu = mode == "menu";
                if (menu) mode = view.Split('-') is { Length: > 2 } of ? of[2] : Modes.Rect;
                var cursor = new D.Point(-19380, 470);
                if (snap)
                {
                    mode = Modes.Rect;
                    s.SnapRect = true;
                    cursor = new D.Point(-19470, 500);
                }
                var monitor = new MonitorInfo { Number = 1, Bounds = new D.Rectangle(-20000, 0, 1280, 720), Primary = true };
                var shot = Sample(monitor.Bounds, snap);
                w = CaptureOverlay.ForSnapshot(shot, monitor, mode, new D.Point(-19880, 200), cursor, snap, pin, menu);
            }
            else if (view is "toast" or "toast-custom")
            {
                if (view == "toast-custom")
                {
                    Commands(s);
                    (s.ToastLayout, s.ToastWidth) = ("big", 420);
                    s.ToastButtons = ToastActions.Buttons.Append(ToastActions.Command(s.Commands[0].Id)).ToList();
                }
                w = Toast.ForSnapshot(new ToastInfo(SampleImage(1280, 720), Path.Combine(SavePaths.Root(s), "2026-12", "Notepad", "Novasnap_20261224_101500.png"),
                    "Novasnap_20261224_101500", SavePaths.Root(s), "Notepad", D.Rectangle.Empty) { Copied = true, Sample = true });
            }
            else if (view is "editor" or "editor-text" or "editor-color" or "editor-shapes" or "editor-resize" or "editor-angle")
                w = EditorWindow.ForSnapshot(SampleImage(960, 540), view);
            else if (view is "quick" or "quick-drag")
            {
                Commands(s);
                if (s.QuickItems.All(i => ToastActions.CommandId(i) == null)) s.QuickItems.Add(ToastActions.Command(s.Commands[0].Id));
                w = QuickPanel.ForSnapshot(view == "quick-drag");
            }
            else if (view == "drop")
                w = new DropDialog(new[] { @"C:\Users\sample\Pictures\Novasnap_20261224_101500.png" });
            else if (view == "pin")
                w = Arg("--file", "") is { Length: > 0 } file ? PinWindow.ForSnapshot(Path.GetFullPath(file)) : PinWindow.ForSnapshot(SampleImage(480, 270));
            else if (view is "pin-hover" or "pin-hover-white")
                // 右上のボタンが、暗い画像でも白い画像でも読めるかを見る
                w = PinWindow.ForSnapshot(view == "pin-hover" ? SampleImage(480, 270) : White(480, 270), hover: true);
            else if (view == "pin-turn")
                w = PinWindow.ForSnapshotTurned(SampleImage(480, 270));
            else if (view is "pin-menu" or "pin-turn-menu")
            {
                s.PinOpacity = 70;   // 一番近い項目にチェックが付くのも見る
                var pin = view == "pin-menu" ? PinWindow.ForSnapshot(SampleImage(480, 270)) : PinWindow.ForSnapshotTurned(SampleImage(480, 270));
                w = MenuSheet(pin.MenuForSnapshot());
            }
            else
            {
                if (view is "settings-command" or "settings-toast" or "settings-quick") Commands(s);
                // settings-update: 新しい版があった時の「一般」
                if (view == "settings-update")
                {
                    Updater.Fake(new Version(Updater.Current.Major, Updater.Current.Minor + 1, 0));
                    view = "settings-general";
                }
                var settings = new SettingsWindow(true);
                settings.ShowTab(view.Replace("settings-", ""));
                // settings-drop: 画像をドラッグして重ねた所
                if (view == "settings-drop") settings.ContentRendered += (_, _) => settings.ShowDropHint(true);
                if (Array.IndexOf(args, "--end") >= 0) settings.ContentRendered += (_, _) => settings.ScrollToEnd();
                w = settings;
            }

            // 狭い幅で折り返すかを見る
            if (double.TryParse(Arg("--width", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
            {
                w.MinWidth = Math.Min(w.MinWidth, width);
                w.Width = width;
            }

            bool overlay = view.StartsWith("overlay");
            if (!overlay)
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -20000;
                w.Top = 0;
            }
            w.ShowInTaskbar = false;
            // 利用者の入力を奪わない（前面にならない・有効にならない窓にする）
            w.ShowActivated = false;
            w.SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(w).Handle;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
            };
            w.Show();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                Save(w, path);
                Application.Current.Shutdown();
            };
            t.Start();
        }

        /// <summary>コマンドの欄の見本（保存はしない）</summary>
        private static void Commands(AppSettings s)
        {
            if (s.Commands.Count > 0) return;
            s.Commands.Add(new UserCommand { Name = Loc.T("command.paintName"), Program = "mspaint.exe", Hotkey = new() { Keys = "Ctrl+Shift+P" } }.Normalize());
            s.Commands.Add(new UserCommand { Name = "OCR", Program = "cmd.exe", AfterCapture = true, CopyOutput = true, Capture = HotkeyActions.Full }.Normalize());
        }

        /// <summary>右クリックメニューは別の窓に開くので撮れない。開かずに組んで、サブメニューの中身と横に並べた絵にする</summary>
        private static Window MenuSheet(ContextMenu menu)
        {
            static Image Picture(FrameworkElement e)
            {
                e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                e.Arrange(new Rect(e.DesiredSize));
                e.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(e.DesiredSize.Width), (int)Math.Ceiling(e.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(e);
                return new Image { Source = bitmap, Stretch = Stretch.None, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            }

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12) };
            row.Children.Add(Picture(menu));
            foreach (var parent in menu.Items.OfType<MenuItem>().Where(m => m.HasItems))
                if (parent.Template?.FindName("PART_Popup", parent) is Popup { Child: FrameworkElement sub })
                    row.Children.Add(Picture(sub));
            return new Window { Content = row, WindowStyle = WindowStyle.None, SizeToContent = SizeToContent.WidthAndHeight };
        }

        private static Shot Sample(D.Rectangle area, bool panel = false) => new()
        {
            Image = SampleImage(area.Width, area.Height, panel),
            Area = area,
            Windows = new List<WinItem>
            {
                new(IntPtr.Zero, new D.Rectangle(area.X + 120, area.Y + 170, 620, 420), "Notepad", false),
                new(IntPtr.Zero, new D.Rectangle(area.X + 620, area.Y + 260, 540, 380), "Google Chrome", false),
            },
        };

        /// <summary>見本の「画面」</summary>
        public static BitmapSource SampleImage(int width, int height, bool panel = false)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                double k = width / 1280.0;
                dc.PushTransform(new ScaleTransform(k, k));
                SolidColorBrush B(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x58, 0x76), Color.FromRgb(0x4E, 0x43, 0x76), 35), null, new Rect(0, 0, 1280, 720));
                void Window(double x, double y, double w, double h, string title)
                {
                    dc.DrawRoundedRectangle(B(0xF4, 0xF4, 0xF6), null, new Rect(x, y, w, h), 8, 8);
                    dc.DrawRectangle(B(0xDD, 0xDD, 0xE3), null, new Rect(x, y + 6, w, 28));
                    Text(title, x + 14, y + 10, 14, B(0x22, 0x22, 0x28));
                    for (int i = 0; i < (h - 70) / 34; i++)
                        dc.DrawRoundedRectangle(B(0xC8, 0xC8, 0xD2), null, new Rect(x + 20, y + 56 + i * 34, w - 60 - i * 37 % 160, 12), 6, 6);
                }
                void Text(string text, double x, double y, double size, Brush brush) =>
                    dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, 1), new Point(x, y));
                Window(620, 260, 540, 380, "Google Chrome");
                Window(120, 170, 620, 420, "Notepad");
                if (panel)
                {
                    // 吸い付きの見本: 欄の中のボタン
                    dc.DrawRoundedRectangle(Brushes.White, new Pen(B(0xB0, 0xB0, 0xBC), 1), new Rect(440.5, 420.5, 260, 130), 10, 10);
                    dc.DrawRoundedRectangle(B(0x2F, 0x6F, 0xD6), null, new Rect(470, 480, 140, 40), 8, 8);
                }
                dc.DrawRectangle(B(0x18, 0x18, 0x20), null, new Rect(0, 680, 1280, 40));
                Text("10:15", 1216, 690, 14, Brushes.White);
                dc.Pop();
            }
            return ImageIo.Render(visual, width, height);
        }

        private static BitmapSource White(int width, int height)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            return ImageIo.Render(visual, width, height);
        }

        private static void Save(Window w, string path)
        {
            w.UpdateLayout();
            var root = (FrameworkElement)w.Content;
            int pw = (int)Math.Ceiling(root.ActualWidth + root.Margin.Left + root.Margin.Right), ph = (int)Math.Ceiling(root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(ScreenDataCalc.UI.Ui.B("Bg0"), null, new Rect(0, 0, pw, ph));
                // 枠を決めておかないと、中身の端に合わせて引き伸ばされて余白が消える
                var brush = new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, pw, ph), Stretch = Stretch.None };
                dc.DrawRectangle(brush, null, new Rect(0, 0, pw, ph));
            }
            ImageIo.Save(ImageIo.Render(dv, pw, ph), path);
        }
    }
}
