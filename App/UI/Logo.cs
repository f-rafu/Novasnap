using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>
    /// ドット絵の名前表示（ダーク用・ホワイト用をテーマで切り替える）。
    /// ぼやけないように、画面の実ピクセルで整数倍にして最近傍で拡大する
    /// </summary>
    public sealed class Logo : Image
    {
        /// <summary>100% の画面での倍率</summary>
        private const double Zoom = 2;

        private static BitmapImage? _dark, _light;

        public Logo()
        {
            Stretch = Stretch.Fill;
            SnapsToDevicePixels = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetName(this, "Novasnap");
            Show();
            Loaded += (_, _) =>
            {
                ThemeManager.Changed -= Show;
                ThemeManager.Changed += Show;
                Show();
            };
            Unloaded += (_, _) => ThemeManager.Changed -= Show;
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            Fit(newDpi.DpiScaleX);
        }

        private void Show()
        {
            Source = ThemeManager.IsDark ? _dark ??= Load("logo-dark") : _light ??= Load("logo-light");
            Fit(VisualTreeHelper.GetDpi(this).DpiScaleX);
        }

        private void Fit(double dpi)
        {
            if (Source is not BitmapSource b) return;
            double times = Math.Max(1, Math.Round(Zoom * dpi));
            Width = b.PixelWidth * times / dpi;
            Height = b.PixelHeight * times / dpi;
        }

        private static BitmapImage Load(string name)
        {
            var image = new BitmapImage(new Uri($"pack://application:,,,/Assets/{name}.png"));
            image.Freeze();
            return image;
        }
    }
}
