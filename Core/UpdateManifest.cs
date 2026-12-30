using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Novasnap
{
    /// <summary>署名した一覧の 1 ファイル</summary>
    public sealed record ManifestFile(string Name, long Size, string Sha256);

    /// <summary>確かめた結果。File が null なら、Error は文言のキー</summary>
    public readonly record struct ManifestResult(ManifestFile? File, string? Error);

    /// <summary>
    /// リリースに付ける署名した一覧（update.json と update.json.sig）。ファイルと同じ場所の SHA-256 だけでは
    /// リリースを作れる人を止められないので、手元の秘密鍵で署名し、アプリに入れた公開鍵で確かめる（ECDSA P-256）
    /// </summary>
    public static class UpdateManifest
    {
        public const string Name = "update.json", SignatureName = "update.json.sig";
        private const string App = "Novasnap";
        /// <summary>受け取る zip の大きさの上限</summary>
        public const long MaxZip = 300L * 1024 * 1024;

        private sealed record Body(string App, string Version, List<ManifestFile> Files);

        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

        public static byte[] Create(Version version, IEnumerable<ManifestFile> files) =>
            JsonSerializer.SerializeToUtf8Bytes(new Body(App, version.ToString(3), files.ToList()), Json);

        public static string Sign(byte[] manifest, ECDsa key) => Convert.ToBase64String(key.SignData(manifest, HashAlgorithmName.SHA256));

        /// <summary>署名が、公開鍵のどれかで通るか</summary>
        public static bool SignedBy(byte[] manifest, string signature, IEnumerable<string> publicKeys)
        {
            byte[] sign;
            try { sign = Convert.FromBase64String(signature.Trim()); }
            catch (FormatException) { return false; }
            foreach (var text in publicKeys)
            {
                try
                {
                    using var key = ECDsa.Create();
                    key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(text), out _);
                    if (key.VerifyData(manifest, sign, HashAlgorithmName.SHA256)) return true;
                }
                catch (Exception e) when (e is CryptographicException or FormatException) { }   // 壊れた鍵は使わない
            }
            return false;
        }

        /// <summary>署名 → アプリ名と版 → ファイルの順に確かめて、zip の大きさとハッシュを返す</summary>
        public static ManifestResult Check(byte[] manifest, string signature, IEnumerable<string> publicKeys, Version expected, string zip)
        {
            if (!SignedBy(manifest, signature, publicKeys)) return new(null, "update.badSignature");
            Body? body;
            try { body = JsonSerializer.Deserialize<Body>(manifest, Json); }
            catch (JsonException) { body = null; }
            // 版が違うものは、古い版の一覧を新しい版として出し直されたもの
            if (body is not { App: App } || UpdateRelease.ParseVersion(body.Version) != expected) return new(null, "update.badSignature");
            var file = body.Files?.FirstOrDefault(f => f?.Name != null && f.Name.Equals(zip, StringComparison.OrdinalIgnoreCase));
            if (file?.Sha256 == null) return new(null, "update.noAsset");
            return file.Size is > 0 and <= MaxZip ? new(file, null) : new(null, "update.tooLarge");
        }

        /// <summary>アプリに入れた公開鍵（常用と予備）。鍵を作る前は空で、自動の入れ替えはしない</summary>
        public static IReadOnlyList<string> Keys { get; } = ReadKeys();

        private static List<string> ReadKeys()
        {
            using var stream = typeof(UpdateManifest).Assembly.GetManifestResourceStream("update-keys.txt");
            return stream == null ? new() : ParseKeys(new StreamReader(stream).ReadToEnd());
        }

        /// <summary>1 行に 1 つ。# の行は説明</summary>
        public static List<string> ParseKeys(string text) =>
            text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
    }
}
