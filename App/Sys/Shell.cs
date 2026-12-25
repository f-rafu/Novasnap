using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Novasnap.Sys
{
    /// <summary>エクスプローラーで開く</summary>
    public static class Shell
    {
        /// <summary>ファイルを選んだ状態でフォルダを開く。ファイルが無ければフォルダだけ</summary>
        public static void Reveal(string? path, string folder)
        {
            if (path != null && File.Exists(path)) Run($"/select,\"{path}\"");
            else OpenFolder(folder);
        }

        public static void OpenFolder(string folder)
        {
            try { Directory.CreateDirectory(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return; }
            Run($"\"{folder}\"");
        }

        public static void OpenSaveFolder() => OpenFolder(SavePaths.Root(App.Settings));

        /// <summary>既定のブラウザーで開く</summary>
        public static void OpenSite(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception e) when (e is Win32Exception or FileNotFoundException) { App.Log(e); }
        }

        private static void Run(string args)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = false }); }
            catch (Exception e) when (e is Win32Exception or FileNotFoundException) { App.Log(e); }
        }
    }
}
