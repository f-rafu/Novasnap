using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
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
            AutoStart.Repair(Environment.ProcessPath!);
            SessionEnding += (_, _) => Flush();
            if (!e.Args.Contains("--tray")) ShowSettings();
        }

        /// <summary>言語と見た目を当て直す（言語で既定のフォントが変わる）</summary>
        public static void ApplyLanguage()
        {
            Loc.Load(Settings.Language, Storage.LangDir);
            Look.Apply(Settings);
            _tray?.Rebuild();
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
            HotkeyHook.Apply(Settings);
            if (_saveTimer == null)
            {
                _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                _saveTimer.Tick += (_, _) => Flush();
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        /// <summary>今すぐ保存</summary>
        public static void Flush()
        {
            _saveTimer?.Stop();
            if (SnapshotMode) return;
            try { Storage.Save(Settings); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Toast.Error(Loc.T("app.saveSettingsFailed", e.Message));
            }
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
            Flush();
            HotkeyHook.Stop();
            _tray?.Dispose();
            _tray = null;
            Current.Shutdown();
        }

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
