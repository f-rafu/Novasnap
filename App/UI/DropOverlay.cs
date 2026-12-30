using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>
    /// 画像を重ねている間の表示。分割の時は「編集」と「参考表示」の 2 つの場所を出し、重ねた側を強調する。
    /// 落とした後に選ぶ方式の時は、案内だけを出す
    /// </summary>
    internal sealed class DropOverlay : Grid
    {
        private Border? _edit, _pin;
        /// <summary>小さい窓（簡易パネル）の時は、文字とアイコンを小さくする</summary>
        private readonly bool _small;

        public DropOverlay(bool small = false)
        {
            _small = small;
            Visibility = Visibility.Collapsed;
        }

        /// <summary>出し入れする。出す時は今の設定で組み直す</summary>
        public void Show(bool show)
        {
            if (show == (Visibility == Visibility.Visible)) return;
            Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            Build();
            Ui.FadeIn(this, 0);
        }

        /// <summary>落とした位置が参考表示の側か。落とした後に選ぶ方式なら null</summary>
        public bool? PinAt(Point p)
        {
            var s = App.Settings;
            return s.DropStyle == "split" ? DropZones.IsPin(p.X, p.Y, ActualWidth, ActualHeight, s.DropSplit, s.DropFirst, s.DropRatio) : null;
        }

        /// <summary>重ねている側を強調する</summary>
        public void Highlight(Point p)
        {
            if (PinAt(p) is not { } pin) return;
            Paint(_edit, !pin);
            Paint(_pin, pin);
        }

        private static void Paint(Border? zone, bool on)
        {
            if (zone == null) return;
            zone.SetResourceReference(Border.BackgroundProperty, on ? "AccentSoft" : "Bg1");
            zone.SetResourceReference(Border.BorderBrushProperty, on ? "AccentEdge" : "Line2");
        }

        private void Build()
        {
            Children.Clear();
            RowDefinitions.Clear();
            ColumnDefinitions.Clear();
            _edit = _pin = null;
            var s = App.Settings;

            var back = new Border { Opacity = 0.96 };
            back.SetResourceReference(Border.BackgroundProperty, "Bg0");
            SetRowSpan(back, 2);
            SetColumnSpan(back, 2);
            Children.Add(back);

            if (s.DropStyle != "split")
            {
                var frame = new Rectangle { Margin = new Thickness(_small ? 8 : 16), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, RadiusX = 2, RadiusY = 2 };
                frame.SetResourceReference(Shape.StrokeProperty, "Accent");
                Children.Add(frame);
                Children.Add(Words(null, Loc.T("drop.hint"), Loc.T("drop.sub")));
                return;
            }

            bool vertical = s.DropSplit == "tb";
            var first = new GridLength(s.DropRatio, GridUnitType.Star);
            var second = new GridLength(100 - s.DropRatio, GridUnitType.Star);
            if (vertical)
            {
                RowDefinitions.Add(new RowDefinition { Height = first });
                RowDefinitions.Add(new RowDefinition { Height = second });
            }
            else
            {
                ColumnDefinitions.Add(new ColumnDefinition { Width = first });
                ColumnDefinitions.Add(new ColumnDefinition { Width = second });
            }

            Border Zone(string glyph, string label, int index)
            {
                // 小さい窓で上下に分ける時は、1 段が低いので、アイコンと文字を横に並べて余白も詰める
                bool flat = _small && vertical;
                var zone = new Border
                {
                    Child = Words(glyph, label, null, flat), BorderThickness = new Thickness(2), Margin = flat ? new Thickness(4, 2, 4, 2) : new Thickness(_small ? 4 : 10),
                    CornerRadius = Ui.Radius("RadiusXL"),
                };
                Paint(zone, false);
                if (vertical) SetRow(zone, index); else SetColumn(zone, index);
                Children.Add(zone);
                return zone;
            }
            bool editFirst = s.DropFirst != "pin";
            _edit = Zone(Glyphs.Pen, Loc.T("pin.edit"), editFirst ? 0 : 1);
            _pin = Zone(Glyphs.Pin, Loc.T("bar.pin"), editFirst ? 1 : 0);
        }

        private StackPanel Words(string? glyph, string title, string? sub, bool flat = false)
        {
            var panel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = flat ? new Thickness(6, 0, 6, 0) : new Thickness(_small ? 10 : 24),
                Orientation = flat ? Orientation.Horizontal : Orientation.Vertical,
            };
            if (glyph != null)
            {
                var icon = Glyphs.Make(glyph, flat ? 14 : _small ? 20 : 36);
                icon.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.Margin = flat ? new Thickness(0, 0, 8, 0) : new Thickness(0, 0, 0, _small ? 4 : 10);
                panel.Children.Add(icon);
            }
            var t = Ui.Text(title, "Text", _small ? 13 : 18, bold: true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.TextAlignment = TextAlignment.Center;
            t.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(t);
            if (sub != null)
            {
                var n = Ui.Text(sub, "Text2", _small ? 11 : 12);
                n.HorizontalAlignment = HorizontalAlignment.Center;
                n.TextAlignment = TextAlignment.Center;
                n.TextWrapping = TextWrapping.Wrap;
                n.Margin = new Thickness(0, 6, 0, 0);
                panel.Children.Add(n);
            }
            return panel;
        }
    }
}
