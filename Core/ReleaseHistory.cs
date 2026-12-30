using System;

namespace Novasnap
{
    /// <summary>
    /// 版ごとの変更点。文は言語ファイルの history.&lt;版&gt;（1 行に 1 項目）。
    /// 版を上げる時は、ここと 5 言語の両方に足す
    /// </summary>
    public static class ReleaseHistory
    {
        /// <summary>新しい順</summary>
        public static readonly string[] Versions = { "1.3.0", "1.2.1", "1.2.0", "1.1.0" };

        public static string[] Items(string version) =>
            Loc.T("history." + version).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
