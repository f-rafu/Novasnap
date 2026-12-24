using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Novasnap
{
    /// <summary>右クリックの「Novasnap（編集）」「Novasnap（参考画像）」で開くファイルのパスを、常駐している方へ渡す（名前付きパイプ）</summary>
    public static class EditPipe
    {
        /// <summary>サインインしている画面ごとに分ける</summary>
        public static string Name => "Novasnap_Edit_" + Process.GetCurrentProcess().SessionId;
        /// <summary>参考画像として開く方</summary>
        public static string PinName => "Novasnap_Pin_" + Process.GetCurrentProcess().SessionId;

        /// <summary>受け始める。戻った時には渡せる。open は別のスレッドから呼ぶ</summary>
        public static IDisposable Listen(string name, Action<string> open, Action<Exception>? failed = null)
        {
            var stop = new CancellationTokenSource();
            var first = Server(name);
            _ = Task.Run(() => AcceptAsync(first, name, open, failed, stop.Token));
            return new Stopper(stop);
        }

        /// <summary>渡せたら true。相手がいない・応えない時は false</summary>
        public static bool Send(string name, string path, int timeoutMs = 3000)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out);
                pipe.Connect(timeoutMs);
                pipe.Write(Encoding.UTF8.GetBytes(path));
                pipe.Flush();
                if (OperatingSystem.IsWindows()) pipe.WaitForPipeDrain();
                return true;
            }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
        }

        // 同じユーザーだけが渡せる
        private static NamedPipeServerStream Server(string name) => new(name, PipeDirection.In,
            NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        private static async Task AcceptAsync(NamedPipeServerStream server, string name, Action<string> open, Action<Exception>? failed, CancellationToken stop)
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                    var connected = server;
                    server = Server(name);   // 読んでいる間も、次の相手を受ける
                    _ = ReadAsync(connected, open, failed, stop);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { failed?.Invoke(e); }
            finally { server.Dispose(); }
        }

        private static async Task ReadAsync(NamedPipeServerStream pipe, Action<string> open, Action<Exception>? failed, CancellationToken stop)
        {
            try
            {
                using (pipe)
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    limit.CancelAfter(3000);
                    var data = new MemoryStream();
                    await pipe.CopyToAsync(data, limit.Token).ConfigureAwait(false);
                    var path = Encoding.UTF8.GetString(data.ToArray());
                    if (Path.IsPathFullyQualified(path)) open(path);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { failed?.Invoke(e); }
            catch (OperationCanceledException) { }
        }

        private sealed class Stopper(CancellationTokenSource stop) : IDisposable
        {
            public void Dispose() => stop.Cancel();
        }
    }
}
