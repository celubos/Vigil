using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vigil.Core;

namespace Vigil.Views;

public partial class LockPreview : UserControl
{
    public LockPreview() => InitializeComponent();

    internal void Show(VigilConfig c, bool tiny = false)
    {
        Themes.Apply(Resources, c);
        Time.Text = TimeText(c, tiny);
        Date.Text = ClockText.Date(DateTime.Now);
        Time.Visibility = On(c.ShowClock);
        Date.Visibility = On(c.ShowDate && !tiny);
        Awake.Visibility = On(c.KeepAwake);
        Word.Text = c.Credential == CredentialKind.Password ? "Enter password" : "Enter PIN";
        Word.Visibility = On(!tiny);
        Note.Text = c.Note ?? "";
        Note.Visibility = On(c.Note is not null && !tiny);

        Back.Source = tiny ? null : Thumbnail.Small(c.Backdrop);
        Dim.Opacity = c.BackdropDim / 100.0;
        Dim.Visibility = On(Back.Source is not null);
        Date.SetResourceReference(TextBlock.ForegroundProperty, Back.Source is null ? "InkMuted" : "InkBright");

        double size = tiny ? 1 : 1 + (c.TextSize - 100) / 200.0;
        bool center = c.ClockPlace == ClockPlace.Center && !tiny;
        if (center) Awake.Visibility = Visibility.Collapsed;
        Clock.HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Clock.VerticalAlignment = center ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        Clock.Margin = center ? new Thickness(0, 34 - (size - 1) * 80, 0, 0) : new Thickness(29, 0, 0, 24);
        Time.HorizontalAlignment = Date.HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Clock.LayoutTransform = Note.LayoutTransform = Slot.LayoutTransform = size == 1 ? Transform.Identity : new ScaleTransform(size, size);
        if (tiny)
        {
            Time.FontSize = 64;
            Slot.Width = 220;
            Slot.Margin = new Thickness(0, 64, 0, 0);
            Box.Height = 44;
            Box.BorderThickness = new Thickness(5);
            Awake.Visibility = Visibility.Collapsed;
        }

        static Visibility On(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    }

    internal static string TimeText(VigilConfig c, bool brief = false) =>
        ClockText.Time(brief ? new VigilConfig { ClockHours = c.ClockHours } : c, DateTime.Now);
}
