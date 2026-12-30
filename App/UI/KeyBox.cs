using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Novasnap.Sys;
using ScreenDataCalc.Core;

namespace Novasnap.UI
{
    /// <summary>
    /// ショートカットキーの入力欄。押すと入力待ちになり、次に押したキーを入れる（Esc で中止）。
    /// 監視（<see cref="HotkeyHook"/>）が動いていればそちらで受ける（PrtSc や「渡さない」キーも拾える）
    /// </summary>
    public sealed class KeyBox : Button
    {
        private readonly Action<string> _changed;
        private string _spec;
        /// <summary>入力待ちの通し番号（中止した後に届いた結果を捨てる）</summary>
        private int _session;
        private bool _hooked;
        private Window? _window;

        public bool Recording { get; private set; }

        /// <summary>今のキー。入れても changed は呼ばない</summary>
        public string Spec
        {
            get => _spec;
            set
            {
                Cancel();
                _spec = value;
                Update();
            }
        }

        public KeyBox(string spec, Action<string> changed)
        {
            _spec = spec ?? "";
            _changed = changed;
            // 派生した型には、ボタンの既定の見た目が自動では付かない
            SetResourceReference(StyleProperty, typeof(Button));
            ToolTip = Loc.T("keys.record");
            Click += (_, _) => Begin();
            LostKeyboardFocus += (_, _) => Cancel();
            Loaded += (_, _) => Watch(Window.GetWindow(this));
            Unloaded += (_, _) =>
            {
                Watch(null);
                Cancel();
            };
            Update();
        }

        private void Watch(Window? window)
        {
            if (_window != null)
            {
                _window.Deactivated -= OnWindowGone;
                _window.Closed -= OnWindowGone;
            }
            _window = window;
            if (_window != null)
            {
                _window.Deactivated += OnWindowGone;
                _window.Closed += OnWindowGone;
            }
        }

        private void OnWindowGone(object? sender, EventArgs e) => Cancel();

        private void Begin()
        {
            if (Recording) return;
            if (!IsKeyboardFocused) Focus();
            Recording = true;
            int session = ++_session;
            Update();
            _hooked = HotkeyHook.Running;
            // 結果はフックのスレッドから届く
            if (_hooked)
                HotkeyHook.Record(key => Dispatcher.BeginInvoke(() =>
                {
                    if (session == _session) Finish(key);
                }));
        }

        private void Cancel()
        {
            if (Recording) Finish(null);
        }

        private void Finish(string? key)
        {
            if (!Recording) return;
            Recording = false;
            _session++;
            if (_hooked) HotkeyHook.CancelRecord();
            if (key != null)
            {
                _spec = key;
                _changed(key);
            }
            Update();
        }

        private void Update()
        {
            Content = Recording ? Loc.T("keys.recording") : KeyText.Show(_spec);
            if (Recording) SetResourceReference(BorderBrushProperty, "AccentEdge");
            else ClearValue(BorderBrushProperty);
        }

        private static Key RealKey(KeyEventArgs e) => e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            var k => k,
        };

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!Recording)
            {
                base.OnPreviewKeyDown(e);
                return;
            }
            e.Handled = true;
            if (_hooked || e.IsRepeat) return;
            var key = RealKey(e);
            if (KeySpec.IsModifier(KeyInterop.VirtualKeyFromKey(key))) return;
            if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) Cancel();
            else Finish(KeySpec.Format(Keyboard.Modifiers, key));
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            if (!Recording)
            {
                base.OnPreviewKeyUp(e);
                return;
            }
            e.Handled = true;
            // PrtSc は押し下げが来ず、離しだけが来る
            if (!_hooked && RealKey(e) == Key.Snapshot) Finish(KeySpec.Format(Keyboard.Modifiers, Key.Snapshot));
        }
    }
}
