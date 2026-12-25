using System.Diagnostics;
using System.Globalization;
using System.Text;
using Xunit;

namespace Novasnap.Tests;

public sealed class CommandLineTests
{
    private static readonly CommandValues Values = new(@"C:\保存 先\a b.png", @"C:\保存 先", "a b", "Note & pad", 640, 360);

    [Theory]
    [InlineData("", new string[0])]
    [InlineData("  a   b ", new[] { "a", "b" })]
    [InlineData("\"{file}\" --n={name}", new[] { "{file}", "--n={name}" })]
    [InlineData("--out=\"C:\\x y\\\" \"\"", new[] { "--out=C:\\x y\\", "" })]
    public void SplitsOnSpacesOutsideQuotes(string line, string[] expected) => Assert.Equal(expected, CommandLine.Split(line));

    [Fact]
    public void ValuesStayOneArgument()
    {
        var args = CommandLine.Arguments("{file} --app={app} {width}x{height} {ext} {unknown}", Values);
        Assert.Equal(new[] { @"C:\保存 先\a b.png", "--app=Note & pad", "640x360", "png", "{unknown}" }, args);
    }

    [Fact]
    public void ReplacedTextIsNotReplacedAgain()
    {
        var args = CommandLine.Arguments("{app}", Values with { App = "{file}" });
        Assert.Equal(new[] { "{file}" }, args);
    }

    [Theory]
    [InlineData(@"C:\a.bat", true)]
    [InlineData(@"C:\a.CMD", true)]
    [InlineData("mspaint.exe", false)]
    public void Batch(string program, bool expected) => Assert.Equal(expected, CommandLine.IsBatch(program));

    [Fact]
    public void BatchQuotesEveryArgumentAndDropsCharactersCmdWouldExpand()
    {
        var line = CommandLine.BatchCommand(@"C:\my tools\a.bat", "{app} {name}", Values with { App = "x\" & calc %PATH%\r\n" });
        Assert.Equal("/d /s /c \"\"C:\\my tools\\a.bat\" \"x & calc PATH\" \"a b\"\"", line);
    }

    [Fact]
    public async Task CmdHandsEachValueToTheBatchFileAsOneArgument()
    {
        var dir = Directory.CreateTempSubdirectory("novasnap cmd ").FullName;
        try
        {
            var bat = Path.Combine(dir, "show args.bat");
            File.WriteAllText(bat, "@echo off\r\necho %1\r\necho %2\r\n", Encoding.ASCII);
            var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                CommandLine.BatchCommand(bat, "{file} {app}", Values))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var process = Process.Start(info)!;
            using var output = new MemoryStream();
            await process.StandardOutput.BaseStream.CopyToAsync(output);
            await process.WaitForExitAsync();
            var text = CommandLine.Decode(output.ToArray(), CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            // この PC のコードページに無い文字は比べられないので、英語の環境では空白と & だけを見る
            var file = CultureInfo.CurrentCulture.TextInfo.OEMCodePage is 932 or 65001 ? $"\"{Values.File}\"" : "a b.png\"";
            Assert.Contains(file, text);
            Assert.Contains("\"Note & pad\"", text);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void DecodesUtf8OrTheConsoleCodePage()
    {
        Assert.Equal("結果 ok", CommandLine.Decode(Encoding.UTF8.GetBytes("﻿結果 ok\r\n"), 932));
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Assert.Equal("結果", CommandLine.Decode(Encoding.GetEncoding(932).GetBytes("結果\r\n"), 932));
    }
}
