using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ScreenDataCalc.UI
{
    /// <summary>
    /// スライダーのつまみ以外（バー）を押した時も、押したまま動かすとつまみが付いてくるようにする。
    /// テーマのスライダーの形（IsMoveToPointEnabled）と組で使う: つまみが押した所へ移った後、そのつまみをつかんだことにする
    /// </summary>
    public static class SliderDrag
    {
        public static readonly DependencyProperty FollowProperty =
            DependencyProperty.RegisterAttached("Follow", typeof(bool), typeof(SliderDrag), new PropertyMetadata(false, OnFollow));

        public static bool GetFollow(DependencyObject o) => (bool)o.GetValue(FollowProperty);
        public static void SetFollow(DependencyObject o, bool value) => o.SetValue(FollowProperty, value);

        private static void OnFollow(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            if (o is not Slider slider) return;
            // 値を移したスライダーは押下を処理済みにするので、処理済みも受け取る
            if ((bool)e.NewValue) slider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, (MouseButtonEventHandler)Down, true);
            else slider.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, (MouseButtonEventHandler)Down);
        }

        private static void Down(object sender, MouseButtonEventArgs e)
        {
            var slider = (Slider)sender;
            if (!slider.IsMoveToPointEnabled || slider.Template?.FindName("PART_Track", slider) is not Track { Thumb: { } thumb }) return;
            // つまみの上を押した時は、つまみ自身が受ける
            if (thumb.IsMouseOver || thumb.IsDragging) return;
            // 移した値の場所につまみを置いてから、つかむ
            slider.UpdateLayout();
            thumb.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }
    }
}
