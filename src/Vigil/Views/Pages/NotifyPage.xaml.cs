using Vigil.Core;

namespace Vigil.Views;

public partial class NotifyPage : SettingsPage
{
    public NotifyPage()
    {
        InitializeComponent();
        NextScreen.Click += (_, _) => { if (Guide.Next()) Keep(); };
        BackScreen.Click += (_, _) => { if (!Guide.Back()) Open("Alerts"); };
        Guide.Moved += () => NextScreen.Content = Guide.AtPaste ? "Save" : "Next";
    }

    internal override string? From => "Alerts";

    private protected override void Fill() => Guide.Start(Config);

    private void Keep()
    {
        if (Guide.Link is { } link && Change(c => ConfigStore.WriteAlertUrl(c, link))) Open("Alerts");
    }
}
