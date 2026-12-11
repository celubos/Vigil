using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

public partial class AlarmPreview : UserControl
{
    private readonly DispatcherTimer second = new() { Interval = TimeSpan.FromSeconds(1) };
    private AlarmBackdrop? backdrop;
    private string drawn = "", flashed = "";
    private int left;

    public AlarmPreview()
    {
        InitializeComponent();
        second.Tick += (_, _) => Tick();
        Unloaded += (_, _) =>
        {
            second.Stop();
            drawn = "";
        };
        Fx.Sized(this, w =>
        {
            bool low = w.ActualHeight < 560;
            Frame.Height = low ? 108 : 180;
            Map.MaxHeight = low ? 40 : 84;
        });
        TryIt.Click += async (_, _) => await TryAsync();
    }

    internal bool CanTry { set => TryIt.Visibility = TryWords.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    internal event Action? Trying;

    internal void Show(VigilConfig c)
    {
        string looks = string.Join("|", c.AlarmColor, c.FlashColor, c.AlarmPicture, c.AlarmFlash, c.FlashesPerSecond);
        if (looks != drawn) Behind.Content = backdrop = new AlarmBackdrop(c);
        drawn = looks;

        bool number = c.AlarmNumber, big = c.AlarmBigHeadline, word = c.Credential == CredentialKind.Password;
        string headline = c.AlarmHeadline ?? "ACCESS DENIED";
        double top = big ? number ? 24 : 52 : number ? 32 : 112;
        Big.Text = headline;
        BigBox.Visibility = On(big);
        BigBox.Margin = new Thickness(0, top, 0, 0);
        Count.Text = c.CountdownSeconds.ToString(CultureInfo.CurrentCulture);
        Count.FontSize = big ? 44 : 56;
        Count.Margin = new Thickness(0, big ? 68 : 32, 0, 0);
        Slot.Margin = new Thickness(0, big && number ? 130 : 112, 0, 0);
        Count.Visibility = On(number);
        Word.Text = word ? "Enter password" : "Enter PIN";
        Headline.Text = headline;
        Headline.Visibility = On(!big);
        Tells.Text = !c.AlarmTells ? "" : (c.AlertProtected is not null, c.CameraOn) switch
        {
            (true, true) => "owner alerted · camera recording",
            (true, false) => "owner alerted",
            (false, true) => "camera recording",
            _ => "",
        };
        Tells.Visibility = On(Tells.Text.Length > 0);
        Message.Text = c.AlarmMessage ?? AtZero(c);
        Dark.Visibility = On(AlarmBackdrop.NeedsPanel(c));
        Big.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Slot.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Dark.Margin = new Thickness(0, Math.Max(0, top - 10), 0, 0);
        Dark.Width = Math.Max(264, big ? Math.Min(400, Big.DesiredSize.Width) : 0) + 36;
        Dark.Height = Slot.DesiredSize.Height + 12 - Math.Max(0, top - 10);
        Draw(c);

        string flashing = $"{c.AlarmFlash}|{c.FlashColor}|{c.FlashesPerSecond}";
        if (flashed.Length > 0 && flashed != flashing && c.AlarmFlash && SystemParameters.ClientAreaAnimation)
        {
            left = 4;
            Tick();
            second.Start();
        }
        flashed = flashing;

        static Visibility On(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    }

    internal static string AtZero(VigilConfig c) => c.Expiry switch
    {
        ExpiryAction.ShutDown => "at 0: this PC shuts down",
        ExpiryAction.SignOut => "at 0: Windows signs out",
        ExpiryAction.LockWindows => "at 0: Windows locks",
        _ => c.Credential == CredentialKind.Password ? "stops with the right password" : "stops with the right PIN",
    };

    private void Tick()
    {
        if (left-- <= 0) { second.Stop(); return; }
        backdrop?.Second(0);
    }

    private void Draw(VigilConfig c)
    {
        var displays = MonitorPicker.InOrder();
        Map.Visibility = displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Map.Children.Clear();
        if (displays.Count < 2) return;
        var prompt = Displays.PromptFor(c, displays);
        for (int i = 0; i < displays.Count; i++)
        {
            var d = displays[i];
            bool here = d.Id == prompt?.Id, seen = !here && Displays.ModeFor(c, d) == MonitorMode.Leave, lit = here || !seen && Displays.AlarmOn(c, d);
            var number = new TextBlock { Text = (i + 1).ToString(CultureInfo.InvariantCulture), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            number.SetResourceReference(TextBlock.FontFamilyProperty, "Ui");
            if (lit)
            {
                number.Foreground = Brushes.White;
                number.Padding = new Thickness(4, 0, 4, 1);
                if (AlarmBackdrop.NeedsPanel(c)) number.Background = AlarmBackdrop.Panel;
            }
            else number.SetResourceReference(TextBlock.ForegroundProperty, "InkMuted");
            var screen = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(1), Child = number, SnapsToDevicePixels = true };
            screen.SetResourceReference(Border.BorderBrushProperty, "Outline");
            if (seen) screen.SetResourceReference(Border.BackgroundProperty, "Edge");
            else screen.Background = lit ? new VisualBrush(backdrop) { Stretch = Stretch.UniformToFill } : Brushes.Black;
            MonitorMap.SetDisplay(screen, d);
            Map.Children.Add(screen);
        }
    }

    private async Task TryAsync()
    {
        Trying?.Invoke();
        TryIt.IsEnabled = false;
        TryIt.Content = "Trying";
        try { await Preview.TryAlarmAsync(); }
        finally
        {
            TryIt.Content = "Try it";
            TryIt.IsEnabled = true;
        }
    }
}
