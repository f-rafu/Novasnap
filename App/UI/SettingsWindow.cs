using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Novasnap.Model;
using Novasnap.Sys;
using ScreenDataCalc.UI;

namespace Novasnap.UI
{
    /// <summary>
    /// 設定画面（このアプリの主画面）。一般 / 保存 / 撮影 / 通知 / コマンド / 簡易パネル / 参考表示 / カスタム と、欄の一番下の更新履歴の 9 タブ。
    /// 変えたらその場で反映し、少し遅らせてまとめて保存する（<see cref="App.SettingsChanged"/>）
    /// </summary>
    public sealed partial class SettingsWindow : Window
    {
        private static AppSettings S => App.Settings;

        /// <summary>タブ（名前と、左のナビに出すアイコン）。順番は Ctrl+1〜9 と同じ。最後の更新履歴だけ、欄の一番下に離して置く</summary>
        private static readonly (string Key, string Glyph)[] Tabs =
        {
            ("general", "\uE713"), ("save", "\uE74E"), ("capture", "\uE722"), ("toast", "\uEA8F"),
            ("command", "\uE756"), ("quick", "\uE8A0"), ("pin", "\uE718"), ("look", "\uE790"),
            ("history", "\uE81C"),
        };

        private readonly bool _snapshot;
        private readonly Dictionary<string, RadioButton> _tabs = new();
        private StackPanel _body = new();
        private Backdrop _backdrop = null!;
        private ScrollViewer _scroll = new();
        private string _tab = "general";
        private bool _tabLock;
        private bool _capturing;
        private bool _closed;
        /// <summary>通知の音を読み終わった時に直す所（通知のタブを出している間だけ）</summary>
        private Action? _soundSync;

        public SettingsWindow(bool snapshot = false)
        {
            _snapshot = snapshot;
            Width = 900;
            Height = 640;
            MinWidth = 660;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Look.Frame(this);

            PreviewKeyDown += OnShortcut;
            Loaded += (_, _) => FocusTab();
            Closed += (_, _) => _closed = true;
            Sound.Loaded += OnSoundLoaded;
            Closed += (_, _) => Sound.Loaded -= OnSoundLoaded;

            InitDrop();
            Rebuild();
        }

        private void OnSoundLoaded() => _soundSync?.Invoke();

        public void ShowTab(string tab)
        {
            _tab = _tabs.ContainsKey(tab) ? tab : "general";
            _tabLock = true;
            _tabs[_tab].IsChecked = true;
            _tabLock = false;
            BuildPage();
            _scroll.ScrollToTop();
            Ui.FadeIn(_body);
            if (IsLoaded) FocusTab();
        }

        /// <summary>見た目の確認用。下の方の欄を撮れるようにする</summary>
        public void ScrollToEnd() => _scroll.ScrollToEnd();

        private void FocusTab()
        {
            if (_snapshot) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(_tabs[_tab]));
        }

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is KeyBox { Recording: true }) return;
            var mods = Keyboard.Modifiers;
            if (e.Key == Key.Tab && (mods & ~ModifierKeys.Shift) == ModifierKeys.Control)
            {
                int i = Array.FindIndex(Tabs, t => t.Key == _tab);
                int step = mods.HasFlag(ModifierKeys.Shift) ? Tabs.Length - 1 : 1;
                e.Handled = true;
                ShowTab(Tabs[(i + step) % Tabs.Length].Key);
                return;
            }
            if (mods != ModifierKeys.Control) return;
            int n = e.Key >= Key.D1 && e.Key <= Key.D9 ? e.Key - Key.D1
                : e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9 ? e.Key - Key.NumPad1 : -1;
            if (n < 0 || n >= Tabs.Length) return;
            e.Handled = true;
            ShowTab(Tabs[n].Key);
        }

        // =====================================================================
        // 枠（上の帯・タブ・中身）
        // =====================================================================

        /// <summary>窓の中身を全部組み直す（言語・タブの場所が変わった時）</summary>
        private void Rebuild()
        {
            Title = "Novasnap - " + Loc.T("settings.title");
            Look.Language(this);
            _tabs.Clear();

            var root = new DockPanel();
            var header = Header();
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            bool left = S.NavPosition != "top";
            var nav = Nav(left);
            DockPanel.SetDock(nav, left ? Dock.Left : Dock.Top);
            root.Children.Add(nav);

            // 中身は最大幅 640 で左右中央
            _body = new StackPanel { MaxWidth = 640, Margin = new Thickness(24, 20, 24, 26) };
            _scroll = new ScrollViewer
            {
                Content = _body, Focusable = false,
                // いつも幅を取る（送れないタブだけ中身が広がらないように）
                VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            root.Children.Add(_scroll);
            // ドロップの表示は全体の上に重ねる
            var layers = new Grid();
            layers.Children.Add(_backdrop = new Backdrop());   // 中身の下に敷く
            layers.Children.Add(root);
            layers.Children.Add(_dropHint = new DropOverlay());
            Content = layers;

            _tabLock = true;
            _tabs[_tab].IsChecked = true;
            _tabLock = false;
            BuildPage();
        }

        private Border Header()
        {
            var g = new DockPanel { LastChildFill = false };
            g.Children.Add(new Logo { VerticalAlignment = VerticalAlignment.Center });
            var version = Ui.Text(Updater.Current.ToString(3), "Text2", 11.5);
            version.Margin = new Thickness(-12, 0, 0, 0);   // 画像の右の余白を詰める
            version.VerticalAlignment = VerticalAlignment.Bottom;
            g.Children.Add(version);

            var shoot = Ui.Btn("", style: "AccentButton", click: Capture);
            Glyphs.Put(shoot, Glyphs.Rect, Loc.T("settings.capture"));
            Ui.AutomationName(shoot, Loc.T("settings.capture"));
            var folder = Ui.Btn(Loc.T("settings.openFolder"), Ui.IcFolder, click: Shell.OpenSaveFolder);
            var actions = Ui.Row(shoot, folder);
            folder.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(actions, Dock.Right);
            g.Children.Add(actions);

            var bar = new Border { Child = g, Padding = new Thickness(16, 10, 16, 10), BorderThickness = new Thickness(0, 0, 0, 1) };
            bar.SetResourceReference(Border.BorderBrushProperty, "Line");
            bar.SetResourceReference(Border.BackgroundProperty, "BarBg");
            return bar;
        }

        /// <summary>この窓を隠してから撮る（写り込まないように）</summary>
        private async void Capture()
        {
            if (_capturing) return;
            _capturing = true;
            Hide();
            try
            {
                await Task.Delay(250);
                await CaptureFlow.Start(HotkeyActions.Capture);
            }
            finally
            {
                _capturing = false;
                if (!_closed)
                {
                    Show();
                    Activate();
                }
            }
        }

        private Border Nav(bool left)
        {
            Panel list = left ? new StackPanel { Margin = new Thickness(0, 8, 0, 0) } : new WrapPanel();
            var layout = new Grid();
            if (left)
            {
                layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                layout.RowDefinitions.Add(new RowDefinition());
            }
            else
            {
                layout.ColumnDefinitions.Add(new ColumnDefinition());
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }
            layout.Children.Add(list);
            for (int i = 0; i < Tabs.Length; i++)
            {
                var (key, glyph) = Tabs[i];
                var label = Loc.T("tab." + key);
                var rb = new RadioButton { GroupName = "novasnap-tab", ToolTip = "Ctrl+" + (i + 1) };
                if (left)
                {
                    rb.Content = NavContent(glyph, label);
                    rb.SetResourceReference(StyleProperty, "NavButton");
                }
                else
                {
                    rb.Content = label;
                    rb.Padding = new Thickness(14, 8, 14, 8);
                    rb.SetResourceReference(StyleProperty, "TabChip");
                }
                Ui.AutomationName(rb, label);
                rb.Checked += (_, _) => { if (!_tabLock) ShowTab(key); };
                _tabs[key] = rb;
                if (key != "history") { list.Children.Add(rb); continue; }
                rb.VerticalAlignment = VerticalAlignment.Bottom;
                rb.Margin = left ? new Thickness(0, 24, 0, 8) : new Thickness(24, 0, 0, 0);
                if (left) Grid.SetRow(rb, 1);
                else Grid.SetColumn(rb, 1);
                layout.Children.Add(rb);
            }

            var box = new Border { Child = layout };
            if (left)
            {
                box.Width = 160;
                box.BorderThickness = new Thickness(0, 0, 1, 0);
            }
            else
            {
                box.BorderThickness = new Thickness(0, 0, 0, 1);
            }
            box.SetResourceReference(Border.BorderBrushProperty, "Line");
            box.SetResourceReference(Border.BackgroundProperty, "BarBg");
            return box;
        }

        private static Grid NavContent(string glyph, string label)
        {
            var g = new Grid { Width = 122 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = Ui.Icon(glyph, 14);
            icon.ClearValue(TextBlock.ForegroundProperty);   // 選んでいる時の文字色に合わせる
            g.Children.Add(icon);
            var text = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            return g;
        }

        private void BuildPage()
        {
            _body.Children.Clear();
            _strips.Clear();
            _soundSync = null;
            switch (_tab)
            {
                case "capture": BuildCapture(); break;
                case "quick": BuildQuick(); break;
                case "save": BuildSave(); break;
                case "command": BuildCommand(); break;
                case "toast": BuildToast(); break;
                case "pin": BuildPin(); break;
                case "look": BuildLook(); break;
                case "history": BuildHistory(); break;
                default: BuildGeneral(); break;
            }
        }

        /// <summary>撮影の設定がほかの所（撮影中のパネル）で変わった。開いていれば作り直す</summary>
        public void ReloadCapture()
        {
            if (_tab == "capture") BuildPage();
        }

        /// <summary>新しい版を調べ終わった。「一般」を開いていれば作り直す（ダウンロード中はそのまま）</summary>
        public void ReloadGeneral()
        {
            if (_tab == "general" && !Updater.Installing) BuildPage();
        }

        private static void Touch() => App.SettingsChanged();

        // =====================================================================
        // 小さな部品（この窓の中だけ）
        // =====================================================================

        /// <summary>まとまり 1 つ。題 + 中身を、下の線で区切る（箱にはしない）</summary>
        private Border Group(string title, params UIElement[] kids)
        {
            var sp = new StackPanel();
            var t = Ui.Text(title, "Text", 14, bold: true);
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 0, 0, 12);
            sp.Children.Add(t);
            foreach (var k in kids) sp.Children.Add(k);
            var card = Ui.Card(sp, new Thickness(0, 0, 0, 8));
            card.SetResourceReference(Border.BackgroundProperty, "CardBg");
            card.CornerRadius = new CornerRadius(0);
            card.BorderThickness = new Thickness(0, 0, 0, 1);
            card.Padding = new Thickness(12, 10, 12, 12);
            _body.Children.Add(card);
            return card;
        }

        /// <summary>見出し + 入力の 1 行（見出しは 150 幅）。top は中身が何段もある時</summary>
        private static Grid Fld(string label, FrameworkElement control, bool top = false)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var l = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
            l.SetResourceReference(StyleProperty, "Label");
            if (top)
            {
                l.VerticalAlignment = VerticalAlignment.Top;
                l.Margin = new Thickness(0, 5, 8, 0);
            }
            g.Children.Add(l);
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            Ui.AutomationName(control, label);
            return g;
        }

        private static StackPanel Sw(string label, bool value, Action<bool> set, string? note = null)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(Ui.Switch(label, value, set));
            if (note != null) sp.Children.Add(Indented(Notes.Of(note)));
            return sp;
        }

        /// <summary>スイッチの文字の位置に合わせた注記</summary>
        private static TextBlock Indented(TextBlock note)
        {
            note.Margin = new Thickness(42, 4, 0, 0);
            return note;
        }

        /// <summary>2 択以上の選択肢（ChipToggle。選択中はアクセントの縁）。押すとほかは外れる</summary>
        private static WrapPanel Choice(params (string Text, bool On, Action Act)[] items)
        {
            // 折り返した時の段の間（最後の段の分は打ち消す）
            var sp = new WrapPanel { Margin = new Thickness(0, 0, 0, -4) };
            var all = new List<ToggleButton>();
            foreach (var (text, on, act) in items)
            {
                var b = new ToggleButton { Content = text, IsChecked = on, Margin = new Thickness(0, 0, 6, 4) };
                b.SetResourceReference(StyleProperty, "ChipToggle");
                Ui.AutomationName(b, text);
                b.Click += (_, _) =>
                {
                    foreach (var o in all) o.IsChecked = ReferenceEquals(o, b);
                    act();
                };
                all.Add(b);
                sp.Children.Add(b);
            }
            return sp;
        }

        /// <summary>押せない時は薄くする（ChipToggle・スライダーは見た目が変わらないため）</summary>
        private static void Enable(UIElement e, bool on)
        {
            e.IsEnabled = on;
            e.Opacity = on ? 1 : 0.5;
        }

        private static TextBlock Warning(string text = "")
        {
            var t = Notes.Of(text);
            t.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            return t;
        }

        private static WrapPanel Buttons(params Button[] buttons)
        {
            var sp = new WrapPanel();
            foreach (var b in buttons)
            {
                b.Margin = new Thickness(0, 0, 8, 6);
                sp.Children.Add(b);
            }
            return sp;
        }

        /// <summary>
        /// スライダー + 数値欄 + 既定に戻す。strip があれば帯に色を敷く（テーマが変われば <see cref="_strips"/> で敷き直す）
        /// </summary>
        private Grid SliderRow(string label, int min, int max, int value, int def, Action<int> set, Func<LinearGradientBrush>? strip = null)
        {
            var s = new Slider
            {
                Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), SmallChange = 1, LargeChange = 10,
                TickFrequency = 1, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
            };
            Ui.AutomationName(s, label);
            TextBox box = null!;
            // 打っている途中の範囲外の値（下限が 30 の欄の "8" など）は当てない
            box = Ui.IntBox(Math.Clamp(value, min, max), _ =>
            {
                if (int.TryParse(box.Text, out var v) && v >= min && v <= max && (int)Math.Round(s.Value) != v) s.Value = v;
            }, min, max, 60);   // 「-180」が切れない幅
            box.LostKeyboardFocus += (_, _) => box.Text = ((int)Math.Round(s.Value)).ToString();
            Ui.AutomationName(box, label);
            s.ValueChanged += (_, _) =>
            {
                int v = (int)Math.Round(s.Value);
                if (!int.TryParse(box.Text, out var shown) || shown != v) box.Text = v.ToString();
                set(v);
            };
            var reset = Ui.IconBtn(Ui.IcReset, Loc.T("common.reset") + " (" + def + ")", () => s.Value = def);
            if (strip != null)
            {
                _strips.Add(() => s.Background = strip());
                s.Background = strip();
            }
            box.Margin = new Thickness(10, 0, 4, 0);
            var g = SliderGrid(s, box, reset);
            return Fld(label, g);
        }

        private static Grid SliderGrid(Slider slider, FrameworkElement value, Button reset)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(slider);
            Grid.SetColumn(value, 1);
            g.Children.Add(value);
            Grid.SetColumn(reset, 2);
            g.Children.Add(reset);
            return g;
        }
    }
}
