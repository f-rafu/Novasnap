using System;

namespace Novasnap
{
    /// <summary>動く GIF の 1 コマを出しておく時間</summary>
    public static class GifTiming
    {
        /// <summary>
        /// コマごとのミリ秒。raw は GDI+ の FrameDelay（1 コマ 4 バイト、1/100 秒単位）。
        /// 指定が無い・短すぎる（1 以下）コマは、ブラウザーと同じく 100ms にする
        /// </summary>
        public static int[] Delays(byte[]? raw, int frames)
        {
            var delays = new int[frames];
            for (int i = 0; i < frames; i++)
            {
                int hundredths = raw != null && raw.Length >= (i + 1) * 4 ? BitConverter.ToInt32(raw, i * 4) : 0;
                delays[i] = hundredths <= 1 ? 100 : hundredths * 10;
            }
            return delays;
        }
    }
}
