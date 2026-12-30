using System;
using System.Windows;
using System.Windows.Threading;

namespace Novasnap.UI
{
    /// <summary>設定画面に画像ファイルを落として、編集か参考表示で開く</summary>
    public sealed partial class SettingsWindow
    {
        private DropOverlay _dropHint = new();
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
            _dropHint.UpdateLayout();
            _dropHint.Highlight(e.GetPosition(_dropHint));
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            var files = Images(e);
            // 消す前に、落とした側を見る
            var side = files.Length > 0 && _dropHint.Visibility == Visibility.Visible ? _dropHint.PinAt(e.GetPosition(_dropHint)) : null;
            ShowDropHint(false);
            if (files.Length == 0) return;
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            Activate();
            // 落とした側（エクスプローラーなど）を待たせないように、抜けてから聞く
            Dispatcher.BeginInvoke(() =>
            {
                Activate();
                if ((side ?? DropDialog.Ask(this, files)) is { } pin) App.OpenImages(files, pin);
            });
        }

        /// <summary>「ここに落とせる」の表示。見た目の確認にも使う</summary>
        public void ShowDropHint(bool show)
        {
            _dropHide!.Stop();
            _dropHint.Show(show);
        }
    }
}
