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
    /// <summary>撮影の流れ: 画面を止める → 囲む → 保存・コピー → 通知（または参考表示）→ 撮った後にすること・コマンド</summary>
    public static class CaptureFlow
    {
        private static bool _busy;
        /// <summary>撮影中（範囲を選んでいる間も）</summary>
        public static bool Busy => _busy;
        /// <summary>書いている途中のファイル。続けて撮った時に同じ名前を取らないように覚えておく</summary>
        private static readonly Dictionary<string, Task> Saving = new(StringComparer.OrdinalIgnoreCase);
        private static Task<bool> _copying = Task.FromResult(true);

        private static AppSettings S => App.Settings;
        /// <summary>長押しを見分ける間、キーを押した瞬間の画面を持っておく</summary>
        private static (Shot Shot, long At)? _pressed;

        /// <summary>撮影キーを押した瞬間。短く押して離したら、この画面を撮る</summary>
        public static void Press()
        {
            if (_busy) return;
            try
            {
                Toast.CloseAll();
                _pressed = (ScreenGrab.Take(S.AppNameFrom), Environment.TickCount64);
            }
            catch (Exception e)
            {
                App.Log(e);   // 離した時に撮り直す
                _pressed = null;
            }
        }

        /// <summary>長押しだった（押した瞬間の画面は使わない）</summary>
        public static void DropPressed() => _pressed = null;

        /// <summary>終了する前に、書いている途中のファイルを待つ</summary>
        public static void WaitForSaves()
        {
            try { Task.WaitAll(Saving.Values.ToArray(), 5000); }
            catch (AggregateException) { }   // 失敗は撮った側で知らせる
        }

        /// <summary>action は <see cref="HotkeyActions"/> の名前か、コマンドのキー（"cmd:id"）。mode は撮り方の指定（簡易パネルから）</summary>
        public static async Task Start(string action, string? mode = null)
        {
            if (_busy) return;
            QuickPanel.CloseOpen();
            // 押した瞬間の画面は、続けて離した時にだけ使う
            var pressed = action == HotkeyActions.Capture && _pressed is { } p && Environment.TickCount64 - p.At < 5000 ? p.Shot : null;
            _pressed = null;
            UserCommand? command = null;
            if (ToastActions.CommandId(action) is { } id)
            {
                command = S.Command(id);
                if (command == null) return;
                action = command.Capture;
            }
            _busy = true;
            try
            {
                Toast.CloseAll();
                var shot = pressed ?? ScreenGrab.Take(S.AppNameFrom);
                switch (action)
                {
                    case HotkeyActions.Full:
                        {
                            var r = FullRect(shot);
                            if (shot.Crop(r) is { } image) Output(shot, image, null, r, command);
                            break;
                        }
                    case HotkeyActions.Window:
                        {
                            var w = shot.Foreground;
                            var r = w?.Bounds ?? Monitors.Get(0).Bounds;
                            if (shot.Crop(r) is { } image) Output(shot, image, w == null || w.Shell || w.Own ? null : w.Name, r, command);
                            break;
                        }
                    default:
                        await SelectAsync(shot, action == HotkeyActions.Pin, command, mode);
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

        private static async Task SelectAsync(Shot shot, bool pin, UserCommand? command, string? mode)
        {
            if (mode == null)
            {
                mode = S.RememberMode ? S.LastMode : S.DefaultMode;
                if (!S.BarModes.Contains(mode)) mode = S.BarModes[0];
            }
            // コマンドのキーで撮る時は、することが決まっているのでメニューを出さない
            var pick = await CaptureOverlay.Pick(shot, mode, pin, menu: command == null && S.AfterSelect == AfterSelects.Menu);
            if (pick == null) return;
            mode = pick.Mode;
            if (S.LastMode != mode)
            {
                S.LastMode = mode;
                App.SettingsChanged();
            }
            var r = pick.Rect;
            r.Intersect(shot.Area);
            if (shot.Crop(r) is not { } image) return;
            if (pick.Path is { Length: > 2 } path)
                image = ImageIo.Mask(image, path.Select(p => new Point(p.X - r.X, p.Y - r.Y)).ToArray());
            if (pick.Pin) PinWindow.Open(image, r.Location);
            else
            {
                var app = mode switch
                {
                    Modes.Full => null,
                    Modes.Window => pick.App,
                    _ => shot.AppOf(r),
                };
                Output(shot, image, app, r, command, pick.Action);
            }
        }

        /// <summary>
        /// 撮れたらすぐ通知（と音）を出し、保存とコピーは後ろで行う（3840×1088 で合わせて 200〜300ms かかるため）。
        /// 失敗したら、失敗の通知に差し替える。command はキーで指定されたコマンド、chosen は囲んだ後のメニューで選んだ項目
        /// </summary>
        private static void Output(Shot shot, BitmapSource image, string? app, D.Rectangle from, UserCommand? command, string? chosen = null)
        {
            var plan = S.PlanOutput(chosen);
            if (string.IsNullOrWhiteSpace(app)) app = null;
            var folder = SavePaths.Folder(S, shot.Time, app);
            var name = SavePaths.FileName(S.NamePattern, shot.Time, app, S.MainFolder);
            var commands = S.Commands.Where(c => c.AfterCapture && c.Id != command?.Id).ToList();
            if (command != null) commands.Add(command);
            string? path = null, file = null;
            var saved = Task.CompletedTask;
            // 保存しない設定でも、コマンドに渡す時は一時ファイルを書く
            if (plan.Save || commands.Count > 0)
            {
                Func<string, bool> taken = x => File.Exists(x) || Saving.ContainsKey(x);
                var p = plan.Save
                    ? SavePaths.Unique(folder, name, S.Format, taken)
                    : SavePaths.Unique(CommandRunner.TempDir, name, "png", taken);
                int quality = S.JpegQuality;
                saved = Saving[p] = Task.Run(() => ImageIo.Save(image, p, quality));
                file = p;
                if (plan.Save) path = p;
            }
            bool toast = S.Toast && plan.Notify;
            bool copyPath = plan.Copy && S.ClipboardKind == "path" && path != null;
            // 保存もしないし通知も出さず、画面にも残さない時は、コピーしないと画像が残らない
            bool lost = path == null && !toast && !plan.Edit && !plan.Pin;
            var copying = copyPath ? CopyInOrder(() => ClipboardIo.SetAsync(path!))
                : plan.Copy || lost ? CopyInOrder(() => ImageIo.CopyAsync(image))
                : null;
            var info = new ToastInfo(image, path, name, folder, app ?? S.MainFolder, from)
            {
                Copied = copying != null ? true : null,
                PathCopied = copyPath,
                Saved = saved,
            };
            if (toast) Toast.Show(info);
            if (plan.Pin) PinWindow.Open(image, from.Location);
            // メニューの「編集」は保存していないので、閉じる時に保存するか聞く
            if (plan.Edit) EditorWindow.Open(image, path, name, folder, unsaved: chosen == SelectActions.Edit);
            _ = FinishAsync(info, file, copying, toast, commands, plan.Reveal);
        }

        private static async Task FinishAsync(ToastInfo info, string? file, Task<bool>? copying, bool toast, List<UserCommand> commands, bool reveal)
        {
            try
            {
                string? error = null;
                try { await info.Saved; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { error = e.Message; }
                finally { if (file != null) Saving.Remove(file); }
                bool? copied = copying != null ? await copying : null;
                // 保存できず通知も出していない時は、コピーしないと画像が残らない（パスのコピーは、ファイルが無いので画像に替える）
                if (error != null && (info.PathCopied || copying == null && !toast)) copied = await CopyInOrder(() => ImageIo.CopyAsync(info.Image!));
                // 保存できなかった時は、通知がオフでも知らせる
                if (error != null || copied == false && toast)
                    Toast.Show(info with { Path = error != null ? null : info.Path, Error = error, Copied = copied, PathCopied = false, Saved = Task.CompletedTask });
                if (error != null) return; // ファイルが無いので、この後はできない（コピーの失敗だけなら続ける）
                if (reveal && info.Path != null) Shell.Reveal(info.Path, info.Folder);
                if (file == null) return;
                var values = new CommandValues(file, Path.GetDirectoryName(file) ?? "", Path.GetFileNameWithoutExtension(file), info.App,
                    info.Image!.PixelWidth, info.Image.PixelHeight);
                foreach (var command in commands) _ = CommandRunner.RunAsync(command, values);
            }
            catch (Exception e)
            {
                App.Log(e);
                Toast.Error(Loc.T("toast.failed") + ": " + e.Message);
            }
        }

        /// <summary>続けて撮った時も、後に撮った方がクリップボードに残るように順に置く</summary>
        private static Task<bool> CopyInOrder(Func<Task<bool>> copy)
        {
            var before = _copying;
            return _copying = Next();

            async Task<bool> Next()
            {
                try { await before; }
                catch (Exception) { }   // 前の失敗は、前の撮影で知らせる
                return await copy();
            }
        }
    }
}
