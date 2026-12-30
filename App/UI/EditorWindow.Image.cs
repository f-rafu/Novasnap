using System;
using System.Collections.Immutable;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    // 画像全体の操作（貼り付け・回転・反転・大きさ・余白）と、帯から開くメニュー（画像・コマンド）
    public sealed partial class EditorWindow
    {
        private static void ShowMenu(FrameworkElement button, ContextMenu menu)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private ContextMenu ImageMenu()
        {
            var menu = new ContextMenu();
            Add(menu, "editor.insertFile", null, InsertFile);
            Add(menu, "editor.paste", "Ctrl+V", PasteImage);
            menu.Items.Add(new Separator());
            Add(menu, "editor.rotateRight", null, () => Rotate(clockwise: true));
            Add(menu, "editor.rotateLeft", null, () => Rotate(clockwise: false));
            Add(menu, "editor.flipH", null, () => Flip(horizontal: true));
            Add(menu, "editor.flipV", null, () => Flip(horizontal: false));
            Add(menu, "editor.rotateAngle", null, AskAngle);
            menu.Items.Add(new Separator());
            var resize = new MenuItem { Header = Loc.T("editor.resize") };
            foreach (var percent in new[] { 25, 50, 75, 150, 200 })
            {
                double k = percent / 100.0;
                var m = new MenuItem { Header = $"{percent}%（{Sized(_state.Image.PixelWidth, k)} × {Sized(_state.Image.PixelHeight, k)}）" };
                m.IsEnabled = Sized(_state.Image.PixelWidth, k) <= 16000 && Sized(_state.Image.PixelHeight, k) <= 16000;
                m.Click += (_, _) => Resize(Sized(_state.Image.PixelWidth, k), Sized(_state.Image.PixelHeight, k), "smooth");
                resize.Items.Add(m);
            }
            resize.Items.Add(new Separator());
            Add(resize, "editor.resizeCustom", null, AskResize);
            menu.Items.Add(resize);
            var pad = new MenuItem { Header = Loc.T("editor.pad") };
            foreach (var size in new[] { 16, 32, 64 })
            {
                var m = new MenuItem { Header = size + " px" };
                m.Click += (_, _) => Pad(size);
                pad.Items.Add(m);
            }
            menu.Items.Add(pad);
            return menu;
        }

        private static int Sized(int length, double k) => Math.Max(1, (int)Math.Round(length * k));

        // ---- 画像を貼る ----

        private void PasteImage()
        {
            if (ImageIo.FromClipboard() is { } image) Insert(image);
            else Say(Loc.T("editor.noClipImage"), true);
        }

        private void InsertFile()
        {
            var dialog = new OpenFileDialog { Title = Loc.T("dialog.openImage"), Filter = Loc.T("dialog.images") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", AddToRecent = false };
            bool? picked = dialog.ShowDialog(this);
            Activate();
            _host.Focus();
            if (picked != true) return;
            try { Insert(ImageIo.Load(dialog.FileName)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or COMException)
            {
                Say(Loc.T("editor.openFailed", e.Message), true);
            }
        }

        /// <summary>見えている所の中央に貼って選ぶ。大きい画像は縮めて入れる</summary>
        private void Insert(BitmapSource picture)
        {
            CommitText();
            AbortDrag();
            if (!picture.IsFrozen)
            {
                picture = picture.Clone();
                picture.Freeze();
            }
            double w = _state.Image.PixelWidth, h = _state.Image.PixelHeight;
            double k = Math.Min(1, Math.Min(w * 0.8 / picture.PixelWidth, h * 0.8 / picture.PixelHeight));
            var size = new Size(Sized(picture.PixelWidth, k), Sized(picture.PixelHeight, k));
            var view = _scroll.TranslatePoint(new Point(_scroll.ViewportWidth / 2, _scroll.ViewportHeight / 2), _layer);
            var at = new Point(Math.Round(Math.Clamp(view.X - size.Width / 2, 0, Math.Max(0, w - size.Width))),
                Math.Round(Math.Clamp(view.Y - size.Height / 2, 0, Math.Max(0, h - size.Height))));
            var item = new Annot(AnnotKind.Image, default, 0, ImmutableArray.Create(at, at + new Vector(size.Width, size.Height))) { Picture = picture };
            Push(_state.Items.Add(item));
            SetTool(Tool.Select);
            Select(_state.Items.Count - 1);
        }

        // ---- 回す・返す・大きさ・余白 ----

        private void Rotate(bool clockwise)
        {
            double w = _state.Image.PixelWidth, h = _state.Image.PixelHeight;
            var turn = new RotateTransform(clockwise ? 90 : -90);
            Transform(turn, p => clockwise ? new Point(h - p.Y, p.X) : new Point(p.Y, w - p.X));
        }

        private void Flip(bool horizontal)
        {
            double w = _state.Image.PixelWidth, h = _state.Image.PixelHeight;
            var flip = new ScaleTransform(horizontal ? -1 : 1, horizontal ? 1 : -1);
            Transform(flip, p => horizontal ? new Point(w - p.X, p.Y) : new Point(p.X, h - p.Y));
        }

        /// <summary>角度を指定して回す。90° 刻みは書き込みのまま、それ以外は画像と一体にしてから回す</summary>
        private void AskAngle()
        {
            CommitText();
            AbortDrag();
            var flat = AnnotLayer.Compose(_state.Image, _state.Items);
            var angle = AngleDialog.Ask(this, flat, bake: _state.Items.Count > 0);
            Activate();
            _host.Focus();
            if (angle is not { } a) return;
            if (a == 90) Rotate(clockwise: true);
            else if (a == -90) Rotate(clockwise: false);
            else if (a == 180)
            {
                double w = _state.Image.PixelWidth, h = _state.Image.PixelHeight;
                Transform(new RotateTransform(180), p => new Point(w - p.X, h - p.Y));
            }
            else Apply(new State(ImageIo.Turn(flat, new ImageTurn(a, false)), ImmutableList<Annot>.Empty));
        }

        private static BitmapSource Turned(BitmapSource image, Transform how)
        {
            var result = new TransformedBitmap(image, how);
            result.Freeze();
            return result;
        }

        /// <summary>画像と書き込みを一緒に回す・返す。文字・番号は読める向きのまま、場所だけ移す</summary>
        private void Transform(Transform how, Func<Point, Point> map)
        {
            CommitText();
            AbortDrag();
            var items = _state.Items.Select(a =>
            {
                switch (a.Kind)
                {
                    case AnnotKind.Text:
                        var box = a.Bounds();
                        var center = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
                        return a.Moved(map(center) - center);
                    case AnnotKind.Balloon:
                        var body = a.Points[1];
                        var bounds = (a with { Points = ImmutableArray.Create(body, body) }).Bounds();
                        var middle = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                        return a with { Points = ImmutableArray.Create(map(a.Points[0]), body + (map(middle) - middle)) };
                    case AnnotKind.Step:
                        return a with { Points = ImmutableArray.Create(map(a.Points[0])) };
                    case AnnotKind.Pen or AnnotKind.Marker or AnnotKind.Line or AnnotKind.Arrow:
                        return a with { Points = ImmutableArray.CreateRange(a.Points, map) };
                    default:
                        var (p, q) = (map(a.Points[0]), map(a.Points[^1]));
                        var turned = a with { Points = ImmutableArray.Create(new Point(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y)), new Point(Math.Max(p.X, q.X), Math.Max(p.Y, q.Y))) };
                        return a.Picture == null ? turned : turned with { Picture = Turned(a.Picture, how) };
                }
            }).ToImmutableList();
            Apply(new State(Turned(_state.Image, how), items));
        }

        /// <summary>数値と形式を指定して大きさを変える</summary>
        private void AskResize()
        {
            CommitText();
            AbortDrag();
            var request = ResizeDialog.Ask(this, _state.Image.PixelWidth, _state.Image.PixelHeight);
            Activate();
            _host.Focus();
            if (request is { } r) Resize(r.Width, r.Height, r.Mode, r.Gap, r.GapColor);
        }

        /// <param name="mode">smooth（なめらか）/ pixel（画素を混ぜない）/ gap（画素の間に隙間。大きさは PixelScale.Gapped の値）</param>
        private void Resize(int w, int h, string mode, int gap = 0, string gapColor = "clear")
        {
            CommitText();
            AbortDrag();
            var image = _state.Image;
            if (w == image.PixelWidth && h == image.PixelHeight && mode != "gap") return;
            // 書き込みの場所。隙間を空ける時は、元の 1 画素が「画素 + 隙間」の幅になる
            double kx = (w + (mode == "gap" ? gap : 0)) / (double)image.PixelWidth, ky = (h + (mode == "gap" ? gap : 0)) / (double)image.PixelHeight;
            double k = Math.Sqrt(kx * ky);
            var items = _state.Items.Select(a => a with
            {
                Points = ImmutableArray.CreateRange(a.Points, p => new Point(p.X * kx, p.Y * ky)),
                Width = a.Width * k, FontSize = a.FontSize * k, Radius = a.Radius * k, Strength = Math.Max(2, a.Strength * k),
            }).ToImmutableList();
            Apply(new State(mode == "smooth" ? Smooth(image, w, h) : Pixels(image, w, h, mode == "gap" ? gap : 0, gapColor), items));
        }

        private static BitmapSource Smooth(BitmapSource image, int w, int h)
        {
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen()) dc.DrawImage(image, new Rect(0, 0, w, h));
            return Opaque(ImageIo.Render(visual, w, h), image);
        }

        /// <summary>画素を混ぜずに大きさを変える</summary>
        private static BitmapSource Pixels(BitmapSource image, int w, int h, int gap, string gapColor)
        {
            var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var from = new byte[source.PixelWidth * source.PixelHeight * 4];
            source.CopyPixels(from, source.PixelWidth * 4, 0);
            uint color = gapColor switch { "black" => 0xFF000000, "white" => 0xFFFFFFFF, _ => 0 };
            var to = PixelScale.Resize(from, source.PixelWidth, source.PixelHeight, w, h, gap, color);
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, to, w * 4);
            result.Freeze();
            // 透明な隙間を入れた画像は、透けたままにする
            return gap > 0 && color == 0 ? result : Opaque(result, image);
        }

        /// <summary>周りに白い余白を足す</summary>
        private void Pad(int size)
        {
            CommitText();
            AbortDrag();
            var image = _state.Image;
            int w = image.PixelWidth + size * 2, h = image.PixelHeight + size * 2;
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                dc.DrawImage(image, new Rect(size, size, image.PixelWidth, image.PixelHeight));
            }
            var items = _state.Items.Select(a => a.Moved(new Vector(size, size))).ToImmutableList();
            Apply(new State(Opaque(ImageIo.Render(visual, w, h), image), items));
        }

        /// <summary>元が透けていない画像は、透けていない形のままにする</summary>
        private static BitmapSource Opaque(BitmapSource result, BitmapSource from)
        {
            if (from.Format != PixelFormats.Bgr32 && from.Format != PixelFormats.Bgr24) return result;
            var opaque = new FormatConvertedBitmap(result, PixelFormats.Bgr32, null, 0);
            opaque.Freeze();
            return opaque;
        }

        private void Apply(State next)
        {
            _selected = -1;
            _layer.Crop = Rect.Empty;
            Push(next);
            if (_fit) Fit();
        }

        // ---- 自分のコマンド ----

        private ContextMenu CommandMenu()
        {
            var menu = new ContextMenu();
            foreach (var command in App.Settings.Commands)
            {
                var m = new MenuItem { Header = CommandRunner.NameOf(command) };
                var c = command;
                m.Click += (_, _) => RunCommand(c);
                menu.Items.Add(m);
            }
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = Loc.T("editor.noCommands"), IsEnabled = false });
            return menu;
        }

        /// <summary>今の画像（書き込みも含む）を渡す。保存してあって変えていなければ、そのファイルを渡す</summary>
        private async void RunCommand(UserCommand command)
        {
            CommitText();
            AbortDrag();
            var image = AnnotLayer.Compose(_state.Image, _state.Items);
            try
            {
                var file = !Dirty && _path != null && File.Exists(_path) ? _path : CommandRunner.TempFile(image, _name);
                var folder = Path.GetDirectoryName(file) ?? "";
                await CommandRunner.RunAsync(command, new CommandValues(file, folder, Path.GetFileNameWithoutExtension(file), App.Settings.MainFolder, image.PixelWidth, image.PixelHeight));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
            {
                App.Log(e);
                Say(Loc.T("command.failed", CommandRunner.NameOf(command), e.Message), true);
            }
        }

        /// <summary>次に置く番号（今ある一番大きい番号の次）</summary>
        private int NextNumber() => _state.Items.Where(a => a.Kind == AnnotKind.Step).Select(a => a.Number).DefaultIfEmpty(0).Max() + 1;
    }
}
