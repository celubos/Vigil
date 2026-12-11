using Vigil.Core;

namespace Vigil.Views;

public partial class AlarmPage : SettingsPage
{
    public AlarmPage()
    {
        InitializeComponent();
        Use(Basics);
        Basics.Unfold();
        Customize.Click += (_, _) => Open("Customize alarm");
    }

    internal override SettingsGroup? Group => SettingsGroup.Alarm;
    internal override string ResetWords => "Reset the sound and volume?";

    internal override void Restore(VigilConfig c)
    {
        var d = new VigilConfig();
        (c.AlarmSound, c.AlarmVolume, c.AlarmHolds, c.AlarmRises, c.AlarmDelay) = (d.AlarmSound, d.AlarmVolume, d.AlarmHolds, d.AlarmRises, d.AlarmDelay);
        AlarmPresets.Apply(c, AlarmPresets.All[0]);
    }

    private protected override void Fill() { }
}
