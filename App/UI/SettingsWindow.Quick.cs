using System;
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
            var key = Ui.Note(keys.Length > 0 ? Loc.T("quick.key", KeyText.Show(keys)) : Loc.T("quick.noKey"));
            if (keys.Length == 0) key.SetResourceReference(TextBlock.ForegroundProperty, "Danger");

            var corner = Choice(AppSettings.Corners.Select(c => (Loc.T("corner." + c), S.QuickCorner == c, (Action)(() => { S.QuickCorner = c; Touch(); }))).ToArray());
            var all = QuickActions.All.Concat(S.Commands.Select(c => ToastActions.Command(c.Id))).ToList();

            options.Children.Add(SliderRow(Loc.T("quick.hold"), 200, 1500, S.QuickHoldMs, new AppSettings().QuickHoldMs, v => { S.QuickHoldMs = v; Touch(); }));
            options.Children.Add(Fld(Loc.T("quick.corner"), corner));
            options.Children.Add(IconPicker(Loc.T("quick.items"), all, QuickActions.Defaults, () => S.QuickItems, l => S.QuickItems = l,
                quick: true, _ => true, Loc.T("quick.itemsNote")));
            Enable(options, S.QuickPanel);

            Indented(key).Margin = new Thickness(42, 0, 0, 12);
            Group(Loc.T("quick.group"), enable, key, options);
        }

        private void BuildDropGroup()
        {
            var preview = new DropOverlay(small: true);
            var frame = new Border { Child = preview, Height = 96, BorderThickness = new Thickness(1), MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Left, Width = 340 };
            frame.SetResourceReference(Border.BorderBrushProperty, "Line2");
            var split = new StackPanel();

            void Sync()
            {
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
            preview.Show(true);

            Group(Loc.T("drop.group"), Ui.Note(Loc.T("drop.note")), Fld(Loc.T("drop.style"), style), split, Fld(Loc.T("drop.preview"), frame, top: true));
        }
    }
}
