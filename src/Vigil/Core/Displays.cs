namespace Vigil.Core;

internal sealed record DisplayInfo(nint Handle, string DeviceName, string Id, Native.Rect Bounds, bool Primary)
{
    internal string Edid
    {
        get
        {
            string[] parts = Id.Split('#');
            return parts.Length > 1 ? parts[1] : Id;
        }
    }

    internal string Name { get; init; } = "";

    internal string Key => $"{Id}|{Bounds.Left},{Bounds.Top},{Bounds.Width}x{Bounds.Height}";
}

internal static class Displays
{
    internal static MonitorMode ModeFor(VigilConfig c, DisplayInfo d) =>
        c.Monitors.FirstOrDefault(x => string.Equals(x.Id, d.Id, StringComparison.OrdinalIgnoreCase))?.Mode ?? MonitorMode.Black;

    internal static DisplayInfo? PromptFor(VigilConfig c, IReadOnlyList<DisplayInfo> displays) =>
        displays.FirstOrDefault(d => string.Equals(d.Id, c.PromptMonitor, StringComparison.OrdinalIgnoreCase))
        ?? displays.FirstOrDefault(d => d.Primary) ?? displays.FirstOrDefault();

    internal static bool AlarmOn(VigilConfig c, DisplayInfo d) => c.AlarmScreens switch
    {
        AlarmScreens.Main => false,
        AlarmScreens.Chosen => c.AlarmMonitors.Contains(d.Id, StringComparer.OrdinalIgnoreCase),
        _ => true,
    };

    internal static List<DisplayInfo> Enumerate()
    {
        if (TestDrive.Monitors is { } pretend) return pretend;
        var list = new List<DisplayInfo>();
        var names = FriendlyNames();
        Native.EnumDisplayMonitors(0, 0, (nint h, nint _, ref Native.Rect r, nint _) =>
        {
            var mi = new Native.MonitorInfoEx { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.MonitorInfoEx>() };
            if (!Native.GetMonitorInfoW(h, ref mi)) return true;
            var dd = new Native.DisplayDevice { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.DisplayDevice>() };
            string id = Native.EnumDisplayDevicesW(mi.Device, 0, ref dd, Native.EDD_GET_DEVICE_INTERFACE_NAME) ? dd.Id : mi.Device;
            string number = new(mi.Device.Where(char.IsAsciiDigit).ToArray());
            list.Add(new DisplayInfo(h, mi.Device, id, mi.Monitor, (mi.Flags & Native.MONITORINFOF_PRIMARY) != 0)
            { Name = names.TryGetValue(id.ToUpperInvariant(), out var name) && name.Length > 0 ? name : "Display " + number });
            return true;
        }, 0);
        return list;
    }

    private static unsafe Dictionary<string, string> FriendlyNames()
    {
        var names = new Dictionary<string, string>();
        try
        {
            const uint activeOnly = 2;
            if (Native.GetDisplayConfigBufferSizes(activeOnly, out uint paths, out uint modes) != 0) return names;
            byte[] p = new byte[paths * Native.DisplayPathSize], m = new byte[modes * Native.DisplayModeSize];
            fixed (byte* pp = p, pm = m)
            {
                if (Native.QueryDisplayConfig(activeOnly, ref paths, pp, ref modes, pm, 0) != 0) return names;
                for (int i = 0; i < paths; i++)
                {
                    byte* target = pp + i * Native.DisplayPathSize + 20;
                    var n = new Native.DisplayTargetName { Type = 2, Size = (uint)sizeof(Native.DisplayTargetName), Adapter = *(long*)target, Id = *(uint*)(target + 8) };
                    if (Native.DisplayConfigGetDeviceInfo(&n) != 0) continue;
                    names[new string(n.Path).ToUpperInvariant()] = new string(n.Name).Trim();
                }
            }
        }
        catch (Exception ex) { Log.Write("Monitor names: " + ex.GetType().Name); }
        return names;
    }

    internal static string Layout(IEnumerable<DisplayInfo> displays) => string.Join(";", displays.Select(d => d.Key).Order());
}
