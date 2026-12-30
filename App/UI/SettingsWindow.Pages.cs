using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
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

            var menuFailed = Warning();
            menuFailed.Visibility = Visibility.Collapsed;
            var menu = Sw(Loc.T("general.imageMenu"), S.ImageMenu, on =>
            {
                S.ImageMenu = on;
                Touch();
                try
                {
                    App.SyncImageMenu();
                    menuFailed.Visibility = Visibility.Collapsed;
                }
                catch (Exception e)
                {
                    App.Log(e);
                    menuFailed.Text = Loc.T("general.imageMenuFailed", e.Message);
                    menuFailed.Visibility = Visibility.Visible;
                }
            }, Loc.T("general.imageMenuNote"));
            menu.Children.Add(Indented(menuFailed));
            Group(Loc.T("general.explorer"), menu);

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

            const string site = "https://getsharex.com/", source = "https://github.com/ShareX/ShareX";
            var credit = Wrapped($"{Loc.T("about.sharex")}\n{site}\n{source}");
            credit.Margin = new Thickness(0, 0, 0, 10);
            Group(Loc.T("about.group"), credit,
                Buttons(Ui.Btn(Loc.T("about.open"), click: () => Shell.OpenSite(site)),
                    Ui.Btn(Loc.T("about.source"), click: () => Shell.OpenSite(source))));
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
            var kids = new List<UIElement>();
            foreach (var action in HotkeyActions.All)
                kids.Add(KeyRow(S.Of(action), Loc.T("keys." + action), action, warnings, () => CheckKeys(warnings)));
            CheckKeys(warnings);
            kids.Add(Ui.Note(Loc.T("keys.swallowNote")));
            kids.Add(Ui.Note(Loc.T("keys.adminNote")));
            if (!_snapshot && !HotkeyHook.Running) kids.Add(Warning(Loc.T("keys.hookFailed")));
            Group(Loc.T("keys.group"), kids.ToArray());
        }

        private static bool SameKeys(string a, string b) =>
            KeySpec.TryParse(a, out var m1, out var v1) && KeySpec.TryParse(b, out var m2, out var v2) && m1 == m2 && v1 == v2;

        /// <summary>割り当てのあるキー（撮影の動作と、コマンド）</summary>
        private static IEnumerable<(string Action, string Label, string Keys)> Bindings() =>
            HotkeyActions.All.Select(a => (a, Loc.T("keys." + a), S.Of(a).Keys))
                .Concat(S.Commands.Select(c => (ToastActions.Command(c.Id), CommandRunner.NameOf(c), c.Hotkey.Keys)));

        /// <summary>同じキーがある欄に、相手の名前を出す</summary>
        private static void CheckKeys(Dictionary<string, TextBlock> warnings)
        {
            var all = Bindings().ToList();
            foreach (var (action, warning) in warnings)
            {
                var mine = all.FirstOrDefault(b => b.Action == action).Keys ?? "";
                var same = all.Where(o => o.Action != action && SameKeys(o.Keys, mine)).Select(o => Loc.T("keys.duplicate", o.Label)).ToList();
                warning.Text = string.Join(Environment.NewLine, same);
                warning.Visibility = same.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static Grid KeyRow(Hotkey hotkey, string title, string action, Dictionary<string, TextBlock> warnings, Action check)
        {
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
                Sw(Loc.T("capture.snap"), S.SnapRect, v => { S.SnapRect = v; Touch(); }, Loc.T("capture.snapNote")),
                Fld(Loc.T("capture.fullScope"), scope));

            var position = Choice(new[] { "top", "bottom", "left", "right" }
                .Select(p => (Loc.T("pos." + p), S.BarPosition == p, (Action)(() => { S.BarPosition = p; Touch(); }))).ToArray());
            Group(Loc.T("panel.group"),
                Fld(Loc.T("panel.position"), position),
                IconPicker(Loc.T("panel.items"), BarActions.All, BarActions.Defaults, () => S.BarItems, list => S.BarItems = list,
                    quick: false, list => list.Any(Modes.All.Contains), Loc.T("panel.itemsNote")),
                Sw(Loc.T("panel.labels"), S.BarLabels, v => { S.BarLabels = v; Touch(); }),
                Sw(Loc.T("panel.keys"), S.BarKeys, v => { S.BarKeys = v; Touch(); }),
                Sw(Loc.T("panel.guides"), S.ShowGuides, v => { S.ShowGuides = v; Touch(); }),
                Sw(Loc.T("panel.size"), S.ShowSize, v => { S.ShowSize = v; Touch(); }),
                Sw(Loc.T("panel.magnifier"), S.ShowMagnifier, v => { S.ShowMagnifier = v; Touch(); }),
                SliderRow(Loc.T("panel.dim"), 0, 80, S.DimPercent, new AppSettings().DimPercent, v => { S.DimPercent = v; Touch(); }));

            // 撮影画面には説明を出さないので、操作はここで読めるようにする
            var guide = Modes.All.Select(m => (Key: Loc.T("mode." + m), Text: Loc.T("guide." + m))).Concat(new[]
            {
                (Key: Loc.T("guide.numbersKey"), Text: Loc.T("guide.numbers")),
                (Key: "S", Text: Loc.T("guide.snap")),
                (Key: "P", Text: Loc.T("guide.pin")),
                (Key: "Shift", Text: Loc.T("guide.shift")),
                (Key: "H", Text: Loc.T("guide.hide")),
                (Key: Loc.T("guide.arrowsKey"), Text: Loc.T("guide.arrows")),
                (Key: "Enter", Text: Loc.T("guide.enter")),
                (Key: Loc.T("guide.cancelKey"), Text: Loc.T("guide.cancel")),
            });
            Group(Loc.T("guide.group"), guide.Select(g => (UIElement)Fld(g.Key, Wrapped(g.Text))).ToArray());
        }

        private static TextBlock Wrapped(string text)
        {
            var t = Ui.Text(text);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.None;
            return t;
        }

        /// <summary>
        /// 出し入れと並べ替えの一覧（通知のボタン）。出すものが get の順で先に、出さないものは下に並ぶ。
        /// min は残さないといけない数
        /// </summary>
        private static StackPanel OrderList(IReadOnlyList<(string Id, string Label)> all, Func<List<string>> get, Action<List<string>> set, int min, string help)
        {
            var box = new StackPanel();
            var rows = new StackPanel();
            box.Children.Add(rows);
            box.Children.Add(Ui.Note(help));

            // focus: 組み直した後に戻る項目。part: 0 = スイッチ / -1 = 上へ / 1 = 下へ
            void Fill(string? focus = null, int part = 0)
            {
                rows.Children.Clear();
                var shown = get();
                foreach (var id in shown.Concat(all.Select(a => a.Id).Except(shown)).ToList())
                {
                    int i = shown.IndexOf(id);
                    var name = all.FirstOrDefault(a => a.Id == id).Label;
                    if (name == null) continue;

                    CheckBox sw = null!;
                    sw = Ui.Switch(name, i >= 0, on =>
                    {
                        var list = get().ToList();
                        if (on == list.Contains(id)) return;
                        if (!on && list.Count <= min)
                        {
                            sw.IsChecked = true;   // これ以上は減らせない
                            Ui.Shake(sw);
                            return;
                        }
                        if (on) list.Add(id); else list.Remove(id);
                        set(list);
                        Touch();
                        Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => Fill(id, 0)));
                    });
                    sw.HorizontalAlignment = HorizontalAlignment.Left;

                    void Move(int d)
                    {
                        var list = get().ToList();
                        int from = list.IndexOf(id), to = from + d;
                        if (from < 0 || to < 0 || to >= list.Count) return;
                        (list[from], list[to]) = (list[to], list[from]);
                        set(list);
                        Touch();
                        Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => Fill(id, d)));
                    }
                    var up = Ui.IconBtn(Ui.IcUp, Loc.T("common.up"), () => Move(-1));
                    var down = Ui.IconBtn(Ui.IcDown, Loc.T("common.down"), () => Move(1));
                    up.IsEnabled = i > 0;
                    down.IsEnabled = i >= 0 && i < shown.Count - 1;
                    Ui.AutomationName(up, name + ": " + Loc.T("common.up"));
                    Ui.AutomationName(down, name + ": " + Loc.T("common.down"));

                    var g = new Grid { Margin = new Thickness(0, 0, 0, 4), Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.Children.Add(sw);
                    Grid.SetColumn(up, 1);
                    g.Children.Add(up);
                    Grid.SetColumn(down, 2);
                    g.Children.Add(down);
                    rows.Children.Add(g);

                    if (id != focus) continue;
                    // 端まで動かして矢印が押せなくなったら、反対の矢印へ
                    Control target = part switch
                    {
                        < 0 => up.IsEnabled ? up : down,
                        > 0 => down.IsEnabled ? down : up,
                        _ => sw,
                    };
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Keyboard.Focus(target)));
                }
            }
            Fill();
            return box;
        }
    }
}
