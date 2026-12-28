using System;
using System.Runtime.InteropServices;

namespace Novasnap
{
    /// <summary>画素を混ぜずに大きさを変える（ドット絵向け）。画素の間に隙間を空けることもできる</summary>
    public static class PixelScale
    {
        /// <summary>1 辺と、全体の画素数の上限</summary>
        public const int MaxSide = 16000;
        public const long MaxPixels = 100_000_000;

        /// <summary>
        /// 画素の間に gap の隙間を空ける時の、指定の長さに一番近い長さ。
        /// どの画素も同じ大きさ（1 以上）になり、隙間は画素の間だけに入る
        /// </summary>
        public static int Gapped(int source, int target, int gap)
        {
            long cell = Math.Max(1, (long)Math.Round((target + (double)gap) / source) - gap);
            return (int)Math.Min(int.MaxValue, source * cell + (long)(source - 1) * gap);
        }

        /// <param name="bgra">画素（1 画素 4 バイト、行の詰め物なし）</param>
        /// <param name="gap">画素の間の隙間。0 でなければ、大きさは <see cref="Gapped"/> で求めた値にする</param>
        /// <param name="gapColor">隙間の色（BGRA を下の位から。0 は透明）</param>
        public static byte[] Resize(byte[] bgra, int width, int height, int toWidth, int toHeight, int gap = 0, uint gapColor = 0)
        {
            if (width <= 0 || height <= 0 || toWidth <= 0 || toHeight <= 0 || bgra.Length < (long)width * height * 4) throw new ArgumentException("大きさが合わない");
            var columns = Map(width, toWidth, gap);
            var rows = Map(height, toHeight, gap);
            var result = new byte[checked(toWidth * toHeight * 4)];
            var from = MemoryMarshal.Cast<byte, uint>(bgra.AsSpan());
            var to = MemoryMarshal.Cast<byte, uint>(result.AsSpan());
            for (int y = 0; y < toHeight; y++)
            {
                var line = to.Slice(y * toWidth, toWidth);
                // 同じ元の行が続く所は、上の行を写すだけ
                if (y > 0 && rows[y] == rows[y - 1]) { to.Slice((y - 1) * toWidth, toWidth).CopyTo(line); continue; }
                if (rows[y] < 0) { line.Fill(gapColor); continue; }
                var source = from.Slice(rows[y] * width, width);
                for (int x = 0; x < toWidth; x++) line[x] = columns[x] < 0 ? gapColor : source[columns[x]];
            }
            return result;
        }

        /// <summary>出力の位置ごとの、元の位置（隙間は -1）</summary>
        private static int[] Map(int source, int target, int gap)
        {
            var map = new int[target];
            if (gap <= 0)
            {
                // 画素の真ん中で取る（整数倍ならそのまま同じ大きさの升になる）
                for (int i = 0; i < target; i++) map[i] = (int)((2L * i + 1) * source / (2L * target));
                return map;
            }
            if ((target + (long)gap) % source != 0) throw new ArgumentException("隙間を空ける大きさは Gapped で求める");
            int step = (int)((target + (long)gap) / source), cell = step - gap;
            for (int i = 0; i < target; i++) map[i] = i % step < cell ? i / step : -1;
            return map;
        }
    }
}
