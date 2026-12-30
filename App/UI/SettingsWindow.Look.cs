using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>カスタムのタブ（テーマ・アクセント色・背景画像・フォント・タブの場所）</summary>
    public sealed partial class SettingsWindow
    {
        /// <summary>テーマが変わったら敷き直すスライダーの帯</summary>
        private readonly List<Action> _strips = new();
        private static (string Code, List<FontItem> List)? _fonts;

        private sealed record FontItem(string Name, string Label, FontFamily Family);

        private void ApplyLook()
        {
            Look.Apply(S);
            foreach (var s in _strips) s();
            Touch();
        }

        private void BuildLook()
        {
            var defaults = new AppSettings();
            Group(Loc.T("look.theme"), Fld(Loc.T("look.base"), Choice(
                (Loc.T("look.dark"), S.BaseMode != "light", () => { S.BaseMode = "dark"; ApplyLook(); }),
                (Loc.T("look.light"), S.BaseMode == "light", () => { S.BaseMode = "light"; ApplyLook(); }))));

            Group(Loc.T("look.accent"),
                SliderRow(Loc.T("look.hue"), -180, 180, S.AccentHue, defaults.AccentHue, v => { S.AccentHue = v; ApplyLook(); },
                    () => Strip(Enumerable.Range(0, 13).Select(i => Accent(-180 + i * 30, S.AccentSat, S.AccentLight)).ToArray())),
                SliderRow(Loc.T("look.sat"), 0, 100, S.AccentSat, defaults.AccentSat, v => { S.AccentSat = v; ApplyLook(); },
                    () => Strip(Accent(S.AccentHue, 0, S.AccentLight), Accent(S.AccentHue, 100, S.AccentLight))),
                SliderRow(Loc.T("look.lightness"), -20, 20, S.AccentLight, defaults.AccentLight, v => { S.AccentLight = v; ApplyLook(); },
                    () => Strip(Accent(S.AccentHue, S.AccentSat, -20), Accent(S.AccentHue, S.AccentSat, 20))));

            BuildBackdropGroup();

            var sample = new Border { Padding = new Thickness(14, 10, 14, 10), BorderThickness = new Thickness(1), Margin = new Thickness(0, 4, 0, 8) };
            sample.SetResourceReference(Border.CornerRadiusProperty, "RadiusL");
            sample.SetResourceReference(Border.BackgroundProperty, "Bg0");
            sample.SetResourceReference(Border.BorderBrushProperty, "Line");
            var text = Ui.Text(Loc.T("look.sample"), "Text");
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.None;
            text.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
            text.SetResourceReference(TextBlock.FontSizeProperty, "BaseFontSize");
            sample.Child = text;

            Group(Loc.T("look.font"),
                Fld(Loc.T("look.uiFont"), FontCombo(S.UiFont, v => { S.UiFont = v; ApplyLook(); })),
                SizeRow(Loc.T("look.fontSize"), 10, 18, 0.5, S.FontSize, defaults.FontSize, v => { S.FontSize = v; ApplyLook(); }),
                sample);

            Group(Loc.T("look.layout"), Fld(Loc.T("look.nav"), Choice(
                (Loc.T("look.navLeft"), S.NavPosition != "top", () => SetNav("left")),
                (Loc.T("look.navTop"), S.NavPosition == "top", () => SetNav("top")))));
        }

        /// <summary>背景画像と、その上の箱の透け方を合わせる</summary>
        private void Redraw()
        {
            _backdrop.Refresh();
            Look.Surfaces();
        }

        /// <summary>設定画面・簡易パネル・通知の背景の画像と、その不透明度</summary>
        private void BuildBackdropGroup()
        {
            var name = Notes.Of("");
            name.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            var failed = Warning(Loc.T("look.imageFailed"));
            var choose = Ui.Btn(Loc.T("look.imageChoose"), Ui.IcFolder);
            var clear = Ui.Btn(Loc.T("look.imageClear"), style: "GhostButton");
            var opacity = SliderRow(Loc.T("look.imageOpacity"), 0, 100,
                S.PanelImageOpacity, new AppSettings().PanelImageOpacity, v =>
                {
                    S.PanelImageOpacity = v;
                    Redraw();
                    Touch();
                });

            void Sync()
            {
                var path = S.PanelImage;
                bool set = path.Length > 0;
                name.Text = set ? Path.GetFileName(path) : Loc.T("look.imageNone");
                name.ToolTip = set ? path : null;
                failed.Visibility = set && Backdrop.Load(path) == null ? Visibility.Visible : Visibility.Collapsed;
                clear.IsEnabled = set;
                Enable(opacity, set);
                Redraw();
            }

            choose.Click += (_, _) =>
            {
                var d = new OpenFileDialog { Title = Loc.T("dialog.openImage"), Filter = Loc.T("dialog.images") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", AddToRecent = false };
                if (d.ShowDialog(this) != true) return;
                S.PanelImage = d.FileName;
                Touch();
                Sync();
            };
            clear.Click += (_, _) =>
            {
                S.PanelImage = "";
                Touch();
                Sync();
                choose.Focus();   // 解除のボタンは押せなくなるので、隣へ
            };

            Sync();
            Group(Loc.T("look.image"), Notes.Of(Loc.T("look.imageNote")), Buttons(choose, clear), name, failed, opacity);
        }

        /// <summary>タブの場所はすぐ組み直す。見ていた位置と、選んだボタンのフォーカスは残す</summary>
        private void SetNav(string position)
        {
            if (S.NavPosition == position) return;
            S.NavPosition = position;
            Touch();
            Dispatcher.BeginInvoke(() =>
            {
                double offset = _scroll.VerticalOffset;
                Rebuild();
                _scroll.ScrollToVerticalOffset(offset);
                if (_snapshot) return;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    var label = Loc.T(position == "top" ? "look.navTop" : "look.navLeft");
                    var chosen = Descendants(_body).OfType<ToggleButton>().FirstOrDefault(b => b.IsChecked == true && b.Content as string == label);
                    if (chosen != null) Keyboard.Focus(chosen);
                });
            });
        }

        private static Color Accent(int hue, int sat, int light) => ThemeManager.Accent(hue, sat, light, S.BaseMode != "light");

        private static LinearGradientBrush Strip(params Color[] colors)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            for (int i = 0; i < colors.Length; i++) g.GradientStops.Add(new GradientStop(colors[i], i / (double)(colors.Length - 1)));
            return g;
        }

        /// <summary>小数の大きさ（スライダー + 値 + 既定に戻す）</summary>
        private static Grid SizeRow(string label, double min, double max, double step, double value, double def, Action<double> set)
        {
            var s = new Slider
            {
                Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), SmallChange = step, LargeChange = step * 2,
                TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
            };
            Ui.AutomationName(s, label);
            var num = Ui.Text(s.Value.ToString("0.#"), "Text2", 12, num: true);
            num.Width = 52;
            num.TextAlignment = TextAlignment.Right;
            num.Margin = new Thickness(10, 0, 4, 0);
            s.ValueChanged += (_, _) =>
            {
                num.Text = s.Value.ToString("0.#");
                set(s.Value);
            };
            var reset = Ui.IconBtn(Ui.IcReset, Loc.T("common.reset") + " (" + def + ")", () => s.Value = def);
            return Fld(label, SliderGrid(s, num, reset));
        }

        /// <summary>フォントの一覧。先頭は「既定」。名前は表示している言語で</summary>
        private static List<FontItem> FontList()
        {
            if (_fonts is { } cached && cached.Code == Loc.Code) return cached.List;
            var lang = XmlLanguage.GetLanguage(Loc.Code switch
            {
                "ja" => "ja-jp", "zh-CN" => "zh-cn", "zh-TW" => "zh-tw", "ko" => "ko-kr", _ => "en-us",
            });
            var list = new List<FontItem> { new("", Loc.T("look.fontDefault"), Ui.Res<FontFamily>("UiFont")) };
            // 設定には言語で変わらない名前（Source）を入れる
            list.AddRange(Fonts.SystemFontFamilies
                .Select(f => new FontItem(f.Source, f.FamilyNames.TryGetValue(lang, out var n) ? n : f.Source, f))
                .GroupBy(f => f.Name).Select(g => g.First())
                .OrderBy(f => f.Label, StringComparer.CurrentCulture));
            _fonts = (Loc.Code, list);
            return list;
        }

        /// <summary>フォントの欄（名前をそのフォント自身で表示。仮想化。打って探せる）</summary>
        private static ComboBox FontCombo(string current, Action<string> set)
        {
            var list = FontList();
            var c = new ComboBox
            {
                IsEditable = true, IsTextSearchEnabled = true, StaysOpenOnEdit = true, ItemsSource = list, MaxDropDownHeight = 320,
                Width = 260, HorizontalAlignment = HorizontalAlignment.Left,
            };
            TextSearch.SetTextPath(c, nameof(FontItem.Label));
            var template = new FrameworkElementFactory(typeof(TextBlock));
            template.SetBinding(TextBlock.TextProperty, new Binding(nameof(FontItem.Label)));
            template.SetBinding(TextBlock.FontFamilyProperty, new Binding(nameof(FontItem.Family)));
            template.SetValue(TextBlock.FontSizeProperty, 14.0);
            c.ItemTemplate = new DataTemplate { VisualTree = template };

            var name = (current ?? "").Trim();
            var selected = list.FirstOrDefault(f => f.Name == name);
            if (selected != null) c.SelectedItem = selected;
            else c.Text = name;
            c.SelectionChanged += (_, _) => { if (c.SelectedItem is FontItem f) set(f.Name); };
            c.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                var hit = list.FirstOrDefault(f => string.Equals(f.Label, c.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
                if (hit != null) c.SelectedItem = hit;
            };
            // 一覧は見えている分だけ作る（フォントが多くても重くならない）
            c.Loaded += (_, _) =>
            {
                if (c.Template.FindName("PART_Popup", c) is Popup { Child: Border { Child: ScrollViewer sv } })
                    sv.CanContentScroll = true;
            };
            return c;
        }
    }
}
