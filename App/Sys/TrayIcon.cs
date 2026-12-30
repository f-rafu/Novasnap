using System;
using System.Drawing;
using Novasnap.Model;
using Novasnap.UI;
using WF = System.Windows.Forms;

namespace Novasnap.Sys
{
    /// <summary>通知領域のアイコン。左クリックで設定画面、右クリックでメニュー</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly WF.NotifyIcon _icon;

        public TrayIcon()
        {
            Icon ico;
            try { ico = AnyTranslate.Sys.AppIcon.Load(WF.SystemInformation.SmallIconSize.Width); }
            catch { ico = SystemIcons.Application; }
            _icon = new WF.NotifyIcon { Icon = ico, Text = "Novasnap", Visible = true };
            _icon.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) App.ShowSettings(); };
            Rebuild();
        }

        /// <summary>メニューを作り直す（言語が変わった時）</summary>
        public void Rebuild()
        {
            var menu = new WF.ContextMenuStrip();
            void Add(string key, Action act) => menu.Items.Add(Loc.T(key), null, (_, _) => act());
            void Sep() => menu.Items.Add(new WF.ToolStripSeparator());
            // メニューが画面から消えてから撮る
            async void Later(string action)
            {
                await System.Threading.Tasks.Task.Delay(250);
                await CaptureFlow.Start(action);
            }

            // 新しい版がある時だけ、一番上に出す
            if (Updater.Available is { } info)
            {
                menu.Items.Add(Loc.T("update.tray", info.Version.ToString(3)), null, (_, _) => App.ShowSettings("general"));
                Sep();
            }
            Add("tray.capture", () => Later(HotkeyActions.Capture));
            Add("tray.full", () => Later(HotkeyActions.Full));
            Sep();
            Add("tray.pin", () => Later(HotkeyActions.Pin));
            Add("tray.pinClipboard", PinWindow.OpenClipboard);
            Add("tray.pinCloseAll", PinWindow.CloseAll);
            Sep();
            Add("tray.openFolder", Shell.OpenSaveFolder);
            Add("tray.settings", () => App.ShowSettings());
            Add("tray.quit", App.Quit);

            var old = _icon.ContextMenuStrip;
            _icon.ContextMenuStrip = menu;
            old?.Dispose();
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
