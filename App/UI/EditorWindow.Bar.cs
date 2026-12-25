using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    // 上の道具の帯（下の段は Style）と、下の状態欄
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
            (Tool.Balloon, Glyphs.Balloon, Key.S, "tool.balloon"),
            (Tool.Step, Glyphs.Step, Key.N, "tool.step"),
            (Tool.Pixelate, Glyphs.Pixelate, Key.M, "tool.mosaic"),
            (Tool.Blur, Glyphs.Blur, Key.U, "tool.blur"),
            (Tool.Wipe, Glyphs.Wipe, Key.W, "tool.wipe"),
            (Tool.Crop, Glyphs.Crop, Key.C, "tool.crop"),
        };

        private readonly Dictionary<Tool, ToggleButton> _toolButtons = new();
        /// <summary>ペン・図形・テキスト・隠すの枠（使っている分類は縁の色が変わる）</summary>
        private readonly Dictionary<Category, Border> _frames = new();
        private readonly DispatcherTimer _messageTimer = new() { Interval = TimeSpan.FromSeconds(4) };

        private Button _undoButton = null!, _redoButton = null!, _deleteButton = null!, _ocrButton = null!;
        private TextBlock _zoomText = null!, _hint = null!, _message = null!;

        private UIElement BuildBar()
        {
            // まとまりごとに折り返す。区切り線はまとまりの後ろに付ける（行の頭に来ないように）
            var tools = new WrapPanel();
            tools.Children.Add(Cluster(ToolButton(Tool.Select), ToolButton(Tool.Crop), Divider()));
            tools.Children.Add(ToolGroup(Category.Pen, Loc.T("group.pen"), Tool.Pen, Tool.Marker, Tool.Eraser));
            tools.Children.Add(ToolGroup(Category.Shape, Loc.T("group.shape"), Tool.Line, Tool.Arrow, Tool.Frame, Tool.Ellipse, Tool.Box));
            tools.Children.Add(ToolGroup(Category.Text, Loc.T("group.text"), Tool.Text, Tool.Balloon, Tool.Step));
            // 最後の枠の後ろの区切り線（枠の外のボタンと同じ高さに）
            var line = Divider();
            line.VerticalAlignment = VerticalAlignment.Bottom;
            line.Margin = new Thickness(0, 0, 7, 12);
            var hide = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            hide.Children.Add(ToolGroup(Category.Effect, Loc.T("group.effect"), Tool.Pixelate, Tool.Blur, Tool.Wipe));
            hide.Children.Add(line);
            tools.Children.Add(hide);

            _undoButton = ActionButton(Glyphs.Undo, "editor.undo", "Ctrl+Z", Undo);
            _redoButton = ActionButton(Glyphs.Redo, "editor.redo", "Ctrl+Y", Redo);
            _deleteButton = ActionButton(Glyphs.Trash, "editor.delete", "Delete", DeleteSelected);
            tools.Children.Add(Cluster(_undoButton, _redoButton, _deleteButton, Divider()));

            Button picture = null!, command = null!;
            picture = ActionButton(Glyphs.Picture, "editor.image", null, () => ShowMenu(picture, ImageMenu()));
            command = ActionButton(Glyphs.Command, "editor.commands", null, () => ShowMenu(command, CommandMenu()));
            _ocrButton = ActionButton(Glyphs.Ocr, "editor.ocr", null, () => _ = ReadTextAsync());
            var copy = ActionButton(Glyphs.Copy, "editor.copy", "Ctrl+C", () => _ = CopyAsync());
            var save = Ui.Btn("", style: "AccentButton", tip: $"{Loc.T("editor.save")} (Ctrl+S)", click: () => Save());
            Glyphs.Put(save, Glyphs.Save, Loc.T("editor.save"));
            Ui.AutomationName(save, Loc.T("editor.save"));
            save.Height = 30;
            tools.Children.Add(Cluster(picture, command, _ocrButton, copy, save));

            var panel = new StackPanel { Margin = new Thickness(10, 8, 10, 4) };
            panel.Children.Add(tools);
            panel.Children.Add(BuildStyles());

            var border = new Border { Child = panel, BorderThickness = new Thickness(0, 0, 0, 1) };
            border.SetResourceReference(Border.BackgroundProperty, "Bg1");
            border.SetResourceReference(Border.BorderBrushProperty, "Line");
            return border;
        }

        private ToggleButton ToolButton(Tool tool)
        {
            var (_, icon, key, label) = ToolList.First(t => t.Tool == tool);
            var b = new ToggleButton { Width = 34, Height = 30, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0) };
            b.ToolTip = $"{Loc.T(label)} ({key})";
            b.SetResourceReference(StyleProperty, "ChipToggle");
            Glyphs.Put(b, icon);
            Ui.AutomationName(b, Loc.T(label));
            b.Click += (_, _) => SetTool(tool);
            _toolButtons[tool] = b;
            return b;
        }

        /// <summary>小さい見出しと枠で囲んだ、同じ分類の道具</summary>
        private Border ToolGroup(Category category, string caption, params Tool[] tools)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var tool in tools) row.Children.Add(ToolButton(tool));
            ((FrameworkElement)row.Children[^1]).Margin = default;

            var label = Ui.Text(caption, "Text2", 10);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var sp = new StackPanel();
            sp.Children.Add(label);
            sp.Children.Add(row);

            // 下の余白（4 + 縁 1 + 内側 3）は、枠の外のボタンの下の余白（8）と揃える
            var frame = new Border
            {
                Child = sp, BorderThickness = new Thickness(1), CornerRadius = Ui.Radius("RadiusL"), Padding = new Thickness(3, 1, 3, 3),
                Margin = new Thickness(0, 0, 6, 4), VerticalAlignment = VerticalAlignment.Bottom,
            };
            frame.SetResourceReference(Border.BackgroundProperty, "Bg2");
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            _frames[category] = frame;
            return frame;
        }

        /// <summary>枠の無いボタンのまとまり</summary>
        private static StackPanel Cluster(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var item in items) sp.Children.Add(item);
            return sp;
        }

        private static Border Divider()
        {
            var line = new Border { Width = 1, Height = 22, Margin = new Thickness(2, 0, 7, 0) };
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
            b.Margin = new Thickness(0, 0, 4, 0);
            return b;
        }

        private static void Fade(UIElement e, double to) =>
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)));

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
            _hint.Text = Loc.T(_dropping ? "editor.dropperHint" : _box != null ? "editor.textHint" : _tool == Tool.Crop ? "editor.cropHint" : "editor.hint");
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
