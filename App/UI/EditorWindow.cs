using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>
    /// 撮った画像の編集（ペン・図形・文字・切り抜き・文字認識）。
    /// ここは窓の組み立てと状態。帯は Bar、画像の上の操作は Canvas、保存などは Actions
    /// </summary>
    public sealed partial class EditorWindow : Window
    {
        private enum Tool { Select, Pen, Marker, Eraser, Line, Arrow, Frame, Ellipse, Box, Text, Crop }

        /// <summary>画像と書き込みの一式。書き換えずに作り直して、元に戻す時はそのまま取り出す</summary>
        private sealed record State(BitmapSource Image, ImmutableList<Annot> Items);

        private readonly string _name, _folder;
        private string? _path;
        private State _state, _saved;
        private readonly Stack<State> _undo = new(), _redo = new();
        private Tool _tool = Tool.Pen, _toolBeforeCrop = Tool.Pen;
        private int _selected = -1;

        public static void Open(BitmapSource image, string? path, string name, string folder)
        {
            var w = new EditorWindow(image, path, name, folder);
            w.Show();
            w.Activate();
        }

        /// <summary>見た目の確認用（見本の書き込みを足した窓）</summary>
        public static Window ForSnapshot(BitmapSource image)
        {
            var w = new EditorWindow(image, null, "Novasnap_20261224_101500", "") { ShowActivated = false };
            w.AddSamples();
            return w;
        }

        private EditorWindow(BitmapSource image, string? path, string name, string folder)
        {
            if (!image.IsFrozen)
            {
                image = image.Clone();
                image.Freeze();
            }
            (_path, _name, _folder) = (path, name, folder);
            _state = _saved = new State(image, ImmutableList<Annot>.Empty);

            Look.Frame(this);
            var work = SystemParameters.WorkArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            MinWidth = Math.Min(820, work.Width);
            MinHeight = Math.Min(520, work.Height);
            Width = Math.Clamp(image.PixelWidth / dpi.DpiScaleX + 56, MinWidth, Math.Max(MinWidth, work.Width * 0.9));
            Height = Math.Clamp(image.PixelHeight / dpi.DpiScaleY + 200, MinHeight, Math.Max(MinHeight, work.Height * 0.9));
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
            Loaded += (_, _) =>
            {
                Ui.FadeIn(root, 0);
                _host.Focus();
            };
            Closed += (_, _) => _messageTimer.Stop();
        }

        private bool Dirty => !ReferenceEquals(_state, _saved);

        /// <summary>状態を進める（元に戻せる）</summary>
        private void Push(State next)
        {
            _undo.Push(_state);
            _redo.Clear();
            _state = next;
            Refresh();
        }

        private void Push(ImmutableList<Annot> items) => Push(_state with { Items = items });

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
        }

        private void Select(int index)
        {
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
