using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>上部メニュー・簡易パネル・通知のボタンの項目を、アイコンの並びで出し入れ・並べ替える部品</summary>
    public sealed partial class SettingsWindow
    {
        private const string DragFormat = "Novasnap.PanelItem";

        /// <summary>
        /// 上の段は出している項目（並び順のとおり）、下の段は足せる項目。ドラッグで並べ替え・出し入れする。
        /// キーボードは、上の段で ←→ が移動・Delete が外す、下の段で Enter が足す。
        /// allowed が false になる変更はしない
        /// </summary>
        private StackPanel IconPicker(string title, IReadOnlyList<string> all, IReadOnlyList<string> defaults, Func<List<string>> get, Action<List<string>> set,
            Func<string, string> name, Func<string, FrameworkElement> tile, Func<List<string>, bool> allowed, string help, Func<string, string> describe)
        {
            var shown = new WrapPanel();
            var more = new WrapPanel();
            var marker = new Rectangle { Width = 3, Height = 56, Visibility = Visibility.Collapsed };
            marker.SetResourceReference(Shape.FillProperty, "AccentEdge");
            var over = new Canvas { IsHitTestVisible = false };
            over.Children.Add(marker);
            var layers = new Grid { MinHeight = 62 };
            layers.Children.Add(shown);
            layers.Children.Add(over);

            Border Box(UIElement child)
            {
                var b = new Border { Child = child, Padding = new Thickness(5), BorderThickness = new Thickness(1), CornerRadius = Ui.Radius("RadiusXL"), AllowDrop = true };
                b.SetResourceReference(Border.BackgroundProperty, "Bg0");
                b.SetResourceReference(Border.BorderBrushProperty, "Line2");
                return b;
            }
            var shownBox = Box(layers);
            var moreBox = Box(more);
            var moreTitle = Ui.Text(Loc.T("panel.more"), "Text2", 11);
            moreTitle.Margin = new Thickness(0, 8, 0, 4);

            // focus: 組み直した後にフォーカスを戻す項目
            void Fill(string? focus = null)
            {
                shown.Children.Clear();
                more.Children.Clear();
                var list = get().Where(all.Contains).ToList();
                foreach (var id in list) shown.Children.Add(Chip(id, on: true));
                foreach (var id in all.Except(list)) more.Children.Add(Chip(id, on: false));
                moreTitle.Visibility = moreBox.Visibility = more.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (focus == null) return;
                var target = shown.Children.Cast<Grid>().Concat(more.Children.Cast<Grid>()).FirstOrDefault(g => (string)g.Tag == focus);
                if (target != null) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Keyboard.Focus((Button)target.Children[0])));
            }

            void Change(List<string> list, string? focus)
            {
                if (list.SequenceEqual(get())) return;
                if (!allowed(list))
                {
                    Ui.Shake(shownBox);
                    return;
                }
                set(list);
                Touch();
                // 押した部品の出来事の中で、その部品を消さない
                Dispatcher.BeginInvoke(new Action(() => Fill(focus)));
            }

            // index の位置に入れる（もう出している項目は移す）
            void Put(string id, int index)
            {
                var list = get().ToList();
                int from = list.IndexOf(id);
                if (from >= 0)
                {
                    list.RemoveAt(from);
                    if (from < index) index--;
                }
                list.Insert(Math.Clamp(index, 0, list.Count), id);
                Change(list, id);
            }
            void Remove(string id) => Change(get().Where(x => x != id).ToList(), id);
            void Move(string id, int step)
            {
                var list = get().ToList();
                int from = list.IndexOf(id), to = from + step;
                if (from < 0 || to < 0 || to >= list.Count) return;
                (list[from], list[to]) = (list[to], list[from]);
                Change(list, id);
            }

            Grid Chip(string id, bool on)
            {
                var label = name(id);
                var main = new Button
                {
                    Content = tile(id), Width = 72, Height = 56, Padding = new Thickness(3),
                    // 名前は下に出ているので、ホバーでは何をするかと操作を出す
                    ToolTip = describe(id) + "\n" + Loc.T(on ? "tip.drag" : "tip.add"), Opacity = on ? 1 : 0.7,
                };
                Ui.AutomationName(main, on ? label : label + ": " + Loc.T("panel.add"));
                var chip = new Grid { Tag = id, Margin = new Thickness(3) };
                chip.Children.Add(main);

                if (on)
                {
                    var x = new Button
                    {
                        Content = Glyphs.Make(Glyphs.Close, 8, stroke: 1.8), Width = 17, Height = 17, MinHeight = 0, Padding = new Thickness(0),
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -5, -5, 0),
                        Focusable = false, ToolTip = Loc.T("panel.remove"),
                    };
                    x.Click += (_, _) => Remove(id);
                    chip.Children.Add(x);
                    main.PreviewKeyDown += (_, e) =>
                    {
                        if (e.Key is Key.Left or Key.Right) Move(id, e.Key == Key.Left ? -1 : 1);
                        else if (e.Key is Key.Delete or Key.Back) Remove(id);
                        else return;
                        e.Handled = true;
                    };
                }
                else main.Click += (_, _) => Put(id, get().Count);

                Point? start = null;
                main.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(null);
                main.PreviewMouseLeftButtonUp += (_, _) => start = null;
                main.PreviewMouseMove += (_, e) =>
                {
                    if (start is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
                    var d = e.GetPosition(null) - from;
                    if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    start = null;
                    DragDrop.DoDragDrop(main, new DataObject(DragFormat, id), DragDropEffects.Move);
                    marker.Visibility = Visibility.Collapsed;
                };
                return chip;
            }

            // ポインタの位置に入る番号
            int IndexAt(DragEventArgs e)
            {
                for (int i = 0; i < shown.Children.Count; i++)
                {
                    var c = (FrameworkElement)shown.Children[i];
                    var p = e.GetPosition(c);
                    if (p.Y < 0 || p.Y <= c.ActualHeight + 3 && p.X < c.ActualWidth / 2) return i;
                }
                return shown.Children.Count;
            }

            void Mark(int index)
            {
                if (shown.Children.Count == 0) return;
                bool end = index >= shown.Children.Count;
                var c = (FrameworkElement)shown.Children[end ? shown.Children.Count - 1 : index];
                var p = c.TranslatePoint(new Point(end ? c.ActualWidth + 1.5 : -4.5, 0), over);
                Canvas.SetLeft(marker, p.X);
                Canvas.SetTop(marker, p.Y);
                marker.Visibility = Visibility.Visible;
            }

            shownBox.DragOver += (_, e) =>
            {
                if (e.Data.GetData(DragFormat) is not string) return;
                Mark(IndexAt(e));
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            };
            shownBox.DragLeave += (_, _) => marker.Visibility = Visibility.Collapsed;
            shownBox.Drop += (_, e) =>
            {
                marker.Visibility = Visibility.Collapsed;
                if (e.Data.GetData(DragFormat) is not string id) return;
                e.Handled = true;
                Put(id, IndexAt(e));
            };
            moreBox.DragOver += (_, e) =>
            {
                if (e.Data.GetData(DragFormat) is not string) return;
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            };
            moreBox.Drop += (_, e) =>
            {
                if (e.Data.GetData(DragFormat) is not string id) return;
                e.Handled = true;
                Remove(id);
            };

            var reset = Ui.Btn(Loc.T("common.reset"), Ui.IcReset, "GhostButton", click: () => Change(defaults.ToList(), null));
            reset.HorizontalAlignment = HorizontalAlignment.Left;

            var heading = new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, 6) };
            heading.SetResourceReference(StyleProperty, "Label");
            var root = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
            Ui.AutomationName(shownBox, title);
            root.Children.Add(heading);
            root.Children.Add(shownBox);
            root.Children.Add(moreTitle);
            root.Children.Add(moreBox);
            root.Children.Add(Notes.Of(help));
            root.Children.Add(reset);
            Fill();
            return root;
        }
    }
}
