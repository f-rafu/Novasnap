using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>遅延して撮る時の残り秒。撮った画像に写らず、操作も奪わない</summary>
    public static class Countdown
    {
        public static async Task Run(int seconds)
        {
            var num = Ui.Text("", "Text", 34, bold: true, num: true);
            num.TextAlignment = TextAlignment.Center;
            num.RenderTransformOrigin = new Point(0.5, 0.5);
            var box = new Border { Child = num, Width = 76, Height = 76, BorderThickness = new Thickness(2) };
            box.CornerRadius = new CornerRadius(38);
            box.SetResourceReference(Border.BackgroundProperty, "Bg1");
            box.SetResourceReference(Border.BorderBrushProperty, "Accent");
            var m = Monitors.Get(0);
            var w = new ScreenDataCalc.UI.MonitorWindow(m, true) { Content = new Grid { Children = { box } } };
            box.VerticalAlignment = VerticalAlignment.Top;
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.Margin = new Thickness(0, 24, 0, 0);
            w.Show();
            try
            {
                for (int i = seconds; i > 0; i--)
                {
                    num.Text = i.ToString();
                    var scale = new ScaleTransform(1.35, 1.35);
                    num.RenderTransform = scale;
                    var a = new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                    await Task.Delay(1000);
                }
            }
            finally
            {
                w.Close();
                await Task.Delay(80);   // 窓が画面から消えるのを待つ
            }
        }
    }
}
