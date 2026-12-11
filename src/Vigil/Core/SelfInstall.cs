using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Vigil.Core;

internal static class SelfInstall
{
    internal sealed record Places(string This, string Folder, string Data, string StartMenu, string Desktop, string Registry)
    {
        internal static readonly Places Real = new(
            Environment.ProcessPath ?? "",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Vigil"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vigil"),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            @"Software\Microsoft\Windows\CurrentVersion");
    }

    internal static Places At { get; set; } = Places.Real;

    private static bool Pretend => TestMode.On && At == Places.Real;

    internal static bool SourceBuild => At == Places.Real && File.Exists(Path.Combine(AppContext.BaseDirectory, "Vigil.dll"));

    private static string UninstallKey => At.Registry + @"\Uninstall\Vigil";

    internal static string Folder => At.Folder;
    internal static string ExePath => Path.Combine(Folder, "Vigil.exe");
    private static string StartMenu => At.StartMenu;
    private static string Desktop => At.Desktop;

    internal static string Version => typeof(SelfInstall).Assembly.GetName().Version?.ToString(3) ?? "";

    internal static bool RunningInstalled => string.Equals(At.This, ExePath, StringComparison.OrdinalIgnoreCase);

    internal static bool IsInstalled => File.Exists(ExePath);

    internal static bool IsUpdate => !RunningInstalled && InstalledVersion is { } there && typeof(SelfInstall).Assembly.GetName().Version is { } here && here > there;

    internal static Version? InstalledVersion
    {
        get
        {
            if (!IsInstalled) return null;
            var v = FileVersionInfo.GetVersionInfo(ExePath);
            return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
        }
    }

    internal static string? Update() => Install(desktopShortcut: File.Exists(DesktopLink), startWithWindows: StartupEntry.Enabled);

    private static string DesktopLink => Path.Combine(Desktop, "Vigil.lnk");
    private static string StartLink => Path.Combine(StartMenu, "Vigil.lnk");

    private static Hotkey Keys => Hotkey.Parse(ConfigStore.Load().Hotkey) ?? Hotkey.Parse("Ctrl+Alt+L")!;

    internal static string? SetHotkey(Hotkey keys)
    {
        if (Pretend) return null;
        try
        {
            if (keys.Problem is { } problem) return problem;
            if (!IsInstalled) return null;
            Shortcut(StartLink, "", "Lock this PC", keys.ShortcutCode);
            if (HasDesktopShortcut) Shortcut(DesktopLink, "", "Lock this PC", 0);
            return null;
        }
        catch (Exception ex) { return "Windows didn't take that change. " + ex.Message; }
    }

    internal static bool HasDesktopShortcut => File.Exists(DesktopLink);

    internal static string? AddDesktopShortcut()
    {
        if (Pretend) return null;
        try
        {
            if (!IsInstalled) return "Vigil isn't installed on this PC yet.";
            Shortcut(DesktopLink, "", "Lock this PC", 0);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    internal static string? Install(bool desktopShortcut, bool startWithWindows)
    {
        if (Pretend) { Log.Write("TEST: install skipped."); return null; }
        if (SourceBuild) { Log.Write("Not installed: this is a build straight from the source."); return null; }
        try
        {
            Directory.CreateDirectory(Folder);
            if (!RunningInstalled)
            {
                string fresh = ExePath + ".new", old = ExePath + ".old";
                File.Copy(At.This, fresh, overwrite: true);
                if (IsInstalled)
                {
                    try { File.Delete(old); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { old += "-" + Guid.NewGuid().ToString("N")[..8]; }
                    File.Move(ExePath, old);
                }
                try { File.Move(fresh, ExePath); }
                catch
                {
                    if (File.Exists(old) && !IsInstalled) File.Move(old, ExePath);
                    throw;
                }
                TidyOld();
            }
            using var k = Registry.CurrentUser.CreateSubKey(UninstallKey);
            k.SetValue("DisplayName", "Vigil");
            k.SetValue("DisplayVersion", Version);
            k.SetValue("DisplayIcon", ExePath);
            k.SetValue("InstallLocation", Folder);
            k.SetValue("UninstallString", $"\"{ExePath}\" --uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(new FileInfo(ExePath).Length / 1024), RegistryValueKind.DWord);
            StartupFor(startWithWindows);
            Try(() => Shortcut(StartLink, "", "Lock this PC", Keys.ShortcutCode));
            Try(() => Shortcut(Path.Combine(StartMenu, "Vigil Settings.lnk"), "--settings", "Change how Vigil works", 0));
            if (desktopShortcut) Try(() => Shortcut(DesktopLink, "", "Lock this PC", 0));
            Log.Write("Installed version " + Version + ".");
            return null;
        }
        catch (Exception ex)
        {
            Log.Write("Install failed: " + ex);
            return ex is IOException or UnauthorizedAccessException ? "Vigil couldn't be copied into place. Close any other Vigil and try again." : ex.Message;
        }
    }

    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Write("Install: " + ex.Message); }
    }

    private static void TidyOld()
    {
        foreach (string old in Directory.GetFiles(Folder, "Vigil.exe.old*"))
            try { File.Delete(old); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void StartupFor(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(At.Registry + @"\Run");
            if (on) k.SetValue("Vigil", $"\"{ExePath}\" --startup");
            else k.DeleteValue("Vigil", throwOnMissingValue: false);
        }
        catch (Exception ex) { Log.Write("Startup entry: " + ex.GetType().Name); }
    }

    internal static string? Uninstall(bool settingsToo)
    {
        if (Pretend) { Log.Write("TEST: uninstall skipped."); return null; }
        try
        {
            Log.Write("Uninstalling.");
            if (At == Places.Real) Tray.Remove();
            if (settingsToo && Directory.Exists(At.Data)) Directory.Delete(At.Data, recursive: true);
            TidyOld();
            if (RunningInstalled)
            {
                File.Move(ExePath, Path.Combine(Path.GetTempPath(), "Vigil-removed-" + Guid.NewGuid().ToString("N")[..8] + ".exe"));
            }
            else if (File.Exists(ExePath)) File.Delete(ExePath);
            try { Directory.Delete(Folder); } catch (IOException) { }
            StartupFor(false);
            foreach (string f in new[] { StartLink, Path.Combine(StartMenu, "Vigil Settings.lnk"), DesktopLink })
                Try(() => File.Delete(f));
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            return null;
        }
        catch (Exception ex)
        {
            Log.Write("Uninstall failed: " + ex);
            return ex is IOException or UnauthorizedAccessException ? "Something is using Vigil's files. Close it and try again." : ex.Message;
        }
    }

    private static void Shortcut(string file, string arguments, string description, short hotkey)
    {
        object made = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!)!;
        try
        {
            var link = (IShellLinkW)made;
            link.SetPath(ExePath);
            link.SetArguments(arguments);
            link.SetWorkingDirectory(Folder);
            link.SetIconLocation(ExePath, 0);
            link.SetDescription(description);
            if (hotkey != 0) link.SetHotkey(hotkey);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(file, true);
        }
        finally { Marshal.FinalReleaseComObject(made); }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath();
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments();
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey();
        void SetHotkey(short key);
        void GetShowCmd();
        void SetShowCmd();
        void GetIconLocation();
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
        void SetRelativePath();
        void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
