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

    /// <summary>ショートカットキーで始める動作</summary>
    public static class HotkeyActions
    {
        public const string Capture = "capture", Full = "full", Window = "window", Pin = "pin";
        public static readonly string[] All = { Capture, Full, Window, Pin };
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
        /// <summary>画像の右クリックメニューに「Novasnap（編集）」を出す</summary>
        public bool ImageMenu { get; set; } = true;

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

        // ---- 撮影中の簡易パネル ----
        /// <summary>top / bottom / left / right</summary>
        public string BarPosition { get; set; } = "top";
        /// <summary>パネルに出す撮り方（並び順）</summary>
        public List<string> BarModes { get; set; } = Modes.All.ToList();
        public bool BarLabels { get; set; } = true;
        public bool BarPin { get; set; } = true;
        public bool ShowGuides { get; set; } = true;
        public bool ShowSize { get; set; } = true;
        public bool ShowMagnifier { get; set; } = true;
        /// <summary>選んでいない場所を暗くする強さ（%）</summary>
        public int DimPercent { get; set; } = 40;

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
        /// <summary>tl / tr / bl / br</summary>
        public string ToastPosition { get; set; } = "br";
        public int ToastSeconds { get; set; } = 5;
        public bool ToastThumbnail { get; set; } = true;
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

        // ---- 見た目 ----
        public string BaseMode { get; set; } = "dark";
        public int AccentHue { get; set; }
        public int AccentSat { get; set; } = 90;
        public int AccentLight { get; set; }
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
            BarModes = (BarModes ?? new()).Where(m => Modes.All.Contains(m)).Distinct().ToList();
            if (BarModes.Count == 0) BarModes = Modes.All.ToList();
            if (!Modes.All.Contains(DefaultMode)) DefaultMode = Modes.Rect;
            if (!Modes.All.Contains(LastMode)) LastMode = Modes.Rect;
            if (Format is not ("png" or "jpg" or "bmp")) Format = "png";
            if (FullScope is not ("all" or "cursor")) FullScope = "all";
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
            if (ToastPosition is not ("tl" or "tr" or "bl" or "br")) ToastPosition = "br";
            if (FolderOrder is not ("month-app" or "app-month")) FolderOrder = "month-app";
            if (NavPosition is not ("left" or "top")) NavPosition = "left";
            DimPercent = System.Math.Clamp(DimPercent, 0, 80);
            JpegQuality = System.Math.Clamp(JpegQuality, 30, 100);
            ToastSeconds = System.Math.Clamp(ToastSeconds, 1, 60);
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
