using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Vigil.Core;

internal static class Remote
{
    private const nint RustDeskMark = 100;

    private static readonly string RustDeskExe = Path.Combine(
        Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RustDesk", "RustDesk.exe");

    private static long lastInput = long.MinValue / 2;
    private static volatile bool connected;
    private static volatile bool allowed = true;
    private static Timer? poll;

    internal static bool Allowed { get => allowed; set => allowed = value; }

    internal static long SinceInput => Environment.TickCount64 - Interlocked.Read(ref lastInput);

    internal static bool Active => Enabled && (SinceInput < TestMode.RemoteHoldMs || (connected && SinceInput < 10 * 60_000));

    internal static bool Enabled { get; private set; }

    internal static void Start(bool enabled)
    {
        Enabled = enabled;
        if (enabled) poll ??= new Timer(_ => connected = ConnectionManagerRunning(), null, 0, 1500);
    }

    internal static void Stop() { poll?.Dispose(); poll = null; }

    internal static bool IsRemoteInput(bool injected, nint extra)
    {
        if (!injected || !Enabled) return false;
        if (extra != RustDeskMark) return connected && Active;
        Interlocked.Exchange(ref lastInput, Environment.TickCount64);
        return true;
    }

    private static uint elevatedPid;
    private static bool elevatedAnswer;

    internal static unsafe bool IsElevated(uint pid)
    {
        if (pid == elevatedPid) return elevatedAnswer;
        bool elevated = true;
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (int)pid);
        if (h != 0)
        {
            if (Native.OpenProcessToken(h, 0x0008, out nint token))
            {
                int value = 1;
                if (Native.GetTokenInformation(token, 20, &value, sizeof(int), out _)) elevated = value != 0;
                Native.CloseHandle(token);
            }
            Native.CloseHandle(h);
        }
        elevatedPid = pid;
        return elevatedAnswer = elevated;
    }

    internal static string NameOf(uint pid)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return "Another window"; }
    }

    internal static bool IsRustDesk(uint pid)
    {
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (int)pid);
        if (h == 0) return false;
        try { return IsRustDeskHandle(h); }
        finally { Native.CloseHandle(h); }
    }

    private static unsafe bool IsRustDeskHandle(nint process)
    {
        char* buf = stackalloc char[1024];
        uint n = 1024;
        return Native.QueryFullProcessImageNameW(process, 0, buf, ref n)
            && string.Equals(new string(buf, 0, (int)n), RustDeskExe, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ConnectionManagerRunning()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("rustdesk"))
                using (p)
                {
                    nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                    if (h == 0) continue;
                    try
                    {
                        if (IsRustDeskHandle(h) && CommandLine(h) is string cmd && cmd.Contains("--cm", StringComparison.Ordinal)) return true;
                    }
                    finally { Native.CloseHandle(h); }
                }
        }
        catch (Exception ex) { Log.Write("RustDesk check failed: " + ex.GetType().Name); }
        return false;
    }

    private static unsafe string? CommandLine(nint process)
    {
        const int ProcessCommandLineInformation = 60;
        Native.NtQueryInformationProcess(process, ProcessCommandLineInformation, 0, 0, out int size);
        if (size is <= 0 or > 65536) return null;
        nint buf = Marshal.AllocHGlobal(size);
        try
        {
            if (Native.NtQueryInformationProcess(process, ProcessCommandLineInformation, buf, size, out _) != 0) return null;
            int bytes = *(ushort*)buf;
            nint text = *(nint*)(buf + nint.Size);
            return text == 0 ? null : new string((char*)text, 0, bytes / 2);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}
