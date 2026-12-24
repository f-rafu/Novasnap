using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Novasnap.Model;
using Novasnap.UI;
using ScreenDataCalc.Core;
using D = System.Drawing;

namespace Novasnap.Sys
{
    /// <summary>撮影の流れ: 画面を止める → 囲む → 保存・コピー → 通知（または参考表示）</summary>
    public static class CaptureFlow
    {
        private static bool _busy;

        private static AppSettings S => App.Settings;

        public static async Task Start(string action)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                Toast.CloseAll();
                var shot = ScreenGrab.Take(S.AppNameFrom);
                switch (action)
                {
                    case HotkeyActions.Full:
                        {
                            var r = FullRect(shot);
                            if (shot.Crop(r) is { } image) await OutputAsync(shot, image, null, r);
                            break;
                        }
                    case HotkeyActions.Window:
                        {
                            var w = shot.Foreground;
                            var r = w?.Bounds ?? Monitors.Get(0).Bounds;
                            if (shot.Crop(r) is { } image) await OutputAsync(shot, image, w == null || w.Shell || w.Own ? null : w.Name, r);
                            break;
                        }
                    default:
                        await SelectAsync(shot, action == HotkeyActions.Pin);
                        break;
                }
            }
            catch (Exception e)
            {
                App.Log(e);
                Toast.Error(Loc.T("toast.failed") + ": " + e.Message);
            }
            finally { _busy = false; }
        }

        private static D.Rectangle FullRect(Shot shot) => S.FullScope == "cursor" ? Monitors.Get(0).Bounds : shot.Area;

        private static async Task SelectAsync(Shot shot, bool pin)
        {
            var mode = S.RememberMode ? S.LastMode : S.DefaultMode;
            if (!S.BarModes.Contains(mode)) mode = S.BarModes[0];
            while (true)
            {
                var pick = await CaptureOverlay.Pick(shot, mode, pin);
                if (pick == null) return;
                mode = pick.Mode;
                pin = pick.Pin;
                if (pick.DelaySeconds > 0)
                {
                    await Countdown.Run(pick.DelaySeconds);
                    shot = ScreenGrab.Take(S.AppNameFrom);
                    continue;
                }
                if (S.LastMode != mode)
                {
                    S.LastMode = mode;
                    App.SettingsChanged();
                }
                var r = mode == Modes.Full ? FullRect(shot) : pick.Rect;
                r.Intersect(shot.Area);
                if (shot.Crop(r) is not { } image) return;
                if (pick.Path is { Length: > 2 } path)
                    image = ImageIo.Mask(image, path.Select(p => new Point(p.X - r.X, p.Y - r.Y)).ToArray());
                if (pin)
                {
                    Sound.Play(S);
                    PinWindow.Open(image, r.Location);
                }
                else
                {
                    var app = mode switch
                    {
                        Modes.Full => null,
                        Modes.Window => pick.App,
                        _ => shot.AppOf(r),
                    };
                    await OutputAsync(shot, image, app, r);
                }
                return;
            }
        }

        private static async Task OutputAsync(Shot shot, BitmapSource image, string? app, D.Rectangle from)
        {
            Sound.Play(S);
            if (string.IsNullOrWhiteSpace(app)) app = null;
            var folder = SavePaths.Folder(S, shot.Time, app);
            var name = SavePaths.FileName(S.NamePattern, shot.Time, app, S.MainFolder);
            string? path = null, error = null;
            if (S.AutoSave)
            {
                try
                {
                    int quality = S.JpegQuality;
                    var ext = S.Format;
                    path = await Task.Run(() =>
                    {
                        var p = SavePaths.Unique(folder, name, ext);
                        ImageIo.Save(image, p, quality);
                        return p;
                    });
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    error = e.Message;
                }
            }
            // 保存もしないし通知も出さない時は、コピーしないと画像が残らない
            bool copy = S.CopyToClipboard || path == null && !S.Toast;
            bool? copied = copy ? await ImageIo.CopyAsync(image) : null;

            // 保存できなかった時は、通知がオフでも知らせる
            if (S.Toast || error != null)
                Toast.Show(new ToastInfo(image, path, name, folder, app ?? S.MainFolder, from)
                {
                    Error = error,
                    Copied = copied,
                });
        }
    }
}
