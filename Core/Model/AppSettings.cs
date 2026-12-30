using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Novasnap.Model
{
    /// <summary>撮り方</summary>
    public static class Modes
    {
        public const string Rect = "rect", Window = "window", Full = "full", Free = "free";
        public static readonly string[] All = { Rect, Window, Full, Free };
    }

    /// <summary>範囲を囲んだ後の操作</summary>
    public static class AfterSelects
    {
        /// <summary>now = 囲んだらすぐ撮る / menu = メニューを出して、押した項目を実行する</summary>
        public const string Now = "now", Menu = "menu";
    }

    /// <summary>撮った画像をどうするか。Reveal は保存できた時にフォルダを開く。Notify は通知を出してよい（通知の設定がオンなら出す）</summary>
    public readonly record struct OutputPlan(bool Save, bool Copy, bool Edit, bool Pin, bool Reveal, bool Notify = true);

    /// <summary>ショートカットキーで始める動作</summary>
    public static class HotkeyActions
    {
        public const string Capture = "capture", Full = "full", Window = "window", Pin = "pin";
        public static readonly string[] All = { Capture, Full, Window, Pin };
        /// <summary>撮影キーの長押し（キーの割り当ては持たない）</summary>
        public const string Panel = "panel";
    }

    /// <summary>通知の音。default は Windows の通知音、custom は自分の音声ファイル、ほかは %WINDIR%\Media のファイル名</summary>
    public static class Sounds
    {
        public const string Default = "default", Custom = "custom", None = "none";
        /// <summary>Windows に入っている通知向きの音（無いものは一覧に出さない）</summary>
        public static readonly string[] Media =
        {
            "Windows Notify System Generic.wav", "Windows Notify.wav", "Windows Notify Calendar.wav", "Windows Notify Email.wav",
            "Windows Notify Messaging.wav", "Windows Balloon.wav", "Windows Message Nudge.wav", "Windows Proximity Notification.wav",
            "notify.wav", "chimes.wav", "ding.wav",
        };
        public static readonly string[] All = Media.Prepend(Default).Append(Custom).Append(None).ToArray();
    }

    public sealed class Hotkey
    {
        /// <summary>"Ctrl+Shift+A" の形。空なら使わない</summary>
        public string Keys { get; set; } = "";
        /// <summary>押したキーをほかのアプリに渡さない</summary>
        public bool Swallow { get; set; } = true;
    }

    public sealed class AppSettings
    {
        // ---- 一般 ----
        /// <summary>auto か言語コード（ja / en …）</summary>
        public string Language { get; set; } = "auto";
        /// <summary>設定画面を閉じても通知領域に残る</summary>
        public bool CloseToTray { get; set; } = true;
        /// <summary>画像の右クリックメニューに「Novasnap」（編集・参考表示）を出す</summary>
        public bool ImageMenu { get; set; } = true;
        /// <summary>起動時に新しい版があるかを GitHub に問い合わせる</summary>
        public bool CheckUpdates { get; set; } = true;

        // ---- ショートカット ----
        public Hotkey HotkeyCapture { get; set; } = new() { Keys = "PrintScreen" };
        public Hotkey HotkeyFull { get; set; } = new() { Keys = "Shift+PrintScreen" };
        public Hotkey HotkeyWindow { get; set; } = new() { Keys = "" };
        public Hotkey HotkeyPin { get; set; } = new() { Keys = "Ctrl+PrintScreen" };

        public Hotkey Of(string action) => action switch
        {
            HotkeyActions.Full => HotkeyFull,
            HotkeyActions.Window => HotkeyWindow,
            HotkeyActions.Pin => HotkeyPin,
            _ => HotkeyCapture,
        };

        // ---- 撮影 ----
        public string DefaultMode { get; set; } = Modes.Rect;
        /// <summary>前に使った撮り方で始める</summary>
        public bool RememberMode { get; set; }
        public string LastMode { get; set; } = Modes.Rect;
        public bool CopyToClipboard { get; set; } = true;
        /// <summary>全画面をすぐ撮る時の範囲: all = すべての画面 / cursor = カーソルのある画面（撮影中の「全画面」はクリックした画面）</summary>
        public string FullScope { get; set; } = "all";
        /// <summary>四角形の撮り方で、画面の中の四角に吸い付く（撮影中のパネルの「スナップ」）</summary>
        public bool SnapRect { get; set; } = true;
        /// <summary>範囲を囲んだ後の操作（<see cref="AfterSelects"/>）</summary>
        public string AfterSelect { get; set; } = AfterSelects.Now;
        /// <summary>囲んだ後のメニューに出す項目（<see cref="SelectActions"/>。並び順）</summary>
        public List<string> SelectItems { get; set; } = SelectActions.All.ToList();

        /// <summary>
        /// chosen は囲んだ後のメニューで選んだ項目。null はすぐ撮る（「撮った後にすること」のとおり）。
        /// 参考表示は保存しないので、ここには来ない
        /// </summary>
        public OutputPlan PlanOutput(string? chosen) => chosen switch
        {
            // メニューで選んだ時は、編集を開く・画面に貼るは選んだ項目で決まる
            SelectActions.Save => new(true, CopyToClipboard, false, false, AfterFolder),
            // 編集は先に保存しない（保存は編集画面で）。開く画面が合図になるので、通知も出さない
            SelectActions.Edit => new(false, CopyToClipboard, true, false, false, Notify: false),
            SelectActions.Copy => new(false, true, false, false, false),
            _ => new(AutoSave, CopyToClipboard, AfterEdit, AfterPin, AfterFolder),
        };

        // ---- 撮った後にすること ----
        /// <summary>CopyToClipboard で置くもの: image = 画像 / path = 保存したファイルのパス</summary>
        public string ClipboardKind { get; set; } = "image";
        public bool AfterEdit { get; set; }
        public bool AfterPin { get; set; }
        public bool AfterFolder { get; set; }
        public List<UserCommand> Commands { get; set; } = new();

        public UserCommand? Command(string? id) => id == null ? null : Commands.FirstOrDefault(c => c.Id == id);

        /// <summary>コマンドを消す。通知のボタン・クリックに割り当てていた分も外す</summary>
        public void RemoveCommand(string id)
        {
            Commands.RemoveAll(c => c.Id == id);
            CleanToastActions();
            CleanQuickItems();
        }

        // ---- 撮影中の上部メニュー ----
        /// <summary>top / bottom / left / right</summary>
        public string BarPosition { get; set; } = "top";
        /// <summary>メニューに出す項目（<see cref="BarActions"/>。並び順）</summary>
        public List<string> BarItems { get; set; } = BarActions.Defaults.ToList();
        /// <summary>メニューに出す撮り方（並び順。数字キーの順）</summary>
        [JsonIgnore] public List<string> BarModes => BarItems.Where(Modes.All.Contains).ToList();
        public bool BarLabels { get; set; } = true;
        /// <summary>ボタンの下にショートカットキーを小さく出す</summary>
        public bool BarKeys { get; set; } = true;
        /// <summary>前の版の「出す撮り方」と「参考表示のボタンを出す」。読んだら BarItems に引き継いで消す</summary>
        [JsonPropertyName("BarModes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? OldBarModes { get; set; }
        [JsonPropertyName("BarPin"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldBarPin { get; set; }
        public bool ShowGuides { get; set; } = true;
        public bool ShowSize { get; set; } = true;
        public bool ShowMagnifier { get; set; } = true;
        /// <summary>選んでいない場所を暗くする強さ（%）</summary>
        public int DimPercent { get; set; } = 40;

        // ---- 長押しの簡易パネル ----
        /// <summary>撮影キーの長押しで、画面の隅に簡易パネルを出す</summary>
        public bool QuickPanel { get; set; } = true;
        /// <summary>長押しとみなすまでの時間（ミリ秒）</summary>
        public int QuickHoldMs { get; set; } = 500;
        public static readonly string[] Corners = { "tl", "tr", "bl", "br" };
        public string QuickCorner { get; set; } = "tr";
        /// <summary>簡易パネルに出すボタン（<see cref="QuickActions"/> と "cmd:id"。並び順）</summary>
        public List<string> QuickItems { get; set; } = QuickActions.Defaults.ToList();

        /// <summary>設定の形の版。古い版の既定のままの値を、読んだ時に新しい既定へ移す</summary>
        public int Version { get; set; }
        public const int CurrentVersion = 2;

        // ---- 画像のドラッグ＆ドロップ ----
        /// <summary>split = 落とした位置で編集か参考表示 / ask = 落とした後に選ぶ窓</summary>
        public string DropStyle { get; set; } = "split";
        /// <summary>lr = 左右 / tb = 上下</summary>
        public string DropSplit { get; set; } = "lr";
        /// <summary>左（上）の側: edit / pin</summary>
        public string DropFirst { get; set; } = "edit";
        /// <summary>左（上）の側の広さ（%）</summary>
        public int DropRatio { get; set; } = 50;

        // ---- 保存 ----
        public bool AutoSave { get; set; } = true;
        /// <summary>空なら 画像フォルダ\Novasnap</summary>
        public string SaveDir { get; set; } = "";
        /// <summary>png / jpg / bmp</summary>
        public string Format { get; set; } = "png";
        public int JpegQuality { get; set; } = 92;
        public string NamePattern { get; set; } = "Novasnap_{date}_{time}";
        public bool MonthFolder { get; set; } = true;
        /// <summary>月のフォルダ名（日付の書式）</summary>
        public string MonthFormat { get; set; } = "yyyy-MM";
        public bool AppFolder { get; set; } = true;
        /// <summary>month-app（月の中にアプリ） / app-month（アプリの中に月）</summary>
        public string FolderOrder { get; set; } = "month-app";
        /// <summary>全画面・アプリが決まらない時のフォルダ名</summary>
        public string MainFolder { get; set; } = "Main";
        /// <summary>アプリの名前: title = アプリの表示名 / process = 実行ファイル名</summary>
        public string AppNameFrom { get; set; } = "title";

        // ---- 通知 ----
        public bool Toast { get; set; } = true;
        public static readonly string[] ToastPositions = { "tl", "tc", "tr", "bl", "bc", "br" };
        public string ToastPosition { get; set; } = "br";
        /// <summary>消えるまでの秒数。0 は自分で閉じるまで消えない</summary>
        public int ToastSeconds { get; set; } = 5;
        /// <summary>side = 左に見本 / big = 上に大きく / text = 文字だけ</summary>
        public string ToastLayout { get; set; } = "side";
        public int ToastWidth { get; set; } = 360;
        public int ToastOpacity { get; set; } = 100;
        /// <summary>画面の端からの距離（画素。拡大率を掛ける前）</summary>
        public int ToastMargin { get; set; }
        public bool ToastShowName { get; set; } = true;
        public bool ToastShowFolder { get; set; } = true;
        public bool ToastShowSize { get; set; } = true;
        /// <summary>通知に出すボタンと並び順（<see cref="ToastActions"/>）</summary>
        public List<string> ToastButtons { get; set; } = ToastActions.DefaultButtons.ToList();
        public string ToastClick { get; set; } = ToastActions.Folder;
        public string ToastRightClick { get; set; } = ToastActions.Close;
        public string ToastMiddleClick { get; set; } = ToastActions.None;
        /// <summary>前の版の「画像の見本を出す」。読んだら ToastLayout に引き継いで消す</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ToastThumbnail { get; set; }
        /// <summary>録画・画面共有に通知を映す</summary>
        public bool ToastCapture { get; set; }
        /// <summary>capture = 撮った画面 / primary = メインの画面</summary>
        public string ToastMonitor { get; set; } = "capture";
        /// <summary>通知と一緒に鳴らす音（<see cref="Sounds"/>）</summary>
        public string NotifySound { get; set; } = Sounds.Default;
        /// <summary>NotifySound が custom の時に鳴らす音声ファイル</summary>
        public string NotifySoundFile { get; set; } = "";
        /// <summary>0〜100（%）</summary>
        public int NotifySoundVolume { get; set; } = 100;

        /// <summary>前の版の「撮影の効果音」。読んだら引き継いで消す（<see cref="Normalize"/>）</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CaptureSound { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CaptureSoundFile { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? CaptureSoundVolume { get; set; }

        // ---- 参考表示 ----
        public int PinOpacity { get; set; } = 100;
        public bool PinBorder { get; set; } = true;
        public bool PinTopmost { get; set; } = true;
        /// <summary>拡大しても画素をぼかさない（ドット絵向け）</summary>
        public bool PinCrisp { get; set; }
        /// <summary>回転・反転を使う</summary>
        public bool PinTurn { get; set; }

        // ---- 見た目 ----
        public string BaseMode { get; set; } = "dark";
        public int AccentHue { get; set; }
        public int AccentSat { get; set; } = 90;
        public int AccentLight { get; set; }
        /// <summary>設定画面・簡易パネル・通知の背景の画像。空なら無し</summary>
        public string PanelImage { get; set; } = "";
        /// <summary>背景画像の不透明度（%）</summary>
        public int PanelImageOpacity { get; set; } = 40;
        public string UiFont { get; set; } = "";
        public double FontSize { get; set; } = 13;
        /// <summary>設定画面のタブの場所: left / top</summary>
        public string NavPosition { get; set; } = "left";

        // ---- エディタ ----
        // 色と太さは、ペン・図形・テキストの分類ごとに「次に書く時の値」を覚える
        public const string DefaultEditorColor = "#FFFF3B30";
        public const int RecentColorCount = 8;
        public string EditorPenColor { get; set; } = DefaultEditorColor;
        public double EditorPenWidth { get; set; } = 4;
        public string EditorShapeColor { get; set; } = DefaultEditorColor;
        public double EditorShapeWidth { get; set; } = 4;
        public string EditorTextColor { get; set; } = DefaultEditorColor;
        public double EditorFontSize { get; set; } = 24;
        public string EditorFont { get; set; } = "";
        /// <summary>カラーパネルで使った色（新しい順）</summary>
        public List<string> EditorRecentColors { get; set; } = new();
        public const string NoColor = "#00000000";
        /// <summary>枠・丸の塗りと、文字の背景。透明度が 0 なら無し</summary>
        public string EditorShapeFill { get; set; } = NoColor;
        public string EditorTextFill { get; set; } = NoColor;
        /// <summary>吹き出しの中の色</summary>
        public string EditorBalloonFill { get; set; } = "#FFFFFFFF";
        /// <summary>solid / dash / dot</summary>
        public string EditorDash { get; set; } = "solid";
        public double EditorRadius { get; set; }
        public bool EditorShapeShadow { get; set; }
        public bool EditorTextShadow { get; set; }
        public bool EditorTextOutline { get; set; }
        public bool EditorBothEnds { get; set; }
        public double EditorMosaic { get; set; } = 14;
        public double EditorBlur { get; set; } = 12;
        /// <summary>大きさを変える時の形式。smooth（なめらか）/ pixel（くっきり）/ gap（画素の間に隙間）</summary>
        public string EditorResizeMode { get; set; } = "smooth";
        public int EditorGapWidth { get; set; } = 1;
        /// <summary>隙間の色。clear（透明）/ black / white</summary>
        public string EditorGapColor { get; set; } = "clear";

        /// <summary>エディタで覚える値だけを写す（画像を開くだけの起動が、ほかの設定を古い値で書き戻さないように）</summary>
        public void CopyEditorFrom(AppSettings from)
        {
            EditorPenColor = from.EditorPenColor;
            EditorPenWidth = from.EditorPenWidth;
            EditorShapeColor = from.EditorShapeColor;
            EditorShapeWidth = from.EditorShapeWidth;
            EditorTextColor = from.EditorTextColor;
            EditorFontSize = from.EditorFontSize;
            EditorFont = from.EditorFont;
            EditorRecentColors = from.EditorRecentColors.ToList();
            EditorShapeFill = from.EditorShapeFill;
            EditorTextFill = from.EditorTextFill;
            EditorBalloonFill = from.EditorBalloonFill;
            EditorDash = from.EditorDash;
            EditorRadius = from.EditorRadius;
            EditorShapeShadow = from.EditorShapeShadow;
            EditorTextShadow = from.EditorTextShadow;
            EditorTextOutline = from.EditorTextOutline;
            EditorBothEnds = from.EditorBothEnds;
            EditorMosaic = from.EditorMosaic;
            EditorBlur = from.EditorBlur;
            EditorResizeMode = from.EditorResizeMode;
            EditorGapWidth = from.EditorGapWidth;
            EditorGapColor = from.EditorGapColor;
        }

        /// <summary>無くなったコマンドや知らない名前を、簡易パネルのボタンから外す</summary>
        private void CleanQuickItems() => QuickItems = (QuickItems ?? QuickActions.Defaults.ToList())
            .Where(a => a != null && (QuickActions.All.Contains(a) || Command(ToastActions.CommandId(a)) != null)).Distinct().ToList();

        /// <summary>上部メニューの項目を直す。撮り方は最低 1 つ残す</summary>
        private void NormalizeBar()
        {
            if (OldBarModes != null || OldBarPin != null)
            {
                BarItems = (OldBarModes ?? Modes.All.ToList())
                    .Append(BarActions.Snap).Concat(OldBarPin == false ? Array.Empty<string>() : new[] { BarActions.Pin })
                    .Append(BarActions.Hide).ToList();
                OldBarModes = null;
                OldBarPin = null;
            }
            BarItems = (BarItems ?? BarActions.Defaults.ToList()).Where(BarActions.All.Contains).Distinct().ToList();
            if (BarModes.Count == 0) BarItems = Modes.All.Concat(BarItems).ToList();
        }

        /// <summary>無くなったコマンドや知らない名前を、通知のボタン・クリックから外す</summary>
        private void CleanToastActions()
        {
            bool Known(string a, string[] builtIn) => builtIn.Contains(a) || Command(ToastActions.CommandId(a)) != null;
            ToastButtons = (ToastButtons ?? ToastActions.DefaultButtons.ToList()).Where(a => a != null && Known(a, ToastActions.Buttons)).Distinct().ToList();
            if (ToastClick == null || !Known(ToastClick, ToastActions.Clicks)) ToastClick = ToastActions.Folder;
            if (ToastRightClick == null || !Known(ToastRightClick, ToastActions.Clicks)) ToastRightClick = ToastActions.Close;
            if (ToastMiddleClick == null || !Known(ToastMiddleClick, ToastActions.Clicks)) ToastMiddleClick = ToastActions.None;
        }

        public void AddRecentColor(string color) =>
            EditorRecentColors = EditorRecentColors.Prepend(color).Where(IsColor).Distinct(StringComparer.OrdinalIgnoreCase).Take(RecentColorCount).ToList();

        private static bool IsColor(string? c) => c != null && Regex.IsMatch(c, "^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$");

        private static string ColorOrDefault(string? c) => IsColor(c) ? c! : DefaultEditorColor;

        /// <summary>読み込んだ値のおかしい所を直す</summary>
        public AppSettings Normalize()
        {
            HotkeyCapture ??= new(); HotkeyFull ??= new(); HotkeyWindow ??= new(); HotkeyPin ??= new();
            foreach (var h in new[] { HotkeyCapture, HotkeyFull, HotkeyWindow, HotkeyPin }) h.Keys ??= "";
            Language ??= "auto";
            SaveDir ??= "";
            UiFont ??= "";
            EditorFont ??= "";
            if (BaseMode is not ("dark" or "light")) BaseMode = "dark";
            if (ToastMonitor is not ("capture" or "primary")) ToastMonitor = "capture";
            if (AppNameFrom is not ("title" or "process")) AppNameFrom = "title";
            EditorPenColor = ColorOrDefault(EditorPenColor);
            EditorShapeColor = ColorOrDefault(EditorShapeColor);
            EditorTextColor = ColorOrDefault(EditorTextColor);
            EditorPenWidth = System.Math.Clamp(EditorPenWidth, 1, 30);
            EditorShapeWidth = System.Math.Clamp(EditorShapeWidth, 1, 30);
            EditorFontSize = System.Math.Clamp(EditorFontSize, 10, 96);
            EditorRecentColors = (EditorRecentColors ?? new()).Where(IsColor).Distinct(StringComparer.OrdinalIgnoreCase).Take(RecentColorCount).ToList();
            NormalizeBar();
            if (Version < CurrentVersion)
            {
                if (QuickItems != null && QuickItems.SequenceEqual(QuickActions.OldDefaults))
                {
                    QuickItems = QuickActions.Defaults.ToList();
                    if (QuickCorner == "br") QuickCorner = "tr";
                }
                Version = CurrentVersion;
            }
            if (!Corners.Contains(QuickCorner)) QuickCorner = "tr";
            PanelImage ??= "";
            PanelImageOpacity = System.Math.Clamp(PanelImageOpacity, 0, 100);
            QuickHoldMs = System.Math.Clamp(QuickHoldMs, 200, 1500);
            if (DropStyle is not ("split" or "ask")) DropStyle = "split";
            if (DropSplit is not ("lr" or "tb")) DropSplit = "lr";
            if (DropFirst is not ("edit" or "pin")) DropFirst = "edit";
            DropRatio = System.Math.Clamp(DropRatio, 20, 80);
            if (!Modes.All.Contains(DefaultMode)) DefaultMode = Modes.Rect;
            if (!Modes.All.Contains(LastMode)) LastMode = Modes.Rect;
            if (Format is not ("png" or "jpg" or "bmp")) Format = "png";
            if (FullScope is not ("all" or "cursor")) FullScope = "all";
            if (AfterSelect is not (AfterSelects.Now or AfterSelects.Menu)) AfterSelect = AfterSelects.Now;
            SelectItems = (SelectItems ?? new()).Where(SelectActions.All.Contains).Distinct().ToList();
            if (SelectItems.Count == 0) SelectItems = SelectActions.All.ToList();
            // 自分のファイルと「鳴らさない」を選んでいた時だけ引き継ぐ（内蔵の音は無くなった）
            if (CaptureSound is Sounds.Custom or Sounds.None)
            {
                NotifySound = CaptureSound;
                NotifySoundFile = CaptureSoundFile ?? "";
                NotifySoundVolume = CaptureSoundVolume ?? NotifySoundVolume;
            }
            CaptureSound = CaptureSoundFile = null;
            CaptureSoundVolume = null;
            if (!Sounds.All.Contains(NotifySound)) NotifySound = Sounds.Default;
            NotifySoundFile ??= "";
            NotifySoundVolume = System.Math.Clamp(NotifySoundVolume, 0, 100);
            if (BarPosition is not ("top" or "bottom" or "left" or "right")) BarPosition = "top";
            if (!ToastPositions.Contains(ToastPosition)) ToastPosition = "br";
            if (ToastThumbnail == false) ToastLayout = "text";
            ToastThumbnail = null;
            if (ToastLayout is not ("side" or "big" or "text")) ToastLayout = "side";
            ToastWidth = System.Math.Clamp(ToastWidth, 280, 640);
            ToastOpacity = System.Math.Clamp(ToastOpacity, 40, 100);
            ToastMargin = System.Math.Clamp(ToastMargin, 0, 200);
            if (ClipboardKind is not ("image" or "path")) ClipboardKind = "image";
            Commands = (Commands ?? new()).Where(c => c != null).Select(c => c.Normalize()).ToList();
            foreach (var same in Commands.GroupBy(c => c.Id).SelectMany(g => g.Skip(1)).ToList()) same.Id = UserCommand.NewId();
            CleanToastActions();
            CleanQuickItems();
            EditorShapeFill = IsColor(EditorShapeFill) ? EditorShapeFill : NoColor;
            EditorTextFill = IsColor(EditorTextFill) ? EditorTextFill : NoColor;
            EditorBalloonFill = IsColor(EditorBalloonFill) ? EditorBalloonFill : "#FFFFFFFF";
            if (EditorDash is not ("solid" or "dash" or "dot")) EditorDash = "solid";
            EditorRadius = System.Math.Clamp(EditorRadius, 0, 40);
            EditorMosaic = System.Math.Clamp(EditorMosaic, 4, 60);
            EditorBlur = System.Math.Clamp(EditorBlur, 4, 60);
            if (EditorResizeMode is not ("smooth" or "pixel" or "gap")) EditorResizeMode = "smooth";
            EditorGapWidth = System.Math.Clamp(EditorGapWidth, 1, 64);
            if (EditorGapColor is not ("clear" or "black" or "white")) EditorGapColor = "clear";
            if (FolderOrder is not ("month-app" or "app-month")) FolderOrder = "month-app";
            if (NavPosition is not ("left" or "top")) NavPosition = "left";
            DimPercent = System.Math.Clamp(DimPercent, 0, 80);
            JpegQuality = System.Math.Clamp(JpegQuality, 30, 100);
            ToastSeconds = System.Math.Clamp(ToastSeconds, 0, 60);
            PinOpacity = System.Math.Clamp(PinOpacity, 20, 100);
            FontSize = System.Math.Clamp(FontSize, 10, 18);
            AccentHue = System.Math.Clamp(AccentHue, -180, 180);
            AccentSat = System.Math.Clamp(AccentSat, 0, 100);
            AccentLight = System.Math.Clamp(AccentLight, -20, 20);
            if (string.IsNullOrWhiteSpace(NamePattern)) NamePattern = "Novasnap_{date}_{time}";
            if (string.IsNullOrWhiteSpace(MonthFormat)) MonthFormat = "yyyy-MM";
            if (string.IsNullOrWhiteSpace(MainFolder)) MainFolder = "Main";
            return this;
        }
    }
}
