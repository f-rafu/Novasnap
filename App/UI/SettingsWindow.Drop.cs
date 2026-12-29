using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>設定画面に画像ファイルを落として、編集か参考表示で開く</summary>
    public sealed partial class SettingsWindow
    {
        private FrameworkElement _dropHint = new Grid();
        /// <summary>ドラッグが窓の外へ出たかを見る（中の部品をまたぐだけでも DragLeave が来るので、少し待って消す）</summary>
        private DispatcherTimer? _dropHide;

        /// <summary>中の欄がドラッグを使う前に受ける。画像ファイル以外はそのまま通す</summary>
        private void InitDrop()
        {
            AllowDrop = true;
            _dropHide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _dropHide.Tick += (_, _) => ShowDropHint(false);
            PreviewDragEnter += OnDrag;
            PreviewDragOver += OnDrag;
            PreviewDragLeave += (_, _) => _dropHide.Start();
            PreviewDrop += OnDrop;
        }

        private static string[] Images(DragEventArgs e) => ImageFiles.Pick(e.Data.GetData(DataFormats.FileDrop) as string[]);

        private void OnDrag(object sender, DragEventArgs e)
        {
            if (Images(e).Length == 0) return;
            _dropHide!.Stop();
            ShowDropHint(true);
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            ShowDropHint(false);
            var files = Images(e);
            if (files.Length == 0) return;
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            Activate();
            // 落とした側（エクスプローラーなど）を待たせないように、抜けてから聞く
            Dispatcher.BeginInvoke(() =>
            {
                Activate();
                if (DropDialog.Ask(this, files) is { } pin) App.OpenImages(files, pin);
            });
        }

        /// <summary>「ここに落とせる」の表示。見た目の確認にも使う</summary>
        public void ShowDropHint(bool show)
        {
            _dropHide!.Stop();
            if (show == (_dropHint.Visibility == Visibility.Visible)) return;
            _dropHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show) Ui.FadeIn(_dropHint, 0);
        }

        private static FrameworkElement DropHint()
        {
            var back = new Border { Opacity = 0.94 };
            back.SetResourceReference(Border.BackgroundProperty, "Bg0");

            var frame = new Rectangle { Margin = new Thickness(16), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, RadiusX = 8, RadiusY = 8 };
            frame.SetResourceReference(Shape.StrokeProperty, "Accent");

            var text = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(32) };
            var title = Ui.Text(Loc.T("drop.hint"), "Text", 18, bold: true);
            var sub = Ui.Text(Loc.T("drop.sub"), "Text2", 12);
            title.HorizontalAlignment = sub.HorizontalAlignment = HorizontalAlignment.Center;
            title.TextAlignment = sub.TextAlignment = TextAlignment.Center;
            title.TextWrapping = sub.TextWrapping = TextWrapping.Wrap;
            sub.Margin = new Thickness(0, 8, 0, 0);
            text.Children.Add(title);
            text.Children.Add(sub);

            var hint = new Grid { Visibility = Visibility.Collapsed };
            hint.Children.Add(back);
            hint.Children.Add(frame);
            hint.Children.Add(text);
            return hint;
        }
    }
}
