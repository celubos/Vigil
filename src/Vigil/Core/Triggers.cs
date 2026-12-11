using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Vigil.Core;

internal sealed class Triggers : IDisposable
{
    private const int WM_DEVICECHANGE = 0x0219, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVTYP_DEVICEINTERFACE = 5;
    private static readonly Guid UsbDevice = new("A5DCBF10-6530-11D2-901F-00C04FB951ED");

    private HwndSource? window;
    private nint registration;
    private bool? onMains;
    private HashSet<string> there = [], known = [];

    internal event Action<bool>? PluggedIn;

    internal event Action? Unplugged;

    internal static bool HasBattery => GetSystemPowerStatus(out var s) && (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255;

    internal void Start(VigilConfig config)
    {
        if (config.OnUnplugged != TriggerAction.Nothing && HasBattery) onMains = OnMains();
        if (config.OnUsb == TriggerAction.Nothing) return;
        try
        {
            there = UsbDevices(0);
            known = UsbDevices(1);
            window = new HwndSource(new HwndSourceParameters("Vigil devices") { ParentWindow = -3 });
            window.AddHook(Hook);
            var filter = new DeviceInterface { Size = Marshal.SizeOf<DeviceInterface>(), Type = DBT_DEVTYP_DEVICEINTERFACE, Class = UsbDevice };
            registration = RegisterDeviceNotificationW(window.Handle, ref filter, 0);
            if (registration == 0) Log.Write("USB can't be watched (" + Marshal.GetLastWin32Error() + ").");
        }
        catch (Exception ex) { Log.Write("USB can't be watched: " + ex.GetType().Name); }
    }

    internal void Look()
    {
        if (onMains is not { } was) return;
        bool now = OnMains() ?? was;
        onMains = now;
        if (was && !now) Unplugged?.Invoke();
    }

    private static bool? OnMains() => GetSystemPowerStatus(out var s) && s.AcLine <= 1 ? s.AcLine == 1 : null;

    private nint Hook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WM_DEVICECHANGE && (int)wParam == DBT_DEVICEARRIVAL && lParam != 0 && Marshal.ReadInt32(lParam, 4) == DBT_DEVTYP_DEVICEINTERFACE)
        {
            string device = Marshal.PtrToStringUni(lParam + 28) ?? "";
            if (!there.Contains(device)) PluggedIn?.Invoke(known.Contains(device));
        }
        return 0;
    }

    private static HashSet<string> UsbDevices(uint which)
    {
        var usb = UsbDevice;
        if (CM_Get_Device_Interface_List_SizeW(out uint size, ref usb, null, which) != 0 || size < 2) return [];
        var list = new char[size];
        if (CM_Get_Device_Interface_ListW(ref usb, null, list, size, which) != 0) return [];
        return new HashSet<string>(new string(list).Split('\0', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (registration != 0) UnregisterDeviceNotification(registration);
        registration = 0;
        window?.Dispose();
        window = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterface { public int Size, Type, Reserved; public Guid Class; public short Name; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte AcLine, BatteryFlag, BatteryPercent, Saver; public int LifeTime, FullLifeTime; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint RegisterDeviceNotificationW(nint recipient, ref DeviceInterface filter, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnregisterDeviceNotification(nint handle);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out uint size, ref Guid kind, string? device, uint which);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_ListW(ref Guid kind, string? device, [Out] char[] list, uint size, uint which);
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);
}
