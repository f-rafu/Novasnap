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
            ShellMenu.Sync(true, @"C:\n\Novasnap.exe", "編集する", "参考にする");
            string? Read(string key)
            {
                using var k = Registry.CurrentUser.OpenSubKey(root + @"\SystemFileAssociations\image\shell\" + key);
                return k?.GetValue("") as string;
            }
            Assert.Equal("編集する", Read("Novasnap.Edit"));
            Assert.Equal("\"C:\\n\\Novasnap.exe\" --edit \"%1\"", Read(@"Novasnap.Edit\command"));
            Assert.Equal("参考にする", Read("Novasnap.Pin"));
            Assert.Equal("\"C:\\n\\Novasnap.exe\" --pin \"%1\"", Read(@"Novasnap.Pin\command"));

            ShellMenu.Sync(false, @"C:\n\Novasnap.exe", "編集する", "参考にする");
            Assert.Null(Read("Novasnap.Edit"));
            Assert.Null(Read("Novasnap.Pin"));
        }
        finally
        {
            ShellMenu.Root = before;
            Registry.CurrentUser.DeleteSubKeyTree(root, false);
        }
    }
}
