using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenDataCalc.Core;
using D = System.Drawing;

namespace Novasnap.Sys
{
    /// <summary>画像の変換・保存・読み込み・クリップボード。どれも 96 DPI（1 画素 = 1 単位）で扱う</summary>
    public static class ImageIo
    {
        public static BitmapSource FromGdi(D.Bitmap bmp)
        {
            var data = bmp.LockBits(new D.Rectangle(0, 0, bmp.Width, bmp.Height), D.Imaging.ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var src = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * bmp.Height, data.Stride);
                src.Freeze();
                return src;
            }
            finally { bmp.UnlockBits(data); }
        }

        public static D.Bitmap ToGdi(BitmapSource image)
        {
            var src = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var bmp = new D.Bitmap(src.PixelWidth, src.PixelHeight, D.Imaging.PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new D.Rectangle(0, 0, bmp.Width, bmp.Height), D.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
            try { src.CopyPixels(Int32Rect.Empty, data.Scan0, data.Stride * bmp.Height, data.Stride); }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        public static BitmapSource Crop(BitmapSource image, Int32Rect r)
        {
            var c = new CroppedBitmap(image, r);
            c.Freeze();
            return c;
        }

        /// <summary>囲んだ形の外を透明にする。points は image の画素の位置</summary>
        public static BitmapSource Mask(BitmapSource image, Point[] points)
        {
            var geo = new StreamGeometry();
            using (var c = geo.Open())
            {
                c.BeginFigure(points[0], true, true);
                c.PolyLineTo(points[1..], true, true);
            }
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushClip(geo);
                dc.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
            }
            return Render(visual, image.PixelWidth, image.PixelHeight);
        }

        /// <summary>左右を返してから回した画像。90° 刻みは画素のまま、それ以外は外側が透けた一回り大きい画像になる</summary>
        public static BitmapSource Turn(BitmapSource image, ImageTurn turn)
        {
            if (turn.IsNone) return image;
            if (turn.IsRightAngle)
            {
                var t = new TransformGroup();
                if (turn.Flipped) t.Children.Add(new ScaleTransform(-1, 1));
                t.Children.Add(new RotateTransform(turn.Angle));
                var turned = new TransformedBitmap(image, t);
                turned.Freeze();
                return turned;
            }
            var (w, h) = turn.Size(image.PixelWidth, image.PixelHeight);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(w / 2.0, h / 2.0));
                dc.PushTransform(new RotateTransform(turn.Angle));
                dc.PushTransform(new ScaleTransform(turn.Flipped ? -1 : 1, 1));
                dc.DrawImage(image, new Rect(-image.PixelWidth / 2.0, -image.PixelHeight / 2.0, image.PixelWidth, image.PixelHeight));
            }
            return Render(visual, w, h);
        }

        public static BitmapSource Render(Visual visual, int width, int height)
        {
            var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>画像の文字を読み取る。読み取りの部品が無ければ InvalidOperationException</summary>
        public static Task<string> ReadTextAsync(BitmapSource image)
        {
            // 大きい画像は読み方を何通りも試すと遅く、結果もほぼ変わらない
            var options = new OcrOptions("auto", (long)image.PixelWidth * image.PixelHeight > 500_000 ? "none" : "auto");
            return Task.Run(async () =>
            {
                using var bmp = ToGdi(image);
                return await OcrReader.ReadAsync(bmp, options);
            });
        }

        public static byte[] Png(BitmapSource image) => Encode(new PngBitmapEncoder(), image);

        /// <summary>拡張子（png / jpg / bmp）の形で保存する。フォルダは作る</summary>
        public static void Save(BitmapSource image, string path, int jpegQuality = 92)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var bytes = ext switch
            {
                ".jpg" or ".jpeg" => Encode(new JpegBitmapEncoder { QualityLevel = jpegQuality }, Opaque(image)),
                ".bmp" => Encode(new BmpBitmapEncoder(), Opaque(image)),
                _ => Png(image),
            };
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllBytes(path, bytes);
        }

        /// <summary>画像を読む（写真の向きの記録を反映する）。全部読んでから開くので、元のファイルは掴まない</summary>
        public static BitmapSource Load(string path)
        {
            using var s = new MemoryStream(File.ReadAllBytes(path));
            var frame = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            var src = Orient(new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0), Orientation(frame));
            int stride = src.PixelWidth * 4;
            var pixels = new byte[stride * src.PixelHeight];
            src.CopyPixels(pixels, stride, 0);
            var image = BitmapSource.Create(src.PixelWidth, src.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            image.Freeze();
            return image;
        }

        /// <summary>EXIF の向き（1〜8）。記録が無ければ 1</summary>
        private static int Orientation(BitmapFrame frame)
        {
            try { return frame.Metadata is BitmapMetadata m && m.GetQuery("System.Photo.Orientation") is ushort v ? v : 1; }
            catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return 1; }
        }

        /// <summary>左右を返してから回す</summary>
        private static BitmapSource Orient(BitmapSource image, int orientation)
        {
            int angle = orientation switch { 3 or 4 => 180, 6 or 7 => 90, 5 or 8 => 270, _ => 0 };
            if (orientation is 2 or 4 or 5 or 7) image = new TransformedBitmap(image, new ScaleTransform(-1, 1));
            return angle == 0 ? image : new TransformedBitmap(image, new RotateTransform(angle));
        }

        /// <summary>クリップボードにコピーした GIF ファイル（1 つだけの時）。無ければ null</summary>
        public static string? GifFileFromClipboard()
        {
            try
            {
                return Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: 1 } files
                    && files[0] is { } file && file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) ? file : null;
            }
            catch (System.Runtime.InteropServices.ExternalException) { return null; }
        }

        /// <summary>クリップボードの画像。無ければ null</summary>
        public static BitmapSource? FromClipboard()
        {
            try
            {
                if (Clipboard.GetData("PNG") is MemoryStream png)
                {
                    var frame = BitmapDecoder.Create(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                    frame.Freeze();
                    return frame;
                }
                var image = Clipboard.GetImage();
                if (image == null) return null;
                // DIB は透明度の欄が 0 のことがあるので、不透明として扱う
                var opaque = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
                opaque.Freeze();
                return opaque;
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or NotSupportedException or IOException) { return null; }
        }

        /// <summary>クリップボードに画像を置く（画面を止めないように別のスレッドで）</summary>
        public static async Task<bool> CopyAsync(BitmapSource image)
        {
            var (dib, png) = await Task.Run(() => (Dib(image), Png(image)));
            return await ClipboardIo.SetImageAsync(dib, png);
        }

        /// <summary>BITMAPINFOHEADER + 下の行から並べた 32 ビットの画素。透明な所は白</summary>
        private static byte[] Dib(BitmapSource image)
        {
            var src = new FormatConvertedBitmap(Opaque(image), PixelFormats.Bgr32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
            var pixels = new byte[stride * h];
            src.CopyPixels(pixels, stride, 0);
            var dib = new byte[40 + pixels.Length];
            using var bw = new BinaryWriter(new MemoryStream(dib));
            bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)32);
            bw.Write(0); bw.Write(pixels.Length); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
            for (int y = h - 1; y >= 0; y--) bw.Write(pixels, y * stride, stride);
            return dib;
        }

        /// <summary>透明な所がある画像は、白の上に重ねる</summary>
        private static BitmapSource Opaque(BitmapSource image)
        {
            if (image.Format == PixelFormats.Bgr32 || image.Format == PixelFormats.Bgr24) return image;
            var visual = new DrawingVisual();
            var rect = new Rect(0, 0, image.PixelWidth, image.PixelHeight);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, rect);
                dc.DrawImage(image, rect);
            }
            return Render(visual, image.PixelWidth, image.PixelHeight);
        }

        private static byte[] Encode(BitmapEncoder enc, BitmapSource image)
        {
            enc.Frames.Add(BitmapFrame.Create(image));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }
    }
}
