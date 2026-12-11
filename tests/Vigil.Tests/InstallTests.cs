using Microsoft.Win32;
using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public sealed class InstallTests : IDisposable
{
    private readonly string root = Path.Combine(Setup.Data, "Łukasz 田中 Müller " + Guid.NewGuid().ToString("N")[..8]);
    private readonly string key = @"Software\VigilTests\" + Guid.NewGuid().ToString("N")[..8];
    private readonly string download;

    public InstallTests()
    {
        foreach (string f in new[] { "Downloads", "Start", "Desktop", "Data" }) Directory.CreateDirectory(Path.Combine(root, f));
        download = Path.Combine(root, "Downloads", "Vigil.exe");
        File.WriteAllText(download, "version one");
        File.WriteAllText(Path.Combine(root, "Data", "vigil.json"), "{}");
        Use(download);
    }

    public void Dispose()
    {
        SelfInstall.At = SelfInstall.Places.Real;
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\VigilTests", throwOnMissingSubKey: false);
        try { Directory.Delete(root, recursive: true); } catch { }
    }

    private void Use(string running) => SelfInstall.At = new(running, Path.Combine(root, "Programs", "Vigil"), Path.Combine(root, "Data"), Path.Combine(root, "Start"), Path.Combine(root, "Desktop"), key);

    private string Installed => Path.Combine(root, "Programs", "Vigil", "Vigil.exe");
    private bool There(params string[] path) => File.Exists(Path.Combine([root, .. path]));

    private object? Value(string under, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key + under);
        return k?.GetValue(name);
    }

    [Fact]
    public void Installing_puts_everything_in_place()
    {
        Assert.Null(SelfInstall.Install(desktopShortcut: true, startWithWindows: true));
        Assert.Equal("version one", File.ReadAllText(Installed));
        Assert.True(There("Start", "Vigil.lnk") && There("Start", "Vigil Settings.lnk") && There("Desktop", "Vigil.lnk"));
        Assert.Equal($"\"{Installed}\" --startup", Value(@"\Run", "Vigil"));
        Assert.Equal($"\"{Installed}\" --uninstall", Value(@"\Uninstall\Vigil", "UninstallString"));
        Assert.Equal([Installed], Directory.GetFiles(Path.GetDirectoryName(Installed)!));
    }

    [Fact]
    public void Only_what_was_asked_for()
    {
        Assert.Null(SelfInstall.Install(desktopShortcut: false, startWithWindows: false));
        Assert.False(There("Desktop", "Vigil.lnk"));
        Assert.Null(Value(@"\Run", "Vigil"));
    }

    [Fact]
    public void A_newer_one_replaces_it_even_while_it_is_running()
    {
        Assert.Null(SelfInstall.Install(true, true));
        File.WriteAllText(download, "version two");
        using (new FileStream(Installed, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            Assert.Null(SelfInstall.Update());
        Assert.Equal("version two", File.ReadAllText(Installed));
        Assert.True(There("Desktop", "Vigil.lnk"));

        File.WriteAllText(download, "version three");
        Assert.Null(SelfInstall.Update());
        Assert.Equal("version three", File.ReadAllText(Installed));
        Assert.Equal([Installed], Directory.GetFiles(Path.GetDirectoryName(Installed)!));
    }

    [Fact]
    public void If_it_cannot_be_copied_the_old_one_still_works()
    {
        Assert.Null(SelfInstall.Install(true, true));
        Use(Path.Combine(root, "Downloads", "missing.exe"));
        Assert.NotNull(SelfInstall.Update());
        Assert.Equal("version one", File.ReadAllText(Installed));
    }

    [Fact]
    public void Uninstalling_takes_it_all_away_but_the_settings()
    {
        Assert.Null(SelfInstall.Install(true, true));
        Use(Installed);
        Assert.Null(SelfInstall.Uninstall(settingsToo: false));
        foreach (string gone in Directory.GetFiles(Path.GetTempPath(), "Vigil-removed-*.exe")) if (new FileInfo(gone).Length < 100) File.Delete(gone);
        Assert.False(Directory.Exists(Path.GetDirectoryName(Installed)));
        Assert.False(There("Start", "Vigil.lnk") || There("Start", "Vigil Settings.lnk") || There("Desktop", "Vigil.lnk"));
        Assert.Null(Value(@"\Run", "Vigil"));
        Assert.Null(Value(@"\Uninstall\Vigil", "DisplayName"));
        Assert.True(There("Data", "vigil.json"));
    }

    [Fact]
    public void Uninstalling_that_fails_can_be_tried_again()
    {
        Assert.Null(SelfInstall.Install(true, true));
        using (new FileStream(Path.Combine(root, "Data", "vigil.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.NotNull(SelfInstall.Uninstall(settingsToo: true));
            Assert.True(There("Programs", "Vigil", "Vigil.exe") && There("Start", "Vigil.lnk"));
            Assert.NotNull(Value(@"\Uninstall\Vigil", "UninstallString"));
        }
        Assert.Null(SelfInstall.Uninstall(settingsToo: true));
        Assert.Null(Value(@"\Uninstall\Vigil", "DisplayName"));
        Assert.False(File.Exists(Installed) || There("Start", "Vigil.lnk") || There("Data", "vigil.json"));
    }

    [Fact]
    public void The_chosen_keys_lock_the_PC_and_are_listened_for_once()
    {
        Assert.Null(SelfInstall.Install(true, false));
        Assert.Equal(0x064C, Keys("Start"));
        Assert.Equal(0, Keys("Desktop"));
        Assert.Null(SelfInstall.SetHotkey(Hotkey.Parse("Ctrl+Shift+F9")!));
        Assert.Equal(0x0378, Keys("Start"));
        Assert.Equal(0, Keys("Desktop"));
        Assert.NotNull(SelfInstall.SetHotkey(new Hotkey(true, false, false, "L")));
        Assert.Equal(0x0378, Keys("Start"));
        byte[] link = File.ReadAllBytes(Path.Combine(root, "Start", "Vigil.lnk"));
        Assert.Contains(Installed, System.Text.Encoding.Unicode.GetString(link) + System.Text.Encoding.Unicode.GetString(link, 1, (link.Length - 1) / 2 * 2));
    }

    private int Keys(string where) => BitConverter.ToUInt16(File.ReadAllBytes(Path.Combine(root, where, "Vigil.lnk")), 0x40);

    [Fact]
    public void Or_with_them()
    {
        Assert.Null(SelfInstall.Install(true, true));
        Assert.Null(SelfInstall.Uninstall(settingsToo: true));
        Assert.False(Directory.Exists(Path.Combine(root, "Data")));
        Assert.True(There("Downloads", "Vigil.exe"));
    }

    [Fact]
    public void Anything_else_in_its_folder_stays()
    {
        Assert.Null(SelfInstall.Install(true, true));
        string other = Path.Combine(Path.GetDirectoryName(Installed)!, "notes.txt");
        File.WriteAllText(other, "mine");
        Assert.Null(SelfInstall.Uninstall(settingsToo: true));
        Assert.True(File.Exists(other));
    }
}
