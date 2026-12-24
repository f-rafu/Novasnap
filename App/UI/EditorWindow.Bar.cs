using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ScreenDataCalc.UI;
using Shapes = System.Windows.Shapes;

namespace Novasnap.UI
{
    // 上の道具の帯と、下の状態欄
    public sealed partial class EditorWindow
    {
        private static readonly (Tool Tool, string Icon, Key Key, string Label)[] ToolList =
        {
            (Tool.Select, Glyphs.Select, Key.V, "tool.select"),
            (Tool.Pen, Glyphs.Pen, Key.P, "tool.pen"),
            (Tool.Marker, Glyphs.Marker, Key.H, "tool.marker"),
            (Tool.Eraser, Glyphs.Eraser, Key.E, "tool.eraser"),
            (Tool.Line, Glyphs.Line, Key.L, "tool.line"),
            (Tool.Arrow, Glyphs.Arrow, Key.A, "tool.arrow"),
            (Tool.Frame, Glyphs.Frame, Key.R, "tool.rect"),
            (Tool.Ellipse, Glyphs.Ellipse, Key.O, "tool.ellipse"),
            (Tool.Box, Glyphs.Box, Key.B, "tool.box"),
            (Tool.Text, Glyphs.Text, Key.T, "tool.text"),
            (Tool.Crop, Glyphs.Crop, Key.C, "tool.crop"),
        };

        /// <summary>書き込みの色の見本（画像の中身の色なので、テーマとは別に固定）</summary>
        private static readonly Color[] Palette =
        {
            Color.FromRgb(0xFF, 0x3B, 0x30), Color.FromRgb(0xFF, 0x95, 0x00), Color.FromRgb(0xFF, 0xCC, 0x00), Color.FromRgb(0x34, 0xC7, 0x59),
            Color.FromRgb(0x0A, 0x84, 0xFF), Color.FromRgb(0xAF, 0x52, 0xDE), Color.FromRgb(0x00, 0x00, 0x00), Color.FromRgb(0xFF, 0xFF, 0xFF),
        };

        private readonly Dictionary<Tool, ToggleButton> _toolButtons = new();
        private readonly List<(Color Color, Shapes.Ellipse Ring)> _swatches = new();
        private readonly DispatcherTimer _messageTimer = new() { Interval = TimeSpan.FromSeconds(4) };

        private Button _undoButton = null!, _redoButton = null!, _deleteButton = null!, _ocrButton = null!;
        private FrameworkElement _colorGroup = null!, _widthGroup = null!, _sizeGroup = null!, _fontGroup = null!;
        private TextBox _hexBox = null!;
        private TextBlock _zoomText = null!, _hint = null!, _message = null!;
        private Color _color;
        private bool _showingColor;

        private UIElement BuildBar()
        {
            var tools = new WrapPanel();
            foreach (var (tool, icon, key, label) in ToolList)
            {
                var b = new ToggleButton
                {
                    Width = 34, Height = 30, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4),
                    ToolTip = $"{Loc.T(label)} ({key})",
                };
                b.SetResourceReference(StyleProperty, "ChipToggle");
                Glyphs.Put(b, icon);
                Ui.AutomationName(b, Loc.T(label));
                b.Click += (_, _) => SetTool(tool);
                _toolButtons[tool] = b;
                tools.Children.Add(b);
            }

            tools.Children.Add(Divider());
            _undoButton = ActionButton(Glyphs.Undo, "editor.undo", "Ctrl+Z", Undo);
            _redoButton = ActionButton(Glyphs.Redo, "editor.redo", "Ctrl+Y", Redo);
            _deleteButton = ActionButton(Glyphs.Trash, "editor.delete", "Delete", DeleteSelected);
            foreach (var b in new[] { _undoButton, _redoButton, _deleteButton }) tools.Children.Add(b);

            tools.Children.Add(Divider());
            _ocrButton = ActionButton(Glyphs.Ocr, "editor.ocr", null, () => _ = ReadTextAsync());
            tools.Children.Add(_ocrButton);
            tools.Children.Add(ActionButton(Glyphs.Copy, "editor.copy", "Ctrl+C", () => _ = CopyAsync()));
            var save = Ui.Btn("", style: "AccentButton", tip: $"{Loc.T("editor.save")} (Ctrl+S)", click: () => Save());
            Glyphs.Put(save, Glyphs.Save, Loc.T("editor.save"));
            Ui.AutomationName(save, Loc.T("editor.save"));
            save.Height = 30;
            save.Margin = new Thickness(0, 0, 0, 4);
            tools.Children.Add(save);

            var panel = new StackPanel { Margin = new Thickness(10, 8, 10, 4) };
            panel.Children.Add(tools);
            panel.Children.Add(BuildStyles());

            var border = new Border { Child = panel, BorderThickness = new Thickness(0, 0, 0, 1) };
            border.SetResourceReference(Border.BackgroundProperty, "Bg1");
            border.SetResourceReference(Border.BorderBrushProperty, "Line");
            return border;
        }

        private static Border Divider()
        {
            var line = new Border { Width = 1, Height = 22, Margin = new Thickness(4, 0, 8, 4) };
            line.SetResourceReference(Border.BackgroundProperty, "Line2");
            return line;
        }

        private static Button ActionButton(string icon, string labelKey, string? gesture, Action act)
        {
            var label = Loc.T(labelKey);
            var b = Ui.Btn("", style: "GhostButton", tip: gesture == null ? label : $"{label} ({gesture})", click: act);
            Glyphs.Put(b, icon);
            Ui.AutomationName(b, label);
            b.Width = 34;
            b.Height = 30;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(0, 0, 4, 4);
            return b;
        }

        // ---- 2 段目: 色・太さ・文字の大きさ・フォント ----

        private UIElement BuildStyles()
        {
            var s = App.Settings;
            _color = Ui.ParseColor(s.EditorColor, Palette[0]);

            var colors = new List<UIElement>();
            foreach (var color in Palette) colors.Add(Swatch(color));
            _hexBox = new TextBox { Width = 82, MaxLength = 7, Margin = new Thickness(4, 0, 0, 0) };
            _hexBox.SetResourceReference(StyleProperty, "NumBox");
            Ui.AutomationName(_hexBox, $"{Loc.T("editor.color")} #RRGGBB");
            _hexBox.TextChanged += (_, _) =>
            {
                if (_showingColor) return;
                var t = _hexBox.Text.Trim().TrimStart('#');
                if (t.Length == 6 && int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
                    SetColor(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v), fromHex: true);
            };
            _hexBox.LostKeyboardFocus += (_, _) => ShowColor();
            _hexBox.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                ShowColor();
                _host.Focus();
                e.Handled = true;
            };
            colors.Add(_hexBox);
            _colorGroup = Group("editor.color", colors.ToArray());
            ShowColor();

            var width = Math.Clamp(Math.Round(s.EditorWidth), 1, 30);
            var widthText = Ui.Text(width.ToString(CultureInfo.CurrentCulture), "Text2", num: true);
            widthText.Width = 22;
            widthText.Margin = new Thickness(6, 0, 0, 0);
            var slider = new Slider
            {
                Minimum = 1, Maximum = 30, Value = width, Width = 100, TickFrequency = 1, IsSnapToTickEnabled = true,
                SmallChange = 1, LargeChange = 4, VerticalAlignment = VerticalAlignment.Center,
            };
            Ui.AutomationName(slider, Loc.T("editor.width"));
            slider.ValueChanged += (_, e) =>
            {
                widthText.Text = e.NewValue.ToString(CultureInfo.CurrentCulture);
                App.Settings.EditorWidth = e.NewValue;
                App.SettingsChanged();
            };
            _widthGroup = Group("editor.width", slider, widthText);

            var size = Math.Clamp(Math.Round(s.EditorFontSize), 10, 96);
            var sizes = new[] { 10, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 64, 72, 96 }.Append((int)size).Distinct().OrderBy(v => v)
                .Select(v => v.ToString(CultureInfo.InvariantCulture)).Select(v => (v, v));
            var sizeBox = Ui.Combo(sizes, size.ToString(CultureInfo.InvariantCulture), v =>
            {
                App.Settings.EditorFontSize = double.Parse(v, CultureInfo.InvariantCulture);
                App.SettingsChanged();
            }, 70);
            Ui.AutomationName(sizeBox, Loc.T("editor.fontSize"));
            _sizeGroup = Group("editor.fontSize", sizeBox);

            var fontBox = Ui.Combo(FontList(), s.EditorFont, v =>
            {
                App.Settings.EditorFont = v;
                App.SettingsChanged();
            }, 160);
            Ui.AutomationName(fontBox, Loc.T("editor.font"));
            _fontGroup = Group("editor.font", fontBox);

            var row = new WrapPanel();
            foreach (var g in new[] { _colorGroup, _widthGroup, _sizeGroup, _fontGroup }) row.Children.Add(g);
            return row;
        }

        private static FrameworkElement Group(string labelKey, params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 4) };
            var label = Ui.Text(Loc.T(labelKey), "Text2", 11.5);
            label.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(label);
            foreach (var item in items) sp.Children.Add(item);
            return sp;
        }

        private UIElement Swatch(Color color)
        {
            var ring = new Shapes.Ellipse { Width = 20, Height = 20, StrokeThickness = 2, Opacity = 0 };
            ring.SetResourceReference(Shapes.Shape.StrokeProperty, "Accent");
            var dot = new Shapes.Ellipse { Width = 14, Height = 14, Fill = Ui.Br(color), StrokeThickness = 1 };
            dot.SetResourceReference(Shapes.Shape.StrokeProperty, "Line2");
            var g = new Grid();
            g.Children.Add(ring);
            g.Children.Add(dot);
            var hex = Hex(color);
            var b = Ui.Btn("", style: "GhostButton", tip: hex, click: () => SetColor(color));
            b.Content = g;
            b.Width = b.Height = b.MinHeight = 22;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(0, 0, 1, 0);
            Ui.AutomationName(b, $"{Loc.T("editor.color")} {hex}");
            _swatches.Add((color, ring));
            return b;
        }

        private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        private void SetColor(Color color, bool fromHex = false)
        {
            _color = color;
            App.Settings.EditorColor = color.ToString(CultureInfo.InvariantCulture);
            App.SettingsChanged();
            ShowColor(!fromHex);
        }

        /// <summary>選んでいる色の印と入力欄（打っている途中の欄は書き換えない）</summary>
        private void ShowColor(bool text = true)
        {
            foreach (var (color, ring) in _swatches) Fade(ring, color == _color ? 1 : 0);
            if (!text) return;
            _showingColor = true;
            _hexBox.Text = Hex(_color);
            _showingColor = false;
        }

        private static void Fade(UIElement e, double to) =>
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)));

        /// <summary>今の道具に関係ない欄は薄くして使えなくする</summary>
        private void EnableStyles()
        {
            bool shape = _tool is Tool.Pen or Tool.Marker or Tool.Line or Tool.Arrow or Tool.Frame or Tool.Ellipse;
            bool text = _tool == Tool.Text;
            foreach (var (group, on) in new[] { (_colorGroup, shape || text || _tool == Tool.Box), (_widthGroup, shape), (_sizeGroup, text), (_fontGroup, text) })
            {
                group.IsEnabled = on;
                Fade(group, on ? 1 : 0.4);
            }
        }

        /// <summary>システムのフォント（その言語での呼び名で）。先頭は「既定」</summary>
        private static List<(string Key, string Label)> FontList()
        {
            var english = XmlLanguage.GetLanguage("en-us");
            var local = english;
            try { local = XmlLanguage.GetLanguage(CultureInfo.CreateSpecificCulture(Loc.Code).Name); }
            catch (ArgumentException) { }
            var list = Fonts.SystemFontFamilies
                .Select(f => (Key: f.Source, Label: f.FamilyNames.TryGetValue(local, out var n) || f.FamilyNames.TryGetValue(english, out n) ? n : f.Source))
                .OrderBy(f => f.Label, StringComparer.CurrentCulture)
                .ToList();
            list.Insert(0, ("", Loc.T("look.fontDefault")));
            return list;
        }

        // ---- 状態欄 ----

        private UIElement BuildStatus()
        {
            var row = new DockPanel { Margin = new Thickness(10, 4, 10, 4) };
            void Left(FrameworkElement e)
            {
                e.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(e, Dock.Left);
                row.Children.Add(e);
            }
            _zoomText = Ui.Text("", "Text2", 11.5, num: true);
            _zoomText.MinWidth = 38;
            Left(_zoomText);
            Left(Ui.Btn(Loc.T("editor.fit"), style: "GhostButton", click: () => { _fit = true; Fit(); }));
            Left(Ui.Btn(Loc.T("editor.actualSize"), style: "GhostButton", click: () => { _fit = false; SetZoom(1); }));

            _message = Ui.Text("", "Text", 11.5);
            _message.MaxWidth = 360;
            _message.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(_message, Dock.Right);
            row.Children.Add(_message);

            _hint = Ui.Text("", "Text3", 11);
            row.Children.Add(_hint);

            _messageTimer.Tick += (_, _) =>
            {
                _messageTimer.Stop();
                Fade(_message, 0);
            };

            var border = new Border { Child = row, BorderThickness = new Thickness(0, 1, 0, 0) };
            border.SetResourceReference(Border.BackgroundProperty, "Bg1");
            border.SetResourceReference(Border.BorderBrushProperty, "Line");
            return border;
        }

        private void ShowHint()
        {
            _hint.Text = Loc.T(_box != null ? "editor.textHint" : _tool == Tool.Crop ? "editor.cropHint" : "editor.hint");
            _hint.ToolTip = _hint.Text;
        }

        /// <summary>結果の一言（数秒で消える）</summary>
        private void Say(string text, bool failed = false)
        {
            _message.Text = text;
            _message.ToolTip = text;
            Ui.Fg(_message, failed ? "Danger" : "Text");
            _message.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            _messageTimer.Stop();
            _messageTimer.Start();
        }
    }
}
