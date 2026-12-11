using Vigil.Core;

namespace Vigil.Views;

public partial class MonitorsPage : SettingsPage
{
    public MonitorsPage()
    {
        InitializeComponent();
        Idle.Range(SettingsRules.MinIdle, SettingsRules.MaxIdle, 5);
        Idle.Changed += n => Change(c => c.IdleSeconds = n);
        Picker.Edited += edit => { Change(edit); Picker.Show(Config); };
    }

    internal override SettingsGroup? Group => SettingsGroup.Monitors;
    internal override string ResetWords => "Black out every monitor and reset the rest?";

    private protected override void Fill()
    {
        Picker.Show(Config);
        Idle.Number = Config.IdleSeconds;
    }

    internal override void Leave()
    {
        base.Leave();
        Picker.Flush();
        Idle.Flush();
    }
}
