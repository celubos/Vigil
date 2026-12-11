using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class ScreenPart : SettingsPage
{
    private readonly SlowText note;

    public ScreenPart()
    {
        InitializeComponent();
        Note.MaxLength = SettingsRules.MaxNote;
        note = new SlowText(Note, words => Set(c => c.Note = words));
        Picture.Set("Picture behind the prompt", "None", "It's gone from Vigil's folder, so there's no picture.", picture: true);
        Picture.Picked += name => Set(c => c.Backdrop = name);
        Dim.Range(0, 90, 5);
        Dim.Changed += n => Set(c => c.BackdropDim = n);
        Switch(Black, (c, on) => c.BlackBackground = on);
        Switch(Clock, (c, on) => c.ShowClock = on);
        Switch(Seconds, (c, on) => c.ClockSeconds = on);
        Switch(Date, (c, on) => c.ShowDate = on);
        Corner.Checked += (_, _) => Set(c => c.ClockPlace = ClockPlace.Corner);
        Center.Checked += (_, _) => Set(c => c.ClockPlace = ClockPlace.Center);
        foreach (ClockHours hours in Enum.GetValues<ClockHours>())
            ((RadioButton)Hours.Children[(int)hours]).Checked += (_, _) => Set(c => c.ClockHours = hours);
        foreach (RadioButton size in Sizes.Children)
            size.Checked += (_, _) => Set(c => c.TextSize = int.Parse((string)size.Tag, CultureInfo.InvariantCulture));
    }

    internal event Action? Altered;

    private protected override void Fill()
    {
        note.Show(Config.Note);
        Picture.Show(Config.Backdrop);
        bool picture = Config.Backdrop is not null;
        DimRow.Visibility = picture ? Visibility.Visible : Visibility.Collapsed;
        BlackRow.Visibility = picture ? Visibility.Collapsed : Visibility.Visible;
        Dim.Number = Config.BackdropDim;
        Black.IsChecked = Config.BlackBackground;
        Clock.IsChecked = Config.ShowClock;
        PlaceRow.Visibility = HoursRow.Visibility = SecondsRow.Visibility = Config.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        (Config.ClockPlace == ClockPlace.Center ? Center : Corner).IsChecked = true;
        ((RadioButton)Hours.Children[(int)Config.ClockHours]).IsChecked = true;
        Seconds.IsChecked = Config.ClockSeconds;
        Date.IsChecked = Config.ShowDate;
        foreach (RadioButton size in Sizes.Children) size.IsChecked = (string)size.Tag == Config.TextSize.ToString(CultureInfo.InvariantCulture);
    }

    internal override void Leave()
    {
        base.Leave();
        note.Flush();
        Dim.Flush();
    }

    private void Switch(CheckBox box, Action<VigilConfig, bool> set)
    {
        box.Checked += (_, _) => Set(c => set(c, true));
        box.Unchecked += (_, _) => Set(c => set(c, false));
    }

    private void Set(Action<VigilConfig> edit)
    {
        if (Filling || !Change(edit)) return;
        Load();
        Altered?.Invoke();
    }
}
