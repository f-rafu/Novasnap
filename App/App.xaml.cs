using System;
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
        /// <summary>常駐せず、--edit の画像の編集画面だけを開いている</summary>
        private static bool _editOnly;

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

            int edit = Array.IndexOf(e.Args, "--edit");
            if (edit >= 0 && edit + 1 < e.Args.Length)
            {
                Edit(e.Args[edit + 1]);
                return;
            }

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
            HotkeyHook.Fired += action => Dispatcher.BeginInvoke(() => _ = CaptureFlow.Start(action));
            HotkeyHook.Apply(Settings);
            HotkeyHook.Start();
            _ = Sound.Prepare(Settings);
            try { _editPipe = EditPipe.Listen(EditPipe.Name, path => Dispatcher.BeginInvoke(() => OpenImage(path)), Log); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex); }
            AutoStart.Repair(Environment.ProcessPath!);
            SessionEnding += (_, _) => EndSession();
            if (!e.Args.Contains("--tray")) ShowSettings();
        }

        /// <summary>
        /// --edit（画像の右クリックの「Novasnap（編集）」）。常駐がいればパスを渡して終わり、
        /// いなければ編集画面だけを開く（通知領域・キーの監視なし。閉じたら終わる）
        /// </summary>
        private void Edit(string path)
        {
            try { path = Path.GetFullPath(path); }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { }   // 開く時に理由を出す

            if (ResidentRunning())
            {
                AllowSetForegroundWindow(-1);   // 常駐の側が編集画面を手前に出せるように
                if (EditPipe.Send(EditPipe.Name, path))
                {
                    Shutdown();
                    return;
                }
            }
            _editOnly = true;
            ApplyLanguage();
            SessionEnding += (_, _) => EndSession();
            if (OpenImage(path) is not { } editor)
            {
                Shutdown();
                return;
            }
            editor.Closed += (_, _) =>
            {
                if (_saveTimer is { IsEnabled: true }) Flush();
                Shutdown();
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
            BitmapSource image;
            try { image = ImageIo.Load(path); }
            catch (Exception e)
            {
                Log(e);
                MessageBox.Show(Loc.T("editor.openFailed", e.Message), Id, MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }
            return EditorWindow.Open(image, path, Path.GetFileNameWithoutExtension(path), Path.GetDirectoryName(path) ?? "");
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
            if (SnapshotMode || _editOnly) return;
            ShellMenu.Sync(Settings.ImageMenu, Environment.ProcessPath!, Loc.T("shell.edit"));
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
            if (!_editOnly)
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
                if (_editOnly) Storage.SaveEditor(Settings);
                else Storage.Save(Settings);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                Log(e);
                if (!_editOnly) Toast.Error(Loc.T("app.saveSettingsFailed", e.Message));
            }
        }

        /// <summary>Windows の終了・サインアウト</summary>
        private static void EndSession()
        {
            CaptureFlow.WaitForSaves();
            if (!_editOnly || _saveTimer is { IsEnabled: true }) Flush();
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
