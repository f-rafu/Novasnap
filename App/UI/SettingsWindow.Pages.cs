using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;
using AutoStart = AnyTranslate.Sys.AutoStart;

namespace Novasnap.UI
{
    /// <summary>一般・ショートカット・撮影の各タブ</summary>
    public sealed partial class SettingsWindow
    {
        // =====================================================================
        // 一般
        // =====================================================================

        private void BuildGeneral()
        {
            var failed = Warning();
            failed.Visibility = Visibility.Collapsed;
            CheckBox auto = null!;
            bool reverting = false;
            auto = Ui.Switch(Loc.T("general.autostart"), AutoStart.Enabled, on =>
            {
                if (reverting || _snapshot) return;
                try
                {
                    AutoStart.Set(on, Environment.ProcessPath!);
                    failed.Visibility = Visibility.Collapsed;
                }
                catch (Exception e)
                {
                    App.Log(e);
                    failed.Text = Loc.T("general.autostartFailed", e.Message);
                    failed.Visibility = Visibility.Visible;
                    reverting = true;
                    auto.IsChecked = !on;
                    reverting = false;
                }
            });
            var startup = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            startup.Children.Add(auto);
            startup.Children.Add(Indented(Ui.Note(Loc.T("general.autostartNote"))));
            startup.Children.Add(Indented(failed));

            Group(Loc.T("general.startup"), startup,
                Sw(Loc.T("general.closeToTray"), S.CloseToTray, v => { S.CloseToTray = v; Touch(); }, Loc.T("general.closeToTrayNote")));

            var items = new List<(string Key, string Label)> { ("auto", Loc.T("general.langAuto")) };
            items.AddRange(Loc.Available(Storage.LangDir).Select(l => (l.Code, l.Name)));
            ComboBox language = null!;
            language = Ui.Combo(items, S.Language, v =>
            {
                S.Language = v;
                Touch();
                // この欄の出来事の最中に欄を作り直さない
                Dispatcher.BeginInvoke(() =>
                {
                    App.ApplyLanguage();
                    Rebuild();
                    FocusLanguage();
                });
            }, 260);
            language.HorizontalAlignment = HorizontalAlignment.Left;
            language.Tag = "language";

            var note = Ui.Note(Loc.T("general.langNote"));
            var open = Ui.Btn(Loc.T("general.openLangDir"), Ui.IcFolder, click: () => Shell.OpenFolder(Storage.LangDir));
            Group(Loc.T("general.language"), Fld(Loc.T("general.language"), language), note, Buttons(open));
        }

        /// <summary>言語を変えて組み直した後、言語の欄に戻る</summary>
        private void FocusLanguage()
        {
            if (_snapshot) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                var combo = Descendants(_body).OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "language");
                if (combo != null) Keyboard.Focus(combo);
            });
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                yield return child;
                foreach (var d in Descendants(child)) yield return d;
            }
        }

        // =====================================================================
        // ショートカット
        // =====================================================================

        private void BuildKeys()
        {
            var warnings = new Dictionary<string, TextBlock>();
            void Check()
            {
                foreach (var (action, warning) in warnings)
                {
                    var same = HotkeyActions.All.Where(o => o != action && SameKeys(S.Of(o).Keys, S.Of(action).Keys))
                        .Select(o => Loc.T("keys.duplicate", Loc.T("keys." + o))).ToList();
                    warning.Text = string.Join(Environment.NewLine, same);
                    warning.Visibility = same.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }

            var kids = new List<UIElement>();
            foreach (var action in HotkeyActions.All) kids.Add(KeyRow(action, warnings, Check));
            Check();
            kids.Add(Ui.Note(Loc.T("keys.swallowNote")));
            kids.Add(Ui.Note(Loc.T("keys.adminNote")));
            if (!_snapshot && !HotkeyHook.Running) kids.Add(Warning(Loc.T("keys.hookFailed")));
            Group(Loc.T("keys.group"), kids.ToArray());
        }

        private static bool SameKeys(string a, string b) =>
            KeySpec.TryParse(a, out var m1, out var v1) && KeySpec.TryParse(b, out var m2, out var v2) && m1 == m2 && v1 == v2;

        private static Grid KeyRow(string action, Dictionary<string, TextBlock> warnings, Action check)
        {
            var hotkey = S.Of(action);
            var title = Loc.T("keys." + action);

            Button clear = null!;
            KeyBox box = null!;
            void Set(string keys)
            {
                hotkey.Keys = keys;
                clear.IsEnabled = keys.Length > 0;
                Ui.AutomationName(box, title + ": " + KeyText.Show(keys));
                Touch();
                check();
            }
            box = new KeyBox(hotkey.Keys, Set) { Width = 220 };
            Ui.AutomationName(box, title + ": " + KeyText.Show(hotkey.Keys));
            clear = Ui.Btn(Loc.T("keys.clear"), style: "GhostButton", click: () =>
            {
                box.Spec = "";
                box.Focus();   // 解除のボタンは押せなくなるので、欄に戻す
                Set("");
            });
            clear.IsEnabled = hotkey.Keys.Length > 0;
            Ui.AutomationName(clear, title + ": " + Loc.T("keys.clear"));

            var right = new StackPanel();
            var line = Ui.Row(box, clear);
            line.Margin = new Thickness(0, 0, 0, 6);
            right.Children.Add(line);
            var swallow = Ui.Switch(Loc.T("keys.swallow"), hotkey.Swallow, v => { hotkey.Swallow = v; Touch(); });
            swallow.HorizontalAlignment = HorizontalAlignment.Left;
            Ui.AutomationName(swallow, title + ": " + Loc.T("keys.swallow"));
            right.Children.Add(swallow);
            var warning = Warning();
            warning.Margin = new Thickness(0, 4, 0, 0);
            warnings[action] = warning;
            right.Children.Add(warning);

            var row = Fld(title, right, top: true);
            row.Margin = new Thickness(0, 0, 0, 14);
            return row;
        }

        // =====================================================================
        // 撮影
        // =====================================================================

        private void BuildCapture()
        {
            var modes = Choice(Modes.All.Select(m => (Loc.T("mode." + m), S.DefaultMode == m, (Action)(() => { S.DefaultMode = m; Touch(); }))).ToArray());
            var scope = Choice(
                (Loc.T("capture.fullAll"), S.FullScope != "cursor", () => { S.FullScope = "all"; Touch(); }),
                (Loc.T("capture.fullCursor"), S.FullScope == "cursor", () => { S.FullScope = "cursor"; Touch(); }));
            Group(Loc.T("capture.how"),
                Fld(Loc.T("capture.defaultMode"), modes),
                Sw(Loc.T("capture.remember"), S.RememberMode, v => { S.RememberMode = v; Touch(); }),
                Sw(Loc.T("capture.clipboard"), S.CopyToClipboard, v => { S.CopyToClipboard = v; Touch(); }),
                Fld(Loc.T("capture.fullScope"), scope));

            SoundGroup();

            var position = Choice(new[] { "top", "bottom", "left", "right" }
                .Select(p => (Loc.T("pos." + p), S.BarPosition == p, (Action)(() => { S.BarPosition = p; Touch(); }))).ToArray());
            Group(Loc.T("panel.group"),
                Fld(Loc.T("panel.position"), position),
                Fld(Loc.T("panel.modes"), ModeList(), top: true),
                Sw(Loc.T("panel.labels"), S.BarLabels, v => { S.BarLabels = v; Touch(); }),
                Sw(Loc.T("panel.delay"), S.BarDelay, v => { S.BarDelay = v; Touch(); }),
                Sw(Loc.T("panel.pin"), S.BarPin, v => { S.BarPin = v; Touch(); }),
                Sw(Loc.T("panel.guides"), S.ShowGuides, v => { S.ShowGuides = v; Touch(); }),
                Sw(Loc.T("panel.size"), S.ShowSize, v => { S.ShowSize = v; Touch(); }),
                Sw(Loc.T("panel.magnifier"), S.ShowMagnifier, v => { S.ShowMagnifier = v; Touch(); }),
                SliderRow(Loc.T("panel.dim"), 0, 80, S.DimPercent, new AppSettings().DimPercent, v => { S.DimPercent = v; Touch(); }));
        }

        /// <summary>撮影の効果音。音の選択・音量・試しに鳴らす。自分の音声ファイルの欄は custom の時だけ出す</summary>
        private void SoundGroup()
        {
            var fileName = Ui.Note("");
            fileName.Margin = new Thickness(150, 0, 0, 8);
            fileName.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            var choose = Ui.Btn(Loc.T("sound.choose"), Ui.IcFolder);
            var test = Ui.Btn(Loc.T("sound.test"), click: () => Sound.Play(S));
            var volume = SliderRow(Loc.T("sound.volume"), 0, 100, S.CaptureSoundVolume, new AppSettings().CaptureSoundVolume,
                v => { S.CaptureSoundVolume = v; Touch(); });

            void Sync()
            {
                bool custom = S.CaptureSound == Sounds.Custom;
                choose.Visibility = fileName.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
                fileName.Text = S.CaptureSoundFile.Length == 0 ? Loc.T("sound.noFile")
                    : File.Exists(S.CaptureSoundFile) ? Path.GetFileName(S.CaptureSoundFile)
                    : Loc.T("sound.missing", Path.GetFileName(S.CaptureSoundFile));
                fileName.ToolTip = S.CaptureSoundFile.Length == 0 ? null : S.CaptureSoundFile;
                Enable(volume, S.CaptureSound != Sounds.None);
                test.IsEnabled = S.CaptureSound != Sounds.None;
            }

            var kind = Ui.Combo(Sounds.All.Select(id => (id, Loc.T("sound." + id))), S.CaptureSound, v =>
            {
                S.CaptureSound = v;
                Touch();
                Sync();
                Sound.Play(S);
            }, 260);
            kind.HorizontalAlignment = HorizontalAlignment.Left;

            choose.Click += (_, _) =>
            {
                var d = new OpenFileDialog { Title = Loc.T("dialog.openSound"), Filter = Loc.T("dialog.sounds") + "|*.wav;*.mp3;*.m4a;*.wma" };
                var dir = Path.GetDirectoryName(S.CaptureSoundFile);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) d.InitialDirectory = dir;
                if (d.ShowDialog(this) != true) return;
                S.CaptureSoundFile = d.FileName;
                Touch();
                Sync();
                Sound.Play(S);
            };

            var buttons = Buttons(test, choose);
            buttons.Margin = new Thickness(150, 0, 0, 0);
            Sync();
            Group(Loc.T("sound.group"), Fld(Loc.T("sound.kind"), kind), volume, buttons, fileName);
        }

        /// <summary>パネルに出す撮り方の一覧。出すものが BarModes の順で先に、出さないものは下に並ぶ</summary>
        private StackPanel ModeList()
        {
            var box = new StackPanel();
            var rows = new StackPanel();
            box.Children.Add(rows);
            var note = Ui.Note(Loc.T("panel.modesNote"));
            box.Children.Add(note);

            // focus: 組み直した後に戻る撮り方。part: 0 = スイッチ / -1 = 上へ / 1 = 下へ
            void Fill(string? focus = null, int part = 0)
            {
                rows.Children.Clear();
                var shown = S.BarModes;
                foreach (var mode in shown.Concat(Modes.All.Except(shown)).ToList())
                {
                    int i = shown.IndexOf(mode);
                    var name = Loc.T("mode." + mode);

                    CheckBox sw = null!;
                    sw = Ui.Switch(name, i >= 0, on =>
                    {
                        var list = S.BarModes.ToList();
                        if (on == list.Contains(mode)) return;
                        if (!on && list.Count == 1)
                        {
                            sw.IsChecked = true;   // 最後の 1 つは切れない
                            Ui.Shake(sw);
                            return;
                        }
                        if (on) list.Add(mode); else list.Remove(mode);
                        S.BarModes = list;
                        Touch();
                        Dispatcher.BeginInvoke(() => Fill(mode, 0));
                    });
                    sw.HorizontalAlignment = HorizontalAlignment.Left;

                    void Move(int d)
                    {
                        var list = S.BarModes.ToList();
                        int from = list.IndexOf(mode), to = from + d;
                        if (from < 0 || to < 0 || to >= list.Count) return;
                        (list[from], list[to]) = (list[to], list[from]);
                        S.BarModes = list;
                        Touch();
                        Dispatcher.BeginInvoke(() => Fill(mode, d));
                    }
                    var up = Ui.IconBtn(Ui.IcUp, Loc.T("common.up"), () => Move(-1));
                    var down = Ui.IconBtn(Ui.IcDown, Loc.T("common.down"), () => Move(1));
                    up.IsEnabled = i > 0;
                    down.IsEnabled = i >= 0 && i < shown.Count - 1;
                    Ui.AutomationName(up, name + ": " + Loc.T("common.up"));
                    Ui.AutomationName(down, name + ": " + Loc.T("common.down"));

                    var g = new Grid { Margin = new Thickness(0, 0, 0, 4), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.Children.Add(sw);
                    Grid.SetColumn(up, 1);
                    g.Children.Add(up);
                    Grid.SetColumn(down, 2);
                    g.Children.Add(down);
                    rows.Children.Add(g);

                    if (mode != focus) continue;
                    // 端まで動かして矢印が押せなくなったら、反対の矢印へ
                    Control target = part switch
                    {
                        < 0 => up.IsEnabled ? up : down,
                        > 0 => down.IsEnabled ? down : up,
                        _ => sw,
                    };
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(target));
                }
            }
            Fill();
            return box;
        }
    }
}
