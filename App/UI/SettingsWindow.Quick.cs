using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>簡易パネルのタブ: 長押しで出すパネルと、画像のドラッグ＆ドロップ</summary>
    public sealed partial class SettingsWindow
    {
        private void BuildQuick()
        {
            BuildQuickPanelGroup();
            BuildDropGroup();
        }

        private void BuildQuickPanelGroup()
        {
            var options = new StackPanel();
            var enable = Sw(Loc.T("quick.enable"), S.QuickPanel, v =>
            {
                S.QuickPanel = v;
                Touch();
                Enable(options, v);
            }, Loc.T("quick.enableNote"));
            var keys = S.HotkeyCapture.Keys;
            var key = Notes.Of(keys.Length > 0 ? Loc.T("quick.key", KeyText.Show(keys)) : Loc.T("quick.noKey"));
            if (keys.Length == 0) key.SetResourceReference(TextBlock.ForegroundProperty, "Danger");

            var corner = Choice(AppSettings.Corners.Select(c => (Loc.T("corner." + c), S.QuickCorner == c, (Action)(() => { S.QuickCorner = c; Touch(); }))).ToArray());
            var all = QuickActions.All.Concat(S.Commands.Select(c => ToastActions.Command(c.Id))).ToList();

            options.Children.Add(SecondsRow(Loc.T("quick.hold"), 200, 1500, S.QuickHoldMs, new AppSettings().QuickHoldMs, v => { S.QuickHoldMs = v; Touch(); }));
            options.Children.Add(Fld(Loc.T("quick.corner"), corner));
            options.Children.Add(IconPicker(Loc.T("quick.items"), all, QuickActions.Defaults, () => S.QuickItems, l => S.QuickItems = l,
                id => PanelCatalog.Label(id, quick: true), id => PanelCatalog.Tile(id, quick: true), _ => true, Loc.T("quick.itemsNote"), PanelCatalog.QuickTip));
            Enable(options, S.QuickPanel);

            Indented(key).Margin = new Thickness(42, 0, 0, 12);
            Group(Loc.T("quick.group"), enable, key, options);
        }

        /// <summary>ミリ秒の値を秒（小数）で変える行。スライダーは 0.1 秒刻み、欄には 0.01 秒まで打てる</summary>
        private static Grid SecondsRow(string label, int min, int max, int value, int def, Action<int> set)
        {
            static string Show(int ms) => (ms / 1000.0).ToString("0.0#", CultureInfo.InvariantCulture);
            int current = Math.Clamp(value, min, max);
            var s = new Slider { Minimum = min / 1000.0, Maximum = max / 1000.0, Value = current / 1000.0, SmallChange = 0.1, LargeChange = 0.2, VerticalAlignment = VerticalAlignment.Center };
            Ui.AutomationName(s, label);
            var box = Ui.Box(Show(current), _ => { }, num: true);
            box.Width = 52;
            box.HorizontalContentAlignment = HorizontalAlignment.Right;
            box.Margin = new Thickness(10, 0, 4, 0);
            Ui.AutomationName(box, label);

            bool syncing = false;
            void Put(int ms)
            {
                if (ms == current) return;
                current = ms;
                set(ms);
            }
            s.ValueChanged += (_, _) =>
            {
                if (syncing) return;
                // つまみは 0.1 秒の位置に止める
                int ms = Math.Clamp((int)Math.Round(s.Value * 10) * 100, min, max);
                syncing = true;
                s.Value = ms / 1000.0;
                box.Text = Show(ms);
                syncing = false;
                Put(ms);
            };
            box.TextChanged += (_, _) =>
            {
                // 打っている途中の範囲外の値（"0." など）は当てない
                if (syncing || !double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)) return;
                int ms = (int)Math.Round(seconds * 1000);
                if (ms < min || ms > max) return;
                syncing = true;
                s.Value = ms / 1000.0;
                syncing = false;
                Put(ms);
            };
            box.LostKeyboardFocus += (_, _) =>
            {
                syncing = true;
                box.Text = Show(current);
                syncing = false;
            };
            var reset = Ui.IconBtn(Ui.IcReset, Loc.T("common.reset") + " (" + Show(def) + ")", () =>
            {
                syncing = true;
                s.Value = def / 1000.0;
                box.Text = Show(def);
                syncing = false;
                Put(def);
            });
            return Fld(label, SliderGrid(s, box, reset));
        }

        private void BuildDropGroup()
        {
            var preview = new DropOverlay(small: true);
            var frame = new Border { Child = preview, BorderThickness = new Thickness(1), MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Left, Width = 340 };
            frame.SetResourceReference(Border.BorderBrushProperty, "Line2");
            var split = new StackPanel();

            // 上下に分ける時は、2 段が潰れない高さにする
            void Size() => frame.Height = S.DropSplit == "tb" ? 140 : 96;
            void Sync()
            {
                Size();
                preview.Show(false);
                preview.Show(true);
                Enable(split, S.DropStyle == "split");
                Touch();
            }

            var style = Choice(
                (Loc.T("drop.styleSplit"), S.DropStyle == "split", () => { S.DropStyle = "split"; Sync(); }),
                (Loc.T("drop.styleAsk"), S.DropStyle == "ask", () => { S.DropStyle = "ask"; Sync(); }));
            split.Children.Add(Fld(Loc.T("drop.split"), Choice(
                (Loc.T("drop.lr"), S.DropSplit == "lr", () => { S.DropSplit = "lr"; Sync(); }),
                (Loc.T("drop.tb"), S.DropSplit == "tb", () => { S.DropSplit = "tb"; Sync(); }))));
            split.Children.Add(Fld(Loc.T("drop.first"), Choice(
                (Loc.T("pin.edit"), S.DropFirst == "edit", () => { S.DropFirst = "edit"; Sync(); }),
                (Loc.T("bar.pin"), S.DropFirst == "pin", () => { S.DropFirst = "pin"; Sync(); }))));
            split.Children.Add(SliderRow(Loc.T("drop.ratio"), 20, 80, S.DropRatio, new AppSettings().DropRatio, v => { S.DropRatio = v; Sync(); }));
            Enable(split, S.DropStyle == "split");
            Size();
            preview.Show(true);

            Group(Loc.T("drop.group"), Notes.Of(Loc.T("drop.note")), Fld(Loc.T("drop.style"), style), split, Fld(Loc.T("drop.preview"), frame, top: true));
        }
    }
}
