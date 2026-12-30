using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Novasnap.UI
{
    /// <summary>
    /// 設定画面・簡易パネルに重ねる背景の画像。中身の上に薄く重ね、クリックは下へ通す。
    /// Border の塗りにして、角の丸みからはみ出さないようにする
    /// </summary>
    internal sealed class Backdrop : Border
    {
        /// <summary>大きい写真はこの幅に縮めて持つ（画面の大きさで足りる）</summary>
        private const int MaxWidthPixels = 1920;

        private static (string Path, DateTime Time, BitmapSource? Image) _cache;

        public Backdrop(CornerRadius radius = default)
        {
            IsHitTestVisible = false;
            CornerRadius = radius;
            Refresh();
        }

        /// <summary>今の設定の画像と不透明度に合わせる</summary>
        public void Refresh()
        {
            var s = App.Settings;
            Background = Load(s.PanelImage) is { } image
                ? new ImageBrush(image) { Stretch = Stretch.UniformToFill, Opacity = s.PanelImageOpacity / 100.0 }
                : null;
        }

        /// <summary>画像を読む。無い・画像でない時は null</summary>
        public static BitmapSource? Load(string path)
        {
            if (path.Length == 0 || !File.Exists(path)) return null;
            var time = File.GetLastWriteTimeUtc(path);
            if (_cache.Path == path && _cache.Time == time) return _cache.Image;

            BitmapSource? image = null;
            try
            {
                int width;
                using (var file = File.OpenRead(path))
                    width = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;   // ファイルをつかんだままにしない
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                if (width > MaxWidthPixels) bitmap.DecodePixelWidth = MaxWidthPixels;
                bitmap.UriSource = new Uri(Path.GetFullPath(path));
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }
            catch (Exception e)   // 壊れた画像が投げる例外は形式ごとに違う
            {
                App.Log(e);
            }
            _cache = (path, time, image);
            return image;
        }
    }
}
