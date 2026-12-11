using System.Windows;
using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class AlertsPart : SettingsPage
{
    private readonly SlowText name, words;

    public AlertsPart()
    {
        InitializeComponent();
        Bind(WrongTry, (c, on) => c.TellWrongTry = on);
        Bind(Touched, (c, on) => c.TellTouched = on);
        Bind(Locked, (c, on) => c.TellLocked = on);
        Bind(Unlocked, (c, on) => c.TellUnlocked = on);
        PcName.MaxLength = SettingsRules.MaxAlertName;
        Words.MaxLength = SettingsRules.MaxAlertText;
        Fx.SetHint(PcName, Environment.MachineName);
        name = new SlowText(PcName, text => Change(c => c.AlertName = text));
        words = new SlowText(Words, text => Change(c => c.AlertText = text));
        foreach (AlertPing who in Enum.GetValues<AlertPing>())
            ((RadioButton)Ping.Children[(int)who]).Checked += (_, _) => Change(c => c.AlertPing = who);
    }

    private protected override void Fill()
    {
        WrongTry.IsChecked = Config.TellWrongTry;
        Touched.IsChecked = Config.TellTouched;
        Locked.IsChecked = Config.TellLocked;
        Unlocked.IsChecked = Config.TellUnlocked;
        name.Show(Config.AlertName);
        words.Show(Config.AlertText);
        ((RadioButton)Ping.Children[(int)Config.AlertPing]).IsChecked = true;
        PingRow.Visibility = Alerts.DiscordLink(ConfigStore.ReadAlertUrl(Config)) is null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal override void Leave()
    {
        base.Leave();
        name.Flush();
        words.Flush();
    }
}
