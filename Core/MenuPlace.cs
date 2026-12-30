using System;

namespace Novasnap
{
    /// <summary>
    /// 囲んだ後のメニューを置く場所: 範囲の外側で、マウスにいちばん近い所（下・上・右・左の順で、同じ近さなら先）。
    /// どの側にも入らなければ（画面いっぱいの範囲）、範囲の内側のマウスの近く
    /// </summary>
    public static class MenuPlace
    {
        private const double Gap = 8;

        /// <summary>範囲（left〜bottom）・マウス・メニューの大きさ・画面の大きさから、メニューの左上を返す。画面からははみ出さない</summary>
        public static (double X, double Y) Near(double left, double top, double right, double bottom, double mouseX, double mouseY,
            double width, double height, double areaWidth, double areaHeight)
        {
            // 辺に沿った向きは、マウスを中心にして画面に収める
            double along = Keep(mouseX - width / 2, width, areaWidth), across = Keep(mouseY - height / 2, height, areaHeight);
            (double X, double Y)? best = null;
            double near = double.MaxValue;
            foreach (var (x, y) in new[]
            {
                (along, Math.Max(bottom + Gap, Gap)), (along, Math.Min(top - Gap, areaHeight - Gap) - height),
                (Math.Max(right + Gap, Gap), across), (Math.Min(left - Gap, areaWidth - Gap) - width, across),
            })
            {
                if (x < Gap || y < Gap || x + width > areaWidth - Gap || y + height > areaHeight - Gap) continue;
                double dx = Math.Max(0, Math.Max(x - mouseX, mouseX - x - width)), dy = Math.Max(0, Math.Max(y - mouseY, mouseY - y - height));
                if (dx * dx + dy * dy >= near) continue;
                (best, near) = ((x, y), dx * dx + dy * dy);
            }
            if (best is { } found) return found;
            double below = mouseY + Gap * 2;
            if (below + height > areaHeight - Gap) below = mouseY - Gap * 2 - height;
            return (along, Keep(below, height, areaHeight));
        }

        private static double Keep(double at, double size, double area) => Math.Max(Gap, Math.Min(at, area - size - Gap));
    }
}
