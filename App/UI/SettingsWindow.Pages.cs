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
    /// <summary>一般（ショートカットを含む）・撮影の各タブ</summary>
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
            BuildUpdate();

            var startup = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            startup.Children.Add(auto);
            startup.Children.Add(Indented(Notes.Of(Loc.T("general.autostartNote"))));
            startup.Children.Add(Indented(failed));

            Group(Loc.T("general.startup"), startup,
                Sw(Loc.T("general.closeToTray"), S.CloseToTray, v => { S.CloseToTray = v; Touch(); }, Loc.T("general.closeToTrayNote")));

            BuildKeys();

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
            language.PreviewMouseWheel += (_, e) =>
            {
                if (language.IsDropDownOpen) return;
                e.Handled = true;   // 欄には渡さず、画面を送る
                _body.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };

            var note = Notes.Of(Loc.T("general.langNote"));
            var open = Ui.Btn(Loc.T("general.openLangDir"), Ui.IcFolder, click: () => Shell.OpenFolder(Storage.LangDir));
            Group(Loc.T("general.language"), Fld(Loc.T("general.language"), language), note, Buttons(open));

            const string site = "https://getsharex.com/", source = "https://github.com/ShareX/ShareX";
            var credit = Wrapped($"{Loc.T("about.sharex")}\n{site}\n{source}");
            credit.Margin = new Thickness(0, 0, 0, 10);
            Group(Loc.T("about.group"), credit,
                Buttons(Ui.Btn(Loc.T("about.open"), click: () => Shell.OpenSite(site)),
                    Ui.Btn(Loc.T("about.source"), click: () => Shell.OpenSite(source))));
        }

        /// <summary>版の表示と更新</summary>
        private void BuildUpdate()
        {
            var version = Ui.Text(Updater.IsRelease || _snapshot ? Updater.Current.ToString(3) : Loc.T("update.dev", Updater.Current.ToString(3)), "Text", 13, num: true);
            version.VerticalAlignment = VerticalAlignment.Center;

            var status = Wrapped("");
            status.Margin = new Thickness(0, 0, 0, 8);
            Button check = null!, install = null!, page = null!;
            void Show(bool busy = false)
            {
                var info = Updater.Available;
                var why = info == null ? null : Updater.Reason(info);
                status.Text = busy ? Loc.T("update.checking") : Updater.State switch
                {
                    UpdateState.Latest => Loc.T("update.latest"),
                    UpdateState.Newer => Loc.T("update.newer", info!.Version.ToString(3)) + (why == null ? "" : "\n" + Loc.T(why)),
                    UpdateState.NotPublished => Loc.T("update.none"),
                    UpdateState.Failed => Loc.T("update.failed", Updater.Error),
                    _ => "",
                };
                status.Visibility = status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                install.Visibility = info != null && why == null ? Visibility.Visible : Visibility.Collapsed;
                // 入れる前に変更点を読める。自分で入れる時は落とす場所にもなる
                page.Visibility = info != null ? Visibility.Visible : Visibility.Collapsed;
                page.Content = Loc.T(why == null ? "update.notes" : "update.page");
                check.IsEnabled = install.IsEnabled = !busy && !Updater.Installing;
            }

            check = Ui.Btn(Loc.T("update.check"), click: async () =>
            {
                Show(busy: true);
                await App.CheckUpdatesAsync();   // 終わるとこの欄は作り直される
            });
            install = Ui.Btn(Loc.T("update.install"), style: "AccentButton", click: async () =>
            {
                if (Updater.Available is not { } info || Updater.Installing) return;
                // 閉じると消えるものを先に確かめる
                if (Application.Current.Windows.OfType<EditorWindow>().Any(e => e.HasUnsaved))
                {
                    MessageBox.Show(this, Loc.T("update.unsaved"), "Novasnap", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                if (PinWindow.AnyOpen && MessageBox.Show(this, Loc.T("update.confirmPins"), "Novasnap", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                    return;
                check.IsEnabled = install.IsEnabled = false;
                status.Visibility = Visibility.Visible;
                status.Text = Loc.T("update.downloading", 0);
                try
                {
                    await Updater.InstallAsync(info, new Progress<int>(p => status.Text = Loc.T("update.downloading", p)));
                    Updater.Restart();
                }
                catch (Exception e)
                {
                    App.Log(e);
                    status.Text = Loc.T("update.installFailed", e.Message);
                    check.IsEnabled = install.IsEnabled = true;
                    page.Content = Loc.T("update.page");   // 手で入れられるように
                }
            });
            page = Ui.Btn(Loc.T("update.page"), click: () => Shell.OpenSite(UpdateRelease.PageUrl));
            Show();

            var auto = Sw(Loc.T("update.auto"), S.CheckUpdates, v => { S.CheckUpdates = v; Touch(); }, Loc.T("update.autoNote"));
            var link = Notes.Link(UpdateRelease.SiteUrl);
            link.Margin = new Thickness(42, 6, 0, 0);   // 注記の字の位置にそろえる
            auto.Children.Add(link);

            Group(Loc.T("update.group"),
                Fld(Loc.T("update.version"), version),
                status,
                Buttons(check, install, page),
                auto);
        }

        /// <summary>版ごとの変更点（新しい順）</summary>
        private void BuildHistory()
        {
            var list = new StackPanel();
            foreach (var version in ReleaseHistory.Versions)
            {
                var head = Ui.Text(version, "Text", 13, bold: true, num: true);
                head.Margin = new Thickness(0, 0, 0, 4);
                list.Children.Add(head);
                foreach (var item in ReleaseHistory.Items(version))
                {
                    // 折り返した行は「・」の右にそろえる
                    var line = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
                    var dot = Ui.Text("・");
                    DockPanel.SetDock(dot, Dock.Left);
                    line.Children.Add(dot);
                    line.Children.Add(Wrapped(item));
                    list.Children.Add(line);
                }
                list.Children.Add(new Border { Height = 8 });
            }
            Group(Loc.T("history.group"), list);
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
        // ショートカット（一般のタブの中）
        // =====================================================================

        private void BuildKeys()
        {
            var warnings = new Dictionary<string, TextBlock>();
            var kids = new List<UIElement>();
            foreach (var action in HotkeyActions.All)
                kids.Add(KeyRow(S.Of(action), Loc.T("keys." + action), action, warnings, () => CheckKeys(warnings)));
            CheckKeys(warnings);
            kids.Add(Notes.Of(Loc.T("keys.swallowNote")));
            kids.Add(Notes.Of(Loc.T("keys.adminNote")));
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
            var (preview, sync) = BarPreview();
            var modes = Choice(Modes.All.Select(m => (Loc.T("mode." + m), S.DefaultMode == m, (Action)(() => { S.DefaultMode = m; Touch(); sync(); }))).ToArray());
            var scope = Choice(
                (Loc.T("capture.fullAll"), S.FullScope != "cursor", () => { S.FullScope = "all"; Touch(); }),
                (Loc.T("capture.fullCursor"), S.FullScope == "cursor", () => { S.FullScope = "cursor"; Touch(); }));
            Group(Loc.T("capture.how"),
                Fld(Loc.T("capture.defaultMode"), modes),
                Sw(Loc.T("capture.remember"), S.RememberMode, v => { S.RememberMode = v; Touch(); sync(); }),
                Sw(Loc.T("capture.snap"), S.SnapRect, v => { S.SnapRect = v; Touch(); sync(); }, Loc.T("capture.snapNote")),
                Fld(Loc.T("capture.fullScope"), scope));

            var items = IconPicker(Loc.T("select.items"), SelectActions.All, SelectActions.All, () => S.SelectItems, list => S.SelectItems = list,
                PanelCatalog.SelectLabel, PanelCatalog.SelectTile, list => list.Count > 0, Loc.T("select.itemsNote"), PanelCatalog.SelectTip);
            Enable(items, S.AfterSelect == AfterSelects.Menu);
            var after = Choice(
                (Loc.T("select.now"), S.AfterSelect == AfterSelects.Now, () => { S.AfterSelect = AfterSelects.Now; Touch(); Enable(items, false); }),
                (Loc.T("select.menu"), S.AfterSelect == AfterSelects.Menu, () => { S.AfterSelect = AfterSelects.Menu; Touch(); Enable(items, true); }));
            var note = Notes.Of(Loc.T("select.note"));
            note.Margin = new Thickness(150, -4, 0, 12);   // 選択肢の列に揃える
            Group(Loc.T("select.group"), Fld(Loc.T("select.how"), after), note, items);

            var position = Choice(new[] { "top", "bottom", "left", "right" }
                .Select(p => (Loc.T("pos." + p), S.BarPosition == p, (Action)(() => { S.BarPosition = p; Touch(); sync(); }))).ToArray());
            Group(Loc.T("panel.group"),
                preview,
                Fld(Loc.T("panel.position"), position),
                IconPicker(Loc.T("panel.items"), BarActions.All, BarActions.Defaults, () => S.BarItems, list => { S.BarItems = list; sync(); },
                    id => PanelCatalog.Label(id, quick: false), id => PanelCatalog.Tile(id, quick: false),
                    list => list.Any(Modes.All.Contains), Loc.T("panel.itemsNote"), PanelCatalog.BarTip),
                Sw(Loc.T("panel.labels"), S.BarLabels, v => { S.BarLabels = v; Touch(); sync(); }),
                Sw(Loc.T("panel.keys"), S.BarKeys, v => { S.BarKeys = v; Touch(); sync(); }),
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
                (Key: Loc.T("guide.selectKey"), Text: Loc.T("guide.select")),
                (Key: Loc.T("guide.arrowsKey"), Text: Loc.T("guide.arrows")),
                (Key: "Enter", Text: Loc.T("guide.enter")),
                (Key: Loc.T("guide.cancelKey"), Text: Loc.T("guide.cancel")),
            });
            Group(Loc.T("guide.group"), guide.Select(g => (UIElement)Fld(g.Key, Wrapped(g.Text), top: true)).ToArray());
        }

        /// <summary>画面を模した枠に、今の設定の上部メニューを置いた見本。sync で作り直す</summary>
        private static (Border Frame, Action Sync) BarPreview()
        {
            var frame = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), IsHitTestVisible = false, Focusable = false };
            frame.SetResourceReference(Border.CornerRadiusProperty, "RadiusL");
            frame.SetResourceReference(Border.BackgroundProperty, "CanvasBg");
            frame.SetResourceReference(Border.BorderBrushProperty, "Line2");
            Ui.AutomationName(frame, Loc.T("panel.preview"));
            void Sync()
            {
                var mode = S.RememberMode ? S.LastMode : S.DefaultMode;
                var bar = BarView.Build((item, b) =>
                {
                    b.Focusable = false;
                    if (b is System.Windows.Controls.Primitives.ToggleButton t) t.IsChecked = item == mode || item == BarActions.Snap && S.SnapRect;
                    if (item == BarActions.Snap && mode != Modes.Rect) b.Opacity = 0.4;
                });
                bool side = S.BarPosition is "left" or "right";
                // 入り切らない時は縮める
                var box = new Viewbox
                {
                    Child = bar, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(10),
                    HorizontalAlignment = S.BarPosition == "left" ? HorizontalAlignment.Left : S.BarPosition == "right" ? HorizontalAlignment.Right : HorizontalAlignment.Center,
                    VerticalAlignment = S.BarPosition == "top" ? VerticalAlignment.Top : S.BarPosition == "bottom" ? VerticalAlignment.Bottom : VerticalAlignment.Center,
                };
                frame.Height = side ? 380 : 100;
                frame.Child = box;
            }
            Sync();
            return (frame, Sync);
        }

        private static TextBlock Wrapped(string text)
        {
            var t = Ui.Text(text);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.None;
            return t;
        }
    }
}
