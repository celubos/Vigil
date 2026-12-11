using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Vigil.Core;
using TriggerAction = Vigil.Core.TriggerAction;

namespace Vigil.Views;

public partial class TriggersPart : SettingsPage
{
    public TriggersPart()
    {
        InitializeComponent();
        Wire(Usb, "USB", (c, a) => c.OnUsb = a);
        Wire(Charger, "Charger", (c, a) => c.OnUnplugged = a);

        void Wire(Panel group, string what, Action<VigilConfig, TriggerAction> set)
        {
            foreach (TriggerAction action in Enum.GetValues<TriggerAction>())
            {
                var button = (RadioButton)group.Children[(int)action];
                AutomationProperties.SetName(button, $"{what}: {button.Content}");
                button.Checked += (_, _) => { if (!Filling && Change(c => set(c, action))) Load(); };
            }
        }
    }

    private protected override void Fill()
    {
        ((RadioButton)Usb.Children[(int)Config.OnUsb]).IsChecked = true;
        ((RadioButton)Charger.Children[(int)Config.OnUnplugged]).IsChecked = true;
        ChargerRow.Visibility = Core.Triggers.HasBattery ? Visibility.Visible : Visibility.Collapsed;
        UsbRow.Last = !Core.Triggers.HasBattery;
        ChargerRow.Last = true;
        bool alerts = Config.OnUsb == TriggerAction.Alert || Core.Triggers.HasBattery && Config.OnUnplugged == TriggerAction.Alert;
        NoLink.Say(!alerts || Config.AlertProtected is not null ? "" : Session.Draft ? "Set up Get notified next, so there's somewhere to send it." : "There's nowhere to send alerts yet. Set that up in Alerts.", NoteKind.Warn);
    }
}
