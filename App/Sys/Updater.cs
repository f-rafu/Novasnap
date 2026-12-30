using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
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
        /// <summary>配布の種類（<see cref="UpdateRelease.Full"/> / <see cref="UpdateRelease.Lite"/>）。開発ビルドは空で、自動では入れ替えない</summary>
        public static string Flavor { get; } = typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "Flavor")?.Value ?? "";
        public static bool CanInstall => Flavor is UpdateRelease.Full or UpdateRelease.Lite;

        public static UpdateState State { get; private set; }
        /// <summary>新しい版があった時の中身</summary>
        public static UpdateInfo? Available { get; private set; }
        public static string Error { get; private set; } = "";
        /// <summary>ダウンロード中</summary>
        public static bool Installing { get; private set; }

        private static readonly HttpClient Http = Client();

        private static HttpClient Client()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            // GitHub は User-Agent が必須。アプリ名と版だけを送る
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Novasnap/" + Current.ToString(3));
            return c;
        }

        public static async Task CheckAsync()
        {
            try
            {
                using var response = await Http.GetAsync(UpdateRelease.LatestUrl);
                // リポジトリやリリースがまだ無い
                if (response.StatusCode == HttpStatusCode.NotFound) { Set(UpdateState.NotPublished); return; }
                response.EnsureSuccessStatusCode();
                var info = UpdateRelease.Parse(await response.Content.ReadAsStringAsync(), Flavor);
                if (info == null) Set(UpdateState.NotPublished);
                else if (info.Version > Current) Set(UpdateState.Newer, info);
                else Set(UpdateState.Latest);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
            {
                Error = e.Message;
                Set(UpdateState.Failed);
            }
        }

        private static void Set(UpdateState state, UpdateInfo? info = null) => (State, Available) = (state, info);

        /// <summary>見た目の確認用</summary>
        internal static void Fake(Version version) => Set(UpdateState.Newer, new UpdateInfo(version, UpdateRelease.PageUrl, null, null));

        /// <summary>新しい版を落として確かめ、今の exe と入れ替える。失敗は例外（元のまま）。成功したら <see cref="Restart"/></summary>
        public static async Task InstallAsync(UpdateInfo info, IProgress<int> progress)
        {
            if (info.Zip is not { } zip) throw new InvalidOperationException(Loc.T("update.noAsset"));
            Installing = true;
            var work = Path.Combine(Path.GetTempPath(), "Novasnap", "update");
            try
            {
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                var file = Path.Combine(work, "novasnap.zip");
                await DownloadAsync(zip, file, progress);

                var expected = zip.Sha256;
                if (expected == null && info.Sums is { } sums) expected = UpdateRelease.HashFor(await Http.GetStringAsync(sums.Url), zip.Name);
                string actual;
                await using (var stream = File.OpenRead(file)) actual = Convert.ToHexString(await SHA256.HashDataAsync(stream));
                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Loc.T("update.badHash"));

                var files = Path.Combine(work, "files");
                await Task.Run(() => ZipFile.ExtractToDirectory(file, files));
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

        private static async Task DownloadAsync(UpdateAsset asset, string path, IProgress<int> progress)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var response = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? asset.Size, done = 0;
            await using var from = await response.Content.ReadAsStreamAsync(limit.Token);
            await using var to = File.Create(path);
            var buffer = new byte[81920];
            int shown = -1;
            for (int read; (read = await from.ReadAsync(buffer, limit.Token)) > 0;)
            {
                await to.WriteAsync(buffer.AsMemory(0, read), limit.Token);
                done += read;
                int percent = total > 0 ? (int)Math.Min(100, done * 100 / total) : 0;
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
