using System;

namespace Novasnap
{
    /// <summary>四角の大きさを変えるつまみ。0 = 左上 から時計回りに 7 = 左</summary>
    public static class RectEdit
    {
        public static (double X, double Y) Handle(double l, double t, double r, double b, int handle) => handle switch
        {
            0 => (l, t),
            1 => ((l + r) / 2, t),
            2 => (r, t),
            3 => (r, (t + b) / 2),
            4 => (r, b),
            5 => ((l + r) / 2, b),
            6 => (l, b),
            _ => (l, (t + b) / 2),
        };

        /// <summary>つまみを (x, y) に動かした後の四角。反対側を越えたら裏返る。keepRatio は角のつまみで縦横の比を保つ</summary>
        public static (double L, double T, double R, double B) Resize(double l, double t, double r, double b, int handle, double x, double y, bool keepRatio)
        {
            bool left = handle is 0 or 6 or 7, right = handle is 2 or 3 or 4, top = handle is 0 or 1 or 2, bottom = handle is 4 or 5 or 6;
            double w = r - l, h = b - t;
            if (keepRatio && (left || right) && (top || bottom) && w > 0 && h > 0)
            {
                // 動かさない角からの大きさを、大きく動いた方に合わせる
                double ax = left ? r : l, ay = top ? b : t;
                double k = Math.Max(Math.Abs(x - ax) / w, Math.Abs(y - ay) / h);
                x = ax + (x < ax ? -1 : 1) * w * k;
                y = ay + (y < ay ? -1 : 1) * h * k;
            }
            if (left) l = x;
            if (right) r = x;
            if (top) t = y;
            if (bottom) b = y;
            return (Math.Min(l, r), Math.Min(t, b), Math.Max(l, r), Math.Max(t, b));
        }
    }
}
