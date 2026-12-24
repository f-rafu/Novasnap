using System.Collections.Generic;

namespace Novasnap
{
    /// <summary>画面上の四角（物理ピクセル）</summary>
    public readonly record struct Box(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;
        public int Bottom => Y + Height;
        public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
    }

    /// <summary>撮った時点の窓 1 つ。App が null ならデスクトップ・タスクバー（Main 扱い）</summary>
    public sealed record WindowSpot(Box Bounds, string? App);

    /// <summary>選んだ範囲が、どのアプリの画面かを決める</summary>
    public static class AppPicker
    {
        private const int Grid = 24;

        /// <summary>
        /// 範囲の中の点を順に調べ、いちばん手前にある窓を数える。
        /// 1 つのアプリが share 以上を占めていればその名前、そうでなければ null（Main）
        /// </summary>
        /// <param name="front">手前から順の窓</param>
        public static string? Pick(Box area, IReadOnlyList<WindowSpot> front, double share = 0.6)
        {
            if (area.Width <= 0 || area.Height <= 0) return null;
            var count = new Dictionary<string, int>();
            for (int iy = 0; iy < Grid; iy++)
            for (int ix = 0; ix < Grid; ix++)
            {
                int x = area.X + (int)((ix + 0.5) * area.Width / Grid);
                int y = area.Y + (int)((iy + 0.5) * area.Height / Grid);
                foreach (var w in front)
                {
                    if (!w.Bounds.Contains(x, y)) continue;
                    if (w.App != null) count[w.App] = count.GetValueOrDefault(w.App) + 1;
                    break;
                }
            }
            foreach (var (app, n) in count)
                if (n >= Grid * Grid * share) return app;
            return null;
        }
    }
}
