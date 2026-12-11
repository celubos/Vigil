using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Vigil.Core;

namespace Vigil.Views;

internal class CoverWindow : Window
{
    internal DisplayInfo Display { get; private set; }
    internal nint Handle { get; private set; }
    private bool allowClose, clickThrough;

    internal bool SeeThrough { get; }

    internal CoverWindow(DisplayInfo display, bool seeThrough = false)
    {
        Display = display;
        SeeThrough = seeThrough;
        Title = "Vigil";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.None;
        ForceCursor = true;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Left = display.Bounds.Left;
        Top = display.Bounds.Top;
        Width = Math.Max(1, display.Bounds.Width);
        Height = Math.Max(1, display.Bounds.Height);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        int ex = Native.GetWindowLongW(Handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongW(Handle, Native.GWL_EXSTYLE, (ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST) & ~Native.WS_EX_APPWINDOW);
        int v = 1;
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, ref v, sizeof(int));
        int dontRound = 1;
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref dontRound, sizeof(int));
        int noBorder = unchecked((int)0xFFFFFFFE);
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));
        HwndSource.FromHwnd(Handle)?.AddHook(Hook);
        if (SeeThrough)
        {
            Native.SetWindowLongW(Handle, Native.GWL_EXSTYLE, Native.GetWindowLongW(Handle, Native.GWL_EXSTYLE) | Native.WS_EX_LAYERED);
            Native.SetLayeredWindowAttributes(Handle, 0, Alpha, Native.LWA_ALPHA);
        }
        Place();
        HideFromCapture(CanHide);
    }

    private nint Hook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        const int WM_STYLECHANGING = 0x007C, WM_DPICHANGED = 0x02E0, WM_SYSCOMMAND = 0x0112, SC_CLOSE = 0xF060, SC_MINIMIZE = 0xF020, SC_KEYMENU = 0xF100;
        if (msg == WM_STYLECHANGING && (int)wParam == Native.GWL_EXSTYLE && (clickThrough || SeeThrough))
        {
            int styleNew = System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 4);
            System.Runtime.InteropServices.Marshal.WriteInt32(lParam, 4, styleNew | Native.WS_EX_LAYERED | (clickThrough ? Native.WS_EX_TRANSPARENT : 0));
            handled = true;
        }
        else if (msg == WM_DPICHANGED)
        {
            Dispatcher.BeginInvoke(Place, System.Windows.Threading.DispatcherPriority.Render);
        }
        else if (msg == WM_SYSCOMMAND)
        {
            int cmd = (int)wParam & 0xFFF0;
            if (cmd is SC_CLOSE or SC_MINIMIZE or SC_KEYMENU) handled = true;
        }
        return 0;
    }

    internal void Retarget(DisplayInfo display)
    {
        Display = display;
        Place();
    }

    internal void Place()
    {
        if (Handle == 0) return;
        var b = Display.Bounds;
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, b.Left, b.Top, b.Width, b.Height,
            Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW | Native.SWP_NOOWNERZORDER);
    }

    internal bool IsPlaced()
    {
        if (Handle == 0 || !Native.GetWindowRect(Handle, out var r)) return false;
        var b = Display.Bounds;
        return r.Left == b.Left && r.Top == b.Top && r.Right == b.Right && r.Bottom == b.Bottom;
    }

    internal void ReassertTopmost() =>
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);

    internal static bool CanHide => Remote.Enabled && TestMode.HideFromCapture;

    internal void HideFromCapture(bool hide)
    {
        if (Handle != 0 && !Native.SetWindowDisplayAffinity(Handle, hide ? Native.WDA_EXCLUDEFROMCAPTURE : Native.WDA_NONE))
            Log.Write("Cover capture setting failed (" + System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ").");
    }

    internal void ClickThrough(bool on)
    {
        if (Handle == 0 || on == clickThrough) return;
        const int both = Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT;
        int off = SeeThrough ? Native.WS_EX_TRANSPARENT : both;
        clickThrough = on;
        int ex = Native.GetWindowLongW(Handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongW(Handle, Native.GWL_EXSTYLE, on ? ex | both : ex & ~off);
        if (on)
        {
            Native.SetLayeredWindowAttributes(Handle, 0, Alpha, Native.LWA_ALPHA);
            if ((Native.GetWindowLongW(Handle, Native.GWL_EXSTYLE) & both) != both) Log.Write("Cover could not be made click-through.");
        }
    }

    internal bool Shows => idle;
    private bool idle;

    internal void Idle(IdleView? view, StageView? stage = null)
    {
        idle = view is not null;
        if (view is null) return;
        if (stage is null) { Content = view; return; }
        stage.Background = null;
        Content = null;
        Content = new System.Windows.Controls.Grid { Children = { view, stage } };
    }

    private AlarmBackdrop? alarm;
    internal bool Alarming => alarm is not null;

    internal void Alarm(VigilConfig config)
    {
        if (alarm is not null) return;
        try { Content = alarm = new AlarmBackdrop(config, config.AlarmWordsEverywhere); }
        catch (Exception ex) { Log.Write("Alarm on " + Display.Name + ": " + ex.GetType().Name); }
    }

    internal void AlarmSecond(int left) => alarm?.Second(left);

    private byte Alpha => SeeThrough ? (byte)1 : (byte)255;

    internal void CloseForReal()
    {
        allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!allowClose) e.Cancel = true;
        base.OnClosing(e);
    }
}
