using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Novasnap
{
    /// <summary>
    /// 画面の画像から四角（窓・欄・ボタン・表のマス）を見つける。
    /// <see cref="From"/> で辺（まっすぐな色の境目）と色の塊（RectFinder.Blobs.cs）を拾っておき、<see cref="RectsAt"/> で点を囲む四角を組む。
    /// 座標は画像の画素。辺の位置は画素の境目（Left は中の最初の画素、Right は中の最後の画素 + 1）
    /// </summary>
    public sealed partial class RectFinder
    {
        /// <summary>これより小さい四角は出さない</summary>
        public const int MinSize = 16;
        private const int Step = 5;          // 隣の画素とこれ以上違えば色の境目（#1E1E1E と #252526 の差は 7〜8）
        private const int MinPiece = 5;      // これより短い切れ端は捨てる
        private const int MaxGap = 2;        // 交差する線などの切れ目はつなぐ
        private const int MinRun = 12;       // 辺の一部に使う長さ
        private const double Filled = 0.85;  // 辺がこの割合以上埋まれば四角の辺
        private const int Corner = 14;       // 角丸のぶん、辺の両端は見ない
        private const int Uneven = 4;        // 角で、縦と横の線が手前で切れる長さの差の上限（角丸は同じだけ切れる）
        private const int Same = 3;          // 四辺がこれ以内の四角は同じもの
        private const int Near = 24;         // 点の近くを通る線だけを候補にする
        private const int SnapRun = 16;      // 吸い付く相手にする辺の長さ

        /// <summary>同じ向きの線。位置（縦の線なら x）ごとに、線がある区間を [始, 終, 始, 終…] で持つ</summary>
        private sealed class Lines
        {
            public readonly int[]?[] Runs;
            public int[] At = Array.Empty<int>();
            /// <summary>すぐ小さい側（大きい側）の線が、この線をほぼ含んでいる</summary>
            private bool[] _low = Array.Empty<bool>(), _high = Array.Empty<bool>();

            public Lines(int count) => Runs = new int[]?[count];

            public bool HasOuter(int at, bool far) => far ? _high[at] : _low[at];

            /// <summary>画面の端などの線を足す（重なる区間はまとめる）</summary>
            public void Add(int at, int from, int to)
            {
                var spans = new List<(int From, int To)> { (from, to) };
                if (Runs[at] is { } old)
                    for (int i = 0; i < old.Length; i += 2) spans.Add((old[i], old[i + 1]));
                spans.Sort();
                var merged = new List<int>();
                foreach (var (a, b) in spans)
                {
                    if (merged.Count > 0 && a <= merged[^1]) merged[^1] = Math.Max(merged[^1], b);
                    else { merged.Add(a); merged.Add(b); }
                }
                Runs[at] = merged.ToArray();
            }

            public void Finish()
            {
                At = Enumerable.Range(0, Runs.Length).Where(i => Runs[i] != null).ToArray();
                _low = new bool[Runs.Length];
                _high = new bool[Runs.Length];
                foreach (var at in At)
                {
                    var runs = Runs[at]!;
                    int total = 0;
                    for (int i = 0; i < runs.Length; i += 2) total += runs[i + 1] - runs[i];
                    for (int d = 1; d <= Same; d++)
                    {
                        if (at - d >= 0 && Overlap(Runs[at - d], runs) >= total * 0.9) _low[at] = true;
                        if (at + d < Runs.Length && Overlap(Runs[at + d], runs) >= total * 0.9) _high[at] = true;
                    }
                }
            }

            private static int Overlap(int[]? a, int[] b)
            {
                if (a == null) return 0;
                int sum = 0;
                for (int i = 0; i < b.Length; i += 2) sum += Covered(a, b[i], b[i + 1]);
                return sum;
            }

            /// <summary>[from, to) のうち線がある長さ</summary>
            public int Covered(int at, int from, int to) => Covered(Runs[at], from, to);

            private static int Covered(int[]? runs, int from, int to)
            {
                if (runs == null) return 0;
                int low = 0, high = runs.Length / 2;
                while (low < high)
                {
                    int mid = (low + high) >> 1;
                    if (runs[2 * mid + 1] > from) high = mid;
                    else low = mid + 1;
                }
                int sum = 0;
                for (int i = low * 2; i < runs.Length && runs[i] < to; i += 2) sum += Math.Min(to, runs[i + 1]) - Math.Max(from, runs[i]);
                return sum;
            }

            public bool Has(int at, int from, int to, double ratio) => to > from && Covered(at, from, to) >= (to - from) * ratio;

            /// <summary>from〜to が四角の辺として埋まっているか（角丸のぶん両端は見ない。角は <see cref="Gap"/> で確かめる）</summary>
            public bool Side(int at, int from, int to)
            {
                int c = Margin(to - from);
                return Has(at, from + c, to - c, Filled);
            }

            /// <summary>角の位置 corner から線が始まるまでの長さ（limit まで）。forward は右・下向き、そうでなければ左・上向き</summary>
            public int Gap(int at, int corner, bool forward, int limit)
            {
                if (Runs[at] is not { } runs) return limit;
                int low = 0, high = runs.Length / 2;
                while (low < high)
                {
                    int mid = (low + high) >> 1;
                    if (runs[2 * mid + 1] > (forward ? corner : corner - 1)) high = mid;
                    else low = mid + 1;
                }
                // low = 角の画素を含むか、それより後で最初の区間
                if (forward) return low * 2 < runs.Length ? Math.Clamp(runs[low * 2] - corner, 0, limit) : limit;
                if (low * 2 < runs.Length && runs[low * 2] < corner) return 0;
                return low > 0 ? Math.Min(corner - runs[2 * low - 1], limit) : limit;
            }
        }

        private static int Margin(int length) => Math.Min(Corner, (int)(length * 0.35));

        private readonly Lines _v, _h;
        private readonly Rectangle[] _screens;
        private readonly Blob[] _blobs;

        public int Width { get; }
        public int Height { get; }
        /// <summary>拾った線の本数（計測の確認用）</summary>
        public int LineCount => _v.At.Length + _h.At.Length;

        private RectFinder(int width, int height, Lines v, Lines h, Rectangle[] screens, Blob[] blobs)
        {
            Width = width;
            Height = height;
            _v = v;
            _h = h;
            _screens = screens;
            _blobs = blobs;
        }

        // =====================================================================
        // 辺を拾う
        // =====================================================================

        /// <param name="bgra">画素（1 画素 4 バイト、行の詰め物なし）</param>
        /// <param name="screens">画面 1 枚ずつの範囲。端は辺とみなし、画面そのものは四角に出さない。省くと画像全体</param>
        public static RectFinder From(byte[] bgra, int width, int height, IReadOnlyList<Rectangle>? screens = null)
        {
            if (width <= 0 || height <= 0 || bgra.Length < (long)width * height * 4) throw new ArgumentException("画素が足りない", nameof(bgra));
            int size = width * height;
            // dx = 左の画素との境目 / dy = 上の画素との境目
            var dx = new bool[size];
            var dy = new bool[size];
            Parallel.For(0, height, y =>
            {
                var p = MemoryMarshal.Cast<byte, uint>(bgra.AsSpan(0, size * 4));
                for (int x = 0, i = y * width; x < width; x++, i++)
                {
                    if (x > 0) dx[i] = Differs(p[i], p[i - 1]);
                    if (y > 0) dy[i] = Differs(p[i], p[i - width]);
                }
            });

            var v = new Lines(width + 1);
            var h = new Lines(height + 1);
            // 線の画素は「境目で、少なくとも片側が線の向きに同じ色」。ノイズは両側ともばらつくので拾わない
            int parts = Math.Clamp(Environment.ProcessorCount, 1, 16);
            Parallel.For(0, parts, part =>
            {
                // 行の順に読みながら、縦の線を列ごとに伸ばす
                int first = Math.Max(1, width * part / parts), last = width * (part + 1) / parts;
                var runs = new Run[Math.Max(0, last - first)];
                for (int y = 0; y < height; y++)
                    for (int x = first; x < last; x++)
                    {
                        int i = y * width + x;
                        bool on = dx[i] && (!dy[i - 1] || !dy[i] || y + 1 < height && (!dy[i + width - 1] || !dy[i + width]));
                        runs[x - first].Next(y, on);
                    }
                for (int x = first; x < last; x++) v.Runs[x] = runs[x - first].End(height);
            });
            Parallel.For(1, height, y =>
            {
                var run = new Run();
                for (int x = 0, i = y * width; x < width; x++, i++)
                {
                    bool on = dy[i] && (!dx[i - width] || !dx[i] || x + 1 < width && (!dx[i - width + 1] || !dx[i + 1]));
                    run.Next(x, on);
                }
                h.Runs[y] = run.End(width);
            });

            var bounds = new Rectangle(0, 0, width, height);
            var list = (screens ?? new[] { bounds }).Select(s => Rectangle.Intersect(s, bounds)).Where(s => s.Width > 0 && s.Height > 0).ToArray();
            foreach (var s in list)
            {
                v.Add(s.Left, s.Top, s.Bottom);
                v.Add(s.Right, s.Top, s.Bottom);
                h.Add(s.Top, s.Left, s.Right);
                h.Add(s.Bottom, s.Left, s.Right);
            }
            v.Finish();
            h.Finish();
            return new RectFinder(width, height, v, h, list, Blobs(bgra, dx, dy, width, height));
        }

        /// <summary>B・G・R のどれかが Step 以上違うか（透明度は見ない）</summary>
        private static bool Differs(uint a, uint b)
        {
            if (((a ^ b) & 0xFFFFFF) == 0) return false;
            return Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF)) >= Step
                || Math.Abs((int)(a >> 8 & 0xFF) - (int)(b >> 8 & 0xFF)) >= Step
                || Math.Abs((int)(a >> 16 & 0xFF) - (int)(b >> 16 & 0xFF)) >= Step;
        }

        /// <summary>1 本の線の上を順に読み、区間にまとめる</summary>
        private struct Run
        {
            private int _raw, _from, _to;     // _raw = 続いている切れ端の始まり + 1（0 は無し）
            private List<int>? _list;

            public void Next(int at, bool on)
            {
                if (on) { if (_raw == 0) _raw = at + 1; }
                else if (_raw != 0) Close(at);
            }

            private void Close(int end)
            {
                int start = _raw - 1;
                _raw = 0;
                if (end - start < MinPiece) return;
                if (_to > 0 && start - _to <= MaxGap) { _to = end; return; }
                Flush();
                _from = start;
                _to = end;
            }

            private void Flush()
            {
                if (_to - _from < MinRun) return;
                _list ??= new List<int>();
                _list.Add(_from);
                _list.Add(_to);
            }

            public int[]? End(int length)
            {
                if (_raw != 0) Close(length);
                Flush();
                return _list?.ToArray();
            }
        }

        // =====================================================================
        // 点を囲む四角
        // =====================================================================

        /// <summary>
        /// 点を囲む四角を小さい順に返す。後の四角は前の四角を含む（入れ子）。
        /// window は点の下の一番手前の窓の外形（あれば候補に足し、窓をまたぐ四角は捨てる）
        /// </summary>
        public IReadOnlyList<Rectangle> RectsAt(int x, int y, Rectangle? window = null)
        {
            var found = new List<Rectangle>();
            if (x >= 0 && y >= 0 && x < Width && y < Height)
            {
                Search(x, y, found);
                AddBlobs(x, y, found);
            }
            if (window is { } w)
            {
                w.Intersect(new Rectangle(0, 0, Width, Height));
                if (w.Width >= MinSize && w.Height >= MinSize && w.Contains(x, y))
                {
                    var wide = Rectangle.Inflate(w, Same, Same);
                    found.RemoveAll(r => Similar(r, w) || !wide.Contains(r) && !Rectangle.Inflate(r, Same, Same).Contains(w));
                    found.Add(w);
                }
            }

            // ほとんど同じものは外側にまとめ、小さい順に入れ子だけ残す
            var kept = new List<Rectangle>();
            foreach (var r in found.OrderByDescending(Area))
                if (!kept.Exists(k => Similar(k, r))) kept.Add(r);
            var chain = new List<Rectangle>();
            for (int i = kept.Count - 1; i >= 0; i--)
                if (chain.Count == 0 || Rectangle.Inflate(kept[i], Same, Same).Contains(chain[^1])) chain.Add(kept[i]);
            return chain;
        }

        private static long Area(Rectangle r) => (long)r.Width * r.Height;

        private static bool Similar(Rectangle a, Rectangle b) =>
            Math.Abs(a.Left - b.Left) <= Same && Math.Abs(a.Top - b.Top) <= Same
            && Math.Abs(a.Right - b.Right) <= Same && Math.Abs(a.Bottom - b.Bottom) <= Same;

        /// <summary>点の近くを通る線のうち、手前（far なら向こう）側のもの</summary>
        private static List<int> Candidates(Lines lines, int point, int along, bool far)
        {
            var list = new List<int>();
            foreach (var at in lines.At)
                if ((far ? at > point : at <= point) && !lines.HasOuter(at, far) && lines.Covered(at, along - Near, along + Near + 1) > 0)
                    list.Add(at);
            return list;
        }

        private void Search(int px, int py, List<Rectangle> found)
        {
            var screen = _screens.FirstOrDefault(s => s.Contains(px, py));
            if (screen.IsEmpty) return;
            // 四角は 1 つの画面の中だけ（画面をまたぐ窓は、窓の外形で出る）
            var left = Candidates(_v, px, py, false);
            var right = Candidates(_v, px, py, true);
            var top = Candidates(_h, py, px, false);
            var bottom = Candidates(_h, py, px, true);
            left.RemoveAll(x => x < screen.Left);
            right.RemoveAll(x => x > screen.Right);
            top.RemoveAll(y => y < screen.Top);
            bottom.RemoveAll(y => y > screen.Bottom);

            // 角（縦と横の線がそこまで届いている組）を先に調べて、辺を確かめる相手を絞る
            var topLeft = Corners(top, false, left, false);
            var topRight = Corners(top, false, right, true);
            var bottomLeft = Corners(bottom, true, left, false);
            var bottomRight = Corners(bottom, true, right, true);

            var ls = new List<(int At, bool Divider)>();
            var rs = new List<(int At, bool Divider)>();

            for (int i = 0; i < top.Count; i++)
                for (int j = 0; j < bottom.Count; j++)
                {
                    int t = top[i], b = bottom[j];
                    if (b - t < MinSize || !Meet(topLeft[i], bottomLeft[j]) || !Meet(topRight[i], bottomRight[j])) continue;
                    ls.Clear();
                    rs.Clear();
                    Sides(left, topLeft[i], bottomLeft[j], t, b, false, ls);
                    if (ls.Count == 0) continue;
                    Sides(right, topRight[i], bottomRight[j], t, b, true, rs);
                    int m = Margin(b - t);

                    foreach (var (l, lDivider) in ls)
                    {
                        // 仕切りの辺は、次の横切る線より先の辺とは組まない（マスをまとめただけになる）
                        int limit = int.MaxValue;
                        if (lDivider && (NextFull(left, l + Same, t + m, b - m) ?? NextFull(right, l + Same, t + m, b - m)) is { } next)
                            limit = next + Same;
                        foreach (var (r, rDivider) in rs)
                        {
                            if (r > limit) break;
                            if (r - l < MinSize || !_h.Side(t, l, r) || !_h.Side(b, l, r)) continue;
                            if (!Composed(l, t, r, b, lDivider, rDivider, left, right, top, bottom)) found.Add(Rectangle.FromLTRB(l, t, r, b));
                        }
                    }
                }
            found.RemoveAll(r => Similar(screen, r));
        }

        /// <summary>
        /// 横の線ごとに、角を作れる縦の線の番号（ビット）。endY / endX はその辺が下（右）側か。
        /// 角は、縦と横の線がそこまで届くか、角丸のように両方が同じくらい手前で切れる所だけ
        /// （欄の中の文字の縦線は、横の線が通り過ぎているのに手前で切れるので、仕切りにならない）
        /// </summary>
        private ulong[][] Corners(List<int> rows, bool endY, List<int> columns, bool endX)
        {
            const int limit = Corner + Same + 1;
            var bits = new ulong[rows.Count][];
            for (int i = 0; i < rows.Count; i++)
            {
                var row = bits[i] = new ulong[(columns.Count + 63) / 64];
                int y = rows[i];
                for (int k = 0; k < columns.Count; k++)
                {
                    int x = columns[k];
                    int down = _v.Gap(x, y, !endY, limit);
                    if (down == limit) continue;
                    int across = _h.Gap(y, x, !endX, limit);
                    if (across < limit && Math.Abs(down - across) <= Uneven) row[k >> 6] |= 1UL << (k & 63);
                }
            }
            return bits;
        }

        private static bool Meet(ulong[] a, ulong[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if ((a[i] & b[i]) != 0) return true;
            return false;
        }

        /// <summary>after より大きい位置で、from〜to を端から端まで通る最初の縦の線</summary>
        private int? NextFull(List<int> columns, int after, int from, int to)
        {
            foreach (var x in columns)
                if (x > after && _v.Has(x, from, to, 0.95)) return x;
            return null;
        }

        /// <summary>t と b の間で左（右）の辺になれる線を sides に足す</summary>
        private void Sides(List<int> columns, ulong[] atTopCorner, ulong[] atBottomCorner, int t, int b, bool far,
            List<(int At, bool Divider)> sides)
        {
            for (int w = 0; w < atTopCorner.Length; w++)
                for (ulong bits = atTopCorner[w] & atBottomCorner[w]; bits != 0; bits &= bits - 1)
                {
                    int x = columns[w * 64 + BitOperations.TrailingZeroCount(bits)];
                    if (!_v.Side(x, t, b)) continue;
                    sides.Add((x, Continues(_h, t, b, x, far) && !OnScreenEdge(x, true)));
                }
        }

        /// <summary>at の位置の線の先まで、交わる 2 本の線（first・second）が伸びているか</summary>
        private static bool Continues(Lines across, int first, int second, int at, bool far)
        {
            int from = far ? at + 2 : at - 10, to = far ? at + 10 : at - 2;
            return across.Has(first, from, to, 0.7) && across.Has(second, from, to, 0.7);
        }

        private bool OnScreenEdge(int at, bool vertical) =>
            _screens.Any(s => vertical ? at == s.Left || at == s.Right : at == s.Top || at == s.Bottom);

        /// <summary>
        /// いくつかの箱やマスをまとめただけの四角か。
        /// 中を端から端まで横切る線があり、(1) 同じ向きの辺が仕切り（直交する辺がその先へ伸びる）か、
        /// (2) 横切る線のそばで辺が切れている（離れた箱が並んでいる）ならまとめもの
        /// </summary>
        private bool Composed(int l, int t, int r, int b, bool lDivider, bool rDivider,
            List<int> left, List<int> right, List<int> top, List<int> bottom)
        {
            int n = Margin(b - t);
            foreach (var list in new[] { left, right })
                foreach (var x in list)
                {
                    if (x <= l + Same || x >= r - Same || !_v.Has(x, t + n, b - n, 0.95)) continue;
                    if (lDivider || rDivider || Broken(_h, t, x) || Broken(_h, b, x)) return true;
                }

            bool? divider = null;
            int m = Margin(r - l);
            foreach (var list in new[] { top, bottom })
                foreach (var y in list)
                {
                    if (y <= t + Same || y >= b - Same || !_h.Has(y, l + m, r - m, 0.95)) continue;
                    divider ??= Continues(_v, l, r, t, false) && !OnScreenEdge(t, false) || Continues(_v, l, r, b, true) && !OnScreenEdge(b, false);
                    if (divider.Value || Broken(_v, l, y) || Broken(_v, r, y)) return true;
                }
            return false;
        }

        /// <summary>線 side が、位置 at のすぐ前か後で 3px 切れているか</summary>
        private static bool Broken(Lines lines, int side, int at) =>
            lines.Covered(side, at, at + Same) == 0 || lines.Covered(side, at - Same, at) == 0;

        // =====================================================================
        // 近くの辺への吸い付き
        // =====================================================================

        /// <summary>左右の辺の位置 x を、近くの縦の辺に寄せる（無ければそのまま）。far は右の辺</summary>
        public int SnapX(int x, int y, bool far, int radius = 8) => Snap(_v, x, y, far, radius);

        /// <summary>上下の辺の位置 y を、近くの横の辺に寄せる（無ければそのまま）。far は下の辺</summary>
        public int SnapY(int x, int y, bool far, int radius = 8) => Snap(_h, y, x, far, radius);

        private static int Snap(Lines lines, int at, int along, bool far, int radius)
        {
            bool Edge(int p)
            {
                if (p < 0 || p >= lines.Runs.Length || lines.Runs[p] is not { } runs) return false;
                for (int i = 0; i < runs.Length; i += 2)
                    if (runs[i + 1] - runs[i] >= SnapRun && runs[i] <= along + radius && runs[i + 1] > along - radius) return true;
                return false;
            }

            for (int d = 0; d <= radius; d++)
            {
                // 同じ近さなら外側
                int first = far ? at + d : at - d, second = far ? at - d : at + d;
                int hit = Edge(first) ? first : Edge(second) ? second : -1;
                if (hit < 0) continue;
                // 細い枠は外側の境目を取る（枠を含める）
                int step = far ? 1 : -1;
                for (int k = Same; k > 0; k--)
                    if (Edge(hit + k * step)) return hit + k * step;
                return hit;
            }
            return at;
        }
    }
}
