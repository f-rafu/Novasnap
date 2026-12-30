using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;
using D = System.Drawing;

namespace Novasnap.UI
{
    /// <summary>保存・通知・参考表示の各タブ</summary>
    public sealed partial class SettingsWindow
    {
        /// <summary>例の表示や見本に使うアプリの名前</summary>
        private const string SampleApp = "chrome";

        // =====================================================================
        // 保存
        // =====================================================================

        private void BuildSave()
        {
            var preview = Notes.Of("");
            preview.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            void Preview()
            {
                var now = DateTime.Now;
                var file = SavePaths.FileName(S.NamePattern, now, SampleApp, S.MainFolder) + "." + S.Format;
                preview.Text = Loc.T("save.preview", Path.Combine(SavePaths.Folder(S, now, SampleApp), file));
            }
            void Changed()
            {
                Touch();
                Preview();
            }

            SaveWhere(Changed);
            SaveFolders(Changed, preview);
            SaveFile(Changed);
            Preview();
        }

        private void SaveWhere(Action changed)
        {
            bool setting = false;
            TextBox dir = null!;
            void ShowDir()
            {
                setting = true;
                dir.Text = SavePaths.Root(S);
                setting = false;
            }
            dir = Ui.Box(SavePaths.Root(S), text =>
            {
                if (setting) return;
                var t = text.Trim();
                // 途中まで打った相対パスは当てない（起動した場所の下に保存してしまう）
                if (t.Length > 0 && !Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(t))) return;
                S.SaveDir = t;
                changed();
            });
            dir.LostKeyboardFocus += (_, _) => ShowDir();

            void SetDir(string value)
            {
                S.SaveDir = value;
                ShowDir();
                changed();
            }
            var browse = Ui.Btn(Loc.T("save.browse"), Ui.IcFolder, click: () =>
            {
                var d = new OpenFolderDialog { Title = Loc.T("dialog.pickFolder") };
                var root = SavePaths.Root(S);
                if (Directory.Exists(root)) d.InitialDirectory = root;
                if (d.ShowDialog(this) == true) SetDir(d.FolderName);
            });
            var reset = Ui.Btn(Loc.T("save.default"), click: () => SetDir(""));
            var open = Ui.Btn(Loc.T("save.open"), click: Shell.OpenSaveFolder);

            var field = Fld(Loc.T("save.dir"), dir);
            field.Margin = new Thickness(0, 0, 0, 6);
            var buttons = Buttons(browse, reset, open);
            buttons.Margin = new Thickness(150, 0, 0, 4);

            Group(Loc.T("save.where"),
                Sw(Loc.T("save.auto"), S.AutoSave, v => { S.AutoSave = v; Touch(); }, Loc.T("save.autoNote")),
                field, buttons);
        }

        private void SaveFolders(Action changed, TextBlock preview)
        {
            var today = DateTime.Now;
            var formats = new List<string> { "yyyy-MM", "yyyyMM", "yyyy_MM", "yyyy年MM月" };
            if (!formats.Contains(S.MonthFormat)) formats.Add(S.MonthFormat);   // 設定ファイルに手で書いた形
            var monthFormat = Ui.Combo(formats.Select(f => (f, SavePaths.Month(f, today))), S.MonthFormat,
                v => { S.MonthFormat = v; changed(); }, 200);
            monthFormat.HorizontalAlignment = HorizontalAlignment.Left;

            var main = Ui.Box(S.MainFolder, v =>
            {
                S.MainFolder = string.IsNullOrWhiteSpace(v) ? "Main" : v;
                changed();
            });
            main.Width = 200;
            main.HorizontalAlignment = HorizontalAlignment.Left;
            main.LostKeyboardFocus += (_, _) => main.Text = S.MainFolder;

            var order = Choice(
                (Loc.T("save.orderMonthApp"), S.FolderOrder != "app-month", () => { S.FolderOrder = "month-app"; changed(); }),
                (Loc.T("save.orderAppMonth"), S.FolderOrder == "app-month", () => { S.FolderOrder = "app-month"; changed(); }));
            var appName = Choice(
                (Loc.T("save.appTitle"), S.AppNameFrom != "process", () => { S.AppNameFrom = "title"; changed(); }),
                (Loc.T("save.appProcess"), S.AppNameFrom == "process", () => { S.AppNameFrom = "process"; changed(); }));

            void Sync()
            {
                monthFormat.IsEnabled = S.MonthFolder;
                Enable(order, S.MonthFolder && S.AppFolder);
            }
            Sync();

            preview.Margin = new Thickness(0, 4, 0, 8);
            Group(Loc.T("save.folders"),
                Sw(Loc.T("save.month"), S.MonthFolder, v => { S.MonthFolder = v; Sync(); changed(); }),
                Fld(Loc.T("save.monthFormat"), monthFormat),
                Sw(Loc.T("save.app"), S.AppFolder, v => { S.AppFolder = v; Sync(); changed(); }, Loc.T("save.appNote")),
                Fld(Loc.T("save.main"), main),
                Fld(Loc.T("save.order"), order),
                Fld(Loc.T("save.appName"), appName),
                preview);
        }

        private void SaveFile(Action changed)
        {
            var quality = SliderRow(Loc.T("save.quality"), 30, 100, S.JpegQuality, new AppSettings().JpegQuality,
                v => { S.JpegQuality = v; Touch(); });
            Enable(quality, S.Format == "jpg");

            var format = Choice(new[] { "png", "jpg", "bmp" }.Select(f => (f.ToUpperInvariant(), S.Format == f, (Action)(() =>
            {
                S.Format = f;
                Enable(quality, f == "jpg");
                changed();
            }))).ToArray());

            var name = Ui.Box(S.NamePattern, v =>
            {
                S.NamePattern = string.IsNullOrWhiteSpace(v) ? new AppSettings().NamePattern : v;
                changed();
            });

            Group(Loc.T("save.file"),
                Fld(Loc.T("save.format"), format),
                quality,
                Fld(Loc.T("save.name"), name),
                TokenTable(name));
        }

        /// <summary>ファイル名に使える記号（<see cref="SavePaths.FileName"/> が置き換えるもの全部）と、意味の文字のキー</summary>
        private static readonly (string Token, string Key)[] NameTokens =
        {
            ("{date}", "save.token.date"), ("{time}", "save.token.time"), ("{yyyy}", "save.token.year"),
            ("{MM}", "save.token.month"), ("{dd}", "save.token.day"), ("{HH}", "save.token.hour"),
            ("{mm}", "save.token.minute"), ("{ss}", "save.token.second"), ("{app}", "save.token.app"),
        };

        /// <summary>記号の説明の表。行を押すと、ファイル名の欄のカーソルの位置に記号が入る</summary>
        private StackPanel TokenTable(TextBox name)
        {
            const string RowTag = "name-token";
            var now = DateTime.Now;
            var table = new StackPanel { Margin = new Thickness(150, -4, 0, 4) };

            // 欄を一度も触っていない時は、末尾に足す
            bool touched = false;
            name.GotKeyboardFocus += (_, _) => touched = true;
            // 空にした欄を既定に戻すのは、欄と表の外に出た時（戻してから記号が入ると、空から組み立てられない）
            void Restore(object _, KeyboardFocusChangedEventArgs e)
            {
                if (e.NewFocus is FrameworkElement { Tag: RowTag }) return;
                name.Text = S.NamePattern;
            }
            name.LostKeyboardFocus += Restore;
            table.LostKeyboardFocus += Restore;

            static Grid Cells(TextBlock token, TextBlock meaning, TextBlock example)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                meaning.TextWrapping = TextWrapping.Wrap;
                meaning.TextTrimming = TextTrimming.None;
                meaning.Margin = new Thickness(0, 0, 8, 0);
                g.Children.Add(token);
                Grid.SetColumn(meaning, 1);
                g.Children.Add(meaning);
                Grid.SetColumn(example, 2);
                g.Children.Add(example);
                return g;
            }

            table.Children.Add(Notes.Of(Loc.T("save.nameNote")));
            var head = Cells(Ui.Text(Loc.T("save.tokenCol"), "Text3", 11), Ui.Text(Loc.T("save.meaningCol"), "Text3", 11), Ui.Text(Loc.T("save.exampleCol"), "Text3", 11));
            head.Margin = new Thickness(9, 0, 9, 3);   // 行の枠と余白の分
            table.Children.Add(head);

            foreach (var (token, key) in NameTokens)
            {
                var meaning = Loc.T(key);
                var example = SavePaths.FileName(token, now, SampleApp, S.MainFolder);
                var row = new Button
                {
                    Content = Cells(Ui.Text(token, "Text", 12, num: true), Ui.Text(meaning, "Text", 12), Ui.Text(example, "Text2", 12, num: true)),
                    Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 0, 3), Tag = RowTag,
                };
                row.SetResourceReference(StyleProperty, "RowButton");
                Ui.AutomationName(row, $"{token} {meaning} {example}");
                row.Click += (_, _) =>
                {
                    if (!touched) name.Select(name.Text.Length, 0);
                    touched = true;
                    name.SelectedText = token;
                    name.Select(name.SelectionStart + token.Length, 0);
                };
                table.Children.Add(row);
            }
            table.Children.Add(Notes.Of(Loc.T("save.nameRules")));
            return table;
        }

        // =====================================================================
        // 通知
        // =====================================================================

        private void BuildToast()
        {
            Border sound = null!;
            var monitor = Choice(
                (Loc.T("notify.monitorCapture"), S.ToastMonitor != "primary", () => { S.ToastMonitor = "capture"; Touch(); }),
                (Loc.T("notify.monitorPrimary"), S.ToastMonitor == "primary", () => { S.ToastMonitor = "primary"; Touch(); }));
            var defaults = new AppSettings();

            Group(Loc.T("notify.group"),
                Sw(Loc.T("notify.enable"), S.Toast, v => { S.Toast = v; Touch(); Enable(sound, v); }),
                Fld(Loc.T("notify.position"), CornerPicker(), top: true),
                SliderRow(Loc.T("notify.margin"), 0, 200, S.ToastMargin, defaults.ToastMargin, v => { S.ToastMargin = v; Touch(); }),
                SliderRow(Loc.T("notify.seconds"), 0, 60, S.ToastSeconds, defaults.ToastSeconds, v => { S.ToastSeconds = v; Touch(); }),
                Notes.Of(Loc.T("notify.secondsNote")),
                Sw(Loc.T("notify.capture"), S.ToastCapture, v => { S.ToastCapture = v; Touch(); }),
                Fld(Loc.T("notify.monitor"), monitor),
                Buttons(Ui.Btn(Loc.T("notify.test"), click: TestToast)));

            var layout = Choice(new[] { ("side", "notify.layoutSide"), ("big", "notify.layoutBig"), ("text", "notify.layoutText") }
                .Select(l => (Loc.T(l.Item2), S.ToastLayout == l.Item1, (Action)(() => { S.ToastLayout = l.Item1; Touch(); }))).ToArray());
            Group(Loc.T("notify.look"),
                Fld(Loc.T("notify.layout"), layout),
                SliderRow(Loc.T("notify.width"), 280, 640, S.ToastWidth, defaults.ToastWidth, v => { S.ToastWidth = v; Touch(); }),
                SliderRow(Loc.T("notify.opacity"), 40, 100, S.ToastOpacity, defaults.ToastOpacity, v => { S.ToastOpacity = v; Touch(); }),
                Sw(Loc.T("notify.showName"), S.ToastShowName, v => { S.ToastShowName = v; Touch(); }),
                Sw(Loc.T("notify.showFolder"), S.ToastShowFolder, v => { S.ToastShowFolder = v; Touch(); }),
                Sw(Loc.T("notify.showSize"), S.ToastShowSize, v => { S.ToastShowSize = v; Touch(); }),
                Buttons(Ui.Btn(Loc.T("notify.test"), click: TestToast)));

            var commands = S.Commands.Select(c => (ToastActions.Command(c.Id), CommandRunner.NameOf(c))).ToList();
            var clicks = ToastActions.Clicks.Select(id => (id, Loc.T("action." + id))).Concat(commands).ToList();
            ComboBox Click(string value, Action<string> set)
            {
                var combo = Ui.Combo(clicks, value, v => { set(v); Touch(); }, 230);
                combo.HorizontalAlignment = HorizontalAlignment.Left;
                return combo;
            }
            Group(Loc.T("notify.actions"),
                IconPicker(Loc.T("notify.buttons"), ToastActions.Buttons.Concat(S.Commands.Select(c => ToastActions.Command(c.Id))).ToList(), ToastActions.DefaultButtons,
                    () => S.ToastButtons, list => S.ToastButtons = list, PanelCatalog.ToastLabel, PanelCatalog.ToastTile, _ => true, Loc.T("notify.buttonsNote"), PanelCatalog.ToastTip),
                Fld(Loc.T("notify.click"), Click(S.ToastClick, v => S.ToastClick = v)),
                Fld(Loc.T("notify.rightClick"), Click(S.ToastRightClick, v => S.ToastRightClick = v)),
                Fld(Loc.T("notify.middleClick"), Click(S.ToastMiddleClick, v => S.ToastMiddleClick = v)),
                Notes.Of(Loc.T("notify.note")),
                Buttons(Ui.Btn(Loc.T("notify.test"), click: TestToast)));
            sound = SoundGroup();
            Enable(sound, S.Toast);
        }

        /// <summary>通知の音。音の選択・音量・試しに出す。自分の音声ファイルの欄は custom の時だけ出す</summary>
        private Border SoundGroup()
        {
            var fileName = Notes.Of("");
            fileName.Margin = new Thickness(150, 0, 0, 8);
            fileName.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            var failed = Warning();
            failed.Margin = new Thickness(150, 0, 0, 8);
            var choose = Ui.Btn(Loc.T("sound.choose"), Ui.IcFolder);
            var test = Ui.Btn(Loc.T("notify.test"), click: TestToast);
            var volume = SliderRow(Loc.T("sound.volume"), 0, 100, S.NotifySoundVolume, new AppSettings().NotifySoundVolume,
                v => { S.NotifySoundVolume = v; Touch(); });

            void Sync()
            {
                bool custom = S.NotifySound == Sounds.Custom;
                var file = S.NotifySoundFile;
                choose.Visibility = fileName.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
                fileName.Text = file.Length == 0 ? Loc.T("sound.noFile") : Path.GetFileName(file);
                fileName.ToolTip = file.Length == 0 ? null : file;
                var error = Sound.Error;
                failed.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
                failed.Text = error == null ? ""
                    : error.Missing ? Loc.T("sound.missing", error.Detail!)
                    : error.Detail == null ? Loc.T("sound.unsupported")
                    : Loc.T("sound.failed", error.Detail);
                Enable(volume, S.NotifySound != Sounds.None);
            }

            // Windows に入っていない音は出さない
            var ids = Sounds.All.Where(id => !Sounds.Media.Contains(id) || id == S.NotifySound || File.Exists(Sound.MediaPath(id)));
            var kind = Ui.Combo(ids.Select(id => (id, Sounds.Media.Contains(id) ? Path.GetFileNameWithoutExtension(id) : Loc.T("sound." + id))),
                S.NotifySound, v =>
                {
                    S.NotifySound = v;
                    Touch();
                    Sync();
                    // 選んだ音をその場で聞かせる（自分のファイルは、選んでいなければ鳴らさない）
                    if (!_snapshot && (v != Sounds.Custom || File.Exists(S.NotifySoundFile))) Sound.Play();
                }, 230);   // 一番狭い窓でも欠けない幅
            kind.HorizontalAlignment = HorizontalAlignment.Left;

            choose.Click += (_, _) =>
            {
                var d = new OpenFileDialog { Title = Loc.T("dialog.openSound"), Filter = Loc.T("dialog.sounds") + "|*.wav;*.mp3;*.m4a;*.wma" };
                var dir = Path.GetDirectoryName(S.NotifySoundFile);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) d.InitialDirectory = dir;
                if (d.ShowDialog(this) != true) return;
                S.NotifySoundFile = d.FileName;
                Touch();
                if (!_snapshot)
                {
                    _ = Sound.Prepare(S, reload: true);   // 同じ名前で中身を変えたファイルも読み直す
                    Sound.Play();
                }
                Sync();
            };

            var buttons = Buttons(test, choose);
            buttons.Margin = new Thickness(150, 0, 0, 0);
            _soundSync = Sync;
            Sync();
            return Group(Loc.T("sound.group"), Fld(Loc.T("sound.kind"), kind), volume, buttons, fileName, failed);
        }

        /// <summary>画面を模した四角の四隅と上下の中央から、通知を出す場所を選ぶ</summary>
        private static Grid CornerPicker()
        {
            var g = new Grid { Width = 180, Height = 90, HorizontalAlignment = HorizontalAlignment.Left };
            var screen = new Border { BorderThickness = new Thickness(1) };
            screen.SetResourceReference(Border.CornerRadiusProperty, "RadiusL");
            screen.SetResourceReference(Border.BackgroundProperty, "Bg0");
            screen.SetResourceReference(Border.BorderBrushProperty, "Line2");
            g.Children.Add(screen);

            var all = new List<ToggleButton>();
            foreach (var (pos, x, y) in new[]
            {
                ("tl", HorizontalAlignment.Left, VerticalAlignment.Top), ("tc", HorizontalAlignment.Center, VerticalAlignment.Top), ("tr", HorizontalAlignment.Right, VerticalAlignment.Top),
                ("bl", HorizontalAlignment.Left, VerticalAlignment.Bottom), ("bc", HorizontalAlignment.Center, VerticalAlignment.Bottom), ("br", HorizontalAlignment.Right, VerticalAlignment.Bottom),
            })
            {
                var mark = new Border { Width = 22, Height = 10, CornerRadius = new CornerRadius(2) };
                var b = new ToggleButton
                {
                    Content = mark, IsChecked = S.ToastPosition == pos, Width = 40, Height = 28, Padding = new Thickness(0),
                    Margin = new Thickness(6), HorizontalAlignment = x, VerticalAlignment = y, ToolTip = Loc.T("pos." + pos),
                };
                b.SetResourceReference(StyleProperty, "ChipToggle");
                mark.SetBinding(Border.BackgroundProperty, new Binding(nameof(ToggleButton.Foreground)) { Source = b });
                Ui.AutomationName(b, Loc.T("pos." + pos));
                b.Click += (_, _) =>
                {
                    foreach (var o in all) o.IsChecked = ReferenceEquals(o, b);
                    S.ToastPosition = pos;
                    Touch();
                };
                all.Add(b);
                g.Children.Add(b);
            }
            return g;
        }

        private static void TestToast()
        {
            var now = DateTime.Now;
            var name = SavePaths.FileName(S.NamePattern, now, SampleApp, S.MainFolder);
            var path = Path.Combine(SavePaths.Folder(S, now, SampleApp), name + "." + S.Format);
            Toast.Show(new ToastInfo(Snapshot.SampleImage(640, 360), path, name, SavePaths.Root(S), SampleApp, D.Rectangle.Empty)
            {
                Copied = true,
                Sample = true,
            });
        }

        // =====================================================================
        // 参考表示
        // =====================================================================

        private void BuildPin()
        {
            Group(Loc.T("pinset.group"),
                SliderRow(Loc.T("pinset.opacity"), 20, 100, S.PinOpacity, new AppSettings().PinOpacity, v => { S.PinOpacity = v; PinWindow.ApplyOpacity(); Touch(); }),
                Sw(Loc.T("pinset.border"), S.PinBorder, v => { S.PinBorder = v; PinWindow.ApplyBorder(); Touch(); }),
                Sw(Loc.T("pin.topmost"), S.PinTopmost, v => { S.PinTopmost = v; PinWindow.ApplyTopmost(); Touch(); }),
                Sw(Loc.T("pin.crisp"), S.PinCrisp, v => { S.PinCrisp = v; PinWindow.ApplyCrisp(); Touch(); }, Loc.T("pinset.crispNote")),
                Sw(Loc.T("pin.turnMode"), S.PinTurn, v => { S.PinTurn = v; PinWindow.ApplyTurning(); Touch(); }, Loc.T("pinset.turnNote")),
                Notes.Of(Loc.T("pinset.help")));

            Group(Loc.T("pinset.open"), Buttons(
                Ui.Btn(Loc.T("pinset.fromClipboard"), Ui.IcCopy, click: PinWindow.OpenClipboard),
                Ui.Btn(Loc.T("pinset.fromFile"), Ui.IcFolder, click: PinWindow.OpenFile),
                Ui.Btn(Loc.T("pin.closeAll"), Ui.IcClose, click: PinWindow.CloseAll)));
        }
    }
}
