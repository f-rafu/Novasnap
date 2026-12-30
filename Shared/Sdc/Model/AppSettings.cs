namespace ScreenDataCalc.Model
{
    /// <summary>ツール全体の設定（見た目・ホットキー）</summary>
    public sealed class AppSettings
    {
        /// <summary>基本フォント（空なら既定）</summary>
        public string UiFont { get; set; } = "";
        /// <summary>数字・式のフォント（空なら既定）</summary>
        public string NumFont { get; set; } = "";
        public double FontSize { get; set; } = 12.5;
        /// <summary>dark / light</summary>
        public string BaseMode { get; set; } = "dark";
        /// <summary>アクセント色の色相のずらし（-180〜180）</summary>
        public int AccentHue { get; set; }

        public string HotkeyToggle { get; set; } = "Ctrl+Alt+F9";
        public string HotkeyOnce { get; set; } = "Ctrl+Alt+F10";
        public string HotkeyManual { get; set; } = "Ctrl+Alt+F11";

        public string LastProfile { get; set; } = "";
        public bool Topmost { get; set; }
        public double WinLeft { get; set; } = double.NaN;
        public double WinTop { get; set; } = double.NaN;
        public double WinWidth { get; set; } = 1200;
        public double WinHeight { get; set; } = 760;
        /// <summary>右の設定欄の幅</summary>
        public double InspectorWidth { get; set; } = 380;
        /// <summary>ブロックキャンバスの拡大率</summary>
        public double BlockZoom { get; set; } = 1.0;
    }
}
