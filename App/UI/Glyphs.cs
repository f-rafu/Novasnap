using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Novasnap.UI
{
    /// <summary>
    /// 線で描くアイコン（16x16）。アイコン用のフォントに無い形があるので自前で持つ。
    /// 色は置いた場所の文字の色に合わせる
    /// </summary>
    public static class Glyphs
    {
        public const string
            Rect = "M2,3 H5 M7,3 H9 M11,3 H14 V5 M14,7 V9 M14,11 V13 H11 M9,13 H7 M5,13 H2 V11 M2,9 V7 M2,5 V3",
            Window = "M2,3 H14 V13 H2 Z M2,6 H14 M4,4.5 H5",
            Full = "M2,6 V3 H6 M10,3 H14 V6 M14,10 V13 H10 M6,13 H2 V10",
            Free = "M8,2 C13,2 15,5 13,7 C11,9 15,11 12,13 C9,15 8,11 5,12 C1,13 1,9 3,7 C5,5 3,2 8,2 Z",
            Pin = "M6,2 H10 M7,2 V7 L5,10 H11 L9,7 V2 M8,10 V14",
            Close = "M4,4 L12,12 M12,4 L4,12",
            Minimize = "M3,11 H13",
            Snap = "M3,2 H6 V9 A2,2 0 0 0 10,9 V2 H13 V9 A5,5 0 0 1 3,9 Z M3,5 H6 M10,5 H13",
            Select = "M4,2 L4,13 L7,10 L9,14 L11,13 L9,9 L13,9 Z",
            Pen = "M3,13 L4,10 L11,3 L13,5 L6,12 Z M9.5,4.5 L11.5,6.5",
            Marker = "M6,9 L11,3 L14,6 L9,11 Z M6,9 L4,11 L7,13 L9,11 M2,14 H9",
            Eraser = "M2,11 L9,3 L14,8 L9,13 H4 Z M6,7 L11,11 M8,13 H14",
            Line = "M3,13 L13,3",
            Arrow = "M3,13 L13,3 M7,3 H13 V9",
            Frame = "M2,3 H14 V13 H2 Z",
            Ellipse = "M8,3 C11.5,3 14,5.2 14,8 C14,10.8 11.5,13 8,13 C4.5,13 2,10.8 2,8 C2,5.2 4.5,3 8,3 Z",
            Box = "M2,3 H14 V13 H2 Z M2,7 L6,3 M2,11 L10,3 M4,13 L14,3 M8,13 L14,7 M12,13 L14,11",
            Text = "M3,4 V2.5 H13 V4 M8,2.5 V13.5 M6,13.5 H10",
            Crop = "M4,1 V12 H15 M1,4 H12 V15",
            Undo = "M5,3 L2,6 L5,9 M2,6 H10 A4,4 0 0 1 10,14 H7",
            Redo = "M11,3 L14,6 L11,9 M14,6 H6 A4,4 0 0 0 6,14 H9",
            Trash = "M3,4 H13 M6,4 V2 H10 V4 M4,4 L5,14 H11 L12,4 M7,7 V11 M9,7 V11",
            Copy = "M5,5 H13 V14 H5 Z M3,11 V2 H11",
            Save = "M2,2 H11 L14,5 V14 H2 Z M5,2 V6 H10 V2 M4,14 V9 H12 V14",
            Ocr = "M2,5 V2 H5 M11,2 H14 V5 M14,11 V14 H11 M5,14 H2 V11 M5,6 H11 M8,6 V11",
            Balloon = "M2,2 H14 V10 H8 L3,14 L5,10 H2 Z",
            Step = "M8,2 C11.3,2 14,4.7 14,8 C14,11.3 11.3,14 8,14 C4.7,14 2,11.3 2,8 C2,4.7 4.7,2 8,2 Z M6.5,6.5 L8.5,5 V11",
            Pixelate = "M2,2 H6 V6 H2 Z M10,2 H14 V6 H10 Z M6,6 H10 V10 H6 Z M2,10 H6 V14 H2 Z M10,10 H14 V14 H10 Z",
            Blur = "M8,2 C10,5 12.5,7.5 12.5,10 C12.5,12.5 10.5,14 8,14 C5.5,14 3.5,12.5 3.5,10 C3.5,7.5 6,5 8,2 Z M6,10 C6,11 6.8,12 8,12",
            Wipe = "M2,3 H11 V8 M2,3 V12 H7 M9.5,13.5 L13.5,9.5 M9.5,9.5 L13.5,13.5",
            Picture = "M2,3 H14 V13 H2 Z M2,11 L6,7 L9,10 L11,8.5 L14,11 M10,5.5 H11.5",
            Command = "M2,4 L6,8 L2,12 M8,12 H14",
            Dropper = "M10,3 L11.5,1.8 C12.8,0.8 15,3 14.2,4.5 L13,6 M9,4 L12,7 M10,5 L4,11 L3,13 L5,12 L11,6";

        /// <summary>線の太さ</summary>
        public const double Stroke = 1.4;

        /// <summary>アイコン 1 つ。owner があればその文字色、なければ親から受け継いだ文字色</summary>
        public static FrameworkElement Make(string data, double size = 16, Control? owner = null, double stroke = Stroke)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data), StrokeThickness = stroke, Width = 16, Height = 16,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            };
            path.SetBinding(Shape.StrokeProperty, owner != null
                ? new Binding(nameof(Control.Foreground)) { Source = owner }
                : new Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
            return new Viewbox { Child = path, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>アイコン（+ 文字）を中身にする</summary>
        public static void Put(ContentControl button, string data, string? label = null, double size = 16, double stroke = Stroke)
        {
            var icon = Make(data, size, stroke: stroke);
            if (string.IsNullOrEmpty(label)) { button.Content = icon; return; }
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(icon);
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            button.Content = sp;
        }
    }
}
