using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Novasnap.Sys
{
    /// <summary>確認の結果。Message は失敗の理由</summary>
    public enum UpdateState { Unknown, Latest, Newer, NotPublished, Failed }

    /// <summary>版の表示と更新: GitHub のリリースを調べ、押されたら落として入れ替える</summary>
    public static class Updater
    {
        public static Version Current { get; } = UpdateRelease.ParseVersion(typeof(Updater).Assembly.GetName().Version?.ToString()) ?? new Version(0, 0, 0);
        /// <summary>配布の種類（<see cref="UpdateRelease.Full"/> / <see cref="UpdateRelease.Lite"/>）。開発ビルドは空</summary>
        public static string Flavor { get; } = typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "Flavor")?.Value ?? "";
        public static bool IsRelease => Flavor is UpdateRelease.Full or UpdateRelease.Lite;
        /// <summary>自動で入れ替えられない理由（文言のキー）。入れ替えられる時は null</summary>
        public static string? Blocked { get; } = !IsRelease || UpdateManifest.Keys.Count == 0 ? "update.devNote"
            : Elevated() ? "update.adminNote" : null;

        /// <summary>この版を自動で入れられない理由。入れられる時は null</summary>
        public static string? Reason(UpdateInfo info) =>
            Blocked ?? (info.Zip == null ? "update.noAsset" : info.Signed ? null : "update.unsigned");

        // 管理者で動いている時は、利用者の一時フォルダを通して入れ替えない
        private static bool Elevated()
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static UpdateState State { get; private set; }
        /// <summary>新しい版があった時の中身</summary>
        public static UpdateInfo? Available { get; private set; }
        public static string Error { get; private set; } = "";
        /// <summary>ダウンロード中</summary>
        public static bool Installing { get; private set; }

        private static readonly HttpClient Http = Client();

        private static HttpClient Client()
        {
            // 転送は自分で追い、行き先を確かめる
            var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
            // GitHub は User-Agent が必須。アプリ名と版だけを送る
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Novasnap/" + Current.ToString(3));
            return c;
        }

        /// <summary>許した行き先（<see cref="UpdateRelease.Allowed"/>）だけへ問い合わせる。転送は 5 回まで</summary>
        private static async Task<HttpResponseMessage> GetAsync(string url, CancellationToken token)
        {
            var target = new Uri(url);
            for (int hop = 0; hop <= 5; hop++)
            {
                if (!UpdateRelease.Allowed(target)) break;
                var response = await Http.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, token);
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } next) return response;
                target = new Uri(target, next);
                response.Dispose();
            }
            throw new HttpRequestException(Loc.T("update.badHost", target.Host));
        }

        /// <summary>小さいファイルを読む。max を超えたら失敗</summary>
        private static async Task<byte[]> ReadAsync(HttpResponseMessage response, int max, CancellationToken token)
        {
            await using var from = await response.Content.ReadAsStreamAsync(token);
            using var to = new MemoryStream();
            var buffer = new byte[8192];
            for (int read; (read = await from.ReadAsync(buffer, token)) > 0;)
            {
                if (to.Length + read > max) throw new InvalidDataException(Loc.T("update.tooLarge"));
                to.Write(buffer, 0, read);
            }
            return to.ToArray();
        }

        private static async Task<byte[]> SmallAsync(string url, int max)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var response = await GetAsync(url, limit.Token);
            response.EnsureSuccessStatusCode();
            return await ReadAsync(response, max, limit.Token);
        }

        public static async Task CheckAsync()
        {
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                using var response = await GetAsync(UpdateRelease.LatestUrl, limit.Token);
                // リポジトリやリリースがまだ無い
                if (response.StatusCode == HttpStatusCode.NotFound) { Set(UpdateState.NotPublished); return; }
                response.EnsureSuccessStatusCode();
                var info = UpdateRelease.Parse(Encoding.UTF8.GetString(await ReadAsync(response, 1024 * 1024, limit.Token)), Flavor);
                if (info == null) Set(UpdateState.NotPublished);
                else if (info.Version > Current) Set(UpdateState.Newer, info);
                else Set(UpdateState.Latest);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidDataException)
            {
                Error = e.Message;
                Set(UpdateState.Failed);
            }
        }

        private static void Set(UpdateState state, UpdateInfo? info = null) => (State, Available) = (state, info);

        /// <summary>見た目の確認用</summary>
        internal static void Fake(Version version)
        {
            var file = new UpdateAsset(UpdateManifest.Name, UpdateRelease.PageUrl, 0);
            Set(UpdateState.Newer, new UpdateInfo(version, UpdateRelease.PageUrl, file, file, file));
        }

        /// <summary>新しい版を落として確かめ、今の exe と入れ替える。失敗は例外（元のまま）。成功したら <see cref="Restart"/></summary>
        public static async Task InstallAsync(UpdateInfo info, IProgress<int> progress)
        {
            if (Reason(info) is { } reason) throw new InvalidOperationException(Loc.T(reason));
            var zip = info.Zip!;
            Installing = true;
            // 展開先は毎回違う名前にして、先回りして置かれたものを使わない
            var work = Path.Combine(Path.GetTempPath(), "Novasnap", "update-" + Path.GetRandomFileName());
            try
            {
                // 署名した一覧を先に確かめる。通らなければ zip は落とさない
                var manifest = await SmallAsync(info.Manifest!.Url, 64 * 1024);
                var signature = Encoding.ASCII.GetString(await SmallAsync(info.Signature!.Url, 1024));
                var (expected, error) = UpdateManifest.Check(manifest, signature, UpdateManifest.Keys, info.Version, zip.Name);
                if (expected == null) throw new InvalidDataException(Loc.T(error!));

                Directory.CreateDirectory(work);
                var file = Path.Combine(work, "novasnap.zip");
                await DownloadAsync(zip.Url, file, expected.Size, progress);

                var files = Path.Combine(work, "files");
                // 開いたまま照合して、そのまま展開する（間で差し替えられないように）
                await using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream));
                    if (stream.Length != expected.Size || !actual.Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(Loc.T("update.badHash"));
                    stream.Position = 0;
                    await Task.Run(() =>
                    {
                        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
                        archive.ExtractToDirectory(files);
                    });
                }
                var source = Path.Combine(files, "Novasnap");
                var exe = Path.Combine(source, UpdateFiles.ExeName);
                // 中身の版が違うと、入れ替えた後も「新しい版があります」が出続ける
                if (!File.Exists(exe) || UpdateRelease.ParseVersion(FileVersionInfo.GetVersionInfo(exe).FileVersion) is not { } got || got < info.Version)
                    throw new InvalidDataException(Loc.T("update.badPackage", info.Version.ToString(3)));
                await Task.Run(() => UpdateFiles.Apply(source, Environment.ProcessPath!));
            }
            finally
            {
                Installing = false;
                try { if (Directory.Exists(work)) Directory.Delete(work, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { App.Log(e); }
            }
        }

        /// <summary>署名した大きさまでを落とす</summary>
        private static async Task DownloadAsync(string url, string path, long size, IProgress<int> progress)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var response = await GetAsync(url, limit.Token);
            response.EnsureSuccessStatusCode();
            await using var from = await response.Content.ReadAsStreamAsync(limit.Token);
            await using var to = File.Create(path);
            var buffer = new byte[81920];
            long done = 0;
            int shown = -1;
            for (int read; (read = await from.ReadAsync(buffer, limit.Token)) > 0;)
            {
                if ((done += read) > size) throw new InvalidDataException(Loc.T("update.badHash"));
                await to.WriteAsync(buffer.AsMemory(0, read), limit.Token);
                int percent = (int)(done * 100 / size);
                if (percent != shown) progress.Report(shown = percent);
            }
        }

        /// <summary>入れ替えた exe を起動する。新しい方は、この起動が終わるのを待ってから常駐する</summary>
        public static void Restart()
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            start.ArgumentList.Add("--updated");
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add("--tray");
            Process.Start(start);
            App.Quit();
        }
    }
}
