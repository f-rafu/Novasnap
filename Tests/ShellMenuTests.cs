using Microsoft.Win32;
using Novasnap.Sys;
using Xunit;

namespace Novasnap.Tests;

public sealed class ShellMenuTests
{
    [Fact]
    public void RegistersAndRemovesBothItems()
    {
        if (!OperatingSystem.IsWindows()) return;
        // 本物の登録に触らない場所
        var root = @"Software\Novasnap_Test_" + Guid.NewGuid().ToString("N");
        var before = ShellMenu.Root;
        ShellMenu.Root = root;
        try
        {
            var shell = root + @"\SystemFileAssociations\image\shell\";
            // 前の版の項目は、登録し直すと消える
            using (var old = Registry.CurrentUser.CreateSubKey(shell + @"Novasnap.Edit\command")) old.SetValue("", "old");

            ShellMenu.Sync(true, @"C:\n\Novasnap.exe", "編集する", "参考にする");
            string? Read(string key, string name = "")
            {
                using var k = Registry.CurrentUser.OpenSubKey(shell + key);
                return k?.GetValue(name) as string;
            }
            Assert.Null(Read(@"Novasnap.Edit\command"));
            Assert.Equal("Novasnap", Read("Novasnap", "MUIVerb"));
            Assert.Equal("", Read("Novasnap", "SubCommands"));
            Assert.Equal("編集する", Read(@"Novasnap\shell\edit"));
            Assert.Equal("\"C:\\n\\Novasnap.exe\" --edit \"%1\"", Read(@"Novasnap\shell\edit\command"));
            Assert.Equal("参考にする", Read(@"Novasnap\shell\pin"));
            Assert.Equal("\"C:\\n\\Novasnap.exe\" --pin \"%1\"", Read(@"Novasnap\shell\pin\command"));

            ShellMenu.Sync(false, @"C:\n\Novasnap.exe", "編集する", "参考にする");
            Assert.Null(Read("Novasnap", "MUIVerb"));
            Assert.Null(Read(@"Novasnap\shell\edit"));
        }
        finally
        {
            ShellMenu.Root = before;
            Registry.CurrentUser.DeleteSubKeyTree(root, false);
        }
    }
}
