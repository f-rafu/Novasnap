using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>コマンドのタブ: 撮った後にすること と、自分のコマンド</summary>
    public sealed partial class SettingsWindow
    {
        private void BuildCommand()
        {
            var clipboard = Choice(
                (Loc.T("after.clipImage"), S.CopyToClipboard && S.ClipboardKind != "path", () => { S.CopyToClipboard = true; S.ClipboardKind = "image"; Touch(); }),
                (Loc.T("after.clipPath"), S.CopyToClipboard && S.ClipboardKind == "path", () => { S.CopyToClipboard = true; S.ClipboardKind = "path"; Touch(); }),
                (Loc.T("after.clipNone"), !S.CopyToClipboard, () => { S.CopyToClipboard = false; Touch(); }));
            Group(Loc.T("after.group"),
                Fld(Loc.T("after.clipboard"), clipboard),
                Sw(Loc.T("after.edit"), S.AfterEdit, v => { S.AfterEdit = v; Touch(); }),
                Sw(Loc.T("after.pin"), S.AfterPin, v => { S.AfterPin = v; Touch(); }),
                Sw(Loc.T("after.folder"), S.AfterFolder, v => { S.AfterFolder = v; Touch(); }),
                Ui.Note(Loc.T("after.note")));

            var add = Ui.Btn(Loc.T("command.add"), style: "AccentButton", click: () => AddCommand(new UserCommand()));
            var paint = Ui.Btn(Loc.T("command.addPaint"), click: () => AddCommand(new UserCommand { Name = Loc.T("command.paintName"), Program = "mspaint.exe" }));
            Group(Loc.T("command.group"), Ui.Note(Loc.T("command.help")), Buttons(add, paint));

            var warnings = new Dictionary<string, TextBlock>();
            foreach (var command in S.Commands.ToList()) CommandCard(command, warnings);
            CheckKeys(warnings);
        }

        private void CommandCard(UserCommand c, Dictionary<string, TextBlock> warnings)
        {
            TextBlock title = null!;
            var name = Ui.Box(c.Name, v =>
            {
                c.Name = v;
                title.Text = CommandRunner.NameOf(c);
                Touch();
            });
            var program = Ui.Box(c.Program, v => { c.Program = v; Touch(); });
            var browse = Ui.Btn(Loc.T("command.browse"), Ui.IcFolder, click: () =>
            {
                var d = new OpenFileDialog { Title = Loc.T("dialog.openProgram"), Filter = Loc.T("dialog.programs") + "|*.exe;*.bat;*.cmd;*.com" };
                if (d.ShowDialog(this) == true) program.Text = d.FileName;
            });
            browse.Margin = new Thickness(8, 0, 0, 0);
            var pick = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            pick.Children.Add(browse);
            pick.Children.Add(program);
            var args = Ui.Box(c.Args, v => { c.Args = v; Touch(); });
            Ui.AutomationName(program, Loc.T("command.program"));

            var capture = Choice(UserCommand.Captures.Select(k => (
                Loc.T(k == HotkeyActions.Full ? "command.captureFull" : k == HotkeyActions.Window ? "command.captureWindow" : "command.captureSelect"),
                c.Capture == k,
                (Action)(() => { c.Capture = k; Touch(); }))).ToArray());

            var test = Ui.Btn(Loc.T("command.test"), click: () => TestCommand(c));
            var delete = Ui.Btn(Loc.T("command.delete"), style: "DangerButton", click: () => RemoveCommand(c));

            var card = Group(CommandRunner.NameOf(c),
                Fld(Loc.T("command.name"), name),
                Fld(Loc.T("command.program"), pick),
                Fld(Loc.T("command.args"), args),
                Sw(Loc.T("command.afterCapture"), c.AfterCapture, v => { c.AfterCapture = v; Touch(); }),
                Sw(Loc.T("command.hidden"), c.Hidden, v => { c.Hidden = v; Touch(); }),
                Sw(Loc.T("command.output"), c.CopyOutput, v => { c.CopyOutput = v; Touch(); }),
                KeyRow(c.Hotkey, Loc.T("command.key"), ToastActions.Command(c.Id), warnings, () => CheckKeys(warnings)),
                Fld(Loc.T("command.capture"), capture),
                Buttons(test, delete));
            card.Tag = c.Id;
            title = (TextBlock)((StackPanel)card.Child).Children[0];
        }

        private void AddCommand(UserCommand command)
        {
            command.Normalize();
            S.Commands.Add(command);
            Touch();
            BuildPage();
            // 足した欄まで送って、名前の欄へ
            var card = _body.Children.OfType<Border>().FirstOrDefault(b => b.Tag as string == command.Id);
            if (card == null || _snapshot) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                card.BringIntoView();
                var box = Descendants(card).OfType<TextBox>().FirstOrDefault();
                if (box != null) Keyboard.Focus(box);
            });
        }

        private void RemoveCommand(UserCommand command)
        {
            var answer = MessageBox.Show(this, Loc.T("command.deleteConfirm", CommandRunner.NameOf(command)), "Novasnap", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            S.RemoveCommand(command.Id);
            Touch();
            BuildPage();
            FocusTab();
        }

        /// <summary>見本の画像を渡して動かす</summary>
        private async void TestCommand(UserCommand command)
        {
            if (_snapshot) return;
            var image = Snapshot.SampleImage(640, 360);
            try
            {
                var file = CommandRunner.TempFile(image, "Novasnap_sample");
                await CommandRunner.RunAsync(command, new CommandValues(file, Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file),
                    SampleApp, image.PixelWidth, image.PixelHeight));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
            {
                App.Log(e);
                Toast.Error(Loc.T("command.failed", CommandRunner.NameOf(command), e.Message));
            }
        }
    }
}
