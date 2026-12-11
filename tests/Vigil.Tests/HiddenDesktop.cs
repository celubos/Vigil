using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Vigil.Tests;

internal static class HiddenDesktop
{
    private const string Name = "VigilTests";
    private static readonly nint handle = CreateDesktopW(Name, null, 0, 0, 0x10000000, 0);

    internal static Process Start(string exe, string arguments, IReadOnlyDictionary<string, string?> environment)
    {
        if (handle == 0) throw new Win32Exception();
        foreach (var (k, v) in environment) Environment.SetEnvironmentVariable(k, v);
        nint desktop = Marshal.StringToHGlobalUni(Name);
        try
        {
            var si = new STARTUPINFO { Size = Marshal.SizeOf<STARTUPINFO>(), Desktop = desktop };
            var command = new StringBuilder($"\"{exe}\" {arguments}");
            if (!CreateProcessW(exe, command, 0, 0, false, 0, 0, null, ref si, out var pi)) throw new Win32Exception();
            CloseHandle(pi.Thread);
            var p = Process.GetProcessById(pi.Id);
            _ = p.SafeHandle;
            CloseHandle(pi.Process);
            return p;
        }
        finally { Marshal.FreeHGlobal(desktop); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct STARTUPINFO
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public short Show, Reserved2Size;
        public nint Reserved2, In, Out, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public nint Process, Thread; public int Id, ThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, string? device, nint mode, uint flags, uint access, nint security);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string app, StringBuilder command, nint processSecurity, nint threadSecurity, bool inherit, uint flags, nint environment, string? folder, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
