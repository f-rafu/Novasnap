using System;
using System.Linq;

namespace Novasnap.Model
{
    /// <summary>自分のコマンド 1 つ（撮った画像を渡して、外のプログラムを動かす）</summary>
    public sealed class UserCommand
    {
        public static readonly string[] Captures = { HotkeyActions.Capture, HotkeyActions.Full, HotkeyActions.Window };

        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Program { get; set; } = "";
        /// <summary>引数。{file} などの記号は撮った時の値に置き換わる（<see cref="CommandLine"/>）</summary>
        public string Args { get; set; } = "\"{file}\"";
        /// <summary>撮った後に毎回動かす</summary>
        public bool AfterCapture { get; set; }
        /// <summary>プログラムの窓を出さない</summary>
        public bool Hidden { get; set; }
        /// <summary>終わるのを待って、出力した文字をクリップボードに置く</summary>
        public bool CopyOutput { get; set; }
        /// <summary>撮ってすぐこのコマンドを動かすショートカット</summary>
        public Hotkey Hotkey { get; set; } = new() { Keys = "" };
        /// <summary>そのキーでの撮り方: capture = 囲む / full = 全画面 / window = 使っている窓</summary>
        public string Capture { get; set; } = HotkeyActions.Capture;

        public static string NewId() => Guid.NewGuid().ToString("N")[..8];

        public UserCommand Normalize()
        {
            if (string.IsNullOrWhiteSpace(Id)) Id = NewId();
            Name ??= "";
            Program ??= "";
            Args ??= "";
            Hotkey ??= new() { Keys = "" };
            Hotkey.Keys ??= "";
            if (!Captures.Contains(Capture)) Capture = HotkeyActions.Capture;
            return this;
        }
    }
}
