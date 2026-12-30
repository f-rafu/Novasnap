using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Novasnap;

// keygen [--public <file>]           常用と予備の鍵を作り、公開鍵を Core/update-keys.txt へ書く
// sign <dir> <version> [--spare]     dir の zip の一覧（update.json）を作って署名する
// 秘密鍵は %USERPROFILE%\.novasnap（NOVASNAP_KEY_DIR で変えられる）。パスフレーズで暗号にして置く

Console.OutputEncoding = Encoding.UTF8;
var folder = Environment.GetEnvironmentVariable("NOVASNAP_KEY_DIR") is { Length: > 0 } custom
    ? custom
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".novasnap");
string main = Path.Combine(folder, "update-key.pem"), spare = Path.Combine(folder, "update-key-spare.pem");

try
{
    switch (args.FirstOrDefault())
    {
        case "keygen": return KeyGen();
        case "sign" when args.Length >= 3: return Sign(args[1], args[2], args.Contains("--spare") ? spare : main);
        default:
            Console.Error.WriteLine("使い方: keygen | sign <フォルダ> <版> [--spare]");
            return 2;
    }
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
{
    Console.Error.WriteLine("失敗: " + e.Message);
    return 1;
}

int KeyGen()
{
    var keys = args.ToList().IndexOf("--public") is var i && i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : DefaultKeysFile();
    if (File.Exists(main) || File.Exists(spare))
        throw new InvalidOperationException($"鍵がもうある: {folder}（作り直すと、配った版へ更新を届けられなくなる）");
    var lines = new List<string>
    {
        "# 更新の署名を確かめる公開鍵（1 行に 1 つ。1 つ目が常用、2 つ目が予備）。秘密鍵はここに置かない。",
    };
    // 途中で打ち間違えても鍵が片方だけ残らないように、先に 2 つとも聞く
    var passwords = new[] { (main, NewPassword("常用の鍵")), (spare, NewPassword("予備の鍵")) };
    Directory.CreateDirectory(folder);
    foreach (var (path, password) in passwords)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pbe = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000);
        File.WriteAllText(path, key.ExportEncryptedPkcs8PrivateKeyPem(password, pbe));
        lines.Add(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    }
    File.WriteAllText(keys, string.Join("\n", lines) + "\n");
    Console.WriteLine($"秘密鍵: {folder}\n公開鍵: {keys}（コミットする）");
    Console.WriteLine("予備の鍵 update-key-spare.pem は USB などへ移して、この PC からは消す。パスフレーズも別に控える。");
    return 0;
}

int Sign(string dir, string versionText, string keyPath)
{
    var version = UpdateRelease.ParseVersion(versionText) ?? throw new InvalidOperationException("版が読めない: " + versionText);
    var files = new[] { $"Novasnap-{version.ToString(3)}-win-x64.zip", $"Novasnap-{version.ToString(3)}-win-x64-lite.zip" }
        .Select(name =>
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) throw new InvalidOperationException("zip が無い: " + path);
            using var stream = File.OpenRead(path);
            return new ManifestFile(name, stream.Length, Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant());
        }).ToList();
    if (!File.Exists(keyPath)) throw new InvalidOperationException("秘密鍵が無い: " + keyPath);
    using var key = ECDsa.Create();
    key.ImportFromEncryptedPem(File.ReadAllText(keyPath), ReadPassword("パスフレーズ: "));
    var manifest = UpdateManifest.Create(version, files);
    var signature = UpdateManifest.Sign(manifest, key);
    // アプリに入っている公開鍵で通らない署名は、配っても受け付けられない
    if (!UpdateManifest.SignedBy(manifest, signature, UpdateManifest.Keys))
        throw new InvalidOperationException("この鍵の公開鍵が Core/update-keys.txt に無い");
    File.WriteAllBytes(Path.Combine(dir, UpdateManifest.Name), manifest);
    File.WriteAllText(Path.Combine(dir, UpdateManifest.SignatureName), signature);
    Console.WriteLine($"署名した: {UpdateManifest.Name} と {UpdateManifest.SignatureName}");
    return 0;
}

static string DefaultKeysFile()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, "Core", "Novasnap.Core.csproj")))
            return Path.Combine(d.FullName, "Core", "update-keys.txt");
    throw new InvalidOperationException("Core/update-keys.txt の場所が分からない（--public で指定する）");
}

static string NewPassword(string label)
{
    var first = ReadPassword($"{label}のパスフレーズ（8 文字以上）: ");
    if (first.Length < 8) throw new InvalidOperationException("短すぎる");
    if (ReadPassword("もう一度: ") != first) throw new InvalidOperationException("一致しない");
    return first;
}

// 打った文字は出さない。入力がつながれている時は 1 行読む
static string ReadPassword(string prompt)
{
    Console.Write(prompt);
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var text = new StringBuilder();
    for (ConsoleKeyInfo k; (k = Console.ReadKey(intercept: true)).Key != ConsoleKey.Enter;)
    {
        if (k.Key == ConsoleKey.Backspace) { if (text.Length > 0) text.Length--; }
        else if (!char.IsControl(k.KeyChar)) text.Append(k.KeyChar);
    }
    Console.WriteLine();
    return text.ToString();
}
