using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class ExpiryPicker : UserControl
{
    private bool filling;

    public ExpiryPicker()
    {
        InitializeComponent();
        foreach (Choice c in All.Children) c.Checked += (_, _) => { if (!filling) Picked?.Invoke(Of(c)); };
    }

    internal event Action<ExpiryAction>? Picked;

    internal ExpiryAction Value
    {
        set
        {
            filling = true;
            foreach (Choice c in All.Children) c.IsChecked = Of(c) == value;
            filling = false;
        }
    }

    private static ExpiryAction Of(Choice c) => Enum.Parse<ExpiryAction>((string)c.Tag);

    internal static string Words(ExpiryAction a) => a switch
    {
        ExpiryAction.KeepAlarm => "keep the alarm going",
        ExpiryAction.SignOut => "sign out",
        ExpiryAction.ShutDown => "shut down",
        _ => "lock Windows",
    };
}
