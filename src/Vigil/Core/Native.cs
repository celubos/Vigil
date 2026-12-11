using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Vigil.Core;

internal static unsafe class Native
{
    internal const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint SetThreadExecutionState(uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool LockWorkStation();

    [DllImport("wtsapi32.dll", SetLastError = true)]
    internal static extern bool WTSDisconnectSession(nint server, int sessionId, bool wait);
    internal const int WTS_CURRENT_SESSION = -1;

    [DllImport("wtsapi32.dll", SetLastError = true)]
    internal static extern bool WTSQuerySessionInformationW(nint server, int sessionId, int infoClass, out nint buffer, out int bytes);
    [DllImport("wtsapi32.dll")]
    internal static extern void WTSFreeMemory(nint memory);
    internal const int WTSSessionInfoEx = 25;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint InitiateShutdownW(string? machine, string? message, uint gracePeriod, uint flags, uint reason);
    internal const uint SHUTDOWN_FORCE_OTHERS = 0x1, SHUTDOWN_FORCE_SELF = 0x2, SHUTDOWN_POWEROFF = 0x8;
    internal const uint SHTDN_REASON_MINOR_SECURITY = 0x13;

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool ExitWindowsEx(uint flags, uint reason);
    [DllImport("kernel32.dll")]
    internal static extern bool QueryUnbiasedInterruptTime(out ulong time);
    internal const uint EWX_LOGOFF = 0x0, EWX_POWEROFF = 0x8, EWX_FORCE = 0x4;

    [DllImport("user32.dll")]
    internal static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")]
    internal static extern int GetKeyboardLayoutList(int size, nint* list);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern short VkKeyScanExW(char c, nint layout);
    [DllImport("user32.dll")]
    internal static extern short GetKeyState(int vk);
    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int ToUnicodeEx(uint vk, uint scan, byte* state, char* buffer, int size, uint flags, nint layout);

    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool GetTokenInformation(nint token, int infoClass, void* info, int length, out int needed);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct TokenPrivilege { public int Count; public long Luid; public int Attributes; }
    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TokenPrivilege state, int length, nint previous, nint returnLength);
    [DllImport("kernel32.dll")]
    internal static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")]
    internal static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool LogonUserW(string user, string domain, string password, int logonType, int provider, out nint token);

    internal const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    internal delegate nint HookProc(int code, nint wParam, nint lParam);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint threadId);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandleW(string? name);
    [DllImport("kernel32.dll")]
    internal static extern uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    internal struct KbdLL { public uint VkCode, ScanCode, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MsLL { public int X, Y; public uint MouseData, Flags, Time; public nint Extra; }
    internal const uint LLKHF_EXTENDED = 0x01, LLKHF_INJECTED = 0x10, LLKHF_UP = 0x80, LLMHF_INJECTED = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Msg { public nint Hwnd; public uint Message; public nint WParam, LParam; public uint Time; public int X, Y; }
    [DllImport("user32.dll")]
    internal static extern int GetMessageW(out Msg msg, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")]
    internal static extern bool TranslateMessage(ref Msg msg);
    [DllImport("user32.dll")]
    internal static extern nint DispatchMessageW(ref Msg msg);
    [DllImport("user32.dll")]
    internal static extern bool PostThreadMessageW(uint threadId, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    internal static extern nint SetTimer(nint hwnd, nint id, uint ms, nint proc);
    internal const uint WM_QUIT = 0x12, WM_TIMER = 0x113;

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool GetUserObjectInformationW(nint obj, int index, char* info, int length, out int needed);
    internal const int UOI_NAME = 2;

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern bool BringWindowToTop(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern void SwitchToThisWindow(nint hwnd, bool altTab);
    [DllImport("user32.dll")]
    internal static extern bool AllowSetForegroundWindow(int pid);
    internal const int ASFW_ANY = -1;
    [DllImport("user32.dll")]
    internal static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    internal static readonly nint HWND_TOPMOST = -1;
    internal const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_NOOWNERZORDER = 0x200;
    [DllImport("user32.dll")]
    internal static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")]
    internal static extern nint GetWindow(nint hwnd, uint cmd);
    internal const uint GW_HWNDNEXT = 2;
    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")]
    internal static extern int SetWindowLongW(nint hwnd, int index, int value);
    internal const int GWL_EXSTYLE = -20;
    internal const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_LAYERED = 0x80000;
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetLayeredWindowAttributes(nint hwnd, uint colorKey, byte alpha, uint flags);
    internal const uint LWA_ALPHA = 0x2;
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    internal const uint WDA_NONE = 0x0, WDA_EXCLUDEFROMCAPTURE = 0x11;
    [DllImport("magnification.dll")]
    internal static extern bool MagInitialize();
    [DllImport("magnification.dll")]
    internal static extern bool MagUninitialize();
    [DllImport("magnification.dll")]
    internal static extern bool MagShowSystemCursor(bool show);
    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [StructLayout(LayoutKind.Sequential)]
    internal struct PointI { public int X, Y; }
    [DllImport("user32.dll")]
    internal static extern bool GetCursorPos(out PointI point);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    internal const int DWMWA_TRANSITIONS_FORCEDISABLED = 3, DWMWA_USE_IMMERSIVE_DARK_MODE = 20,
        DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34, DWMWA_CAPTION_COLOR = 35;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left, Top, Right, Bottom; public readonly int Width => Right - Left; public readonly int Height => Bottom - Top; }
    internal delegate bool MonitorEnumProc(nint monitor, nint dc, ref Rect bounds, nint data);
    [DllImport("user32.dll")]
    internal static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorEnumProc callback, nint data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MonitorInfoEx
    {
        public int Size; public Rect Monitor, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    internal const uint MONITORINFOF_PRIMARY = 1;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfoEx info);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern bool EnumDisplayDevicesW(string? device, uint index, ref DisplayDevice info, uint flags);
    internal const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;

    internal const int DisplayPathSize = 72, DisplayModeSize = 64;
    [DllImport("user32.dll")]
    internal static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    internal static extern int QueryDisplayConfig(uint flags, ref uint pathCount, byte* paths, ref uint modeCount, byte* modes, nint topology);
    [DllImport("user32.dll")]
    internal static extern int DisplayConfigGetDeviceInfo(DisplayTargetName* info);
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct DisplayTargetName
    {
        public uint Type, Size; public long Adapter; public uint Id;
        public uint Flags, Technology; public ushort Maker, Product; public uint Connector;
        public fixed char Name[64]; public fixed char Path[128];
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct PhysicalMonitor
    {
        public nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }
    [DllImport("dxva2.dll")]
    internal static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [DllImport("dxva2.dll")]
    internal static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")]
    internal static extern bool DestroyPhysicalMonitor(nint monitor);
    [DllImport("dxva2.dll", SetLastError = true)]
    internal static extern bool SetVCPFeature(nint monitor, byte code, uint value);
    [DllImport("dxva2.dll", SetLastError = true)]
    internal static extern bool GetVCPFeatureAndVCPFeatureReply(nint monitor, byte code, nint type, out uint current, out uint maximum);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern nint OpenProcess(uint access, bool inherit, int pid);
    internal const uint SYNCHRONIZE = 0x00100000, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, PROCESS_TERMINATE = 0x1;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool QueryFullProcessImageNameW(nint process, uint flags, char* name, ref uint size);
    [DllImport("ntdll.dll")]
    internal static extern int NtQueryInformationProcess(nint process, int infoClass, nint info, int length, out int needed);
    [DllImport("kernel32.dll")]
    internal static extern uint WaitForSingleObject(nint handle, uint ms);
    internal const uint WAIT_OBJECT_0 = 0;
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool TerminateProcess(nint process, uint exitCode);
}
