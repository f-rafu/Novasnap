using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>
    /// 撮った画像の編集（ペン・図形・文字・隠す効果・画像の貼り付けと回転・切り抜き・文字認識・コマンド）。
    /// ここは窓の組み立てと状態。帯は Bar、下の段は Style、画像の上の操作は Canvas、画像全体の操作は Image、保存などは Actions
    /// </summary>
    public sealed partial class EditorWindow : Window
    {
        private enum Tool { Select, Pen, Marker, Eraser, Line, Arrow, Frame, Ellipse, Text, Balloon, Step, Pixelate, Blur, Wipe, Crop }

        /// <summary>画像と書き込みの一式。書き換えずに作り直して、元に戻す時はそのまま取り出す</summary>
        private sealed record State(BitmapSource Image, ImmutableList<Annot> Items);

        private readonly string _name, _folder;
        private string? _path;
        private State _state, _saved;
        private readonly Stack<State> _undo = new(), _redo = new();
        private Tool _tool = Tool.Pen, _toolBeforeCrop = Tool.Pen;
        private int _selected = -1;

        /// <summary>unsaved はまだどこにも保存していない画像。書き込まなくても、閉じる時に保存するか聞く</summary>
        public static EditorWindow Open(BitmapSource image, string? path, string name, string folder, bool unsaved = false)
        {
            var w = new EditorWindow(image, path, name, folder, unsaved);
            w.Show();
            w.Activate();
            return w;
        }

        /// <summary>
        /// 見た目の確認用（見本の書き込みを足した窓）。
        /// editor = ペン / editor-text = 書いた文字を「選択」で選んだ所 / editor-color = 図形の道具でカラーパネルを出した所 /
        /// editor-shapes = 吹き出し・番号・モザイク・ぼかしを置いて、枠を選んだ所 / editor-resize = 大きさを数値と形式で指定する窓 / editor-angle = 角度を指定して回す窓
        /// </summary>
        public static Window ForSnapshot(BitmapSource image, string view)
        {
            if (view == "editor-resize")
            {
                App.Settings.EditorResizeMode = "gap";
                return new ResizeDialog(image.PixelWidth, image.PixelHeight) { ShowActivated = false };
            }
            if (view == "editor-angle") return new AngleDialog(image, bake: true, angle: 15) { ShowActivated = false };
            var w = new EditorWindow(image, null, "Novasnap_20261224_101500", "") { ShowActivated = false };
            if (view == "editor-shapes") w.AddShapeSamples();
            else w.AddSamples();
            if (view == "editor-text")
            {
                w.SetTool(Tool.Select);
                w.Select(w._state.Items.Count - 1);
            }
            else if (view == "editor-color")
            {
                App.Settings.EditorShapeColor = "#FF00A3A3";
                App.Settings.EditorRecentColors = new() { "#FF00A3A3", "#FF8B5A2B", "#FFFF66B2", "#FF1F3A93", "#FF7F8C8D" };
                w.SetTool(Tool.Frame);
                w.Loaded += (_, _) => w.ShowPickerInside();
            }
            return w;
        }

        private EditorWindow(BitmapSource image, string? path, string name, string folder, bool unsaved = false)
        {
            if (!image.IsFrozen)
            {
                image = image.Clone();
                image.Freeze();
            }
            (_path, _name, _folder) = (path, name, folder);
            _state = _saved = new State(image, ImmutableList<Annot>.Empty);
            if (unsaved) _saved = new State(image, ImmutableList<Annot>.Empty);   // 別の実体にして、未保存の扱いにする

            Look.Frame(this);
            var work = SystemParameters.WorkArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            MinWidth = Math.Min(820, work.Width);
            MinHeight = Math.Min(520, work.Height);
            double bar = Math.Min(1060, work.Width); // 道具の帯が 1 段に収まる幅。開いた後はこれより狭くもできる
            Width = Math.Clamp(image.PixelWidth / dpi.DpiScaleX + 56, bar, Math.Max(bar, work.Width * 0.9));
            Height = Math.Clamp(image.PixelHeight / dpi.DpiScaleY + 220, MinHeight, Math.Max(MinHeight, work.Height * 0.9));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            // Tab で辿る順が見た目の順（帯 → 画像 → 状態欄）になるように、この順で作る
            var root = new Grid();
            var parts = new[] { BuildBar(), BuildCanvas(), BuildStatus() };
            for (int i = 0; i < parts.Length; i++)
            {
                root.RowDefinitions.Add(new RowDefinition { Height = i == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetRow(parts[i], i);
                root.Children.Add(parts[i]);
            }
            Content = root;

            SetTool(_tool);
            Refresh();

            PreviewKeyDown += OnKey;
            // 文字の入力中は、下の段（一覧・パネルも含む）以外へ移ったら確定する
            GotKeyboardFocus += (_, e) => { if (_box != null && !KeepsTyping(e.NewFocus)) CommitText(); };
            Loaded += (_, _) =>
            {
                Ui.FadeIn(root, 0);
                _host.Focus();
            };
            Closed += (_, _) => _messageTimer.Stop();
        }

        private bool Dirty => !ReferenceEquals(_state, _saved);
        /// <summary>保存していない内容がある（更新で閉じる前に確かめる）</summary>
        public bool HasUnsaved => Dirty;

        /// <summary>状態を進める（元に戻せる）</summary>
        private void Push(State next)
        {
            _undo.Push(_state);
            _redo.Clear();
            _state = next;
            Refresh();
        }

        private void Push(ImmutableList<Annot> items) => Push(_state with { Items = items });

        /// <summary>続けて変えた分（矢印で動かす・太さや色のドラッグ）は、元に戻す 1 回にまとめる</summary>
        private State? _merged;
        private (string What, int Index) _mergedKey;

        private void PushMerged(State next, string what)
        {
            if (ReferenceEquals(_state, _merged) && _mergedKey == (what, _selected) && Dirty)
            {
                _state = next;
                _redo.Clear();
                Refresh();
            }
            else Push(next);
            (_merged, _mergedKey) = (next, (what, _selected));
        }

        private void AddShapeSamples()
        {
            var image = _state.Image;
            double w = image.PixelWidth, h = image.PixelHeight;
            Annot Make(AnnotKind kind, Color color, params (double X, double Y)[] at) =>
                new(kind, color, 4, at.Select(p => new Point(w * p.X, h * p.Y)).ToImmutableArray());
            var items = ImmutableList.Create(
                Make(AnnotKind.Pixelate, default, (0.11, 0.33), (0.45, 0.47)) with { Strength = 12 },
                Make(AnnotKind.Blur, default, (0.50, 0.40), (0.88, 0.55)) with { Strength = 9 },
                Make(AnnotKind.Arrow, Palette[1], (0.20, 0.90), (0.42, 0.74)) with { BothEnds = true, Shadow = true, Dash = LineDash.Dash },
                Make(AnnotKind.Balloon, Palette[4], (0.56, 0.30), (0.62, 0.12)) with { Text = "吹き出し", Fill = Colors.White, Shadow = true, FontSize = 26 },
                Make(AnnotKind.Step, Palette[0], (0.08, 0.20)) with { Number = 1, FontSize = 28, Shadow = true },
                Make(AnnotKind.Step, Palette[0], (0.08, 0.64)) with { Number = 2, FontSize = 28, Shadow = true },
                Make(AnnotKind.Text, Palette[7], (0.50, 0.84)) with { Text = "縁取り / Outline", FontSize = 30, Outline = true },
                Make(AnnotKind.Ellipse, Palette[3], (0.62, 0.62), (0.80, 0.78)) with { Fill = Color.FromArgb(0x66, 0x34, 0xC7, 0x59) },
                Make(AnnotKind.Frame, Palette[0], (0.09, 0.56), (0.45, 0.76)) with { Radius = 14, Shadow = true });
            _state = _saved = new State(image, items);
            SetTool(Tool.Select);
            Select(items.Count - 1);
        }

        /// <summary>今の状態を画面に出す</summary>
        private void Refresh()
        {
            if (_selected >= _state.Items.Count) _selected = -1;
            _layer.Set(_state.Image, _state.Items);
            _layer.Selected = _selected;
            _undoButton.IsEnabled = _undo.Count > 0;
            _redoButton.IsEnabled = _redo.Count > 0;
            _deleteButton.IsEnabled = _selected >= 0;
            var file = _path != null ? Path.GetFileName(_path) : Loc.T("editor.untitled");
            Title = (Dirty ? "● " : "") + Loc.T("editor.title", file);
            SyncStyles();
        }

        private void Select(int index)
        {
            if (index != _selected) _merged = null;
            _selected = index;
            Refresh();
        }

        private void AddSamples()
        {
            var image = _state.Image;
            double w = image.PixelWidth, h = image.PixelHeight;
            Annot Shape(AnnotKind kind, Color color, double x1, double y1, double x2, double y2) =>
                new(kind, color, 4, ImmutableArray.Create(new Point(w * x1, h * y1), new Point(w * x2, h * y2)));
            var items = ImmutableList.Create(
                Shape(AnnotKind.Frame, Palette[0], 0.08, 0.20, 0.45, 0.62),
                Shape(AnnotKind.Arrow, Palette[1], 0.62, 0.70, 0.47, 0.55),
                Shape(AnnotKind.Box, Palette[6], 0.62, 0.28, 0.88, 0.33),
                new Annot(AnnotKind.Text, Palette[4], 0, ImmutableArray.Create(new Point(w * 0.55, h * 0.73)))
                {
                    Text = "ここを確認 / Check here", FontSize = 28,
                });
            _state = _saved = new State(image, items);
            Refresh();
        }
    }
}
