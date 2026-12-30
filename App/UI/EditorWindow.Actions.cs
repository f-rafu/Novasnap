using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using Novasnap.Sys;
using ScreenDataCalc.Core;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    // キー操作・元に戻す・保存・コピー・文字の読み取り・閉じる時の確認
    public sealed partial class EditorWindow
    {
        private void OnKey(object sender, KeyEventArgs e)
        {
            var focus = Keyboard.FocusedElement;
            bool typing = focus is TextBoxBase;
            var key = e.Key == Key.ImeProcessed ? (typing ? Key.None : e.ImeProcessedKey) : e.Key;
            // 開いている一覧・メニューの中のキーは、そちらに任せる
            if (focus is ComboBoxItem or ComboBox { IsDropDownOpen: true } or MenuItem or System.Windows.Controls.ContextMenu) return;
            var mods = Keyboard.Modifiers;
            if (mods.HasFlag(ModifierKeys.Alt)) return;

            bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift);
            // カラーパネルの中のキーは、そちらに任せる（保存は効かせる）
            if (_pickerPopup.IsOpen && Within(focus, _picker))
            {
                if (!ctrl || key != Key.S) return;
                _pickerPopup.IsOpen = false;
            }

            if (ctrl && key == Key.S) Save();
            else if (key == Key.Escape) Back();
            // 文字の入力中は、下の段に居ても道具のキーにしない
            else if (typing || _box != null) return;
            else if (ctrl)
            {
                if (key == Key.Z && !shift) Undo();
                else if (key == Key.Y || key == Key.Z) Redo();
                else if (key == Key.C) _ = CopyAsync();
                else if (key == Key.V) PasteImage();
                else if (key == Key.D && _selected >= 0) Duplicate();
                else if (key == Key.OemCloseBrackets && _selected >= 0) Reorder(front: true);
                else if (key == Key.OemOpenBrackets && _selected >= 0) Reorder(front: false);
                else return;
            }
            else if (key == Key.Enter && _tool == Tool.Crop && !_layer.Crop.IsEmpty) ApplyCrop();
            else if (key == Key.Delete && _selected >= 0) DeleteSelected();
            else if (key is Key.Left or Key.Right or Key.Up or Key.Down && _selected >= 0 && _drag == Drag.None && (focus == _host || focus == this))
            {
                double step = shift ? 10 : 1;
                Nudge(new Vector(key == Key.Left ? -step : key == Key.Right ? step : 0, key == Key.Up ? -step : key == Key.Down ? step : 0));
            }
            else if (!shift && ToolList.FirstOrDefault(t => t.Key == key) is { Label: not null } tool) SetTool(tool.Tool);
            else return;
            e.Handled = true;
        }

        /// <summary>Esc: カラーパネルを閉じる → 色取りをやめる → （下の段に居れば入力欄に戻る →）文字入力の取り消し → 切り抜きの取り消し → 選択解除 → 閉じる</summary>
        private void Back()
        {
            if (_pickerPopup.IsOpen) _pickerPopup.IsOpen = false;
            else if (_dropping) SetDropping(false);
            else if (_box != null && Within(Keyboard.FocusedElement, _styleRow)) _box.Focus();
            else if (_box != null)
            {
                CancelText();
                _host.Focus();
            }
            else if (_drag != Drag.None) AbortDrag();
            else if (_tool == Tool.Crop) SetTool(_toolBeforeCrop);
            else if (_selected >= 0) Select(-1);
            else if (Keyboard.FocusedElement == _hexBox) _host.Focus();
            else Close();
        }

        private void Undo() => Step(_undo, _redo, _undoButton);

        private void Redo() => Step(_redo, _undo, _redoButton);

        private void Step(Stack<State> from, Stack<State> to, FrameworkElement button)
        {
            CommitText();
            AbortDrag();
            if (from.Count == 0)
            {
                Ui.Shake(button);
                return;
            }
            to.Push(_state);
            _state = from.Pop();
            _selected = -1;
            _merged = null;
            _layer.Crop = Rect.Empty;
            Refresh();
            if (_fit) Fit();
        }

        private void DeleteSelected()
        {
            CommitText();
            AbortDrag();
            if (_selected < 0) return;
            var index = _selected;
            _selected = -1;
            Push(_state.Items.RemoveAt(index));
        }

        private void Nudge(Vector d) =>
            PushMerged(_state with { Items = _state.Items.SetItem(_selected, _state.Items[_selected].Moved(d)) }, "move");

        /// <summary>撮った画像と同じ名前で、保存の画面を出す。保存できたら true</summary>
        private bool Save()
        {
            CommitText();
            AbortDrag();
            var s = App.Settings;
            var ext = _path != null ? Path.GetExtension(_path).TrimStart('.').ToLowerInvariant() : s.Format;
            var dialog = new SaveFileDialog
            {
                Title = Loc.T("dialog.saveImage"),
                AddToRecent = false,
                Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg|BMP|*.bmp",
                // gif・tif など、書けない形で開いた画像は png にする
                FilterIndex = ext is "jpg" or "jpeg" ? 2 : ext == "bmp" ? 3 : 1,
                // 撮った画像（連番が付いた時はその名前）・開いたファイルと同じにする。.jpeg は拡張子も残す
                FileName = _path == null ? _name : ext == "jpeg" ? Path.GetFileName(_path) : Path.GetFileNameWithoutExtension(_path),
            };
            try
            {
                var dir = _path != null ? Path.GetDirectoryName(_path) : _folder;
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    dialog.InitialDirectory = Path.GetFullPath(dir);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            bool? picked = dialog.ShowDialog(this);
            // 保存の画面を閉じた後も、道具のキーが続けて効くように
            Activate();
            _host.Focus();
            if (picked != true) return false;

            var state = _state;
            var path = dialog.FileName;
            try
            {
                // 名前に点があると拡張子が付かないことがある
                if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp"))
                    path = SavePaths.Unique(Path.GetDirectoryName(path)!, Path.GetFileName(path),
                        dialog.FilterIndex == 2 ? "jpg" : dialog.FilterIndex == 3 ? "bmp" : "png");
                ImageIo.Save(AnnotLayer.Compose(state.Image, state.Items), path, s.JpegQuality);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or COMException)
            {
                Say(Loc.T("editor.saveFailed", e.Message), true);
                return false;
            }
            _path = path;
            _saved = state;
            Refresh();
            Say(Loc.T("editor.saved", Path.GetFileName(path)));
            return true;
        }

        private async Task CopyAsync()
        {
            CommitText();
            AbortDrag();
            bool ok = false;
            try { ok = await ImageIo.CopyAsync(AnnotLayer.Compose(_state.Image, _state.Items)); }
            catch (Exception e) { App.Log(e); }
            Say(Loc.T(ok ? "editor.copied" : "editor.copyFailed"), !ok);
        }

        private void Duplicate()
        {
            CommitText();
            AbortDrag();
            if (_selected < 0) return;
            var item = _state.Items[_selected].Moved(new Vector(12, 12));
            if (item.Kind == AnnotKind.Step) item = item with { Number = NextNumber() };
            Push(_state.Items.Add(item));
            SetTool(Tool.Select);
            Select(_state.Items.Count - 1);
        }

        /// <summary>選んだものを一番前・一番後ろへ（効果は、線や文字より常に下）</summary>
        private void Reorder(bool front)
        {
            CommitText();
            AbortDrag();
            if (_selected < 0) return;
            var item = _state.Items[_selected];
            var rest = _state.Items.RemoveAt(_selected);
            int to = front ? rest.Count : 0;
            if (to == _selected) return;
            Push(rest.Insert(to, item));
            Select(to);
        }

        /// <summary>画像（書き込みは含めない）の文字を読み取って、クリップボードへ</summary>
        private async Task ReadTextAsync()
        {
            CommitText();
            _ocrButton.IsEnabled = false;
            try
            {
                var text = await ImageIo.ReadTextAsync(_state.Image);
                if (text.Length == 0) Say(Loc.T("editor.ocrNone"));
                else if (await ClipboardIo.SetAsync(text)) Say(Loc.T("editor.ocrDone", text.Count(c => !char.IsControl(c))));
                else Say(Loc.T("editor.copyFailed"), true);
            }
            catch (InvalidOperationException e)
            {
                // 読み取りの部品が無い（理由の文は日本語固定なので、こちらの言語で出す）
                App.Log(e);
                Say(Loc.T("editor.ocrNoEngine"), true);
            }
            catch (Exception e)
            {
                App.Log(e);
                Say(Loc.T("editor.ocrFailed", e.Message), true);
            }
            finally { _ocrButton.IsEnabled = true; }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel) return;
            CommitText();
            AbortDrag();
            if (!Dirty) return;
            var answer = MessageBox.Show(this, Loc.T("editor.unsaved"), "Novasnap", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.Cancel || answer == MessageBoxResult.Yes && !Save()) e.Cancel = true;
        }
    }
}
