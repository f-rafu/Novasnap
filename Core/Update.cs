using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Novasnap
{
    /// <summary>配布しているファイル 1 つ</summary>
    public sealed record UpdateAsset(string Name, string Url, long Size);

    /// <summary>
    /// 公開されている一番新しい版。Zip は今の種類（.NET 同梱・軽量）に合うもの、
    /// Manifest と Signature は署名した一覧とその署名（<see cref="UpdateManifest"/>）
    /// </summary>
    public sealed record UpdateInfo(Version Version, string PageUrl, UpdateAsset? Zip, UpdateAsset? Manifest, UpdateAsset? Signature)
    {
        public bool Signed => Manifest != null && Signature != null;
    }

    /// <summary>GitHub のリリースから新しい版を読み取る（通信はしない）</summary>
    public static class UpdateRelease
    {
        public const string Repo = "f-rafu/Nonasnap";
        public const string SiteUrl = "https://github.com/" + Repo;
        public const string LatestUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public const string PageUrl = "https://github.com/" + Repo + "/releases/latest";
        /// <summary>配布の種類。publish.ps1 が入れる（開発ビルドは空）</summary>
        public const string Full = "full", Lite = "lite";

        /// <summary>通信してよい行き先。転送された先もここで確かめる</summary>
        public static bool Allowed(Uri url) => url.IsAbsoluteUri && url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort
            && (url.Host is "github.com" or "api.github.com" || url.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));

        /// <summary>"v1.2.0" や "1.2" を 3 つ組の版にする。読めなければ null</summary>
        public static Version? ParseVersion(string? tag)
        {
            var text = tag?.Trim().TrimStart('v', 'V') ?? "";
            int extra = text.IndexOfAny(new[] { '-', '+', ' ' });
            if (extra >= 0) text = text[..extra];
            return Version.TryParse(text, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
        }

        /// <summary>releases/latest の返事を読む。版が読めなければ null。ファイルは github.com のものだけ使う</summary>
        public static UpdateInfo? Parse(string json, string flavor)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (ParseVersion(Text(root, "tag_name")) is not { } version) return null;
                var assets = new List<UpdateAsset>();
                if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var a in list.EnumerateArray())
                    {
                        var (name, url) = (Text(a, "name"), Text(a, "browser_download_url"));
                        if (name == null || url == null || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) continue;
                        long size = a.TryGetProperty("size", out var n) && n.TryGetInt64(out var bytes) ? bytes : 0;
                        assets.Add(new UpdateAsset(name, url, size));
                    }
                bool lite = flavor == Lite;
                var zip = assets.FirstOrDefault(a => a.Name.StartsWith("Novasnap-", StringComparison.OrdinalIgnoreCase)
                    && a.Name.EndsWith(lite ? "-win-x64-lite.zip" : "-win-x64.zip", StringComparison.OrdinalIgnoreCase));
                UpdateAsset? Named(string name) => assets.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                return new UpdateInfo(version, PageUrl, zip, Named(UpdateManifest.Name), Named(UpdateManifest.SignatureName));
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
        }

        private static string? Text(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    /// <summary>
    /// 展開した新しい版を、今のフォルダへ入れる。動いている exe は消せないので、名前を変えてから置く。
    /// 変えた元のファイルは、次の起動で <see cref="Clean"/> が消す
    /// </summary>
    public static class UpdateFiles
    {
        public const string ExeName = "Novasnap.exe";
        private const string OldSuffix = ".novasnap-old";
        /// <summary>配布の形のまま置かれているフォルダの目印</summary>
        private const string Marker = "THIRD-PARTY-NOTICES.txt";

        /// <summary>
        /// exe は exePath（名前を変えていても）へ。ほかのファイルは、配布の形のフォルダの時だけ入れる
        /// （exe だけを別の場所へ移した人の、同じ名前のファイルを上書きしないため）。失敗したら元に戻して投げる
        /// </summary>
        public static void Apply(string source, string exePath)
        {
            var folder = Path.GetDirectoryName(exePath)!;
            bool package = File.Exists(Path.Combine(folder, Marker));
            var done = new List<(string Target, string? Backup)>();
            try
            {
                foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(source, file);
                    bool exe = relative.Equals(ExeName, StringComparison.OrdinalIgnoreCase);
                    if (!exe && !package) continue;
                    var target = exe ? exePath : Path.Combine(folder, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string? backup = null;
                    if (File.Exists(target))
                    {
                        backup = $"{target}.{DateTime.UtcNow.Ticks}{OldSuffix}";
                        File.Move(target, backup);
                    }
                    done.Add((target, backup));
                    File.Copy(file, target);
                }
            }
            catch
            {
                for (int i = done.Count - 1; i >= 0; i--)
                {
                    var (target, backup) = done[i];
                    try
                    {
                        if (File.Exists(target)) File.Delete(target);
                        if (backup != null) File.Move(backup, target);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // 戻せない分は残す
                }
                throw;
            }
        }

        /// <summary>前の版の残り（名前を変えた元のファイル）を消す。使用中の分は次の機会に</summary>
        public static void Clean(string folder)
        {
            foreach (var dir in new[] { folder, Path.Combine(folder, "licenses") })
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (var file in Directory.GetFiles(dir, "*" + OldSuffix))
                    {
                        try { File.Delete(file); }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
