using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Novasnap.Model;
using Novasnap.UI;
using ScreenDataCalc.Core;

namespace Novasnap.Sys
{
    /// <summary>自分のコマンドを動かす（撮った画像を外のプログラムに渡す）</summary>
    public static class CommandRunner
    {
        /// <summary>出力を待つ時間</summary>
        private static readonly TimeSpan OutputLimit = TimeSpan.FromMinutes(2);

        [DllImport("kernel32.dll")] private static extern int GetOEMCP();

        public static string NameOf(UserCommand c) => c.Name.Trim().Length > 0 ? c.Name.Trim() : Loc.T("command.unnamed");

        /// <summary>保存していない画像を渡すための置き場。1 日より古いものは消す</summary>
        public static string TempDir
        {
            get
            {
                var dir = Path.Combine(Path.GetTempPath(), "Novasnap");
                Directory.CreateDirectory(dir);
                foreach (var old in Directory.GetFiles(dir, "*.png"))
                {
                    try { if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // 開いているものは次に消す
                }
                return dir;
            }
        }

        public static string TempFile(BitmapSource image, string name)
        {
            var path = SavePaths.Unique(TempDir, name, "png");
            ImageIo.Save(image, path);
            return path;
        }

        /// <summary>動かす。「出力をコピー」は終わるまで待つ。できなければ通知で知らせる</summary>
        public static async Task RunAsync(UserCommand command, CommandValues v)
        {
            var name = NameOf(command);
            try
            {
                var program = Environment.ExpandEnvironmentVariables(command.Program.Trim().Trim('"'));
                if (program.Length == 0)
                {
                    Toast.Error(Loc.T("command.noProgram", name));
                    return;
                }
                var info = new ProcessStartInfo { UseShellExecute = false };
                if (Directory.Exists(v.Folder)) info.WorkingDirectory = v.Folder;
                if (CommandLine.IsBatch(program))
                {
                    info.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
                    info.Arguments = CommandLine.BatchCommand(program, command.Args, v);
                }
                else
                {
                    info.FileName = program;
                    foreach (var a in CommandLine.Arguments(command.Args, v)) info.ArgumentList.Add(a);
                }
                info.Environment["NOVASNAP_FILE"] = v.File;
                info.Environment["NOVASNAP_FOLDER"] = v.Folder;
                info.Environment["NOVASNAP_NAME"] = v.Name;
                info.Environment["NOVASNAP_APP"] = v.App;
                info.CreateNoWindow = command.Hidden || command.CopyOutput;
                if (command.Hidden) info.WindowStyle = ProcessWindowStyle.Hidden;
                info.RedirectStandardOutput = command.CopyOutput;

                using var process = Process.Start(info);
                if (!command.CopyOutput || process == null) return;

                using var output = new MemoryStream();
                using var limit = new CancellationTokenSource(OutputLimit);
                try
                {
                    await process.StandardOutput.BaseStream.CopyToAsync(output, limit.Token);
                    await process.WaitForExitAsync(limit.Token);
                }
                catch (OperationCanceledException)
                {
                    Toast.Error(Loc.T("command.timeout", name));
                    return;
                }
                if (process.ExitCode != 0)
                {
                    Toast.Error(Loc.T("command.exit", name, process.ExitCode));
                    return;
                }
                var text = CommandLine.Decode(output.ToArray(), GetOEMCP());
                if (text.Length == 0) return;
                if (await ClipboardIo.SetAsync(text)) Toast.Info(Loc.T("command.copied", name));
                else Toast.Error(Loc.T("toast.copyFailed"));
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                App.Log(e);
                Toast.Error(Loc.T("command.failed", name, e.Message));
            }
        }
    }
}
