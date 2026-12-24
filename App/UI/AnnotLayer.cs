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
    internal enum AnnotKind { Pen, Marker, Line, Arrow, Frame, Ellipse, Box, Text }

    /// <summary>書き込み 1 つ。位置は画像の画素。中身は書き換えない（変える時は写しを作る）</summary>
    internal sealed record Annot(AnnotKind Kind, Color Color, double Width, ImmutableArray<Point> Points)
    {
        public string Text { get; init; } = "";
        public double FontSize { get; init; } = 24;
        /// <summary>空なら画面のフォント</summary>
        public string Font { get; init; } = "";

        private double StrokeWidth => Kind == AnnotKind.Marker ? Math.Max(12, Width * 4) : Width;

        /// <summary>始点と終点で囲む四角（枠・丸・塗り）</summary>
        public Rect Area => new(Points[0], Points[^1]);

        public static FontFamily Family(string font) =>
            font.Length > 0 ? new FontFamily(font) : Application.Current.TryFindResource("UiFont") as FontFamily ?? SystemFonts.MessageFontFamily;

        public Annot Moved(Vector d) => this with { Points = ImmutableArray.CreateRange(Points, p => p + d) };

        /// <summary>小さすぎて作らないもの</summary>
        public bool TooSmall => Kind switch
        {
            AnnotKind.Pen or AnnotKind.Marker => Points.Length < 2,
            AnnotKind.Line or AnnotKind.Arrow => (Points[^1] - Points[0]).Length < 4,
            AnnotKind.Text => Text.Length == 0,
            _ => Area.Width < 3 || Area.Height < 3,
        };

        public void Draw(DrawingContext dc, double pixelsPerDip)
        {
            if (Kind == AnnotKind.Text) { dc.DrawText(Layout(pixelsPerDip), Points[0]); return; }
            var brush = Ui.Br(Kind == AnnotKind.Marker ? Ui.WithAlpha(Color, 0x66) : Color);
            if (Kind == AnnotKind.Box) { dc.DrawRectangle(brush, null, Area); return; }
            var pen = MakePen(brush, StrokeWidth);
            if (HasHead)
            {
                var (end, head) = Head();
                dc.DrawLine(pen, Points[0], end);
                dc.DrawGeometry(brush, null, head);
            }
            else dc.DrawGeometry(null, pen, Outline());
        }

        public Rect Bounds()
        {
            if (Kind == AnnotKind.Text)
            {
                var t = Layout(1);
                return new Rect(Points[0], new Size(Math.Max(1, t.WidthIncludingTrailingWhitespace), t.Height));
            }
            if (Kind == AnnotKind.Box) return Area;
            var r = Area;
            foreach (var p in Points) r.Union(p);
            r.Inflate(StrokeWidth / 2, StrokeWidth / 2);
            if (HasHead) r.Union(Head().Head.Bounds);
            return r;
        }

        /// <summary>p が当たるか。線は太さ + extra の幅で見る（文字と塗りは面）</summary>
        public bool Hit(Point p, double extra)
        {
            if (Kind is AnnotKind.Text or AnnotKind.Box)
            {
                var r = Bounds();
                r.Inflate(extra / 2, extra / 2);
                return r.Contains(p);
            }
            if (HasHead && Head().Head is var head && (head.FillContains(p) || head.StrokeContains(MakePen(Brushes.Black, extra), p))) return true;
            return Outline().StrokeContains(MakePen(Brushes.Black, StrokeWidth + extra), p);
        }

        private bool HasHead => Kind == AnnotKind.Arrow && Points[^1] != Points[0];

        private Pen MakePen(Brush brush, double width)
        {
            var join = Kind == AnnotKind.Frame ? PenLineJoin.Miter : PenLineJoin.Round;
            var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = join };
            pen.Freeze();
            return pen;
        }

        private Geometry Outline()
        {
            if (Kind == AnnotKind.Frame) return new RectangleGeometry(Area);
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
        private (Point End, Geometry Head) Head()
        {
            Point from = Points[0], tip = Points[^1];
            var v = tip - from;
            double size = Math.Min(Math.Max(12, Width * 4), v.Length);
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

        private FormattedText Layout(double pixelsPerDip)
        {
            // 言語で漢字の字の形が変わる
            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo(Loc.Code); }
            catch (CultureNotFoundException) { culture = CultureInfo.CurrentUICulture; }
            return new FormattedText(Text, culture, FlowDirection.LeftToRight,
                new Typeface(Family(Font), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), FontSize, Ui.Br(Color), pixelsPerDip);
        }
    }

    /// <summary>画像と書き込みを描く（1 単位 = 画像の 1 画素）。選択の枠・切り抜きの範囲は画面にだけ出る</summary>
    internal sealed class AnnotLayer : FrameworkElement
    {
        private BitmapSource? _image;
        private IReadOnlyList<Annot> _items = ImmutableList<Annot>.Empty;
        private Annot? _draft;
        private int _selected = -1, _hidden = -1;
        private Rect _crop = Rect.Empty;
        private double _viewScale = 1;

        /// <summary>描いている途中のもの</summary>
        public Annot? Draft { get => _draft; set { _draft = value; InvalidateVisual(); } }
        public int Selected { set { _selected = value; InvalidateVisual(); } }
        /// <summary>入力欄で直している文字（下の絵は描かない）</summary>
        public int Hidden { set { _hidden = value; InvalidateVisual(); } }
        public Rect Crop { get => _crop; set { _crop = value; InvalidateVisual(); } }
        /// <summary>表示の倍率（枠の線を画面上で同じ太さにする）</summary>
        public double ViewScale { set { _viewScale = value; InvalidateVisual(); } }

        public void Set(BitmapSource image, IReadOnlyList<Annot> items)
        {
            if (!ReferenceEquals(_image, image)) InvalidateMeasure();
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
            for (int i = 0; i < _items.Count; i++)
                if (i != _hidden) _items[i].Draw(dc, ppd);
            _draft?.Draw(dc, ppd);

            double line = 1.5 / _viewScale;
            if (_selected >= 0 && _selected < _items.Count && _selected != _hidden)
            {
                var r = _items[_selected].Bounds();
                r.Inflate(3 / _viewScale, 3 / _viewScale);
                dc.DrawRectangle(null, new Pen(Brushes.White, line), r);
                dc.DrawRectangle(null, new Pen(Ui.B("Accent"), line) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, r);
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
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
                foreach (var a in items) a.Draw(dc, 1);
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
