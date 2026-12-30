using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>コマンドのタブ: 撮った後の流れ（図） と、自分のコマンド</summary>
    public sealed partial class SettingsWindow
    {
        /// <summary>欄を開いているコマンド</summary>
        private readonly HashSet<string> _openCommands = new();

        private void BuildCommand()
        {
            var flow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var clipboard = new ContentControl { Focusable = false };
            // コマンドごとの「撮った後に自動で実行」のスイッチ
            var autoRun = new Dictionary<string, CheckBox>();

            void Clipboard() => clipboard.Content = Choice(
                (Loc.T("after.clipImage"), S.CopyToClipboard && S.ClipboardKind != "path", () => { S.CopyToClipboard = true; S.ClipboardKind = "image"; Touch(); Flow(); }),
                (Loc.T("after.clipPath"), S.CopyToClipboard && S.ClipboardKind == "path", () => { S.CopyToClipboard = true; S.ClipboardKind = "path"; Touch(); Flow(); }),
                (Loc.T("after.clipNone"), !S.CopyToClipboard, () => { S.CopyToClipboard = false; Touch(); Flow(); }));

            // focus: 組み直した後にフォーカスを戻す段
            void Flow(int focus = -1)
            {
                flow.Children.Clear();
                var nodes = new List<ToggleButton>();
                void Node(FrameworkElement icon, string title, string state, bool on, Action? click, string tip)
                {
                    // 折り返しても矢印が次の段に付いて行くように、矢印と段をひとまとめにする
                    var step = new StackPanel { Orientation = Orientation.Horizontal };
                    if (nodes.Count > 0)
                    {
                        var next = Glyphs.Make(Glyphs.Next, 10);
                        next.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text3");
                        next.Margin = new Thickness(3, 0, 3, 4);
                        step.Children.Add(next);
                    }
                    var node = FlowNode(icon, title, state, on);
                    node.ToolTip = tip;
                    Ui.AutomationName(node, $"{title}: {state}");
                    if (click == null) (node.IsHitTestVisible, node.Focusable) = (false, false);   // 切り替えられない段
                    else node.Click += (_, _) =>
                    {
                        node.IsChecked = on;   // 見た目は組み直しで合わせる
                        click();
                    };
                    nodes.Add(node);
                    step.Children.Add(node);
                    flow.Children.Add(step);
                }
                string OnOff(bool on) => Loc.T(on ? "flow.on" : "flow.off");
                void Flip(Action change)
                {
                    int at = nodes.FindIndex(n => n.IsKeyboardFocusWithin);
                    change();
                    Touch();
                    Dispatcher.BeginInvoke(new Action(() => Flow(at)));
                }

                Node(Glyphs.Make(Glyphs.Camera, 20), Loc.T("flow.capture"), Loc.T("flow.start"), true, null, Loc.T("flow.capture"));
                Node(Glyphs.Make(Glyphs.Save, 20), Loc.T("flow.save"), OnOff(S.AutoSave), S.AutoSave, () => Flip(() => S.AutoSave = !S.AutoSave), Loc.T("save.auto"));
                Node(Glyphs.Make(Glyphs.Clipboard, 20), Loc.T("flow.clip"),
                    !S.CopyToClipboard ? Loc.T("flow.off") : Loc.T(S.ClipboardKind == "path" ? "after.clipPath" : "after.clipImage"), S.CopyToClipboard,
                    () => Flip(() => { S.CopyToClipboard = !S.CopyToClipboard; Clipboard(); }), Loc.T("after.clipboard"));
                Node(Glyphs.Make(Glyphs.Bell, 20), Loc.T("flow.toast"), OnOff(S.Toast), S.Toast, () => Flip(() => S.Toast = !S.Toast), Loc.T("notify.enable"));
                Node(Glyphs.Make(Glyphs.Pen, 20), Loc.T("flow.edit"), OnOff(S.AfterEdit), S.AfterEdit, () => Flip(() => S.AfterEdit = !S.AfterEdit), Loc.T("after.edit"));
                Node(Glyphs.Make(Glyphs.Pin, 20), Loc.T("flow.pin"), OnOff(S.AfterPin), S.AfterPin, () => Flip(() => S.AfterPin = !S.AfterPin), Loc.T("after.pin"));
                Node(Glyphs.Make(Glyphs.Folder, 20), Loc.T("flow.folder"), OnOff(S.AfterFolder), S.AfterFolder, () => Flip(() => S.AfterFolder = !S.AfterFolder), Loc.T("after.folder"));
                // コマンドは、オフにした後でも戻せるように全部並べる
                foreach (var c in S.Commands)
                    Node(PanelCatalog.Icon(ToastActions.Command(c.Id), 20), CommandRunner.NameOf(c), c.AfterCapture ? Loc.T("command.auto") : Loc.T("flow.off"), c.AfterCapture,
                        // 下の欄のスイッチを切り替えて、設定と表示をまとめて合わせる
                        () => Flip(() => { if (autoRun.TryGetValue(c.Id, out var sw)) sw.IsChecked = !c.AfterCapture; }), Loc.T("command.afterCapture"));

                if (focus >= 0 && focus < nodes.Count)
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Keyboard.Focus(nodes[focus])));
            }

            Clipboard();
            Flow();
            Group(Loc.T("after.group"), flow, Notes.Of(Loc.T("after.note")), Fld(Loc.T("after.clipboard"), clipboard));

            var add = Ui.Btn(Loc.T("command.add"), style: "AccentButton", click: () => AddCommand(new UserCommand()));
            var paint = Ui.Btn(Loc.T("command.addPaint"), click: () => AddCommand(new UserCommand { Name = Loc.T("command.paintName"), Program = "mspaint.exe" }));
            Group(Loc.T("command.group"), Notes.Of(Loc.T("command.help")), Buttons(add, paint));

            var warnings = new Dictionary<string, TextBlock>();
            foreach (var command in S.Commands.ToList()) CommandCard(command, warnings, () => Flow(), autoRun);
            CheckKeys(warnings);
        }

        /// <summary>流れの 1 段（アイコン・名前・状態）。オンの段は縁に色が付き、オフは薄い</summary>
        private static ToggleButton FlowNode(FrameworkElement icon, string title, string state, bool on)
        {
            var panel = new StackPanel();
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(icon);
            var name = new TextBlock { Text = title, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
            panel.Children.Add(name);
            panel.Children.Add(new TextBlock { Text = state, FontSize = 9.5, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
            var node = new ToggleButton { Content = panel, IsChecked = on, Width = 68, Height = 68, Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 4), Opacity = on ? 1 : 0.55 };
            node.SetResourceReference(StyleProperty, "ChipToggle");
            return node;
        }

        /// <summary>そのコマンドの欄を開いて、そこまで送る</summary>
        private void OpenCommand(string id)
        {
            _openCommands.Add(id);
            BuildPage();
            var card = _body.Children.OfType<Border>().FirstOrDefault(b => b.Tag as string == id);
            if (card == null || _snapshot) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                card.BringIntoView();
                var box = Descendants(card).OfType<TextBox>().FirstOrDefault();
                if (box != null) Keyboard.Focus(box);
            });
        }

        private void CommandCard(UserCommand c, Dictionary<string, TextBlock> warnings, Action flow, Dictionary<string, CheckBox> autoRun)
        {
            TextBlock title = null!;
            var summary = new WrapPanel();
            void Sync()
            {
                Summary(summary, c);
                flow();
            }
            var name = Ui.Box(c.Name, v =>
            {
                c.Name = v;
                title.Text = CommandRunner.NameOf(c);
                Touch();
                Sync();
            });
            var program = Ui.Box(c.Program, v => { c.Program = v; Touch(); Sync(); });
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
                CaptureName(k),
                c.Capture == k,
                (Action)(() => { c.Capture = k; Touch(); Sync(); }))).ToArray());

            var after = Sw(Loc.T("command.afterCapture"), c.AfterCapture, v => { c.AfterCapture = v; Touch(); Sync(); });
            autoRun[c.Id] = (CheckBox)after.Children[0];

            var test = Ui.Btn(Loc.T("command.test"), click: () => TestCommand(c));
            var delete = Ui.Btn(Loc.T("command.delete"), style: "DangerButton", click: () => RemoveCommand(c));

            var details = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var row in new UIElement[]
            {
                Fld(Loc.T("command.name"), name),
                Fld(Loc.T("command.program"), pick),
                Fld(Loc.T("command.args"), args),
                after,
                Sw(Loc.T("command.hidden"), c.Hidden, v => { c.Hidden = v; Touch(); Sync(); }),
                Sw(Loc.T("command.output"), c.CopyOutput, v => { c.CopyOutput = v; Touch(); Sync(); }),
                KeyRow(c.Hotkey, Loc.T("command.key"), ToastActions.Command(c.Id), warnings, () => { CheckKeys(warnings); Summary(summary, c); }),
                Fld(Loc.T("command.capture"), capture),
                Buttons(test, delete),
            }) details.Children.Add(row);

            // 同じキーの注意が見えるように、重なっている時は開いておく
            if (Bindings().Any(b => b.Action != ToastActions.Command(c.Id) && SameKeys(b.Keys, c.Hotkey.Keys))) _openCommands.Add(c.Id);
            var toggle = new Button { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6) };
            toggle.SetResourceReference(StyleProperty, "GhostButton");
            void Open(bool open)
            {
                details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                var arrow = Ui.Icon(open ? "\uE70E" : "\uE70D", 10);
                line.Children.Add(arrow);
                line.Children.Add(new TextBlock { Text = Loc.T("command.details"), Margin = new Thickness(6, 0, 0, 0) });
                toggle.Content = line;
                Ui.AutomationName(toggle, CommandRunner.NameOf(c) + ": " + Loc.T("command.details"));
            }
            toggle.Click += (_, _) =>
            {
                bool open = !_openCommands.Remove(c.Id);
                if (open) _openCommands.Add(c.Id);
                Open(open);
                if (open) Ui.FadeIn(details);
            };
            Open(_openCommands.Contains(c.Id));

            Summary(summary, c);
            var card = Group(CommandRunner.NameOf(c), summary, toggle, details);
            card.Tag = c.Id;
            title = (TextBlock)((StackPanel)card.Child).Children[0];
        }

        private static string CaptureName(string capture) =>
            Loc.T(capture == HotkeyActions.Full ? "command.captureFull" : capture == HotkeyActions.Window ? "command.captureWindow" : "command.captureSelect");

        /// <summary>コマンドの流れ: 撮る範囲 → プログラム → 出力。横に、キーと自動実行の印</summary>
        private static void Summary(WrapPanel panel, UserCommand c)
        {
            panel.Children.Clear();
            void Chip(FrameworkElement? icon, string text, bool accent = false)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                if (icon != null)
                {
                    icon.Margin = new Thickness(0, 0, 6, 0);
                    line.Children.Add(icon);
                }
                line.Children.Add(new TextBlock { Text = text, FontSize = 11.5, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                var chip = new Border { Child = line, Padding = new Thickness(9, 5, 9, 5), BorderThickness = new Thickness(1), CornerRadius = Ui.Radius("RadiusPill"), Margin = new Thickness(0, 0, 0, 4) };
                chip.SetResourceReference(Border.BackgroundProperty, accent ? "AccentSoft" : "Bg2");
                chip.SetResourceReference(Border.BorderBrushProperty, accent ? "AccentEdge" : "Line2");
                panel.Children.Add(chip);
            }
            void Next()
            {
                var next = Glyphs.Make(Glyphs.Next, 12);
                next.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text3");
                next.Margin = new Thickness(6, 0, 6, 4);
                panel.Children.Add(next);
            }

            var mode = c.Capture == HotkeyActions.Full ? Modes.Full : c.Capture == HotkeyActions.Window ? Modes.Window : Modes.Rect;
            Chip(Glyphs.Make(Glyphs.OfMode(mode), 14), CaptureName(c.Capture));
            Next();
            var program = c.Program.Trim().Trim('"');
            Chip(PanelCatalog.Icon(ToastActions.Command(c.Id), 16), program.Length > 0 ? Path.GetFileName(program) : Loc.T("command.program"));
            Next();
            if (c.CopyOutput) Chip(Glyphs.Make(Glyphs.Clipboard, 14), Loc.T("command.flowCopy"));
            else Chip(c.Hidden ? Glyphs.Make(Glyphs.Hide, 14) : Glyphs.Make(Glyphs.Window, 14), Loc.T(c.Hidden ? "command.flowHidden" : "command.flowOpen"));

            if (c.Hotkey.Keys.Length > 0)
            {
                var gap = new Border { Width = 12 };
                panel.Children.Add(gap);
                Chip(null, KeyText.Show(c.Hotkey.Keys));
            }
            if (c.AfterCapture)
            {
                panel.Children.Add(new Border { Width = 6 });
                Chip(null, Loc.T("command.auto"), accent: true);
            }
        }

        private void AddCommand(UserCommand command)
        {
            command.Normalize();
            S.Commands.Add(command);
            Touch();
            // 足した欄を開いて、そこまで送り、名前の欄へ
            OpenCommand(command.Id);
        }

        private void RemoveCommand(UserCommand command)
        {
            var answer = MessageBox.Show(this, Loc.T("command.deleteConfirm", CommandRunner.NameOf(command)), "Novasnap", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            S.RemoveCommand(command.Id);
            _openCommands.Remove(command.Id);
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
