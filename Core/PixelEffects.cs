using System;

namespace Novasnap
{
    /// <summary>画素（1 画素 4 バイト、左上から行の順）にかける、隠すための効果</summary>
    public static class PixelEffects
    {
        /// <summary>block × block ごとの平均の色にする</summary>
        public static void Pixelate(byte[] px, int width, int height, int block)
        {
            block = Math.Max(2, block);
            for (int y0 = 0; y0 < height; y0 += block)
                for (int x0 = 0; x0 < width; x0 += block)
                {
                    int x1 = Math.Min(width, x0 + block), y1 = Math.Min(height, y0 + block), count = (x1 - x0) * (y1 - y0);
                    for (int c = 0; c < 4; c++)
                    {
                        long sum = 0;
                        for (int y = y0; y < y1; y++)
                            for (int x = x0; x < x1; x++) sum += px[(y * width + x) * 4 + c];
                        byte average = (byte)((sum + count / 2) / count);
                        for (int y = y0; y < y1; y++)
                            for (int x = x0; x < x1; x++) px[(y * width + x) * 4 + c] = average;
                    }
                }
        }

        /// <summary>横と縦の平均を 3 回重ねる（なめらかなぼかし）。端は端の画素が続くとみなす</summary>
        public static void Blur(byte[] px, int width, int height, int radius)
        {
            if (radius < 1 || width < 1 || height < 1) return;
            var line = new byte[Math.Max(width, height)];
            for (int pass = 0; pass < 3; pass++)
                for (int c = 0; c < 4; c++)
                {
                    for (int y = 0; y < height; y++) Average(px, line, (y * width) * 4 + c, 4, width, radius);
                    for (int x = 0; x < width; x++) Average(px, line, x * 4 + c, width * 4, height, radius);
                }
        }

        private static void Average(byte[] px, byte[] line, int start, int step, int count, int radius)
        {
            for (int i = 0; i < count; i++) line[i] = px[start + i * step];
            int size = radius * 2 + 1;
            int sum = line[0] * radius;
            for (int i = 0; i <= radius; i++) sum += line[Math.Min(i, count - 1)];
            for (int i = 0; i < count; i++)
            {
                px[start + i * step] = (byte)((sum + size / 2) / size);
                sum += line[Math.Min(i + radius + 1, count - 1)] - line[Math.Max(i - radius, 0)];
            }
        }
    }
}
