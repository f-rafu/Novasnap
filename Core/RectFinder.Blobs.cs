using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Novasnap
{
    /// <summary>
    /// まっすぐな辺が無い形（筆で塗ったボタン・丸ボタン・がたついた枠・画像やアイコン）を、色の塊として見つける。
    /// (1) 同じ色が続く面と、その面に開いた穴、(2) 広い面（地）に囲まれた中身 で塊を作り、外形を四角の候補にする
    /// </summary>
    public sealed partial class RectFinder
    {
        /// <summary>これより小さい塊は出さない（文字の 1 つ 1 つを拾わないように、辺の四角より大きめ）</summary>
        public const int MinBlob = 24;
        private const int FlatArea = 1500;       // 同じ色がこの画素数以上続く面は地
        private const double Solid = 0.4;        // 外形をこの割合以上埋める塊はボタンなどの形
        private const double Edged = 0.7;        // 埋まっていなくても、四辺がこの割合以上あれば枠の形
        private const double Square = 0.9;       // 四辺がこの割合以上あれば四角い塊
        private const double Cracked = 0.3;      // 3 辺がそろっていれば、残りの 1 辺は欠けていてもこの割合で枠の形
        private const double Plain = 0.75;       // 四角くない塊は、すぐ外のこの割合が 1 色（地の上の形）の時だけ出す
        private const int Around = 3;            // すぐ外として見る距離
        private const int Alike = 16;            // 1 色とみなす色の差
        private const int Content = 4;           // 四角くない塊は、面積がこの倍以下の四角の中なら中身とみなして出さない

        private readonly record struct Blob(Rectangle Rect, bool Square);

        /// <summary>横に続く画素の並び</summary>
        private struct Span
        {
            public int Y, From, To;
            public int Label;          // union-find の親（自分の番号なら根）
        }

        /// <param name="dx">左の画素との境目</param>
        /// <param name="dy">上の画素との境目</param>
        private static Blob[] Blobs(byte[] bgra, bool[] dx, bool[] dy, int width, int height)
        {
            var blobs = new List<Blob>();
            var ground = new bool[width * height];

            // (1) 色の境目で区切られる面
            var spans = new List<Span>();
            int above = 0, start = 0;          // 1 つ上の行の並びの範囲 [above, start)
            for (int y = 0; y < height; y++)
            {
                int row = spans.Count, offset = y * width;
                for (int x = 0; x < width;)
                {
                    int from = x++;
                    while (x < width && !dx[offset + x]) x++;
                    spans.Add(new Span { Y = y, From = from, To = x, Label = spans.Count });
                }
                for (int i = above, j = row; i < start && j < spans.Count;)
                {
                    Span a = spans[i], b = spans[j];
                    for (int x = Math.Max(a.From, b.From), end = Math.Min(a.To, b.To); x < end; x++)
                        if (!dy[offset + x]) { Union(spans, i, j); break; }
                    if (a.To <= b.To) i++; else j++;
                }
                above = row;
                start = spans.Count;
            }
            Collect(spans, width, blobs, ground);

            // (2) 地に囲まれた中身（隣り合っていれば色が違ってもひとまとまり）
            spans.Clear();
            above = start = 0;
            for (int y = 0; y < height; y++)
            {
                int row = spans.Count, offset = y * width;
                for (int x = 0; x < width;)
                {
                    if (ground[offset + x]) { x++; continue; }
                    int from = x++;
                    while (x < width && !ground[offset + x]) x++;
                    spans.Add(new Span { Y = y, From = from, To = x, Label = spans.Count });
                }
                Join(spans, above, start, row);
                above = row;
                start = spans.Count;
            }
            Collect(spans, width, blobs, null);
            // 写真の中の色の切れ端は出さない
            blobs.RemoveAll(b => !b.Square && !OnPlain(MemoryMarshal.Cast<byte, uint>(bgra.AsSpan(0, width * height * 4)), width, height, b.Rect));
            return blobs.ToArray();
        }

        /// <summary>外形のすぐ外が、ほぼ 1 色か</summary>
        private static bool OnPlain(ReadOnlySpan<uint> pixels, int width, int height, Rectangle r)
        {
            var o = Rectangle.Inflate(r, Around, Around);
            var ring = new List<uint>((o.Width + o.Height) * 2);
            for (int x = Math.Max(0, o.Left); x < Math.Min(width, o.Right); x++)
            {
                if (o.Top >= 0) ring.Add(pixels[o.Top * width + x]);
                if (o.Bottom <= height) ring.Add(pixels[(o.Bottom - 1) * width + x]);
            }
            for (int y = Math.Max(0, o.Top); y < Math.Min(height, o.Bottom); y++)
            {
                if (o.Left >= 0) ring.Add(pixels[y * width + o.Left]);
                if (o.Right <= width) ring.Add(pixels[y * width + o.Right - 1]);
            }
            if (ring.Count == 0) return false;

            // B・G・R それぞれの中央値の色に近い画素を数える
            Span<int> mid = stackalloc int[3];
            var values = new byte[ring.Count];
            for (int c = 0; c < 3; c++)
            {
                for (int i = 0; i < values.Length; i++) values[i] = (byte)(ring[i] >> 8 * c);
                Array.Sort(values);
                mid[c] = values[values.Length / 2];
            }
            int near = 0;
            foreach (var p in ring)
                if (Math.Abs((int)(p & 0xFF) - mid[0]) < Alike && Math.Abs((int)(p >> 8 & 0xFF) - mid[1]) < Alike
                    && Math.Abs((int)(p >> 16 & 0xFF) - mid[2]) < Alike) near++;
            return near >= ring.Count * Plain;
        }

        private static int Root(List<Span> spans, int i)
        {
            while (spans[i].Label != i)
            {
                var s = spans[i];
                s.Label = spans[s.Label].Label;
                spans[i] = s;
                i = s.Label;
            }
            return i;
        }

        private static void Union(List<Span> spans, int i, int j)
        {
            int a = Root(spans, i), b = Root(spans, j);
            if (a == b) return;
            var s = spans[Math.Max(a, b)];
            s.Label = Math.Min(a, b);
            spans[Math.Max(a, b)] = s;
        }

        private sealed class Shape
        {
            public int Left = int.MaxValue, Top = int.MaxValue, Right, Bottom, Count;
            // 列ごとの一番上と下、行ごとの一番左と右
            public int[]? Highest, Lowest, Leftmost, Rightmost;
        }

        /// <summary>
        /// 並びをまとめた塊の外形を blobs に足す。ground があれば、広い面の画素に印を付けて面の穴も足す。
        /// inside を指定した時は、その範囲の縁に触れる塊（外につながっていて穴でない）を捨てる
        /// </summary>
        private static void Collect(List<Span> spans, int width, List<Blob> blobs, bool[]? ground, Rectangle? inside = null)
        {
            var shapes = new Dictionary<int, Shape>();
            var roots = new int[spans.Count];
            var counts = new int[spans.Count];
            for (int i = 0; i < spans.Count; i++)
            {
                roots[i] = Root(spans, i);
                counts[roots[i]] += spans[i].To - spans[i].From;
            }
            // 小さすぎる塊は形を調べない
            for (int i = 0; i < spans.Count; i++)
            {
                int root = roots[i];
                if (counts[root] < MinBlob * 2) continue;
                var s = spans[i];
                if (ground != null && counts[root] >= FlatArea) Array.Fill(ground, true, s.Y * width + s.From, s.To - s.From);
                if (!shapes.TryGetValue(root, out var shape)) shapes[root] = shape = new Shape { Count = counts[root] };
                shape.Left = Math.Min(shape.Left, s.From);
                shape.Right = Math.Max(shape.Right, s.To);
                shape.Top = Math.Min(shape.Top, s.Y);
                shape.Bottom = Math.Max(shape.Bottom, s.Y + 1);
            }

            foreach (var shape in shapes.Values)
            {
                int w = shape.Right - shape.Left, h = shape.Bottom - shape.Top;
                if (w < MinBlob || h < MinBlob) continue;
                if (inside is { } o && (shape.Left <= o.Left || shape.Top <= o.Top || shape.Right >= o.Right || shape.Bottom >= o.Bottom)) continue;
                shape.Highest = new int[w];
                shape.Lowest = new int[w];
                shape.Leftmost = new int[h];
                shape.Rightmost = new int[h];
                Array.Fill(shape.Highest, int.MaxValue);
                Array.Fill(shape.Leftmost, int.MaxValue);
            }
            // 穴を調べる面の並び
            var faces = new Dictionary<int, List<Span>>();
            for (int i = 0; i < spans.Count; i++)
            {
                if (!shapes.TryGetValue(roots[i], out var shape) || shape.Highest == null) continue;
                var s = spans[i];
                for (int x = s.From - shape.Left, end = s.To - shape.Left; x < end; x++)
                {
                    shape.Highest[x] = Math.Min(shape.Highest[x], s.Y);
                    shape.Lowest![x] = Math.Max(shape.Lowest[x], s.Y + 1);
                }
                int y = s.Y - shape.Top;
                shape.Leftmost![y] = Math.Min(shape.Leftmost[y], s.From);
                shape.Rightmost![y] = Math.Max(shape.Rightmost[y], s.To);
                if (ground == null || shape.Count < FlatArea) continue;
                if (!faces.TryGetValue(roots[i], out var face)) faces[roots[i]] = face = new List<Span>();
                face.Add(s);
            }

            Span<double> sides = stackalloc double[4];
            foreach (var shape in shapes.Values)
            {
                if (shape.Highest == null) continue;
                var r = Rectangle.FromLTRB(shape.Left, shape.Top, shape.Right, shape.Bottom);
                // 外形の辺からこの深さまでに画素があれば、その列（行）は辺がある
                int tall = Math.Max(3, r.Height / 16), wide = Math.Max(3, r.Width / 16);
                sides[0] = Ratio(shape.Highest, r.Top, tall);
                sides[1] = Ratio(shape.Lowest!, r.Bottom, tall);
                sides[2] = Ratio(shape.Leftmost!, r.Left, wide);
                sides[3] = Ratio(shape.Rightmost!, r.Right, wide);
                sides.Sort();
                bool framed = sides[0] >= Edged || sides[0] >= Cracked && sides[1] >= Square;
                if (framed || shape.Count >= (double)r.Width * r.Height * Solid) blobs.Add(new Blob(r, sides[0] >= Square));
            }

            foreach (var (root, face) in faces)
            {
                var shape = shapes[root];
                Holes(face, Rectangle.FromLTRB(shape.Left, shape.Top, shape.Right, shape.Bottom), width, blobs);
            }
        }

        /// <summary>面に開いた穴（黒い縁に囲まれた絵など）の外形を blobs に足す</summary>
        private static void Holes(List<Span> face, Rectangle r, int width, List<Blob> blobs)
        {
            var gaps = new List<Span>();
            int above = 0, start = 0, next = 0;
            for (int y = r.Top; y < r.Bottom; y++)
            {
                int row = gaps.Count, x = r.Left;
                for (; next < face.Count && face[next].Y == y; next++)
                {
                    if (face[next].From > x) gaps.Add(new Span { Y = y, From = x, To = face[next].From, Label = gaps.Count });
                    x = face[next].To;
                }
                if (x < r.Right) gaps.Add(new Span { Y = y, From = x, To = r.Right, Label = gaps.Count });
                Join(gaps, above, start, row);
                above = row;
                start = gaps.Count;
            }
            Collect(gaps, width, blobs, null, r);
        }

        /// <summary>斜めも含めて、隣り合う 2 行の並びをつなぐ</summary>
        private static void Join(List<Span> spans, int above, int start, int row)
        {
            for (int i = above, j = row; i < start && j < spans.Count;)
            {
                Span a = spans[i], b = spans[j];
                if (a.From <= b.To && b.From <= a.To) Union(spans, i, j);
                if (a.To <= b.To) i++; else j++;
            }
        }

        private static double Ratio(int[] profile, int edge, int depth)
        {
            int near = 0;
            foreach (var p in profile)
                if (p != int.MaxValue && Math.Abs(p - edge) <= depth) near++;
            return (double)near / profile.Length;
        }

        /// <summary>点を囲む塊を found（辺で見つけた四角）に足す</summary>
        private void AddBlobs(int px, int py, List<Rectangle> found)
        {
            var screen = Array.Find(_screens, s => s.Contains(px, py));
            var here = new List<Blob>();
            foreach (var b in _blobs)
                if (b.Rect.Contains(px, py) && screen.Contains(b.Rect) && !Similar(screen, b.Rect)) here.Add(b);

            var boxes = new List<Rectangle>(found);
            foreach (var b in here) boxes.Add(b.Rect);
            foreach (var b in here)
                if (b.Square || !boxes.Exists(o => !Similar(o, b.Rect) && Area(o) > Area(b.Rect) && Area(o) <= Area(b.Rect) * Content
                        && Rectangle.Inflate(o, Same, Same).Contains(b.Rect)))
                    found.Add(b.Rect);
        }
    }
}
