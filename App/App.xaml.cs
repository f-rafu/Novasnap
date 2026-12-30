using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Novasnap.Model;
using Novasnap.Sys;
using Novasnap.UI;
using AutoStart = AnyTranslate.Sys.AutoStart;

namespace Novasnap
{
    public partial class App : Application
    {
        private const string Id = "Novasnap";
        private const string ShowEventName = Id + "_Show";
        private Mutex? _mutex;
        private EventWaitHandle? _showEvent;
        private static TrayIcon? _tray;
        private static SettingsWindow? _settings;
        private static DispatcherTimer? _saveTimer;
        private IDisposable? _editPipe;
        private IDisposable? _pinPipe;
        /// <summary>常駐せず、--edit / --pin の画像の窓（編集・参考表示）だけを開いている</summary>
        private static bool _standalone;

        public static AppSettings Settings { get; private set; } = new();

        /// <summary>--snapshot 付きで起動した（画面外で開いて PNG を保存して終わる。見た目の確認用）</summary>
        public static bool SnapshotMode { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;
            ScreenDataCalc.UI.CopyHook.Attach(() => { });
            AutoStart.Name = Id;

            int i = Array.IndexOf(e.Args, "--snapshot");
            SnapshotMode = i >= 0 && i + 1 < e.Args.Length;
            Settings = Storage.Load();
            if (SnapshotMode)
            {
                Snapshot.Run(Path.GetFullPath(e.Args[i + 1]), e.Args);
                return;
            }
            RecentFiles.Hide(this);

            int file = Array.FindIndex(e.Args, a => a is "--edit" or "--pin");
            if (file >= 0 && file + 1 < e.Args.Length)
            {
                OpenFromShell(e.Args[file + 1], pin: e.Args[file] == "--pin");
                return;
            }

            // 更新の後の起動: 前の版が終わるのを待ってから常駐する
            int updated = Array.IndexOf(e.Args, "--updated");
            if (updated >= 0 && updated + 1 < e.Args.Length && int.TryParse(e.Args[updated + 1], out var previous))
                try
                {
                    using var old = System.Diagnostics.Process.GetProcessById(previous);
                    old.WaitForExit(20000);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }   // もう終わっている

            _mutex = new Mutex(true, Id + "_SingleInstance", out bool created);
            if (!created)
            {
                // もう動いている → そちらの設定画面を出して終わる（自動起動の時は黙って終わる）
                if (!e.Args.Contains("--tray"))
                    try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown();
                return;
            }
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => Dispatcher.BeginInvoke(() => ShowSettings()), null, -1, false);

            ApplyLanguage();
            _tray = new TrayIcon();
            HotkeyHook.Fired += action => Dispatcher.BeginInvoke(() =>
            {
                if (action != HotkeyActions.Panel) _ = CaptureFlow.Start(action);
                else
                {
                    CaptureFlow.DropPressed();
                    if (!CaptureFlow.Busy) QuickPanel.Toggle();   // 撮影画面の上には重ねない
                }
            });
            HotkeyHook.Pressed += () => Dispatcher.BeginInvoke(CaptureFlow.Press);
            HotkeyHook.Apply(Settings);
            HotkeyHook.Start();
            _ = Sound.Prepare(Settings);
            try
            {
                _editPipe = EditPipe.Listen(EditPipe.Name, path => Dispatcher.BeginInvoke(() => OpenImage(path)), Log);
                _pinPipe = EditPipe.Listen(EditPipe.PinName, path => Dispatcher.BeginInvoke(() => PinImage(path)), Log);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex); }
            AutoStart.Repair(Environment.ProcessPath!);
            SessionEnding += (_, _) => EndSession();
            if (!e.Args.Contains("--tray")) ShowSettings();
            UpdateFiles.Clean(AppContext.BaseDirectory);
            if (updated >= 0) Toast.Info(Loc.T("update.done", Updater.Current.ToString(3)));
            else if (Settings.CheckUpdates) _ = CheckUpdatesLater();
        }

        /// <summary>起動の邪魔をしないように少し待って調べ、新しい版があれば知らせる（失敗は黙っておく）</summary>
        private static async System.Threading.Tasks.Task CheckUpdatesLater()
        {
            try
            {
                await System.Threading.Tasks.Task.Delay(5000);
                await CheckUpdatesAsync();
                if (Updater.Available is { } info)
                    Toast.Info(Loc.T("update.notice", info.Version.ToString(3)), () => ShowSettings("general"));
            }
            catch (Exception e) { Log(e); }
        }

        /// <summary>新しい版を調べて、通知領域のメニューと開いている設定画面に映す</summary>
        public static async System.Threading.Tasks.Task CheckUpdatesAsync()
        {
            await Updater.CheckAsync();
            _tray?.Rebuild();
            _settings?.ReloadGeneral();
        }

        /// <summary>
        /// --edit / --pin（画像の右クリックの「Novasnap」→「編集」「参考表示」）。常駐がいればパスを渡して終わり、
        /// いなければ編集画面・参考表示の窓だけを開く（通知領域・キーの監視なし。窓が全部閉じたら終わる）
        /// </summary>
        private void OpenFromShell(string path, bool pin)
        {
            try { path = Path.GetFullPath(path); }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { }   // 開く時に理由を出す

            if (ResidentRunning())
            {
                AllowSetForegroundWindow(-1);   // 常駐の側が窓を手前に出せるように
                if (EditPipe.Send(pin ? EditPipe.PinName : EditPipe.Name, path))
                {
                    Shutdown();
                    return;
                }
            }
            _standalone = true;
            ApplyLanguage();
            SessionEnding += (_, _) => EndSession();
            if (!(pin ? PinImage(path) != null : OpenImage(path) != null))
            {
                Shutdown();
                return;
            }
            // 参考表示の「編集」で窓が増えるので、最後の 1 つが閉じた時に終わる
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            Exit += (_, _) =>
            {
                if (_saveTimer is { IsEnabled: true }) Flush();
            };
        }

        private static bool ResidentRunning()
        {
            try
            {
                if (!Mutex.TryOpenExisting(Id + "_SingleInstance", out var mutex)) return false;
                mutex.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException) { return true; }   // 管理者で動いている
        }

        /// <summary>画像ファイルを編集画面で開く。開けなければ理由を出して null</summary>
        private static EditorWindow? OpenImage(string path)
        {
            RecentFiles.Clear();
            return LoadImage(path) is { } image
                ? EditorWindow.Open(image, path, Path.GetFileNameWithoutExtension(path), Path.GetDirectoryName(path) ?? "")
                : null;
        }

        /// <summary>画像ファイルを参考表示する。開けなければ理由を出して null</summary>
        private static PinWindow? PinImage(string path)
        {
            RecentFiles.Clear();
            try { return PinWindow.OpenPath(path); }
            catch (Exception e)
            {
                OpenFailed(e);
                return null;
            }
        }

        /// <summary>落とした画像を、まとめて参考表示か編集画面で開く</summary>
        public static void OpenImages(IReadOnlyList<string> files, bool pin)
        {
            int opened = 0;
            foreach (var file in files)
            {
                // 参考表示は同じ場所に出るので、ずらして全部見えるようにする
                if (!pin) OpenImage(file);
                else if (PinImage(file) is { } w) w.Cascade(opened++);
            }
        }

        /// <summary>画像ファイルを読む。読めなければ理由を出して null</summary>
        private static BitmapSource? LoadImage(string path)
        {
            try { return ImageIo.Load(path); }
            catch (Exception e)
            {
                OpenFailed(e);
                return null;
            }
        }

        private static void OpenFailed(Exception e)
        {
            Log(e);
            MessageBox.Show(Loc.T("editor.openFailed", e.Message), Id, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        /// <summary>言語と見た目を当て直す（言語で既定のフォントが変わる）</summary>
        public static void ApplyLanguage()
        {
            Loc.Load(Settings.Language, Storage.LangDir);
            Look.Apply(Settings);
            _tray?.Rebuild();
            // 右クリックメニューの名前も言語に合わせる
            try { SyncImageMenu(); }
            catch (Exception e) { Log(e); }
        }

        /// <summary>右クリックメニューの登録を設定に合わせる。できなければ例外</summary>
        public static void SyncImageMenu()
        {
            if (SnapshotMode || _standalone) return;
            ShellMenu.Sync(Settings.ImageMenu, Environment.ProcessPath!, Loc.T("shell.edit"), Loc.T("shell.pin"));
        }

        public static void ShowSettings(string? tab = null)
        {
            if (_settings == null)
            {
                _settings = new SettingsWindow();
                _settings.Closed += (_, _) =>
                {
                    _settings = null;
                    Flush();
                    if (!Settings.CloseToTray && !SnapshotMode) Quit();
                };
            }
            _settings.Show();
            if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
            _settings.Activate();
            if (tab != null) _settings.ShowTab(tab);
        }

        /// <summary>設定が変わった。キーにはすぐ反映し、少し遅らせてまとめて保存する</summary>
        public static void SettingsChanged()
        {
            if (SnapshotMode) return;
            if (!_standalone)
            {
                HotkeyHook.Apply(Settings);
                _ = Sound.Prepare(Settings);
            }
            if (_saveTimer == null)
            {
                _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                _saveTimer.Tick += (_, _) => Flush();
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        /// <summary>開いている設定画面の「撮影」を、今の値に合わせる</summary>
        public static void ReloadCaptureSettings() => _settings?.ReloadCapture();

        /// <summary>今すぐ保存</summary>
        public static void Flush()
        {
            _saveTimer?.Stop();
            if (SnapshotMode) return;
            try
            {
                if (_standalone) Storage.SaveEditor(Settings);
                else Storage.Save(Settings);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                Log(e);
                if (!_standalone) Toast.Error(Loc.T("app.saveSettingsFailed", e.Message));
            }
        }

        /// <summary>Windows の終了・サインアウト</summary>
        private static void EndSession()
        {
            CaptureFlow.WaitForSaves();
            if (!_standalone || _saveTimer is { IsEnabled: true }) Flush();
        }

        public static void Quit()
        {
            // Shutdown は取り消しを聞かないので、保存していない編集は先に閉じて確かめる
            foreach (var editor in Current.Windows.OfType<EditorWindow>().ToList())
            {
                editor.Activate();
                editor.Close();
                if (Current.Windows.OfType<EditorWindow>().Contains(editor)) return;
            }
            CaptureFlow.WaitForSaves();
            Flush();
            HotkeyHook.Stop();
            (Current as App)?._editPipe?.Dispose();
            (Current as App)?._pinPipe?.Dispose();
            _tray?.Dispose();
            _tray = null;
            Current.Shutdown();
        }

        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            Log(e.Exception);
            if (SnapshotMode) { Console.Error.WriteLine(e.Exception); Shutdown(1); return; }
            Toast.Error(Loc.T("app.error", e.Exception.Message));
        }

        public static void Log(Exception e)
        {
            try
            {
                Directory.CreateDirectory(Storage.Root);
                File.AppendAllText(Path.Combine(Storage.Root, "error.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e}\n\n");
            }
            catch { }
        }
    }
}
