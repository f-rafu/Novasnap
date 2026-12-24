using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace Novasnap
{
    /// <summary>
    /// 画面の文字。内蔵の言語ファイル（Core/lang/*.json）に、%AppData%\Novasnap\lang\*.json を重ねる
    /// （直したいキーだけ書けばよい。新しい言語も足せる）。無いキーは英語 → 日本語の順で探す
    /// </summary>
    public static class Loc
    {
        private const string Prefix = "lang.";
        private static Dictionary<string, string> _current = new();

        public static string Code { get; private set; } = "ja";

        public static IEnumerable<string> BuiltIn =>
            typeof(Loc).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(Prefix) && n.EndsWith(".json"))
                .Select(n => n[Prefix.Length..^5]);

        /// <summary>選べる言語（コードと、その言語での呼び名）</summary>
        public static IReadOnlyList<(string Code, string Name)> Available(string? userDir = null)
        {
            var codes = BuiltIn.ToList();
            foreach (var f in UserFiles(userDir))
            {
                var c = Path.GetFileNameWithoutExtension(f);
                if (!codes.Contains(c, StringComparer.OrdinalIgnoreCase)) codes.Add(c);
            }
            string[] order = { "ja", "en", "zh-CN", "zh-TW", "ko" };
            return codes.OrderBy(c => Array.IndexOf(order, c) is var i && i >= 0 ? i : order.Length).ThenBy(c => c)
                .Select(c => (c, Table(c, userDir).GetValueOrDefault("_name", c))).ToList();
        }

        /// <summary>設定の値（auto かコード）と Windows の表示言語から、使う言語を決める</summary>
        public static string Resolve(string? setting, string uiCulture, IEnumerable<string> codes)
        {
            var list = codes.ToList();
            string? Find(string c) => list.FirstOrDefault(x => x.Equals(c, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(setting) && setting != "auto" && Find(setting) is { } chosen) return chosen;
            if (Find(uiCulture) is { } exact) return exact;
            var lang = uiCulture.Split('-')[0].ToLowerInvariant();
            if (lang == "zh")
            {
                bool traditional = new[] { "-TW", "-HK", "-MO", "Hant" }.Any(t => uiCulture.Contains(t, StringComparison.OrdinalIgnoreCase));
                if (Find(traditional ? "zh-TW" : "zh-CN") is { } zh) return zh;
            }
            return Find(lang) ?? Find("en") ?? "ja";
        }

        public static void Load(string? setting, string? userDir = null, string? uiCulture = null)
        {
            var codes = Available(userDir).Select(a => a.Code);
            Code = Resolve(setting, uiCulture ?? CultureInfo.CurrentUICulture.Name, codes);
            var table = Table("ja", userDir);
            foreach (var (k, v) in Table("en", userDir)) table[k] = v;
            if (Code != "en")
                foreach (var (k, v) in Table(Code, userDir)) table[k] = v;
            _current = table;
        }

        public static string T(string key)
        {
            if (_current.Count == 0) Load("ja");
            return _current.TryGetValue(key, out var v) ? v : key;
        }

        public static string T(string key, params object?[] args)
        {
            var f = T(key);
            try { return string.Format(CultureInfo.CurrentCulture, f, args); }
            catch (FormatException) { return f; }
        }

        /// <summary>1 つの言語の表（内蔵 + 自分のファイル）</summary>
        public static Dictionary<string, string> Table(string code, string? userDir = null)
        {
            var table = new Dictionary<string, string>();
            var name = typeof(Loc).Assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.Equals(Prefix + code + ".json", StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                using var s = typeof(Loc).Assembly.GetManifestResourceStream(name)!;
                using var r = new StreamReader(s);
                Merge(table, r.ReadToEnd());
            }
            foreach (var f in UserFiles(userDir))
                if (Path.GetFileNameWithoutExtension(f).Equals(code, StringComparison.OrdinalIgnoreCase))
                {
                    try { Merge(table, File.ReadAllText(f)); }
                    // 形が違う JSON（配列など）は InvalidOperationException になる
                    catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
                }
            return table;
        }

        private static void Merge(Dictionary<string, string> table, string json)
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) table[p.Name] = p.Value.GetString()!;
        }

        private static IEnumerable<string> UserFiles(string? dir)
        {
            try { return dir != null && Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json") : Array.Empty<string>(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
        }
    }
}
