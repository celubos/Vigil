namespace Vigil.Core;

internal static class Pointer
{
    private static bool started, hidden;

    internal static void Hide()
    {
        if (TestDrive.On) return;
        try
        {
            if (!started) started = Native.MagInitialize();
            bool ok = started && Native.MagShowSystemCursor(false);
            if (!ok && !hidden) Log.Write("Pointer could not be hidden.");
            hidden = ok;
        }
        catch (Exception ex) { Log.Write("Pointer: " + ex.GetType().Name); }
    }

    internal static void Show()
    {
        if (!started) return;
        try
        {
            Native.MagShowSystemCursor(true);
            Native.MagUninitialize();
        }
        catch (Exception ex) { Log.Write("Pointer: " + ex.GetType().Name); }
        started = hidden = false;
    }
}
