using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Vigil.Core;

internal static class Power
{
    internal static bool KeepAwake(bool displays)
    {
        uint flags = Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED | (displays ? Native.ES_DISPLAY_REQUIRED : 0);
        return Native.SetThreadExecutionState(flags) != 0;
    }

    internal static void Release() => Native.SetThreadExecutionState(Native.ES_CONTINUOUS);

    internal static void LockWindows(string reason)
    {
        Log.Write("Windows lock requested: " + reason);
        if (TestMode.On) { Log.Write("TEST: LockWorkStation skipped."); return; }
        if (Native.LockWorkStation()) return;
        Log.Write("LockWorkStation failed (" + Marshal.GetLastWin32Error() + "); disconnecting the session instead.");
        Native.WTSDisconnectSession(0, Native.WTS_CURRENT_SESSION, false);
    }

    internal static unsafe bool? SessionLocked()
    {
        if (TestDrive.On) return false;
        if (!Native.WTSQuerySessionInformationW(0, Native.WTS_CURRENT_SESSION, Native.WTSSessionInfoEx, out nint buffer, out int bytes))
            return null;
        try
        {
            if (bytes < 20) return null;
            int flags = Marshal.ReadInt32(buffer, 16);
            return flags switch { 0 => true, 1 => false, _ => null };
        }
        finally { Native.WTSFreeMemory(buffer); }
    }

    internal static unsafe bool InputOnDefaultDesktop(out string name)
    {
        name = "";
        if (TestDrive.On) return true;
        nint desk = Native.OpenInputDesktop(0, false, 0x0001);
        if (desk == 0) { name = "(secure)"; return false; }
        try
        {
            char* buf = stackalloc char[64];
            if (!Native.GetUserObjectInformationW(desk, Native.UOI_NAME, buf, 128, out _)) return true;
            name = new string(buf);
            return string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally { Native.CloseDesktop(desk); }
    }

    internal static bool NoWindowsPassword()
    {
        if (TestMode.On) return false;
        if (!Native.LogonUserW(Environment.UserName, ".", "", 3, 0, out nint token))
            return Marshal.GetLastWin32Error() == 1327;
        Native.CloseHandle(token);
        return true;
    }

    internal static bool UacPromptRunning()
    {
        try { return Process.GetProcessesByName("consent").Length > 0; }
        catch { return false; }
    }

    internal static void ForceShutdown(string reason)
    {
        Log.Write("Shutdown requested: " + reason);
        if (TestMode.On) { Log.Write("TEST: shutdown skipped."); return; }
        EnableShutdownPrivilege();
        uint err = Native.InitiateShutdownW(null, "Vigil: " + reason, 0,
            Native.SHUTDOWN_POWEROFF | Native.SHUTDOWN_FORCE_OTHERS | Native.SHUTDOWN_FORCE_SELF, Native.SHTDN_REASON_MINOR_SECURITY);
        if (err == 0) return;
        Log.Write("InitiateShutdown failed: " + err);
        if (Native.ExitWindowsEx(Native.EWX_POWEROFF | Native.EWX_FORCE, Native.SHTDN_REASON_MINOR_SECURITY)) return;
        Log.Write("ExitWindowsEx failed: " + Marshal.GetLastWin32Error());
        try { Process.Start(new ProcessStartInfo("shutdown.exe", "/s /f /t 0") { CreateNoWindow = true, UseShellExecute = false }); }
        catch (Exception ex) { Log.Write("shutdown.exe failed: " + ex.Message); }
    }

    internal static void ForceSignOut(string reason)
    {
        Log.Write("Sign-out requested: " + reason);
        if (TestMode.On) { Log.Write("TEST: sign-out skipped."); return; }
        if (Native.ExitWindowsEx(Native.EWX_LOGOFF | Native.EWX_FORCE, Native.SHTDN_REASON_MINOR_SECURITY)) return;
        Log.Write("Sign-out failed (" + Marshal.GetLastWin32Error() + "); locking Windows instead.");
        LockWindows(reason);
    }

    private static void EnableShutdownPrivilege()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), 0x0020 | 0x0008, out nint token)) return;
        try
        {
            if (!Native.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out long luid)) return;
            var tp = new Native.TokenPrivilege { Count = 1, Luid = luid, Attributes = 0x2 };
            Native.AdjustTokenPrivileges(token, false, ref tp, 0, 0, 0);
        }
        finally { Native.CloseHandle(token); }
    }
}
