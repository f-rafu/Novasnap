using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace Novasnap.Sys
{
    /// <summary>
    /// 動く GIF。コマの重ね方・消し方は GDI+ に任せて、出すコマだけをその都度作る（全部のコマは持たない）。
    /// 回数の指定は見ずに、閉じるまで繰り返す
    /// </summary>
    public sealed class GifPlayer : IDisposable
    {
        /// <summary>GDI+ のコマごとの待ち時間の記録</summary>
        private const int FrameDelay = 0x5100;

        /// <summary>これより遅れたら、追いかけずに今から数え直す（スリープの後など）</summary>
        private const double MaxLag = 500;

        /// <summary>GDI+ は読み終わるまで元の流れを使うので、持っておく</summary>
        private readonly MemoryStream _stream;
        private readonly D.Bitmap _gif;
        private readonly D.Bitmap _canvas;
        private readonly WriteableBitmap _image;
        private readonly int[] _delays;
        private readonly DispatcherTimer _timer = new();
        private readonly Stopwatch _clock = new();
        private double _due;
        private bool _disposed;

        /// <summary>元のファイルの中身（GIF のまま保存する時に使う）</summary>
        public byte[] Bytes { get; }

        /// <summary>今のコマ。再生中は中身が差し替わる</summary>
        public BitmapSource Image => _image;

        /// <summary>今のコマの番号（0 から）</summary>
        public int Index { get; private set; }

        /// <summary>動く GIF でない（GIF でない・1 コマ・読めない）なら null</summary>
        public static GifPlayer? TryCreate(byte[] bytes)
        {
            if (bytes.Length < 6 || bytes[0] != 'G' || bytes[1] != 'I' || bytes[2] != 'F') return null;
            var stream = new MemoryStream(bytes);
            D.Bitmap? gif = null;
            try
            {
                gif = new D.Bitmap(stream);
                if (gif.GetFrameCount(D.Imaging.FrameDimension.Time) > 1) return new GifPlayer(bytes, stream, gif);
            }
            catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { }
            gif?.Dispose();
            stream.Dispose();
            return null;
        }

        private GifPlayer(byte[] bytes, MemoryStream stream, D.Bitmap gif)
        {
            (Bytes, _stream, _gif) = (bytes, stream, gif);
            var delay = gif.PropertyIdList.Contains(FrameDelay) ? gif.GetPropertyItem(FrameDelay)?.Value : null;
            _delays = GifTiming.Delays(delay, gif.GetFrameCount(D.Imaging.FrameDimension.Time));
            _canvas = new D.Bitmap(gif.Width, gif.Height, D.Imaging.PixelFormat.Format32bppArgb);
            _image = new WriteableBitmap(gif.Width, gif.Height, 96, 96, PixelFormats.Bgra32, null);
            _timer.Tick += (_, _) => Next();
            Draw();
        }

        /// <summary>今のコマの写し（コピー・編集・保存に渡す。別のスレッドからも読める）</summary>
        public BitmapSource Still()
        {
            var copy = _image.Clone();
            copy.Freeze();
            return copy;
        }

        /// <summary>今のコマから動かす。動いていれば何もしない</summary>
        public void Play()
        {
            if (_disposed || _timer.IsEnabled) return;
            _clock.Restart();
            _due = _delays[Index];
            _timer.Interval = TimeSpan.FromMilliseconds(_due);
            _timer.Start();
        }

        public void Pause() => _timer.Stop();

        private void Next()
        {
            Index = (Index + 1) % _delays.Length;
            try { Draw(); }
            catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.ExternalException)
            {
                // 途中が壊れている GIF は、出せた所で止める
                _timer.Stop();
                return;
            }
            // タイマーの刻みは粗いので、遅れた分は次の待ち時間から引く
            double now = _clock.Elapsed.TotalMilliseconds;
            _due += _delays[Index];
            if (now - _due > MaxLag) _due = now + _delays[Index];
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, _due - now));
        }

        private void Draw()
        {
            _gif.SelectActiveFrame(D.Imaging.FrameDimension.Time, Index);
            var all = new D.Rectangle(0, 0, _canvas.Width, _canvas.Height);
            using (var g = D.Graphics.FromImage(_canvas))
            {
                // 透明な所もそのまま、1 画素ずつ写す
                g.CompositingMode = D.Drawing2D.CompositingMode.SourceCopy;
                g.InterpolationMode = D.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = D.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(_gif, all);
            }
            var data = _canvas.LockBits(all, D.Imaging.ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format32bppArgb);
            try { _image.WritePixels(new Int32Rect(0, 0, all.Width, all.Height), data.Scan0, data.Stride * all.Height, data.Stride); }
            finally { _canvas.UnlockBits(data); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Stop();
            _canvas.Dispose();
            _gif.Dispose();
            _stream.Dispose();
        }
    }
}
