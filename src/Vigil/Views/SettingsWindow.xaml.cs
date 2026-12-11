using System.Windows;
using Vigil.Core;

namespace Vigil.Views;

public partial class SettingsWindow : Window, IOpensLock
{
    private bool lockAfter;
    bool IOpensLock.LockAfter => lockAfter;

    internal SettingsWindow(VigilConfig config)
    {
        Look.Apply(config);
        InitializeComponent();
        Look.Fit(this);
        View = new SettingsView(config, unlocked: false);
        Content = View;
        View.LockRequested += () => { lockAfter = true; Close(); };
        Activated += (_, _) => View.Refresh();
        Closing += (_, _) => View.Leave();
    }

    internal SettingsView View { get; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Look.Caption(this);
    }
}
