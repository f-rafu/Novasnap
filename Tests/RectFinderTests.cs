using System.Drawing;
using Xunit;

namespace Novasnap.Tests;

public sealed class RectFinderTests
{
    /// <summary>見本の画面（BGRA）</summary>
    private sealed class Picture
    {
        public readonly int Width, Height;
        private readonly byte[] _p;

        public Picture(int width, int height, int rgb)
        {
            Width = width;
            Height = height;
            _p = new byte[width * height * 4];
            Fill(new Rectangle(0, 0, width, height), rgb);
        }

        private void Set(int x, int y, int rgb, double alpha = 1)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return;
            int o = (y * Width + x) * 4;
            for (int c = 0; c < 3; c++)
                _p[o + c] = (byte)Math.Round(_p[o + c] + ((rgb >> (8 * c) & 0xFF) - _p[o + c]) * alpha);
            _p[o + 3] = 255;
        }

        public void Fill(Rectangle r, int rgb)
        {
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++) Set(x, y, rgb);
        }

        /// <summary>角丸の塗り（縁はなめらかにする）</summary>
        public void Round(Rectangle r, int radius, int rgb, double opacity = 1)
        {
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++)
                {
                    double cx = Math.Clamp(x + 0.5, r.Left + radius, r.Right - radius);
                    double cy = Math.Clamp(y + 0.5, r.Top + radius, r.Bottom - radius);
                    double d = Math.Sqrt(Math.Pow(x + 0.5 - cx, 2) + Math.Pow(y + 0.5 - cy, 2));
                    Set(x, y, rgb, Math.Clamp(radius + 0.5 - d, 0, 1) * opacity);
                }
        }

        /// <summary>1px の枠</summary>
        public void Frame(Rectangle r, int rgb)
        {
            Fill(new Rectangle(r.Left, r.Top, r.Width, 1), rgb);
            Fill(new Rectangle(r.Left, r.Bottom - 1, r.Width, 1), rgb);
            Fill(new Rectangle(r.Left, r.Top, 1, r.Height), rgb);
            Fill(new Rectangle(r.Right - 1, r.Top, 1, r.Height), rgb);
        }

        /// <summary>文字のような短い線（1 文字 ≒ 9×12px）を並べる</summary>
        public void Letters(Rectangle area, int rgb)
        {
            var random = new Random(7);
            for (int y = area.Top; y + 12 <= area.Bottom; y += 20)
                for (int x = area.Left; x + 9 <= area.Right; x += 11)
                {
                    if (random.Next(6) == 0) continue;   // 語の間
                    Fill(new Rectangle(x, y, 2, 12), rgb);
                    Fill(new Rectangle(x, y + random.Next(3) * 5, 8, 2), rgb);
                    if (random.Next(2) == 0) Fill(new Rectangle(x + 7, y, 2, 7), rgb);
                }
        }

        public RectFinder Finder(params Rectangle[] screens) =>
            RectFinder.From(_p, Width, Height, screens.Length > 0 ? screens : null);

        public void Random(int seed, int low, int high, bool gray)
        {
            var random = new Random(seed);
            for (int i = 0; i < _p.Length; i += 4)
            {
                byte v = (byte)random.Next(low, high);
                for (int c = 0; c < 3; c++) _p[i + c] = gray ? v : (byte)random.Next(low, high);
                _p[i + 3] = 255;
            }
        }

        public void Gradient()
        {
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    double a = (double)x / Width, b = (double)y / Height;
                    Set(x, y, (int)(40 + 200 * a) << 16 | (int)(30 + 180 * b) << 8 | (int)(90 + 100 * (a + b) / 2));
                }
        }
    }

    private static Rectangle R(int x, int y, int w, int h) => new(x, y, w, h);

    private static IReadOnlyList<Rectangle> At(RectFinder finder, int x, int y) => finder.RectsAt(x, y);

    private static void Near(Rectangle expected, Rectangle actual, int within = 1) =>
        Assert.True(Math.Abs(expected.Left - actual.Left) <= within && Math.Abs(expected.Top - actual.Top) <= within
            && Math.Abs(expected.Right - actual.Right) <= within && Math.Abs(expected.Bottom - actual.Bottom) <= within,
            $"{expected} のはずが {actual}");

    [Fact]
    public void WindowOnBackground()
    {
        var p = new Picture(800, 600, 0x2B5876);
        p.Fill(R(100, 80, 500, 400), 0xF4F4F6);
        Assert.Equal(new[] { R(100, 80, 500, 400) }, At(p.Finder(), 300, 300));
        Assert.Empty(At(p.Finder(), 50, 50));
    }

    [Fact]
    public void Nested()
    {
        var p = new Picture(800, 600, 0x203040);
        p.Fill(R(60, 40, 640, 500), 0xF0F0F0);
        p.Fill(R(120, 120, 400, 300), 0xFFFFFF);
        p.Fill(R(200, 220, 120, 40), 0x3070E0);
        var finder = p.Finder();
        Assert.Equal(new[] { R(200, 220, 120, 40), R(120, 120, 400, 300), R(60, 40, 640, 500) }, At(finder, 250, 240));
        Assert.Equal(new[] { R(120, 120, 400, 300), R(60, 40, 640, 500) }, At(finder, 150, 150));
    }

    [Fact]
    public void LowContrastDarkPanels()
    {
        var p = new Picture(800, 600, 0x1E1E1E);
        p.Fill(R(100, 60, 500, 400), 0x252526);
        p.Fill(R(160, 120, 200, 100), 0x1E1E1E);
        Assert.Equal(new[] { R(160, 120, 200, 100), R(100, 60, 500, 400) }, At(p.Finder(), 200, 150));
    }

    [Theory]
    [InlineData(8, 0xF4F4F6, 0x2B5876)]
    [InlineData(12, 0xF4F4F6, 0x2B5876)]
    [InlineData(8, 0x252526, 0x1E1E1E)]
    [InlineData(12, 0x252526, 0x1E1E1E)]
    public void RoundedCorners(int radius, int fill, int background)
    {
        var p = new Picture(800, 600, background);
        p.Round(R(100, 80, 420, 300), radius, fill);
        var finder = p.Finder();
        Near(R(100, 80, 420, 300), Assert.Single(At(finder, 300, 200)));
        // 角の近くに乗せても同じ
        Near(R(100, 80, 420, 300), Assert.Single(At(finder, 108, 88)));
    }

    [Fact]
    public void WindowWithShadow()
    {
        var p = new Picture(800, 600, 0x4E4376);
        for (int d = 14; d > 0; d--) p.Round(Rectangle.Inflate(R(150, 120, 460, 320), d, d), 8 + d, 0x000000, 0.035);
        p.Round(R(150, 120, 460, 320), 8, 0xF3F3F3);
        Near(R(150, 120, 460, 320), Assert.Single(At(p.Finder(), 380, 280)));
    }

    [Theory]
    [InlineData(60, 24, 6)]
    [InlineData(80, 24, 8)]
    [InlineData(100, 32, 8)]
    [InlineData(140, 40, 12)]
    public void SmallRoundedButton(int w, int h, int radius)
    {
        var p = new Picture(400, 300, 0xF4F4F6);
        p.Round(R(100, 100, w, h), radius, 0x3070E0);
        Near(R(100, 100, w, h), Assert.Single(At(p.Finder(), 100 + w / 2, 100 + h / 2)));
    }

    [Theory]
    [InlineData(0xFFFFFF, 0xC0C0C0)]
    [InlineData(0x1E1E1E, 0x3C3C3C)]
    public void OnePixelBorder(int background, int line)
    {
        var p = new Picture(600, 400, background);
        p.Frame(R(100, 80, 300, 200), line);
        Assert.Equal(new[] { R(100, 80, 300, 200) }, At(p.Finder(), 200, 150));
    }

    [Fact]
    public void TableCells()
    {
        // 列 100px × 4、行 30px × 5 の表（線は 1px）
        var p = new Picture(800, 600, 0xFFFFFF);
        for (int i = 0; i <= 4; i++) p.Fill(R(100 + i * 100, 100, 1, 151), 0xB0B0B0);
        for (int j = 0; j <= 5; j++) p.Fill(R(100, 100 + j * 30, 401, 1), 0xB0B0B0);
        var rects = At(p.Finder(), 250, 175);   // 左から 2 列目、上から 3 行目
        Assert.Equal(R(200, 160, 101, 31), rects[0]);
        Assert.Equal(R(100, 100, 401, 151), rects[^1]);
        // 途中は行か列。何マスかをまとめただけの四角は出さない
        Assert.All(rects.Skip(1).SkipLast(1), r => Assert.True(r == R(100, 160, 401, 31) || r == R(200, 100, 101, 151), r.ToString()));
    }

    [Fact]
    public void SeparateBoxesAreNotJoined()
    {
        var p = new Picture(600, 400, 0xF0F0F0);
        p.Fill(R(100, 100, 120, 40), 0x3070E0);
        p.Fill(R(228, 100, 120, 40), 0x3070E0);
        p.Fill(R(100, 148, 120, 40), 0x3070E0);
        var finder = p.Finder();
        Assert.Equal(new[] { R(100, 100, 120, 40) }, At(finder, 160, 120));
        Assert.Equal(new[] { R(228, 100, 120, 40) }, At(finder, 290, 120));
        Assert.Empty(At(finder, 224, 120));
    }

    [Fact]
    public void TitleBarAndSidebar()
    {
        var p = new Picture(900, 700, 0x2B5876);
        p.Fill(R(100, 100, 600, 450), 0xF4F4F6);
        p.Fill(R(100, 100, 600, 32), 0xDDDDE3);
        p.Fill(R(100, 132, 160, 418), 0xE8E8EC);
        var finder = p.Finder();
        Assert.Equal(new[] { R(100, 100, 600, 32), R(100, 100, 600, 450) }, At(finder, 400, 115));
        // 題の下の中身全体も 1 段になる
        Assert.Equal(new[] { R(100, 132, 160, 418), R(100, 132, 600, 418), R(100, 100, 600, 450) }, At(finder, 150, 300));
        Assert.Equal(new[] { R(260, 132, 440, 418), R(100, 132, 600, 418), R(100, 100, 600, 450) }, At(finder, 500, 300));
    }

    [Fact]
    public void SmoothGradientHasNothing()
    {
        var p = new Picture(800, 600, 0);
        p.Gradient();
        var finder = p.Finder();
        for (int y = 20; y < 600; y += 70)
            for (int x = 20; x < 800; x += 70) Assert.Empty(At(finder, x, y));
    }

    [Theory]
    [InlineData(0, 256, false)]
    [InlineData(0, 256, true)]
    [InlineData(100, 140, true)]
    [InlineData(100, 108, false)]
    public void NoiseHasNothing(int low, int high, bool gray)
    {
        var p = new Picture(640, 480, 0);
        p.Random(1, low, high, gray);
        var finder = p.Finder();
        for (int y = 20; y < 480; y += 60)
            for (int x = 20; x < 640; x += 60) Assert.Equal(Array.Empty<Rectangle>(), At(finder, x, y));
    }

    [Fact]
    public void TextStrokesHaveNothing()
    {
        var p = new Picture(800, 600, 0xFFFFFF);
        p.Letters(R(40, 40, 720, 520), 0x202020);
        var finder = p.Finder();
        for (int y = 45; y < 560; y += 17)
            for (int x = 45; x < 760; x += 23) Assert.Empty(At(finder, x, y));
    }

    [Fact]
    public void TextInsideBoxKeepsOnlyTheBox()
    {
        var p = new Picture(800, 600, 0x2B5876);
        p.Fill(R(100, 80, 500, 400), 0xFFFFFF);
        p.Letters(R(108, 100, 484, 360), 0x202020);
        var finder = p.Finder();
        for (int y = 100; y < 460; y += 17)
            for (int x = 120; x < 580; x += 23) Assert.Equal(new[] { R(100, 80, 500, 400) }, At(finder, x, y));
    }

    [Theory]
    [InlineData(26, 12)]
    [InlineData(32, 16)]
    public void TextStrokeDoesNotSplitAButton(int height, int stroke)
    {
        var p = new Picture(400, 300, 0x252526);
        p.Round(R(100, 100, 120, height), 4, 0x2D2D30);
        p.Fill(R(152, 100 + (height - stroke) / 2, 2, stroke), 0xF0F0F0);   // 文字の縦の画
        var finder = p.Finder();
        foreach (var x in new[] { 125, 190 }) Near(R(100, 100, 120, height), Assert.Single(At(finder, x, 100 + height / 2)));
    }

    [Fact]
    public void TooSmallIsIgnored()
    {
        var p = new Picture(300, 200, 0xFFFFFF);
        p.Fill(R(100, 100, 14, 14), 0x000000);
        Assert.Empty(At(p.Finder(), 107, 107));
    }

    [Fact]
    public void ScreensAreSidesButNotResults()
    {
        var p = new Picture(1000, 500, 0x203040);
        p.Fill(R(0, 460, 1000, 40), 0x101010);   // 2 画面にまたがるタスクバー
        p.Fill(R(0, 0, 500, 460), 0xF0F0F0);     // 左の画面の最大化した窓
        p.Fill(R(0, 0, 140, 460), 0xD0D0D0);
        var finder = p.Finder(R(0, 0, 500, 500), R(500, 0, 500, 500));
        Assert.Equal(new[] { R(140, 0, 360, 460), R(0, 0, 500, 460) }, At(finder, 300, 200));
        Assert.DoesNotContain(R(500, 0, 500, 500), At(finder, 700, 200));
    }

    [Fact]
    public void WindowOutlineIsACandidate()
    {
        var p = new Picture(800, 600, 0x808080);
        var finder = p.Finder();
        // 画像では分からない窓も、外形があれば出る
        Assert.Equal(new[] { R(100, 100, 300, 200) }, finder.RectsAt(200, 200, R(100, 100, 300, 200)));
        // 画像で見つけた四角とほぼ同じなら、窓の外形にまとめる
        p.Fill(R(101, 101, 298, 198), 0xFFFFFF);
        Assert.Equal(new[] { R(100, 100, 300, 200) }, p.Finder().RectsAt(200, 200, R(100, 100, 300, 200)));
    }

    [Fact]
    public void RectsAcrossTheWindowAreDropped()
    {
        var p = new Picture(800, 600, 0x808080);
        p.Fill(R(50, 50, 500, 300), 0xFFFFFF);
        Assert.Equal(new[] { R(200, 100, 500, 400) }, p.Finder().RectsAt(300, 200, R(200, 100, 500, 400)));
    }

    [Fact]
    public void RoundButton()
    {
        var p = new Picture(400, 300, 0x101010);
        p.Round(R(100, 100, 64, 64), 32, 0xE0E0E0);
        Near(R(100, 100, 64, 64), Assert.Single(At(p.Finder(), 132, 132)), 2);
    }

    /// <summary>筆で塗ったような、まっすぐな辺が無いボタン。中の文字の上でもボタンが出る</summary>
    [Fact]
    public void RaggedButton()
    {
        var p = new Picture(600, 400, 0x000000);
        var random = new Random(3);
        for (int x = 100; x < 340; x += 6)
        {
            int top = 100 + random.Next(12), bottom = 160 - random.Next(12);
            p.Fill(R(x, top, 6, bottom - top), 0xDCDCDC);
        }
        p.Fill(R(190, 115, 8, 30), 0x000000);   // 文字の画
        var finder = p.Finder();
        foreach (var x in new[] { 130, 193 }) Near(R(100, 100, 240, 60), Assert.Single(At(finder, x, 130)), 6);
    }

    /// <summary>ゲームの画面のような、虫食いで所々切れた白い枠</summary>
    [Fact]
    public void DamagedFrame()
    {
        var p = new Picture(500, 400, 0x000000);
        p.Frame(R(100, 80, 136, 136), 0xD8D8D8);
        p.Frame(R(101, 81, 134, 134), 0xD8D8D8);
        p.Fill(R(230, 120, 8, 60), 0x000000);                                            // 右の辺の大きな欠け
        foreach (var x in new[] { 130, 180 }) p.Fill(R(x, 80, 5, 1), 0x000000);          // 虫食い
        p.Round(R(125, 110, 80, 70), 35, 0xD8D8D8);                                      // 中のアイコン
        var finder = p.Finder();
        foreach (var (x, y) in new[] { (110, 100), (165, 145) }) Near(R(100, 80, 136, 136), At(finder, x, y)[0], 2);
    }

    /// <summary>がたついた黒い縁に囲まれた絵</summary>
    [Fact]
    public void PictureInRaggedBorder()
    {
        var p = new Picture(600, 500, 0x000000);
        var random = new Random(5);
        for (int y = 100; y < 340; y += 4)
            for (int x = 100; x < 400; x += 4)
                p.Fill(R(x, y, 4, 4), 0x404040 + random.Next(0x60) * 0x010101);
        for (int x = 100; x < 400; x += 9) p.Fill(R(x, 100, 9, random.Next(5)), 0x000000);
        for (int y = 100; y < 340; y += 9) p.Fill(R(100, y, random.Next(5), 9), 0x000000);
        Near(R(100, 100, 300, 240), At(p.Finder(), 250, 220)[^1], 5);
    }

    /// <summary>写真の中の色の切れ端（まわりが 1 色でない丸い形）は出さない</summary>
    [Fact]
    public void ShapeInsidePhotoIsIgnored()
    {
        var p = new Picture(400, 300, 0);
        p.Random(2, 0, 256, false);
        p.Round(R(150, 100, 60, 60), 30, 0xE03030);
        Assert.Empty(At(p.Finder(), 180, 130));
    }

    [Fact]
    public void SnapToNearbySides()
    {
        var p = new Picture(600, 400, 0x203040);
        p.Fill(R(100, 80, 300, 200), 0xF0F0F0);
        var finder = p.Finder();
        Assert.Equal(100, finder.SnapX(105, 150, false));
        Assert.Equal(100, finder.SnapX(94, 150, false));
        Assert.Equal(400, finder.SnapX(395, 150, true));
        Assert.Equal(80, finder.SnapY(200, 86, false));
        Assert.Equal(280, finder.SnapY(200, 274, true));
        Assert.Equal(200, finder.SnapX(200, 150, false));   // 辺が無い
        Assert.Equal(105, finder.SnapX(105, 340, false));   // 辺の先（四角より下）
    }

    [Fact]
    public void SnapIncludesThinBorder()
    {
        var p = new Picture(600, 400, 0xFFFFFF);
        p.Frame(R(100, 80, 300, 200), 0x808080);
        var finder = p.Finder();
        Assert.Equal(100, finder.SnapX(103, 150, false));
        Assert.Equal(400, finder.SnapX(397, 150, true));
    }
}
