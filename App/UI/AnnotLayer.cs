using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    internal enum AnnotKind { Pen, Marker, Line, Arrow, Frame, Ellipse, Box, Text, Balloon, Step, Pixelate, Blur, Image }

    internal enum LineDash { Solid, Dash, Dot }

    /// <summary>
    /// 書き込み 1 つ。位置は画像の画素。中身は書き換えない（変える時は写しを作る）。
    /// 点の意味: 線は通る所、図形は始点と終点、文字は左上、吹き出しは指す先と文字の左上、番号は中心
    /// </summary>
    internal sealed record Annot(AnnotKind Kind, Color Color, double Width, ImmutableArray<Point> Points)
    {
        public string Text { get; init; } = "";
        public double FontSize { get; init; } = 24;
        /// <summary>空なら画面のフォント</summary>
        public string Font { get; init; } = "";
        /// <summary>枠・丸の塗り、文字・吹き出しの背景。透明度が 0 なら無し</summary>
        public Color Fill { get; init; }
        public LineDash Dash { get; init; }
        public bool Shadow { get; init; }
        /// <summary>文字の縁取り</summary>
        public bool Outline { get; init; }
        /// <summary>角の丸み</summary>
        public double Radius { get; init; }
        public bool BothEnds { get; init; }
        /// <summary>モザイクの升の大きさ・ぼかしの半径</summary>
        public double Strength { get; init; } = 14;
        public int Number { get; init; } = 1;
        /// <summary>貼った画像</summary>
        public BitmapSource? Picture { get; init; }
        /// <summary>文字の入力中: 背景の形だけを描く（文字は入力欄が出す）</summary>
        public bool ShapeOnly { get; init; }

        /// <summary>下の画像そのものを変えるもの。ほかの書き込みより先に描く</summary>
        public bool IsEffect => Kind is AnnotKind.Pixelate or AnnotKind.Blur;

        private double StrokeWidth => Kind == AnnotKind.Marker ? Math.Max(12, Width * 4) : Width;

        /// <summary>始点と終点で囲む四角（枠・丸・塗り・効果・画像）</summary>
        public Rect Area => new(Points[0], Points[^1]);

        private double StepRadius => FontSize * 0.8;

        public static FontFamily Family(string font) =>
            font.Length > 0 ? new FontFamily(font) : Application.Current.TryFindResource("UiFont") as FontFamily ?? SystemFonts.MessageFontFamily;

        public Annot Moved(Vector d) => this with { Points = ImmutableArray.CreateRange(Points, p => p + d) };

        /// <summary>小さすぎて作らないもの</summary>
        public bool TooSmall => Kind switch
        {
            AnnotKind.Pen or AnnotKind.Marker => Points.Length < 2,
            AnnotKind.Line or AnnotKind.Arrow => (Points[^1] - Points[0]).Length < 4,
            AnnotKind.Text or AnnotKind.Balloon => Text.Length == 0,
            AnnotKind.Step => false,
            _ => Area.Width < 3 || Area.Height < 3,
        };

        // ---- 描く ----

        /// <summary>below は効果をかける元の画像。patches は効果をかけた切れ端の置き場（描き直しを軽くする）</summary>
        public void Draw(DrawingContext dc, double pixelsPerDip, BitmapSource? below = null, Dictionary<(Int32Rect, AnnotKind, int), BitmapSource>? patches = null)
        {
            if (IsEffect)
            {
                DrawEffect(dc, below, patches);
                return;
            }
            if (Shadow && Kind != AnnotKind.Marker)
            {
                // 2 枚重ねて、端の柔らかい影にする
                double d = Math.Clamp(Kind is AnnotKind.Text or AnnotKind.Balloon or AnnotKind.Step ? FontSize / 10 : Width / 2 + 1.5, 2, 8);
                foreach (var (offset, alpha) in new[] { (d * 1.5, (byte)0x30), (d, (byte)0x48) })
                {
                    dc.PushTransform(new TranslateTransform(offset * 0.7, offset));
                    Paint(dc, pixelsPerDip, Color.FromArgb(alpha, 0, 0, 0));
                    dc.Pop();
                }
            }
            Paint(dc, pixelsPerDip, null);
        }

        /// <summary>shade があれば、その色の影として描く</summary>
        private void Paint(DrawingContext dc, double pixelsPerDip, Color? shade)
        {
            var color = Kind == AnnotKind.Marker ? Ui.WithAlpha(Color, 0x66) : Color;
            var brush = Ui.Br(shade ?? color);
            // 透ける塗りの下に影を敷くと濁るので、影の塗りは不透明な時だけ
            Brush? fill = Fill.A == 0 ? null : shade is { } s ? (Fill.A == 255 ? Ui.Br(s) : null) : Ui.Br(Fill);
            switch (Kind)
            {
                case AnnotKind.Text:
                    PaintText(dc, pixelsPerDip, brush, fill, shade != null);
                    return;
                case AnnotKind.Balloon:
                    var shape = BalloonShape();
                    dc.DrawGeometry(shade != null ? brush : fill, shade != null ? null : MakePen(brush, Math.Max(2, FontSize / 10)), shape);
                    if (shade == null && !ShapeOnly) dc.DrawText(Layout(pixelsPerDip, brush), Points[1]);
                    return;
                case AnnotKind.Step:
                    PaintStep(dc, pixelsPerDip, brush, shade != null);
                    return;
                case AnnotKind.Image:
                    if (shade != null || Picture == null) dc.DrawRectangle(brush, null, Area);
                    else dc.DrawImage(Picture, Area);
                    return;
                case AnnotKind.Box:
                    dc.DrawRoundedRectangle(brush, null, Area, Radius, Radius);
                    return;
                case AnnotKind.Frame:
                    dc.DrawRoundedRectangle(fill, MakePen(brush, Width), Area, Radius, Radius);
                    return;
                case AnnotKind.Ellipse:
                    var a = Area;
                    dc.DrawEllipse(fill, MakePen(brush, Width), new Point(a.X + a.Width / 2, a.Y + a.Height / 2), a.Width / 2, a.Height / 2);
                    return;
            }
            var pen = MakePen(brush, StrokeWidth);
            if (HasHead)
            {
                var (from, to) = (Points[0], Points[^1]);
                var (end, head) = Head(from, to);
                var start = from;
                if (BothEnds)
                {
                    var (root, back) = Head(to, from);
                    start = root;
                    dc.DrawGeometry(brush, null, back);
                }
                dc.DrawLine(pen, start, end);
                dc.DrawGeometry(brush, null, head);
            }
            else dc.DrawGeometry(null, pen, Outlines());
        }

        private void PaintText(DrawingContext dc, double pixelsPerDip, Brush brush, Brush? fill, bool shadow)
        {
            var layout = Layout(pixelsPerDip, brush);
            if (fill != null) dc.DrawRoundedRectangle(fill, null, TextBack(layout), FontSize * 0.15, FontSize * 0.15);
            if (ShapeOnly) return;
            if (Outline && !shadow)
            {
                var pen = new Pen(Ui.Br(Contrast(Color)), Math.Max(2, FontSize / 6)) { LineJoin = PenLineJoin.Round };
                pen.Freeze();
                dc.DrawGeometry(null, pen, layout.BuildGeometry(Points[0]));
            }
            // 影は背景がある時は背景にだけ
            if (!shadow || fill == null) dc.DrawText(layout, Points[0]);
        }

        private void PaintStep(DrawingContext dc, double pixelsPerDip, Brush brush, bool shadow)
        {
            double r = StepRadius;
            if (shadow)
            {
                dc.DrawEllipse(brush, null, Points[0], r, r);
                return;
            }
            var ring = new Pen(Ui.Br(Contrast(Color)), Math.Max(1.5, FontSize / 12));
            ring.Freeze();
            dc.DrawEllipse(brush, ring, Points[0], r, r);
            var text = new FormattedText(Number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(Family(Font), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                Number > 99 ? FontSize * 0.7 : FontSize * 0.9, Ui.Br(Contrast(Color)), pixelsPerDip);
            // 数字の見えている形を円の中央に置く（行の高さの余白は数えない）
            var ink = text.BuildGeometry(default).Bounds;
            dc.DrawText(text, new Point(Points[0].X - ink.X - ink.Width / 2, Points[0].Y - ink.Y - ink.Height / 2));
        }

        /// <summary>明るい色には黒、暗い色には白</summary>
        public static Color Contrast(Color c) => c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 150 ? Colors.Black : Colors.White;

        private void DrawEffect(DrawingContext dc, BitmapSource? below, Dictionary<(Int32Rect, AnnotKind, int), BitmapSource>? patches)
        {
            if (below == null) return;
            var a = Area;
            int x = Math.Max(0, (int)Math.Floor(a.X)), y = Math.Max(0, (int)Math.Floor(a.Y));
            int w = Math.Min(below.PixelWidth, (int)Math.Ceiling(a.Right)) - x, h = Math.Min(below.PixelHeight, (int)Math.Ceiling(a.Bottom)) - y;
            if (w < 1 || h < 1) return;
            var key = (new Int32Rect(x, y, w, h), Kind, (int)Math.Round(Strength));
            if (patches == null || !patches.TryGetValue(key, out var patch))
            {
                var source = new FormatConvertedBitmap(new CroppedBitmap(below, key.Item1), PixelFormats.Bgra32, null, 0);
                var px = new byte[w * h * 4];
                source.CopyPixels(px, w * 4, 0);
                if (Kind == AnnotKind.Pixelate) PixelEffects.Pixelate(px, w, h, key.Item3);
                else PixelEffects.Blur(px, w, h, key.Item3);
                patch = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
                patch.Freeze();
                if (patches != null)
                {
                    // 大きさを変えている間は切れ端が増え続けるので、たまったら捨てる
                    if (patches.Count >= 24) patches.Clear();
                    patches[key] = patch;
                }
            }
            dc.DrawImage(patch, new Rect(x, y, w, h));
        }

        // ---- 大きさ・当たり ----

        public Rect Bounds()
        {
            switch (Kind)
            {
                case AnnotKind.Text:
                    var t = Layout(1, Brushes.Black);
                    return Fill.A > 0 ? TextBack(t) : new Rect(Points[0], new Size(Math.Max(1, t.WidthIncludingTrailingWhitespace), t.Height));
                case AnnotKind.Balloon:
                    return BalloonShape().Bounds;
                case AnnotKind.Step:
                    return new Rect(Points[0].X - StepRadius, Points[0].Y - StepRadius, StepRadius * 2, StepRadius * 2);
                case AnnotKind.Box or AnnotKind.Pixelate or AnnotKind.Blur or AnnotKind.Image:
                    return Area;
            }
            var r = Area;
            foreach (var p in Points) r.Union(p);
            r.Inflate(StrokeWidth / 2, StrokeWidth / 2);
            if (HasHead)
            {
                r.Union(Head(Points[0], Points[^1]).Head.Bounds);
                if (BothEnds) r.Union(Head(Points[^1], Points[0]).Head.Bounds);
            }
            return r;
        }

        /// <summary>p が当たるか。線は太さ + extra の幅で見る（文字と塗りは面）</summary>
        public bool Hit(Point p, double extra)
        {
            if (Kind is AnnotKind.Text or AnnotKind.Box or AnnotKind.Pixelate or AnnotKind.Blur or AnnotKind.Image)
            {
                var r = Bounds();
                r.Inflate(extra / 2, extra / 2);
                return r.Contains(p);
            }
            if (Kind == AnnotKind.Step) return (p - Points[0]).Length <= StepRadius + extra / 2;
            if (Kind == AnnotKind.Balloon)
            {
                var shape = BalloonShape();
                return shape.FillContains(p) || shape.StrokeContains(new Pen(Brushes.Black, extra), p);
            }
            if (HasHead)
            {
                bool In(Geometry head) => head.FillContains(p) || head.StrokeContains(new Pen(Brushes.Black, extra), p);
                if (In(Head(Points[0], Points[^1]).Head) || BothEnds && In(Head(Points[^1], Points[0]).Head)) return true;
            }
            var outline = Outlines();
            if (Fill.A > 0 && Kind is AnnotKind.Frame or AnnotKind.Ellipse && outline.FillContains(p)) return true;
            return outline.StrokeContains(new Pen(Brushes.Black, StrokeWidth + extra), p);
        }

        // ---- つまみ ----

        /// <summary>大きさを変えられる書き込みの、四角（ペンは通った所）</summary>
        private Rect Extent()
        {
            if (Kind is not (AnnotKind.Pen or AnnotKind.Marker)) return Area;
            var r = new Rect(Points[0], Points[0]);
            foreach (var p in Points) r.Union(p);
            return r;
        }

        /// <summary>つまみの位置。線は両端、吹き出しは指す先、文字と番号は無し</summary>
        public IReadOnlyList<Point> Handles()
        {
            switch (Kind)
            {
                case AnnotKind.Line or AnnotKind.Arrow: return new[] { Points[0], Points[^1] };
                case AnnotKind.Balloon: return new[] { Points[0] };
                case AnnotKind.Text or AnnotKind.Step: return Array.Empty<Point>();
            }
            var r = Extent();
            return Enumerable.Range(0, 8).Select(i =>
            {
                var (x, y) = RectEdit.Handle(r.Left, r.Top, r.Right, r.Bottom, i);
                return new Point(x, y);
            }).ToList();
        }

        /// <summary>つまみを to に動かしたもの</summary>
        public Annot Resized(int handle, Point to, bool keepRatio)
        {
            if (Kind is AnnotKind.Line or AnnotKind.Arrow) return this with { Points = Points.SetItem(handle == 0 ? 0 : Points.Length - 1, to) };
            if (Kind == AnnotKind.Balloon) return this with { Points = Points.SetItem(0, to) };
            var old = Extent();
            var (l, t, r, b) = RectEdit.Resize(old.Left, old.Top, old.Right, old.Bottom, handle, to.X, to.Y, keepRatio);
            if (Kind is not (AnnotKind.Pen or AnnotKind.Marker)) return this with { Points = ImmutableArray.Create(new Point(l, t), new Point(r, b)) };
            double kx = old.Width > 0.5 ? (r - l) / old.Width : 1, ky = old.Height > 0.5 ? (b - t) / old.Height : 1;
            return this with { Points = ImmutableArray.CreateRange(Points, p => new Point(l + (p.X - old.X) * kx, t + (p.Y - old.Y) * ky)) };
        }

        // ---- 形 ----

        private bool HasHead => Kind == AnnotKind.Arrow && Points[^1] != Points[0];

        private Pen MakePen(Brush brush, double width)
        {
            var join = Kind == AnnotKind.Frame ? PenLineJoin.Miter : PenLineJoin.Round;
            var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = join };
            // 点の長さは線の太さの倍数
            if (Kind is AnnotKind.Line or AnnotKind.Arrow or AnnotKind.Frame or AnnotKind.Ellipse or AnnotKind.Pen && Dash != LineDash.Solid)
            {
                pen.DashStyle = new DashStyle(Dash == LineDash.Dash ? new[] { 3.0, 2.0 } : new[] { 0.0, 2.0 }, 0);
                pen.DashCap = Dash == LineDash.Dash ? PenLineCap.Flat : PenLineCap.Round;
            }
            pen.Freeze();
            return pen;
        }

        private Geometry Outlines()
        {
            if (Kind == AnnotKind.Frame) return new RectangleGeometry(Area, Radius, Radius);
            if (Kind == AnnotKind.Ellipse)
            {
                var a = Area;
                return new EllipseGeometry(new Point(a.X + a.Width / 2, a.Y + a.Height / 2), a.Width / 2, a.Height / 2);
            }
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(Points[0], false, false);
                if (Points.Length > 1) c.PolyLineTo(Points.Skip(1).ToList(), true, true);
            }
            g.Freeze();
            return g;
        }

        /// <summary>矢印の先。End は線を止める位置（先がとがって見えるように三角の根元まで）</summary>
        private (Point End, Geometry Head) Head(Point from, Point tip)
        {
            var v = tip - from;
            double size = Math.Min(Math.Max(12, Width * 4), BothEnds ? v.Length / 2 : v.Length);
            v.Normalize();
            var root = tip - v * size;
            var side = new Vector(-v.Y, v.X) * (size * 0.5);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(tip, true, true);
                c.LineTo(root + side, true, false);
                c.LineTo(root - side, true, false);
            }
            g.Freeze();
            return (root, g);
        }

        /// <summary>文字の背景の四角</summary>
        private Rect TextBack(FormattedText t)
        {
            var r = new Rect(Points[0], new Size(Math.Max(1, t.WidthIncludingTrailingWhitespace), t.Height));
            r.Inflate(FontSize * 0.25, FontSize * 0.08);
            return r;
        }

        /// <summary>吹き出し: 文字を囲む角丸の四角と、指す先へ伸びる三角を合わせた形</summary>
        private Geometry BalloonShape()
        {
            var t = Layout(1, Brushes.Black);
            var body = new Rect(Points[1], new Size(Math.Max(FontSize * 2, t.WidthIncludingTrailingWhitespace), t.Height));
            body.Inflate(FontSize * 0.55, FontSize * 0.35);
            var box = new RectangleGeometry(body, FontSize * 0.45, FontSize * 0.45);
            var center = new Point(body.X + body.Width / 2, body.Y + body.Height / 2);
            var v = Points[0] - center;
            if (body.Contains(Points[0]) || v.Length < 1) return box;
            v.Normalize();
            var side = new Vector(-v.Y, v.X) * Math.Min(FontSize * 0.45, Math.Min(body.Width, body.Height) / 3);
            var tail = new StreamGeometry();
            using (var c = tail.Open())
            {
                c.BeginFigure(Points[0], true, true);
                c.LineTo(center + side, true, false);
                c.LineTo(center - side, true, false);
            }
            return new CombinedGeometry(GeometryCombineMode.Union, box, tail);
        }

        private FormattedText Layout(double pixelsPerDip, Brush brush)
        {
            // 言語で漢字の字の形が変わる
            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo(Loc.Code); }
            catch (CultureNotFoundException) { culture = CultureInfo.CurrentUICulture; }
            return new FormattedText(Text, culture, FlowDirection.LeftToRight,
                new Typeface(Family(Font), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), FontSize, brush, pixelsPerDip);
        }
    }

    /// <summary>画像と書き込みを描く（1 単位 = 画像の 1 画素）。選択の枠・つまみ・切り抜きの範囲は画面にだけ出る</summary>
    internal sealed class AnnotLayer : FrameworkElement
    {
        /// <summary>つまみの一辺（画面上の大きさ）</summary>
        public const double HandleSize = 8;

        private BitmapSource? _image;
        private IReadOnlyList<Annot> _items = ImmutableList<Annot>.Empty;
        private Annot? _draft;
        private int _selected = -1, _hidden = -1;
        private Rect _crop = Rect.Empty;
        private double _viewScale = 1;
        private bool _handles;
        private readonly Dictionary<(Int32Rect, AnnotKind, int), BitmapSource> _patches = new();

        /// <summary>描いている途中のもの</summary>
        public Annot? Draft { get => _draft; set { _draft = value; InvalidateVisual(); } }
        public int Selected { set { _selected = value; InvalidateVisual(); } }
        /// <summary>選んだものの、大きさを変えるつまみを出す</summary>
        public bool ShowHandles { set { _handles = value; InvalidateVisual(); } }
        /// <summary>入力欄で直している文字（下の絵は描かない）</summary>
        public int Hidden { set { _hidden = value; InvalidateVisual(); } }
        public Rect Crop { get => _crop; set { _crop = value; InvalidateVisual(); } }
        /// <summary>表示の倍率（枠の線を画面上で同じ太さにする）</summary>
        public double ViewScale { set { _viewScale = value; InvalidateVisual(); } }

        public void Set(BitmapSource image, IReadOnlyList<Annot> items)
        {
            if (!ReferenceEquals(_image, image))
            {
                InvalidateMeasure();
                _patches.Clear();
            }
            _image = image;
            _items = items;
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize) =>
            _image == null ? default : new Size(_image.PixelWidth, _image.PixelHeight);

        protected override void OnRender(DrawingContext dc)
        {
            if (_image == null) return;
            var all = new Rect(0, 0, _image.PixelWidth, _image.PixelHeight);
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            dc.DrawImage(_image, all);
            // 効果は下の画像にかけるので先に描き、線や文字はその上に重ねる
            foreach (bool effects in new[] { true, false })
            {
                for (int i = 0; i < _items.Count; i++)
                    if (i != _hidden && _items[i].IsEffect == effects) _items[i].Draw(dc, ppd, _image, _patches);
                if (_draft is { } draft && draft.IsEffect == effects) draft.Draw(dc, ppd, _image, _patches);
            }

            double line = 1.5 / _viewScale;
            var accent = new Pen(Ui.B("Accent"), line) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
            if (_selected >= 0 && _selected < _items.Count && _selected != _hidden)
            {
                var item = _items[_selected];
                if (item.Kind is not (AnnotKind.Line or AnnotKind.Arrow) || !_handles)
                {
                    var r = item.Bounds();
                    r.Inflate(3 / _viewScale, 3 / _viewScale);
                    dc.DrawRectangle(null, new Pen(Brushes.White, line), r);
                    dc.DrawRectangle(null, accent, r);
                }
                if (_handles)
                {
                    double s = HandleSize / _viewScale;
                    var edge = new Pen(Ui.B("Accent"), line);
                    foreach (var p in item.Handles()) dc.DrawRectangle(Brushes.White, edge, new Rect(p.X - s / 2, p.Y - s / 2, s, s));
                }
            }
            if (!_crop.IsEmpty)
            {
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(_crop));
                dc.DrawGeometry(Ui.Br(Color.FromArgb(0x99, 0, 0, 0)), null, outside);
                dc.DrawRectangle(null, new Pen(Ui.B("Accent"), line), _crop);
            }
        }

        /// <summary>書き出す画像（画像の画素の大きさぴったり）</summary>
        public static BitmapSource Compose(BitmapSource image, IReadOnlyList<Annot> items)
        {
            if (items.Count == 0) return image;
            var visual = new DrawingVisual();
            // 元の画像の画素はそのまま出す。貼った画像がある時は、伸び縮みがなめらかな方にする
            RenderOptions.SetBitmapScalingMode(visual, items.Any(a => a.Kind == AnnotKind.Image) ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
                foreach (var a in items.Where(a => a.IsEffect)) a.Draw(dc, 1, image);
                foreach (var a in items.Where(a => !a.IsEffect)) a.Draw(dc, 1, image);
            }
            var result = ImageIo.Render(visual, image.PixelWidth, image.PixelHeight);
            if (image.Format != PixelFormats.Bgr32 && image.Format != PixelFormats.Bgr24) return result;
            // 元が透けていない画像は、透けていない形のまま渡す
            var opaque = new FormatConvertedBitmap(result, PixelFormats.Bgr32, null, 0);
            opaque.Freeze();
            return opaque;
        }
    }
}
