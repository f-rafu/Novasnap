using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ScreenDataCalc.Core
{
    /// <summary>範囲の色を調べた結果</summary>
    public readonly record struct AreaColor(Color Average, Color Dominant, int Matched, int Total)
    {
        /// <summary>指定した色に近い点の割合 (%)</summary>
        public double Rate => Total == 0 ? 0 : Matched * 100.0 / Total;
    }

    /// <summary>画像の画素を扱う処理（範囲の色の集計と、文字認識の前の下ごしらえ）</summary>
    public static class ImageFilters
    {
        public static int[] GetPixels(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var px = new int[bmp.Width * bmp.Height];
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, px, y * bmp.Width, bmp.Width);
                return px;
            }
            finally { bmp.UnlockBits(data); }
        }

        public static Bitmap FromPixels(int[] px, int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(px, y * w, data.Scan0 + y * data.Stride, w);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        // ---------- 範囲の色 ----------

        /// <summary>平均の色、一番多い色、target に近い点の数を調べる</summary>
        public static AreaColor Analyze(Bitmap bmp, Color target, int tolerance)
        {
            var px = GetPixels(bmp);
            long sr = 0, sg = 0, sb = 0;
            int matched = 0;
            // 一番多い色: RGB を各 16 段階にまとめて数え、最多のまとまりの平均を返す
            var count = new int[4096];
            var br = new long[4096];
            var bg = new long[4096];
            var bb = new long[4096];
            foreach (var p in px)
            {
                int r = (p >> 16) & 0xFF, g = (p >> 8) & 0xFF, b = p & 0xFF;
                sr += r; sg += g; sb += b;
                if (Math.Abs(r - target.R) <= tolerance && Math.Abs(g - target.G) <= tolerance && Math.Abs(b - target.B) <= tolerance) matched++;
                int k = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
                count[k]++; br[k] += r; bg[k] += g; bb[k] += b;
            }
            int best = 0;
            for (int i = 1; i < count.Length; i++) if (count[i] > count[best]) best = i;
            long n = Math.Max(1, px.Length), m = Math.Max(1, count[best]);
            var avg = Color.FromArgb((int)((sr + n / 2) / n), (int)((sg + n / 2) / n), (int)((sb + n / 2) / n));
            var dom = Color.FromArgb((int)((br[best] + m / 2) / m), (int)((bg[best] + m / 2) / m), (int)((bb[best] + m / 2) / m));
            return new AreaColor(avg, dom, matched, px.Length);
        }

        // ---------- 文字認識の下ごしらえ ----------

        /// <summary>拡大（なめらか）</summary>
        public static Bitmap Resize(Bitmap src, double scale)
        {
            int w = Math.Max(1, (int)Math.Round(src.Width * scale)), h = Math.Max(1, (int)Math.Round(src.Height * scale));
            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(dst);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var wrap = new ImageAttributes();
            wrap.SetWrapMode(WrapMode.TileFlipXY); // 端に黒い線が出ないように
            g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, wrap);
            return dst;
        }

        /// <summary>周りに余白を足す（端に接した文字は読み落とされやすい）</summary>
        public static Bitmap Pad(Bitmap src, int pad)
        {
            var dst = new Bitmap(src.Width + pad * 2, src.Height + pad * 2, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(dst);
            g.Clear(BorderColor(src));
            g.DrawImage(src, new Rectangle(pad, pad, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            return dst;
        }

        /// <summary>外周の色の中央値（＝背景の色とみなす）</summary>
        private static Color BorderColor(Bitmap bmp)
        {
            var px = GetPixels(bmp);
            int w = bmp.Width, h = bmp.Height, n = 0;
            var r = new int[256]; var g = new int[256]; var b = new int[256];
            void Add(int p) { r[(p >> 16) & 0xFF]++; g[(p >> 8) & 0xFF]++; b[p & 0xFF]++; n++; }
            for (int x = 0; x < w; x++) { Add(px[x]); Add(px[(h - 1) * w + x]); }
            for (int y = 0; y < h; y++) { Add(px[y * w]); Add(px[y * w + w - 1]); }
            return Color.FromArgb(Percentile(r, n, 0.5), Percentile(g, n, 0.5), Percentile(b, n, 0.5));
        }

        private static int Percentile(int[] hist, int total, double q)
        {
            long need = (long)(total * q), sum = 0;
            for (int i = 0; i < hist.Length; i++)
            {
                sum += hist[i];
                if (sum > need) return i;
            }
            return hist.Length - 1;
        }

        private static int Gray(int p) => (((p >> 16) & 0xFF) * 299 + ((p >> 8) & 0xFF) * 587 + (p & 0xFF) * 114) / 1000;

        private static int Pack(int v) => unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v;

        /// <summary>明るさの境目（大津の方法）</summary>
        private static int Otsu(int[] hist, int total)
        {
            double sum = 0;
            for (int i = 0; i < 256; i++) sum += i * (double)hist[i];
            double sumB = 0, best = -1;
            int wB = 0, t = 127;
            for (int i = 0; i < 256; i++)
            {
                wB += hist[i];
                if (wB == 0) continue;
                int wF = total - wB;
                if (wF == 0) break;
                sumB += i * (double)hist[i];
                double mB = sumB / wB, mF = (sum - sumB) / wF;
                double between = (double)wB * wF * (mB - mF) * (mB - mF);
                if (between > best) { best = between; t = i; }
            }
            return t;
        }

        /// <summary>
        /// 白黒にして「白い背景に黒い文字」へそろえる。
        /// binary なら境目で白黒をはっきり分け、そうでなければ濃淡を残してコントラストを上げる。
        /// </summary>
        public static Bitmap ToDarkOnLight(Bitmap src, bool binary)
        {
            var px = GetPixels(src);
            int w = src.Width, h = src.Height;
            var v = new byte[px.Length];
            var hist = new int[256];
            for (int i = 0; i < px.Length; i++) { v[i] = (byte)Gray(px[i]); hist[v[i]]++; }
            int t = Otsu(hist, px.Length);

            // 外周は背景とみなす。外周が暗い側なら反転する
            int dark = 0, edge = 0;
            void Look(int i) { edge++; if (v[i] <= t) dark++; }
            for (int x = 0; x < w; x++) { Look(x); Look((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Look(y * w); Look(y * w + w - 1); }
            bool invert = dark * 2 > edge;

            int lo = Percentile(hist, px.Length, 0.01), hi = Percentile(hist, px.Length, 0.99);
            int range = Math.Max(24, hi - lo); // 一様な画面のノイズを強調しすぎない
            for (int i = 0; i < px.Length; i++)
            {
                int g = binary
                    ? Math.Clamp((v[i] - t) * 6 + 128, 0, 255)       // 境目の前後だけ少し濃淡を残す
                    : Math.Clamp((v[i] - lo) * 255 / range, 0, 255);
                px[i] = Pack(invert ? 255 - g : g);
            }
            return FromPixels(px, w, h);
        }

        /// <summary>指定した色に近い部分だけを黒い文字にする（背景に模様がある画面向け）</summary>
        public static Bitmap ExtractColor(Bitmap src, Color color, int tolerance)
        {
            var px = GetPixels(src);
            for (int i = 0; i < px.Length; i++)
            {
                int p = px[i];
                int d = Math.Max(Math.Abs(((p >> 16) & 0xFF) - color.R),
                        Math.Max(Math.Abs(((p >> 8) & 0xFF) - color.G), Math.Abs((p & 0xFF) - color.B)));
                // 差が tolerance で中間の灰色。ふちの濃淡を残すほうが読み取りやすい
                px[i] = Pack(Math.Clamp(d * 128 / Math.Max(1, tolerance), 0, 255));
            }
            return FromPixels(px, src.Width, src.Height);
        }
    }
}
