using System;

namespace Novasnap
{
    /// <summary>囲んだ後のメニューを置く場所。範囲の右端に揃えて下、入らなければ上、どちらも無理なら範囲の内側の下</summary>
    public static class MenuPlace
    {
        private const double Gap = 8;

        /// <summary>範囲（left〜bottom）とメニューの大きさ・画面の大きさから、メニューの左上を返す。画面からははみ出さない</summary>
        public static (double X, double Y) Near(double left, double top, double right, double bottom, double width, double height,
            double areaWidth, double areaHeight)
        {
            // 範囲がこの画面からはみ出していれば、見えている所に合わせる
            double seenRight = Math.Min(right, areaWidth), seenTop = Math.Max(top, 0), seenBottom = Math.Min(bottom, areaHeight);
            double y = seenBottom + Gap;
            if (y + height + Gap > areaHeight) y = seenTop - Gap - height;
            if (y < Gap) y = seenBottom - Gap - height;
            return (Keep(seenRight - width, width, areaWidth), Keep(y, height, areaHeight));
        }

        private static double Keep(double at, double size, double area) => Math.Max(Gap, Math.Min(at, area - size - Gap));
    }
}
