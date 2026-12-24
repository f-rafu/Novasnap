using System;
using System.Collections.Generic;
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
        /// <summary>書いている途中のファイル。続けて撮った時に同じ名前を取らないように覚えておく</summary>
        private static readonly Dictionary<string, Task> Saving = new(StringComparer.OrdinalIgnoreCase);
        private static Task<bool> _copying = Task.FromResult(true);

        private static AppSettings S => App.Settings;

        /// <summary>終了する前に、書いている途中のファイルを待つ</summary>
        public static void WaitForSaves()
        {
            try { Task.WaitAll(Saving.Values.ToArray(), 5000); }
            catch (AggregateException) { }   // 失敗は撮った側で知らせる
        }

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
                            if (shot.Crop(r) is { } image) Output(shot, image, null, r);
                            break;
                        }
                    case HotkeyActions.Window:
                        {
                            var w = shot.Foreground;
                            var r = w?.Bounds ?? Monitors.Get(0).Bounds;
                            if (shot.Crop(r) is { } image) Output(shot, image, w == null || w.Shell || w.Own ? null : w.Name, r);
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
                if (pin) PinWindow.Open(image, r.Location);
                else
                {
                    var app = mode switch
                    {
                        Modes.Full => null,
                        Modes.Window => pick.App,
                        _ => shot.AppOf(r),
                    };
                    Output(shot, image, app, r);
                }
                return;
            }
        }

        /// <summary>
        /// 撮れたらすぐ通知（と音）を出し、保存とコピーは後ろで行う（3840×1088 で合わせて 200〜300ms かかるため）。
        /// 失敗したら、失敗の通知に差し替える
        /// </summary>
        private static void Output(Shot shot, BitmapSource image, string? app, D.Rectangle from)
        {
            if (string.IsNullOrWhiteSpace(app)) app = null;
            var folder = SavePaths.Folder(S, shot.Time, app);
            var name = SavePaths.FileName(S.NamePattern, shot.Time, app, S.MainFolder);
            string? path = null;
            var saved = Task.CompletedTask;
            if (S.AutoSave)
            {
                var p = SavePaths.Unique(folder, name, S.Format, x => File.Exists(x) || Saving.ContainsKey(x));
                int quality = S.JpegQuality;
                saved = Saving[p] = Task.Run(() => ImageIo.Save(image, p, quality));
                path = p;
            }
            bool toast = S.Toast;
            // 保存もしないし通知も出さない時は、コピーしないと画像が残らない
            var copying = S.CopyToClipboard || path == null && !toast ? CopyInOrder(image) : null;
            var info = new ToastInfo(image, path, name, folder, app ?? S.MainFolder, from)
            {
                Copied = copying != null ? true : null,
                Saved = saved,
            };
            if (toast) Toast.Show(info);
            _ = FinishAsync(info, copying, toast);
        }

        private static async Task FinishAsync(ToastInfo info, Task<bool>? copying, bool toast)
        {
            try
            {
                string? error = null;
                try { await info.Saved; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { error = e.Message; }
                finally { if (info.Path != null) Saving.Remove(info.Path); }
                bool? copied = copying != null ? await copying : null;
                // 保存できず通知も出していない時は、コピーしないと画像が残らない
                if (error != null && copying == null && !toast) copied = await CopyInOrder(info.Image!);
                // 保存できなかった時は、通知がオフでも知らせる
                if (error != null || copied == false && toast)
                    Toast.Show(info with { Path = error != null ? null : info.Path, Error = error, Copied = copied, Saved = Task.CompletedTask });
            }
            catch (Exception e)
            {
                App.Log(e);
                Toast.Error(Loc.T("toast.failed") + ": " + e.Message);
            }
        }

        /// <summary>続けて撮った時も、後に撮った方がクリップボードに残るように順に置く</summary>
        private static Task<bool> CopyInOrder(BitmapSource image)
        {
            var before = _copying;
            return _copying = Next();

            async Task<bool> Next()
            {
                try { await before; }
                catch (Exception) { }   // 前の失敗は、前の撮影で知らせる
                return await ImageIo.CopyAsync(image);
            }
        }
    }
}
