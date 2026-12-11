using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

internal static class Identify
{
    private static readonly List<Window> Open = [];
    private static DispatcherTimer? timer;

    internal static void Show(IReadOnlyList<DisplayInfo> displays)
    {
        Hide();
        for (int i = 0; i < displays.Count; i++)
        {
            var w = new Badge(displays[i], i + 1);
            Open.Add(w);
            w.Show();
        }
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => Hide();
        timer.Start();
    }

    private static void Hide()
    {
        timer?.Stop();
        foreach (var w in Open) w.Close();
        Open.Clear();
    }

    private sealed class Badge : Window
    {
        private readonly DisplayInfo display;

        internal Badge(DisplayInfo display, int number)
        {
            this.display = display;
            Title = "Vigil";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, Width, Height) = (display.Bounds.Left, display.Bounds.Top, 200, 160);
            SetResourceReference(BackgroundProperty, "Rail");
            var digit = new TextBlock { Text = number.ToString(), FontSize = 96, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Center, LineHeight = 108, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            var name = new TextBlock { Text = display.Name, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
            digit.SetResourceReference(TextBlock.ForegroundProperty, "InkBright");
            name.SetResourceReference(TextBlock.ForegroundProperty, "InkMuted");
            foreach (var t in new[] { digit, name }) t.SetResourceReference(TextBlock.FontFamilyProperty, "Ui");
            var edge = new Border
            {
                BorderThickness = new Thickness(1),
                Child = new Viewbox { Margin = new Thickness(10), Child = new StackPanel { Width = 240, Children = { digit, name } } },
            };
            edge.SetResourceReference(Border.BorderBrushProperty, "Accent");
            Content = edge;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            nint hwnd = new WindowInteropHelper(this).Handle;
            const int noActivate = 0x08000000;
            int style = Native.GetWindowLongW(hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLongW(hwnd, Native.GWL_EXSTYLE, style | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT | noActivate);
            Place(hwnd);
            HwndSource.FromHwnd(hwnd)?.AddHook((nint h, int msg, nint _, nint _, ref bool _) =>
            {
                if (msg == 0x02E0) Dispatcher.BeginInvoke(() => Place(hwnd));
                return 0;
            });
        }

        private void Place(nint hwnd)
        {
            var b = display.Bounds;
            int h = Math.Min(b.Width, b.Height) / 4, w = h * 13 / 10;
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, b.Left + (b.Width - w) / 2, b.Top + (b.Height - h) / 2, w, h, Native.SWP_NOACTIVATE);
        }
    }
}
